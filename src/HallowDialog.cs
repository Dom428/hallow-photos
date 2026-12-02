// Hallow Photos 1.1.1 - the app's own dialog in place of the plain Windows message box: a card on a dimmed layer inside the window,
// or a small borderless themed window when the app window is hidden (tray), minimized or not open yet. Verb buttons ("Delete for
// good" / "Cancel"), the action red when it's destructive, the SAFE choice focused at the start, Esc = the safe choice, Enter = the
// focused button, light and dark from the theme brushes, and narrow windows (the card shrinks, the buttons wrap). It waits like a
// message box (a nested dispatcher frame, or ShowDialog), so the caller reads the answer on the next line - the same decisions as before.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace HallowPhotos
{
    public class HallowDialog
    {
        // the dialog on screen now (null when none) - window shortcuts stay quiet while it's open
        public static HallowDialog Current { get; private set; }
        public static bool IsOpen { get { return Current != null; } }
        // tests and --snap only: called once a dialog is up; press a button from it (Press / Cancel), or draw it first
        public static Action<HallowDialog> Shown;
        // tests and --snap only: put the card inside an owner window that isn't on screen (snapshots draw windows off-screen)
        public static bool Offscreen;

        public string Title { get; private set; }
        public string Text { get; private set; }
        public string[] Labels { get; private set; }   // the action(s) first, the safe choice last
        public bool Danger { get; private set; }
        public bool InWindow { get; private set; }     // a window of its own (no app window to sit in)
        public FrameworkElement Card { get; private set; }
        public Button[] Buttons { get; private set; }  // same order as Labels
        public int Safe { get { return Labels.Length - 1; } }
        Action<int> done;

        public void Press(int i) { if (done != null && i >= 0 && i < Labels.Length) done(i); }
        public void Press(string label) { Press(Array.IndexOf(Labels, label)); }
        public void Cancel() { Press(Safe); }
        public bool Waiting { get { return done != null; } }   // still open, no answer yet
        public string FocusedLabel { get { var f = Keyboard.FocusedElement as Button; int i = Buttons == null ? -1 : Array.IndexOf(Buttons, f); return i >= 0 ? Labels[i] : null; } }

        // Two choices: the action (red when danger) and the safe one (focused, Esc). True only when the action was picked.
        public static bool Confirm(Window owner, string title, string text, string action, string safe, bool danger)
        {
            return Show(owner, title, text, danger, action, safe) == 0;
        }
        // One button: a note or an error that needs reading before going on.
        public static void Info(Window owner, string title, string text) { Show(owner, title, text, false, "OK"); }
        public static void Info(Window owner, string title, string text, string button) { Show(owner, title, text, false, button); }

        // labels: the action(s) first, the safe choice last. Returns the index picked; Esc or closing the window -> the safe one.
        public static int Show(Window owner, string title, string text, bool danger, params string[] labels)
        {
            if (labels == null || labels.Length == 0) labels = new[] { "OK" };
            var d = new HallowDialog { Title = title ?? "", Text = text ?? "", Labels = labels, Danger = danger };
            bool inside = owner != null && owner.WindowState != WindowState.Minimized && owner.Content is UIElement && (Offscreen || (owner.IsVisible && owner.IsLoaded));
            var prev = Current; Current = d;
            try { return inside ? d.RunInside(owner) : d.RunWindow(owner); }
            finally { Current = prev; }
        }

        // ---- the look: a Panel card, title, muted text, buttons right-aligned (safe on the left, the action on the right)
        static Brush Res(FrameworkElement at, string key, string fallback)
        {
            object o = null;
            try { o = at != null ? at.TryFindResource(key) : Application.Current != null ? Application.Current.TryFindResource(key) : null; } catch { }
            var b = o as Brush; return b ?? new SolidColorBrush((Color)ColorConverter.ConvertFromString(fallback));
        }
        static Style StyleOf(FrameworkElement at, string key)
        {
            try { return (at != null ? at.TryFindResource(key) : Application.Current != null ? Application.Current.TryFindResource(key) : null) as Style; } catch { return null; }
        }
        public static bool IsLight(FrameworkElement at)
        {
            var b = Res(at, "Bg", "#16141C") as SolidColorBrush; if (b == null) return false;
            var c = b.Color; return 0.299 * c.R + 0.587 * c.G + 0.114 * c.B > 140;
        }
        public static readonly Color Red = Color.FromRgb(0xD6, 0x45, 0x3D), RedHi = Color.FromRgb(0xE2, 0x5F, 0x57);

        FrameworkElement Build(FrameworkElement at)
        {
            var card = new Border { Background = Res(at, "Panel", "#211E2A"), CornerRadius = new CornerRadius(10), Padding = new Thickness(22, 20, 22, 18),
                MaxWidth = 440, Margin = new Thickness(16), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            var sp = new StackPanel();
            var head = new TextBlock { Text = Title, FontSize = 16, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, Foreground = Res(at, "Text", "#ECE8F4") };
            sp.Children.Add(head);
            if (Text.Length > 0)
            {
                var body = new TextBlock { Text = Text, Foreground = Res(at, "Muted", "#A8A3B8"), FontSize = 13, TextWrapping = TextWrapping.Wrap, LineHeight = 19 };
                sp.Children.Add(new ScrollViewer { Content = body, MaxHeight = 340, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                    Focusable = false, Margin = new Thickness(0, 8, 0, 0) });
            }
            var row = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 18, 0, 0) };
            KeyboardNavigation.SetDirectionalNavigation(row, KeyboardNavigationMode.Cycle);
            var btns = new Button[Labels.Length];
            for (int i = Labels.Length - 1; i >= 0; i--)   // the safe choice first (left), the action last (right)
            {
                bool action = i == 0 && Labels.Length > 1, only = Labels.Length == 1;
                var b = new Button { Content = Labels[i], MinWidth = 84, Margin = new Thickness(8, 6, 0, 0), Padding = new Thickness(16, 7, 16, 7) };
                var st = StyleOf(at, action || only ? "Accent" : "Ghost") ?? StyleOf(at, "Btn"); if (st != null) b.Style = st;
                if (!(action || only) && StyleOf(at, "Ghost") != null) b.Foreground = Res(at, "Text", "#ECE8F4");
                if (action && Danger)
                {
                    var red = new Style(typeof(Button), st);
                    red.Setters.Add(new Setter(Control.BackgroundProperty, new SolidColorBrush(Red)));
                    red.Setters.Add(new Setter(Control.BorderBrushProperty, new SolidColorBrush(RedHi)));
                    red.Setters.Add(new Setter(Control.ForegroundProperty, Brushes.White));
                    b.Style = red;
                }
                int k = i; b.Click += (s, e) => Press(k);
                btns[i] = b; row.Children.Add(b);
            }
            Buttons = btns;
            sp.Children.Add(row);
            card.Child = sp;
            KeyboardNavigation.SetTabNavigation(card, KeyboardNavigationMode.Cycle);
            KeyboardNavigation.SetControlTabNavigation(card, KeyboardNavigationMode.Cycle);
            card.PreviewKeyDown += (s, e) =>
            {
                if (e.Key == Key.Escape) { Cancel(); e.Handled = true; }
                else if (e.Key == Key.Enter) { int f = Array.IndexOf(Buttons, Keyboard.FocusedElement as Button); Press(f >= 0 ? f : Safe); e.Handled = true; }
            };
            // nothing behind the dialog reacts to keys while it's open (Tab and the arrows still move between its buttons)
            card.KeyDown += (s, e) => { if (e.Key != Key.Tab && e.Key != Key.Left && e.Key != Key.Right && e.Key != Key.Up && e.Key != Key.Down && e.Key != Key.System) e.Handled = true; };
            Card = card;
            return card;
        }

        // The card ready to draw on its own (snapshots of the tray / no-window form).
        public static FrameworkElement Preview(FrameworkElement at, string title, string text, bool danger, params string[] labels)
        {
            var d = new HallowDialog { Title = title ?? "", Text = text ?? "", Labels = labels, Danger = danger };
            return d.Build(at);
        }

        void FocusSafe()
        {
            var b = Buttons[Safe];
            if (b.IsLoaded) { b.Focus(); Keyboard.Focus(b); }
            else b.Loaded += (s, e) => { b.Focus(); Keyboard.Focus(b); };
        }

        // ---- inside the app window: a dimmed layer over everything, the window's own content switched off underneath. When the app
        // rebuilds its content while the dialog is open (progress, a theme change), the layer moves onto the new content - still waiting.
        Window host; Grid hostGrid, wrap, layer; UIElement wrapped; readonly List<UIElement> off = new List<UIElement>(); bool moving;
        void Attach()
        {
            var content = host.Content as UIElement;
            if (moving || content == null || content == hostGrid) return;   // already there (or put back after a snapshot)
            moving = true;
            try
            {
                var keep = Keyboard.FocusedElement as Button;
                Detach(false);
                var g = content as Grid;
                if (g == null) { wrap = new Grid(); wrapped = content; host.Content = null; wrap.Children.Add(content); host.Content = wrap; g = wrap; }
                hostGrid = g;
                var m = g.Margin; layer.Margin = new Thickness(-m.Left, -m.Top, -m.Right, -m.Bottom);   // over the window's padding too
                Grid.SetRowSpan(layer, Math.Max(1, g.RowDefinitions.Count)); Grid.SetColumnSpan(layer, Math.Max(1, g.ColumnDefinitions.Count));
                foreach (UIElement c in g.Children) if (c.IsEnabled) off.Add(c);
                foreach (var c in off) c.IsEnabled = false;
                g.Children.Add(layer);
                if (keep != null && Buttons.Contains(keep)) host.Dispatcher.BeginInvoke(new Action(() => { keep.Focus(); Keyboard.Focus(keep); }), DispatcherPriority.Input);
            }
            finally { moving = false; }
        }
        void Detach(bool putBack)
        {
            if (hostGrid == null) return;
            hostGrid.Children.Remove(layer);
            foreach (var c in off) c.IsEnabled = true;
            off.Clear();
            if (wrap != null)
            {
                bool mine = host.Content == wrap;
                if (mine && putBack) host.Content = null;
                wrap.Children.Remove(wrapped);
                if (mine && putBack) host.Content = wrapped;
            }
            hostGrid = null; wrap = null; wrapped = null;
        }
        int RunInside(Window owner)
        {
            host = owner;
            var card = Build(owner);
            layer = new Grid { Background = new SolidColorBrush(Color.FromArgb(IsLight(owner) ? (byte)0x5C : (byte)0x8C, 0, 0, 0)) };
            layer.Children.Add(card);
            Panel.SetZIndex(layer, 100000);
            var focusBefore = Keyboard.FocusedElement;
            Attach();
            var watch = System.ComponentModel.DependencyPropertyDescriptor.FromProperty(ContentControl.ContentProperty, typeof(Window));
            EventHandler moved = (s, e) => Attach();
            watch.AddValueChanged(owner, moved);
            int result = Safe; var frame = new DispatcherFrame();
            done = i => { result = i; frame.Continue = false; done = null; };
            System.ComponentModel.CancelEventHandler closing = (s, e) => Cancel();   // the window closes (or goes to the tray): the safe answer
            owner.Closing += closing;
            EventHandler stop = (s, e) => Cancel();
            owner.Dispatcher.ShutdownStarted += stop;
            FocusSafe();
            if (Shown != null) { var me = this; owner.Dispatcher.BeginInvoke(new Action(() => { if (done != null && Shown != null) Shown(me); }), DispatcherPriority.Background); }
            try { Dispatcher.PushFrame(frame); }
            finally
            {
                owner.Closing -= closing; owner.Dispatcher.ShutdownStarted -= stop; watch.RemoveValueChanged(owner, moved);
                moving = true; try { Detach(true); } finally { moving = false; }
                var fe = focusBefore as UIElement; if (fe != null && fe.IsVisible) Keyboard.Focus(fe);
            }
            return result;
        }

        // ---- a small window of its own: owned by the app window when there is one on screen, else on top in the middle of the screen
        int RunWindow(Window owner)
        {
            InWindow = true;
            bool owned = false;
            try { owned = owner != null && owner.IsVisible && owner.WindowState != WindowState.Minimized && new WindowInteropHelper(owner).Handle != IntPtr.Zero; } catch { }
            FrameworkElement at = owned ? (FrameworkElement)owner : null;
            var card = (Border)Build(at);
            card.Margin = new Thickness(0); card.BorderBrush = Res(at, "Line", "#2E2A38"); card.BorderThickness = new Thickness(1);
            card.MinWidth = 320;
            var w = new Window
            {
                Title = Title, WindowStyle = WindowStyle.None, AllowsTransparency = true, Background = Brushes.Transparent, ResizeMode = ResizeMode.NoResize,
                SizeToContent = SizeToContent.WidthAndHeight, ShowInTaskbar = !owned, Topmost = !owned, ShowActivated = true,
                WindowStartupLocation = owned ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen,
                FontFamily = new FontFamily("Segoe UI"), FontSize = 13, Foreground = Res(at, "Text", "#ECE8F4"), Content = card,
                MaxWidth = Math.Max(360, SystemParameters.WorkArea.Width - 40), MaxHeight = Math.Max(240, SystemParameters.WorkArea.Height - 40)
            };
            if (owned) w.Owner = owner;
            card.MouseLeftButtonDown += (s, e) => { if (e.ButtonState == MouseButtonState.Pressed) try { w.DragMove(); } catch { } };
            int result = Safe; bool closing = false;
            done = i => { result = i; done = null; if (!closing) { closing = true; w.Close(); } };
            w.Closing += (s, e) => { closing = true; done = null; };
            w.Loaded += (s, e) => { FocusSafe(); if (Shown != null) { var me = this; w.Dispatcher.BeginInvoke(new Action(() => { if (done != null && Shown != null) Shown(me); }), DispatcherPriority.Background); } };
            w.ShowDialog();
            return result;
        }
    }
}
