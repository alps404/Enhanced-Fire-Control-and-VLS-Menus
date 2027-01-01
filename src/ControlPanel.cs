using System;
using System.Collections.Generic;
using System.Linq;
using Noesis;
using SeaPower;

namespace VlsCellMenu
{
    /// <summary>What the tab shows for one unit: a row of menus, and the menu chosen.</summary>
    internal sealed class ControlPanel
    {
        public readonly ObjectBase Unit;
        public readonly Grid Root = new Grid();
        public readonly int Style = Settings.Version;

        private sealed class Menu { public string Name; public Func<Page> Make; public Page Page; public Button2 Button; }
        private readonly List<Menu> _menus = new List<Menu>();
        private readonly ScaleTransform _scale = new ScaleTransform();
        private readonly Border _host = new Border();
        private Menu _shown;
        private float _scaled;
        private static string _last;      // the next unit opens on the same menu, if it has it

        public static bool Has(ObjectBase unit) { return Ship.Of(unit) != null || Ciws.Of(unit)?.Count > 0 || Decoys.Of(unit) != null || Ship.DeckOf(unit) != null || Guns.Of(unit)?.Count > 0; }

        /// <param name="old">the panel this one replaces after a change of style</param>
        public ControlPanel(ObjectBase unit, ControlPanel old = null)
        {
            Unit = unit;
            Ship ship = Ship.Of(unit);
            if (ship != null) _menus.Add(new Menu { Name = "VLS", Make = () => new VlsPanel(ship, old?.Page<VlsPanel>()) });
            if (Ciws.Of(unit)?.Count > 0) _menus.Add(new Menu { Name = "CIWS", Make = () => new CiwsPanel(unit) });

            if (Guns.Of(unit)?.Count > 0) _menus.Add(new Menu { Name = "Guns", Make = () => new GunPanel(unit) });

            Ship deck = Ship.DeckOf(unit);
            if (deck != null)
            {
                if (ArmPanel.Has(deck)) _menus.Add(new Menu { Name = "Arm Launchers", Make = () => new ArmPanel(deck) });
                if (DeckPanel.Has(deck, false)) _menus.Add(new Menu { Name = "Missiles", Make = () => new DeckPanel(deck, false) });
                if (DeckPanel.Has(deck, true)) _menus.Add(new Menu { Name = "Torpedoes", Make = () => new DeckPanel(deck, true) });
            }
            Decoys decoys = Decoys.Of(unit);
            bool room = SubTubes.Has(deck);
            if (room) _menus.Insert(0, new Menu { Name = "Torpedo Room", Make = () => new SubPanel(deck, decoys, old?.Page<SubPanel>()) });
            if (decoys != null && (!room || decoys.Chaff.Count + decoys.Nulka.Count > 0)) _menus.Add(new Menu { Name = "Countermeasures", Make = () => new DecoyPanel(decoys) });

            var head = new Grid { Margin = Ui.Console ? new Thickness(18, 10, 18, 0) : new Thickness(10, 6, 10, 0) };
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            WrapPanel names = Ui.Row();
            foreach (Menu m in _menus)
            {
                Menu menu = m;
                m.Button = new Button2(m.Name, () => Show(menu));
                m.Button.Box.Margin = new Thickness(0, 1, 6, 1);
                if (_menus.Count > 1) names.Children.Add(m.Button.Box);
            }
            head.Children.Add(names);
            WrapPanel sizes = Ui.Row();
            Grid step = Frame.Steps(Frame.Percent("Panel Size", "Size of everything in this panel", Size.Scale));
            step.Margin = new Thickness(0, 0, 10, 0);
            var reset = new Button2("Reset Sizes", Settings.ResetSizes);
            Ui.Tip(reset.Box, "Everything back to its usual size");
            sizes.Children.Add(step);
            sizes.Children.Add(reset.Box);
            Grid.SetColumn(sizes, 1);
            head.Children.Add(sizes);

            if (Ui.Console)
            {
                Root.Children.Add(new Border { Background = Assets.Tile("panel.png", 512, Ui.B(0x3E4745)), BorderBrush = Ui.Shade(0x7C8683, 0x1A1D1C), BorderThickness = new Thickness(2), CornerRadius = new CornerRadius(4) });
                foreach (var h in new[] { HorizontalAlignment.Left, HorizontalAlignment.Right })
                    foreach (var v in new[] { VerticalAlignment.Top, VerticalAlignment.Bottom }) Root.Children.Add(Ui.Screw(h, v));
            }
            Grid all = Frame.Stack((head, false), (_host, true));
            all.LayoutTransform = _scale;
            Root.Children.Add(all);
            Show(_menus.Find(m => m.Name == _last) ?? _menus[0]);
        }

        private T Page<T>() where T : Page { return _menus.Select(m => m.Page).OfType<T>().FirstOrDefault(); }

        private void Show(Menu m)
        {
            if (_shown == m) return;
            _shown?.Page?.Close();
            _shown = m;
            _last = m.Name;
            if (m.Page == null) m.Page = m.Make();
            _host.Child = m.Page.Body;
            foreach (Menu q in _menus) q.Button.Set(null, true, q == m);
        }

        public void Tick()
        {
            float s = Settings.Get(Size.Scale) / 100;
            if (s != _scaled) { _scaled = s; _scale.ScaleX = _scale.ScaleY = s; }
            _shown.Page.Tick();
        }

        public void Close() { _shown?.Page?.Close(); }
    }
}
