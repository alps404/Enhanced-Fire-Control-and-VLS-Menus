using System;
using System.Collections.Generic;
using System.Linq;
using Noesis;

namespace VlsCellMenu
{
    /// <summary>A three-way switch: Automatic on the left, Semi-Automatic in the middle, Hold or Off on the right.</summary>
    internal sealed class ModeSwitch
    {
        public readonly FrameworkElement Root;
        private readonly TextBlock _what = Ui.Text("", 11, Ui.Console ? Ui.B(0xE4E4D8) : Ui.Dim);
        private readonly List<Border> _parts = new List<Border>();
        private readonly Image _picture;
        private DefenseMode? _shown;

        private readonly string[] _short;
        private readonly string _file;

        /// <param name="file">the pictures of the lever: this name and 0, 1 or 2</param>
        /// <param name="tips">what each position does, at length and in a few words</param>
        public ModeSwitch(string title, string file, string third, (string tip, string words)[] tips, Action<DefenseMode> set)
        {
            string[] names = { "Automatic", "Semi-Auto", third };
            _file = file;
            _short = tips.Select(t => t.words).ToArray();
            var row = new Grid { Height = Ui.Console ? 108 : 28 };
            for (int i = 0; i < 3; i++) row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            if (Ui.Console && Assets.Picture(file + "1.png") != null)
            {
                _picture = new Image { Stretch = Stretch.Fill, IsHitTestVisible = false };
                Grid.SetColumnSpan(_picture, 3);
                row.Children.Add(_picture);
            }
            else row.Height = 28;
            for (int i = 0; i < 3; i++)
            {
                var mode = (DefenseMode)i;
                var part = new Border { Background = Ui.Clear };
                if (_picture == null)
                {
                    TextBlock t = Ui.Text(names[i], 13);
                    t.Margin = new Thickness(0);
                    t.HorizontalAlignment = HorizontalAlignment.Center;
                    part.Child = t;
                    part.BorderBrush = Ui.Line;
                    part.BorderThickness = new Thickness(1);
                    part.CornerRadius = new CornerRadius(i == 0 ? 3 : 0, i == 2 ? 3 : 0, i == 2 ? 3 : 0, i == 0 ? 3 : 0);
                }
                Ui.Tip(part, tips[i].tip);
                part.MouseLeftButtonDown += (o, args) =>
                {
                    args.Handled = true;
                    if (_shown == mode) return;
                    Sound.Play(Click.Switch);
                    try { set(mode); } catch (Exception x) { Plugin.Log.LogError(x); }
                };
                Grid.SetColumn(part, i);
                row.Children.Add(part);
                _parts.Add(part);
            }
            var s = new StackPanel { Margin = new Thickness(0, 2, 0, 8) };
            if (_picture == null) s.Children.Add(Ui.Plate(title));
            s.Children.Add(row);
            _what.HorizontalAlignment = HorizontalAlignment.Center;
            _what.Margin = new Thickness(0, 3, 0, 0);
            s.Children.Add(_what);
            Root = s;
        }

        /// <param name="mode">null: not the same everywhere</param>
        /// <param name="held">the ship is at Weapons Hold, which comes before this switch</param>
        public void Show(DefenseMode? mode, bool held)
        {
            string what = mode == null ? "Not the same for all" : held && mode != DefenseMode.Hold ? "Ship is at Weapons Hold: fires nothing by itself" : _short[(int)mode];
            if (_what.Text != what) _what.Text = what;
            if (_shown == mode && Root.Tag != null) return;
            _shown = mode;
            Root.Tag = this;
            int n = mode == null ? -1 : (int)mode;
            if (_picture != null) _picture.Opacity = mode == null ? 0.55f : 1f;
            if (_picture != null && mode == null) n = 1;
            if (_picture != null) { _picture.Source = Assets.Picture(_file + n + ".png"); return; }
            for (int i = 0; i < 3; i++) _parts[i].Background = i != n ? Ui.ButtonBack : i == 0 ? Ui.Teal : i == 1 ? Ui.Amber : Ui.Red;
        }
    }
}
