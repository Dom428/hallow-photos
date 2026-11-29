// Hallow Photos - the viewer: one photo (decoded to the screen's size, turned upright) or video (Windows' own player - the codecs
// Windows has), with left / right for the next one, the date, size, pixels and - when the camera saved one - the place as coordinates.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace HallowPhotos
{
    public class Viewer : Window
    {
        readonly Engine E; readonly List<Item> items; int index;
        readonly Grid stage = new Grid(); TextBlock title, info; MediaElement media; Button playBtn;
        Brush Res(string k) { return (Brush)FindResource(k); }

        public Viewer(Engine e, List<Item> list, int at)
        {
            E = e; items = list; index = Math.Max(0, Math.Min(list.Count - 1, at));
            Title = "Hallow Photos"; Width = 1100; Height = 760; MinWidth = 480; MinHeight = 360; WindowStartupLocation = WindowStartupLocation.CenterOwner;
            Background = Res("Bg"); Foreground = Res("Text"); FontFamily = new FontFamily("Segoe UI"); FontSize = 12.5;
            try { Icon = Program.AppIcon(); } catch { }
            Content = Build(); Look.Track(this);
            KeyDown += (s, ev) =>
            {
                if (ev.Key == Key.Left) Go(-1); else if (ev.Key == Key.Right) Go(1); else if (ev.Key == Key.Escape) Close();
                else if (ev.Key == Key.Space && media != null) { Toggle(); ev.Handled = true; }
            };
            Closed += (s, ev) => StopMedia();
            ShowItem();
        }
        UIElement Build()
        {
            var dp = new DockPanel();
            var top = new DockPanel { Margin = new Thickness(18, 12, 12, 8) }; DockPanel.SetDock(top, Dock.Top);
            var close = new Button { Content = "Close", Style = (Style)FindResource("Ghost") }; close.Click += (s, e) => Close(); DockPanel.SetDock(close, Dock.Right); top.Children.Add(close);
            var folder = new Button { Content = "Show in folder", Style = (Style)FindResource("Ghost"), Margin = new Thickness(0, 0, 4, 0) }; DockPanel.SetDock(folder, Dock.Right); top.Children.Add(folder);
            folder.Click += (s, e) => { if (Snap.On) return; try { Process.Start("explorer.exe", "/select,\"" + E.Lib.Index.Full(items[index]) + "\""); } catch { } };
            playBtn = new Button { Content = "Pause", Style = (Style)FindResource("Ghost"), Margin = new Thickness(0, 0, 4, 0), Visibility = Visibility.Collapsed }; DockPanel.SetDock(playBtn, Dock.Right); top.Children.Add(playBtn);
            playBtn.Click += (s, e) => Toggle();
            var tsp = new StackPanel();
            title = new TextBlock { FontSize = 16, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis };
            info = new TextBlock { Foreground = Res("Muted"), FontSize = 11.5, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 2, 0, 0) };
            tsp.Children.Add(title); tsp.Children.Add(info); top.Children.Add(tsp);
            dp.Children.Add(top);
            var host = new Grid { Margin = new Thickness(12, 0, 12, 12) };
            host.Children.Add(new Border { Background = Res("Panel"), CornerRadius = new CornerRadius(10), Child = stage, ClipToBounds = true });
            var prev = Arrow("chevron-left", HorizontalAlignment.Left); prev.MouseLeftButtonUp += (s, e) => Go(-1);
            var next = Arrow("chevron-right", HorizontalAlignment.Right); next.MouseLeftButtonUp += (s, e) => Go(1);
            host.Children.Add(prev); host.Children.Add(next);
            dp.Children.Add(host);
            return dp;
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
            var it = items[index]; var file = E.Lib.Index.Full(it);
            title.Text = MainWindow.MonthTitle(it.Taken).Split(' ')[0] + " " + it.Taken.Day + ", " + it.Taken.Year + "  ·  " + it.Taken.ToString("HH:mm");
            var parts = new List<string> { it.Name, MainWindow.Size(it.Size) };
            if (it.W > 0) parts.Add(it.W + " x " + it.H);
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
            var src = it.Type == "video" ? Thumbs.Load(it.Id) : Thumbs.Decode(file, it.W > 0 && it.W < px ? it.W : px);
            if (src == null) { stage.Children.Add(Message(Path.GetExtension(file).ToLowerInvariant().StartsWith(".hei") ? "Windows needs its HEIF extension to show HEIC photos - the file is safe in your library." : "This one can't be shown here - the file is safe in your library.")); return; }
            var img = new Image { Source = src, Stretch = Stretch.Uniform, Margin = new Thickness(8) }; RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
            stage.Children.Add(img);
            if (it.Type == "video") stage.Children.Add(new Border { Width = 64, Height = 64, CornerRadius = new CornerRadius(32), Background = new SolidColorBrush(Color.FromArgb(0x99, 0x10, 0x0C, 0x16)), Child = Icons.Make("play", 22, Brushes.White) });
        }
        UIElement Message(string text) { return new TextBlock { Text = text, Foreground = Res("Muted"), TextWrapping = TextWrapping.Wrap, MaxWidth = 380, TextAlignment = TextAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }; }
    }
}
