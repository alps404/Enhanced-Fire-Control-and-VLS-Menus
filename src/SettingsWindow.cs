using System;
using System.Collections.Generic;
using System.Linq;
using Noesis;

namespace VlsCellMenu
{
    /// <summary>
    /// This mod's page in the settings window shared by the Alternative Game Interface and its sister mods. Those mods keep a list of settings pages in
    /// the process; this adds an entry to it. Without them the two choices are in BepInEx/config/runeterra.vlscellmenu.cfg.
    /// </summary>
    internal static class SettingsWindow
    {
        private const string List = "rgreat.settings.v1", Geometry = List + ".geom", Last = List + ".last";
        private static Grid _root;
        private static Panel _host;
        private static Popup _popup;
        private static UIElement _anchor;

        public static void Register()
        {
            try
            {
                List<object[]> all = Entries();
                lock (all)
                {
                    all.RemoveAll(e => e.Length > 0 && e[0] as string == Plugin.Guid);
                    all.Add(new object[] { Plugin.Guid, (Func<string>)(() => Plugin.DisplayName), Plugin.Version, 50, (Action<object>)Open, (Func<bool>)(() => Plugin.On),
                        (Func<bool>)(() => false), (Action)(() => { }), (Action)(() => { }), (Action)Hide, (Func<bool>)(() => false), null });
                }
            }
            catch (Exception e) { Plugin.Log.LogWarning("Settings page not added: " + e.Message); }
        }

        private static List<object[]> Entries()
        {
            lock (typeof(object))
            {
                if (!(AppDomain.CurrentDomain.GetData(List) is List<object[]> l)) AppDomain.CurrentDomain.SetData(List, l = new List<object[]>());
                return l;
            }
        }

        private static List<object[]> Active()
        {
            List<object[]> all = Entries();
            lock (all) return all.Where(e => e.Length > 5 && (!(e[5] is Func<bool> on) || on())).OrderBy(e => Convert.ToInt32(e[3])).ThenBy(e => e[0] as string, StringComparer.Ordinal).ToList();
        }

        private static bool Ask(object[] e, int i) { return e.Length > i && e[i] is Func<bool> f && f(); }
        private static void Do(object[] e, int i) { if (e.Length > i && e[i] is Action a) a(); }

        // ---- the window ----

        private static void Open(object anchor)
        {
            try { Show(anchor as UIElement ?? _anchor); }
            catch (Exception e) { Plugin.Log.LogError(e); }
        }

        private static void Show(UIElement anchor)
        {
            Hide();
            if (anchor == null) return;
            _anchor = anchor;
            Panel host = null;
            DependencyObject top = anchor;
            for (DependencyObject d = anchor; d != null; d = VisualTreeHelper.GetParent(d))
            {
                top = d;
                if ((d is Grid || d is Canvas) && !((Panel)d).IsItemsHost) host = (Panel)d;
            }
            var rect = AppDomain.CurrentDomain.GetData(Geometry) as float[];      // where the window it replaces was
            AppDomain.CurrentDomain.SetData(Geometry, null);

            _root = new Grid { Width = 640, Height = 420 };
            Build(_root);
            if (host == null)
            {
                _popup = new Popup { Child = _root, StaysOpen = true, AllowsTransparency = true, Placement = PlacementMode.Center, PlacementTarget = top as UIElement ?? anchor, IsOpen = true };
                return;
            }
            _host = host;
            Panel.SetZIndex(_root, 30000);
            float x = Math.Max(0, (host.ActualWidth - _root.Width) / 2), y = Math.Max(0, (host.ActualHeight - _root.Height) / 2);
            if (rect != null && rect.Length >= 4 && rect[2] > 100 && rect[3] > 100)
            {
                Point a = host.PointFromScreen(new Point(rect[0], rect[1])), b = host.PointFromScreen(new Point(rect[0] + rect[2], rect[1] + rect[3]));
                x = a.X; y = a.Y;
                _root.Width = Math.Max(420, b.X - a.X);
                _root.Height = Math.Max(300, b.Y - a.Y);
            }
            if (host is Grid g)
            {
                Grid.SetRowSpan(_root, Math.Max(1, g.RowDefinitions.Count));
                Grid.SetColumnSpan(_root, Math.Max(1, g.ColumnDefinitions.Count));
                _root.HorizontalAlignment = HorizontalAlignment.Left;
                _root.VerticalAlignment = VerticalAlignment.Top;
                _root.Margin = new Thickness(x, y, 0, 0);
            }
            else { Canvas.SetLeft(_root, x); Canvas.SetTop(_root, y); }
            host.Children.Add(_root);
        }

        private static void Hide()
        {
            if (_host != null && _root != null) _host.Children.Remove(_root);
            if (_popup != null) { _popup.IsOpen = false; _popup.Child = null; }
            _host = null;
            _popup = null;
            _root = null;
        }

        /// <summary>The changes kept in the hidden windows of the other mods are applied, or dropped.</summary>
        private static void Close(bool apply)
        {
            foreach (object[] e in Active().Where(e => e[0] as string != Plugin.Guid && Ask(e, 10)))
                if (!apply) Do(e, 8);
                else if (Ask(e, 6)) Do(e, 7);
            Hide();
        }

        private static void SwitchTo(object[] e)
        {
            Point a = _root.PointToScreen(new Point(0, 0)), b = _root.PointToScreen(new Point(_root.ActualWidth, _root.ActualHeight));
            AppDomain.CurrentDomain.SetData(Last, e[0]);
            AppDomain.CurrentDomain.SetData(Geometry, new[] { a.X, a.Y, b.X - a.X, b.Y - a.Y });
            Hide();
            try { (e[4] as Action<object>)?.Invoke(_anchor); }
            finally { AppDomain.CurrentDomain.SetData(Geometry, null); }
        }

        private static void Build(Grid root)
        {
            root.Children.Clear();
            var page = new Grid { Margin = new Thickness(16, 12, 16, 12) };
            foreach (bool grow in new[] { false, false, true, false })
                page.RowDefinitions.Add(new RowDefinition { Height = grow ? new GridLength(1, GridUnitType.Star) : GridLength.Auto });
            void Add(FrameworkElement e, int row) { Grid.SetRow(e, row); page.Children.Add(e); }

            var x = new Button2("✕", () => Close(false));
            x.Box.HorizontalAlignment = HorizontalAlignment.Right;
            Add(Ui.Text(Active().Count > 1 ? "Alternative Mods" : Plugin.DisplayName, 18), 0);
            Add(x.Box, 0);

            var mods = Ui.Row();
            foreach (object[] e in Active())
            {
                object[] mod = e;
                bool mine = e[0] as string == Plugin.Guid;
                string title = (e[1] as Func<string>)?.Invoke() ?? e[0] as string;
                var b = new Button2(title + (!mine && Ask(e, 6) ? " •" : ""), () => { if (!mine) SwitchTo(mod); });
                b.Set(null, true, mine);
                b.Box.Margin = new Thickness(0, 1, 6, 1);
                mods.Children.Add(b.Box);
            }
            Add(mods, 1);

            var body = new StackPanel { Margin = new Thickness(0, 14, 0, 0) };
            body.Children.Add(Choice("Look of the Fire Control panel", Settings.Style == Style.Console, "Standard", "Fire control console", console => Settings.Style = console ? Style.Console : Style.Standard));
            body.Children.Add(Choice("Panel sounds", Settings.Sounds, "Off", "On", on => Settings.Sounds = on));
            body.Children.Add(Choice("Submarine tubes", Settings.ManualTubes, "Worked by the game", "Worked by hand", on => Settings.ManualTubes = on));
            body.Children.Add(Ui.Text("Changes apply at once.", 12, Ui.Dim));
            Add(body, 2);

            var ok = new Button2("OK", () => Close(true));
            ok.Set(null, true, true);
            ok.Box.HorizontalAlignment = HorizontalAlignment.Right;
            Add(ok.Box, 3);

            root.Children.Add(new Border { Background = Ui.Console ? Assets.Tile("panel.png", 512, Ui.Hull) : Ui.Hull, BorderBrush = Ui.Line, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(3), Child = page });
            Ui.OnClick(root, () => { }, Click.None);     // clicks do not fall through to the menu behind
        }

        private static FrameworkElement Choice(string label, bool second, string first, string other, Action<bool> set)
        {
            Border Option(string text, bool value)
            {
                var b = new Button2(text, () => { set(value); if (_root != null) Build(_root); });
                b.Set(null, true, value == second);
                return b.Box;
            }
            var name = Ui.Text(label, 14);
            name.Width = 190;
            var row = Ui.Row(name, Option(first, false), Option(other, true));
            row.Margin = new Thickness(0, 0, 0, 12);
            return row;
        }
    }
}
