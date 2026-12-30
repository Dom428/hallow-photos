// Hallow Photos - the viewer: one photo (decoded to the screen's size, turned upright) or video (Windows' own player - the codecs
// Windows has), with left / right for the next one, the date, size, pixels and - when the camera saved one - the place as coordinates.
// 1.1: turn a photo left / right (Ctrl+L / Ctrl+R - kept in the index, the file is never changed).
// 1.2: the heart (F), Add to album, Crop (C - saves a cropped COPY next to it, never over the original) and Delete (the Delete key):
// after you confirm, it goes to Trash for 30 days (Trash.cs), with Undo (Ctrl+Z) right here.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace HallowPhotos
{
    public class Viewer : Window
    {
        readonly Engine E; readonly List<Item> items; int index;
        readonly Grid stage = new Grid(); TextBlock title, info; MediaElement media; Button playBtn, leftBtn, rightBtn, delBtn, folderBtn, favBtn, albumBtn, cropBtn, closeBtn;
        Grid overlay; Border undoBar; TextBlock undoText; List<TrashEntry> pending; int pendingAt; readonly DispatcherTimer undoTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(10) };
        Action confirmAction;
        Brush Res(string k) { return (Brush)FindResource(k); }
        Brush AccentFill { get { return MainWindow.Current != null ? MainWindow.Current.Res("AccentFill") : Res("Text"); } }
        Library Lib { get { return E.Lib; } }
        public Item Current { get { return items.Count == 0 ? null : items[index]; } }
        public int Count { get { return items.Count; } }

        public Viewer(Engine e, List<Item> list, int at)
        {
            E = e; items = list.ToList(); index = Math.Max(0, Math.Min(items.Count - 1, at));
            Title = "Hallow Photos"; Width = 1100; Height = 760; MinWidth = 480; MinHeight = 360; WindowStartupLocation = WindowStartupLocation.CenterOwner;
            Background = Res("Bg"); Foreground = Res("Text"); FontFamily = new FontFamily("Segoe UI"); FontSize = 12.5;
            try { Icon = Program.AppIcon(); } catch { }
            Content = Build(); Look.Track(this);
            PreviewKeyDown += (s, ev) => OnKey(ev);
            KeyDown += (s, ev) =>
            {
                if (ev.Key == Key.Left) Go(-1); else if (ev.Key == Key.Right) Go(1); else if (ev.Key == Key.Escape) { if (cropping) EndCrop(); else Close(); }
                else if (ev.Key == Key.Space && media != null) { Toggle(); ev.Handled = true; }
            };
            undoTimer.Tick += (s, ev) => { undoTimer.Stop(); pending = null; undoBar.Visibility = Visibility.Collapsed; };
            Closed += (s, ev) => StopMedia();
            ShowItem();
        }
        public void OnKey(KeyEventArgs ev)
        {
            var ctrl = (Keyboard.Modifiers & ModifierKeys.Control) != 0;
            if (overlay.Visibility == Visibility.Visible)
            {
                if (ev.Key == Key.Escape) { HideConfirm(); ev.Handled = true; }
                else if (ev.Key == Key.Enter && confirmAction != null) { var a = confirmAction; HideConfirm(); a(); ev.Handled = true; }
                return;
            }
            if (cropping) { if (ev.Key == Key.Enter) { SaveCrop(); ev.Handled = true; } return; }
            if (ctrl && ev.Key == Key.Z) { UndoDelete(); ev.Handled = true; }
            else if (ctrl && ev.Key == Key.R) { Turn(90); ev.Handled = true; }
            else if (ctrl && ev.Key == Key.L) { Turn(-90); ev.Handled = true; }
            else if (!ctrl && ev.Key == Key.F) { ToggleFav(); ev.Handled = true; }
            else if (!ctrl && ev.Key == Key.C) { StartCrop(); ev.Handled = true; }
            else if (ev.Key == Key.Delete) { AskDelete(); ev.Handled = true; }
        }
        Button Ghost(string label, string tip = null, bool iconOnly = false)
        {
            var b = new Button { Content = label, Style = (Style)FindResource("Ghost"), Margin = new Thickness(0, 0, 4, 0) };
            if (iconOnly) { b.Tag = "icon"; b.ToolTip = tip ?? label; b.Padding = new Thickness(9, 7, 9, 7); }
            return b;
        }
        DockPanel top, cropTop; WrapPanel aspects;
        UIElement Build()
        {
            var dp = new DockPanel();
            top = new DockPanel { Margin = new Thickness(18, 12, 12, 8) }; DockPanel.SetDock(top, Dock.Top);
            closeBtn = new Button { Content = "Close", Style = (Style)FindResource("Ghost") }; closeBtn.Click += (s, e) => Close(); DockPanel.SetDock(closeBtn, Dock.Right); top.Children.Add(closeBtn);
            folderBtn = Ghost("Show in folder", "Show in folder", true); DockPanel.SetDock(folderBtn, Dock.Right); top.Children.Add(folderBtn);
            folderBtn.Click += (s, e) => { if (Snap.On || items.Count == 0) return; try { Process.Start("explorer.exe", "/select,\"" + Lib.Index.Full(items[index]) + "\""); } catch { } };
            playBtn = Ghost("Pause"); playBtn.Visibility = Visibility.Collapsed; DockPanel.SetDock(playBtn, Dock.Right); top.Children.Add(playBtn);
            playBtn.Click += (s, e) => Toggle();
            // quiet icon buttons; the confirm and the crop have the one accent action
            delBtn = Ghost("Delete", "Move to Trash (Delete)", true); DockPanel.SetDock(delBtn, Dock.Right); top.Children.Add(delBtn);
            delBtn.Click += (s, e) => AskDelete();
            cropBtn = Ghost("Crop", "Crop - saves a copy (C)", true); DockPanel.SetDock(cropBtn, Dock.Right); top.Children.Add(cropBtn);
            cropBtn.Click += (s, e) => StartCrop();
            rightBtn = Ghost("Rotate right", "Turn right (Ctrl+R)", true); DockPanel.SetDock(rightBtn, Dock.Right); top.Children.Add(rightBtn);
            rightBtn.Click += (s, e) => Turn(90);
            leftBtn = Ghost("Rotate left", "Turn left (Ctrl+L)", true); DockPanel.SetDock(leftBtn, Dock.Right); top.Children.Add(leftBtn);
            leftBtn.Click += (s, e) => Turn(-90);
            albumBtn = Ghost("Add to album", "Add to an album", true); DockPanel.SetDock(albumBtn, Dock.Right); top.Children.Add(albumBtn);
            albumBtn.Click += (s, e) => PickAlbum();
            favBtn = Ghost("Favourite", "Favourite (F)", true); DockPanel.SetDock(favBtn, Dock.Right); top.Children.Add(favBtn);
            favBtn.Click += (s, e) => ToggleFav();
            var tsp = new StackPanel { Margin = new Thickness(0, 0, 8, 0) };
            title = new TextBlock { FontSize = 16, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis };
            info = new TextBlock { Foreground = Res("Muted"), FontSize = 11.5, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 2, 0, 0) };
            tsp.Children.Add(title); tsp.Children.Add(info); top.Children.Add(tsp);
            dp.Children.Add(top);
            // the crop bar (instead of the top bar while cropping)
            cropTop = new DockPanel { Margin = new Thickness(18, 12, 12, 8), Visibility = Visibility.Collapsed }; DockPanel.SetDock(cropTop, Dock.Top);
            var save = new Button { Content = "Save a copy", Style = (Style)FindResource("Accent"), Margin = new Thickness(4, 0, 0, 0), ToolTip = "A new photo next to this one (Enter) - the original stays as it is" }; save.Click += (s, e) => SaveCrop(); DockPanel.SetDock(save, Dock.Right); cropTop.Children.Add(save);
            var cancel = Ghost("Cancel"); cancel.Click += (s, e) => EndCrop(); DockPanel.SetDock(cancel, Dock.Right); cropTop.Children.Add(cancel);
            aspects = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };
            foreach (var a in new[] { new[] { "0", "Free" }, new[] { "1", "Square" }, new[] { "1.3333", "4:3" }, new[] { "1.7778", "16:9" } })
            {
                var k = double.Parse(a[0], CultureInfo.InvariantCulture); var b = new SwitchToggle { Content = a[1], Style = (Style)FindResource("Pill"), Margin = new Thickness(0, 0, 4, 0), IsChecked = k == 0 };
                b.Click += (s, e) => { foreach (ToggleButton x in aspects.Children) x.IsChecked = x == b; SetAspect(k); };
                aspects.Children.Add(b);
            }
            var cl = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            cl.Children.Add(new TextBlock { Text = "Crop", FontSize = 16, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 14, 0) });
            cl.Children.Add(aspects); cropTop.Children.Add(cl);
            dp.Children.Add(cropTop);
            var host = new Grid { Margin = new Thickness(12, 0, 12, 12) };
            host.Children.Add(new Border { Background = Res("Panel"), CornerRadius = new CornerRadius(20), Child = stage, ClipToBounds = true });
            prev = Arrow("chevron-left", HorizontalAlignment.Left); prev.MouseLeftButtonUp += (s, e) => Go(-1);
            next = Arrow("chevron-right", HorizontalAlignment.Right); next.MouseLeftButtonUp += (s, e) => Go(1);
            host.Children.Add(prev); host.Children.Add(next);
            // the "Moved to Trash - Undo" bar
            undoText = new TextBlock { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0, 12, 0), TextTrimming = TextTrimming.CharacterEllipsis };
            undoBtn = Ghost("Undo", "Put it back (Ctrl+Z)"); undoBtn.Margin = new Thickness(0); undoBtn.Click += (s, e) => UndoDelete();
            var ub = new DockPanel(); DockPanel.SetDock(undoBtn, Dock.Right); ub.Children.Add(undoBtn); ub.Children.Add(undoText);
            undoBar = new Border { Background = Res("PanelHi"), CornerRadius = new CornerRadius(12), Padding = new Thickness(12, 4, 4, 4), Child = ub, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(16, 0, 16, 16), MaxWidth = 460, Visibility = Visibility.Collapsed };
            host.Children.Add(undoBar);
            dp.Children.Add(host);
            overlay = new Grid { Visibility = Visibility.Collapsed };
            overlay.Children.Add(new Border { Background = Res("Bg"), Opacity = 0.72 });
            var root = new Grid(); root.Children.Add(dp); root.Children.Add(overlay);
            return root;
        }
        Border prev, next; Button undoBtn;
        Border Arrow(string icon, HorizontalAlignment side)
        {
            var b = new Border { Width = 44, Height = 44, CornerRadius = new CornerRadius(22), Background = new SolidColorBrush(Color.FromArgb(0x80, 0x10, 0x12, 0x16)), HorizontalAlignment = side, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(14), Cursor = Cursors.Hand };
            b.Child = Icons.Make(icon, 16, Brushes.White); b.Opacity = 0.75; b.MouseEnter += (s, e) => b.Opacity = 1; b.MouseLeave += (s, e) => b.Opacity = 0.75;
            return b;
        }
        void Go(int d) { if (cropping) return; var n = index + d; if (n < 0 || n >= items.Count) return; index = n; ShowItem(); }
        void StopMedia() { if (media != null) { try { media.Stop(); media.Close(); } catch { } media = null; } playBtn.Visibility = Visibility.Collapsed; }
        void Toggle() { if (media == null) return; if ((string)playBtn.Content == "Pause") { media.Pause(); playBtn.Content = "Play"; } else { media.Play(); playBtn.Content = "Pause"; } }
        Image shown;
        void HeartLook(Item it) { favBtn.Content = "Favourite"; favBtn.ToolTip = it.Fav ? "Unfavourite (F)" : "Favourite (F)"; favBtn.Foreground = it.Fav ? AccentFill : Res("Text"); }
        // 1.3: a heart set from the phone (the family pipe) while this photo is open - only the button changes, a playing video goes on
        public void RefreshHeart() { if (items.Count > 0) HeartLook(items[index]); }
        // 1.4: photos moved to Trash from the phone while they're open here: they leave this viewer as if you'd deleted them (not in the
        // middle of a crop - that one goes when the crop is done or cancelled and you move on)
        public void DropTrashed()
        {
            if (items.Count == 0 || cropping) return;
            var trashed = new HashSet<string>(Lib.Trash.List().Select(e => e.It.Id)); var cur = items[index];
            if (items.RemoveAll(i => trashed.Contains(i.Id) && Lib.Index.ById(i.Id) == null) == 0) return;
            var at = items.IndexOf(cur); if (at >= 0) { index = at; return; }
            HideConfirm(); index = Math.Max(0, Math.Min(index, items.Count - 1)); ShowItem();
        }
        public void ShowItem()
        {
            StopMedia(); stage.Children.Clear(); shown = null;
            var empty = items.Count == 0;
            leftBtn.IsEnabled = rightBtn.IsEnabled = delBtn.IsEnabled = folderBtn.IsEnabled = favBtn.IsEnabled = albumBtn.IsEnabled = cropBtn.IsEnabled = !empty;
            if (empty) { title.Text = "Nothing left here"; info.Text = ""; stage.Children.Add(Message("The last one went to Trash - Undo, or restore it from Library > More > Trash.")); return; }
            var it = items[index]; var file = Lib.Index.Full(it);
            leftBtn.Visibility = rightBtn.Visibility = cropBtn.Visibility = it.Type == "video" ? Visibility.Collapsed : Visibility.Visible;
            HeartLook(it);
            title.Text = MainWindow.MonthTitle(it.Taken).Split(' ')[0] + " " + it.Taken.Day + ", " + it.Taken.Year + "  ·  " + it.Taken.ToString("HH:mm");
            var parts = new List<string> { it.Name, MainWindow.Size(it.Size) };
            if (it.W > 0) parts.Add(it.Rot == 90 || it.Rot == 270 ? it.H + " x " + it.W : it.W + " x " + it.H);   // as it's shown
            if (it.Lat.HasValue) parts.Add(it.Lat.Value.ToString("0.#####", CultureInfo.InvariantCulture) + ", " + it.Lon.Value.ToString("0.#####", CultureInfo.InvariantCulture));
            if (it.Album != null) parts.Add(it.Album);
            var own = E.Albums.Containing(it.Id); if (own.Count > 0) parts.Add(own.Count == 1 ? own[0].Name : own.Count + " albums");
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
            if (src == null) { stage.Children.Add(Message(System.IO.Path.GetExtension(file).ToLowerInvariant().StartsWith(".hei") ? "Windows needs its HEIF extension to show HEIC photos - the file is safe in your library." : "This one can't be shown here - the file is safe in your library.")); return; }
            var img = new Image { Source = src, Stretch = Stretch.Uniform, Margin = new Thickness(8) }; RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
            shown = img;
            stage.Children.Add(img);
            if (it.Type == "video") stage.Children.Add(new Border { Width = 64, Height = 64, CornerRadius = new CornerRadius(32), Background = new SolidColorBrush(Color.FromArgb(0x99, 0x10, 0x12, 0x16)), Child = Icons.Make("play", 22, Brushes.White) });
        }
        UIElement Message(string text) { return new TextBlock { Text = text, Foreground = Res("Muted"), TextWrapping = TextWrapping.Wrap, MaxWidth = 380, TextAlignment = TextAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }; }

        // ---- 1.1: turn
        void Turn(int delta)
        {
            if (items.Count == 0 || cropping) return;
            var it = items[index];
            if (Removals.Rotate(Lib, it, delta)) { E.Edited(); ShowItem(); }
        }

        // ---- 1.2: the heart and albums
        public void ToggleFav()
        {
            if (items.Count == 0 || cropping) return;
            Moments.ToggleFav(Lib, new List<Item> { items[index] }); E.Edited(); ShowItem();
        }
        void PickAlbum()
        {
            if (items.Count == 0) return;
            var it = items[index]; var mw = MainWindow.Current; if (mw == null) return;
            var list = new List<Tuple<string, Action>> { Tuple.Create("New album...", (Action)(() => AskAlbumName(it))) };
            var recent = E.Albums.All.OrderByDescending(a => a.Created).Take(12).ToList();
            if (recent.Count > 0) list.Add(Tuple.Create("-", (Action)null));
            foreach (var a in recent)
            {
                var al = a; var inIt = a.Items.Contains(it.Id);
                list.Add(Tuple.Create((inIt ? "✓ " : "") + a.Name, (Action)(() => { if (inIt) E.Albums.Remove(al, new[] { it.Id }); else E.Albums.Add(al, new[] { it.Id }); E.Edited(); ShowItem(); })));
            }
            var pop = new Popup { PlacementTarget = albumBtn, Placement = PlacementMode.Bottom, StaysOpen = false, AllowsTransparency = true };
            pop.Child = mw.MenuCard(list, () => pop.IsOpen = false);
            TextElement.SetForeground(pop.Child, Res("Text")); TextElement.SetFontFamily(pop.Child, FontFamily); TextElement.SetFontSize(pop.Child, 12.5);
            pop.IsOpen = true;
        }
        TextBox albumBox;
        void AskAlbumName(Item it)
        {
            while (overlay.Children.Count > 1) overlay.Children.RemoveAt(1);
            var card = new Border { Background = Res("Panel"), CornerRadius = new CornerRadius(18), Padding = new Thickness(22, 20, 22, 18), MaxWidth = 420, Margin = new Thickness(24), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            var sp = new StackPanel();
            sp.Children.Add(new TextBlock { Text = "New album", FontSize = 16, FontWeight = FontWeights.SemiBold });
            sp.Children.Add(new TextBlock { Text = "With this photo in it.", Foreground = Res("Muted"), Margin = new Thickness(0, 6, 0, 0) });
            var box = new TextBox { Style = (Style)FindResource("Field"), Margin = new Thickness(0, 14, 0, 0), MinWidth = 300, MaxLength = 80 }; sp.Children.Add(box); albumBox = box;
            var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 16, 0, 0) };
            var cancel = Ghost("Cancel"); cancel.Click += (s, e) => HideConfirm(); row.Children.Add(cancel);
            var go = new Button { Content = "Make album", Style = (Style)FindResource("Accent"), Margin = new Thickness(4, 0, 0, 0) };
            Action ok = () => { var n = AlbumStore.CleanName(box.Text); if (n == null) return; HideConfirm(); E.Albums.Create(n, new[] { it.Id }, DateTime.Now); E.Edited(); ShowItem(); };
            go.Click += (s, e) => ok(); row.Children.Add(go);
            box.KeyDown += (s, e) => { if (e.Key == Key.Enter) { ok(); e.Handled = true; } };
            sp.Children.Add(row); card.Child = sp; overlay.Children.Add(card);
            confirmAction = null; overlay.Visibility = Visibility.Visible;
            if (!Snap.On) Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() => box.Focus()));
        }

        // ---- 1.2: crop - a box over the photo (drag it or its corners), saved as a new photo next to the original
        bool cropping; Rect crop = new Rect(0, 0, 1, 1); double aspect; Canvas cropLayer;
        public bool Cropping { get { return cropping; } }
        public Rect CropBox { get { return crop; } set { crop = value; DrawCrop(); } }
        public void StartCrop()
        {
            if (items.Count == 0 || cropping || !Edits.CanCrop(items[index]) || shown == null) return;
            cropping = true; top.Visibility = Visibility.Collapsed; cropTop.Visibility = Visibility.Visible; prev.Visibility = next.Visibility = Visibility.Collapsed;
            foreach (ToggleButton x in aspects.Children) x.IsChecked = (string)x.Content == "Free";
            aspect = 0; crop = new Rect(0.08, 0.08, 0.84, 0.84);
            // the photo at its shown size, with the crop box drawn over exactly it
            stage.Children.Remove(shown);
            var host = new Grid { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(18) };
            shown.Margin = new Thickness(0); host.Children.Add(shown);
            cropLayer = new Canvas { Background = Brushes.Transparent, Cursor = Cursors.SizeAll, ClipToBounds = false };
            host.Children.Add(cropLayer); stage.Children.Add(host);
            cropLayer.SizeChanged += (s, e) => DrawCrop();
            cropLayer.MouseLeftButtonDown += (s, e) => { dragFrom = e.GetPosition(cropLayer); dragStart = crop; dragMode = HitMode(dragFrom); cropLayer.CaptureMouse(); e.Handled = true; };
            cropLayer.MouseMove += (s, e) => { var p = e.GetPosition(cropLayer); if (!cropLayer.IsMouseCaptured) { var m = HitMode(p); cropLayer.Cursor = m == 0 ? Cursors.SizeAll : m == 1 || m == 3 ? Cursors.SizeNWSE : Cursors.SizeNESW; return; } Drag(p); };
            cropLayer.MouseLeftButtonUp += (s, e) => cropLayer.ReleaseMouseCapture();
            DrawCrop();
        }
        Point dragFrom; Rect dragStart; int dragMode;   // 0 move, 1..4 corners (top left, top right, bottom right, bottom left)
        double CW { get { return cropLayer != null && cropLayer.ActualWidth > 0 ? cropLayer.ActualWidth : 600; } }
        double CH { get { return cropLayer != null && cropLayer.ActualHeight > 0 ? cropLayer.ActualHeight : 400; } }
        int HitMode(Point p)
        {
            var r = new Rect(crop.X * CW, crop.Y * CH, crop.Width * CW, crop.Height * CH);
            var corners = new[] { r.TopLeft, r.TopRight, r.BottomRight, r.BottomLeft };
            for (int i = 0; i < 4; i++) if (Math.Abs(p.X - corners[i].X) < 18 && Math.Abs(p.Y - corners[i].Y) < 18) return i + 1;
            return 0;
        }
        void Drag(Point p)
        {
            double dx = (p.X - dragFrom.X) / CW, dy = (p.Y - dragFrom.Y) / CH; var r = dragStart;
            if (dragMode == 0) { r.X = Math.Max(0, Math.Min(1 - r.Width, r.X + dx)); r.Y = Math.Max(0, Math.Min(1 - r.Height, r.Y + dy)); }
            else
            {
                double l = r.Left, t = r.Top, rt = r.Right, b = r.Bottom; const double min = 0.05;
                if (dragMode == 1 || dragMode == 4) l = Math.Max(0, Math.Min(rt - min, l + dx)); else rt = Math.Min(1, Math.Max(l + min, rt + dx));
                if (dragMode == 1 || dragMode == 2) t = Math.Max(0, Math.Min(b - min, t + dy)); else b = Math.Min(1, Math.Max(t + min, b + dy));
                r = new Rect(l, t, rt - l, b - t);
                if (aspect > 0)   // keep the shape: the height follows the width, within the photo
                {
                    var hNorm = r.Width * PW / aspect / PH;
                    var room = dragMode == 1 || dragMode == 2 ? r.Bottom : 1 - r.Top;
                    if (hNorm > room) { hNorm = room; r.Width = hNorm * PH * aspect / PW; if (dragMode == 1 || dragMode == 4) r.X = rt - r.Width; }
                    if (dragMode == 1 || dragMode == 2) r.Y = r.Bottom - hNorm;
                    r.Height = hNorm;
                }
            }
            crop = r; DrawCrop();
        }
        void SetAspect(double k)
        {
            aspect = k; if (k <= 0) return;
            var f = Edits.Fit(k, PW, PH); crop = new Rect(f.X + f.Width * 0.05, f.Y + f.Height * 0.05, f.Width * 0.9, f.Height * 0.9); DrawCrop();
        }
        void DrawCrop()
        {
            if (cropLayer == null) return;
            cropLayer.Children.Clear();
            double w = CW, h = CH; var r = new Rect(crop.X * w, crop.Y * h, crop.Width * w, crop.Height * h);
            var dim = new SolidColorBrush(Color.FromArgb(0x99, 0x08, 0x09, 0x0C));
            var dimmed = new Canvas { Width = w, Height = h, ClipToBounds = true, IsHitTestVisible = false }; cropLayer.Children.Add(dimmed);   // the photo outside the box, never past the photo
            Action<double, double, double, double> shade = (x, y, ww, hh) => { if (ww <= 0 || hh <= 0) return; var b = new Rectangle { Width = ww, Height = hh, Fill = dim }; Canvas.SetLeft(b, x); Canvas.SetTop(b, y); dimmed.Children.Add(b); };
            shade(0, 0, w, r.Top); shade(0, r.Bottom, w, h - r.Bottom); shade(0, r.Top, r.Left, r.Height); shade(r.Right, r.Top, w - r.Right, r.Height);
            var frame = new Rectangle { Width = r.Width, Height = r.Height, Stroke = Brushes.White, StrokeThickness = 2 }; Canvas.SetLeft(frame, r.X); Canvas.SetTop(frame, r.Y); cropLayer.Children.Add(frame);
            for (int i = 1; i < 3; i++)   // thirds
            {
                var v = new Rectangle { Width = 1, Height = r.Height, Fill = new SolidColorBrush(Color.FromArgb(0x66, 0xFF, 0xFF, 0xFF)) }; Canvas.SetLeft(v, r.X + r.Width * i / 3); Canvas.SetTop(v, r.Y); cropLayer.Children.Add(v);
                var hz = new Rectangle { Width = r.Width, Height = 1, Fill = new SolidColorBrush(Color.FromArgb(0x66, 0xFF, 0xFF, 0xFF)) }; Canvas.SetLeft(hz, r.X); Canvas.SetTop(hz, r.Y + r.Height * i / 3); cropLayer.Children.Add(hz);
            }
            foreach (var c in new[] { r.TopLeft, r.TopRight, r.BottomRight, r.BottomLeft })
            {
                var k = new Rectangle { Width = 14, Height = 14, Fill = Brushes.White, RadiusX = 3, RadiusY = 3 }; Canvas.SetLeft(k, c.X - 7); Canvas.SetTop(k, c.Y - 7); cropLayer.Children.Add(k);
            }
            var px = Edits.CropPixels(crop, PicW, PicH);
            var lbl = new Border { Background = dim, CornerRadius = new CornerRadius(9), Padding = new Thickness(8, 3, 8, 4), Child = new TextBlock { Text = px.Width + " x " + px.Height, Foreground = Brushes.White, FontSize = 11 } };
            Canvas.SetLeft(lbl, r.X + 8); Canvas.SetTop(lbl, r.Y + 8); cropLayer.Children.Add(lbl);
        }
        double PW { get { return Math.Max(1, PicW); } }   // the photo's own shape (as shown), for keeping a crop square / 4:3 / 16:9
        double PH { get { return Math.Max(1, PicH); } }
        int PicW { get { var it = items[index]; if (it.W <= 0) return shown != null && shown.Source != null ? (int)shown.Source.Width : 0; return it.Rot == 90 || it.Rot == 270 ? it.H : it.W; } }
        int PicH { get { var it = items[index]; if (it.H <= 0) return shown != null && shown.Source != null ? (int)shown.Source.Height : 0; return it.Rot == 90 || it.Rot == 270 ? it.W : it.H; } }
        public void EndCrop()
        {
            if (!cropping) return;
            cropping = false; top.Visibility = Visibility.Visible; cropTop.Visibility = Visibility.Collapsed; prev.Visibility = next.Visibility = Visibility.Visible;
            cropLayer = null; ShowItem();
        }
        public Item SaveCrop()
        {
            if (!cropping) return null;
            string err; var made = Edits.SaveCrop(Lib, E.Albums, items[index], crop, out err);
            EndCrop();
            if (made == null) { ShowConfirm("The crop wasn't saved", err ?? "Something went wrong - the original is untouched.", null, null); return null; }
            items.Insert(index, made); E.Edited(); ShowItem();
            undoText.Text = "Saved a cropped copy - the original is untouched"; undoBtn.Visibility = Visibility.Collapsed; undoBar.Visibility = Visibility.Visible; pending = null;
            if (!Snap.On) { undoTimer.Stop(); undoTimer.Start(); }
            return made;
        }

        // ---- delete: a confirm, then into Trash (30 days), with Undo
        void ShowConfirm(string head, string body, string okLabel, Action ok)
        {
            while (overlay.Children.Count > 1) overlay.Children.RemoveAt(1);
            var card = new Border { Background = Res("Panel"), CornerRadius = new CornerRadius(18), Padding = new Thickness(22, 20, 22, 18), MaxWidth = 420, Margin = new Thickness(24), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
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
        void HideConfirm() { overlay.Visibility = Visibility.Collapsed; confirmAction = null; albumBox = null; }
        public void AskDelete()
        {
            if (items.Count == 0 || cropping) return;
            var it = items[index];
            if (!Removals.CanDelete(Lib))
            {
                ShowConfirm("No Recycle Bin on this drive", "Your library is on a drive without a Recycle Bin (a network share or a USB drive), so deleting here would be for good. Hallow Photos doesn't do that - remove it in File Explorer if you're sure.", null, null);
                return;
            }
            var what = it.Type == "video" ? "video" : "photo";
            var both = Removals.WithPair(Lib, it).Count > 1;
            var body = "It leaves your library on this PC" + (both ? " together with its Live " + (it.Type == "video" ? "photo" : "video") : "") + " and waits in Trash for 30 days - Undo now, or restore it from Library > More > Trash. The copy on your phone isn't touched.";
            if (!string.IsNullOrWhiteSpace(E.S.NasDir) && E.S.NasMirrorDeletes) body += " Mirror removals is on, so when Trash is emptied its NAS copy is moved into \"" + Nas.RemovedFolder + "\" on the NAS.";
            ShowConfirm("Move this " + what + " to Trash?", body, "Move to Trash", () => DoDelete(it));
        }
        void DoDelete(Item it)
        {
            var gone = Removals.WithPair(Lib, it);
            var r = Lib.Trash.Put(new[] { it }, Snap.On ? MainWindow.SnapNow : DateTime.Now); if (r.Count == 0) return;
            StopMedia();
            pendingAt = index; pending = r;
            foreach (var g in gone) items.Remove(g);
            if (index >= items.Count) index = Math.Max(0, items.Count - 1);
            undoText.Text = (gone.Count > 1 ? "Moved 2 files" : it.Type == "video" ? "Video moved" : "Photo moved") + " to Trash";
            undoBtn.Visibility = Visibility.Visible; undoBar.Visibility = Visibility.Visible;
            if (!Snap.On) { undoTimer.Stop(); undoTimer.Start(); }
            E.Edited(); ShowItem();
        }
        public void UndoDelete()
        {
            var r = pending; if (r == null) return;
            pending = null; undoTimer.Stop(); undoBar.Visibility = Visibility.Collapsed;
            if (Lib.Trash.Restore(r) == 0) return;
            var at = Math.Min(pendingAt, items.Count);
            items.InsertRange(at, r.Select(x => x.It).Where(x => Lib.Index.ById(x.Id) != null && !items.Contains(x)).OrderByDescending(x => x.Type != "video"));
            index = Math.Min(at, items.Count - 1);
            E.Edited(); ShowItem();
        }

        // ---- developer pictures (--snap) and tests: the confirm, the Undo bar, a turned photo, the crop, the album name
        public void SnapConfirm() { AskDelete(); }
        public void SnapDelete() { HideConfirm(); if (items.Count > 0) DoDelete(items[index]); }
        public void SnapUndo() { UndoDelete(); }
        public void SnapTurn(int d) { Turn(d); }
        public void SnapCrop(double k) { StartCrop(); if (k > 0) { foreach (ToggleButton x in aspects.Children) x.IsChecked = (string)x.Content == (k == 1 ? "Square" : "16:9"); SetAspect(k); } }
        public void SnapAlbumName(string text) { if (items.Count == 0) return; AskAlbumName(items[index]); if (text != null) albumBox.Text = text; }
        public void SnapHide() { HideConfirm(); }
    }
}
