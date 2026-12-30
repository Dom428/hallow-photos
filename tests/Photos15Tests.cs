// Hallow Photos 1.5 tests: the Graphite look - every page has an icon in the bar on the left (Rail.cs), they all fit in the smallest
// window, the library's four views and the search stay on one line there, and text reads on the neutral greys (4.5:1) in dark and light.
// An empty made-up library in the temp folder; drawn into it, never on screen.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace HallowPhotos.Tests
{
    public static partial class Run
    {
        static IEnumerable<T> Drawn15<T>(DependencyObject d) where T : DependencyObject
        {
            if (d is T) yield return (T)d;
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(d); i++) foreach (var x in Drawn15<T>(VisualTreeHelper.GetChild(d, i))) yield return x;
        }
        static double Contrast15(string a, string b)
        {
            Func<string, double> lum = k => { var c = ((SolidColorBrush)Application.Current.FindResource(k)).Color; Func<byte, double> l = v => { var x = v / 255.0; return x <= 0.03928 ? x / 12.92 : Math.Pow((x + 0.055) / 1.055, 2.4); }; return 0.2126 * l(c.R) + 0.7152 * l(c.G) + 0.0722 * l(c.B); };
            double p = lum(a), q = lum(b); return (Math.Max(p, q) + 0.05) / (Math.Min(p, q) + 0.05);
        }
        static void Photos15Tests()
        {
            var app = Application.Current ?? new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            var was = Snap.On; Snap.On = true;
            try
            {
                foreach (var light in new[] { false, true })
                {
                    var look = light ? "light" : "dark"; var set = new PhotosSettings { LibraryDir = Path.Combine(td, "Lib15") };
                    Program.LoadTheme(app, set, light);
                    var w = new MainWindow(new Engine(set), true); w.PrepareSnap(w.MinWidth - 16);
                    foreach (var page in new[] { "library", "phones", "nas", "settings" })
                    {
                        w.ShowPage(page); int n = 0, icons = 0; double last = 0, room = 0; string on = null; bool line = true;
                        Snap.Save(w, Path.Combine(td, "look15.png"), w.MinWidth - 16, w.MinHeight - 39, v =>
                        {
                            var rail = Drawn15<Rail>(v).First(); rail.Fit(); rail.UpdateLayout();
                            var pages = rail.Pages.Children.OfType<RailButton>().ToList(); var all = pages.Concat(rail.End.Children.OfType<RailButton>()).ToList();
                            n = all.Count; icons = all.Count(b => b.Icon != null && (string)b.Content != "" && b.ToolTip != null); on = string.Join(",", all.Where(b => b.IsChecked == true).Select(b => (string)b.Tag));
                            last = pages.Last().TranslatePoint(new Point(0, pages.Last().ActualHeight), rail).Y; room = rail.ActualHeight - rail.End.ActualHeight;
                            if (page != "library") return;
                            var views = Drawn15<SwitchToggle>(v).Where(t => !(t is RailButton)).ToList();
                            line = views.Count == 4 && views.Select(t => Math.Round(t.TranslatePoint(new Point(0, 0), (UIElement)v).Y)).Distinct().Count() == 1;
                        });
                        Check("1.5 " + look + ", " + page + ": 4 icons in the bar, all in the smallest window, only this page's is on", n == 4 && icons == 4 && on == page && last > 100 && last <= room, n + " " + icons + " " + on + " " + last + " of " + room);
                        if (page == "library") Check("1.5 " + look + ": Photos, Favourites, Albums and Map on one line in the smallest window", line);
                    }
                    foreach (var bg in new[] { "Bg", "Panel", "PanelHi" })
                        Check("1.5 " + look + ": text and muted text read on " + bg, Contrast15("Text", bg) >= 7 && Contrast15("Muted", bg) >= 4.5, Contrast15("Muted", bg).ToString("0.0"));
                }
            }
            finally { Snap.On = was; Look.IsLight = false; Program.LoadTheme(app, new PhotosSettings(), false); }
        }
    }
}
