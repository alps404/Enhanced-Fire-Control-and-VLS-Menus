using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Noesis;
using SeaPower;
using V2 = UnityEngine.Vector2;

namespace VlsCellMenu
{
    /// <summary>A submarine's torpedo tubes and its noisemakers on one screen. The tubes stand where the boat has them: port on the left, starboard on the right, the upper ones on top, and between them the hull from the front with the outer doors.</summary>
    internal sealed class SubPanel : Page
    {
        private readonly Ship _deck;
        private readonly Decoys _decoys;
        private readonly ObjectBase _unit;
        private readonly Grid _body;
        private Aim _target;
        private readonly HashSet<Tube> _picked = new HashSet<Tube>();
        private readonly List<Card> _cards = new List<Card>();
        private readonly List<Line> _lines = new List<Line>();
        private readonly List<Ejector> _ejectors = new List<Ejector>();
        private readonly StackPanel _weapons = new StackPanel();
        private readonly Dictionary<int, StackPanel> _sections = new Dictionary<int, StackPanel>();      // by calibre; one for all where the boat has only one
        private readonly bool _mixed;
        private readonly Button2 _pick, _fire, _clearTarget, _clear, _noise;
        private readonly TextBlock _targetText = Ui.Text("", 14, Ui.OnPanel), _selected = Ui.Text("", 13, Ui.OnPanel);
        private readonly ThreatList _contacts;
        private readonly WireList _wires;
        private readonly OrderList _orders;
        private readonly CeaseButton _cease;
        private readonly ModeSwitch _mode;
        private readonly Permission _noiseAsk;
        private float _next;

        public override FrameworkElement Body { get { return _body; } }

        /// <summary>One tube: the card with a cut through it, and its door in the drawing of the hull.</summary>
        private sealed class Card
        {
            public Tube T;
            public Border Root, Water, Shut, Opened, Wire, Plate, Bore, Nose;
            public Path Round;
            public TextBlock Name, State, Number;
            public Border[] Lamps;
            public TextBlock[] Words;
            public Button2 Pump, Gate, Load;
            public string Look, PumpTip, GateTip, LoadTip;
        }

        private sealed class Line { public string Ammo; public int Bore; public Border Root; public TextBlock Count, Range; public Button2 Load, Speed, Depth, Seeker; public string LoadTip; }
        private sealed class Ejector { public WeaponSystemLauncher L; public Border Lamp; public TextBlock State; public Button2 Go; public List<Border> Rounds = new List<Border>(); public int Room; }

        /// <param name="old">the panel this one replaces after a change of style</param>
        public SubPanel(Ship deck, Decoys decoys, SubPanel old = null)
        {
            _deck = deck;
            _unit = deck.Unit;
            _decoys = decoys;
            if (old != null) { _target = old._target; _picked.UnionWith(old._picked); }
            _pick = new Button2("Select Target", () => { if (PickState.Current != null) PickState.Cancel(); else PickState.Start(_unit, Aimed); Refresh(); });
            _fire = new Button2("FIRE", FireNow, Ui.Red, guarded: true);
            Ui.Tip(_fire.Box, "Fires the selected tubes at the target.\nA tube that is not flooded, or whose outer door is shut, holds its shot until you have seen to it");
            _clearTarget = new Button2("Clear", () => Aimed(null));
            _clear = new Button2("Clear Selection", () => { _picked.Clear(); Refresh(); });
            _cease = new CeaseButton(_unit, Kind.Torpedoes, Refresh);
            void Toggle(ObjectBase u) { PickState.Cancel(); Aimed(_target != null && _target.Unit == u ? null : new Aim(u)); }
            _contacts = new ThreatList("CONTACTS", "Click to target.", Toggle, "inbound torpedoes first, then the nearest");
            _wires = new WireList(_unit, TubeOf);

            var room = new StackPanel();
            var tubes = deck.Tubes.Where(t => SubTubes.Claims(t.L)).ToList();
            for (int i = 0; i < tubes.Count; i++) tubes[i].Number = i + 1;
            List<int> bores = tubes.Select(t => Calibre.Of(t.L)).Distinct().OrderByDescending(b => b).ToList();
            _mixed = bores.Count > 1;
            foreach (var g in tubes.GroupBy(t => Ciws.Where(_unit, t.L).Split(' ')[0])) room.Children.Add(Compartment(g.Key, g.ToList()));
            room.Children.Add(Heading("WEAPONS", "Select dry tubes, then press Load"));
            room.Children.Add(_weapons);
            foreach (int bore in _mixed ? bores : new List<int> { 0 })
            {
                var section = new StackPanel();
                if (_mixed)
                {
                    TextBlock title = Ui.Text((bore == 0 ? "OTHER" : bore + " MM") + " WEAPONS  for " + Numbers(tubes.Where(t => Calibre.Of(t.L) == bore)), 12, BoreColor(bore));
                    title.Margin = new Thickness(0, 6, 0, 2);
                    section.Children.Add(title);
                }
                _sections[bore] = section;
                _weapons.Children.Add(section);
            }

            if (decoys != null && decoys.Noise.Count > 0)
            {
                room.Children.Add(Heading("NOISEMAKERS", ""));
                _noiseAsk = new Permission("Deploys now", "Not against what is coming now. The boat asks again when something new comes", () => { _decoys.Drop(); Refresh(); }, () => { _decoys.Deny(_decoys.NoiseAsk); Refresh(); });
                _noiseAsk.Root.MaxWidth = 560;
                _noiseAsk.Root.HorizontalAlignment = HorizontalAlignment.Left;
                room.Children.Add(_noiseAsk.Root);
                var row = new WrapPanel();
                foreach (WeaponSystemLauncher l in decoys.Noise.OrderBy(l => Across(l))) row.Children.Add(Make(l));
                room.Children.Add(row);
                _noise = new Button2("DEPLOY NOISEMAKER", () => { _decoys.Drop(); Refresh(); }, Ui.Red);
                Ui.Tip(_noise.Box, "Launches one noisemaker from the first ejector that is ready");
                _mode = new ModeSwitch("COUNTERMEASURES", "decoy", "Off", new[]
                {
                    ("Automatic: the boat deploys noisemakers against torpedoes by itself", "Deploys by itself"),
                    ("Semi-Automatic: the boat asks, and deploys when you permit it.\nA message appears when it wants to", "Asks you before deploying"),
                    ("Off: the boat never deploys anything by itself.\nThe buttons here and the game's own keys still work", "Deploys only on your order")
                }, m => { _decoys.Mode = m; Refresh(); });
            }

            _orders = new OrderList(_unit, Refresh);
            ScrollViewer view = Frame.Scroll(room);
            WrapPanel top = _noise == null ? Ui.Row(_pick.Box, _fire.Box, _cease.Box, _targetText, _clearTarget.Box) : Ui.Row(_pick.Box, _fire.Box, _cease.Box, _noise.Box, _targetText, _clearTarget.Box);
            Grid left = Frame.Stack((top, false), (Ui.Display("TORPEDO ROOM", view), true), (Ui.Row(_selected, _clear.Box), false), (_orders.Title, false), (_orders.Root, false));
            Grid lists = Frame.Halves(_contacts.Root, _wires.Root);
            _body = Frame.Columns(left, _mode == null ? lists : Frame.Stack((_mode.Root, false), (lists, true)));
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

        // ---- the torpedo room ----

        private const float W = 222, CutHeight = 42, FaceWidth = 190;

        private static FrameworkElement Heading(string title, string hint)
        {
            WrapPanel p = Ui.Row(Ui.Text(title, 12, Ui.Dim), Ui.Text(hint, 11, Ui.Dim));
            p.Margin = new Thickness(0, 8, 0, 2);
            return p;
        }

        /// <summary>Where the boat has this tube: x to starboard, y up.</summary>
        private static V2 Spot(Tube t)
        {
            UnityEngine.GameObject o = t.C._gunObject;
            if (o == null || t.L._baseObject == null) return V2.zero;
            UnityEngine.Vector3 p = t.L._baseObject.transform.InverseTransformPoint(o.transform.position);
            return new V2(p.x, p.y);
        }

        private float Across(WeaponSystemLauncher l)
        {
            UnityEngine.GameObject o = l._containers[0]._gunObject;
            return o == null ? 0 : _unit.transform.InverseTransformPoint(o.transform.position).x;
        }

        /// <summary>Which tubes go on the left, on the right and in the middle, each from the top down; by their place in the list.</summary>
        internal static (List<int> port, List<int> centre, List<int> starboard) Sides(IList<V2> at)
        {
            float most = at.Count == 0 ? 0 : at.Max(p => Math.Abs(p.x));
            int Side(V2 p) { return Math.Abs(p.x) <= most * 0.12f ? 0 : p.x < 0 ? -1 : 1; }
            List<int> Of(int side) { return Enumerable.Range(0, at.Count).Where(i => Side(at[i]) == side).OrderByDescending(i => Math.Round(at[i].y, 3)).ThenByDescending(i => Math.Abs(at[i].x)).ToList(); }
            return (Of(-1), Of(0), Of(1));
        }

        private FrameworkElement Compartment(string place, List<Tube> tubes)
        {
            List<V2> at = tubes.Select(Spot).ToList();
            var sides = Sides(at);
            bool aft = place == "Aft";
            List<Card> cards = tubes.Select(t => Make(t, aft)).ToList();
            _cards.AddRange(cards);
            var g = new Grid { HorizontalAlignment = HorizontalAlignment.Left };
            for (int i = 0; i < 3; i++) g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            void Column(List<int> those, int col)
            {
                var s = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                foreach (int i in those) s.Children.Add(cards[i].Root);
                Grid.SetColumn(s, col);
                g.Children.Add(s);
            }
            Column(sides.port, 0);
            FrameworkElement face = FrontOf(cards, at, Math.Max(150, Math.Min(260, Math.Max(sides.port.Count, sides.starboard.Count) * 62)));
            Grid.SetColumn(face, 1);
            g.Children.Add(face);
            Column(sides.starboard, 2);
            if (sides.centre.Count > 0)
            {
                var row = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Center };
                foreach (int i in sides.centre) row.Children.Add(cards[i].Root);
                Grid.SetRow(row, 1);
                Grid.SetColumnSpan(row, 3);
                g.Children.Add(row);
            }
            var all = new StackPanel();
            all.Children.Add(Heading(place.ToUpperInvariant() + " TUBES", string.Join(", ", tubes.Select(t => Ciws.Name(t.L)).Distinct()) + ". Seen from inside, looking forward"));
            all.Children.Add(new Viewbox { Child = g, Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly, HorizontalAlignment = HorizontalAlignment.Left });      // smaller in a narrow window
            return all;
        }

        /// <summary>To scale where the doors come out large enough to see and click. Where a wide hull would make dots of them they are moved together: still left and right, above and below each other as on the boat.</summary>
        internal static List<V2> Doors(List<V2> at, float w, float h, out float size)
        {
            List<V2> spots = Face.Fit(at, w, h, 50, out size);
            if (size >= 32 || at.Count < 2) return spots;
            float x0 = at.Min(p => p.x), x1 = at.Max(p => p.x), y0 = at.Min(p => p.y), y1 = at.Max(p => p.y);
            int rows = at.Select(p => Math.Round(p.y, 3)).Distinct().Count();
            float wide = w - 50, high = Math.Min(h - 10, (rows - 1) * 46);
            List<V2> close = at.Select(p => new V2(w / 2 + (x1 - x0 < 0.0004f ? 0 : (p.x - (x0 + x1) / 2) / (x1 - x0) * wide), h / 2 - (y1 - y0 < 0.0004f ? 0 : (p.y - (y0 + y1) / 2) / (y1 - y0) * high))).ToList();
            float near = 44;
            for (int i = 0; i < close.Count; i++) for (int j = 0; j < i; j++) near = Math.Min(near, Math.Max(Math.Abs(close[i].x - close[j].x), Math.Abs(close[i].y - close[j].y)));
            if (near <= size) return spots;
            size = near;
            return close;
        }

        /// <summary>The hull from the front with the outer doors. A door that is shut hides the tube; an open one shows the water and the nose of the weapon in it.</summary>
        private FrameworkElement FrontOf(List<Card> cards, List<V2> at, float h)
        {
            var on = new Canvas { Width = FaceWidth, Height = h, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0, 8, 0) };
            List<V2> spots = Doors(at, FaceWidth - 50, h - 50, out float size);
            float x0 = spots.Min(p => p.x), x1 = spots.Max(p => p.x), y0 = spots.Min(p => p.y), y1 = spots.Max(p => p.y), d = Math.Min(h, FaceWidth);
            d = Math.Min(d, Math.Max(90, (float)Math.Sqrt((x1 - x0) * (x1 - x0) + (y1 - y0) * (y1 - y0)) + size + 22));
            VlsPanel.At(on, Disc(d, Ui.Hull, Ui.Dim, 2), 25 + (x0 + x1) / 2 - d / 2, 25 + (y0 + y1) / 2 - d / 2);
            for (int i = 0; i < cards.Count; i++)
            {
                Card c = cards[i];
                float s = size * 0.86f * (Bore(c.T) > 0 ? Math.Min(1, Bore(c.T) / (float)cards.Max(k => Bore(k.T))) : 1), x = 25 + spots[i].x - s / 2, y = 25 + spots[i].y - s / 2;
                c.Bore = Disc(s, Ui.Empty, Ui.Line, 2);
                c.Nose = Disc(s * 0.62f, Ui.Gray, Ui.Dark, 1);
                c.Nose.HorizontalAlignment = HorizontalAlignment.Center;
                c.Nose.VerticalAlignment = VerticalAlignment.Center;
                c.Plate = Disc(s - 5, Ui.Shade(0x59635F, 0x343B39), Ui.Dark, 1);
                c.Plate.HorizontalAlignment = HorizontalAlignment.Center;
                c.Plate.VerticalAlignment = VerticalAlignment.Center;
                c.Number = Ui.Text(c.T.Number.ToString(), s >= 30 ? 14 : 10, Ui.Bright);
                c.Number.Margin = new Thickness(0);
                c.Number.HorizontalAlignment = HorizontalAlignment.Center;
                c.Number.IsHitTestVisible = false;
                var inside = new Grid();
                inside.Children.Add(c.Nose);
                inside.Children.Add(c.Plate);
                inside.Children.Add(c.Number);
                c.Bore.Child = inside;
                c.Bore.IsHitTestVisible = true;
                Ui.OnClick(c.Bore, () => Click(c.T));
                VlsPanel.At(on, c.Bore, x, y);
            }
            return on;
        }

        private static Border Disc(float d, Brush back, Brush edge, float thick) { return new Border { Width = d, Height = d, CornerRadius = new CornerRadius(d / 2), Background = back, BorderBrush = edge, BorderThickness = new Thickness(thick), IsHitTestVisible = false }; }
        private static Border Bar(float w, float h, Brush back) { return new Border { Width = w, Height = h, Background = back, CornerRadius = new CornerRadius(1), IsHitTestVisible = false }; }

        private int Bore(Tube t) { return _mixed ? Calibre.Of(t.L) : 0; }
        private static Brush BoreColor(int bore) { return bore >= 600 ? Ui.Amber : bore >= 500 ? Ui.Teal : Ui.Dim; }
        internal static string Numbers(IEnumerable<Tube> tubes) { var n = tubes.Select(t => t.Number.ToString()).ToList(); return (n.Count == 1 ? "tube " : "tubes ") + string.Join(", ", n); }

        private Card Make(Tube t, bool aft)
        {
            var c = new Card { T = t, Name = Ui.Text("", 13), State = Ui.Text("", 12, Ui.Dim) };
            TextBlock digit = Ui.Text(t.Number.ToString(), 13, Ui.Bright);
            digit.Margin = new Thickness(0);
            digit.HorizontalAlignment = HorizontalAlignment.Center;
            var number = new Border { Width = 22, Height = 20, Background = Ui.Dark, CornerRadius = new CornerRadius(2), Margin = new Thickness(0, 0, 6, 0), Child = digit };
            c.Name.TextTrimming = c.State.TextTrimming = TextTrimming.CharacterEllipsis;
            c.Name.Width = W - 36;
            var s = new StackPanel { Width = W };
            if (Bore(t) > 0)
            {
                TextBlock mm = Ui.Text(Bore(t) + " mm", 11, Ui.Dark);
                mm.Margin = new Thickness(0);
                mm.HorizontalAlignment = HorizontalAlignment.Center;
                var tag = new Border { Width = 50, Height = 18, Background = BoreColor(Bore(t)), CornerRadius = new CornerRadius(2), Child = mm };
                c.Name.Width = W - 92;
                s.Children.Add(Ui.Row(number, tag, c.Name));
            }
            else s.Children.Add(Ui.Row(number, c.Name));
            s.Children.Add(Cut(c, aft));

            string[] words = { "LOADED", "FLOODED", "DOOR", "WIRE" };
            float[] wide = { 50, 56, 66, 42 };
            c.Lamps = new Border[4];
            c.Words = new TextBlock[4];
            var lamps = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 2, 0, 2) };
            for (int i = 0; i < 4; i++)
            {
                TextBlock w = c.Words[i] = Ui.Text(words[i], 9, Ui.Dim);
                w.Margin = new Thickness(0);
                w.HorizontalAlignment = HorizontalAlignment.Center;
                lamps.Children.Add(c.Lamps[i] = new Border { Width = wide[i], Height = 15, Background = Ui.Empty, BorderBrush = Ui.Line, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(2), Margin = new Thickness(0, 0, 2, 0), Child = w });
            }
            s.Children.Add(lamps);
            s.Children.Add(c.State);
            c.Pump = new Button2("Flood", () => { Chamber h = SubTubes.Of(t.C); if (h != null) { if (h.Water == Water.Dry || h.Water == Water.Draining) SubTubes.Flood(h); else SubTubes.Drain(h); } Refresh(); });
            c.Gate = new Button2("Open Door", () => { Chamber h = SubTubes.Of(t.C); if (h != null) { if (h.Door == Door.Shut || h.Door == Door.Closing) SubTubes.Open(h); else SubTubes.Shut(h); } Refresh(); }, Ui.Amber);
            c.Load = new Button2("Reload", () => { Chamber h = SubTubes.Of(t.C); if (h != null) { if (h.Coming != null) SubTubes.StopLoading(h); else { string a = Next(h); if (a != null) SubTubes.Load(h, a); } } Refresh(); });
            s.Children.Add(Ui.Row(c.Pump.Box, c.Gate.Box, c.Load.Box));
            c.Root = new Border { Background = Ui.Card, BorderBrush = Ui.Line, BorderThickness = new Thickness(2), CornerRadius = new CornerRadius(3), Margin = new Thickness(0, 3, 4, 3), Padding = new Thickness(7, 3, 3, 3), Child = s };
            Ui.OnClick(c.Root, () => Click(t));
            return c;
        }

        /// <summary>A cut through the tube: the weapon, the water around it, and the outer door at the end towards the sea.</summary>
        private static Canvas Cut(Card c, bool aft)
        {
            var on = new Canvas { Width = W, Height = CutHeight, IsHitTestVisible = false };
            const float x = 8, y = 7, w = W - 34, h = CutHeight - 14;
            VlsPanel.At(on, new Border { Width = w, Height = h, Background = Ui.Empty, BorderBrush = Ui.Dim, BorderThickness = new Thickness(0, 2, 0, 2) }, x, y);
            c.Water = Bar(w, 0, Ui.Sea);
            VlsPanel.At(on, c.Water, x, y + h - 2);
            float l = w - 24, t = h - 12;
            string F(float v) { return v.ToString("0.#", CultureInfo.InvariantCulture); }
            c.Round = new Path
            {
                // propeller, tapered tail, body and a round nose
                Data = Geometry.Parse("M0," + F(t * 0.1f) + " L" + F(l * 0.02f) + "," + F(t * 0.1f) + " L" + F(l * 0.02f) + "," + F(t * 0.35f) + " L" + F(l * 0.12f) + ",0 L" + F(l - t / 2) + ",0 C" + F(l) + "," + F(t * 0.1f) + " " + F(l) + "," + F(t * 0.9f) + " " + F(l - t / 2) + "," + F(t)
                    + " L" + F(l * 0.12f) + "," + F(t) + " L" + F(l * 0.02f) + "," + F(t * 0.65f) + " L" + F(l * 0.02f) + "," + F(t * 0.9f) + " L0," + F(t * 0.9f) + " Z"),
                Stroke = Ui.Dim, StrokeThickness = 1, IsHitTestVisible = false
            };
            VlsPanel.At(on, c.Round, x + 10, y + 6);
            VlsPanel.At(on, c.Wire = Bar(w + 16, 1.5f, Ui.Green), x + 6, y + h / 2);
            VlsPanel.At(on, Bar(6, h + 6, Ui.Gray), x - 4, y - 3);                 // breech door
            VlsPanel.At(on, c.Shut = Bar(6, h + 6, Ui.Gray), x + w, y - 3);        // outer door, over the mouth
            VlsPanel.At(on, c.Opened = Bar(18, 5, Ui.Green), x + w, y - 6);        // swung out
            if (aft)
            {
                on.RenderTransform = new ScaleTransform { ScaleX = -1, ScaleY = 1 };
                on.RenderTransformOrigin = new Point(0.5f, 0.5f);
            }
            return on;
        }

        private FrameworkElement Make(WeaponSystemLauncher l)
        {
            var e = new Ejector { L = l, State = Ui.Text("", 12, Ui.Dim), Room = Math.Max(1, l._containers.Sum(Face.Room)) };
            e.Lamp = Disc(10, Ui.Gray, Ui.Gray, 0);
            e.Lamp.VerticalAlignment = VerticalAlignment.Center;
            var s = new StackPanel { Width = W };
            s.Children.Add(Ui.Row(e.Lamp, Ui.Text(Ciws.Name(l), 13), Ui.Text(Ciws.Where(_unit, l), 12, Ui.Dim)));
            var dots = new WrapPanel { Margin = new Thickness(0, 2, 0, 2) };
            for (int i = 0; i < Math.Min(24, e.Room); i++) { Border b = Disc(14, Ui.Empty, Ui.Dim, 1); b.Margin = new Thickness(0, 0, 3, 3); e.Rounds.Add(b); dots.Children.Add(b); }
            s.Children.Add(dots);
            s.Children.Add(e.State);
            e.Go = new Button2("Deploy", () => { _decoys.Drop(l); Refresh(); }, Ui.Red);
            s.Children.Add(Ui.Row(e.Go.Box));
            _ejectors.Add(e);
            return new Border { Background = Ui.Card, BorderBrush = Ui.Line, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(3), Margin = new Thickness(0, 3, 6, 3), Padding = new Thickness(8, 4, 4, 4), Child = s };
        }

        // ---- choosing ----

        private readonly List<string> _types = new List<string>();      // their place gives the colour

        private int Index(string ammo)
        {
            int i = _types.IndexOf(ammo);
            if (i < 0) { i = _types.Count; _types.Add(ammo); }
            return i;
        }

        private void Click(Tube t) { if (!_picked.Remove(t)) _picked.Add(t); Refresh(); }
        private void Aimed(Aim target) { _target = target; Refresh(); }

        /// <summary>What Reload puts in: the type fired last, else the first the magazine has.</summary>
        private static string Next(Chamber h)
        {
            WeaponMagazineSystem m = h.L._vwp._associatedMagazine;
            if (m == null) return null;
            if (h.Last != null && SubTubes.Spare(m, h.Last) > 0) return h.Last;
            return m._ammunitionList.Select(a => a._ap._ammunitionFileName).FirstOrDefault(a => SubTubes.Spare(m, a) > 0 && Calibre.Fits(h.L, a));
        }

        /// <summary>The round this tube could fire at the target now chosen.</summary>
        private string Shootable(Tube t)
        {
            Chamber h = SubTubes.Of(t.C);
            string a = h == null || t.L.Inoperable.Value ? null : SubTubes.Ammo(h);
            return a != null && Fire.Reserved(t, a) == 0 && _target != null && !_target.Gone && Fire.Suits(_deck, a, _target) ? a : null;
        }

        private void FireNow()
        {
            var rounds = _picked.Where(t => Shootable(t) != null).OrderBy(t => t.Number).ToDictionary(t => t, Shootable);
            if (rounds.Count == 0) return;
            Order o = Fire.AddDeck(_deck, _target, rounds.ToList(), new (List<Tube>, string, int)[0]);
            if (o == null) return;
            Fire.ShootWhenOpen(o);
            PickState.Cancel();
            _target = null;
            _picked.Clear();
            Refresh();
        }

        private void LoadPicked(string ammo, int bore)
        {
            foreach (Tube t in _picked.Where(t => Bore(t) == bore).ToList()) { Chamber h = SubTubes.Of(t.C); if (h != null && Takes(h, ammo) && SubTubes.Load(h, ammo)) _picked.Remove(t); }
            Refresh();
        }

        private static bool Takes(Chamber h, string ammo) { return Calibre.Fits(h.L, ammo) && SubTubes.WhyNotLoad(h) == null; }

        // ---- refreshing ----

        private static void Tip(FrameworkElement e, ref string last, string text) { if (last == text) return; last = text; Ui.Tip(e, text); }

        private void Refresh()
        {
            if (_unit == null) return;
            if (_target != null && _target.Gone) _target = null;
            var orderOf = new Dictionary<Tube, Order>();
            List<Order> mine = Fire.Queue.Where(o => o.Ship == _deck && o.Shots.Any(s => _cards.Any(c => c.T.L == s.T.L))).ToList();
            foreach (Order o in mine) foreach (Shot s in o.Pending) orderOf[s.T] = o;
            foreach (Card c in _cards) Draw(c, orderOf.TryGetValue(c.T, out Order o) ? o : null);

            foreach (Card c in _cards) foreach (string ammo in Ciws.AmmoOf(c.T.L)) if (_lines.All(l => l.Ammo != ammo || l.Bore != Bore(c.T)) && (Calibre.Fits(c.T.L, ammo) || c.T.Rounds().Contains(ammo))) Add(ammo, Bore(c.T));
            foreach (Line l in _lines) Draw(l);
            foreach (Ejector e in _ejectors) Draw(e);

            bool picking = PickState.Current != null;
            List<Tube> ready = _picked.Where(t => Shootable(t) != null).ToList();
            _pick.Set(picking ? "Cancel" : "Select Target", true, picking || _target == null);
            _targetText.Text = picking ? "Right-click a track, or a position on the map" : _target == null ? "No target" : Describe.Track(_unit, _target);
            _targetText.Foreground = !picking && _targetText.Text.StartsWith("FRIENDLY") ? Ui.Red : Ui.OnPanel;
            _clearTarget.Show(_target != null && !picking);
            _fire.Show(ready.Count > 0);
            _fire.Set(null, true, ready.All(t => SubTubes.IsReady(SubTubes.Of(t.C))));
            _selected.Text = Hint(ready);
            _clear.Set(null, _picked.Count > 0, false);
            _cease.Draw();
            _contacts.Draw(Inbound.TorpedoesAndContacts(_unit), u => _target != null && _target.Unit == u, _cease.Tag(Fired));
            _wires.Draw();
            _orders.Draw(mine);

            if (_mode == null) return;
            _mode.Show(_decoys.Mode, false);
            bool wants = _decoys.WantsNoise;
            ObjectBase danger = wants ? _decoys.Dangers(_decoys.NoiseAsk).FirstOrDefault() : null;
            _noiseAsk.Show(!wants ? null : "Deploy a noisemaker" + (danger == null ? "?" : " against " + Describe.Track(_unit, new Aim(danger)) + "?"));
            _noise.Set(null, _decoys.Noise.Any(_decoys.CanDrop), wants);
        }

        /// <summary>The tube a torpedo on the wire has left; 0: not known.</summary>
        private int TubeOf(Torpedo t) { return _cards.Where(c => SubTubes.Of(c.T.C) is Chamber h && SubTubes.Guided(h) == t).Select(c => c.T.Number).FirstOrDefault(); }

        private static string Fired(ObjectBase u) { return Fire.FiredAt(u) == 0 ? "" : Fire.FiredAt(u) + " fired"; }

        private string Hint(List<Tube> ready)
        {
            if (_picked.Count == 0) return "Click tubes to fire or load them";
            string n = _picked.Count + (_picked.Count == 1 ? " tube selected" : " tubes selected");
            if (_target == null) return n + ": select a target to fire, or a weapon to load";
            string wait = ready.Select(SubTubes.Waits).FirstOrDefault(w => w != null);
            return n + (ready.Count == 0 ? ": nothing in them for this target" : wait == null ? ", ready to fire" : ". Before the launch: " + wait);
        }

        private static void Lamp(Card c, int i, string word, Brush lit)
        {
            if (c.Words[i].Text != word) c.Words[i].Text = word;
            c.Lamps[i].Background = lit ?? Ui.Empty;
            c.Words[i].Foreground = lit == null ? Ui.Dim : Ui.Dark;
        }

        /// <summary>How full the tube is, 0 to 1.</summary>
        internal static double Level(Chamber h)
        {
            double Part(double all) { return all <= 0 ? 0 : Math.Max(0, Math.Min(1, h.Left / all)); }
            return h.Water == Water.Flooded ? 1 : h.Water == Water.Dry ? 0 : h.Water == Water.Flooding ? 1 - Part(Settings.FloodTime) : Part(Settings.DrainTime);
        }

        /// <summary>The state of a tube in words.</summary>
        internal static string Words(ObjectBase unit, Chamber h)
        {
            string ammo = SubTubes.Ammo(h);
            WeaponBase wire = SubTubes.Guided(h);
            if (h.L.Inoperable.Value) return "Damaged";
            if (h.Coming != null) return "Loading, " + Reload.Clock(h.LoadLeft) + " left";
            if (h.Water == Water.Flooding) return "Flooding, " + Reload.Clock(h.Left) + " left";
            if (h.Water == Water.Draining) return "Draining, " + Reload.Clock(h.Left) + " left";
            if (h.Door == Door.Opening) return "Outer door opening";
            if (h.Door == Door.Closing) return "Outer door closing";
            if (wire != null) return "Guiding by wire: keep the door open";
            if (SubTubes.HasDud(h)) return "Misfire: " + (h.Door == Door.Open ? "shut, drain and reload" : h.Water != Water.Dry ? "drain and reload" : "reload");
            if (ammo == null) return h.Door == Door.Open ? "Fired: shut the door" : h.Water != Water.Dry ? "Empty: drain to load" : "Empty";
            return h.Water == Water.Dry ? "Dry" : h.Door == Door.Shut ? "Flooded, door shut" : "READY TO FIRE";
        }

        private void Draw(Card c, Order order)
        {
            Chamber h = SubTubes.Of(c.T.C);
            bool picked = _picked.Contains(c.T);
            if (h == null) { c.State.Text = "Being prepared"; c.Pump.Set(null, false, false); c.Gate.Set(null, false, false); c.Load.Show(false); return; }
            string ammo = SubTubes.Ammo(h);
            WeaponBase wire = SubTubes.Guided(h);
            bool dud = SubTubes.HasDud(h), damaged = h.L.Inoperable.Value, ready = ammo != null && SubTubes.IsReady(h), suits = ammo == null || _target == null || _target.Gone || Fire.Suits(_deck, ammo, _target);

            string state = Words(_unit, h) + (order != null ? "  #" + order.No : "");
            if (c.State.Text != state) c.State.Text = state;
            float water = (float)Level(h) * (CutHeight - 18);
            if (Math.Abs(c.Water.Height - water) > 0.2f) { c.Water.Height = water; Canvas.SetTop(c.Water, CutHeight - 9 - water); }

            string look = ammo + h.Coming + dud + damaged + ready + suits + picked + h.Water + h.Door + (wire != null) + order?.No;
            if (look != c.Look)
            {
                c.Look = look;
                Brush color = dud ? Ui.Red : ammo != null ? Ui.AmmoColor(Index(ammo)) : h.Coming != null ? Ui.AmmoColor(Index(h.Coming)) : Ui.Gray;
                bool full = ammo != null || dud, open = h.Door == Door.Open, moving = h.Door == Door.Opening || h.Door == Door.Closing, flooded = h.Water == Water.Flooded;
                c.Name.Text = ammo != null ? Describe.Ammo(_unit, ammo) : h.Coming != null ? Describe.Ammo(_unit, h.Coming) : dud ? "Misfired weapon" : "Empty";
                c.Name.Foreground = ammo != null ? Ui.White : Ui.Dim;
                c.Round.Fill = color;
                c.Round.Visibility = full || h.Coming != null ? Visibility.Visible : Visibility.Collapsed;
                c.Round.Opacity = full ? 1f : 0.35f;
                c.Wire.Visibility = wire != null ? Visibility.Visible : Visibility.Collapsed;
                c.Shut.Visibility = open ? Visibility.Collapsed : Visibility.Visible;
                c.Shut.Background = moving ? Ui.Amber : Ui.Gray;
                c.Opened.Visibility = open || moving ? Visibility.Visible : Visibility.Collapsed;
                c.Opened.Background = moving ? Ui.Amber : Ui.Green;
                Lamp(c, 0, dud ? "MISFIRE" : h.Coming != null ? "LOADING" : "LOADED", dud ? Ui.Red : h.Coming != null ? Ui.Amber : ammo != null ? Ui.Green : null);
                Lamp(c, 1, h.Water == Water.Flooding || h.Water == Water.Draining ? h.Water.ToString().ToUpperInvariant() : flooded ? "FLOODED" : "DRY", flooded ? Ui.Green : h.Water == Water.Dry ? null : Ui.Amber);
                Lamp(c, 2, "DOOR " + (open ? "OPEN" : moving ? "…" : "SHUT"), open ? Ui.Green : moving ? Ui.Amber : null);
                Lamp(c, 3, "WIRE", wire != null ? Ui.Green : null);
                c.State.Foreground = damaged || dud ? Ui.Red : ready || wire != null ? Ui.Green : Ui.Dim;

                c.Bore.Background = flooded ? Ui.Sea : Ui.Empty;
                c.Nose.Background = color;
                c.Nose.Visibility = full ? Visibility.Visible : Visibility.Collapsed;
                c.Plate.Opacity = open ? 0f : moving ? 0.5f : 1f;
                c.Bore.BorderBrush = picked ? Ui.Bright : damaged ? Ui.Red : order != null ? Ui.Amber : wire != null || open ? Ui.Green : moving ? Ui.Amber : Ui.Line;
                c.Bore.BorderThickness = new Thickness(picked ? 4 : 2);
                c.Root.BorderBrush = picked ? Ui.Bright : damaged ? Ui.Red : order != null ? Ui.Amber : Ui.Line;
                c.Root.Background = picked ? Ui.Selected : Ui.Card;
                c.Root.Opacity = suits ? 1f : 0.55f;
                Ui.Tip(c.Bore, "Tube " + c.T.Number + "\n" + c.Name.Text + "\nOuter door " + h.Door.ToString().ToLowerInvariant() + "\nClick to select");
            }

            bool fill = h.Water == Water.Dry || h.Water == Water.Draining, unlock = h.Door == Door.Shut || h.Door == Door.Closing;
            string noPump = fill ? SubTubes.WhyNotFlood(h) : SubTubes.WhyNotDrain(h), noGate = unlock ? SubTubes.WhyNotOpen(h) : SubTubes.WhyNotShut(h);
            c.Pump.Set(fill ? "Flood" : "Drain", noPump == null, fill && ammo != null && (picked || order != null));
            Tip(c.Pump.Box, ref c.PumpTip, noPump != null ? "Not now: " + noPump : fill ? "Lets the sea in. The outer door opens only on a flooded tube" : "Pumps the tube dry. Only a dry tube can be loaded");
            c.Gate.Set(unlock ? "Open Door" : wire != null ? "Shut, Cut Wire" : "Shut Door", noGate == null, noGate == null && unlock && ammo != null && (picked || order != null));
            Tip(c.Gate.Box, ref c.GateTip, noGate != null ? "Not now: " + noGate : unlock ? "Opens the outer door. It stays open until you shut it" : wire != null ? "The torpedo is still guided from this tube: shutting the door cuts its wire" : "Shuts the outer door");
            string next = ammo == null && h.Coming == null ? Next(h) : null, noLoad = next == null ? null : SubTubes.WhyNotLoad(h);
            // one place for two buttons: a dry tube is loaded, a wet one has its door to see to
            bool loads = h.Coming != null || next != null && h.Water == Water.Dry && h.Door == Door.Shut;
            c.Load.Show(loads);
            c.Gate.Show(!loads);
            c.Load.Set(h.Coming != null ? "Stop" : "Reload", h.Coming != null || noLoad == null, h.Coming == null && noLoad == null);
            Tip(c.Load.Box, ref c.LoadTip, h.Coming != null ? "Stop loading this tube" : noLoad != null ? "Not now: " + noLoad : next == null ? "" : "Loads " + Describe.Ammo(_unit, next) + ".\nFor another type select the tube and press Load beside the weapon");
        }

        private void Add(string ammo, int bore)
        {
            var l = new Line { Ammo = ammo, Bore = bore, Count = Ui.Text("", 12, Ui.Dim), Range = Ui.Text("", 12, Ui.Dim) };
            l.Load = new Button2("Load", () => LoadPicked(ammo, bore));
            TextBlock name = Ui.Text(Describe.Ammo(_unit, ammo), 13);
            name.Width = 170;
            name.TextTrimming = TextTrimming.CharacterEllipsis;
            var parts = new List<UIElement> { new Border { Width = 12, Height = 12, Background = Ui.AmmoColor(Index(ammo)), VerticalAlignment = VerticalAlignment.Center }, name, l.Load.Box };
            AmmunitionParameters a = _unit.getAmmunitionByName(ammo)?._ap;
            if (a != null && Settle.HasSpeeds(a))
            {
                l.Speed = new Button2("", () => { Settle.NextSpeed(_unit, a); Refresh(); });
                Ui.Tip(l.Speed.Box, "Running speed, and the range at that speed. Click for the next.\nAuto: the game chooses. Applies to every torpedo of this type the boat fires");
                parts.Add(l.Speed.Box);
            }
            if (a != null && Settle.HasDepth(a))
            {
                l.Depth = new Button2("", () => { Settle.NextDepth(_unit, ammo); Refresh(); });
                Ui.Tip(l.Depth.Box, "Depth at which it searches: shallow, above the layer, below it, or deep. Click for the next.\nAuto: the game chooses. Applies to submerged targets and shots at a position;\nagainst ships it runs at the depth the game sets");
                parts.Add(l.Depth.Box);
            }
            l.Seeker = a == null ? null : Settle.SeekerButton(_unit, a, "the boat", Refresh);
            if (l.Seeker != null) parts.Add(l.Seeker.Box);
            parts.Add(l.Count);
            parts.Add(l.Range);
            l.Root = new Border { Child = Ui.Row(parts.ToArray()), BorderBrush = Ui.Line, BorderThickness = new Thickness(0, 1, 0, 0), Padding = new Thickness(0, 2, 0, 1) };
            _lines.Add(l);
            _sections[bore].Children.Add(l.Root);
        }

        private void Draw(Line l)
        {
            List<Card> cards = _cards.Where(c => Bore(c.T) == l.Bore).ToList();
            List<Chamber> tubes = cards.Select(c => SubTubes.Of(c.T.C)).Where(h => h != null).ToList();
            int loaded = tubes.Count(h => SubTubes.Ammo(h) == l.Ammo), coming = tubes.Count(h => h.Coming == l.Ammo);
            int stored = cards.Where(c => Calibre.Fits(c.T.L, l.Ammo)).Select(c => c.T.L._vwp._associatedMagazine).Where(m => m != null).Distinct().Sum(m => SubTubes.Spare(m, l.Ammo));
            l.Root.Visibility = loaded + coming + stored > 0 ? Visibility.Visible : Visibility.Collapsed;
            l.Count.Text = loaded + " in tubes, " + stored + " in the magazine" + (coming > 0 ? ", " + coming + " being loaded" : "");
            bool can = stored > 0 && _picked.Where(t => Bore(t) == l.Bore).Select(t => SubTubes.Of(t.C)).Any(h => h != null && Takes(h, l.Ammo));
            l.Load.Set(null, can, can && _target == null);
            AmmunitionParameters a = _unit.getAmmunitionByName(l.Ammo)?._ap;
            bool wrong = _picked.Count > 0 && _picked.All(t => Bore(t) != l.Bore);
            Tip(l.Load.Box, ref l.LoadTip, wrong ? "A " + l.Bore + " mm weapon does not fit the selected tubes" : "Loads this weapon into the selected tubes that are dry" + (l.Bore > 0 ? ", " + l.Bore + " mm ones only" : "") + ". The weapon in them goes back to the magazine");
            Settle.Show(l.Seeker, _unit, a);
            if (l.Speed != null) l.Speed.Set(Settle.SpeedText(_unit, a), true, Settle.Speed(_unit, a) >= 0);
            if (l.Depth != null) l.Depth.Set(Settle.DepthText(_unit, l.Ammo), true, Settle.SearchDepth(_unit, l.Ammo) != AmmunitionParameters.SearchDepth.None);
            string text = wrong && _target == null ? "does not fit the selected tubes" : "";
            Brush color = Ui.Dim;
            if (_target != null && !Fire.Suits(_deck, l.Ammo, _target)) text = _target.IsPoint ? "needs a track" : "cannot engage";
            else if (_target != null) Describe.Range(_unit, l.Ammo, _target, out text, out color);
            l.Range.Text = text;
            l.Range.Foreground = color;
        }

        private void Draw(Ejector e)
        {
            WeaponSystemLauncher l = e.L;
            int left = l._containers.Sum(c => c._weapons.Count(r => r != null && !r.isLaunched())), stored = l._vwp._associatedMagazine == null ? 0 : l._vwp._associatedMagazine._ammunitionList.Sum(a => a._ap._magazineAmmoCount);
            bool ready = _decoys.CanDrop(l), asks = ready && _decoys.WantsNoise;
            int full = ready && left == 0 && stored > 0 ? 1 : DecoyPanel.Lit(left, e.Room, e.Rounds.Count);      // some take their round from the magazine as they fire
            for (int i = 0; i < e.Rounds.Count; i++) e.Rounds[i].Background = i < full ? Ui.Green : Ui.Empty;
            (string text, Brush color) s = l.Inoperable.Value ? ("Damaged", Ui.Red) : l._isOffline ? ("Switched off", Ui.Gray) : asks ? (Permission.Waiting, Ui.Amber) : ready ? ("Ready", Ui.Green)
                : left + stored == 0 ? ("Empty", Ui.Red) : l._executingEngageTask ? ("Launching", Ui.Amber) : (Reload.Text(l), Ui.Amber);
            e.State.Text = s.text + (left + stored == 0 ? "" : ", " + (left + stored) + " left");
            e.State.Foreground = s.color == Ui.Gray ? Ui.Dim : s.color;
            e.Lamp.Background = s.color;
            e.Go.Set(null, ready, asks);
        }
    }
}
