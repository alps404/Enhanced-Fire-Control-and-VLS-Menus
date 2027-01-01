using System;
using Noesis;

namespace VlsCellMenu
{
    /// <summary>Colours and small parts, in one of two styles: the game's dark panels, or a fire control console.</summary>
    internal static class Ui
    {
        public static Brush White, Dim, Line, Hull, Card, Empty, Gray, Teal, Green, Amber, Red, ButtonBack, Dark, Selected, OnPanel;
        public static readonly Brush Clear = new SolidColorBrush(Color.FromArgb(0, 0, 0, 0)), Bright = B(0xFFFFFF), Black = B(0x050606), Sea = B(0x0F4F6E);
        public static bool Console { get; private set; }

        private static readonly Brush[] Bank = { B(0x1F5F5C), B(0x5E4377), B(0x6E5226), B(0x2F5480) };
        public static Brush BankColor(int i) { return Bank[i % Bank.Length]; }

        private static readonly Brush[] Ammo = { B(0x3D6FA8), B(0x8A5FB0), B(0xA8743A), B(0x4F8F4A), B(0xA84F74), B(0x5C7F9B), B(0x8C8A3B), B(0x7A5A4A) };
        public static Brush AmmoColor(int i) { return Ammo[(i < 0 ? 0 : i) % Ammo.Length]; }

        // first touched when a panel is built: brushes cannot be made before the game has started its UI library
        static Ui() { Use(Settings.Style); }

        public static void Use(Style style)
        {
            Console = style == Style.Console;
            if (Console)
            {
                White = B(0xD6F2DF); Dim = B(0x86AE96); Line = B(0x3C5248); Hull = B(0x12241F); Card = B(0x0E1C19); Empty = B(0x070C0B); Gray = B(0x3B4240);
                Teal = B(0x2E8F62); Green = B(0x4FD07F); Amber = B(0xE8A52E); Red = B(0xE0402C); ButtonBack = B(0x4A504F); Dark = B(0x0A0F0D); Selected = B(0x173B2C); OnPanel = B(0xDCDCD0);
            }
            else
            {
                White = B(0xE6EAEE); Dim = B(0x9AA3AD); Line = B(0x4A535E); Hull = B(0x1B2127); Card = B(0x232A32); Empty = B(0x14181C); Gray = B(0x4B4F54);
                Teal = B(0x2F9C95); Green = B(0x55C28A); Amber = B(0xDDA63A); Red = B(0xC9483F); ButtonBack = B(0x313A44); Dark = B(0x10161A); Selected = B(0x1E3A3C); OnPanel = B(0x9AA3AD);
            }
        }

        public static Brush B(int rgb) { return new SolidColorBrush(C(rgb)); }
        private static Color C(int rgb) { return Color.FromArgb(255, (byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb); }

        /// <summary>From top to bottom.</summary>
        public static Brush Shade(int top, int bottom)
        {
            return new LinearGradientBrush
            {
                StartPoint = new Point(0, 0), EndPoint = new Point(0, 1),
                GradientStops = new GradientStopCollection { new GradientStop(C(top), 0f), new GradientStop(C(bottom), 1f) }
            };
        }

        public static TextBlock Text(string s, float size, Brush color = null)
        {
            return new TextBlock { Text = s, FontSize = size, Foreground = color ?? White, TextWrapping = TextWrapping.NoWrap, MaxWidth = float.PositiveInfinity,
                VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) };
        }

        /// <summary>Side by side, wrapping onto a second line when the window is narrow.</summary>
        public static WrapPanel Row(params UIElement[] items)
        {
            var p = new WrapPanel { Margin = new Thickness(0, 2, 0, 2) };
            foreach (UIElement e in items)
            {
                if (e is Border b && b.Margin.Right == 0) b.Margin = new Thickness(0, 1, 6, 1);
                p.Children.Add(e);
            }
            return p;
        }

        /// <summary>On the console: a sunk display with a glass front, and an engraved plate above it. In the standard style nothing is added but the heading.</summary>
        public static FrameworkElement Display(string title, FrameworkElement content, bool titled = true)
        {
            FrameworkElement inner = content;
            if (Console)
                inner = new Border
                {
                    Background = B(0x0B0D0D), BorderBrush = Shade(0x151918, 0x7B8481), BorderThickness = new Thickness(1.5f), CornerRadius = new CornerRadius(4), Padding = new Thickness(3), Margin = new Thickness(0, 1, 0, 4),
                    Child = new Border { Background = Assets.Tile("glass.png", 128, B(0x09131A)), CornerRadius = new CornerRadius(2), Padding = new Thickness(7, 4, 7, 4), Child = content }
                };
            if (!titled) return inner;
            var g = new Grid();
            g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            g.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            g.Children.Add(Plate(title));
            Grid.SetRow(inner, 1);
            g.Children.Add(inner);
            return g;
        }

        public static FrameworkElement Plate(string title)
        {
            TextBlock t = Text(title, Console ? 11 : 12, Console ? B(0xE4E4D8) : Dim);
            t.HorizontalAlignment = HorizontalAlignment.Left;
            if (!Console) return t;
            t.Margin = new Thickness(0);
            return new Border { Background = B(0x161818), BorderBrush = Shade(0x6A7270, 0x0A0B0B), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(1), Padding = new Thickness(8, 1, 8, 1),
                HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 2, 0, 1), Child = t };
        }

        public static Image Screw(HorizontalAlignment h, VerticalAlignment v)
        {
            return new Image { Source = Assets.Picture("screw.png"), Width = 14, Height = 14, HorizontalAlignment = h, VerticalAlignment = v, Margin = new Thickness(3), IsHitTestVisible = false };
        }

        public static string Nm(float unity) { return (unity / 27.559496f).ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) + " nm"; }

        public static void Tip(FrameworkElement e, string s)
        {
            e.ToolTip = new TextBlock { Text = s, TextWrapping = TextWrapping.NoWrap, MaxWidth = float.PositiveInfinity };
        }

        public static void OnClick(UIElement e, Action a, Click sound = Click.Select)
        {
            e.MouseLeftButtonDown += (o, args) =>
            {
                args.Handled = true;
                Sound.Play(sound);
                try { a(); } catch (Exception x) { Plugin.Log.LogError(x); }
            };
        }
    }

    internal sealed class Button2
    {
        public readonly Border Box;
        private readonly Border _face;
        private readonly TextBlock _text;
        private readonly Brush _on, _off;
        private readonly bool _console = Ui.Console, _red;
        private bool _enabled = true;

        /// <param name="guarded">on the console: striped surround, for the one button that launches</param>
        public Button2(string text, Action click, Brush accent = null, bool guarded = false)
        {
            _text = Ui.Text("", guarded ? 15 : 13);
            _text.Margin = new Thickness(0);
            _text.HorizontalAlignment = HorizontalAlignment.Center;
            _red = accent == Ui.Red;
            Write(text);
            if (_console)
            {
                // a push-button that lights up from inside
                _off = _red ? Ui.Shade(0x6A2A23, 0x3E1511) : Ui.Shade(0x5B6260, 0x373C3B);
                _on = _red ? Ui.Shade(0xF2573F, 0xA81F12) : Ui.Shade(0xF3BC4C, 0xB9780F);
                _text.Foreground = Ui.B(0xF2F2E8);
                _face = new Border { Child = _text, Background = _off, BorderBrush = Ui.Shade(_red ? 0xE08A7C : 0x9BA4A1, 0x1C1F1E), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(3), Padding = new Thickness(guarded ? 20 : 9, 2, guarded ? 20 : 9, 2) };
                Box = new Border { Child = _face, Background = guarded ? Assets.Tile("hazard.png", 48, Ui.Amber) : Ui.Black, CornerRadius = new CornerRadius(4), Padding = new Thickness(guarded ? 5 : 2), VerticalAlignment = VerticalAlignment.Center };
            }
            else
            {
                _on = accent ?? Ui.Teal;
                _off = Ui.ButtonBack;
                Box = _face = new Border { Child = _text, Background = _off, BorderBrush = Ui.Line, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(2),
                    Padding = new Thickness(guarded ? 20 : 10, 3, guarded ? 20 : 10, 3), VerticalAlignment = VerticalAlignment.Center };
            }
            Box.MouseLeftButtonDown += (o, args) =>
            {
                args.Handled = true;
                if (!_enabled) return;
                Sound.Play(Click.Button);
                try { click(); } catch (Exception x) { Plugin.Log.LogError(x); }
            };
        }

        private void Write(string text)
        {
            if (_console) text = text.ToUpperInvariant();
            if (_text.Text != text) _text.Text = text;
        }

        /// <summary>Null keeps the text. Accent: this is the next step.</summary>
        public void Set(string text, bool enabled, bool accent)
        {
            if (text != null) Write(text);
            _enabled = enabled;
            Brush back = enabled && accent ? _on : _off;
            if (_face.Background != back)
            {
                _face.Background = back;
                if (_console) _text.Foreground = back == _on && !_red ? Ui.Dark : Ui.B(0xF2F2E8);
            }
            float opacity = enabled ? 1f : _console ? 0.6f : 0.45f;
            if (_face.Opacity != opacity) _face.Opacity = opacity;
        }

        public void Show(bool on)
        {
            Visibility v = on ? Visibility.Visible : Visibility.Collapsed;
            if (Box.Visibility != v) Box.Visibility = v;
        }
    }
}
