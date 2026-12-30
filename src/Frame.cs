using System;
using System.Collections.Generic;
using Noesis;

namespace VlsCellMenu
{
    /// <summary>One menu of the tab.</summary>
    internal abstract class Page
    {
        public abstract FrameworkElement Body { get; }
        /// <summary>Each frame while shown.</summary>
        public abstract void Tick();
        public virtual void Close() { }
    }

    /// <summary>Rows with bars between them that can be dragged, and the lines that set sizes in steps. Sizes are kept in the settings.</summary>
    internal static class Frame
    {
        public static Grid Stack(params (FrameworkElement e, bool grow)[] parts)
        {
            var g = new Grid();
            for (int i = 0; i < parts.Length; i++)
            {
                g.RowDefinitions.Add(new RowDefinition { Height = parts[i].grow ? new GridLength(1, GridUnitType.Star) : GridLength.Auto });
                Grid.SetRow(parts[i].e, i);
                g.Children.Add(parts[i].e);
            }
            return g;
        }

        /// <summary>Two parts of the same height, one above the other.</summary>
        public static Grid Halves(FrameworkElement upper, FrameworkElement lower) { return Stack((upper, true), (lower, true)); }

        /// <summary>The main part, a bar, and the column on the right, which the bar makes wider or narrower.</summary>
        public static Grid Columns(FrameworkElement left, FrameworkElement right)
        {
            var body = new Grid { Margin = Ui.Console ? new Thickness(18, 6, 18, 12) : new Thickness(10, 4, 10, 8) };
            var side = new ColumnDefinition { Width = new GridLength(Settings.Get(Size.Side)) };
            body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            body.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            body.ColumnDefinitions.Add(side);
            Border bar = Bar(Size.Side, body, true, -1, () => Settings.Get(Size.Side), v => side.Width = new GridLength(v));
            Grid.SetColumn(bar, 1);
            Grid.SetColumn(right, 2);
            body.Children.Add(left);
            body.Children.Add(bar);
            body.Children.Add(right);
            return body;
        }

        /// <summary>A bar to drag.</summary>
        /// <param name="sign">1: dragging down or to the right makes the part larger; -1: smaller</param>
        /// <param name="now">its size at the start of the drag</param>
        public static Border Bar(Size size, FrameworkElement within, bool upright, int sign, Func<float> now, Action<float> set)
        {
            var mark = new Border { Background = Ui.Console ? Ui.B(0x8A9491) : Ui.Line, CornerRadius = new CornerRadius(1.5f), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false };
            if (upright) { mark.Width = 3; mark.Height = 46; } else { mark.Width = 60; mark.Height = 3; }
            var bar = new Border { Background = Ui.Clear, Child = mark };
            if (upright) bar.Width = 12; else bar.Height = 9;
            Ui.Tip(bar, "Drag to resize. Double-click for the usual size");
            bool held = false;
            float from = 0, start = 0;
            double last = -1;
            float At(MouseEventArgs e) { Point p = e.GetPosition(within); return upright ? p.X : p.Y; }
            bar.MouseEnter += (o, e) => mark.Background = Ui.Amber;
            bar.MouseLeave += (o, e) => { if (!held) mark.Background = Ui.Console ? Ui.B(0x8A9491) : Ui.Line; };
            bar.MouseLeftButtonDown += (o, e) =>
            {
                e.Handled = true;
                double t = UnityEngine.Time.realtimeSinceStartup;
                if (t - last < 0.35) { last = -1; Settings.Set(size, 0); set(Settings.Get(size)); return; }
                last = t;
                held = bar.CaptureMouse();
                from = At(e);
                start = now();
            };
            bar.MouseMove += (o, e) =>
            {
                if (!held) return;
                e.Handled = true;
                float move = At(e) - from;
                if (Math.Abs(move) < 2) return;
                last = -1;
                Settings.Set(size, start + sign * move);
                set(Settings.Get(size));
            };
            void End() { if (!held) return; held = false; mark.Background = Ui.Console ? Ui.B(0x8A9491) : Ui.Line; Settings.Save(); }
            bar.MouseLeftButtonUp += (o, e) => { if (!held) return; e.Handled = true; bar.ReleaseMouseCapture(); End(); };
            bar.LostMouseCapture += (o, e) => End();
            return bar;
        }

        /// <summary>Lines of a name, minus, a value and plus.</summary>
        public static Grid Steps(params (string name, string tip, Func<string> text, Func<int, bool> can, Action<int> step)[] lines)
        {
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            for (int i = 0; i < 3; i++) g.ColumnDefinitions.Add(new ColumnDefinition { Width = i == 1 ? new GridLength(62) : GridLength.Auto });
            for (int row = 0; row < lines.Length; row++)
            {
                var l = lines[row];
                g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                var label = Ui.Text(l.name, 13, Ui.Console ? Ui.OnPanel : null);
                var value = Ui.Text("", 14, Ui.Console ? Ui.OnPanel : null);
                value.HorizontalAlignment = HorizontalAlignment.Center;
                value.Margin = new Thickness(0);
                Button2 less = null, more = null;
                void Show() { value.Text = l.text(); less.Set(null, l.can(-1), false); more.Set(null, l.can(1), false); }
                less = new Button2("−", () => { l.step(-1); Show(); });
                more = new Button2("+", () => { l.step(1); Show(); });
                Show();
                Ui.Tip(label, l.tip);
                FrameworkElement[] parts = { label, less.Box, value, more.Box };
                for (int c = 0; c < 4; c++)
                {
                    if (parts[c] is Border b) b.Margin = new Thickness(0, 2, 0, 2);
                    Grid.SetRow(parts[c], row);
                    Grid.SetColumn(parts[c], c);
                    g.Children.Add(parts[c]);
                }
            }
            return g;
        }

        public static (string, string, Func<string>, Func<int, bool>, Action<int>) Percent(string name, string tip, Size size)
        {
            return (name, tip, () => Settings.Get(size).ToString("0") + "%", d => Settings.Fits(size, Settings.Get(size) + d * 10), d => { Settings.Set(size, Settings.Get(size) + d * 10); Settings.Save(); });
        }

        public static ScrollViewer Scroll(FrameworkElement content)
        {
            return new ScrollViewer { Content = content, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        }
    }
}
