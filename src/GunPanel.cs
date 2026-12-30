using System;
using System.Collections.Generic;
using System.Linq;
using Noesis;
using SeaPower;

namespace VlsCellMenu
{
    /// <summary>The menu for naval guns: what each may engage, who decides, and what it is firing at.</summary>
    internal sealed class GunPanel : Page
    {
        private readonly ObjectBase _unit;
        private readonly Grid _body;
        private readonly List<Card> _cards = new List<Card>();
        private readonly List<string> _types = new List<string>();      // their place gives the colour
        private readonly Button2 _pick, _clear;
        private readonly TextBlock _targetText = Ui.Text("", 14, Ui.OnPanel);
        private readonly ModeSwitch _all;
        private readonly ThreatList _inbound, _contacts;
        private Aim _target;
        private readonly CeaseButton _cease;
        private float _next;

        public override FrameworkElement Body { get { return _body; } }

        private sealed class Card
        {
            public Gun G;
            public Border Box, Lamp, Bar;
            public TextBlock State, Ready;
            public Permission Ask;
            public Button2 Fire;
            public Three Use, Mode;
            public StackPanel List;
            public readonly List<(string ammo, TextBlock count, FrameworkElement row)> Lines = new List<(string, TextBlock, FrameworkElement)>();
            public ObjectBase Waiting;
        }

        public GunPanel(ObjectBase unit)
        {
            _unit = unit;
            _pick = new Button2("Select Target", () => { if (PickState.Current != null) PickState.Cancel(); else PickState.Start(_unit, Aimed); Refresh(); });
            _clear = new Button2("Clear", () => Aimed(null));
            _all = new ModeSwitch("NAVAL GUNS", "gun", "Hold", new[]
            {
                ("Automatic: the guns engage by themselves, as the ship's weapons status allows", "Aim and fire by themselves"),
                ("Semi-Automatic: the guns follow their targets by themselves,\nbut fire only when you permit it", "Aim, and ask to fire"),
                ("Hold: the guns do nothing by themselves. Your own orders still go ahead", "Fire only on your order")
            }, m => { foreach (Card c in _cards) Guns.Set(c.G, m); Refresh(); });
            void Aim(ObjectBase u) { PickState.Cancel(); Aimed(_target != null && _target.Unit == u ? null : new Aim(u)); }
            _inbound = new ThreatList("INBOUND AIR TARGETS", "Click to target.", Aim, misses: false);
            _contacts = new ThreatList("CONTACTS", "Click to target.", Aim, "nearest first", false);

            _cease = new CeaseButton(unit, Kind.Guns, Refresh);
            var cards = new WrapPanel();
            List<Gun> guns = Guns.Of(unit);
            foreach (Gun g in guns)
            {
                string place = Ciws.Where(unit, g.G), name = Ciws.Name(g.G);
                List<Gun> same = guns.Where(q => Ciws.Name(q.G) == name && Ciws.Where(unit, q.G) == place).ToList();
                Card c = Make(g, name, same.Count > 1 ? place + " " + (same.IndexOf(g) + 1) : place);
                _cards.Add(c);
                cards.Children.Add(c.Box);
            }
            Grid left = Frame.Stack((Ui.Row(_pick.Box, _cease.Box, _targetText, _clear.Box), false), (Ui.Display("GUNS", Frame.Scroll(cards)), true));
            _body = Frame.Columns(left, Frame.Stack((_all.Root, false), (Frame.Halves(_inbound.Root, _contacts.Root), true)));
            Refresh();
        }

        public override void Close() { PickState.Cancel(); }

        public override void Tick()
        {
            float now = UnityEngine.Time.realtimeSinceStartup;
            if (now < _next) return;
            _next = now + 0.15f;
            Refresh();
        }

        private void Aimed(Aim target)
        {
            _target = target != null && target.IsPoint ? null : target;      // guns need a track
            Refresh();
        }

        // ---- cards ----

        private const float W = 320;

        private Card Make(Gun g, string name, string place)
        {
            var c = new Card { G = g, State = Ui.Text("", 12, Ui.Dim), Ready = Ui.Text("", 12), List = new StackPanel() };
            var s = new StackPanel { Width = W };
            c.Lamp = new Border { Width = 10, Height = 10, CornerRadius = new CornerRadius(5), Background = Ui.Gray, VerticalAlignment = VerticalAlignment.Center };
            s.Children.Add(Ui.Row(c.Lamp, Ui.Text(name, 14), Ui.Text(place, 12, Ui.Dim)));
            var picture = new Canvas { Width = W, Height = 76 };
            DrawTurret(picture, Math.Max(1, Math.Min(4, g.G._barrels.Count)));
            s.Children.Add(picture);
            c.State.TextTrimming = TextTrimming.CharacterEllipsis;
            s.Children.Add(c.State);
            s.Children.Add(c.Ready);
            c.Bar = new Border { Height = 5, Width = 0, Background = Ui.Green, HorizontalAlignment = HorizontalAlignment.Left };
            s.Children.Add(new Border { Height = 5, Width = W, Background = Ui.Empty, Child = c.Bar, Margin = new Thickness(0, 2, 0, 4), HorizontalAlignment = HorizontalAlignment.Left });
            s.Children.Add(c.List);

            c.Fire = new Button2("Open Fire", () =>
            {
                if (g.G._executingEngageTask && c.Waiting == null) Guns.Cease(g, g.G._targetObject); else Guns.Engage(g, _target?.Unit);
                Refresh();
            }, Ui.Red, guarded: true);
            Ui.Tip(c.Fire.Box, "Fires this gun at the selected target until you stop it");
            c.Fire.Box.HorizontalAlignment = HorizontalAlignment.Left;
            c.Fire.Box.Margin = new Thickness(0, 6, 0, 2);
            s.Children.Add(c.Fire.Box);

            c.Use = new Three(new[] { "AIR + SURFACE", "AIR ONLY", "SURFACE ONLY" }, new[] { Ui.Teal, Ui.Teal, Ui.Teal }, i => { Guns.Set(g, (Against)i); Refresh(); });
            Ui.Tip(c.Use.Root, "What this gun engages. Surface means ships, surfaced submarines and targets on land");
            s.Children.Add(c.Use.Root);
            c.Ask = new Permission("The gun may fire at this target", "The gun leaves this target alone until you turn its switch",
                () => { Guns.Release(g, c.Waiting); Refresh(); }, () => { Guns.Cease(g, c.Waiting); Refresh(); });
            s.Children.Add(c.Ask.Root);
            c.Mode = new Three(new[] { "AUTO", "SEMI", "HOLD" }, new[] { Ui.Teal, Ui.Amber, Ui.Red }, i => { Guns.Set(g, (DefenseMode)i); Refresh(); });
            s.Children.Add(c.Mode.Root);
            c.Box = new Border { Background = Ui.Card, BorderBrush = Ui.Line, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(3), Margin = new Thickness(0, 4, 8, 4), Padding = new Thickness(10, 6, 10, 6), Child = s };
            return c;
        }

        /// <summary>The gun house from above, barrels to the right.</summary>
        private static void DrawTurret(Canvas on, int barrels)
        {
            const float body = 58, length = 104, x = (W - body - length) / 2, mid = 38, thick = 7;
            float step = barrels == 1 ? 0 : Math.Min(14, 40f / (barrels - 1));
            for (int i = 0; i < barrels; i++)
            {
                float y = mid + (i - (barrels - 1) / 2f) * step;
                VlsPanel.At(on, new Border { Width = length, Height = thick, Background = Ui.Gray, BorderBrush = Ui.Dim, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(1) }, x + body - 6, y - thick / 2);
                VlsPanel.At(on, new Border { Width = 9, Height = thick + 3, Background = Ui.Gray, BorderBrush = Ui.Dim, BorderThickness = new Thickness(1) }, x + body + length - 15, y - thick / 2 - 1.5f);
            }
            VlsPanel.At(on, new Border { Width = body + 14, Height = body + 8, Background = Ui.Empty, BorderBrush = Ui.Dim, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius((body + 8) / 2) }, x - 7, mid - (body + 8) / 2);
            VlsPanel.At(on, new Border { Width = body, Height = body - 8, Background = Ui.Hull, BorderBrush = Ui.Dim, BorderThickness = new Thickness(1.5f), CornerRadius = new CornerRadius(8, 20, 20, 8) }, x, mid - (body - 8) / 2);
            VlsPanel.At(on, new Border { Width = 12, Height = 12, Background = Ui.Empty, BorderBrush = Ui.Dim, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(6) }, x + 10, mid - 6);
        }

        private int Index(string ammo)
        {
            int i = _types.IndexOf(ammo);
            if (i < 0) { i = _types.Count; _types.Add(ammo); }
            return i;
        }

        // ---- refreshing ----

        private void Refresh()
        {
            if (_unit == null) return;
            if (_target != null && _target.Gone) _target = null;
            bool picking = PickState.Current != null;
            _pick.Set(picking ? "Cancel" : "Select Target", true, picking || _target == null);
            _targetText.Text = picking ? "Right-click a track on the map" : _target == null ? "No target" : Describe.Track(_unit, _target);
            _targetText.Foreground = !picking && _targetText.Text.StartsWith("FRIENDLY") ? Ui.Red : Ui.OnPanel;
            _clear.Show(_target != null && !picking);
            bool same = _cards.All(c => c.G.Mode == _cards[0].G.Mode);
            _all.Show(same ? _cards[0].G.Mode : (DefenseMode?)null, _unit._weaponStatus == ObjectBase.WeaponStatus.Hold);
            Func<ObjectBase, bool> chosen = u => _target != null && _target.Unit == u;
            Func<ObjectBase, string> tag = u => _cards.Any(c => c.G.Waiting == u) ? "waits for you" : _cards.Any(c => c.G.G._executingEngageTask && c.G.G._targetObject == u) ? "engaged" : "";
            tag = _cease.Tag(tag);
            _cease.Draw();
            _inbound.Draw(Inbound.For(_unit), chosen, tag);
            _contacts.Draw(Inbound.Contacts(_unit), chosen, tag);
            foreach (Card c in _cards) Draw(c);
        }

        private void Draw(Card c)
        {
            Gun g = c.G;
            WeaponSystemGun w = g.G;
            var rounds = Guns.Rounds(g);
            foreach (var r in rounds)
            {
                if (c.Lines.All(l => l.ammo != r.name))
                {
                    TextBlock count = Ui.Text("", 12, Ui.Dim);
                    WrapPanel row = Ui.Row(new Border { Width = 12, Height = 12, Background = Ui.AmmoColor(Index(r.name)), VerticalAlignment = VerticalAlignment.Center }, Ui.Text(Describe.Ammo(_unit, r.name), 13), count);
                    c.Lines.Add((r.name, count, row));
                    c.List.Children.Add(row);
                }
                var line = c.Lines.Find(l => l.ammo == r.name);
                line.count.Text = r.count + (w._executingEngageTask && w._ammoForEngage?._ap?._ammunitionFileName == r.name ? "  in use" : "");
                line.row.Opacity = r.count == 0 ? 0.45f : 1f;
            }
            bool fed = w._vwp._associatedMagazine != null;
            int ready = fed ? w._sharedLoadedAmmoCount : rounds.Sum(r => r.count), most = Math.Max(1, Math.Max(ready, fed ? w._vwp._maxAmmoCount : w._vwp._internalAmmoCount));
            c.Ready.Text = ready + " of " + most + " rounds ready";
            c.Bar.Width = W * ready / most;
            c.Bar.Background = ready * 4 < most ? Ui.Red : ready * 2 < most ? Ui.Amber : Ui.Green;

            c.Use.Show((int)g.Use);
            c.Mode.Show((int)g.Mode);
            ObjectBase ask = c.Waiting = g.Waiting;
            c.Ask.Show(ask == null ? null : Describe.FireAt(_unit, ask));
            bool busy = w._executingEngageTask && ask == null, can = !busy && Guns.CanFire(g, _target?.Unit);
            c.Fire.Set(busy ? "Cease Fire" : "Open Fire", busy || can, can);

            string at = w._targetObject == null ? "" : " " + Describe.Track(_unit, new Aim(w._targetObject));
            (string text, Brush color) s = w.Inoperable.Value ? ("Damaged", Ui.Red)
                : w._isOffline ? ("Switched off", Ui.Gray)
                : rounds.Sum(r => r.count) == 0 ? ("Out of ammunition", Ui.Red)
                : ask != null ? (Permission.Waiting, Ui.Amber)
                : w._executingEngageTask ? ((w._isReloading ? Reload.Text(w) + ", then" : w._engageState == WeaponSystem.EngageState.Firing ? "Firing at" : "Aiming at") + at, Ui.Red)
                : w._isReloading ? (Reload.Text(w), Ui.Amber)
                : _target != null && !can ? (Why(g, _target.Unit), Ui.Amber)
                : ("Ready", Ui.Green);
            c.State.Text = s.text;
            c.State.Foreground = s.color == Ui.Gray ? Ui.Dim : s.color;
            c.Lamp.Background = s.color;
            c.Box.BorderBrush = ask != null ? Ui.Amber : busy ? Ui.Red : Ui.Line;
        }

        private static string Why(Gun g, ObjectBase target)
        {
            return !g.Fits(target) ? "Ready, set to " + (g.Use == Against.Air ? "air" : "surface") + " targets only"
                : g.G._vwp._engageOnlyInsideArc && !g.G.targetIsInFiringArc(target.transform.position) ? "Ready, target outside its arc"
                : "Ready, cannot reach the target";
        }
    }
}
