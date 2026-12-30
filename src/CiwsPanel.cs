using System;
using System.Collections.Generic;
using System.Linq;
using Noesis;
using SeaPower;

namespace VlsCellMenu
{
    /// <summary>The CIWS menu: a card for every mount, each with its own switch, and what is coming at the ship.</summary>
    internal sealed class CiwsPanel : Page
    {
        private readonly ObjectBase _unit;
        private readonly List<Mount> _mounts;
        private readonly Grid _body;
        private readonly ModeSwitch _all;
        private readonly ThreatList _inbound;
        private readonly Button2 _release;
        private readonly TextBlock _summary = Ui.Text("", 13, Ui.OnPanel);
        private readonly List<Card> _cards = new List<Card>();
        private readonly CeaseButton _cease;
        private float _next;

        public override FrameworkElement Body { get { return _body; } }

        private sealed class Card
        {
            public Mount M;
            public Border Box, Lamp;
            public TextBlock State, Guns, Missiles;
            public Permission Ask;
            public Three Mode, Use;
            public Border Bar;
            public readonly List<(WeaponContainer c, int i, Border b)> Rounds = new List<(WeaponContainer, int, Border)>();
            public int Most;
            public ObjectBase Target;
        }

        public CiwsPanel(ObjectBase unit)
        {
            _unit = unit;
            _mounts = Ciws.Of(unit);
            _all = new ModeSwitch("CIWS MODE", "ciws", "Off", new[]
            {
                ("Automatic: every mount fires at whatever threatens the ship, also at a missile of your own side that has locked onto it", "All fire at inbound threats"),
                ("Semi-Automatic: the mounts track their targets but hold fire until you give permission", "All track, and wait for you"),
                ("Off: the mounts neither track nor fire, not even on your order", "All switched off")
            }, m => { foreach (Mount q in _mounts) Ciws.Set(q, m); Refresh(); });
            _inbound = new ThreatList("INBOUND THREATS", "Click to give permission, or take it back.", u => { Ciws.Release(_unit, u, !Ciws.IsReleased(_unit, u)); Refresh(); }, misses: false);
            _release = new Button2("PERMIT ALL", () =>
            {
                List<Threat> now = Inbound.AtShip(_unit);
                bool on = !now.All(t => Ciws.IsReleased(_unit, t.Unit));
                foreach (Threat t in now) Ciws.Release(_unit, t.Unit, on);
                Refresh();
            }, Ui.Red, guarded: true);
            Ui.Tip(_release.Box, "Permission for the mounts on Semi-Automatic to fire at every track in the list");
            _release.Box.HorizontalAlignment = HorizontalAlignment.Center;
            _release.Box.Margin = new Thickness(0, 6, 0, 4);

            _cease = new CeaseButton(unit, Kind.Ciws, Refresh);
            var cards = new WrapPanel();
            foreach (Mount m in _mounts) { Card c = Make(m); _cards.Add(c); cards.Children.Add(c.Box); }
            Grid left = Frame.Stack((Ui.Row(_cease.Box, _summary), false), (Ui.Display("MOUNTS", Frame.Scroll(cards)), true));
            Grid right = Frame.Stack((_all.Root, false), (_inbound.Root, true), (_release.Box, false));
            if (_mounts.Any(m => m.Missiles.Count > 0))
            {
                Grid salvo = Frame.Steps(VlsPanel.Salvo("AAW Salvo Size", "How many missiles RAM and other close-in launchers may have in the air at one threat, all together.\nOne that misses is replaced.\nDefault: as the game decides; on Semi-Automatic one at a time from each launcher", () => Ciws.Salvo(unit), n => Ciws.SetSalvo(unit, n)));
                salvo.Margin = new Thickness(0, 6, 0, 0);
                right = Frame.Stack((right, true), (salvo, false));
            }
            _body = Frame.Columns(left, right);
            Refresh();
        }

        public override void Tick()
        {
            float now = UnityEngine.Time.realtimeSinceStartup;
            if (now < _next) return;
            _next = now + 0.15f;
            Refresh();
        }

        // ---- cards ----

        private const float W = 300;

        private Card Make(Mount m)
        {
            var c = new Card { M = m, State = Ui.Text("", 12, Ui.Dim) };
            var s = new StackPanel { Width = W };
            c.Lamp = new Border { Width = 10, Height = 10, CornerRadius = new CornerRadius(5), Background = Ui.Gray, VerticalAlignment = VerticalAlignment.Center };
            s.Children.Add(Ui.Row(c.Lamp, Ui.Text(m.Name, 14), Ui.Text(m.Place, 12, Ui.Dim)));

            var picture = new Canvas { Width = W, Height = m.Missiles.Count > 0 ? 112 : 62 };
            if (m.Combined) { DrawGuns(picture, m, 0, W * 0.36f, 112); DrawLauncher(picture, c, W * 0.38f, W * 0.62f, 112); }
            else if (m.Missiles.Count > 0) DrawLauncher(picture, c, 0, W, 112);
            else DrawGuns(picture, m, 0, W, 62);
            s.Children.Add(picture);
            c.State.TextTrimming = TextTrimming.CharacterEllipsis;
            s.Children.Add(c.State);

            if (m.Guns.Count > 0)
            {
                c.Guns = Ui.Text("", 12);
                s.Children.Add(c.Guns);
                c.Bar = new Border { Height = 5, Width = 0, Background = Ui.Green, HorizontalAlignment = HorizontalAlignment.Left };
                s.Children.Add(new Border { Height = 5, Width = W, Background = Ui.Empty, Child = c.Bar, Margin = new Thickness(0, 2, 0, 4), HorizontalAlignment = HorizontalAlignment.Left });
            }
            if (m.Missiles.Count > 0) { c.Missiles = Ui.Text("", 12); s.Children.Add(c.Missiles); }

            c.Ask = new Permission("Permission to fire at this track. Other mounts on Semi-Automatic may fire at it too", "The mounts leave this track alone until you turn a switch or click it in the list",
                () => { Ciws.Release(_unit, c.Target, true); Refresh(); }, () => { Ciws.Decline(_unit, c.Target); Refresh(); });
            s.Children.Add(c.Ask.Root);
            c.Mode = new Three(new[] { "AUTO", "SEMI", "OFF" }, new[] { Ui.Teal, Ui.Amber, Ui.Red }, i => { Ciws.Set(m, (DefenseMode)i); Refresh(); });
            s.Children.Add(c.Mode.Root);
            if (m.Combined)
            {
                c.Use = new Three(new[] { "BOTH", "GUNS ONLY", "MISSILES ONLY" }, new[] { Ui.Teal, Ui.Teal, Ui.Teal }, i => { Ciws.Set(m, (Arms)i); Refresh(); });
                s.Children.Add(c.Use.Root);
            }
            c.Box = new Border { Background = Ui.Card, BorderBrush = Ui.Line, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(3), Margin = new Thickness(0, 4, 8, 4), Padding = new Thickness(10, 6, 10, 6), Child = s };
            return c;
        }

        /// <summary>The turrets from above, barrels to the right.</summary>
        private static void DrawGuns(Canvas on, Mount m, float x, float w, float h)
        {
            int n = Math.Min(4, m.Guns.Count);
            float step = h / n, body = Math.Min(38, step * 0.8f), length = Math.Min(w - body - 16, 74), left = x + (w - body - length) / 2;
            for (int i = 0; i < n; i++)
            {
                float mid = step * (i + 0.5f);
                VlsPanel.At(on, new Border { Width = length, Height = Math.Max(5, body * 0.26f), Background = Ui.Gray, BorderBrush = Ui.Dim, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(1) }, left + body - 4, mid - Math.Max(5, body * 0.26f) / 2);
                VlsPanel.At(on, new Border { Width = length, Height = 1, Background = Ui.Dim }, left + body - 4, mid - 0.5f);
                VlsPanel.At(on, new Border { Width = body, Height = body, Background = Ui.Hull, BorderBrush = Ui.Dim, BorderThickness = new Thickness(1.5f), CornerRadius = new CornerRadius(body / 2) }, left, mid - body / 2);
            }
        }

        /// <summary>The launcher from the front, a round lid for each missile.</summary>
        private static void DrawLauncher(Canvas on, Card c, float x, float w, float h)
        {
            var places = new List<UnityEngine.Vector2>();
            var rounds = new List<(WeaponContainer c, int i)>();
            foreach (WeaponSystemLauncher l in c.M.Missiles)
                foreach (WeaponContainer q in l._containers)
                {
                    int room = Face.Room(q);
                    places.AddRange(Face.PlacesIn(l, q, room));
                    for (int i = 0; i < room; i++) rounds.Add((q, i));
                }
            List<UnityEngine.Vector2> at = Face.Fit(places, w - 24, h - 20, 24, out float size);
            if (at.Count == 0) return;
            float x0 = at.Min(p => p.x) - size / 2 - 6, x1 = at.Max(p => p.x) + size / 2 + 6, y0 = at.Min(p => p.y) - size / 2 - 6, y1 = at.Max(p => p.y) + size / 2 + 6;
            VlsPanel.At(on, new Border { Width = x1 - x0, Height = y1 - y0, Background = Ui.Hull, BorderBrush = Ui.Dim, BorderThickness = new Thickness(1.5f), CornerRadius = new CornerRadius(6) }, x + 12 + x0, 10 + y0);
            for (int i = 0; i < at.Count; i++)
            {
                float d = size * 0.86f;
                var b = new Border { Width = d, Height = d, CornerRadius = new CornerRadius(d / 2), BorderBrush = Ui.Dim, BorderThickness = new Thickness(1), Background = Ui.Empty };
                VlsPanel.At(on, b, x + 12 + at[i].x - d / 2, 10 + at[i].y - d / 2);
                c.Rounds.Add((rounds[i].c, rounds[i].i, b));
            }
        }

        // ---- refreshing ----

        private void Refresh()
        {
            if (_unit == null) return;
            List<Threat> threats = Inbound.AtShip(_unit);
            _cease.Draw();
            _inbound.Draw(threats, u => Ciws.IsReleased(_unit, u), _cease.Tag(u => Ciws.IsReleased(_unit, u) ? "FIRE" : Ciws.IsDeclined(_unit, u) ? "denied" : _mounts.Any(m => m.Mode == DefenseMode.SemiAutomatic && (m.Tracking ?? Ciws.Waiting(m, threats)) == u) ? "waits for you" : _mounts.Any(m => m.Tracking == u) ? "tracked" : ""));
            DefenseMode first = _mounts[0].Mode;
            _all.Show(_mounts.All(m => m.Mode == first) ? first : (DefenseMode?)null, false);
            bool semi = _mounts.Any(m => m.Mode == DefenseMode.SemiAutomatic);
            bool all = threats.Count > 0 && threats.All(t => Ciws.IsReleased(_unit, t.Unit));
            _release.Show(semi);
            _release.Set(all ? "HOLD FIRE" : "PERMIT ALL", threats.Count > 0, threats.Count > 0 && !all);
            _summary.Text = _mounts.Count + (_mounts.Count == 1 ? " mount.  " : " mounts.  ") + (semi ? "On SEMI a mount tracks its target and waits for your permission." : "The switch on the right sets all mounts, the ones below set one each.");
            foreach (Card c in _cards) Draw(c, threats);
        }

        private void Draw(Card c, List<Threat> threats)
        {
            Mount m = c.M;
            c.Mode.Show((int)m.Mode);
            c.Use?.Show((int)m.Use);
            if (c.Guns != null)
            {
                int loaded = 0, stored = 0, most = 0;
                var counted = new HashSet<WeaponMagazineSystem>();
                foreach (WeaponSystemCIWS g in m.Guns)
                {
                    string ammo = g._ammoForEngage?._ap?._ammunitionFileName;
                    if (ammo == null) continue;
                    loaded += g.getLoadedAmmoCount(ammo);
                    most += Math.Max(1, g._vwp._associatedMagazine != null ? g._vwp._maxAmmoCount : g._vwp._internalAmmoCount);
                    if (g._vwp._associatedMagazine != null && counted.Add(g._vwp._associatedMagazine)) stored += g.getMagazineAmmoCount(ammo);
                }
                c.Most = Math.Max(c.Most, Math.Max(most, loaded));
                c.Guns.Text = loaded.ToString("N0") + " rounds ready" + (stored > 0 ? ", " + stored.ToString("N0") + " in the magazine" : "");
                c.Bar.Width = c.Most == 0 ? 0 : W * loaded / c.Most;
                c.Bar.Background = loaded * 4 < c.Most ? Ui.Red : loaded * 2 < c.Most ? Ui.Amber : Ui.Green;
                c.Guns.Opacity = m.Use == Arms.Missiles ? 0.45f : 1f;
            }
            if (c.Missiles != null)
            {
                int left = 0, stored = 0;
                foreach (var r in c.Rounds)
                {
                    bool there = r.i < r.c._weapons.Count(w => w != null && !w.isLaunched());
                    if (there) left++;
                    r.b.Background = there ? Ui.Green : Ui.Empty;
                }
                foreach (WeaponMagazineSystem g in m.Missiles.Select(l => l._vwp._associatedMagazine).Where(g => g != null).Distinct()) stored += g._ammunitionList.Sum(a => a._ap._magazineAmmoCount);
                c.Missiles.Text = left + " of " + c.Rounds.Count + " missiles left" + (stored > 0 ? ", " + stored + " in the magazine" : "");
                c.Missiles.Opacity = m.Use == Arms.Guns ? 0.45f : 1f;
            }

            ObjectBase t = c.Target = m.Tracking ?? Ciws.Waiting(m, threats);
            bool firing = m.Guns.Any(g => g._isFiring) || m.Missiles.Any(l => l._executingEngageTask);
            string at = t == null ? "" : Named(t) + ", " + Ui.Nm((t.transform.position - _unit.transform.position).magnitude);
            bool denied = m.Mode == DefenseMode.SemiAutomatic && Ciws.IsDeclined(_unit, t), waits = m.Mode == DefenseMode.SemiAutomatic && t != null && !denied && !Ciws.IsReleased(_unit, t);
            List<WeaponSystem> all = m.Weapons.ToList();
            (string text, Brush color) state =
                all.All(w => w.Inoperable.Value) ? ("Damaged", Ui.Red)
                : m.Mode == DefenseMode.Hold ? ("Off", Ui.Gray)
                : all.All(w => w._isEmpty) ? ("Out of ammunition", Ui.Red)
                : waits ? (Permission.Waiting, Ui.Amber)
                : denied ? ("Holding fire, you denied: " + at, Ui.Dim)
                : firing && t != null ? ("Firing: " + at, Ui.Red)
                : t != null ? ("Tracking: " + at, Ui.Amber)
                : all.Any(w => w._isReloading) ? (Reload.Text(all.Where(w => w._isReloading)), Ui.Amber)
                : ("Ready", Ui.Green);
            c.State.Text = state.text;
            c.State.Foreground = state.color == Ui.Gray ? Ui.Dim : state.color;
            c.Lamp.Background = state.color;
            c.Box.BorderBrush = waits ? Ui.Amber : firing ? Ui.Red : Ui.Line;
            bool released = m.Mode == DefenseMode.SemiAutomatic && t != null && !waits && !denied;
            c.Ask.Show(waits ? Describe.FireAt(_unit, t) : released ? "Permitted: " + Describe.Track(_unit, new Aim(t)) : null, released);
        }

        private string Named(ObjectBase t)
        {
            Vehicle v = t.GetMapVehicle(_unit._taskforce);
            return v == null ? "target" : v.Identified.Value ? t.DisplayNameShort : "track " + v.Id;
        }
    }

    /// <summary>Three buttons side by side, one of them on.</summary>
    internal sealed class Three
    {
        public readonly Grid Root = new Grid { Height = 26, Margin = new Thickness(0, 4, 0, 0) };
        private readonly List<(Border box, TextBlock text)> _parts = new List<(Border, TextBlock)>();
        private readonly Brush[] _on;
        private int _shown = -1;

        public Three(string[] names, Brush[] on, Action<int> set)
        {
            _on = on;
            for (int i = 0; i < names.Length; i++)
            {
                int n = i;
                Root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                TextBlock t = Ui.Text(names[i], 12);
                t.Margin = new Thickness(0);
                t.HorizontalAlignment = HorizontalAlignment.Center;
                var b = new Border { Child = t, Background = Ui.ButtonBack, BorderBrush = Ui.Line, BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(i == 0 ? 3 : 0, i == names.Length - 1 ? 3 : 0, i == names.Length - 1 ? 3 : 0, i == 0 ? 3 : 0) };
                Ui.OnClick(b, () => { if (_shown != n) set(n); }, Click.Switch);
                Grid.SetColumn(b, i);
                Root.Children.Add(b);
                _parts.Add((b, t));
            }
        }

        public void Show(int n)
        {
            if (n == _shown) return;
            _shown = n;
            for (int i = 0; i < _parts.Count; i++)
            {
                _parts[i].box.Background = i == n ? _on[i] : Ui.ButtonBack;
                _parts[i].text.Foreground = i == n && Ui.Console ? Ui.Dark : Ui.White;
            }
        }
    }
}
