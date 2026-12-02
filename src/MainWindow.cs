// Hallow Photos - the window: text tabs (Library, Phones, NAS, Settings) in the Hallow modern look, one accent action per page, a slim
// status line at the bottom ("Backing up 12 of 340 from Pixel 8"), and the tray icon. The library is a virtualised timeline (rows of
// thumbnails under month headings, built only for what's on screen), albums (the folders you made in the library) and a date search.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;
using WF = System.Windows.Forms;

namespace HallowPhotos
{
    public class GridRow { public string Head, Sub; public List<Item> Items; public List<AlbumCard> Albums; public double Tile; public List<Item> All; public int Start; }
    public class AlbumCard { public string Name; public int Count; public Item Cover; }

    // one row of the virtualised grid (a month heading, a row of thumbnails or a row of album cards) - built when it scrolls into view
    public class RowView : ContentControl
    {
        public RowView() { DataContextChanged += (s, e) => Build(); }
        void Build()
        {
            var r = DataContext as GridRow; var w = MainWindow.Current; if (r == null || w == null) { Content = null; return; }
            if (r.Head != null)
            {
                var sp = new DockPanel { Margin = new Thickness(0, 18, 0, 8) };
                if (r.Sub != null) { var sub = new TextBlock { Text = r.Sub, Foreground = w.Res("Muted"), FontSize = 11.5, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, 2) }; DockPanel.SetDock(sub, Dock.Right); sp.Children.Add(sub); }
                sp.Children.Add(new TextBlock { Text = r.Head, FontSize = 15, FontWeight = FontWeights.SemiBold, Foreground = w.Res("Text") });
                Content = sp; return;
            }
            var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 6) };
            if (r.Albums != null) foreach (var a in r.Albums) row.Children.Add(w.AlbumTile(a, r.Tile));
            else for (int i = 0; i < r.Items.Count; i++) row.Children.Add(w.Tile(r.Items[i], r.Tile, r.All, r.Start + i));
            Content = row;
        }
    }

    public class MainWindow : Window
    {
        public static MainWindow Current;
        readonly Engine E; PhotosSettings S { get { return E.S; } }
        readonly bool startHidden; bool exiting, toldTray;
        WF.NotifyIcon tray;
        public Brush Res(string k) { return (Brush)FindResource(k); }
        static SolidColorBrush B(string hex) { var h = Look.Pick(hex, Program.LightMap); if (Look.IsLight && (hex == "#6ED28C" || hex == "#F0BE5A")) h = Look.TextAccent(h); return new SolidColorBrush((Color)ColorConverter.ConvertFromString(h)); }

        public MainWindow(Engine engine, bool hidden)
        {
            Current = this; E = engine; startHidden = hidden;
            Title = "Hallow Photos"; Width = Math.Max(MinW, Math.Min(2400, S.WinW)); Height = Math.Max(MinH, Math.Min(1600, S.WinH)); MinWidth = MinW; MinHeight = MinH;
            Background = Res("Bg"); Foreground = Res("Text"); FontFamily = new FontFamily("Segoe UI"); FontSize = 12.5;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            try { Icon = Program.AppIcon(); } catch { }
            Content = Build();
            Look.Track(this);
            KeyDown += (s, e) => { if (e.Key == Key.F && Keyboard.Modifiers == ModifierKeys.Control && search != null) { ShowPage("library"); search.Focus(); e.Handled = true; } };
            if (Snap.On) return;
            var sizeSave = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) }; sizeSave.Tick += (s, e) => { sizeSave.Stop(); if (WindowState == WindowState.Normal) { S.WinW = Math.Round(ActualWidth); S.WinH = Math.Round(ActualHeight); S.Save(); } };
            SizeChanged += (s, e) => { if (IsVisible) { sizeSave.Stop(); sizeSave.Start(); } };
            Closing += (s, e) =>
            {
                if (!exiting && S.TrayOnClose) { e.Cancel = true; Hide(); if (!toldTray) { toldTray = true; tray.ShowBalloonTip(4000, "Hallow Photos", "Still running in the tray, so your phone's photos are organised as they arrive.", WF.ToolTipIcon.None); } }
                else Quit();
            };
            MakeTray();
            E.ShowWindow = () => Dispatcher.BeginInvoke(new Action(ShowFromTray));
            var pending = 0;
            E.Changed += () => { if (Interlocked.Exchange(ref pending, 1) == 0) Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() => { pending = 0; Refresh(); })); };
            Thumbs.Made = id => Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() => ThumbReady(id)));
            Look.WatchSystem(Dispatcher, () => { if (Look.Normalize(S.Look) == Look.Follow) ApplyLook(); });
            if (!startHidden) Show();
            new DispatcherTimer(TimeSpan.FromSeconds(5), DispatcherPriority.Background, (s, e) => Refresh(), Dispatcher).Start();
            CheckForUpdate(false);
            ShowCrashNotice();
        }
        public const double MinW = 560, MinH = 460;

        // ---- the frame: title, tabs, page, status line
        static readonly string[][] Pages = { new[] { "library", "LIBRARY" }, new[] { "phones", "PHONES" }, new[] { "nas", "COPY TO NAS" }, new[] { "settings", "SETTINGS" } };
        readonly Dictionary<string, ToggleButton> tabs = new Dictionary<string, ToggleButton>();
        readonly Dictionary<string, FrameworkElement> pages = new Dictionary<string, FrameworkElement>();
        ContentControl pageHost; TextBlock statusText, statusRight, headStats; Border statusBar; ProgressBar statusBarProgress; Button updateBtn;
        string page = "library";
        public void ShowPage(string name)
        {
            if (!pages.ContainsKey(name)) name = "library";
            page = name; foreach (var t in tabs) t.Value.IsChecked = t.Key == name;
            pageHost.Content = pages[name];
            if (name == "phones") FillPhones(); if (name == "nas") FillNas(); if (name == "settings") FillStorage();
        }
        TextBlock Head(string text, double top = 22) { return new TextBlock { Text = text.ToUpperInvariant(), FontSize = 11, FontWeight = FontWeights.SemiBold, Foreground = Res("Muted"), Margin = new Thickness(0, top, 0, 8) }; }
        TextBlock Muted(string text, double size = 11.5) { return new TextBlock { Text = text, Foreground = Res("Muted"), FontSize = size, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 4) }; }
        TextBlock Indented(string text, double size = 11.5) { var t = Muted(text, size); t.Margin = new Thickness(52, -2, 0, 6); return t; }   // under a switch, lined up with its words
        TextBlock Body(string text) { return new TextBlock { Text = text, Foreground = Res("Soft"), FontSize = 12.5, TextWrapping = TextWrapping.Wrap, LineHeight = 19, Margin = new Thickness(0, 0, 0, 4) }; }
        Border Card(UIElement child, double top = 0) { return new Border { Background = Res("Panel"), CornerRadius = new CornerRadius(10), Padding = new Thickness(16), Margin = new Thickness(0, top, 0, 0), Child = child }; }
        Button Ghost(string text) { return new Button { Content = text, Style = (Style)FindResource("Ghost") }; }
        Button AccentBtn(string text) { return new Button { Content = text, Style = (Style)FindResource("Accent") }; }
        FrameworkElement Scroll(StackPanel p) { return new ScrollViewer { Content = p, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled }; }
        StackPanel PagePanel() { return new StackPanel { Margin = new Thickness(24, 8, 24, 24), MaxWidth = 760, HorizontalAlignment = HorizontalAlignment.Left }; }
        CheckBox Switch(StackPanel into, string text, bool on, Action<bool> set)
        {
            var c = new CheckBox { Content = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap }, IsChecked = on, Style = (Style)FindResource("Switch"), Margin = new Thickness(0, 6, 0, 6) };
            c.Click += (s, e) => set(c.IsChecked == true); into.Children.Add(c); return c;
        }
        FrameworkElement TwoLines(string a, string b, string icon)
        {
            var dp = new DockPanel();
            if (icon != null) { var lead = new Border { Width = 34, Height = 34, CornerRadius = new CornerRadius(9), Background = Res("PanelHi"), Margin = new Thickness(0, 0, 12, 0), Child = Icons.Make(icon, 15, Res("Soft")) }; DockPanel.SetDock(lead, Dock.Left); dp.Children.Add(lead); }
            var sp = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            sp.Children.Add(new TextBlock { Text = a, FontSize = 13, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis });
            if (b != null) sp.Children.Add(new TextBlock { Text = b, Foreground = Res("Muted"), FontSize = 11.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0) });
            dp.Children.Add(sp); return dp;
        }
        WrapPanel Pills(string[][] options, string current, Action<string> pick)
        {
            var wp = new WrapPanel { Margin = new Thickness(-2, 2, 0, 0) };
            foreach (var o in options)
            {
                var key = o[0]; var c = new ToggleButton { Content = o[1], Style = (Style)FindResource("Pill"), Margin = new Thickness(0, 0, 4, 4), IsChecked = key == current };
                c.Click += (s, e) => { foreach (ToggleButton x in wp.Children) x.IsChecked = x == c; pick(key); };
                wp.Children.Add(c);
            }
            return wp;
        }

        UIElement Build()
        {
            tabs.Clear(); pages.Clear();
            var root = new DockPanel();
            var top = new StackPanel(); DockPanel.SetDock(top, Dock.Top);
            var head = new DockPanel { Margin = new Thickness(20, 14, 16, 2) };
            updateBtn = new Button { Style = (Style)FindResource("Accent"), Visibility = Visibility.Collapsed, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0) };
            updateBtn.Click += (s, e) => InstallUpdate();
            DockPanel.SetDock(updateBtn, Dock.Right); head.Children.Add(updateBtn);
            headStats = new TextBlock { Foreground = Res("Muted"), FontSize = 11.5, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
            DockPanel.SetDock(headStats, Dock.Right);
            var title = new StackPanel { Orientation = Orientation.Horizontal };
            try { title.Children.Add(new Image { Source = Program.AppIcon(), Width = 24, Height = 24, Margin = new Thickness(0, 0, 10, 0) }); } catch { }
            title.Children.Add(new TextBlock { Text = "HALLOW", FontSize = 17, FontWeight = FontWeights.Bold, Foreground = B(Program.AccentText), VerticalAlignment = VerticalAlignment.Center });
            title.Children.Add(new TextBlock { Text = " PHOTOS", FontSize = 17, VerticalAlignment = VerticalAlignment.Center });
            DockPanel.SetDock(title, Dock.Left); head.Children.Add(title);
            headStats.HorizontalAlignment = HorizontalAlignment.Right; headStats.Margin = new Thickness(16, 0, 0, 0); head.Children.Add(headStats);
            top.Children.Add(head);
            var tabRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(10, 0, 10, 0) };
            foreach (var p in Pages) { var key = p[0]; var t = new ToggleButton { Content = p[1], Style = (Style)FindResource("Tab") }; t.Click += (s, e) => ShowPage(key); tabs[key] = t; tabRow.Children.Add(t); }
            top.Children.Add(new Border { Child = tabRow, BorderBrush = Res("Line"), BorderThickness = new Thickness(0, 0, 0, 1) });
            root.Children.Add(top);
            // the slim status line: what's happening now (backing up, organising, copying to the NAS), and the NAS on the right
            statusBar = new Border { Background = Res("Panel"), Padding = new Thickness(20, 6, 16, 6) }; DockPanel.SetDock(statusBar, Dock.Bottom);
            var sb = new DockPanel();
            statusRight = new TextBlock { Foreground = Res("Muted"), FontSize = 11.5, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0) }; DockPanel.SetDock(statusRight, Dock.Right); sb.Children.Add(statusRight);
            statusBarProgress = new ProgressBar { Width = 90, Height = 4, Minimum = 0, Maximum = 1, Margin = new Thickness(0, 0, 10, 0), Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString(Program.AccentHex)), Background = Res("PanelHi"), BorderThickness = new Thickness(0), Visibility = Visibility.Collapsed, VerticalAlignment = VerticalAlignment.Center };
            DockPanel.SetDock(statusBarProgress, Dock.Left); sb.Children.Add(statusBarProgress);
            statusText = new TextBlock { FontSize = 11.5, Foreground = Res("Soft"), VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis }; sb.Children.Add(statusText);
            statusBar.Child = sb; root.Children.Add(statusBar);
            pageHost = new ContentControl(); root.Children.Add(pageHost);

            pages["library"] = BuildLibrary();
            pages["phones"] = Scroll(phonesPage = PagePanel());
            pages["nas"] = Scroll(nasPage = PagePanel());
            pages["settings"] = Scroll(BuildSettings());
            ShowPage(page);
            Refresh();
            return root;
        }

        // ================= Library =================
        ItemsControl grid; TextBox search; WrapPanel viewPills; TextBlock searchHint, libTitle; Button backToAlbums; string view = "timeline", albumOpen; Border emptyCard; double lastWidth;
        FrameworkElement BuildLibrary()
        {
            view = S.View == "albums" ? "albums" : "timeline";
            var dp = new DockPanel();
            var bar = new DockPanel { Margin = new Thickness(20, 12, 20, 4) }; DockPanel.SetDock(bar, Dock.Top);
            var sg = new Grid { Width = 230, VerticalAlignment = VerticalAlignment.Center }; DockPanel.SetDock(sg, Dock.Right);
            search = new TextBox { Style = (Style)FindResource("Search") };
            searchHint = new TextBlock { Text = "Search: July 2024, 2023-12-24...", Foreground = Res("Muted"), FontSize = 12.5, IsHitTestVisible = false, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(30, 0, 8, 0) };
            var glass = Icons.Make("magnifying-glass", 12, Res("Muted")); glass.HorizontalAlignment = HorizontalAlignment.Left; glass.Margin = new Thickness(10, 0, 0, 0); glass.IsHitTestVisible = false;
            search.Padding = new Thickness(26, search.Padding.Top, search.Padding.Right, search.Padding.Bottom);
            sg.Children.Add(search); sg.Children.Add(searchHint); sg.Children.Add(glass);
            var searchTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) }; searchTimer.Tick += (s, e) => { searchTimer.Stop(); FillGrid(); };
            search.TextChanged += (s, e) => { searchHint.Visibility = search.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed; searchTimer.Stop(); searchTimer.Start(); };
            search.KeyDown += (s, e) => { if (e.Key == Key.Escape) search.Text = ""; };
            bar.Children.Add(sg);
            var left = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            backToAlbums = Ghost("All albums"); backToAlbums.Visibility = Visibility.Collapsed; backToAlbums.Click += (s, e) => { albumOpen = null; FillGrid(); };
            left.Children.Add(backToAlbums);
            viewPills = Pills(new[] { new[] { "timeline", "Timeline" }, new[] { "albums", "Albums" } }, view, k => { view = k; albumOpen = null; S.View = k; S.Save(); FillGrid(); });
            left.Children.Add(viewPills);
            libTitle = new TextBlock { Foreground = Res("Muted"), FontSize = 11.5, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0) };
            left.Children.Add(libTitle);
            bar.Children.Add(left);
            dp.Children.Add(bar);
            emptyCard = Card(EmptyLibrary(), 0); emptyCard.Margin = new Thickness(20, 16, 20, 0); emptyCard.VerticalAlignment = VerticalAlignment.Top; DockPanel.SetDock(emptyCard, Dock.Top);
            dp.Children.Add(emptyCard);
            grid = new ItemsControl { Margin = new Thickness(20, 0, 6, 0), Focusable = false };
            grid.ItemsPanel = new ItemsPanelTemplate(new FrameworkElementFactory(typeof(VirtualizingStackPanel)));
            var tpl = new ControlTemplate(typeof(ItemsControl)); var sv = new FrameworkElementFactory(typeof(ScrollViewer));
            sv.SetValue(ScrollViewer.CanContentScrollProperty, true); sv.SetValue(ScrollViewer.HorizontalScrollBarVisibilityProperty, ScrollBarVisibility.Disabled); sv.SetValue(ScrollViewer.VerticalScrollBarVisibilityProperty, ScrollBarVisibility.Auto);
            sv.SetValue(ScrollViewer.PaddingProperty, new Thickness(0, 0, 14, 16));
            sv.AppendChild(new FrameworkElementFactory(typeof(ItemsPresenter))); tpl.VisualTree = sv; grid.Template = tpl;
            VirtualizingPanel.SetIsVirtualizing(grid, true); VirtualizingPanel.SetVirtualizationMode(grid, VirtualizationMode.Recycling); VirtualizingPanel.SetScrollUnit(grid, ScrollUnit.Pixel);
            grid.ItemTemplate = new DataTemplate { VisualTree = new FrameworkElementFactory(typeof(RowView)) };
            grid.SizeChanged += (s, e) => { if (Math.Abs(e.NewSize.Width - lastWidth) > 24) { lastWidth = e.NewSize.Width; FillGrid(); } };
            dp.Children.Add(grid);
            return dp;
        }
        UIElement EmptyLibrary()
        {
            var sp = new StackPanel();
            sp.Children.Add(new TextBlock { Text = "Your photos will show up here", FontSize = 16, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 6) });
            sp.Children.Add(Body("Hallow Photos for Android backs up your phone's camera, screenshots and other folders to this PC through Hallow Remote. They're organised into " + S.Library + " by the month they were taken - and photos you put in that folder yourself show up too."));
            var go = AccentBtn("Set up a phone"); go.HorizontalAlignment = HorizontalAlignment.Left; go.Margin = new Thickness(0, 10, 0, 0); go.Click += (s, e) => ShowPage("phones");
            sp.Children.Add(go); return sp;
        }
        List<Item> current = new List<Item>();
        static readonly string[] MonthNames = CultureInfo.InvariantCulture.DateTimeFormat.MonthNames;
        public static string MonthTitle(DateTime t) { return MonthNames[t.Month - 1] + " " + t.Year; }
        // date words: "2024", "july", "july 2024", "2024-07", "2024-07-03", "24 december"
        public static bool Matches(Item i, string q)
        {
            var hay = (i.Taken.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + " " + i.Taken.Day + " " + MonthNames[i.Taken.Month - 1] + " " + i.Taken.Year + " " + (i.Album ?? "") + " " + i.Name + " " + (i.Type == "video" ? "video" : "photo") + (i.Lat.HasValue ? " place location gps" : "") + " " + (i.Dev ?? "")).ToLowerInvariant();
            return q.ToLowerInvariant().Split(new[] { ' ', ',' }, StringSplitOptions.RemoveEmptyEntries).All(w => hay.Contains(w));
        }
        public void FillGrid()
        {
            if (grid == null) return;
            var all = E.Lib.Index.Snapshot().OrderByDescending(i => i.Taken).ToList();
            var q = search == null ? "" : search.Text.Trim();
            emptyCard.Visibility = all.Count == 0 && q.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            var width = (grid.ActualWidth > 0 ? grid.ActualWidth : (Snap.On ? snapWidth - 26 : 900)) - 14 - 12;   // the scroll padding and the scroll bar
            int cols = Math.Max(3, (int)Math.Floor(width / 162)); double tile = Math.Floor(width / cols) - 6;
            var rows = new List<GridRow>();
            ((ToggleButton)viewPills.Children[0]).IsChecked = view == "timeline"; ((ToggleButton)viewPills.Children[1]).IsChecked = view == "albums";
            backToAlbums.Visibility = view == "albums" && albumOpen != null && q.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            if (q.Length > 0) { current = all.Where(i => Matches(i, q)).ToList(); libTitle.Text = current.Count == 0 ? "Nothing taken then" : current.Count.ToString("N0") + (current.Count == 1 ? " match" : " matches"); AddMonths(rows, current, cols, tile); }
            else if (view == "albums" && albumOpen == null)
            {
                var albums = all.Where(i => i.Album != null).GroupBy(i => i.Album, StringComparer.OrdinalIgnoreCase).OrderBy(g => g.Key, StringComparer.OrdinalIgnoreCase)
                    .Select(g => new AlbumCard { Name = g.First().Album, Count = g.Count(), Cover = g.First() }).ToList();
                libTitle.Text = albums.Count == 0 ? "" : albums.Count + (albums.Count == 1 ? " album" : " albums");
                current = new List<Item>();
                if (albums.Count == 0) rows.Add(new GridRow { Head = "No albums yet", Sub = null });
                var aCols = Math.Max(2, (int)Math.Floor(width / 202)); var aTile = Math.Floor(width / aCols) - 6;
                for (int i = 0; i < albums.Count; i += aCols) rows.Add(new GridRow { Albums = albums.Skip(i).Take(aCols).ToList(), Tile = aTile });
                if (albums.Count == 0) rows.Add(new GridRow { Head = null, Items = new List<Item>(), Tile = tile, All = current });
            }
            else if (view == "albums")
            {
                current = all.Where(i => string.Equals(i.Album, albumOpen, StringComparison.OrdinalIgnoreCase)).ToList();
                libTitle.Text = albumOpen + " - " + current.Count.ToString("N0");
                AddMonths(rows, current, cols, tile);
            }
            else
            {
                current = all; var st = E.Lib.GetStats();
                libTitle.Text = all.Count == 0 ? "" : st.Photos.ToString("N0") + " photos, " + st.Videos.ToString("N0") + " videos";
                AddMonths(rows, current, cols, tile);
            }
            grid.ItemsSource = rows;
            if (view == "albums" && albumOpen == null && q.Length == 0 && rows.Count == 2 && rows[0].Head == "No albums yet")
                rows[0].Sub = "Make a folder in the library (next to the year folders) and put photos in it - each folder is an album.";
        }
        void AddMonths(List<GridRow> rows, List<Item> items, int cols, double tile)
        {
            foreach (var g in items.GroupBy(i => i.Taken.Year * 100 + i.Taken.Month))
            {
                var list = g.ToList(); var first = list[0];
                var n = list.Count(i => i.Type != "video"); var v = list.Count - n;
                rows.Add(new GridRow { Head = MonthTitle(first.Taken), Sub = (n > 0 ? n.ToString("N0") + (n == 1 ? " photo" : " photos") : "") + (n > 0 && v > 0 ? " · " : "") + (v > 0 ? v.ToString("N0") + (v == 1 ? " video" : " videos") : "") });
                var start = items.IndexOf(first);
                for (int i = 0; i < list.Count; i += cols) rows.Add(new GridRow { Items = list.Skip(i).Take(cols).ToList(), Tile = tile, All = items, Start = start + i });
            }
        }
        // ---- a thumbnail: the saved JPEG (loaded off the UI thread), or a quiet placeholder until Windows makes one
        readonly Dictionary<string, Image> live = new Dictionary<string, Image>();
        public FrameworkElement Tile(Item it, double size, List<Item> all, int index)
        {
            var g = new Grid { Width = size, Height = size, Margin = new Thickness(0, 0, 6, 0), Cursor = Cursors.Hand, Background = Res("Panel") };
            g.Clip = new RectangleGeometry(new Rect(0, 0, size, size), 6, 6);
            g.Children.Add(Icons.Make(it.Type == "video" ? "film" : "image", 22, Res("PanelHi")));
            var img = new Image { Stretch = Stretch.UniformToFill };
            RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
            g.Children.Add(img);
            var src = Thumbs.Cached(it.Id);
            if (src != null) img.Source = src;
            else if (Snap.On) img.Source = Thumbs.Load(it.Id);
            else
            {
                live[it.Id] = img; var id = it.Id; var full = E.Lib.Index.Full(it); var video = it.Type == "video"; var rot = it.Rot;
                ThreadPool.QueueUserWorkItem(_ => { var s = Thumbs.Load(id); if (s != null) Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() => { Image im; if (live.TryGetValue(id, out im) && im == img) img.Source = s; })); else Thumbs.Want(full, id, video, true, rot); });
            }
            if (it.Type == "video" || it.Motion)
            {
                var badge = new Border { Background = new SolidColorBrush(Color.FromArgb(0x99, 0x10, 0x0C, 0x16)), CornerRadius = new CornerRadius(10), Padding = new Thickness(6, 3, 6, 3), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(6) };
                badge.Child = Icons.Make(it.Type == "video" ? "play" : "circle-play", 10, Brushes.White); g.Children.Add(badge);
            }
            var hover = new Border { Background = new SolidColorBrush(Color.FromArgb(0x26, 0xFF, 0xFF, 0xFF)), Opacity = 0 }; g.Children.Add(hover);
            g.MouseEnter += (s, e) => hover.Opacity = 1; g.MouseLeave += (s, e) => hover.Opacity = 0;
            g.ToolTip = MonthTitle(it.Taken).Split(' ')[0] + " " + it.Taken.Day + ", " + it.Taken.Year + "  " + it.Taken.ToString("HH:mm") + "\n" + it.Name;
            g.MouseLeftButtonUp += (s, e) => OpenViewer(all, index);
            return g;
        }
        void ThumbReady(string id) { Image img; if (!live.TryGetValue(id, out img)) return; var s = Thumbs.Load(id); if (s != null) img.Source = s; }
        public FrameworkElement AlbumTile(AlbumCard a, double size)
        {
            var sp = new StackPanel { Width = size, Margin = new Thickness(0, 0, 6, 10), Cursor = Cursors.Hand };
            var g = new Grid { Width = size, Height = size * 0.75, Background = Res("Panel") }; g.Clip = new RectangleGeometry(new Rect(0, 0, size, size * 0.75), 8, 8);
            g.Children.Add(Icons.Make("images", 26, Res("PanelHi")));
            var img = new Image { Stretch = Stretch.UniformToFill, Source = Thumbs.Cached(a.Cover.Id) ?? Thumbs.Load(a.Cover.Id) }; g.Children.Add(img);
            sp.Children.Add(g);
            sp.Children.Add(new TextBlock { Text = a.Name, FontSize = 13, FontWeight = FontWeights.SemiBold, Margin = new Thickness(2, 8, 0, 0), TextTrimming = TextTrimming.CharacterEllipsis });
            sp.Children.Add(new TextBlock { Text = a.Count.ToString("N0") + (a.Count == 1 ? " item" : " items"), Foreground = Res("Muted"), FontSize = 11.5, Margin = new Thickness(2, 1, 0, 0) });
            sp.MouseLeftButtonUp += (s, e) => { albumOpen = a.Name; FillGrid(); };
            return sp;
        }
        void OpenViewer(List<Item> all, int index) { if (all == null || all.Count == 0) return; var v = new Viewer(E, all, index) { Owner = this }; v.Show(); }

        // ================= Phones =================
        StackPanel phonesPage;
        void FillPhones()
        {
            var p = phonesPage; p.Children.Clear();
            var st = E.Lib.GetStats(); var now = E.Now;
            var headRow = new DockPanel { Margin = new Thickness(0, 14, 0, 0) };
            p.Children.Add(Head("Phones that back up here", 14));
            if (now != null)
            {
                var c = new StackPanel();
                c.Children.Add(TwoLines("Backing up " + (now.Done + 1).ToString("N0") + " of " + now.Total.ToString("N0"), "From " + now.Device + " - the rest follows by itself", "cloud-arrow-up"));
                var bar = new ProgressBar { Height = 5, Minimum = 0, Maximum = Math.Max(1, now.Total), Value = now.Done, Margin = new Thickness(46, 10, 0, 0), Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString(Program.AccentHex)), Background = Res("PanelHi"), BorderThickness = new Thickness(0) };
                c.Children.Add(bar); p.Children.Add(Card(c)); p.Children[p.Children.Count - 1].SetValue(MarginProperty, new Thickness(0, 0, 0, 8));
            }
            if (st.Phones.Count == 0) p.Children.Add(Card(TwoLines("No phone has backed up yet", "Set one up with the steps below - it takes a minute.", "mobile-screen")));
            foreach (var ph in st.Phones)
            {
                var c = Card(TwoLines(ph.Name, "Last backup " + When(ph.Last) + "  ·  " + ph.Count.ToString("N0") + (ph.Count == 1 ? " item" : " items") + "  ·  " + Size(ph.Bytes), "mobile-screen"));
                c.Margin = new Thickness(0, 0, 0, 8); p.Children.Add(c);
            }
            if (st.Waiting > 0) p.Children.Add(Muted(st.Waiting.ToString("N0") + " just arrived and will be in the library in a moment.", 11.5));
            p.Children.Add(Head("Receiving"));
            Switch(p, "Take photos and videos from your phones (through Hallow Remote)", S.Receive, v => { S.Receive = v; S.Save(); S.WriteReceive(); E.Poke(); FillPhones(); });
            p.Children.Add(Indented(S.Receive ? "Only phones paired with Hallow Remote can send - every file is checked with SHA-256 before it's kept, up to " + Size(S.MaxBytes) + " each." : "Phones are told receiving is off; nothing they send is kept.", 11.5));
            p.Children.Add(Head("Set up a phone"));
            var remote = Snap.On ? new Dictionary<string, object> { { "version", "1.24" } } : Family.StatusFile("Remote");
            var rv = remote == null ? null : remote["version"] as string; Version v1; var ok = rv != null && Version.TryParse(rv, out v1) && v1 >= new Version(1, 24);
            var steps = new StackPanel();
            steps.Children.Add(Step(1, ok ? "Hallow Remote " + rv + " is on this PC" : "Get Hallow Remote 1.24 or newer on this PC", ok ? "It's the private link your phone already uses - it receives the photos and checks each one." : "Hallow Photos uses Hallow Remote's link, pairing and checks - your phone never talks to anything else.", ok));
            steps.Children.Add(Step(2, "Install Hallow Photos for Android", "In Hallow Remote, open the Phone app tab and use Copy Photos app link (or scan its code) - the app comes from this PC.", false));
            steps.Children.Add(Step(3, "Scan Hallow Remote's code in the app", "Then pick the folders to back up. New photos follow by themselves - on Wi-Fi only, or while charging, if you like.", false));
            p.Children.Add(Card(steps));
        }
        FrameworkElement Step(int n, string a, string b, bool done)
        {
            var dp = new DockPanel { Margin = new Thickness(0, 4, 0, 8) };
            var dot = new Border { Width = 26, Height = 26, CornerRadius = new CornerRadius(13), Background = done ? B("#6ED28C") : Res("PanelHi"), Margin = new Thickness(0, 0, 12, 0), VerticalAlignment = VerticalAlignment.Top };
            dot.Child = done ? Icons.Make("check", 11, Res("Bg")) : (UIElement)new TextBlock { Text = n.ToString(), FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            DockPanel.SetDock(dot, Dock.Left); dp.Children.Add(dot);
            var sp = new StackPanel(); sp.Children.Add(new TextBlock { Text = a, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap }); sp.Children.Add(Muted(b, 11.5)); dp.Children.Add(sp);
            return dp;
        }

        // ================= Copy to NAS =================
        StackPanel nasPage; TextBox nasBox;
        void FillNas()
        {
            var p = nasPage; p.Children.Clear();
            p.Children.Add(Head("Copy to NAS", 14));
            var c = new StackPanel();
            c.Children.Add(new TextBlock { Text = "A second copy of your library, on your NAS or another drive", FontSize = 15, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 4) });
            c.Children.Add(Muted("Copies only - each file is checked after it's copied, and nothing already on the NAS is replaced or deleted. When the NAS is off, it tries again later.", 12));
            var row = new DockPanel { Margin = new Thickness(0, 10, 0, 0) };
            var copyNow = AccentBtn("Copy now"); copyNow.Margin = new Thickness(8, 0, 0, 0); DockPanel.SetDock(copyNow, Dock.Right);
            var browse = Ghost("Choose..."); browse.Margin = new Thickness(6, 0, 0, 0); DockPanel.SetDock(browse, Dock.Right);
            row.Children.Add(copyNow); row.Children.Add(browse);
            nasBox = new TextBox { Style = (Style)FindResource("Field"), Text = Snap.On ? @"\\nas\photos\Hallow Photos" : S.NasDir, VerticalContentAlignment = VerticalAlignment.Center };
            row.Children.Add(nasBox); c.Children.Add(row);
            c.Children.Add(Muted(@"A folder or a network share, like \\nas\photos", 11)); c.Children[c.Children.Count - 1].SetValue(MarginProperty, new Thickness(2, 4, 0, 0));
            Action save = () => { var t = nasBox.Text.Trim(); if (t != S.NasDir) { S.NasDir = t; S.Save(); } };
            nasBox.LostFocus += (s, e) => save();
            browse.Click += (s, e) => { using (var d = new WF.FolderBrowserDialog { Description = "Where should Hallow Photos copy your library?", ShowNewFolderButton = true }) { if (d.ShowDialog() == WF.DialogResult.OK) { nasBox.Text = d.SelectedPath; save(); FillNas(); } } };
            copyNow.Click += (s, e) => { save(); if (string.IsNullOrWhiteSpace(S.NasDir)) { nasBox.Focus(); return; } E.NasNow(); FillNas(); };
            p.Children.Add(Card(c));
            // state
            p.Children.Add(Head("Now"));
            var r = Snap.On ? SnapNas : E.NasLast; var set = !string.IsNullOrWhiteSpace(Snap.On ? "x" : S.NasDir);
            var pending = Snap.On ? 0 : set ? Nas.PendingCount(E.Lib, S.NasDir) : 0;
            string line1, line2, icon = "server";
            if (!set) { line1 = "Not set up"; line2 = "Pick a folder above to start copying."; }
            else if (E.NasRunning) { line1 = "Copying..."; line2 = E.Activity; }
            else if (r == null) { line1 = pending.ToString("N0") + " to copy"; line2 = "Copy now, or wait - it starts by itself."; }
            else if (r.State == "offline") { line1 = "Your NAS can't be reached"; line2 = "Trying again at " + (Snap.On ? "14:35" : E.NasRetryAt.ToString("HH:mm")) + " - " + (Snap.On ? 214 : pending).ToString("N0") + " waiting to be copied. Nothing is lost meanwhile."; icon = "plug"; }
            else { line1 = pending == 0 ? "Everything is copied" : pending.ToString("N0") + " to copy"; line2 = "Last copy " + When(r.When) + " - " + r.Copied.ToString("N0") + " copied" + (r.Clashes > 0 ? ", " + r.Clashes + " left alone (a different file with the same name is already on the NAS)" : "") + (r.Moved > 0 ? ", " + r.Moved + " moved to " + Nas.RemovedFolder : "") + (r.State == "error" && r.Message != null ? ". " + r.Message : ""); icon = pending == 0 ? "circle-check" : "server"; }
            p.Children.Add(Card(TwoLines(line1, line2, icon)));
            p.Children.Add(Head("Options"));
            Switch(p, "Copy new photos and videos by themselves", S.NasAuto, v => { S.NasAuto = v; S.Save(); });
            CheckBox mirror = null;
            mirror = Switch(p, "Mirror removals - when you remove something from the library, move its NAS copy into \"" + Nas.RemovedFolder + "\" on the NAS", S.NasMirrorDeletes, v =>
            {
                if (v && !Snap.On && !HallowDialog.Confirm(this, "Turn on Mirror removals?", "When you delete a photo or video from the library on this PC, its copy on the NAS is moved into the \"" + Nas.RemovedFolder + "\" folder on the NAS (nothing is deleted there - empty that folder yourself when you're sure).\n\nOnly copies Hallow Photos made itself are ever moved.", "Turn on", "Keep it off", true)) { mirror.IsChecked = false; return; }
                S.NasMirrorDeletes = v; S.Save();
            });
            p.Children.Add(Indented(S.NasMirrorDeletes ? "On: removals are mirrored into \"" + Nas.RemovedFolder + "\" on the NAS (never deleted)." : "Off (safer): the NAS keeps everything it ever got, even after you remove it here.", 11.5));
        }
        public NasResult SnapNas;

        // ================= Settings =================
        StackPanel storageBox; TextBlock libPath;
        StackPanel BuildSettings()
        {
            var p = PagePanel();
            p.Children.Add(Head("Library", 14));
            var lc = new StackPanel();
            var lrow = new DockPanel();
            var change = Ghost("Change..."); DockPanel.SetDock(change, Dock.Right); var open = Ghost("Open folder"); DockPanel.SetDock(open, Dock.Right);
            lrow.Children.Add(change); lrow.Children.Add(open);
            libPath = new TextBlock { Text = Snap.On ? @"C:\Users\you\Pictures\Hallow Photos" : S.Library, FontSize = 13, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
            lrow.Children.Add(libPath); lc.Children.Add(lrow);
            lc.Children.Add(Muted("Organised as year \\ month by the date each photo was taken (2024 \\ 07 July). Any other folder you make in it is an album. The same photo is never kept twice, and nothing is ever written over.", 11.5));
            open.Click += (s, e) => { try { Directory.CreateDirectory(S.Library); Process.Start("explorer.exe", "\"" + S.Library + "\""); } catch { } };
            change.Click += (s, e) =>
            {
                using (var d = new WF.FolderBrowserDialog { Description = "Pick the folder for your photo library. Photos already in it are added; nothing is moved out of the old one.", ShowNewFolderButton = true, SelectedPath = S.Library })
                    if (d.ShowDialog() == WF.DialogResult.OK && !string.Equals(d.SelectedPath, S.Library, StringComparison.OrdinalIgnoreCase)) { E.SetLibrary(d.SelectedPath); libPath.Text = S.Library; FillGrid(); }
            };
            p.Children.Add(Card(lc));
            p.Children.Add(Head("Biggest file a phone may send"));
            p.Children.Add(Pills(new[] { new[] { "2048", "2 GB" }, new[] { "4096", "4 GB" }, new[] { "16384", "16 GB" }, new[] { "65536", "64 GB" } }, S.MaxMB.ToString(), k => { S.MaxMB = int.Parse(k); S.Save(); S.WriteReceive(); }));
            p.Children.Add(Muted("Long 4K videos can be big. Hallow Remote also keeps at least 512 MB free on the drive.", 11.5));
            p.Children.Add(Head("Storage"));
            storageBox = new StackPanel(); p.Children.Add(Card(storageBox));
            p.Children.Add(Head("Look"));
            p.Children.Add(Pills(new[] { new[] { Look.Follow, "Follow Hallow" }, new[] { Look.Light, "Light" }, new[] { Look.Dark, "Dark" } }, Look.Normalize(S.Look), k => { S.Look = k; S.Save(); Dispatcher.BeginInvoke(new Action(ApplyLook)); }));
            Switch(p, "Use the Hallow accent (from Hallow Toolkit)", S.UseHallowAccent, v => { S.UseHallowAccent = v; S.Save(); Dispatcher.BeginInvoke(new Action(ApplyLook)); });
            p.Children.Add(Head("Window"));
            Switch(p, "Keep running in the tray when I close this window", S.TrayOnClose, v => { S.TrayOnClose = v; S.Save(); });
            Switch(p, "Start with Windows (in the tray)", StartsWithWindows(), v => SetStartWithWindows(v));
            p.Children.Add(Head("Updates"));
            var ur = new WrapPanel();
            var upd = new Button { Content = "Check for updates", Style = (Style)FindResource("Btn"), VerticalAlignment = VerticalAlignment.Center }; upd.Click += (s, e) => CheckForUpdate(true);
            ur.Children.Add(upd); ur.Children.Add(new TextBlock { Text = "You have Hallow Photos " + Program.Version, Foreground = Res("Muted"), FontSize = 11.5, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0) });
            p.Children.Add(ur);
            p.Children.Add(Head("Privacy"));
            p.Children.Add(Body("Everything stays on this PC (and your NAS, if you set one). No cloud, no accounts, nothing sent anywhere. Places are only the GPS coordinates your camera saved - no map service is asked. Other Hallow apps only ever see counts (status.json), never file names, folders or places."));
            p.Children.Add(Muted("Icons: Font Awesome Free 7.3.1 by Fonticons, Inc. (CC BY 4.0). Thumbnails and video come from Windows itself.", 11));
            return p;
        }
        void FillStorage()
        {
            if (storageBox == null) return;
            storageBox.Children.Clear(); var st = E.Lib.GetStats();
            long free = -1; try { free = new DriveInfo(Path.GetPathRoot(Path.GetFullPath(S.Library))).AvailableFreeSpace; } catch { }
            if (Snap.On) free = 412L * 1073741824;
            storageBox.Children.Add(TwoLines(Size(st.Bytes) + " in the library", st.Photos.ToString("N0") + " photos, " + st.Videos.ToString("N0") + " videos, " + st.Albums + (st.Albums == 1 ? " album" : " albums") + (free >= 0 ? "  ·  " + Size(free) + " free on the drive" : ""), "hard-drive"));
            var th = new DockPanel { Margin = new Thickness(0, 10, 0, 0) };
            var clear = Ghost("Clear thumbnails"); DockPanel.SetDock(clear, Dock.Right); th.Children.Add(clear);
            th.Children.Add(TwoLines("Thumbnails: " + Size(Snap.On ? 18874368 : Thumbs.CacheBytes()), "Small pictures for the grid and your phone - made again when needed.", "images"));
            clear.Click += (s, e) => { Thumbs.Forget(); try { if (Directory.Exists(Paths.ThumbDir)) foreach (var f in Directory.GetFiles(Paths.ThumbDir, "*.jpg")) File.Delete(f); } catch { } E.Rescan(); FillStorage(); };
            storageBox.Children.Add(th);
        }

        // ================= status, tray, look, updates =================
        public static string Size(long b)
        {
            if (b < 1024) return b + " B"; if (b < 1048576) return Math.Round(b / 1024.0) + " KB";
            if (b < 1073741824) return (b < 10485760 ? Math.Round(b / 1048576.0, 1) : Math.Round(b / 1048576.0)).ToString(CultureInfo.InvariantCulture) + " MB";
            if (b < 1099511627776L) return Math.Round(b / 1073741824.0, 1).ToString(CultureInfo.InvariantCulture) + " GB";
            return Math.Round(b / 1099511627776.0, 2).ToString(CultureInfo.InvariantCulture) + " TB";
        }
        public static string When(DateTime t) { var now = Snap.On ? SnapNow : DateTime.Now; return t.Date == now.Date ? "today " + t.ToString("HH:mm") : t.Date == now.Date.AddDays(-1) ? "yesterday " + t.ToString("HH:mm") : t.ToString("d MMM yyyy", CultureInfo.InvariantCulture); }
        public static DateTime SnapNow = new DateTime(2026, 11, 28, 14, 30, 0);
        int lastCount = -1;
        public void Refresh()
        {
            var st = E.Lib.GetStats(); var now = E.Now;
            headStats.Text = st.Photos + st.Videos == 0 ? "" : (st.Photos + st.Videos).ToString("N0") + " items  ·  " + Size(st.Bytes);
            string text; double frac = -1;
            if (now != null) { text = "Backing up " + (now.Done + 1).ToString("N0") + " of " + now.Total.ToString("N0") + " from " + now.Device; frac = (double)now.Done / now.Total; }
            else if (!string.IsNullOrEmpty(E.Activity)) text = E.Activity;
            else if (st.Waiting > 0) text = "Organising " + st.Waiting.ToString("N0") + " new " + (st.Waiting == 1 ? "item" : "items");
            else if (st.LastBackup != null) text = "Last backup " + When(st.LastBackup.Value) + (st.Phones.Count == 1 ? " from " + st.Phones[0].Name : "");
            else text = S.Receive ? "Ready for your phone's photos" : "Receiving from phones is off";
            statusText.Text = text;
            statusBarProgress.Visibility = frac >= 0 ? Visibility.Visible : Visibility.Collapsed; if (frac >= 0) statusBarProgress.Value = frac;
            var nas = Snap.On ? SnapNas : E.NasLast;
            statusRight.Text = string.IsNullOrWhiteSpace(Snap.On ? (SnapNas == null ? "" : "x") : S.NasDir) ? "" : E.NasRunning ? "NAS: copying" : nas == null ? "NAS: waiting" : nas.State == "offline" ? "NAS: offline - will retry" : nas.State == "error" ? "NAS: needs a look" : "NAS: up to date";
            if (tray != null) { var t = E.TrayText(); tray.Text = t == null ? "Hallow Photos" : ("Hallow Photos - " + t).Length > 63 ? t : "Hallow Photos - " + t; }
            var count = st.Photos + st.Videos;
            if (count != lastCount && page == "library" && !Snap.On) { lastCount = count; FillGrid(); }
            else if (lastCount < 0) lastCount = count;
            if (page == "phones" && !Snap.On && IsVisible) FillPhones();
            if (page == "nas" && !Snap.On && IsVisible && !(nasBox != null && nasBox.IsKeyboardFocusWithin)) FillNas();
        }
        void MakeTray()
        {
            tray = new WF.NotifyIcon { Text = "Hallow Photos", Visible = true };
            try { using (var st = System.Reflection.Assembly.GetExecutingAssembly().GetManifestResourceStream("HallowPhotos.hallow.ico")) tray.Icon = new System.Drawing.Icon(st, 16, 16); } catch { }
            var menu = new WF.ContextMenuStrip();
            menu.Items.Add("Open Hallow Photos", null, (s, e) => ShowFromTray());
            menu.Items.Add("Copy to NAS now", null, (s, e) => { if (!string.IsNullOrWhiteSpace(S.NasDir)) E.NasNow(); else { ShowFromTray(); ShowPage("nas"); } });
            menu.Items.Add("Look for new photos in the library", null, (s, e) => E.Rescan());
            menu.Items.Add(new WF.ToolStripSeparator());
            menu.Items.Add("Quit", null, (s, e) => Quit());
            tray.ContextMenuStrip = menu;
            tray.MouseDoubleClick += (s, e) => ShowFromTray();
            tray.MouseClick += (s, e) => { if (e.Button == WF.MouseButtons.Left) ShowFromTray(); };
        }
        public void ShowFromTray() { Show(); if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal; Activate(); Refresh(); }
        void Quit() { exiting = true; try { if (tray != null) { tray.Visible = false; tray.Dispose(); } } catch { } Application.Current.Shutdown(); Environment.Exit(0); }
        void ApplyLook()
        {
            Program.LoadTheme(Application.Current, S, null);
            Background = Res("Bg"); Foreground = Res("Text"); var keep = page; Content = Build(); ShowPage(keep); Look.TitleBars();
        }
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        static bool StartsWithWindows() { if (Snap.On || Paths.TestMode) return false; try { using (var k = Registry.CurrentUser.OpenSubKey(RunKey)) return k != null && k.GetValue("HallowPhotos") != null; } catch { return false; } }
        static void SetStartWithWindows(bool on)
        {
            if (Snap.On || Paths.TestMode) return;   // tests never touch the real registry
            try { using (var k = Registry.CurrentUser.CreateSubKey(RunKey)) { if (on) k.SetValue("HallowPhotos", "\"" + System.Reflection.Assembly.GetExecutingAssembly().Location + "\" --tray"); else k.DeleteValue("HallowPhotos", false); } } catch { }
        }
        GhRelease pendingUpdate;
        void CheckForUpdate(bool asked)
        {
            if (Paths.TestMode && Environment.GetEnvironmentVariable("HALLOW_PHOTOS_API") == null) return;
            DateTime last; if (!asked && DateTime.TryParse(S.LastUpdateCheck, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out last) && (DateTime.UtcNow - last.ToUniversalTime()).TotalHours < 20) return;
            ThreadPool.QueueUserWorkItem(_ =>
            {
                var r = Updater.Latest();
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    S.LastUpdateCheck = DateTime.UtcNow.ToString("o"); S.Save();
                    if (Updater.IsNewer(r)) { pendingUpdate = r; updateBtn.Content = "Update to v" + Updater.Ver(r.Version); updateBtn.Visibility = Visibility.Visible; }
                    else if (asked) HallowDialog.Info(this, r == null ? "Couldn't check for updates" : "You're up to date", r == null ? "Couldn't reach GitHub to check." : "You have the newest Hallow Photos (" + Program.Version + ").");
                }));
            });
        }
        void InstallUpdate()
        {
            if (pendingUpdate == null) return;
            var notes = (pendingUpdate.Notes ?? "").Trim();
            if (!HallowDialog.Confirm(this, "Update Hallow Photos to v" + Updater.Ver(pendingUpdate.Version) + "?", (notes.Length > 0 ? notes + "\n\n" : "") + "Your library and settings stay as they are.", "Install update", "Not now", false)) return;
            var err = Updater.Install(pendingUpdate);
            if (err != null) HallowDialog.Info(this, "The update didn't install", err, "Close"); else Quit();
        }
        void ShowCrashNotice()
        {
            var last = Crash.Last(); if (last == null) return; var name = Path.GetFileName(last);
            if (name == S.LastCrashShown) return; S.LastCrashShown = name; S.Save();
            if (HallowDialog.Confirm(this, "Hallow Photos closed unexpectedly last time", "A report was saved on this PC (nothing was sent anywhere). Open the folder with the report?", "Open folder", "Close", false))
                try { Process.Start("explorer.exe", "\"" + Crash.Dir + "\""); } catch { }
        }

        // ---- --snap: the window drawn into PNGs (made-up library), at a size
        public double snapWidth = 1000;
        public void PrepareSnap(double width) { snapWidth = width; lastWidth = 0; FillGrid(); }
        public void SnapSearch(string q) { search.Text = q; FillGrid(); }
        public void SnapView(string v, string album) { view = v; albumOpen = album; search.Text = ""; FillGrid(); }
    }
}
