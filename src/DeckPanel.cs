using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Noesis;
using SeaPower;
using V2 = UnityEngine.Vector2;

namespace VlsCellMenu
{
    /// <summary>How a launcher is drawn.</summary>
    internal enum Look
    {
        Mount,        // torpedo tubes on a turntable, from the front
        Tubes,        // torpedo tubes in the hull, their doors side by side
        Canisters,    // missiles in boxes or canisters, from the front
        Rails         // an arm with rails, loaded from a drum below deck
    }

    /// <summary>The menu for torpedoes, anti-ship and anti-submarine missiles outside the VLS: a card for each launcher, the target, and the orders under way.</summary>
    internal sealed class DeckPanel : Page
    {
        private readonly Ship _deck;
        private readonly ObjectBase _unit;
        private readonly Grid _body;
        private Aim _target;
        private readonly Dictionary<Tube, string> _picked = new Dictionary<Tube, string>();
        // tubes that take their torpedo from the magazine as they fire, and what it would be now
        private Dictionary<Tube, string> _chamber = new Dictionary<Tube, string>();
        private readonly List<Group> _groups = new List<Group>();
        private readonly List<string> _types = new List<string>();      // their place gives the colour
        private readonly Button2 _pick, _fire, _clearTarget, _clear;
        private readonly TextBlock _targetText = Ui.Text("", 14, Ui.OnPanel), _selected = Ui.Text("", 13, Ui.OnPanel), _queueTitle = Ui.Text("ORDERS", 12, Ui.OnPanel);
        private readonly ThreatList _contacts, _inbound;
        private readonly StackPanel _queue = new StackPanel();
        private readonly List<Row> _rows = new List<Row>();
        private readonly CeaseButton _cease;
        private float _next;

        public override FrameworkElement Body { get { return _body; } }

        /// <summary>One card: a launcher, or all torpedo tubes in the bow of a submarine.</summary>
        internal sealed class Group
        {
            public string Name = "", Place = "";
            public Look Look;
            public readonly List<WeaponSystemLauncher> Launchers = new List<WeaponSystemLauncher>();
            public readonly List<Tube> Tubes = new List<Tube>();
            public readonly List<Box> Boxes = new List<Box>();
            public readonly List<Border> Drum = new List<Border>();
            public readonly List<Line> Lines = new List<Line>();
            public readonly Dictionary<string, int> Stock = new Dictionary<string, int>();     // chosen, still to be loaded
            public Border Lamp;
            public TextBlock State, Hint;
            public Button2 Load;
            public bool Loading;       // clicks choose tubes to load, not to fire
            public readonly HashSet<Tube> Marked = new HashSet<Tube>();
            public bool CanLoad { get { return Launchers.Any(l => Gear.Fits(l) || Gear.OnlyChosen(l)); } }
            public WrapPanel List;
            public IEnumerable<WeaponMagazineSystem> Magazines { get { return Launchers.Select(l => l._vwp._associatedMagazine).Where(m => m != null).Distinct(); } }
        }

        internal sealed class Box { public Tube T; public Border Outline; public Action<Brush> Paint; public TextBlock Text; public string Look; }
        internal sealed class Line { public string Ammo; public Border Root; public TextBlock Count, Range, Chosen; public Button2 Less, More, Load, Speed, Depth; }
        private sealed class Row { public Order O; public Border Root; public TextBlock Title, State; public Button2 Hold, Remove; }

        /// <param name="torpedoes">torpedo tubes, or else missile launchers without rails</param>
        public DeckPanel(Ship deck, bool torpedoes)
        {
            _deck = deck;
            _unit = deck.Unit;
            _pick = new Button2("Select Target", () => { if (PickState.Current != null) PickState.Cancel(); else PickState.Start(_unit, Aimed); Refresh(); });
            _fire = new Button2("FIRE", FireNow, Ui.Red, guarded: true);
            Ui.Tip(_fire.Box, "Every selected round is launched at the target.\nLaunchers train, load and open their doors by themselves");
            _clearTarget = new Button2("Clear", () => Aimed(null));
            _clear = new Button2("Clear Selection", () => { Drop(); Refresh(); });
            _contacts = new ThreatList("CONTACTS", "Click to target.", u => { PickState.Cancel(); Aimed(_target != null && _target.Unit == u ? null : new Aim(u)); }, "nearest first");

            if (torpedoes) _inbound = new ThreatList("INBOUND TORPEDOES", "Click to target with an anti-torpedo torpedo.", u => { PickState.Cancel(); Aimed(_target != null && _target.Unit == u ? null : new Aim(u)); });
            _cease = new CeaseButton(_unit, torpedoes ? Kind.Torpedoes : Kind.Missiles, Refresh);
            var cards = new WrapPanel();
            foreach (Group g in Groups(deck).Where(g => Shows(g.Look, torpedoes))) { _groups.Add(g); cards.Children.Add(Make(g)); }
            ScrollViewer queue = Frame.Scroll(_queue);
            queue.MaxHeight = 150;
            Grid left = Frame.Stack(
                (Ui.Row(_pick.Box, _fire.Box, _cease.Box, _targetText, _clearTarget.Box), false),
                (Ui.Display("LAUNCHERS", Frame.Scroll(cards)), true),
                (Ui.Row(_selected, _clear.Box), false),
                (_queueTitle, false),
                (Ui.Display("", queue, false), false));
            _body = Frame.Columns(left, torpedoes ? Frame.Halves(_contacts.Root, _inbound.Root) : Frame.Stack((_contacts.Root, true)));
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

        // ---- the launchers ----

        private static bool Shows(Look look, bool torpedoes) { return look != Look.Rails && torpedoes == (look == Look.Mount || look == Look.Tubes); }
        public static bool Has(Ship deck, bool torpedoes) { return deck.Launchers.Any(l => Shows(LookOf(l), torpedoes)); }

        /// <summary>Tubes built into the hull make one card for each end of the ship; anything else is a card of its own.</summary>
        internal static List<Group> Groups(Ship deck)
        {
            var list = new List<Group>();
            foreach (WeaponSystemLauncher l in deck.Launchers)
            {
                Look look = LookOf(l);
                string name = Ciws.Name(l), place = Ciws.Where(deck.Unit, l);
                if (look == Look.Tubes && deck.Unit is Submarine) place = place.Split(' ')[0];
                Group g = look == Look.Tubes ? list.Find(q => q.Look == look && q.Name == name && q.Place == place) : null;
                if (g == null) list.Add(g = new Group { Name = name, Place = place, Look = look });
                g.Launchers.Add(l);
                g.Tubes.AddRange(deck.Tubes.Where(t => t.L == l));
            }
            foreach (Group g in list) for (int i = 0; i < g.Tubes.Count; i++) g.Tubes[i].Number = i + 1;
            foreach (var same in list.GroupBy(g => g.Name + g.Place).Where(s => s.Count() > 1)) { int i = 0; foreach (Group g in same) g.Place += " " + ++i; }
            return list;
        }

        internal static Look LookOf(WeaponSystemLauncher l)
        {
            if (l._weaponType == WeaponSystem.WeaponType.Torpedo) return l._vwp._isMountRotatable ? Look.Mount : Look.Tubes;
            return Rails.IsArm(l) ? Look.Rails : Look.Canisters;
        }

        internal const float W = 330, H = 118;

        private FrameworkElement Make(Group g)
        {
            g.State = Ui.Text("", 12, Ui.Dim);
            g.Lamp = new Border { Width = 10, Height = 10, CornerRadius = new CornerRadius(5), Background = Ui.Gray, VerticalAlignment = VerticalAlignment.Center };
            var picture = new Canvas { Width = W, Height = H };
            DrawFront(picture, g);
            foreach (Box b in g.Boxes) { Box box = b; Ui.OnClick(b.Outline, () => Click(g, box.T)); }
            g.List = new WrapPanel { Width = W };
            var s = new StackPanel { Width = W };
            s.Children.Add(Ui.Row(g.Lamp, Ui.Text(g.Name, 14), Ui.Text(g.Place, 12, Ui.Dim)));
            s.Children.Add(picture);
            s.Children.Add(g.State);
            if (g.Look != Look.Canisters && g.CanLoad)
            {
                g.Hint = Ui.Text("", 12, Ui.Dim);
                g.Load = new Button2("Load Tubes", () => { g.Loading = !g.Loading; g.Marked.Clear(); foreach (Tube t in g.Tubes) _picked.Remove(t); Refresh(); });
                Ui.Tip(g.Load.Box, "Put another type into single tubes, at any time.\nThe old torpedo goes back to the magazine; the other tubes stay ready");
                s.Children.Add(Ui.Row(g.Load.Box, g.Hint));
            }
            s.Children.Add(g.List);
            return new Border { Background = Ui.Card, BorderBrush = Ui.Line, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(3), Margin = new Thickness(0, 4, 8, 4), Padding = new Thickness(10, 6, 10, 6), Child = s };
        }

        private static string F(float v) { return v.ToString("0.##", CultureInfo.InvariantCulture); }

        private static Border Round(float d, Brush back) { return new Border { Width = d, Height = d, CornerRadius = new CornerRadius(d / 2), Background = back, BorderBrush = Ui.Dim, BorderThickness = new Thickness(1.5f), IsHitTestVisible = false }; }

        /// <summary>Two arms' length of rail with the missiles on them, and next to it the drum below deck, a dot for each missile.</summary>
        internal static void DrawRails(Canvas on, Group g)
        {
            float w = W * 0.66f, drum = H - 10;
            int n = g.Tubes.Count;
            float step = Math.Min(44, (H - 8) / n), h = step - 6, y = (H - step * n) / 2;
            VlsPanel.At(on, new Border { Width = 30, Height = Math.Min(H - 4, step * n + 6), Background = Ui.Hull, BorderBrush = Ui.Dim, BorderThickness = new Thickness(1.5f), CornerRadius = new CornerRadius(4), IsHitTestVisible = false }, w * 0.36f, (H - Math.Min(H - 4, step * n + 6)) / 2);
            for (int i = 0; i < n; i++)
            {
                float m = h * 0.7f, a = m * 0.28f, b = m * 0.72f, l = w - 14;
                var missile = new Path
                {
                    // fins at the tail and amidships, and a pointed nose
                    Data = Geometry.Parse("M0,0 L" + F(l * 0.05f) + ",0 L" + F(l * 0.11f) + "," + F(a) + " L" + F(l * 0.42f) + "," + F(a) + " L" + F(l * 0.48f) + "," + F(m * 0.06f) + " L" + F(l * 0.54f) + "," + F(m * 0.06f) + " L" + F(l * 0.57f) + "," + F(a)
                        + " L" + F(l * 0.86f) + "," + F(a) + " L" + F(l) + "," + F(m / 2) + " L" + F(l * 0.86f) + "," + F(b) + " L" + F(l * 0.57f) + "," + F(b) + " L" + F(l * 0.54f) + "," + F(m * 0.94f) + " L" + F(l * 0.48f) + "," + F(m * 0.94f)
                        + " L" + F(l * 0.42f) + "," + F(b) + " L" + F(l * 0.11f) + "," + F(b) + " L" + F(l * 0.05f) + "," + F(m) + " L0," + F(m) + " Z"),
                    IsHitTestVisible = false, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
                };
                var inner = new Grid { IsHitTestVisible = false };
                inner.Children.Add(new Border { Height = 3, Background = Ui.Gray, VerticalAlignment = VerticalAlignment.Center });
                inner.Children.Add(missile);
                var rail = new Border { Width = w, Height = h, Background = Ui.Clear, CornerRadius = new CornerRadius(3), Child = inner };
                VlsPanel.At(on, rail, 0, y + step * i + 3);
                g.Boxes.Add(new Box { T = g.Tubes[i], Outline = rail, Paint = c => missile.Fill = c });
            }

            float left = W - drum - 2;
            VlsPanel.At(on, Round(drum, Ui.Hull), left, 5);
            int all = Math.Min(48, g.Magazines.Sum(m => m._ammunitionList.Sum(a => m._initialAmmoCount.TryGetValue(a, out int first) ? Math.Max(first, a._ap._magazineAmmoCount) : a._ap._magazineAmmoCount)));
            int outer = all > 26 ? all * 3 / 5 : all;
            for (int i = 0; i < all; i++)
            {
                bool inside = i >= outer;
                int k = inside ? i - outer : i, of = inside ? all - outer : outer;
                double angle = 2 * Math.PI * k / Math.Max(1, of);
                float r = drum / 2 * (inside ? 0.52f : 0.82f), d = Math.Min(11, (float)(2 * Math.PI * r / Math.Max(6, of)) * 0.8f);
                var dot = new Border { Width = d, Height = d, CornerRadius = new CornerRadius(d / 2), Background = Ui.Empty, IsHitTestVisible = false };
                VlsPanel.At(on, dot, left + drum / 2 + r * (float)Math.Sin(angle) - d / 2, 5 + drum / 2 - r * (float)Math.Cos(angle) - d / 2);
                g.Drum.Add(dot);
            }
        }

        /// <summary>From the front, each tube where the model has it: round for torpedo doors and canisters, square for the boxes of a launcher that turns.</summary>
        private static void DrawFront(Canvas on, Group g)
        {
            var places = new List<V2>();
            foreach (WeaponSystemLauncher l in g.Launchers)
            {
                V2 at = V2.zero;
                UnityEngine.GameObject o = l._containers[0]._gunObject;
                if (g.Launchers.Count > 1 && o != null && l._baseObject != null) { UnityEngine.Vector3 p = l._baseObject.transform.InverseTransformPoint(o.transform.position); at = new V2(p.x, p.y); }
                foreach (WeaponContainer c in l._containers) places.AddRange(Face.PlacesIn(l, c, g.Tubes.Count(t => t.C == c)).Select(p => g.Launchers.Count > 1 ? at : p));
            }
            List<V2> spots = Face.Fit(places, W - 24, H - 20, g.Look == Look.Canisters ? 44 : 62, out float size);
            float x0 = spots.Min(p => p.x) - size / 2 - 6, x1 = spots.Max(p => p.x) + size / 2 + 6, y0 = spots.Min(p => p.y) - size / 2 - 6, y1 = spots.Max(p => p.y) + size / 2 + 6;
            var frame = new Border { Width = x1 - x0, Height = y1 - y0, Background = Ui.Hull, BorderBrush = Ui.Dim, BorderThickness = new Thickness(1.5f), IsHitTestVisible = false, CornerRadius = new CornerRadius(g.Look != Look.Canisters ? Math.Min(x1 - x0, y1 - y0) / 2 : 4) };
            VlsPanel.At(on, frame, 12 + x0, 10 + y0);
            bool square = g.Look == Look.Canisters && g.Launchers[0]._vwp._isMountRotatable;
            for (int i = 0; i < spots.Count; i++)
            {
                float d = size * 0.88f, r = square ? 2 : d / 2;
                TextBlock number = Ui.Text(g.Tubes[i].Number.ToString(), d >= 44 ? 15 : d >= 24 ? 12 : 8, Ui.Bright);
                number.Margin = new Thickness(0);
                number.HorizontalAlignment = HorizontalAlignment.Center;
                number.IsHitTestVisible = false;
                var door = new Border { Width = d, Height = d, CornerRadius = new CornerRadius(r), Child = number };
                VlsPanel.At(on, door, 12 + spots[i].x - d / 2, 10 + spots[i].y - d / 2);
                g.Boxes.Add(new Box { T = g.Tubes[i], Outline = door, Text = number, Paint = b => door.Background = b });
            }
        }

        private Line Add(Group g, string ammo)
        {
            var l = new Line { Ammo = ammo, Count = Ui.Text("", 12), Range = Ui.Text("", 12, Ui.Dim), Chosen = Ui.Text("0", 13) };
            l.Less = new Button2("−", () => { Less(g, ammo); Refresh(); });
            l.More = new Button2("+", () => { More(g, ammo); Refresh(); });
            l.Load = new Button2("Load", () => LoadInto(g, ammo));
            l.Load.Show(false);
            var row = new Grid { Width = W };
            foreach (bool grow in new[] { false, true, false, false, false, false }) row.ColumnDefinitions.Add(new ColumnDefinition { Width = grow ? new GridLength(1, GridUnitType.Star) : GridLength.Auto });
            TextBlock name = Ui.Text(Describe.Ammo(_unit, ammo), 13);
            name.TextTrimming = TextTrimming.CharacterEllipsis;
            var words = new StackPanel();
            words.Children.Add(name);
            words.Children.Add(Ui.Row(l.Count, l.Range));
            AmmunitionParameters a = Of(ammo);
            var settings = new List<UIElement>();
            if (a != null && Settle.HasSpeeds(a))
            {
                l.Speed = new Button2("", () => { Settle.NextSpeed(_unit, a); Refresh(); });
                Ui.Tip(l.Speed.Box, "Running speed, and the range at that speed. Click for the next.\nAuto: the game chooses. Applies to every torpedo of this type the ship fires");
                settings.Add(l.Speed.Box);
            }
            if (a != null && Settle.HasDepth(a))
            {
                l.Depth = new Button2("", () => { Settle.NextDepth(_unit, ammo); Refresh(); });
                Ui.Tip(l.Depth.Box, "Depth at which it searches: shallow, above the layer, below it, or deep. Click for the next.\nAuto: the game chooses. Applies to submerged targets and shots at a position;\nagainst ships it runs at the depth the game sets");
                settings.Add(l.Depth.Box);
            }
            if (settings.Count > 0) words.Children.Add(Ui.Row(settings.ToArray()));
            FrameworkElement[] parts = { new Border { Width = 12, Height = 12, Background = Ui.AmmoColor(Index(ammo)), Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center }, words, l.Less.Box, l.Chosen, l.More.Box, l.Load.Box };
            l.Chosen.Margin = new Thickness(7, 0, 7, 0);
            for (int i = 0; i < parts.Length; i++) { Grid.SetColumn(parts[i], i); row.Children.Add(parts[i]); }
            l.Root = new Border { Child = row, BorderBrush = Ui.Line, BorderThickness = new Thickness(0, 1, 0, 0), Padding = new Thickness(0, 2, 0, 1) };
            g.Lines.Add(l);
            g.List.Children.Add(l.Root);
            return l;
        }

        private AmmunitionParameters Of(string ammo) { return _unit.getAmmunitionByName(ammo)?._ap; }

        private void LoadInto(Group g, string ammo)
        {
            foreach (Tube t in g.Tubes.Where(g.Marked.Contains).ToList()) if (Gear.Load(t, ammo)) g.Marked.Remove(t);
            Refresh();
        }

        private int Index(string ammo)
        {
            int i = _types.IndexOf(ammo);
            if (i < 0) { i = _types.Count; _types.Add(ammo); }
            return i;
        }

        // ---- choosing ----

        private bool Strike(string ammo) { return Ship.IsStrike(_unit.getAmmunitionByName(ammo)?._ap); }

        private bool Suits(string ammo) { return Strike(ammo) && (_target == null || _target.Gone || Fire.Suits(_deck, ammo, _target)); }

        /// <summary>The round in this tube, if it may be chosen.</summary>
        private string Free(Tube t)
        {
            if (t.L.Inoperable.Value) return null;
            if (_chamber.TryGetValue(t, out string next)) return Suits(next) ? next : null;
            string r = t.Rounds().FirstOrDefault();
            return r != null && Fire.Reserved(t, r) == 0 && Suits(r) ? r : null;
        }

        /// <summary>Rounds in the magazine that nobody has chosen yet.</summary>
        private int FreeStock(Group g, string ammo)
        {
            if (g.Launchers.All(l => l.Inoperable.Value)) return 0;
            int n = 0;
            foreach (WeaponMagazineSystem m in g.Magazines) n += Stored(m, ammo) - Fire.ReservedIn(m, ammo);
            foreach (Group q in _groups) if (q.Magazines.Intersect(g.Magazines).Any() && q.Stock.TryGetValue(ammo, out int chosen)) n -= chosen;
            return n - _picked.Count(p => p.Value == ammo && _chamber.ContainsKey(p.Key) && g.Magazines.Contains(p.Key.L._vwp._associatedMagazine));
        }

        private static int Stored(WeaponMagazineSystem m, string ammo) { return m._ammunitionList.Where(a => a._ap._ammunitionFileName == ammo).Sum(a => a._ap._magazineAmmoCount); }

        private void Click(Group g, Tube t)
        {
            if (g.Loading) { if (!g.Marked.Remove(t) && Gear.Why(t) == null) g.Marked.Add(t); Refresh(); return; }
            if (!_picked.Remove(t)) { string r = Free(t); if (r != null) _picked[t] = r; }
            Refresh();
        }

        private void More(Group g, string ammo)
        {
            Tube t = g.Tubes.FirstOrDefault(q => !_picked.ContainsKey(q) && Free(q) == ammo);
            if (t != null) _picked[t] = ammo;
            else if (FreeStock(g, ammo) > 0) { g.Stock.TryGetValue(ammo, out int n); g.Stock[ammo] = n + 1; }
        }

        private void Less(Group g, string ammo)
        {
            if (g.Stock.TryGetValue(ammo, out int n)) { if (n > 1) g.Stock[ammo] = n - 1; else g.Stock.Remove(ammo); return; }
            Tube t = g.Tubes.LastOrDefault(q => _picked.TryGetValue(q, out string a) && a == ammo);
            if (t != null) _picked.Remove(t);
        }

        private void Drop() { _picked.Clear(); foreach (Group g in _groups) g.Stock.Clear(); }

        private void Aimed(Aim target) { _target = target; Refresh(); }

        private void FireNow()
        {
            if (_target == null || _target.Gone) return;
            var stock = _groups.SelectMany(g => g.Stock.Select(s => (g.Launchers.Select(l => g.Tubes.First(t => t.L == l)).ToList(), s.Key, s.Value))).ToList();
            stock.AddRange(_picked.Where(p => _chamber.ContainsKey(p.Key)).Select(p => (new List<Tube> { p.Key }, p.Value, 1)));
            Order o = Fire.AddDeck(_deck, _target, _picked.Where(p => !_chamber.ContainsKey(p.Key)).ToList(), stock);
            if (o == null) return;
            Fire.ShootWhenOpen(o);
            PickState.Cancel();
            _target = null;
            Drop();
            Refresh();
        }

        // ---- refreshing ----

        private void Refresh()
        {
            if (_unit == null) return;
            _deck.Seat();
            if (_target != null && _target.Gone) _target = null;
            _chamber = Preload.Chambered(_groups.SelectMany(g => g.Tubes), a => !Strike(a) ? -1 : Suits(a) ? 0 : 1);
            foreach (Group g in _groups) g.Marked.RemoveWhere(t => Gear.Why(t) != null);
            foreach (Tube t in _picked.Keys.Where(t => Free(t) != _picked[t]).ToList()) _picked.Remove(t);
            foreach (Group g in _groups)
                foreach (string ammo in g.Stock.Keys.ToList())
                {
                    int over = -FreeStock(g, ammo);
                    if (!Suits(ammo) || over >= g.Stock[ammo]) g.Stock.Remove(ammo);
                    else if (over > 0) g.Stock[ammo] -= over;
                }

            var orderOf = new Dictionary<Tube, Order>();
            foreach (Order o in Mine()) foreach (Shot s in o.Pending) if (!s.FromStock || Preload.IsOwn(s)) orderOf[s.T] = o;
            foreach (Group g in _groups) Draw(g, orderOf);

            bool picking = PickState.Current != null;
            int n = _picked.Count + _groups.Sum(g => g.Stock.Values.Sum());
            _pick.Set(picking ? "Cancel" : "Select Target", true, picking || _target == null);
            _targetText.Text = picking ? "Right-click a track, or a position on the map" : _target == null ? "No target" : Describe.Track(_unit, _target);
            _targetText.Foreground = !picking && _targetText.Text.StartsWith("FRIENDLY") ? Ui.Red : Ui.OnPanel;
            _clearTarget.Show(_target != null && !picking);
            _fire.Show(_target != null && n > 0);
            _fire.Set(null, true, true);
            _selected.Text = n == 0 ? (_target == null ? "Select a target, then click tubes or press +" : "Click tubes or press + to choose what to fire") : n + (n == 1 ? " round selected" : " rounds selected") + (_target == null ? ", select a target" : "");
            _clear.Set(null, n > 0, false);
            _cease.Draw();
            _contacts.Draw(Inbound.Contacts(_unit), u => _target != null && _target.Unit == u, _cease.Tag(u => Fire.FiredAt(u) == 0 ? "" : Fire.FiredAt(u) + " fired"));
            _inbound?.Draw(Inbound.Torpedoes(_unit), u => _target != null && _target.Unit == u, u => Fire.FiredAt(u) == 0 ? "" : Fire.FiredAt(u) + " fired");
            DrawQueue();
        }

        private void Draw(Group g, Dictionary<Tube, Order> orderOf)
        {
            foreach (string ammo in g.Launchers.SelectMany(Ciws.AmmoOf).Distinct().ToList())
                if (Strike(ammo) && g.Lines.All(l => l.Ammo != ammo)) Add(g, ammo);

            foreach (Box b in g.Boxes)
            {
                Tube t = b.T;
                bool chambered = _chamber.TryGetValue(t, out string round);
                if (!chambered) round = t.Rounds().FirstOrDefault() ?? Fire.Queue.SelectMany(o => o.Shots).FirstOrDefault(s => Preload.IsOwn(s) && s.T == t)?.Ammo;
                // some launchers fire straight from the magazine: such a tube is ready, but not loaded with anything in particular
                bool open = round == null && t.L._vwp._perContainerReload && t.C.HasReadyCell() && g.Magazines.Any(m => m._ammunitionList.Any(a => a._ap._magazineAmmoCount > 0));
                bool suits = round != null && Suits(round), picked = _picked.ContainsKey(t), damaged = t.L.Inoperable.Value, wire = t.L.IsTubeHoldingWire();
                orderOf.TryGetValue(t, out Order order);
                string coming = Gear.Loading(t, out double seconds);
                bool reloading = round == null && (coming != null || t.L._isReloading), marked = g.Marked.Contains(t);
                if (reloading && coming == null) { seconds = Math.Max(0, Reload.Left(t.L)); coming = Gear.Wanted(t); }
                string clock = reloading && seconds > 0 ? Reload.Clock(seconds) : "";
                if (b.Text != null)
                {
                    string word = clock != "" && b.Outline.Width >= 30 ? clock : t.Number.ToString();
                    if (b.Text.Text != word) b.Text.Text = word;
                }
                string look = round + coming + marked + g.Loading + open + suits + picked + damaged + wire + chambered + reloading + order?.No;
                if (look == b.Look) continue;
                b.Look = look;
                b.Paint(round != null ? Strike(round) ? Ui.AmmoColor(Index(round)) : Ui.Gray : open ? Ui.Gray : Ui.Empty);
                b.Outline.Opacity = round != null && !suits && order == null ? 0.45f : 1f;
                b.Outline.BorderBrush = damaged ? Ui.Red : marked ? Ui.Teal : picked ? Ui.Bright : order != null ? Ui.Amber : wire ? Ui.Green : Ui.Line;
                b.Outline.BorderThickness = new Thickness(marked ? 4 : picked || damaged || order != null || wire ? 2 : 1);
                Ui.Tip(b.Outline, "Tube " + t.Number + "\n" + (round != null ? Describe.Ammo(_unit, round) : open ? "Fires from the magazine: use +" : reloading ? "Loading" + (coming == null ? "" : " " + Describe.Ammo(_unit, coming)) : "Empty")
                    + (g.Loading ? "\nClick to choose it for loading" : chambered ? g.Load != null ? "\nFor another type use + or Load Tubes" : "\nFor another type use +" : "")
                    + (wire ? "\nGuiding a torpedo by wire" : "") + (order != null ? "\nIn order #" + order.No : "") + (damaged ? "\nDamaged" : "")
                    + (round != null && !suits ? Strike(round) ? "\nCannot engage this target" : "\nNot for ships, submarines or land targets" : ""));
            }

            foreach (Line l in g.Lines)
            {
                int loaded = g.Tubes.Sum(t => t.Count(l.Ammo) + (_chamber.TryGetValue(t, out string c) && c == l.Ammo ? 1 : 0));
                int stored = g.Magazines.Sum(m => Stored(m, l.Ammo)) - _chamber.Count(c => c.Value == l.Ammo && g.Magazines.Contains(c.Key.L._vwp._associatedMagazine));
                g.Stock.TryGetValue(l.Ammo, out int chosen);
                chosen += _picked.Count(p => p.Value == l.Ammo && g.Tubes.Contains(p.Key));
                bool suits = Suits(l.Ammo);
                l.Less.Show(!g.Loading);
                l.More.Show(!g.Loading);
                l.Chosen.Visibility = g.Loading ? Visibility.Collapsed : Visibility.Visible;
                l.Load.Show(g.Loading);
                if (g.Loading) l.Load.Set(null, g.Marked.Count > 0 && stored > 0, g.Marked.Count > 0);
                if (l.Speed != null) l.Speed.Set(Settle.SpeedText(_unit, Of(l.Ammo)), true, Settle.Speed(_unit, Of(l.Ammo)) >= 0);
                if (l.Depth != null) l.Depth.Set(Settle.DepthText(_unit, l.Ammo), true, Settle.SearchDepth(_unit, l.Ammo) != AmmunitionParameters.SearchDepth.None);
                l.Count.Text = loaded + " loaded" + (g.Magazines.Any() ? ", " + stored + " in the magazine" : "");
                string text = "";
                Brush color = Ui.Dim;
                if (_target != null && !suits) text = _target.IsPoint ? "needs a track" : "cannot engage";
                else if (_target != null) Describe.Range(_unit, l.Ammo, _target, out text, out color);
                l.Range.Text = text;
                l.Range.Foreground = color;
                l.Chosen.Text = chosen.ToString();
                l.Root.Opacity = loaded + stored == 0 || !suits ? 0.45f : 1f;
                l.Less.Set(null, chosen > 0, false);
                l.More.Set(null, suits && (g.Tubes.Any(t => !_picked.ContainsKey(t) && Free(t) == l.Ammo) || FreeStock(g, l.Ammo) > 0), false);
            }

            if (g.Load != null)
            {
                g.Load.Set(g.Loading ? "Done" : "Load Tubes", true, g.Loading);
                List<double> next = g.Launchers.Select(Gear.Next).Where(t => t >= 0).ToList();
                int waiting = g.Tubes.Count(t => Gear.Loading(t, out _) != null);
                g.Hint.Text = g.Loading ? g.Marked.Count == 0 ? "Click the tubes to load" : "Now choose the torpedo below" : next.Count == 0 ? "" : waiting + (waiting == 1 ? " tube" : " tubes") + " loading, next ready in " + Reload.Clock(next.Min());
            }

            (string text, Brush color) s = State(g);
            g.State.Text = s.text;
            g.State.Foreground = s.color == Ui.Gray ? Ui.Dim : s.color;
            g.Lamp.Background = s.color;
        }

        private static (string, Brush) State(Group g)
        {
            int all = g.Launchers.Count, damaged = g.Launchers.Count(l => l.Inoperable.Value), wires = g.Launchers.Count(l => l.IsTubeHoldingWire()), loading = g.Launchers.Count(l => l._isReloading);
            string Of(int n) { return all == 1 ? "" : ": " + n + " of " + all + " tubes"; }
            if (damaged == all) return ("Damaged", Ui.Red);
            if (g.Launchers.All(l => l._isOffline)) return ("Switched off", Ui.Gray);
            if (g.Launchers.Any(l => l._executingEngageTask)) return ("Engaging" + (wires > 0 ? ", guiding by wire" : ""), Ui.Amber);
            if (wires > 0) return ("Guiding by wire" + Of(wires), Ui.Green);
            if (loading > 0) return (Reload.Text(g.Launchers.Where(l => l._isReloading)) + Of(loading), Ui.Amber);
            if (g.Tubes.All(t => !t.Rounds().Any()) && g.Magazines.All(m => m._ammunitionList.All(a => a._ap._magazineAmmoCount == 0))) return ("Empty", Ui.Red);
            return damaged > 0 ? ("Damaged" + Of(damaged), Ui.Amber) : ("Ready", Ui.Green);
        }

        // ---- the orders ----

        private List<Order> Mine() { return Fire.Queue.Where(o => o.Ship == _deck && o.Shots.Any(s => _groups.Any(g => g.Launchers.Contains(s.T.L)))).ToList(); }

        private void DrawQueue()
        {
            List<Order> orders = Mine();
            if (!orders.SequenceEqual(_rows.Select(r => r.O)))
            {
                _queue.Children.Clear();
                _rows.Clear();
                foreach (Order o in orders) { Row r = MakeRow(o); _rows.Add(r); _queue.Children.Add(r.Root); }
            }
            _queueTitle.Text = orders.Count == 0 ? "ORDERS  none" : "ORDERS  " + orders.Count;
            foreach (Row r in _rows)
            {
                Order o = r.O;
                r.Title.Text = "#" + o.No + "  " + Describe.Track(_unit, o.Target) + "   " + string.Join(", ", o.Shots.GroupBy(s => s.Ammo).Select(s => s.Count() + " × " + Describe.Ammo(_unit, s.Key)));
                bool pending = o.Pending.Any();
                int bad = o.FailedCount;
                r.State.Text = pending ? (o.Firing || o.Armed ? "Firing " : "Held ") + o.LaunchedCount + "/" + o.Shots.Count + VlsPanel.Reason(o.Pending)
                    : o.LaunchedCount + " launched" + (bad > 0 ? ", " + bad + " not" + VlsPanel.Reason(o.Shots.Where(s => s.State == ShotState.Failed)) : "");
                r.State.Foreground = pending || bad > 0 ? Ui.Amber : Ui.Green;
                r.Hold.Show(pending);
                r.Hold.Set(o.Firing || o.Armed ? "Hold Fire" : "Fire", true, !(o.Firing || o.Armed));
                r.Remove.Set(pending ? "Cancel" : "Remove", true, false);
            }
        }

        private Row MakeRow(Order o)
        {
            var r = new Row { O = o, Title = Ui.Text("", 13), State = Ui.Text("", 12, Ui.Dim) };
            r.Hold = new Button2("Hold Fire", () => { if (o.Firing || o.Armed) Fire.Hold(o); else Fire.ShootWhenOpen(o); Refresh(); }, Ui.Red);
            r.Remove = new Button2("Cancel", () => { Fire.Remove(o); Refresh(); });
            r.Root = new Border { Background = Ui.Card, Margin = new Thickness(0, 2, 0, 2), Padding = new Thickness(8, 3, 4, 3), Child = Ui.Row(r.Title, r.State, r.Hold.Box, r.Remove.Box) };
            return r;
        }
    }
}
