// Hallow Photos 1.2 - the map: where your photos were taken, from the GPS the camera saved in each one (EXIF) - drawn on this PC on a
// simple world outline (a few hundred points, made for Hallow Photos - rough on purpose) and a grid of latitude / longitude lines. No map
// tiles, no place names, nothing is ever asked of a map service. Photos close together on screen join into one pin with a count;
// zoom in (the wheel, + / -) and they come apart. Click a pin to see its photos.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

namespace HallowPhotos
{
    public class Cluster { public double X, Y; public List<Item> Items = new List<Item>(); }

    public static class MapMath
    {
        public const double MinZoom = 1, MaxZoom = 400;
        // equirectangular: one degree = scale pixels; (cx, cy) the longitude / latitude in the middle of a vw x vh view
        public static Point ToScreen(double lat, double lon, double scale, double cx, double cy, double vw, double vh) { return new Point((lon - cx) * scale + vw / 2, (cy - lat) * scale + vh / 2); }
        public static Point ToGeo(Point p, double scale, double cx, double cy, double vw, double vh) { return new Point((p.X - vw / 2) / scale + cx, cy - (p.Y - vh / 2) / scale); }   // X = lon, Y = lat
        // photos in the same cell of the world (cell pixels at this scale) are one pin, placed at their average; only those on screen
        public static List<Cluster> Group(IEnumerable<Item> items, double scale, double cx, double cy, double vw, double vh, double cell)
        {
            var cells = new Dictionary<long, Cluster>();
            foreach (var it in items)
            {
                if (!it.Lat.HasValue || !it.Lon.HasValue) continue;
                var p = ToScreen(it.Lat.Value, it.Lon.Value, scale, cx, cy, vw, vh);
                if (p.X < -cell || p.Y < -cell || p.X > vw + cell || p.Y > vh + cell) continue;
                long gx = (long)Math.Floor((it.Lon.Value + 180) * scale / cell), gy = (long)Math.Floor((90 - it.Lat.Value) * scale / cell);
                var key = gx * 1000003L + gy; Cluster c;
                if (!cells.TryGetValue(key, out c)) { c = new Cluster(); cells[key] = c; }
                c.Items.Add(it); c.X += p.X; c.Y += p.Y;
            }
            var list = cells.Values.ToList();
            foreach (var c in list) { c.X /= c.Items.Count; c.Y /= c.Items.Count; c.Items = c.Items.OrderByDescending(i => i.Taken).ToList(); }
            return list.OrderBy(c => c.Items.Count).ToList();   // the biggest drawn last (on top)
        }
        // the view that shows all of them: centre and scale (degrees padded, at most MaxZoom x the whole-world scale)
        public static void Fit(IEnumerable<Item> items, double vw, double vh, out double scale, out double cx, out double cy)
        {
            var pts = items.Where(i => i.Lat.HasValue && i.Lon.HasValue).ToList();
            double world = Math.Min(vw / 360, vh / 180);
            if (pts.Count == 0) { scale = world; cx = 0; cy = 15; return; }
            double minLat = pts.Min(i => i.Lat.Value), maxLat = pts.Max(i => i.Lat.Value), minLon = pts.Min(i => i.Lon.Value), maxLon = pts.Max(i => i.Lon.Value);
            cx = (minLon + maxLon) / 2; cy = (minLat + maxLat) / 2;
            double w = Math.Max(0.02, (maxLon - minLon) * 1.4), h = Math.Max(0.02, (maxLat - minLat) * 1.4);
            scale = Math.Max(world, Math.Min(world * MaxZoom, Math.Min(vw / w, vh / h)));
        }
    }

    public static class WorldOutline
    {
        // lon, lat pairs; each shape closes on itself
        public static readonly double[][] Shapes = {
            new double[] { -168,65.5, -165,68.5, -156,71.3, -141,69.7, -128,70.2, -117,68.9, -108,68.5, -95,71.8, -86,69, -82,66, -86,62, -94,59, -92,57, -85,55.2, -82,52.8, -79,54.5, -77,60, -72,61.5, -65,60, -61,56, -56,52, -60,49.5, -66,49.2, -64,47, -60,46, -66,44.5, -70,43, -70,41.6, -74,40.5, -76,38, -76,35, -78,33.5, -81,31.5, -80.5,28, -80,25.2, -81.5,25.5, -82.8,27.8, -84,30, -88,30.3, -90,29.2, -94,29.6, -97.3,27.5, -97.5,24, -97.8,22, -96,19, -94.5,18.2, -91,19, -90.5,21, -87,21.5, -88,16, -84,15.5, -83.4,12, -82,9, -79.5,9.5, -77.3,8, -80,7.3, -83,8.4, -85.7,10.5, -87.5,13, -91.5,14, -94,16, -97,15.8, -101,17.5, -105.5,20, -105.6,23, -108,25.5, -112.5,29.5, -114.7,31.5, -113,28.5, -112,25, -110,23, -112,24.8, -115,28, -117,32.5, -120.5,34.5, -122.5,37.5, -124,40.5, -124.5,43, -124,46.5, -124.7,48.4, -123,49, -127,50.5, -130,54.5, -133,57, -137,58.5, -140,59.7, -146,60.8, -152,59, -157,57, -162,55, -158,58.5, -162,60, -165,62.5, -164,64.5 },
            new double[] { -77.3,8, -75.5,10.8, -72,11.8, -71.5,10.5, -68,10.6, -64,10.7, -61.5,10.6, -60,8.5, -57,6, -53,5.5, -51,4.2, -50,1.8, -48.5,-1, -44.5,-2.5, -40,-2.9, -37,-4.8, -35,-6.8, -35.2,-9, -37,-11, -38.9,-13.5, -39,-17.5, -40.8,-21, -42,-23, -45,-23.8, -48.5,-26.5, -48.7,-28.5, -51,-31, -53.3,-34, -55,-35, -57.5,-35.5, -57,-37.5, -59,-39, -62,-39, -62.3,-40.8, -65,-41, -64.5,-42.5, -65.5,-45, -67.5,-46.5, -65.8,-48, -68.3,-50, -69,-52, -68.5,-54.5, -71,-54, -74,-52, -75.5,-48, -74,-44, -73.7,-40, -73.5,-37, -71.6,-33, -71.4,-28.5, -70.5,-25, -70.2,-20, -71.4,-17.5, -76,-14, -78,-10, -80,-7.5, -81.2,-5, -80,-2.5, -80.5,0, -78.8,1.8, -77.5,4, -77.5,6.5 },
            new double[] { -17,21, -16.5,24.5, -14.5,26.5, -13,28, -10,29.5, -9.8,31.5, -6.8,34, -5.9,35.8, -2,35.1, 1,36.5, 5,36.9, 10,37.3, 11,35.5, 10.2,34.2, 11.3,33, 15.2,32.3, 19,30.3, 20,32, 22,32.8, 25,31.8, 29,30.9, 32.3,31.3, 34,27.5, 35.5,24, 37.2,21, 38.5,18, 39.7,15.5, 41.6,13.5, 43.3,12.5, 44.5,10.4, 51,11.8, 51.2,10.5, 49.8,6.5, 47.8,4, 46,2.5, 42,-1, 40,-3, 39.2,-6, 39.6,-9, 40.4,-11, 40.5,-15, 38,-17.5, 35.2,-21.5, 35.5,-24, 32.7,-26, 32.4,-28.5, 30.5,-31, 27.5,-33.5, 25,-34, 22,-34.2, 18.5,-34.2, 18.2,-32, 17,-29, 15.3,-27, 14.5,-22.5, 11.8,-17.5, 12,-13.5, 13.5,-11.5, 12.3,-6.5, 11.8,-3.5, 9.5,-1.5, 9.3,1, 9.7,4, 8.5,4.5, 6.5,4.3, 4.5,6.3, 1.5,6.1, -2,4.8, -5,5.1, -7.5,4.4, -9,5, -11.5,6.8, -13.2,8.4, -14.5,10.5, -16.7,12.4, -17.5,14.7, -16.5,16.5, -16.3,19 },
            new double[] { -9.5,37, -8.8,40, -8.9,42.8, -7.5,43.7, -1.8,43.4, -1.2,46, -2.5,47.3, -4.6,48.5, -1.5,48.7, 1.5,50.1, 3,51.2, 4.5,52.5, 5,53.4, 8,53.7, 8.6,55.5, 8.2,56.9, 10.5,57.7, 10.5,56, 10.8,54.5, 14,54.2, 18,54.8, 21,55.2, 21,56.8, 23.5,57, 24.2,58.5, 23.5,59.2, 28,59.5, 30,60, 26,60.3, 22.5,60.2, 21.5,61.5, 21.5,63.5, 25.4,65.2, 22.5,65.8, 21,64.5, 17.5,62.5, 18.5,60.2, 16.5,57, 14.5,56.2, 12.7,56.2, 11,58.8, 9.5,59, 6,58.1, 5,60, 5.2,62, 8,63.5, 12.5,66, 15,68.5, 19,70, 24,71, 28,71, 31,70, 33,69.3, 41,67.5, 40.5,64.6, 43.5,66.3, 44.5,68.5, 53.5,68.2, 60,68.8, 68.5,68.8, 69.5,73, 72.8,72.5, 75,72.8, 80,73.6, 87,74.9, 98,76, 104,77.7, 112,76, 113.5,73.5, 128,73, 131,71, 140,72.4, 150,71.5, 160,69.6, 170,70, 180,69, 180,65, 178,64.5, 174.5,61.8, 170.5,60, 163.5,59.8, 162,57.8, 163,56.2, 160,53, 156.5,51, 156,57, 159,61.5, 154,59.3, 148,59.3, 143,59.3, 137.5,56.3, 141,53, 141.4,49, 140,48, 135.5,43.8, 131.8,42.9, 129.5,40.9, 129.4,37, 126.5,34.4, 126.1,37.5, 125.1,39.5, 121.5,39.6, 121.8,40.8, 118,39.2, 117.6,38.5, 119,37.2, 122.5,37.4, 120.3,36, 119.2,34.6, 120.8,32.6, 121.9,31, 121.4,28.2, 119.8,25.6, 116.5,22.9, 113.5,22.2, 110.5,21.2, 108,21.5, 106.5,20, 105.8,18.8, 108,16, 109.2,13, 109,11.5, 105.5,8.7, 104.8,10.3, 102.5,12.3, 100.5,13.4, 99.2,10, 100.4,7.5, 102,6.2, 103.4,4, 104.2,1.4, 103.4,1.3, 101.3,2.9, 100.3,5.3, 98.4,8, 98.7,10.5, 98.4,13, 97.7,16.5, 95.3,15.8, 94.3,17.5, 94,19.5, 92.3,20.7, 91.5,22.5, 90,21.9, 88,21.7, 86.9,20.8, 85,19.4, 82,16.6, 80.2,13.8, 80,10.3, 78.2,8.9, 77.5,8.1, 76.2,9.9, 74.8,12.9, 73.4,16, 72.8,19, 72.6,21.3, 70.4,20.9, 68.8,22.3, 67.5,23.8, 66.6,25.4, 61.6,25.2, 57.3,25.7, 56.4,27.1, 54.7,26.5, 52,27.8, 50.1,30.2, 48.8,30.1, 48,29.5, 48.5,28.2, 50.2,26.1, 51.5,24.2, 54,24.1, 56.3,26.2, 56.4,24.9, 58.8,23.5, 59.8,22.3, 58.5,20.4, 57.8,18.9, 55.3,17.2, 52.2,15.6, 48.7,13.9, 45,12.8, 43.4,12.7, 42.7,15.7, 41.2,18.6, 39.1,21.7, 38.5,23.6, 36.5,26, 34.9,28.1, 34.6,29.5, 34.3,31.2, 34.9,32.8, 35.8,34.7, 36.1,36, 34.5,36.8, 32.5,36.1, 30,36.2, 28.2,36.7, 26.5,38.2, 26.2,39.5, 28.5,40.5, 29.2,41.2, 31.3,41.1, 34.2,42, 38.3,40.9, 41.5,41.5, 41.7,42.7, 38,44.5, 37.3,45.3, 39,47, 35,45.6, 33.5,44.5, 30.7,46.5, 29.6,45.3, 28.6,44, 27.7,42.6, 28,41.5, 26.4,40.6, 24,40.7, 22.6,40.3, 23.9,38.2, 22.8,36.5, 21.1,37.8, 20.2,39.6, 19.4,41.9, 16,43.5, 13.6,45.1, 12.3,45.3, 12.4,44.3, 14,42.5, 16.3,41.2, 18.5,40.1, 16.6,38.8, 15.7,38, 16.1,39.4, 15.6,40.1, 13,41.2, 11.2,42.4, 10.2,43.9, 8.6,44.4, 6.5,43.1, 4,43.5, 3.2,42, 0.8,41, -0.3,39.5, 0.2,38.7, -0.7,37.6, -2.1,36.7, -4.4,36.7, -5.6,36, -6.4,36.8, -7.4,37.2 },
            new double[] { -5.7,50.1, -3,50.6, 1.4,51.2, 1.7,52.7, 0.2,53.5, -0.4,54.6, -1.7,55.6, -2,57, -3.3,58.6, -5,58.6, -6.2,57.5, -5.6,55.3, -4.9,54.8, -3,54, -3.1,53.3, -4.6,52.8, -5.2,51.8, -3.2,51.4 },
            new double[] { -6,52.2, -6.2,53.9, -5.6,54.6, -7.5,55.3, -8.7,54.3, -10,53.5, -10.3,51.8, -8,51.6 },
            new double[] { -22.5,63.9, -18,63.4, -14,64.4, -13.6,65.6, -16.5,66.5, -22,66.4, -24,65.5 },
            new double[] { 130,31.3, 131.5,33.3, 132.5,34.3, 135.2,33.8, 136.8,34.4, 139.7,34.9, 140.9,35.7, 140.6,37, 141.5,38.3, 142,39.6, 141.4,41.4, 143.3,42, 145.5,43.3, 145,44.2, 141.9,45.5, 141.4,43.3, 140,42.3, 140,40.5, 139.8,38.5, 138.5,37.4, 136.8,37.3, 136,36, 133,35.5, 131,34.4, 130,33.5, 129.7,32.6 },
            new double[] { 120.1,23, 120.9,22, 121.9,24.6, 121.5,25.3 },
            new double[] { 95.3,5.6, 97.5,5.2, 100.3,2.3, 103.8,-1, 106,-3.2, 105.8,-5.8, 104.5,-5.9, 102.3,-4, 100.4,-1.2, 98.7,1.7 },
            new double[] { 105.2,-6.8, 106.5,-6, 108.5,-6.4, 111,-6.4, 112.7,-6.9, 114.5,-7.8, 112,-8.3, 108,-7.8 },
            new double[] { 109,1.5, 110.2,1.7, 111.5,2.5, 113.2,3.3, 115.5,5.3, 117.2,7, 119.2,5.3, 118.3,4.5, 118.2,2.2, 117.8,0.8, 116.5,-1.5, 116.4,-3.5, 114.5,-4, 111,-3, 110.2,-2.8, 109.2,-0.5 },
            new double[] { 131,-1.3, 134,-0.9, 137.5,-1.5, 141,-2.6, 145.8,-5, 147.5,-6.2, 148,-8, 150.5,-10.5, 147,-10, 143.6,-9, 142,-9.2, 138.7,-8.3, 137.8,-5.3, 133,-4, 132,-2.8 },
            new double[] { 120,18.5, 122.3,18.4, 122,16.3, 124,13, 125.5,12, 125.5,9, 126.6,7.3, 125.4,5.6, 123.7,7.7, 122,7, 122.8,8.2, 123.5,10.5, 121.9,12.3, 120.6,14.4, 119.8,16.3 },
            new double[] { 113.4,-22, 114,-26.3, 115,-29.5, 115,-33.6, 117.9,-35.1, 121,-33.9, 124,-33, 126,-32.3, 129,-31.6, 131.2,-31.5, 134.2,-32.6, 135.6,-34.8, 137.8,-33, 137.4,-35.6, 139.6,-36.2, 140.6,-38, 143.5,-38.8, 146.3,-39.1, 148,-37.8, 150,-37.4, 150.8,-34.6, 152.5,-32.3, 153.6,-28.2, 153,-25.3, 151,-23.5, 149.5,-22.3, 148.7,-20.5, 146.3,-18.9, 145.4,-16.3, 145.3,-14.9, 143.6,-14, 143.5,-12.5, 142.5,-10.7, 141.5,-13.5, 141.5,-16.9, 140.2,-17.7, 137.8,-16.2, 135.5,-14.8, 136.8,-12.3, 133.4,-11.3, 130.6,-12.4, 129.6,-14.9, 127.6,-14.2, 125.2,-14.6, 123.6,-17.2, 121.3,-19.4, 118.8,-20.3, 116.7,-20.6, 114.6,-21.8 },
            new double[] { 144.7,-40.7, 148.3,-40.9, 148,-43.2, 146.2,-43.6 },
            new double[] { 172.7,-34.4, 174.5,-35.8, 175.9,-37.2, 178.5,-37.7, 177,-39.3, 176,-41.3, 174.6,-41.3, 175.2,-40, 173.8,-39.2, 174.6,-38.1 },
            new double[] { 172.7,-40.5, 174.2,-41.7, 173.2,-43.8, 171.2,-44.4, 170.8,-45.9, 169.2,-46.6, 166.5,-46, 168.4,-44, 170.5,-43, 172,-41.3 },
            new double[] { 49.3,-12, 50.5,-15.5, 49.5,-17.5, 48.2,-21.5, 47.1,-24.9, 45.2,-25.5, 43.7,-23.6, 43.3,-21.5, 44.4,-19, 44,-17, 46.3,-15.8, 47.9,-13.6 },
            new double[] { 79.8,6, 81.8,7.2, 81,9.3, 79.9,9.6 },
            new double[] { -73,78.5, -66,80.7, -55,82.2, -40,83.5, -25,83, -20,81.5, -12,81.4, -19,79, -18.5,76.8, -21.5,74.5, -22,72, -25,70, -23,70, -31.5,68, -40,65, -43,60, -46.5,60.5, -49.5,63, -52,66, -53.5,69, -51.5,70.5, -54.5,72, -56,74.5, -61,76.2, -68,77.2 },
            new double[] { -62,66.5, -68,69.5, -72,71.2, -78.5,72.8, -88,73.8, -81,71, -75,68.5, -71.5,67, -64.5,63 },
            new double[] { -84.9,21.9, -82,23.2, -77.2,22.2, -74.2,20.2, -77.7,19.9, -80.5,21.8 },
            new double[] { -74.4,18.4, -72,19.9, -68.4,18.6, -71,18 },
            new double[] { -180,-90, -180,-78, -160,-77, -140,-75, -120,-73.5, -100,-72, -80,-73, -65,-70, -57,-63.5, -62,-66, -60,-73, -40,-78, -20,-73, 0,-70, 20,-70, 40,-69, 60,-67, 80,-67, 100,-66, 120,-66.5, 140,-66.5, 160,-70, 170,-72, 180,-78, 180,-90 },
        };
        static Geometry land, grid;
        // in degrees: x = longitude, y = -latitude (drawn with a transform)
        public static Geometry Land
        {
            get
            {
                if (land != null) return land;
                var g = new StreamGeometry();
                using (var c = g.Open())
                    foreach (var s in Shapes)
                    {
                        c.BeginFigure(new Point(s[0], -s[1]), true, true);
                        for (int i = 2; i + 1 < s.Length; i += 2) c.LineTo(new Point(s[i], -s[i + 1]), true, true);
                    }
                g.Freeze(); return land = g;
            }
        }
        public static Geometry Grid
        {
            get
            {
                if (grid != null) return grid;
                var g = new StreamGeometry();
                using (var c = g.Open())
                {
                    for (int lon = -180; lon <= 180; lon += 30) { c.BeginFigure(new Point(lon, -90), false, false); c.LineTo(new Point(lon, 90), true, false); }
                    for (int lat = -90; lat <= 90; lat += 30) { c.BeginFigure(new Point(-180, -lat), false, false); c.LineTo(new Point(180, -lat), true, false); }
                }
                g.Freeze(); return grid = g;
            }
        }
    }

    public class MapView : Grid
    {
        readonly Canvas canvas = new Canvas { ClipToBounds = true, Background = Brushes.Transparent };
        readonly Path sea = new Path(), landPath = new Path(), gridPath = new Path();
        readonly Canvas pins = new Canvas();
        readonly TextBlock note = new TextBlock { FontSize = 11.5, Margin = new Thickness(14, 0, 14, 12), VerticalAlignment = VerticalAlignment.Bottom, HorizontalAlignment = HorizontalAlignment.Left, TextWrapping = TextWrapping.Wrap, IsHitTestVisible = false };
        List<Item> items = new List<Item>();
        double scale = 2, cx, cy = 15; bool fitted;
        Point dragFrom; double dragCx, dragCy; bool dragging, moved;
        public Action<Cluster> Pick;
        readonly Func<string, Brush> res; readonly Brush accent;
        public double FallbackWidth = 900, FallbackHeight = 560;
        public int PinCount { get { return pins.Children.Count; } }
        public List<Cluster> LastClusters = new List<Cluster>();

        public MapView(Func<string, Brush> res, Brush accent, Func<string, string, Action, Button> button)
        {
            this.res = res; this.accent = accent;
            Children.Add(new Border { Background = res("Panel"), CornerRadius = new CornerRadius(16), Child = canvas, ClipToBounds = true });
            landPath.Data = WorldOutline.Land; landPath.Fill = res(Look.IsLight ? "Line" : "PanelHi");   // light: a touch darker so the land shows on the pale panel
            gridPath.Data = WorldOutline.Grid; gridPath.Stroke = res("Line"); gridPath.Opacity = 0.6;
            canvas.Children.Add(gridPath); canvas.Children.Add(landPath); canvas.Children.Add(pins);
            note.Foreground = res("Muted"); Children.Add(note);
            var tools = new StackPanel { HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(10) };
            var plus = button("+", "Zoom in (+)", () => ZoomBy(2, null)); var minus = button("-", "Zoom out (-)", () => ZoomBy(0.5, null)); var all = button("Show all", "Show all your places (0)", () => FitAll());
            plus.MinWidth = minus.MinWidth = 34; minus.Content = "\u2212";
            foreach (var b in new[] { plus, minus, all }) { b.Margin = new Thickness(0, 0, 0, 4); b.HorizontalAlignment = HorizontalAlignment.Right; tools.Children.Add(new Border { Background = res("Bg"), CornerRadius = new CornerRadius(12), Child = b, Margin = new Thickness(0, 0, 0, 6), HorizontalAlignment = HorizontalAlignment.Right }); }
            Children.Add(tools);
            canvas.SizeChanged += (s, e) => { if (!fitted) FitAll(); else Draw(); };
            canvas.MouseWheel += (s, e) => { ZoomBy(e.Delta > 0 ? 1.5 : 1 / 1.5, e.GetPosition(canvas)); e.Handled = true; };
            canvas.MouseLeftButtonDown += (s, e) => { dragFrom = e.GetPosition(canvas); dragCx = cx; dragCy = cy; dragging = true; moved = false; canvas.CaptureMouse(); };
            canvas.MouseMove += (s, e) =>
            {
                if (!dragging) return; var p = e.GetPosition(canvas);
                if (!moved && (Math.Abs(p.X - dragFrom.X) > 4 || Math.Abs(p.Y - dragFrom.Y) > 4)) { moved = true; canvas.Cursor = Cursors.SizeAll; }
                if (moved) { cx = dragCx - (p.X - dragFrom.X) / scale; cy = dragCy + (p.Y - dragFrom.Y) / scale; Clamp(); Draw(); }
            };
            canvas.MouseLeftButtonUp += (s, e) =>
            {
                var wasMoved = moved; dragging = false; moved = false; canvas.ReleaseMouseCapture(); canvas.Cursor = null;
                if (wasMoved) return;
                var p = e.GetPosition(canvas); var hit = LastClusters.LastOrDefault(c => (c.X - p.X) * (c.X - p.X) + (c.Y - p.Y) * (c.Y - p.Y) <= 26 * 26);
                if (hit != null && Pick != null) Pick(hit);
            };
            Focusable = true;
            KeyDown += (s, e) =>
            {
                if (e.Key == Key.OemPlus || e.Key == Key.Add) { ZoomBy(2, null); e.Handled = true; }
                else if (e.Key == Key.OemMinus || e.Key == Key.Subtract) { ZoomBy(0.5, null); e.Handled = true; }
                else if (e.Key == Key.D0 || e.Key == Key.NumPad0) { FitAll(); e.Handled = true; }
            };
        }
        double VW { get { return canvas.ActualWidth > 0 ? canvas.ActualWidth : FallbackWidth; } }
        double VH { get { return canvas.ActualHeight > 0 ? canvas.ActualHeight : FallbackHeight; } }
        double World { get { return Math.Min(VW / 360, VH / 180); } }
        public void SetItems(List<Item> list, string noteText) { items = list; note.Text = noteText; fitted = false; FitAll(); }
        public void FitAll() { MapMath.Fit(items, VW, VH, out scale, out cx, out cy); fitted = canvas.ActualWidth > 0 || Snap.On; Clamp(); Draw(); }
        void ZoomBy(double k, Point? at)
        {
            var p = at ?? new Point(VW / 2, VH / 2); var geo = MapMath.ToGeo(p, scale, cx, cy, VW, VH);
            scale = Math.Max(World * MapMath.MinZoom, Math.Min(World * MapMath.MaxZoom, scale * k));
            cx = geo.X - (p.X - VW / 2) / scale; cy = geo.Y + (p.Y - VH / 2) / scale;   // the point under the mouse stays put
            Clamp(); Draw();
        }
        void Clamp() { cx = Math.Max(-180, Math.Min(180, cx)); var half = VH / 2 / scale; cy = Math.Max(-90 + Math.Min(90, half), Math.Min(90 - Math.Min(90, half), cy)); }
        public void Draw()
        {
            double vw = VW, vh = VH; canvas.Clip = new RectangleGeometry(new Rect(0, 0, vw, vh), 16, 16);   // 1.5: the land stays inside the round corners
            var m = new MatrixTransform(scale, 0, 0, scale, vw / 2 - cx * scale, vh / 2 + cy * scale);
            landPath.RenderTransform = m; gridPath.RenderTransform = m; gridPath.StrokeThickness = 1 / scale;
            pins.Children.Clear();
            LastClusters = MapMath.Group(items, scale, cx, cy, vw, vh, 56);
            foreach (var c in LastClusters) pins.Children.Add(Pin(c));
        }
        FrameworkElement Pin(Cluster c)
        {
            var g = new Grid { Width = 46, Height = 46, Cursor = Cursors.Hand, IsHitTestVisible = false };
            var cover = c.Items[0]; var src = Thumbs.Cached(cover.Id) ?? Thumbs.Load(cover.Id);
            var ring = new Ellipse { Fill = res("Bg"), Stroke = res("Text"), StrokeThickness = 2 };
            g.Children.Add(ring);
            if (src != null) g.Children.Add(new Ellipse { Margin = new Thickness(3), Fill = new ImageBrush(src) { Stretch = Stretch.UniformToFill } });
            else g.Children.Add(new Ellipse { Margin = new Thickness(3), Fill = res("PanelHi") });
            if (c.Items.Count > 1)
            {
                var badge = new Border { Background = accent, CornerRadius = new CornerRadius(12), MinWidth = 18, Height = 18, Padding = new Thickness(5, 0, 5, 0), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, -6, -10, 0) };
                badge.Child = new TextBlock { Text = c.Items.Count >= 10000 ? (c.Items.Count / 1000) + "k" : c.Items.Count.ToString("N0"), FontSize = 10.5, FontWeight = FontWeights.SemiBold, Foreground = res("Bg"), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
                g.Children.Add(badge);
            }
            Canvas.SetLeft(g, c.X - 23); Canvas.SetTop(g, c.Y - 23);
            return g;
        }
        // tests / --snap: a click on the biggest pin
        public Cluster Biggest() { return LastClusters.OrderByDescending(c => c.Items.Count).FirstOrDefault(); }
    }
}
