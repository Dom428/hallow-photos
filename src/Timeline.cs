// Hallow Photos 1.2 - the timeline: photos under month and day headings, drawn only where you're looking (a 50,000-photo library
// builds a few dozen tiles at a time), with a date scrubber down the right-hand side - the years (or months) at their place in the
// library; hover to see the month, click or drag to jump there. Layout is plain arithmetic (every row's top and height known up front),
// so jumping to any month is exact and scrolling never guesses.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace HallowPhotos
{
    public enum RowKind { Month, Day, Tiles, Albums, Memories, Note, Dupe, Card }
    public class GridRow
    {
        public RowKind Kind; public string Head, Sub; public double Tile, Y, H; public DateTime Date; public bool Dated;
        public List<Item> Items; public List<Item> All; public int Start;   // Tiles: these items, at Start in All (for the viewer)
        public List<DaySeg> Days;   // a row of short days side by side: each with its own heading above its tiles (null: plain tiles)
        public List<AlbumCard> Albums; public List<Memory> Mem; public DupeGroup Dupe; public Func<FrameworkElement> Make;
    }
    public class DaySeg { public string Head; public DateTime Date; public int From, Count; public double X; }   // From: index in the row's Items; X: left edge
    public class AlbumCard { public string Name; public int Count; public Item Cover; public Album Own; }

    public static class Layout
    {
        public const double MonthH = 54, DayH = 34, Gap = 6, ScrubW = 44, DayGap = 14;   // DayGap: extra space between days sharing a row
        static readonly string[] Months = CultureInfo.InvariantCulture.DateTimeFormat.MonthNames;
        static readonly string[] Days = CultureInfo.InvariantCulture.DateTimeFormat.AbbreviatedDayNames;
        public static string MonthTitle(DateTime t) { return Months[t.Month - 1] + " " + t.Year; }
        public static string DayTitle(DateTime t) { return Days[(int)t.DayOfWeek] + " " + t.Day + " " + Months[t.Month - 1]; }
        public static string Count(int photos, int videos)
        {
            return (photos > 0 ? photos.ToString("N0") + (photos == 1 ? " photo" : " photos") : "") + (photos > 0 && videos > 0 ? " · " : "") + (videos > 0 ? videos.ToString("N0") + (videos == 1 ? " video" : " videos") : "");
        }
        public static double Add(List<GridRow> rows, double y, GridRow r) { r.Y = y; rows.Add(r); return y + r.H; }
        // columns and tile size for a width (at least 3 across; tiles about 160 px)
        public static int Cols(double width) { return Math.Max(3, (int)Math.Floor(width / 136)); }
        public static double TileFor(double width, int cols) { return Math.Floor(width / cols) - Gap; }

        // items newest first -> month headings (and day headings), rows of tiles. Returns the y below the last row.
        public static double Photos(List<GridRow> rows, double y, List<Item> items, int cols, double tile, bool byDay)
        {
            int n = items.Count, i = 0;
            while (i < n)
            {
                var m0 = items[i].Taken; int j = i, photos = 0, videos = 0;
                while (j < n && items[j].Taken.Year == m0.Year && items[j].Taken.Month == m0.Month) { if (items[j].Type == "video") videos++; else photos++; j++; }
                y = Add(rows, y, new GridRow { Kind = RowKind.Month, Head = MonthTitle(m0), Sub = Count(photos, videos), Date = new DateTime(m0.Year, m0.Month, 1), Dated = true, H = MonthH });
                if (byDay)
                {
                    // short days share a row (Google Photos style); a day never splits unless it's wider than a row - then it gets
                    // its own heading row and full rows of tiles
                    double width = cols * (tile + Gap); int used = 0; GridRow pack = null;
                    for (int k = i; k < j; )
                    {
                        var d0 = items[k].Taken.Date; int e = k; while (e < j && items[e].Taken.Date == d0) e++;
                        int cnt = e - k;
                        if (pack != null && used + cnt > cols) { y = Add(rows, y, Spread(pack, width, tile)); pack = null; }
                        if (cnt > cols)
                        {
                            y = Add(rows, y, new GridRow { Kind = RowKind.Day, Head = DayTitle(d0), Sub = cnt.ToString("N0"), Date = d0, Dated = true, H = DayH });
                            y = Tiles(rows, y, items, k, e, cols, tile);
                        }
                        else
                        {
                            if (pack == null) { pack = new GridRow { Kind = RowKind.Tiles, Items = new List<Item>(), All = items, Start = k, Tile = tile, H = DayH + tile + Gap, Date = d0, Dated = true, Days = new List<DaySeg>() }; used = 0; }
                            pack.Days.Add(new DaySeg { Head = DayTitle(d0), Date = d0, From = pack.Items.Count, Count = cnt });
                            pack.Items.AddRange(items.GetRange(k, cnt)); used += cnt;
                        }
                        k = e;
                    }
                    if (pack != null) y = Add(rows, y, Spread(pack, width, tile));
                }
                else y = Tiles(rows, y, items, i, j, cols, tile);
                i = j;
            }
            return y;
        }
        // days packed by whole tiles; the room left over (if any) goes between them, at most DayGap each
        static GridRow Spread(GridRow pack, double width, double tile)
        {
            var slack = width - pack.Items.Count * (tile + Gap); var g = pack.Days.Count > 1 ? Math.Max(0, Math.Min(DayGap, slack / (pack.Days.Count - 1))) : 0;
            for (int s = 0; s < pack.Days.Count; s++) pack.Days[s].X = pack.Days[s].From * (tile + Gap) + s * g;
            return pack;
        }
        static double Tiles(List<GridRow> rows, double y, List<Item> items, int from, int to, int cols, double tile)
        {
            for (int s = from; s < to; s += cols)
                y = Add(rows, y, new GridRow { Kind = RowKind.Tiles, Items = items.GetRange(s, Math.Min(cols, to - s)), All = items, Start = s, Tile = tile, H = tile + Gap, Date = items[s].Taken, Dated = true });
            return y;
        }
        // the row at a y (binary search: rows are in order)
        public static int RowAt(List<GridRow> rows, double y)
        {
            int lo = 0, hi = rows.Count - 1, best = 0;
            while (lo <= hi) { int mid = (lo + hi) / 2; if (rows[mid].Y <= y) { best = mid; lo = mid + 1; } else hi = mid - 1; }
            return best;
        }
        // the first month heading of a month (for "jump to July 2024"), or -1
        // where a scrubber jump to height y lands: the heading of the month there
        public static int JumpRow(List<GridRow> rows, double y)
        {
            if (rows.Count == 0) return -1;
            var k = RowAt(rows, y);
            while (k > 0 && rows[k].Kind != RowKind.Month && rows[k].Dated && rows[k - 1].Dated && rows[k - 1].Date.Year == rows[k].Date.Year && rows[k - 1].Date.Month == rows[k].Date.Month) k--;
            return k;
        }
        public static int MonthRow(List<GridRow> rows, int year, int month)
        {
            for (int i = 0; i < rows.Count; i++) if (rows[i].Kind == RowKind.Month && rows[i].Date.Year == year && rows[i].Date.Month == month) return i;
            return -1;
        }
        // the scrubber's labels: years where the library spans 3 or more of them, else months; none closer than minGap pixels
        public static List<KeyValuePair<double, string>> ScrubLabels(List<GridRow> rows, double total, double height, double minGap)
        {
            var heads = rows.Where(r => r.Kind == RowKind.Month).ToList(); var list = new List<KeyValuePair<double, string>>();
            if (heads.Count == 0 || total <= 0 || height <= 0) return list;
            bool years = heads.Select(r => r.Date.Year).Distinct().Count() >= 3; double last = double.NegativeInfinity; int lastYear = -1;
            foreach (var r in heads)
            {
                if (years && r.Date.Year == lastYear) continue; lastYear = r.Date.Year;
                var y = r.Y / total * height; if (y - last < minGap) continue;
                list.Add(new KeyValuePair<double, string>(y, years ? r.Date.Year.ToString() : Months[r.Date.Month - 1].Substring(0, 3) + (r.Date.Month == 1 || list.Count == 0 ? " " + r.Date.Year.ToString().Substring(2) : "")));
                last = y;
            }
            return list;
        }
    }

    // the scrolling surface: rows placed by their own top, built when they come near the screen, dropped when they leave
    public class Timeline : Grid
    {
        readonly Canvas surface = new Canvas { ClipToBounds = true, Background = Brushes.Transparent, Focusable = false };
        readonly Canvas scrub = new Canvas { Background = Brushes.Transparent, Width = Layout.ScrubW, ClipToBounds = true, Cursor = Cursors.Hand };
        readonly Grid over = new Grid { IsHitTestVisible = false };
        readonly Border marker = new Border { Width = 4, CornerRadius = new CornerRadius(2) };
        readonly Border bubble = new Border { CornerRadius = new CornerRadius(6), Padding = new Thickness(10, 4, 10, 5), Visibility = Visibility.Collapsed, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top };
        readonly TextBlock bubbleText = new TextBlock { FontSize = 12, FontWeight = FontWeights.SemiBold };
        List<GridRow> rows = new List<GridRow>(); double total, offset;
        readonly Dictionary<GridRow, FrameworkElement> live = new Dictionary<GridRow, FrameworkElement>();
        public Func<GridRow, FrameworkElement> Make;
        public Func<string, Brush> Res;
        public Brush Accent;
        public double FallbackWidth = 900, FallbackHeight = 560;   // --snap draws before anything is on screen
        public event Action Scrolled;

        public Timeline()
        {
            ColumnDefinitions.Add(new ColumnDefinition()); ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            Children.Add(surface); SetColumn(scrub, 1); Children.Add(scrub);
            SetColumnSpan(over, 2); Children.Add(over);
            bubble.Child = bubbleText; over.Children.Add(bubble);
            scrub.Children.Add(marker);
            surface.SizeChanged += (s, e) => { Realize(); DrawScrub(); };
            scrub.SizeChanged += (s, e) => DrawScrub();
            PreviewMouseWheel += (s, e) => { if (total > ViewH) { Offset -= e.Delta * 1.1; e.Handled = true; } };
            scrub.MouseLeftButtonDown += (s, e) => { scrub.CaptureMouse(); Jump(e.GetPosition(scrub).Y); e.Handled = true; };
            scrub.MouseMove += (s, e) => { var y = e.GetPosition(scrub).Y; if (scrub.IsMouseCaptured) Jump(y); ShowBubble(y); };
            scrub.MouseLeftButtonUp += (s, e) => { scrub.ReleaseMouseCapture(); };
            scrub.MouseLeave += (s, e) => { if (!scrub.IsMouseCaptured) bubble.Visibility = Visibility.Collapsed; };
            scrub.LostMouseCapture += (s, e) => { if (!scrub.IsMouseOver) bubble.Visibility = Visibility.Collapsed; };
        }
        public double ViewH { get { return surface.ActualHeight > 0 ? surface.ActualHeight : FallbackHeight; } }
        public double ContentWidth { get { return surface.ActualWidth > 0 ? surface.ActualWidth : FallbackWidth - Layout.ScrubW; } }
        public double Total { get { return total; } }
        public List<GridRow> Rows { get { return rows; } }
        public int LiveCount { get { return live.Count; } }
        public double Offset
        {
            get { return offset; }
            set { var v = Math.Max(0, Math.Min(Math.Max(0, total - ViewH), value)); if (Math.Abs(v - offset) < 0.01 && live.Count > 0) return; offset = v; Realize(); PlaceMarker(); if (Scrolled != null) Scrolled(); }
        }
        public void SetRows(List<GridRow> list, bool keepOffset)
        {
            Clear(); rows = list ?? new List<GridRow>(); bubble.Visibility = Visibility.Collapsed;
            total = rows.Count == 0 ? 0 : rows[rows.Count - 1].Y + rows[rows.Count - 1].H + 24;
            offset = keepOffset ? Math.Max(0, Math.Min(Math.Max(0, total - ViewH), offset)) : 0;
            Realize(); DrawScrub();
        }
        public void Rebuild() { Clear(); Realize(); }   // the rows on screen again (a selection or a heart changed)
        void Clear() { foreach (var el in live.Values) surface.Children.Remove(el); live.Clear(); }
        public void Page(int dir) { Offset += dir * ViewH * 0.9; }
        public void Home() { Offset = 0; }
        public void End() { Offset = total; }
        public void ScrollTo(GridRow r) { if (r != null) Offset = r.Y; }

        void Realize()
        {
            if (Make == null) return;
            double vh = ViewH, w = ContentWidth, from = offset - 300, to = offset + vh + 300;
            var keep = new HashSet<GridRow>();
            if (rows.Count > 0)
                for (int k = Layout.RowAt(rows, Math.Max(0, from)); k < rows.Count && rows[k].Y < to; k++)
                {
                    var r = rows[k]; if (r.Y + r.H < from) continue; keep.Add(r);
                    FrameworkElement el;
                    if (!live.TryGetValue(r, out el)) { el = Make(r); live[r] = el; surface.Children.Add(el); }
                    el.Width = w; el.Height = r.H; Canvas.SetTop(el, Math.Round(r.Y - offset)); Canvas.SetLeft(el, 0);
                }
            foreach (var r in live.Keys.Where(x => !keep.Contains(x)).ToList()) { surface.Children.Remove(live[r]); live.Remove(r); }
        }

        // ---- the scrubber
        double ScrubH { get { return scrub.ActualHeight > 0 ? scrub.ActualHeight : FallbackHeight; } }
        void DrawScrub()
        {
            for (int i = scrub.Children.Count - 1; i >= 0; i--) if (scrub.Children[i] != marker) scrub.Children.RemoveAt(i);
            var h = ScrubH - 16;
            if (total > ViewH && h > 40)
                foreach (var l in Layout.ScrubLabels(rows, total, h, 22))
                {
                    var t = new TextBlock { Text = l.Value, FontSize = 10.5, Foreground = Res != null ? Res("Muted") : Brushes.Gray, TextAlignment = TextAlignment.Right, Width = Layout.ScrubW - 12 };
                    Canvas.SetLeft(t, 0); Canvas.SetTop(t, 8 + l.Key - 7); scrub.Children.Add(t);
                }
            PlaceMarker();
        }
        void PlaceMarker()
        {
            var h = ScrubH - 16;
            if (total <= ViewH || h <= 40) { marker.Visibility = Visibility.Collapsed; return; }
            marker.Visibility = Visibility.Visible; marker.Background = Accent ?? Brushes.Orange;
            var mh = Math.Max(18, ViewH / total * h); var y = offset / total * h;
            marker.Height = mh; Canvas.SetTop(marker, 8 + Math.Min(h - mh, y)); Canvas.SetLeft(marker, Layout.ScrubW - 7);
        }
        void Jump(double y)
        {
            var h = ScrubH - 16; if (total <= ViewH || h <= 0) return;
            var at = Math.Max(0, Math.Min(1, (y - 8) / h)) * total;
            var k = Layout.JumpRow(rows, at);   // the heading of the month there, so a jump starts at the top of a month
            Offset = k < 0 ? 0 : rows[k].Y;
        }
        void ShowBubble(double y)
        {
            var h = ScrubH - 16; if (total <= ViewH || rows.Count == 0) { bubble.Visibility = Visibility.Collapsed; return; }
            var r = rows[Layout.RowAt(rows, Math.Max(0, Math.Min(1, (y - 8) / h)) * total)];
            if (!r.Dated) { bubble.Visibility = Visibility.Collapsed; return; }
            bubbleText.Text = Layout.MonthTitle(r.Date); bubbleText.Foreground = Res != null ? Res("Text") : Brushes.White;
            bubble.Background = Res != null ? Res("PanelHi") : Brushes.DimGray;
            bubble.Visibility = Visibility.Visible;   // just left of the scrubber, level with the pointer
            bubble.Margin = new Thickness(0, Math.Max(0, Math.Min((ActualHeight > 0 ? ActualHeight : FallbackHeight) - 30, y - 12)), Layout.ScrubW + 6, 0);
        }
        // --snap: the bubble shown as when hovering at a fraction of the way down
        public void SnapBubble(double frac) { ShowBubble(8 + frac * (ScrubH - 16)); }
    }
}
