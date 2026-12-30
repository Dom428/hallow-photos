// Hallow Photos - the Library page (1.2): Photos (the timeline by day or by month, "On this day" at the top, the date scrubber on the
// right), Favourites, Albums (folders in the library, and albums you make here), Map (from the photos' own GPS - no online maps),
// Duplicates (exact copies and look-alikes) and Trash (30 days, then the Recycle Bin). Select photos with the round check (or Ctrl+click):
// heart them, add them to an album, move them to Trash. Keys: F heart, Delete to Trash, Ctrl+A select all, Esc clear, Page Up / Down.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace HallowPhotos
{
    public partial class MainWindow
    {
        Timeline timeline; MapView map; TextBox search; WrapPanel viewPills; TextBlock searchHint; Grid searchBox; Border emptyCard; double lastWidth;
        DockPanel bar, subBar; StackPanel selBar; Button moreBtn;
        string view = "photos"; string albumOpen; Cluster mapPick;
        readonly HashSet<Item> selected = new HashSet<Item>(); Item hovered;
        List<Item> current = new List<Item>();
        readonly Dictionary<Item, TrashEntry> trashOf = new Dictionary<Item, TrashEntry>();
        List<DupeGroup> dupes; readonly Dictionary<DupeGroup, Item> keepOf = new Dictionary<DupeGroup, Item>(); volatile bool fingerprinting; string dupeStatus;
        public static readonly string[] Views = { "photos", "favourites", "albums", "map", "duplicates", "trash" };
        bool ByDay { get { return S.Group != "month"; } }
        DateTime Today { get { return Snap.On ? SnapNow.Date : DateTime.Today; } }

        FrameworkElement BuildLibrary()
        {
            view = S.View == "timeline" || !Views.Contains(S.View) ? "photos" : S.View == "duplicates" || S.View == "trash" ? "photos" : S.View;
            var dp = new DockPanel(); toast = null;
            bar = new DockPanel { Margin = new Thickness(24, 14, 20, 4) }; DockPanel.SetDock(bar, Dock.Top);
            moreBtn = new Button { Content = "More", Style = (Style)FindResource("Ghost"), Tag = "icon", ToolTip = "Duplicates, Trash, group by day or month", Padding = new Thickness(9, 7, 9, 7), Margin = new Thickness(4, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            moreBtn.Click += (s, e) => ShowMore();
            DockPanel.SetDock(moreBtn, Dock.Right); bar.Children.Add(moreBtn);
            searchBox = new Grid { Width = 230, VerticalAlignment = VerticalAlignment.Center }; DockPanel.SetDock(searchBox, Dock.Right);
            search = new TextBox { Style = (Style)FindResource("Search") };
            searchHint = new TextBlock { Text = "Search: July 2024, 2023-12-24...", Foreground = Res("Muted"), FontSize = 12.5, IsHitTestVisible = false, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(30, 0, 8, 0), TextTrimming = TextTrimming.CharacterEllipsis };
            var glass = Icons.Make("magnifying-glass", 12, Res("Muted")); glass.HorizontalAlignment = HorizontalAlignment.Left; glass.Margin = new Thickness(10, 0, 0, 0); glass.IsHitTestVisible = false;
            searchBox.Children.Add(search); searchBox.Children.Add(searchHint); searchBox.Children.Add(glass);
            var searchTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) }; searchTimer.Tick += (s, e) => { searchTimer.Stop(); FillGrid(false); };
            search.TextChanged += (s, e) => { searchHint.Visibility = search.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed; searchTimer.Stop(); searchTimer.Start(); };
            search.KeyDown += (s, e) => { if (e.Key == Key.Escape) { search.Text = ""; e.Handled = true; } };
            bar.Children.Add(searchBox);
            viewPills = Pills(new[] { new[] { "photos", "Photos" }, new[] { "favourites", "Favourites" }, new[] { "albums", "Albums" }, new[] { "map", "Map" } }, view, k => SetView(k));
            viewPills.VerticalAlignment = VerticalAlignment.Center;
            selBar = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Visibility = Visibility.Collapsed };
            var left = new Grid(); left.Children.Add(viewPills); left.Children.Add(selBar);
            bar.Children.Add(left);
            dp.Children.Add(bar);
            subBar = new DockPanel { Margin = new Thickness(24, 4, 20, 2), MinHeight = 34 }; DockPanel.SetDock(subBar, Dock.Top);
            dp.Children.Add(subBar);
            emptyCard = Card(EmptyLibrary(), 0); emptyCard.Margin = new Thickness(24, 12, 20, 0); emptyCard.VerticalAlignment = VerticalAlignment.Top; DockPanel.SetDock(emptyCard, Dock.Top);
            dp.Children.Add(emptyCard);
            var host = new Grid();
            timeline = new Timeline { Margin = new Thickness(24, 0, 4, 0), Make = MakeRow, Res = Res, Accent = Res("Muted"), FallbackWidth = (Snap.On ? snapWidth : 1000) - Rail.W - 28, FallbackHeight = 520 };
            timeline.SizeChanged += (s, e) => { if (Math.Abs(e.NewSize.Width - lastWidth) > 24) { lastWidth = e.NewSize.Width; FillGrid(true); } };
            host.Children.Add(timeline);
            map = new MapView(Res, Res("Text"), (label, tip, act) => { var b = new Button { Content = label, Style = (Style)FindResource("Ghost"), ToolTip = tip, Padding = new Thickness(10, 6, 10, 6) }; b.Click += (s, e) => act(); return b; })
                { Margin = new Thickness(24, 4, 20, 12), Visibility = Visibility.Collapsed, FallbackWidth = (Snap.On ? snapWidth : 1000) - Rail.W - 44, FallbackHeight = 500 };
            map.Pick = c => { mapPick = c; FillGrid(false); };
            host.Children.Add(map);
            dp.Children.Add(host);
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
        static readonly string[] MonthNames = CultureInfo.InvariantCulture.DateTimeFormat.MonthNames;
        public static string MonthTitle(DateTime t) { return Layout.MonthTitle(t); }
        // date words: "2024", "july", "july 2024", "2024-07", "2024-07-03", "24 december" - and (1.2) "favourite", "heart"
        public static bool Matches(Item i, string q)
        {
            var hay = (i.Taken.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + " " + i.Taken.Day + " " + MonthNames[i.Taken.Month - 1] + " " + i.Taken.Year + " " + (i.Album ?? "") + " " + i.Name + " " + (i.Type == "video" ? "video" : "photo") + (i.Lat.HasValue ? " place location gps" : "") + " " + (i.Dev ?? "") + (i.Fav ? " favourite favorite heart" : "")).ToLowerInvariant();
            return q.ToLowerInvariant().Split(new[] { ' ', ',' }, StringSplitOptions.RemoveEmptyEntries).All(w => hay.Contains(w));
        }

        public void SetView(string k)
        {
            if (!Views.Contains(k)) k = "photos";
            view = k; albumOpen = null; mapPick = null; selected.Clear();
            if (k != "duplicates" && k != "trash") { S.View = k; S.Save(); }
            if (search != null && search.Text.Length > 0 && k != "photos") search.Text = "";
            if (k == "duplicates") { dupes = null; StartFingerprints(); }
            FillGrid(false);
        }

        // ---- the "More" menu: Duplicates, Trash, and day / month grouping
        void ShowMore()
        {
            var st = E.Lib.Trash.Count;
            Menu(moreBtn, new List<Tuple<string, Action>> {
                Tuple.Create("Duplicates", (Action)(() => SetView("duplicates"))),
                Tuple.Create(st > 0 ? "Trash (" + st.ToString("N0") + ")" : "Trash", (Action)(() => SetView("trash"))),
                Tuple.Create("-", (Action)null),
                Tuple.Create((ByDay ? "✓ " : "") + "Group by day", (Action)(() => { S.Group = "day"; S.Save(); FillGrid(true); })),
                Tuple.Create((!ByDay ? "✓ " : "") + "Group by month", (Action)(() => { S.Group = "month"; S.Save(); FillGrid(true); })) });
        }
        Popup openMenu;
        public FrameworkElement MenuCard(List<Tuple<string, Action>> items, Action close)
        {
            var sp = new StackPanel { MinWidth = 190 };
            foreach (var t in items)
            {
                if (t.Item1 == "-") { sp.Children.Add(new Border { Height = 1, Background = Res("Line"), Margin = new Thickness(6, 4, 6, 4) }); continue; }
                var act = t.Item2;
                var b = new Button { Content = t.Item1, Style = (Style)FindResource("Ghost"), HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Left, Padding = new Thickness(12, 7, 12, 7) };
                b.Click += (s, e) => { close(); if (act != null) act(); };
                sp.Children.Add(b);
            }
            return new Border { Background = Res("Panel"), BorderBrush = Res("Line"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(14), Padding = new Thickness(4), Child = sp };
        }
        void Menu(FrameworkElement anchor, List<Tuple<string, Action>> items)
        {
            if (openMenu != null) openMenu.IsOpen = false;
            var pop = new Popup { PlacementTarget = anchor, Placement = PlacementMode.Bottom, StaysOpen = false, AllowsTransparency = true, PopupAnimation = PopupAnimation.Fade };
            pop.Child = MenuCard(items, () => pop.IsOpen = false);
            TextElement.SetForeground(pop.Child, Res("Text")); TextElement.SetFontFamily(pop.Child, FontFamily); TextElement.SetFontSize(pop.Child, 12.5);
            openMenu = pop; pop.IsOpen = true;
        }

        // ---- a name to type (a new album, a rename): a card on a dimmed layer over the window
        Grid askLayer;
        public void AskText(string title, string text, string initial, string okLabel, Action<string> ok)
        {
            CloseAsk();
            var old = Content as UIElement; if (old == null) return;
            var card = new Border { Background = Res("Panel"), CornerRadius = new CornerRadius(18), Padding = new Thickness(22, 20, 22, 18), MaxWidth = 420, Margin = new Thickness(16), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            var sp = new StackPanel();
            sp.Children.Add(new TextBlock { Text = title, FontSize = 16, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap });
            if (!string.IsNullOrEmpty(text)) sp.Children.Add(new TextBlock { Text = text, Foreground = Res("Muted"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0) });
            var box = new TextBox { Style = (Style)FindResource("Field"), Text = initial ?? "", Margin = new Thickness(0, 14, 0, 0), MinWidth = 300, MaxLength = 80 };
            sp.Children.Add(box);
            var row = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 16, 0, 0) };
            var cancel = Ghost("Cancel"); cancel.Margin = new Thickness(8, 0, 0, 0); var go = AccentBtn(okLabel); go.Margin = new Thickness(8, 0, 0, 0);
            row.Children.Add(cancel); row.Children.Add(go); sp.Children.Add(row);
            card.Child = sp;
            Action done = () => { var v = AlbumStore.CleanName(box.Text); if (v == null) { box.Focus(); return; } CloseAsk(); ok(v); };
            cancel.Click += (s, e) => CloseAsk(); go.Click += (s, e) => done();
            box.KeyDown += (s, e) => { if (e.Key == Key.Enter) { done(); e.Handled = true; } else if (e.Key == Key.Escape) { CloseAsk(); e.Handled = true; } };
            go.IsEnabled = AlbumStore.CleanName(box.Text) != null; box.TextChanged += (s, e) => go.IsEnabled = AlbumStore.CleanName(box.Text) != null;
            Content = null;
            askLayer = new Grid(); askLayer.Children.Add(old);
            var dim = new Grid(); dim.Children.Add(new Border { Background = Res("Bg"), Opacity = 0.72 }); dim.Children.Add(card);
            askLayer.Children.Add(dim); Content = askLayer;
            askBox = box; box.SelectAll(); if (!Snap.On) Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() => { box.Focus(); Keyboard.Focus(box); }));
        }
        TextBox askBox;
        public bool Asking { get { return askLayer != null; } }
        void CloseAsk()
        {
            if (askLayer == null) return;
            var old = askLayer.Children.Count > 0 ? askLayer.Children[0] : null; askLayer.Children.Clear(); askLayer = null; askBox = null;
            Content = old;
        }
        public void AnswerAsk(string text) { if (askBox != null) { askBox.Text = text; askBox.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(this) ?? new HwndSourceStub(), 0, Key.Enter) { RoutedEvent = Keyboard.KeyDownEvent }); } }
        class HwndSourceStub : PresentationSource
        {
            Visual root;
            public override Visual RootVisual { get { return root; } set { root = value; } }
            public override bool IsDisposed { get { return false; } }
            protected override CompositionTarget GetCompositionTargetCore() { return null; }
        }

        // ================= the grid =================
        public void FillGrid() { FillGrid(true); }
        public void FillGrid(bool keep)
        {
            if (timeline == null) return;
            var idx = E.Lib.Index;
            var all = idx.Snapshot(); all.Sort((a, b) => { var c = b.Taken.CompareTo(a.Taken); return c != 0 ? c : string.CompareOrdinal(a.P, b.P); });
            var q = search == null ? "" : search.Text.Trim();
            // 1.5: next to the bar the four views and the search still fit on one line
            var ww = ActualWidth > 0 ? ActualWidth : snapWidth; var narrow = ww < 824;
            searchBox.Width = ww < 620 ? 124 : narrow ? 150 : 230;  
            searchHint.Text = narrow ? "Search" : "Search: July 2024, 2023-12-24...";
            emptyCard.Visibility = all.Count == 0 && q.Length == 0 && (view == "photos" || view == "favourites") ? Visibility.Visible : Visibility.Collapsed;
            var width = timeline.ContentWidth - 14;
            int cols = Layout.Cols(width); double tile = Layout.TileFor(width, cols);
            var rows = new List<GridRow>(); double y = 0;
            for (int i = 0; i < viewPills.Children.Count; i++) { var tb = (ToggleButton)viewPills.Children[i]; tb.IsChecked = Views[i] == view; }
            subBar.Children.Clear(); trashOf.Clear();
            map.Visibility = view == "map" && mapPick == null && q.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            timeline.Visibility = map.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible;
            if (q.Length > 0)
            {
                current = all.Where(i => Matches(i, q)).ToList();
                SubTitle(current.Count == 0 ? "Nothing taken then" : current.Count.ToString("N0") + (current.Count == 1 ? " match" : " matches") + " for \"" + q + "\"", null);
                y = Layout.Photos(rows, y, current, cols, tile, ByDay);
            }
            else if (view == "favourites")
            {
                current = all.Where(i => i.Fav).ToList();
                SubTitle("Favourites", current.Count == 0 ? null : Layout.Count(current.Count(i => i.Type != "video"), current.Count(i => i.Type == "video")));
                if (current.Count == 0 && all.Count > 0) y = Layout.Add(rows, y, Note("No favourites yet", "Press F, or the heart on a photo, to keep your best ones here."));
                y = Layout.Photos(rows, y, current, cols, tile, ByDay);
            }
            else if (view == "albums" && albumOpen == null) y = AlbumRows(rows, y, all, width);
            else if (view == "albums") y = AlbumOpenRows(rows, y, all, cols, tile);
            else if (view == "map")
            {
                var placed = all.Where(i => i.Lat.HasValue).ToList();
                if (mapPick != null)
                {
                    current = mapPick.Items.OrderByDescending(i => i.Taken).ToList();
                    var back = Ghost("Back to map"); back.Click += (s, e) => { mapPick = null; FillGrid(false); }; DockPanel.SetDock(back, Dock.Left); back.Margin = new Thickness(-8, 0, 8, 0); subBar.Children.Add(back);
                    var c = current.Where(i => i.Lat.HasValue).ToList();
                    SubTitle(current.Count.ToString("N0") + (current.Count == 1 ? " photo" : " photos") + " here", c.Count == 0 ? null : "around " + c.Average(i => i.Lat.Value).ToString("0.##", CultureInfo.InvariantCulture) + ", " + c.Average(i => i.Lon.Value).ToString("0.##", CultureInfo.InvariantCulture));
                    y = Layout.Photos(rows, y, current, cols, tile, ByDay);
                }
                else
                {
                    current = placed;
                    SubTitle("Map", placed.Count == 0 ? null : placed.Count.ToString("N0") + " with a place" + (all.Count > placed.Count ? " · " + (all.Count - placed.Count).ToString("N0") + " without" : ""));
                    map.SetItems(placed, placed.Count == 0 ? "No photos with a place yet - your phone's camera saves one when location is on for it." : "Drawn on this PC from your photos' own GPS - a simple world outline, no online map.");
                }
            }
            else if (view == "duplicates") y = DupeRows(rows, y, all, width);
            else if (view == "trash") y = TrashRows(rows, y, cols, tile);
            else
            {
                current = all; var st = E.Lib.GetStats();
                SubTitle(all.Count == 0 ? "" : "Photos", all.Count == 0 ? null : st.Photos.ToString("N0") + " photos, " + st.Videos.ToString("N0") + " videos");
                var mem = Moments.OnThisDay(all, Today);
                if (mem.Count > 0) y = Layout.Add(rows, y, new GridRow { Kind = RowKind.Memories, Mem = mem, H = 216, Tile = tile });
                y = Layout.Photos(rows, y, current, cols, tile, ByDay);
            }
            var inView = new HashSet<Item>(current); selected.RemoveWhere(i => !inView.Contains(i) && !trashOf.ContainsKey(i));
            timeline.SetRows(rows, keep);
            UpdateSelBar();
        }
        void SubTitle(string title, string sub)
        {
            var sp = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            if (!string.IsNullOrEmpty(title)) sp.Children.Add(new TextBlock { Text = title, FontSize = 15, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis });
            if (!string.IsNullOrEmpty(sub)) sp.Children.Add(new TextBlock { Text = sub, Foreground = Res("Muted"), FontSize = 11.5, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 1, 0, 0), TextTrimming = TextTrimming.CharacterEllipsis });
            subBar.Children.Add(sp);
        }
        Button SubAction(string label, Action act, bool accent = false, string tip = null)
        {
            var b = accent ? AccentBtn(label) : Ghost(label); b.Margin = new Thickness(6, 0, 0, 0); b.VerticalAlignment = VerticalAlignment.Center; if (tip != null) b.ToolTip = tip;
            b.Click += (s, e) => act(); DockPanel.SetDock(b, Dock.Right);
            subBar.Children.Insert(0, b); return b;
        }
        GridRow Note(string head, string sub) { return new GridRow { Kind = RowKind.Note, Head = head, Sub = sub, H = 84 }; }

        // ---- albums: folders in the library, and the ones you made here
        List<AlbumCard> AlbumCards(List<Item> all)
        {
            var cards = new List<AlbumCard>();
            foreach (var a in E.Albums.All.OrderByDescending(a => a.Created))
            {
                var its = AlbumStore.ItemsOf(a, E.Lib.Index);
                cards.Add(new AlbumCard { Name = a.Name, Count = its.Count, Cover = AlbumStore.CoverOf(a, E.Lib.Index, its), Own = a });
            }
            cards.AddRange(all.Where(i => i.Album != null).GroupBy(i => i.Album, StringComparer.OrdinalIgnoreCase).OrderBy(g => g.Key, StringComparer.OrdinalIgnoreCase)
                .Select(g => new AlbumCard { Name = g.First().Album, Count = g.Count(), Cover = g.First() }));
            return cards;
        }
        double AlbumRows(List<GridRow> rows, double y, List<Item> all, double width)
        {
            var cards = AlbumCards(all); current = new List<Item>();
            SubAction("New album", () => NewAlbum(null), true, "Make an album - then pick photos for it");
            SubTitle("Albums", cards.Count == 0 ? null : cards.Count + (cards.Count == 1 ? " album" : " albums"));
            if (cards.Count == 0) return Layout.Add(rows, y, Note("No albums yet", "Make one with New album, or select photos and choose Add to album. A folder you make in the library (next to the year folders) is an album too."));
            var aCols = Math.Max(2, (int)Math.Floor(width / 202)); var aTile = Math.Floor(width / aCols) - 6;
            for (int i = 0; i < cards.Count; i += aCols) y = Layout.Add(rows, y, new GridRow { Kind = RowKind.Albums, Albums = cards.Skip(i).Take(aCols).ToList(), Tile = aTile, H = aTile * 0.75 + 62 });
            return y;
        }
        Album OpenAlbum { get { return albumOpen != null && albumOpen.StartsWith("a:") ? E.Albums.ById(albumOpen.Substring(2)) : null; } }
        double AlbumOpenRows(List<GridRow> rows, double y, List<Item> all, int cols, double tile)
        {
            var own = OpenAlbum; var folder = albumOpen.StartsWith("f:") ? albumOpen.Substring(2) : null;
            if (own == null && folder == null) { albumOpen = null; return AlbumRows(rows, y, all, timeline.ContentWidth - 14); }
            current = own != null ? AlbumStore.ItemsOf(own, E.Lib.Index) : all.Where(i => string.Equals(i.Album, folder, StringComparison.OrdinalIgnoreCase)).ToList();
            var back = Ghost("All albums"); back.Click += (s, e) => { albumOpen = null; selected.Clear(); FillGrid(false); }; DockPanel.SetDock(back, Dock.Left); back.Margin = new Thickness(-8, 0, 8, 0); subBar.Children.Add(back);
            if (own != null)
            {
                var narrow = (ActualWidth > 0 ? ActualWidth : snapWidth) < 824;
                var del = SubAction(narrow ? "Delete album" : "Delete album", () => DeleteAlbum(own), false, "Delete the album - the photos stay in your library"); if (narrow) { del.Tag = "icon"; del.Padding = new Thickness(9, 7, 9, 7); }
                var ren = SubAction("Rename", () => AskText("Rename album", null, own.Name, "Rename", n => { E.Albums.Rename(own, n); FillGrid(true); })); if (narrow) { ren.Tag = "icon"; ren.Padding = new Thickness(9, 7, 9, 7); ren.ToolTip = "Rename"; }
            }
            SubTitle(own != null ? own.Name : folder, current.Count.ToString("N0") + (current.Count == 1 ? " item" : " items") + (folder != null ? " · a folder in your library" : ""));
            if (current.Count == 0) y = Layout.Add(rows, y, Note("Nothing in this album yet", "In Photos, select photos with the round check (or Ctrl+click) and choose Add to album."));
            return Layout.Photos(rows, y, current, cols, tile, ByDay);
        }
        void NewAlbum(List<Item> with)
        {
            AskText("New album", with != null && with.Count > 0 ? "With the " + (with.Count == 1 ? "photo" : with.Count.ToString("N0") + " items") + " you picked." : "Then select photos in Photos and choose Add to album.", "", "Make album", n =>
            {
                var a = E.Albums.Create(n, with == null ? null : with.Select(i => i.Id), Snap.On ? SnapNow : DateTime.Now);
                selected.Clear(); view = "albums"; albumOpen = "a:" + a.Id; FillGrid(false); E.Edited();
            });
        }
        void DeleteAlbum(Album a)
        {
            if (!HallowDialog.Confirm(this, "Delete the album \"" + a.Name + "\"?", "Only the album goes - its photos stay in your library, on your phone and on your NAS.", "Delete album", "Keep it", true)) return;
            E.Albums.Delete(a); albumOpen = null; selected.Clear(); FillGrid(false); E.Edited();
        }
        void AddToAlbum(FrameworkElement anchor, List<Item> items)
        {
            if (items.Count == 0) return;
            var list = new List<Tuple<string, Action>> { Tuple.Create("New album...", (Action)(() => NewAlbum(items))) };
            var recent = E.Albums.All.OrderByDescending(a => a.Created).Take(12).ToList();
            if (recent.Count > 0) list.Add(Tuple.Create("-", (Action)null));
            foreach (var a in recent) { var al = a; list.Add(Tuple.Create(a.Name, (Action)(() => { E.Albums.Add(al, items.Select(i => i.Id)); selected.Clear(); FillGrid(true); Toast(E.Albums.ById(al.Id) == null ? "That album was just deleted from your phone" : "Added to " + al.Name, null); E.Edited(); }))); }
            Menu(anchor, list);
        }

        // ---- duplicates
        double DupeRows(List<GridRow> rows, double y, List<Item> all, double width)
        {
            current = new List<Item>();
            if (dupes == null && !fingerprinting) dupes = Dupes.Find(all, E.Lib.Extras(), Dupes.LoadNotDupes(), Dupes.DistanceFor(S.Similar), Dupes.WindowFor(S.SimilarHours));
            var list = dupes ?? new List<DupeGroup>();
            var back = Ghost("Photos"); back.Content = "All photos"; back.Click += (s, e) => SetView("photos"); DockPanel.SetDock(back, Dock.Left); back.Margin = new Thickness(-8, 0, 8, 0); subBar.Children.Add(back);
            int exact = list.Count(g => g.Exact), alike = list.Count - exact;
            SubTitle("Duplicates", fingerprinting ? dupeStatus : list.Count == 0 ? null : (exact > 0 ? exact + (exact == 1 ? " exact copy" : " exact copies") : "") + (exact > 0 && alike > 0 ? " · " : "") + (alike > 0 ? alike + (alike == 1 ? " set of look-alikes" : " sets of look-alikes") : ""));
            var opt = SimilarOptions(); opt.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));   // 1.3: how alike, how far apart (two lines only if one is too narrow)
            y = Layout.Add(rows, y, new GridRow { Kind = RowKind.Card, H = opt.DesiredSize.Width > width ? 80 : 44, Make = SimilarOptions });
            if (fingerprinting && list.Count == 0) return Layout.Add(rows, y, Note("Comparing your photos...", "Each photo gets a small fingerprint once (kept with the library) - after that this is quick."));
            if (list.Count == 0) return Layout.Add(rows, y, Note("No duplicates", "No copies of the same photo, and no look-alikes taken close together (try Looser or a wider time above). Photos you keep anyway (Not duplicates) stay out of this list."));
            double t = Math.Min(200, Math.Max(120, Math.Floor((width - 32) / 4) - 10));
            foreach (var g in list)
            {
                int per = Math.Max(1, (int)Math.Floor((width - 32 + 10) / (t + 10))); int lines = (g.Items.Count + per - 1) / per;
                y = Layout.Add(rows, y, new GridRow { Kind = RowKind.Dupe, Dupe = g, Tile = t, H = 16 + 46 + lines * (t + 64) + 16 + 12 });
            }
            return y;
        }
        // 1.3: Look-alikes - Close / Looser, taken within 2 hours / a day / a week (remembered; exact copies are always shown)
        FrameworkElement SimilarOptions()
        {
            var wp = new WrapPanel { VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 2, 0, 0) };
            Func<string, TextBlock> label = t => new TextBlock { Text = t, Foreground = Res("Muted"), FontSize = 11.5, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 4) };
            Action redo = () => { S.Save(); dupes = null; keepOf.Clear(); FillGrid(true); };
            var how = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 14, 0) };
            how.Children.Add(label("Look-alikes"));
            how.Children.Add(Pills(new[] { new[] { "close", "Very alike" }, new[] { "looser", "Looser" } }, S.Similar == "looser" ? "looser" : "close", k => { S.Similar = k; redo(); }));
            var when = new StackPanel { Orientation = Orientation.Horizontal };
            when.Children.Add(label("Within"));
            when.Children.Add(Pills(new[] { new[] { "2", "2 hours" }, new[] { "24", "A day" }, new[] { "168", "A week" } }, Dupes.WindowHours.Contains(S.SimilarHours) ? S.SimilarHours.ToString(CultureInfo.InvariantCulture) : "2", k => { S.SimilarHours = int.Parse(k, CultureInfo.InvariantCulture); redo(); }));
            wp.Children.Add(how); wp.Children.Add(when);
            return wp;
        }
        void StartFingerprints()
        {
            if (fingerprinting) return;
            var lib = E.Lib; var todo = Dupes.Missing(lib);
            if (todo.Count == 0) return;
            if (Snap.On) { foreach (var it in todo) Dupes.Fingerprint(lib, it); return; }
            fingerprinting = true; dupeStatus = "Comparing your photos - 0 of " + todo.Count.ToString("N0");
            var th = new Thread(() =>
            {
                var last = DateTime.UtcNow;
                for (int i = 0; i < todo.Count && !exiting; i++)
                {
                    Dupes.Fingerprint(lib, todo[i]);
                    if ((DateTime.UtcNow - last).TotalMilliseconds > 400) { last = DateTime.UtcNow; var n = i + 1; Dispatcher.BeginInvoke(new Action(() => { dupeStatus = "Comparing your photos - " + n.ToString("N0") + " of " + todo.Count.ToString("N0"); if (view == "duplicates") FillGrid(true); })); }
                    if (i % 500 == 499) lib.Index.Save();
                }
                lib.Index.Save();
                Dispatcher.BeginInvoke(new Action(() => { fingerprinting = false; dupes = null; if (view == "duplicates") FillGrid(true); }));
            }) { IsBackground = true, Name = "fingerprints", Priority = ThreadPriority.BelowNormal };
            th.SetApartmentState(ApartmentState.STA); th.Start();
        }
        FrameworkElement DupeCard(DupeGroup g, double t)
        {
            Item keep; if (!keepOf.TryGetValue(g, out keep) || !g.Items.Contains(keep)) keep = keepOf[g] = Dupes.Best(g);
            var sp = new StackPanel();
            var head = new DockPanel { Margin = new Thickness(0, 0, 0, 12) };
            var go = new Button { Content = "Keep this one", Style = (Style)FindResource("Btn"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 0, 0), ToolTip = "The others go to Trash (30 days)" };
            var not = Ghost("Not duplicates"); not.VerticalAlignment = VerticalAlignment.Center; not.ToolTip = "Keep all of them and don't show these together again";
            if ((ActualWidth > 0 ? ActualWidth : snapWidth) < 824) { not.Tag = "icon"; not.Padding = new Thickness(9, 7, 9, 7); not.ToolTip = "Not duplicates - keep all of them and don't show these together again"; }   // 1.5: room for the title, like the selection's buttons
            DockPanel.SetDock(go, Dock.Right); DockPanel.SetDock(not, Dock.Right); head.Children.Add(go); head.Children.Add(not);
            var span = g.Items.Max(i => i.Taken) - g.Items.Min(i => i.Taken);
            var hs = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            hs.Children.Add(new TextBlock { Text = g.Exact ? "The same photo, " + g.Items.Count + " times" : g.Items.Count + " look-alikes", FontSize = 13.5, FontWeight = FontWeights.SemiBold });
            hs.Children.Add(new TextBlock { Text = g.Exact ? "Exactly the same file content in different folders" : "Taken " + (span.TotalMinutes < 1 ? "within a minute" : span.TotalMinutes < 60 ? "within " + Math.Ceiling(span.TotalMinutes) + " minutes" : span.TotalHours < 48 ? "within " + Math.Ceiling(span.TotalHours) + " hours" : "within " + Math.Ceiling(span.TotalDays) + " days") + " - pick the one to keep", Foreground = Res("Muted"), FontSize = 11.5, TextTrimming = TextTrimming.CharacterEllipsis });
            head.Children.Add(hs); sp.Children.Add(head);
            var wrap = new WrapPanel();
            foreach (var it in g.Items)
            {
                var one = it; var isKeep = it == keep;
                var cell = new StackPanel { Width = t, Margin = new Thickness(0, 0, 10, 8), Cursor = Cursors.Hand };
                var pic = new Grid { Width = t, Height = t, Background = Res("PanelHi") }; pic.Clip = new RectangleGeometry(new Rect(0, 0, t, t), 12, 12);
                pic.Children.Add(Icons.Make("image", 22, Res("Panel")));
                pic.Children.Add(new Image { Stretch = Stretch.UniformToFill, Source = Thumbs.Cached(it.Id) ?? Thumbs.Load(it.Id) });
                pic.Children.Add(new Border { BorderBrush = isKeep ? Res("AccentFill") : Brushes.Transparent, BorderThickness = new Thickness(3), CornerRadius = new CornerRadius(12) });
                if (isKeep) pic.Children.Add(new Border { Background = Res("AccentFill"), CornerRadius = new CornerRadius(16), Padding = new Thickness(8, 2, 8, 3), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(8), Child = new TextBlock { Text = "Keep", FontSize = 11, FontWeight = FontWeights.SemiBold, Foreground = Res("AccentOn") } });
                cell.Children.Add(pic);
                var where = Path.GetDirectoryName(it.P); where = string.IsNullOrEmpty(where) ? "the library's top folder" : where;
                cell.Children.Add(new TextBlock { Text = it.Name, FontSize = 12, FontWeight = isKeep ? FontWeights.SemiBold : FontWeights.Normal, Margin = new Thickness(2, 6, 0, 0), TextTrimming = TextTrimming.CharacterEllipsis });
                cell.Children.Add(new TextBlock { Text = (it.W > 0 ? it.W + " x " + it.H + " · " : "") + Size(it.Size), Foreground = Res("Muted"), FontSize = 11, Margin = new Thickness(2, 1, 0, 0), TextTrimming = TextTrimming.CharacterEllipsis });
                cell.Children.Add(new TextBlock { Text = where + " · " + it.Taken.ToString("HH:mm:ss", CultureInfo.InvariantCulture), Foreground = Res("Muted"), FontSize = 11, Margin = new Thickness(2, 0, 0, 0), TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = it.P });
                cell.MouseLeftButtonUp += (s, e) => { keepOf[g] = one; timeline.Rebuild(); };
                wrap.Children.Add(cell);
            }
            sp.Children.Add(wrap);
            go.Content = "Keep this one, move " + (g.Items.Count - 1) + " to Trash";
            go.Click += (s, e) => KeepOne(g, keepOf[g]);
            not.Click += (s, e) => { var set = Dupes.LoadNotDupes(); set.Add(g.Key); Dupes.SaveNotDupes(set); if (dupes != null) dupes.Remove(g); FillGrid(true); };
            return Pad(new Border { Background = Res("Panel"), CornerRadius = new CornerRadius(16), Padding = new Thickness(16, 14, 16, 10), Child = sp }, new Thickness(0, 0, 14, 12));
        }
        void KeepOne(DupeGroup g, Item keep)
        {
            var others = g.Items.Where(i => i != keep).ToList();
            if (!Removals.CanDelete(E.Lib)) { NoBin(); return; }
            var keptExtra = E.Lib.Index.ByPath(keep.P) == null;
            var put = E.Lib.Trash.Put(others, Snap.On ? SnapNow : DateTime.Now);
            if (put.Count == 0) return;
            if (keptExtra) E.Rescan();   // the copy you kept takes the original's place in the index
            if (dupes != null) dupes.Remove(g);
            E.Edited(); FillGrid(true);
            Toast((put.Count == 1 ? "1 copy" : put.Count + " copies") + " moved to Trash", () => { E.Lib.Trash.Restore(put); E.Rescan(); dupes = null; FillGrid(true); });
        }

        // ---- trash
        double TrashRows(List<GridRow> rows, double y, int cols, double tile)
        {
            var list = E.Lib.Trash.List(); current = new List<Item>();
            foreach (var e in list) trashOf[e.It] = e;
            var items = list.Select(e => e.It).OrderByDescending(i => i.Taken).ToList();
            var back = Ghost("All photos"); back.Click += (s, e) => SetView("photos"); DockPanel.SetDock(back, Dock.Left); back.Margin = new Thickness(-8, 0, 8, 0); subBar.Children.Add(back);
            if (list.Count > 0) SubAction("Empty Trash", () => EmptyTrash(list), false, "Everything in Trash goes to the Windows Recycle Bin");
            SubTitle("Trash", list.Count == 0 ? null : list.Count.ToString("N0") + (list.Count == 1 ? " item · " : " items · ") + Size(E.Lib.Trash.Bytes));
            y = Layout.Add(rows, y, Note(list.Count == 0 ? "Trash is empty" : "Kept for 30 days", list.Count == 0 ? "What you delete waits here for 30 days - then it goes to the Windows Recycle Bin. Nothing is ever deleted for good."
                : "Select items to restore them. After 30 days they go to the Windows Recycle Bin, where you can still restore them."));
            return Layout.Photos(rows, y, items, cols, tile, false);
        }
        void EmptyTrash(List<TrashEntry> list)
        {
            if (!HallowDialog.Confirm(this, "Empty Trash?", list.Count.ToString("N0") + (list.Count == 1 ? " item goes" : " items go") + " to the Windows Recycle Bin, from where each one was - you can still restore them from there.", "Move to Recycle Bin", "Keep in Trash", true)) return;
            var n = E.Lib.Trash.Empty(list); selected.Clear(); E.Edited(); FillGrid(true);
            if (n < list.Count) HallowDialog.Info(this, "Some items stayed in Trash", (list.Count - n).ToString("N0") + " couldn't go to the Recycle Bin, so they're still in Trash - nothing was deleted.");
        }
        void NoBin() { HallowDialog.Info(this, "No Recycle Bin on this drive", "Your library is on a drive without a Recycle Bin (a network share or a USB drive), so Hallow Photos doesn't delete there - remove files in File Explorer if you're sure."); }

        // ---- selection
        bool Selecting { get { return selected.Count > 0; } }
        void ToggleSelect(Item it) { if (!selected.Remove(it)) selected.Add(it); UpdateSelBar(); timeline.Rebuild(); }
        public void ClearSelection() { if (selected.Count == 0) return; selected.Clear(); UpdateSelBar(); timeline.Rebuild(); }
        List<Item> Picked() { return selected.ToList(); }
        void UpdateSelBar()
        {
            selBar.Children.Clear();
            var on = selected.Count > 0; selBar.Visibility = on ? Visibility.Visible : Visibility.Collapsed; viewPills.Visibility = on ? Visibility.Hidden : Visibility.Visible;
            if (!on) return;
            var narrow = (ActualWidth > 0 ? ActualWidth : snapWidth) < 964;
            Func<string, string, Action, Button> act = (label, tip, a) =>
            {
                var b = Ghost(label); b.ToolTip = tip; b.Margin = new Thickness(0, 0, 2, 0); b.VerticalAlignment = VerticalAlignment.Center;
                if (narrow) { b.Tag = "icon"; b.Padding = new Thickness(9, 7, 9, 7); }
                b.Click += (s, e) => a(); selBar.Children.Add(b); return b;
            };
            var x = Ghost("x"); x.ToolTip = "Clear the selection (Esc)"; x.Padding = new Thickness(9, 7, 9, 7); x.Click += (s, e) => ClearSelection(); selBar.Children.Add(x);
            selBar.Children.Add(new TextBlock { Text = selected.Count.ToString("N0") + " selected", FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0, 12, 0) });
            if (view == "trash" && albumOpen == null && search.Text.Length == 0)
            {
                var r = AccentBtn("Restore"); r.ToolTip = "Back into your library, where each one was"; r.Margin = new Thickness(0, 0, 6, 0); r.Click += (s, e) => RestoreSelected(); selBar.Children.Add(r);
                act("Move to Recycle Bin", "Now, instead of after 30 days", () => EmptyTrash(Picked().Where(trashOf.ContainsKey).Select(i => trashOf[i]).ToList()));
                return;
            }
            var all = Picked(); var allFav = all.All(i => i.Fav);
            act(allFav ? "Unfavourite" : "Favourite", "Heart them (F)", () => FavSelected());
            Button add = null; add = act("Add to album", "Add to an album", () => AddToAlbum(add, Picked()));
            var own = view == "albums" ? OpenAlbum : null;
            if (own != null)
            {
                act("Remove from album", "Out of this album - the photos stay in your library", () => { E.Albums.Remove(own, Picked().Select(i => i.Id)); selected.Clear(); FillGrid(true); E.Edited(); });
                if (selected.Count == 1) act("Use as cover", "This album's cover", () => { E.Albums.SetCover(own, selected.First().Id); selected.Clear(); FillGrid(true); });
            }
            act("Delete", "Move to Trash (Delete)", () => DeleteSelected());
        }
        void FavSelected() { var on = Moments.ToggleFav(E.Lib, Picked()); E.Edited(); if (view == "favourites" && !on) { selected.Clear(); FillGrid(true); } else { UpdateSelBar(); timeline.Rebuild(); } }
        void DeleteSelected() { DeleteItems(Picked()); }
        void DeleteItems(List<Item> items)
        {
            if (items.Count == 0) return;
            if (!Removals.CanDelete(E.Lib)) { NoBin(); return; }
            var n = items.Count; var what = n == 1 ? (items[0].Type == "video" ? "this video" : "this photo") : n.ToString("N0") + " items";
            if (!HallowDialog.Confirm(this, "Move " + what + " to Trash?", "They leave your library on this PC (and the phone's view of it). They stay in Trash for 30 days - restore them from Library > More > Trash. The copies on your phone aren't touched." + (!string.IsNullOrWhiteSpace(S.NasDir) && S.NasMirrorDeletes ? " Mirror removals is on: when Trash is emptied, their NAS copies are moved into \"" + Nas.RemovedFolder + "\" on the NAS." : ""), "Move to Trash", "Cancel", true)) return;
            var put = E.Lib.Trash.Put(items, Snap.On ? SnapNow : DateTime.Now);
            selected.Clear(); E.Edited(); FillGrid(true);
            if (put.Count > 0) Toast((put.Count == 1 ? "1 item" : put.Count.ToString("N0") + " items") + " moved to Trash", () => { E.Lib.Trash.Restore(put); E.Edited(); FillGrid(true); });
        }
        void RestoreSelected()
        {
            var list = Picked().Where(trashOf.ContainsKey).Select(i => trashOf[i]).ToList();
            var n = E.Lib.Trash.Restore(list); selected.Clear(); E.Edited(); FillGrid(true);
            Toast((n == 1 ? "1 item" : n.ToString("N0") + " items") + " back in your library", null);
        }

        // ---- a short note at the bottom ("Moved to Trash - Undo")
        Border toast; DispatcherTimer toastTimer;
        public string LastToast;
        void Toast(string text, Action undo)
        {
            LastToast = text;
            if (statusText == null) return;
            statusText.Text = text;
            if (toast == null)
            {
                toast = new Border { Background = Res("PanelHi"), CornerRadius = new CornerRadius(12), Padding = new Thickness(12, 4, 4, 4), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(16, 0, 16, 16), MaxWidth = 460 };
                var host = timeline.Parent as Grid; if (host != null) host.Children.Add(toast);
            }
            var dp = new DockPanel();
            if (undo != null) { var u = Ghost("Undo"); u.Margin = new Thickness(0); u.Click += (s, e) => { toast.Visibility = Visibility.Collapsed; undo(); }; DockPanel.SetDock(u, Dock.Right); dp.Children.Add(u); }
            dp.Children.Add(new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 4, 12, 4), TextTrimming = TextTrimming.CharacterEllipsis });
            toast.Child = dp; toast.Visibility = Visibility.Visible;
            if (Snap.On) return;
            if (toastTimer == null) { toastTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(8) }; toastTimer.Tick += (s, e) => { toastTimer.Stop(); if (toast != null) toast.Visibility = Visibility.Collapsed; }; }
            toastTimer.Stop(); toastTimer.Start();
        }

        // ---- keys on the library page
        void LibraryKey(KeyEventArgs e)
        {
            if (page != "library" || HallowDialog.IsOpen || Asking || e.Handled) return;
            if (Keyboard.FocusedElement is TextBox) return;
            var ctrl = (Keyboard.Modifiers & ModifierKeys.Control) != 0;
            if (e.Key == Key.Escape) { if (Selecting) ClearSelection(); else if (mapPick != null) { mapPick = null; FillGrid(false); } else if (albumOpen != null) { albumOpen = null; FillGrid(false); } else return; e.Handled = true; }
            else if (e.Key == Key.F && !ctrl && view != "trash") { var list = Selecting ? Picked() : hovered != null ? new List<Item> { hovered } : null; if (list == null) return; Moments.ToggleFav(E.Lib, list); E.Edited(); if (view == "favourites") FillGrid(true); else timeline.Rebuild(); UpdateSelBar(); e.Handled = true; }
            else if (e.Key == Key.Delete && view != "trash") { var list = Selecting ? Picked() : hovered != null ? new List<Item> { hovered } : null; if (list == null) return; DeleteItems(list); e.Handled = true; }
            else if (ctrl && e.Key == Key.A) { foreach (var i in view == "trash" ? trashOf.Keys.ToList() : current) selected.Add(i); UpdateSelBar(); timeline.Rebuild(); e.Handled = true; }
            else if (e.Key == Key.PageDown) { timeline.Page(1); e.Handled = true; }
            else if (e.Key == Key.PageUp) { timeline.Page(-1); e.Handled = true; }
            else if (e.Key == Key.Home) { timeline.Home(); e.Handled = true; }
            else if (e.Key == Key.End) { timeline.End(); e.Handled = true; }
        }

        // ================= rows and tiles =================
        FrameworkElement MakeRow(GridRow r)
        {
            switch (r.Kind)
            {
                case RowKind.Month:
                case RowKind.Day:
                    {
                        var month = r.Kind == RowKind.Month;
                        var sp = new DockPanel { VerticalAlignment = VerticalAlignment.Bottom };
                        if (r.Sub != null && month) { var sub = new TextBlock { Text = r.Sub, Foreground = Res("Muted"), FontSize = 11.5, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, 2) }; DockPanel.SetDock(sub, Dock.Right); sp.Children.Add(sub); }
                        sp.Children.Add(new TextBlock { Text = r.Head, FontSize = month ? 16 : 12.5, FontWeight = FontWeights.SemiBold, Foreground = month ? Res("Text") : Res("Soft"), VerticalAlignment = VerticalAlignment.Bottom, TextTrimming = TextTrimming.CharacterEllipsis });
                        return Pad(sp, new Thickness(0, month ? 20 : 8, 14, 6));
                    }
                case RowKind.Note:
                    {
                        var sp = new StackPanel();
                        sp.Children.Add(new TextBlock { Text = r.Head, FontSize = 15, FontWeight = FontWeights.SemiBold });
                        if (r.Sub != null) sp.Children.Add(new TextBlock { Text = r.Sub, Foreground = Res("Muted"), FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0), MaxWidth = 640, HorizontalAlignment = HorizontalAlignment.Left });
                        return Pad(sp, new Thickness(0, 14, 14, 0));
                    }
                case RowKind.Albums:
                    {
                        var row = new StackPanel { Orientation = Orientation.Horizontal };
                        foreach (var a in r.Albums) row.Children.Add(AlbumTile(a, r.Tile));
                        return Pad(row, new Thickness(0, 8, 0, 0));
                    }
                case RowKind.Memories: return MemoriesRow(r);
                case RowKind.Dupe: return DupeCard(r.Dupe, r.Tile);
                case RowKind.Card: return r.Make != null ? r.Make() : new Border();
                default:
                    {
                        if (r.Days != null)   // short days side by side, each with its own heading
                        {
                            var c = new Canvas();
                            foreach (var d in r.Days)
                            {
                                var sw = d.Count * (r.Tile + Layout.Gap) - Layout.Gap;
                                var head = new TextBlock { Text = d.Head, FontSize = 12.5, FontWeight = FontWeights.SemiBold, Foreground = Res("Soft"), TextTrimming = TextTrimming.CharacterEllipsis, Width = sw, ToolTip = d.Head };
                                Canvas.SetLeft(head, d.X); Canvas.SetTop(head, Layout.DayH - 23); c.Children.Add(head);
                                var tiles = new StackPanel { Orientation = Orientation.Horizontal };
                                for (int i = d.From; i < d.From + d.Count; i++) tiles.Children.Add(Tile(r.Items[i], r.Tile, r.All, r.Start + i));
                                Canvas.SetLeft(tiles, d.X); Canvas.SetTop(tiles, Layout.DayH); c.Children.Add(tiles);
                            }
                            return c;
                        }
                        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 6) };
                        for (int i = 0; i < r.Items.Count; i++) row.Children.Add(Tile(r.Items[i], r.Tile, r.All, r.Start + i));
                        return row;
                    }
            }
        }
        FrameworkElement MemoriesRow(GridRow r)
        {
            var sp = new StackPanel();
            sp.Children.Add(new TextBlock { Text = "On this day", FontSize = 16, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 8) });
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            var w = timeline.ContentWidth - 14; var cw = Math.Min(260, Math.Max(150, Math.Floor(w / 4) - 10)); int fit = Math.Max(1, (int)Math.Floor((w + 10) / (cw + 10)));
            foreach (var m in r.Mem.Take(fit))
            {
                var mem = m;
                var g = new Grid { Width = cw, Height = 168, Margin = new Thickness(0, 0, 10, 0), Cursor = Cursors.Hand, Background = Res("Panel") };
                g.Clip = new RectangleGeometry(new Rect(0, 0, cw, 168), 16, 16);
                g.Children.Add(Icons.Make("images", 26, Res("PanelHi")));
                var cover = m.Items.FirstOrDefault(i => i.Type != "video") ?? m.Items[0];
                var img = new Image { Stretch = Stretch.UniformToFill }; g.Children.Add(img); SetThumb(img, cover);
                var shade = new LinearGradientBrush(Color.FromArgb(0, 0, 0, 0), Color.FromArgb(0xB0, 0x0A, 0x0B, 0x0E), 90);
                g.Children.Add(new Border { Background = shade, Height = 80, VerticalAlignment = VerticalAlignment.Bottom });
                var txt = new StackPanel { VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(12, 0, 12, 10) };
                txt.Children.Add(new TextBlock { Text = Moments.Ago(m.YearsAgo), Foreground = Brushes.White, FontSize = 15, FontWeight = FontWeights.SemiBold });
                txt.Children.Add(new TextBlock { Text = m.Day.Day + " " + MonthNames[m.Day.Month - 1] + " " + m.Day.Year + " · " + m.Items.Count + (m.Items.Count == 1 ? " item" : " items"), Foreground = new SolidColorBrush(Color.FromArgb(0xDD, 0xFF, 0xFF, 0xFF)), FontSize = 11.5, TextTrimming = TextTrimming.CharacterEllipsis });
                g.Children.Add(txt);
                var hover = new Border { Background = new SolidColorBrush(Color.FromArgb(0x22, 0xFF, 0xFF, 0xFF)), Opacity = 0 }; g.Children.Add(hover);
                g.MouseEnter += (s, e) => hover.Opacity = 1; g.MouseLeave += (s, e) => hover.Opacity = 0;
                g.ToolTip = Moments.Ago(m.YearsAgo) + " today";
                g.MouseLeftButtonUp += (s, e) => OpenViewer(mem.Items, 0);
                row.Children.Add(g);
            }
            sp.Children.Add(row);
            return Pad(sp, new Thickness(0, 10, 0, 0));
        }
        // a row's space inside its own height (the timeline sets each row's Height; a Margin would spill into the next row)
        static FrameworkElement Pad(FrameworkElement el, Thickness t) { return new Border { Padding = t, Child = el, Background = Brushes.Transparent }; }
        // ---- a thumbnail: the saved JPEG (loaded off the UI thread), or a quiet placeholder until Windows makes one
        readonly Dictionary<string, Image> live = new Dictionary<string, Image>();
        void SetThumb(Image img, Item it, string fileOverride = null)
        {
            var src = Thumbs.Cached(it.Id);
            if (src != null) { img.Source = src; return; }
            if (Snap.On) { img.Source = Thumbs.Load(it.Id); return; }
            if (live.Count > 3000) live.Clear();
            live[it.Id] = img; var id = it.Id; var full = fileOverride ?? E.Lib.Index.Full(it); var video = it.Type == "video"; var rot = it.Rot;
            ThreadPool.QueueUserWorkItem(_ => { var s = Thumbs.Load(id); if (s != null) Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() => { Image im; if (live.TryGetValue(id, out im) && im == img) img.Source = s; })); else Thumbs.Want(full, id, video, true, rot); });
        }
        public FrameworkElement Tile(Item it, double size, List<Item> all, int index)
        {
            TrashEntry te; trashOf.TryGetValue(it, out te);
            var sel = selected.Contains(it);
            var g = new Grid { Width = size, Height = size, Margin = new Thickness(0, 0, 6, 0), Cursor = Cursors.Hand, Background = Res("Panel") };
            g.Clip = new RectangleGeometry(new Rect(0, 0, size, size), 10, 10);
            g.Children.Add(Icons.Make(it.Type == "video" ? "film" : "image", 22, Res("PanelHi")));
            var img = new Image { Stretch = Stretch.UniformToFill };
            RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
            if (sel) img.Margin = new Thickness(size * 0.06);
            g.Children.Add(img);
            SetThumb(img, it, te != null ? E.Lib.Trash.HeldPath(te) : null);
            var dark = new SolidColorBrush(Color.FromArgb(0x99, 0x10, 0x12, 0x16));
            if (it.Type == "video" || it.Motion)
            {
                var badge = new Border { Background = dark, CornerRadius = new CornerRadius(16), Padding = new Thickness(6, 3, 6, 3), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(6) };
                badge.Child = Icons.Make(it.Type == "video" ? "play" : "circle-play", 10, Brushes.White); g.Children.Add(badge);
            }
            if (te != null)
            {
                var d = te.DaysLeft(Snap.On ? SnapNow : DateTime.Now);
                g.Children.Add(new Border { Background = dark, CornerRadius = new CornerRadius(16), Padding = new Thickness(7, 2, 7, 3), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(6),
                    Child = new TextBlock { Text = d <= 0 ? "today" : d == 1 ? "1 day" : d + " days", Foreground = Brushes.White, FontSize = 10.5 } });
            }
            else if (it.Fav)
            {
                var h = Icons.Make("heart", 13, Brushes.White); h.HorizontalAlignment = HorizontalAlignment.Right; h.VerticalAlignment = VerticalAlignment.Bottom; h.Margin = new Thickness(0, 0, 8, 8);
                h.Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 4, ShadowDepth = 0, Opacity = 0.7, Color = Colors.Black };
                g.Children.Add(h);
            }
            var hover = new Border { Background = new SolidColorBrush(Color.FromArgb(0x26, 0xFF, 0xFF, 0xFF)), Opacity = 0, IsHitTestVisible = false }; g.Children.Add(hover);
            if (sel) g.Children.Add(new Border { BorderBrush = Res("AccentFill"), BorderThickness = new Thickness(3), CornerRadius = new CornerRadius(10), IsHitTestVisible = false });
            // the round check (top left): always there while selecting, else on hover
            var check = new Border { Width = 22, Height = 22, CornerRadius = new CornerRadius(11), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(7),
                Background = sel ? Res("AccentFill") : new SolidColorBrush(Color.FromArgb(0x55, 0x10, 0x12, 0x16)), BorderBrush = sel ? Res("AccentFill") : Brushes.White, BorderThickness = new Thickness(1.5), Cursor = Cursors.Arrow, ToolTip = sel ? "Unselect" : "Select" };
            if (sel) check.Child = Icons.Make("check", 10, Res("AccentOn"));
            check.Opacity = Selecting || te != null ? 1 : 0; g.Children.Add(check);
            check.MouseLeftButtonUp += (s, e) => { ToggleSelect(it); e.Handled = true; };
            Border heart = null;
            if (te == null)
            {
                heart = new Border { Width = 28, Height = 28, CornerRadius = new CornerRadius(18), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(4), Background = Brushes.Transparent, Cursor = Cursors.Arrow, Opacity = 0, ToolTip = it.Fav ? "Unfavourite (F)" : "Favourite (F)" };
                var hi = Icons.Make(it.Fav ? "heart" : "heart-line", 15, Brushes.White);
                hi.Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 4, ShadowDepth = 0, Opacity = 0.7, Color = Colors.Black };
                heart.Child = hi; g.Children.Add(heart);
                heart.MouseLeftButtonUp += (s, e) => { Moments.ToggleFav(E.Lib, new List<Item> { it }); E.Edited(); if (view == "favourites") FillGrid(true); else timeline.Rebuild(); if (Selecting) UpdateSelBar(); e.Handled = true; };
            }
            g.MouseEnter += (s, e) => { hover.Opacity = 1; check.Opacity = 1; if (heart != null) heart.Opacity = 1; hovered = it; };
            g.MouseLeave += (s, e) => { hover.Opacity = 0; if (!Selecting && te == null) check.Opacity = 0; if (heart != null) heart.Opacity = 0; if (hovered == it) hovered = null; };
            g.ToolTip = MonthNames[it.Taken.Month - 1] + " " + it.Taken.Day + ", " + it.Taken.Year + "  " + it.Taken.ToString("HH:mm") + "\n" + it.Name;
            g.MouseLeftButtonUp += (s, e) =>
            {
                if (e.Handled) return;
                if (te != null || Selecting || (Keyboard.Modifiers & ModifierKeys.Control) != 0) ToggleSelect(it);
                else OpenViewer(all, index);
            };
            return g;
        }
        void ThumbReady(string id) { Image img; if (!live.TryGetValue(id, out img)) return; var s = Thumbs.Load(id); if (s != null) img.Source = s; }
        public FrameworkElement AlbumTile(AlbumCard a, double size)
        {
            var sp = new StackPanel { Width = size, Margin = new Thickness(0, 0, 6, 10), Cursor = Cursors.Hand };
            var g = new Grid { Width = size, Height = size * 0.75, Background = Res("Panel") }; g.Clip = new RectangleGeometry(new Rect(0, 0, size, size * 0.75), 14, 14);
            g.Children.Add(Icons.Make("images", 26, Res("PanelHi")));
            if (a.Cover != null) { var img = new Image { Stretch = Stretch.UniformToFill }; g.Children.Add(img); SetThumb(img, a.Cover); }
            if (a.Own == null)
            {
                var f = new Border { Background = new SolidColorBrush(Color.FromArgb(0x99, 0x10, 0x12, 0x16)), CornerRadius = new CornerRadius(16), Padding = new Thickness(6, 4, 6, 4), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(6), ToolTip = "A folder in your library" };
                f.Child = Icons.Make("folder", 10, Brushes.White); g.Children.Add(f);
            }
            sp.Children.Add(g);
            sp.Children.Add(new TextBlock { Text = a.Name, FontSize = 13, FontWeight = FontWeights.SemiBold, Margin = new Thickness(2, 8, 0, 0), TextTrimming = TextTrimming.CharacterEllipsis });
            sp.Children.Add(new TextBlock { Text = a.Count.ToString("N0") + (a.Count == 1 ? " item" : " items") + (a.Own == null ? " · folder" : ""), Foreground = Res("Muted"), FontSize = 11.5, Margin = new Thickness(2, 1, 0, 0) });
            sp.MouseLeftButtonUp += (s, e) => { albumOpen = (a.Own != null ? "a:" + a.Own.Id : "f:" + a.Name); selected.Clear(); FillGrid(false); };
            return sp;
        }
        // 1.3: a heart set from the phone - the hearts on the page and in an open viewer, as if you'd clicked it here
        void HeartsChanged()
        {
            if (timeline != null && page == "library") { if (view == "favourites") FillGrid(true); else timeline.Rebuild(); if (Selecting) UpdateSelBar(); }
            foreach (Window w in OwnedWindows) { var v = w as Viewer; if (v != null) v.RefreshHeart(); }
        }
        // 1.4: an album or Trash changed from the phone - the page as it is now (an album deleted there closes here), and photos that went to
        // Trash leave an open viewer
        void PhoneChanged()
        {
            if (timeline != null && page == "library") FillGrid(true);
            foreach (Window w in OwnedWindows) { var v = w as Viewer; if (v != null) v.DropTrashed(); }
        }
        void OpenViewer(List<Item> all, int index) { if (all == null || all.Count == 0) return; var v = new Viewer(E, all, index) { Owner = this }; v.Show(); }

        // ---- --snap: the window drawn into PNGs (made-up library), at a size
        public double snapWidth = 1000;
        public void SnapUpdate(string text) { updateBtn.Content = text; updateBtn.Visibility = text == null ? Visibility.Collapsed : Visibility.Visible; }   // 1.5
        public void PrepareSnap(double width) { snapWidth = width; lastWidth = 0; timeline.FallbackWidth = width - Rail.W - 28; map.FallbackWidth = width - Rail.W - 44; FillGrid(false); }
        public void SnapSearch(string q) { search.Text = q; FillGrid(false); }
        public void SnapView(string v, string album) { search.Text = ""; SetView(v); if (album != null) { var own = E.Albums.All.FirstOrDefault(a => a.Name == album); albumOpen = own != null ? "a:" + own.Id : "f:" + album; } FillGrid(false); }
        public void SnapScroll(double frac) { timeline.Offset = frac * timeline.Total; }
        public void SnapScrub(double frac) { timeline.SnapBubble(frac); }
        public void SnapSelect(int n) { selected.Clear(); foreach (var i in timeline.Rows.Where(r => r.Kind == RowKind.Tiles && r.Items != null && r.Y >= timeline.Offset - 1).SelectMany(r => r.Items).Take(n)) selected.Add(i); UpdateSelBar(); timeline.Rebuild(); }
        public void SnapMapPick() { var c = map.Biggest(); if (c != null) { mapPick = c; FillGrid(false); } }
        public void SnapNewAlbum() { NewAlbum(Picked()); }
        public void SnapCloseAsk() { CloseAsk(); }
        public FrameworkElement SnapMenu() { return MenuCard(new List<Tuple<string, Action>> { Tuple.Create("Duplicates", (Action)null), Tuple.Create("Trash (3)", (Action)null), Tuple.Create("-", (Action)null), Tuple.Create("✓ Group by day", (Action)null), Tuple.Create("Group by month", (Action)null) }, () => { }); }
        public Timeline TimelineView { get { return timeline; } }
        public MapView MapViewer { get { return map; } }
        public string View { get { return view; } }
        public int SelectedCount { get { return selected.Count; } }
        public void TestKey(Key k, Item hover) { hovered = hover; var ev = new KeyEventArgs(Keyboard.PrimaryDevice, new HwndSourceStub(), 0, k) { RoutedEvent = Keyboard.KeyDownEvent }; LibraryKey(ev); }
    }
}
