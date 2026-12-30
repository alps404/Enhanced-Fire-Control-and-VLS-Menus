using System;
using Noesis;

namespace VlsCellMenu
{
    /// <summary>An on/off setting: a tick box, or a small lever switch with a lamp on the console.</summary>
    internal sealed class Toggle
    {
        public readonly StackPanel Root = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Background = Ui.Clear };
        private readonly Image _picture;
        private readonly Border _box;
        private readonly TextBlock _tick;
        private bool? _on;

        public Toggle(string label, Action<bool> set)
        {
            TextBlock name = Ui.Text(label, 12, Ui.Console ? Ui.OnPanel : null);
            if (Ui.Console && Assets.Picture("toggle0.png") != null)
            {
                _picture = new Image { Width = 44, Height = 22, Stretch = Stretch.Fill, Margin = new Thickness(0, 0, 6, 0) };
                Root.Children.Add(_picture);
            }
            else
            {
                _tick = Ui.Text("", 12, Ui.Dark);
                _tick.Margin = new Thickness(0);
                _tick.HorizontalAlignment = HorizontalAlignment.Center;
                _box = new Border { Width = 16, Height = 16, BorderBrush = Ui.Dim, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(2), Margin = new Thickness(0, 0, 6, 0), Child = _tick, VerticalAlignment = VerticalAlignment.Center };
                Root.Children.Add(_box);
            }
            name.Margin = new Thickness(0);
            Root.Children.Add(name);
            Ui.OnClick(Root, () => { bool on = _on != true; set(on); Show(on); }, Click.Switch);
        }

        public void Show(bool on)
        {
            if (_on == on) return;
            _on = on;
            if (_picture != null) { _picture.Source = Assets.Picture(on ? "toggle1.png" : "toggle0.png"); return; }
            _box.Background = on ? Ui.Green : Ui.Empty;
            _tick.Text = on ? "✓" : "";
        }
    }
}
