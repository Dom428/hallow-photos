// Hallow Photos - Font Awesome icons (path data in Icons.g.cs). Buttons get their icon from their label,
// so a label that changes ("Mute" -> "Muted") changes its icon too.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Shapes;

namespace HallowPhotos
{
    public static partial class Icons
    {
        static readonly Dictionary<string, Geometry> cache = new Dictionary<string, Geometry>();

        // exact label -> icon
        static readonly Dictionary<string, string> Labels = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) {
            { "All albums", "arrow-left" }, { "Copy now", "copy" }, { "Choose...", "folder-open" }, { "Change...", "folder-open" }, { "Open folder", "folder-open" }, { "Clear thumbnails", "trash-can" },
            { "Check for updates", "arrows-rotate" }, { "Set up a phone", "mobile-screen" }, { "Close", "xmark" }, { "Show in folder", "folder-open" }, { "Pause", "pause" }, { "Play", "play" },
            { "OK", "check" }, { "x", "xmark" }, { "Cancel", "xmark" },
            { "Favourite", "heart" }, { "Unfavourite", "heart-line" }, { "Add to album", "plus" }, { "New album", "plus" }, { "Make album", "plus" }, { "Rename", "pen" }, { "Delete album", "trash-can" },
            { "Remove from album", "xmark" }, { "Use as cover", "image" }, { "Restore", "trash-can-arrow-up" }, { "Empty Trash", "trash-can" }, { "Move to Trash", "trash-can" }, { "Not duplicates", "xmark" },
            { "Crop", "crop-simple" }, { "Save a copy", "check" }, { "Show all", "globe" }, { "More", "ellipsis" }, { "Back to map", "arrow-left" }, { "All photos", "arrow-left" }, { "+", "plus" },
            { "Duplicates", "clone" }, { "Add to an album", "plus" },
            { "Rotate left", "rotate-left" }, { "Rotate right", "rotate-right" }, { "Delete", "trash-can" }, { "Move to Recycle Bin", "trash-can" }, { "Undo", "rotate-left" },
        };
        static readonly string[][] Prefixes = { new[] { "Update to", "download" } };
        public static string ForLabel(string label)
        {
            if (string.IsNullOrEmpty(label)) return null;
            string n; if (Labels.TryGetValue(label.Trim(), out n)) return n;
            foreach (var p in Prefixes) if (label.StartsWith(p[0], StringComparison.OrdinalIgnoreCase)) return p[1];
            return null;
        }

        public static Geometry Get(string name)
        {
            if (name == null) return null;
            Geometry g;
            if (!cache.TryGetValue(name, out g))
            {
                string d;
                if (name == "rotate-right" && Data.TryGetValue("rotate-left", out d))   // rotate-left, mirrored
                {
                    var m = Geometry.Parse(d).Clone(); m.Transform = new ScaleTransform(-1, 1, 256, 256); g = PathGeometry.CreateFromGeometry(m); g.Freeze(); cache[name] = g; return g;
                }
                if (name == "heart" || name == "heart-line")   // 1.2: our own heart (Font Awesome Free's is not in the set we ship); the line one is the heart less a smaller one
                {
                    var h = Geometry.Parse(Heart); h.Freeze();
                    if (name == "heart") { cache[name] = h; return h; }
                    var inner = Geometry.Parse(Heart).Clone(); inner.Transform = new ScaleTransform(0.74, 0.74, 256, 270);
                    g = new CombinedGeometry(GeometryCombineMode.Exclude, h, inner); g = PathGeometry.CreateFromGeometry(g); g.Freeze(); cache[name] = g; return g;
                }
                if (!Data.TryGetValue(name, out d)) return null;
                g = Geometry.Parse(d); g.Freeze(); cache[name] = g;
            }
            return g;
        }

        const string Heart = "M0 0L0 0M512 512L512 512M256 464C240 450 60 318 32 214C10 132 64 56 144 56C196 56 234 88 256 124C278 88 316 56 368 56C448 56 502 132 480 214C452 318 272 450 256 464Z";

        // A standalone icon (strip headers, the header bar).
        public static FrameworkElement Make(string name, double size, Brush fill)
        {
            return new Path { Data = Get(name), Fill = fill, Stretch = Stretch.Uniform, Width = size, Height = size, SnapsToDevicePixels = true };
        }
        // Icon + text for places that aren't styled buttons.
        public static FrameworkElement WithText(string name, string text, double size, Brush fill)
        {
            var sp = new StackPanel { Orientation = Orientation.Horizontal };
            var ic = Make(name, size, fill); ic.Margin = new Thickness(0, 0, 7, 0); ic.VerticalAlignment = VerticalAlignment.Center;
            sp.Children.Add(ic); sp.Children.Add(new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center });
            return sp;
        }
    }

    // Used by the button styles in Theme.xaml.
    public class IconConv : IValueConverter
    {
        public object Convert(object v, Type t, object p, CultureInfo c) { return Icons.Get(Icons.ForLabel(v as string)); }
        public object ConvertBack(object v, Type t, object p, CultureInfo c) { throw new NotSupportedException(); }
    }
    public class IconVis : IValueConverter
    {
        public object Convert(object v, Type t, object p, CultureInfo c) { return Icons.ForLabel(v as string) != null ? Visibility.Visible : Visibility.Collapsed; }
        public object ConvertBack(object v, Type t, object p, CultureInfo c) { throw new NotSupportedException(); }
    }
    // Space between icon and text (none when the text is hidden).
    public class IconGap : IValueConverter
    {
        public object Convert(object v, Type t, object p, CultureInfo c)
        {
            var s = v as string;
            return s != null && s.Length > 1 ? new Thickness(0, 0, 7, 0) : new Thickness(0);
        }
        public object ConvertBack(object v, Type t, object p, CultureInfo c) { throw new NotSupportedException(); }
    }
    // Hides the text of one-character labels that have an icon ("+", "x").
    public class LabelVis : IValueConverter
    {
        public object Convert(object v, Type t, object p, CultureInfo c)
        {
            var s = v as string;
            return s != null && s.Length == 1 && Icons.ForLabel(s) != null ? Visibility.Collapsed : Visibility.Visible;
        }
        public object ConvertBack(object v, Type t, object p, CultureInfo c) { throw new NotSupportedException(); }
    }
}
