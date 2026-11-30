// Hallow Photos - the viewer: one photo (decoded to the screen's size, turned upright) or video (Windows' own player - the codecs
// Windows has), with left / right for the next one, the date, size, pixels and - when the camera saved one - the place as coordinates.
// 1.1: turn a photo left / right (Ctrl+L / Ctrl+R - kept in the index, the file is never changed) and Delete (the Delete key): after you
// confirm, it goes to the Recycle Bin, with Undo (Ctrl+Z) for a few seconds - see Removals.cs.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace HallowPhotos
{
    public class Viewer : Window
    {
        readonly Engine E; readonly List<Item> items; int index;
        readonly Grid stage = new Grid(); TextBlock title, info; MediaElement media; Button playBtn, leftBtn, rightBtn, delBtn, folderBtn;
        Grid overlay; Border undoBar; TextBlock undoText; Removal pending; int pendingAt; readonly DispatcherTimer undoTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(10) };
        Action confirmAction;
        Brush Res(string k) { return (Brush)FindResource(k); }
        Library Lib { get { return E.Lib; } }

        public Viewer(Engine e, List<Item> list, int at)
        {
            E = e; items = list.ToList(); index = Math.Max(0, Math.Min(items.Count - 1, at));
            Title = "Hallow Photos"; Width = 1100; Height = 760; MinWidth = 480; MinHeight = 360; WindowStartupLocation = WindowStartupLocation.CenterOwner;
            Background = Res("Bg"); Foreground = Res("Text"); FontFamily = new FontFamily("Segoe UI"); FontSize = 12.5;
            try { Icon = Program.AppIcon(); } catch { }
            Content = Build(); Look.Track(this);
            PreviewKeyDown += (s, ev) =>
            {
                var ctrl = (Keyboard.Modifiers & ModifierKeys.Control) != 0;
                if (overlay.Visibility == Visibility.Visible)
                {
                    if (ev.Key == Key.Escape) { HideConfirm(); ev.Handled = true; }
                    else if (ev.Key == Key.Enter && confirmAction != null) { var a = confirmAction; HideConfirm(); a(); ev.Handled = true; }
                    return;
                }
                if (ctrl && ev.Key == Key.Z) { UndoDelete(); ev.Handled = true; }
                else if (ctrl && ev.Key == Key.R) { Turn(90); ev.Handled = true; }
                else if (ctrl && ev.Key == Key.L) { Turn(-90); ev.Handled = true; }
                else if (ev.Key == Key.Delete) { AskDelete(); ev.Handled = true; }
            };
            KeyDown += (s, ev) =>
            {
                if (ev.Key == Key.Left) Go(-1); else if (ev.Key == Key.Right) Go(1); else if (ev.Key == Key.Escape) Close();
                else if (ev.Key == Key.Space && media != null) { Toggle(); ev.Handled = true; }
            };
            undoTimer.Tick += (s, ev) => CommitPending();
            Closed += (s, ev) => { StopMedia(); CommitPending(); };
            ShowItem();
        }
        Button Ghost(string label, string tip = null, bool iconOnly = false)
        {
            var b = new Button { Content = label, Style = (Style)FindResource("Ghost"), Margin = new Thickness(0, 0, 4, 0) };
            if (iconOnly) { b.Tag = "icon"; b.ToolTip = tip ?? label; b.Padding = new Thickness(9, 7, 9, 7); }
            return b;
        }
        UIElement Build()
        {
            var dp = new DockPanel();
            var top = new DockPanel { Margin = new Thickness(18, 12, 12, 8) }; DockPanel.SetDock(top, Dock.Top);
            var close = new Button { Content = "Close", Style = (Style)FindResource("Ghost") }; close.Click += (s, e) => Close(); DockPanel.SetDock(close, Dock.Right); top.Children.Add(close);
            folderBtn = Ghost("Show in folder"); DockPanel.SetDock(folderBtn, Dock.Right); top.Children.Add(folderBtn);
            folderBtn.Click += (s, e) => { if (Snap.On || items.Count == 0) return; try { Process.Start("explorer.exe", "/select,\"" + Lib.Index.Full(items[index]) + "\""); } catch { } };
            playBtn = Ghost("Pause"); playBtn.Visibility = Visibility.Collapsed; DockPanel.SetDock(playBtn, Dock.Right); top.Children.Add(playBtn);
            playBtn.Click += (s, e) => Toggle();
            // 1.1: delete and turn (quiet icon buttons; the confirm has the one accent action)
            delBtn = Ghost("Delete", "Delete - to the Recycle Bin (Delete key)", true); DockPanel.SetDock(delBtn, Dock.Right); top.Children.Add(delBtn);
            delBtn.Click += (s, e) => AskDelete();
            rightBtn = Ghost("Rotate right", "Turn right (Ctrl+R)", true); DockPanel.SetDock(rightBtn, Dock.Right); top.Children.Add(rightBtn);
            rightBtn.Click += (s, e) => Turn(90);
            leftBtn = Ghost("Rotate left", "Turn left (Ctrl+L)", true); DockPanel.SetDock(leftBtn, Dock.Right); top.Children.Add(leftBtn);
            leftBtn.Click += (s, e) => Turn(-90);
            var tsp = new StackPanel { Margin = new Thickness(0, 0, 8, 0) };
            title = new TextBlock { FontSize = 16, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis };
            info = new TextBlock { Foreground = Res("Muted"), FontSize = 11.5, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 2, 0, 0) };
            tsp.Children.Add(title); tsp.Children.Add(info); top.Children.Add(tsp);
            dp.Children.Add(top);
            var host = new Grid { Margin = new Thickness(12, 0, 12, 12) };
            host.Children.Add(new Border { Background = Res("Panel"), CornerRadius = new CornerRadius(10), Child = stage, ClipToBounds = true });
            var prev = Arrow("chevron-left", HorizontalAlignment.Left); prev.MouseLeftButtonUp += (s, e) => Go(-1);
            var next = Arrow("chevron-right", HorizontalAlignment.Right); next.MouseLeftButtonUp += (s, e) => Go(1);
            host.Children.Add(prev); host.Children.Add(next);
            // the "Moved to the Recycle Bin - Undo" bar
            undoText = new TextBlock { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0, 12, 0), TextTrimming = TextTrimming.CharacterEllipsis };
            var undo = Ghost("Undo", "Put it back (Ctrl+Z)"); undo.Margin = new Thickness(0); undo.Click += (s, e) => UndoDelete();
            var ub = new DockPanel(); DockPanel.SetDock(undo, Dock.Right); ub.Children.Add(undo); ub.Children.Add(undoText);
            undoBar = new Border { Background = Res("PanelHi"), CornerRadius = new CornerRadius(8), Padding = new Thickness(12, 4, 4, 4), Child = ub, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(16, 0, 16, 16), MaxWidth = 460, Visibility = Visibility.Collapsed };
            host.Children.Add(undoBar);
            dp.Children.Add(host);
            // the confirm (drawn over the whole viewer)
            overlay = new Grid { Visibility = Visibility.Collapsed };
            overlay.Children.Add(new Border { Background = Res("Bg"), Opacity = 0.72 });
            var root = new Grid(); root.Children.Add(dp); root.Children.Add(overlay);
            return root;
        }
        Border Arrow(string icon, HorizontalAlignment side)
        {
            var b = new Border { Width = 44, Height = 44, CornerRadius = new CornerRadius(22), Background = new SolidColorBrush(Color.FromArgb(0x80, 0x10, 0x0C, 0x16)), HorizontalAlignment = side, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(14), Cursor = Cursors.Hand };
            b.Child = Icons.Make(icon, 16, Brushes.White); b.Opacity = 0.75; b.MouseEnter += (s, e) => b.Opacity = 1; b.MouseLeave += (s, e) => b.Opacity = 0.75;
            return b;
        }
        void Go(int d) { var n = index + d; if (n < 0 || n >= items.Count) return; index = n; ShowItem(); }
        void StopMedia() { if (media != null) { try { media.Stop(); media.Close(); } catch { } media = null; } playBtn.Visibility = Visibility.Collapsed; }
        void Toggle() { if (media == null) return; if ((string)playBtn.Content == "Pause") { media.Pause(); playBtn.Content = "Play"; } else { media.Play(); playBtn.Content = "Pause"; } }
        public void ShowItem()
        {
            StopMedia(); stage.Children.Clear();
            var empty = items.Count == 0;
            leftBtn.IsEnabled = rightBtn.IsEnabled = delBtn.IsEnabled = folderBtn.IsEnabled = !empty;
            if (empty) { title.Text = "Nothing left here"; info.Text = ""; stage.Children.Add(Message("The last one went to the Recycle Bin.")); return; }
            var it = items[index]; var file = Lib.Index.Full(it);
            leftBtn.Visibility = rightBtn.Visibility = it.Type == "video" ? Visibility.Collapsed : Visibility.Visible;
            title.Text = MainWindow.MonthTitle(it.Taken).Split(' ')[0] + " " + it.Taken.Day + ", " + it.Taken.Year + "  ·  " + it.Taken.ToString("HH:mm");
            var parts = new List<string> { it.Name, MainWindow.Size(it.Size) };
            if (it.W > 0) parts.Add(it.Rot == 90 || it.Rot == 270 ? it.H + " x " + it.W : it.W + " x " + it.H);   // as it's shown
            if (it.Lat.HasValue) parts.Add(it.Lat.Value.ToString("0.#####", CultureInfo.InvariantCulture) + ", " + it.Lon.Value.ToString("0.#####", CultureInfo.InvariantCulture));
            if (it.Album != null) parts.Add(it.Album);
            if (it.Dev != null) parts.Add("from " + it.Dev);
            parts.Add((index + 1) + " of " + items.Count);
            info.Text = string.Join("  ·  ", parts);
            if (it.Type == "video" && !Snap.On)
            {
                media = new MediaElement { Source = new Uri(file), LoadedBehavior = MediaState.Manual, UnloadedBehavior = MediaState.Close, Stretch = Stretch.Uniform };
                media.MediaFailed += (s, e) => { stage.Children.Clear(); stage.Children.Add(Message("Windows can't play this video here - Show in folder opens it in your usual player.")); };
                stage.Children.Add(media); media.Play(); playBtn.Content = "Pause"; playBtn.Visibility = Visibility.Visible;
                return;
            }
            var px = (int)Math.Min(3000, Math.Max(1200, SystemParameters.PrimaryScreenWidth * 1.25));
            var src = it.Type == "video" ? Thumbs.Load(it.Id) : Thumbs.Turn(Thumbs.Decode(file, it.W > 0 && it.W < px ? it.W : px), it.Rot);
            if (src == null) { stage.Children.Add(Message(Path.GetExtension(file).ToLowerInvariant().StartsWith(".hei") ? "Windows needs its HEIF extension to show HEIC photos - the file is safe in your library." : "This one can't be shown here - the file is safe in your library.")); return; }
            var img = new Image { Source = src, Stretch = Stretch.Uniform, Margin = new Thickness(8) }; RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
            stage.Children.Add(img);
            if (it.Type == "video") stage.Children.Add(new Border { Width = 64, Height = 64, CornerRadius = new CornerRadius(32), Background = new SolidColorBrush(Color.FromArgb(0x99, 0x10, 0x0C, 0x16)), Child = Icons.Make("play", 22, Brushes.White) });
        }
        UIElement Message(string text) { return new TextBlock { Text = text, Foreground = Res("Muted"), TextWrapping = TextWrapping.Wrap, MaxWidth = 380, TextAlignment = TextAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }; }

        // ---- 1.1: turn
        void Turn(int delta)
        {
            if (items.Count == 0) return;
            var it = items[index];
            if (Removals.Rotate(Lib, it, delta)) { E.Edited(); ShowItem(); }
        }

        // ---- 1.1: delete - a confirm, then Removals.Remove (held for Undo), then the Recycle Bin when the Undo bar goes
        void ShowConfirm(string head, string body, string okLabel, Action ok)
        {
            while (overlay.Children.Count > 1) overlay.Children.RemoveAt(1);
            var card = new Border { Background = Res("Panel"), CornerRadius = new CornerRadius(10), Padding = new Thickness(22, 20, 22, 18), MaxWidth = 420, Margin = new Thickness(24), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            var sp = new StackPanel();
            sp.Children.Add(new TextBlock { Text = head, FontSize = 16, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap });
            sp.Children.Add(new TextBlock { Text = body, Foreground = Res("Muted"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 18), LineHeight = 18 });
            var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            var cancel = Ghost(ok == null ? "OK" : "Cancel"); cancel.Click += (s, e) => HideConfirm(); row.Children.Add(cancel);
            if (ok != null)
            {
                var go = new Button { Content = okLabel, Style = (Style)FindResource("Accent"), Margin = new Thickness(4, 0, 0, 0) };
                go.Click += (s, e) => { HideConfirm(); ok(); }; row.Children.Add(go);
            }
            sp.Children.Add(row); card.Child = sp; overlay.Children.Add(card);
            confirmAction = ok; overlay.Visibility = Visibility.Visible;
        }
        void HideConfirm() { overlay.Visibility = Visibility.Collapsed; confirmAction = null; }
        public void AskDelete()
        {
            if (items.Count == 0) return;
            var it = items[index];
            if (!Removals.CanDelete(Lib))
            {
                ShowConfirm("No Recycle Bin on this drive", "Your library is on a drive without a Recycle Bin (a network share or a USB drive), so deleting here would be for good. Hallow Photos doesn't do that - remove it in File Explorer if you're sure.", null, null);
                return;
            }
            var what = it.Type == "video" ? "video" : "photo";
            var both = Removals.WithPair(Lib, it).Count > 1;
            var body = "It leaves your library on this PC" + (both ? " together with its Live " + (it.Type == "video" ? "photo" : "video") : "") + ". The copy on your phone isn't touched. You can Undo for a few seconds, or restore it from the Recycle Bin later.";
            if (!string.IsNullOrWhiteSpace(E.S.NasDir) && E.S.NasMirrorDeletes) body += " Mirror removals is on, so its NAS copy is moved into \"" + Nas.RemovedFolder + "\" on the NAS.";
            ShowConfirm("Move this " + what + " to the Recycle Bin?", body, "Move to Recycle Bin", () => DoDelete(it));
        }
        void DoDelete(Item it)
        {
            CommitPending();   // the one before can't be undone any more: it goes now
            var gone = Removals.WithPair(Lib, it);
            var r = Removals.Remove(Lib, it); if (r == null) return;
            StopMedia();
            pendingAt = index; pending = r;
            foreach (var g in gone) items.Remove(g);
            if (index >= items.Count) index = Math.Max(0, items.Count - 1);
            undoText.Text = (gone.Count > 1 ? "Moved 2 files" : it.Type == "video" ? "Video moved" : "Photo moved") + " to the Recycle Bin";
            undoBar.Visibility = Visibility.Visible;
            if (!Snap.On) { undoTimer.Stop(); undoTimer.Start(); }
            E.Edited(); ShowItem();
        }
        public void UndoDelete()
        {
            var r = pending; if (r == null) return;
            pending = null; undoTimer.Stop(); undoBar.Visibility = Visibility.Collapsed;
            if (!Removals.Undo(Lib, r)) return;
            var at = Math.Min(pendingAt, items.Count);
            items.InsertRange(at, r.Items.Where(x => Lib.Index.ById(x.Id) != null && !items.Contains(x)).OrderByDescending(x => x.Type != "video"));
            index = Math.Min(at, items.Count - 1);
            E.Edited(); ShowItem();
        }
        void CommitPending()
        {
            undoTimer.Stop();
            var r = pending; pending = null; undoBar.Visibility = Visibility.Collapsed;
            if (r == null || Snap.On) return;
            try { Removals.Commit(Lib, r); } catch { }
        }

        // ---- developer pictures (--snap): the confirm, the Undo bar and a turned photo
        public void SnapConfirm() { AskDelete(); }
        public void SnapDelete() { HideConfirm(); if (items.Count > 0) DoDelete(items[index]); }
        public void SnapUndo() { UndoDelete(); }
        public void SnapTurn(int d) { Turn(d); }
    }
}
