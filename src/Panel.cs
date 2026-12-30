using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Noesis;
using SeaPower;

namespace VlsCellMenu
{
    /// <summary>The contents of the VLS tab for one ship.</summary>
    internal sealed class VlsPanel : Page
    {
        public readonly Ship Ship;
        private readonly Grid _body;
        public override FrameworkElement Body { get { return _body; } }

        private Aim _target;
        private Order _editing;                 // the queue row whose cells the clicks change; null: a new selection
        private Aim _suitsFor;
        private Bank _bank;                     // the bank shown; null: all
        private float _size, _builtW, _builtH;
        private readonly Dictionary<Tube, string> _picked = new Dictionary<Tube, string>();      // tube -> its round (null: empty cell)
        private readonly Dictionary<Tube, TubeBox> _boxes = new Dictionary<Tube, TubeBox>();
        private readonly Dictionary<Cell, TubeBox> _strips = new Dictionary<Cell, TubeBox>();
        private readonly Dictionary<Cell, TubeBox> _deck = new Dictionary<Cell, TubeBox>();
        private readonly List<(Group group, Border box)> _marks = new List<(Group, Border)>();
        private readonly List<(Bank bank, Button2 button)> _bankButtons = new List<(Bank, Button2)>();
        private readonly Canvas _cells = new Canvas { VerticalAlignment = VerticalAlignment.Top, HorizontalAlignment = HorizontalAlignment.Left };
        private readonly ScrollViewer _scroll = new ScrollViewer { HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        private readonly List<AmmoCard> _cards = new List<AmmoCard>();
        private readonly Dictionary<string, bool> _suits = new Dictionary<string, bool>();
        private readonly List<OrderRow> _rows = new List<OrderRow>();

        private readonly TextBlock _targetText = Ui.Text("", 14, Ui.Console ? Ui.OnPanel : null), _selectedText = Ui.Text("", 13, Ui.Console ? Ui.OnPanel : null), _summary = Ui.Text("", 12, Ui.OnPanel), _queueTitle = Ui.Text("QUEUE", 12, Ui.OnPanel);
        private readonly Button2 _pick, _clearTarget, _open, _clear, _done, _openAll, _fireAll, _fire;
        private readonly Canvas _ship = new Canvas { HorizontalAlignment = HorizontalAlignment.Left };
        private readonly ThreatList _inbound, _contacts;
        private readonly ModeSwitch _mode;
        private readonly VlsAsks _asks;
        private readonly Toggle _sams;
        private float _deckWidth, _deckHeight, _zoom;
        private readonly ScrollViewer _ammoView, _queueView;
        private readonly StackPanel _queue = new StackPanel();
        private readonly WrapPanel _ammo = new WrapPanel();
        private float _next;

        private sealed class TubeBox { public Border Box; public TextBlock Text; public string Look, Tip; public List<Border> Pips; public bool Bare; }
        private sealed class AmmoCard { public string Ammo; public Border Box; public TextBlock Count, Range, Chosen; public Button2 Less, More; public Toggle Auto; public bool Seen; }
        private sealed class OrderRow { public Order O; public Border Line; public TextBlock Title, State; public Button2 Hatch, Fire, Target, Remove; }

        /// <param name="old">the panel this one replaces after a change of style</param>
        public VlsPanel(Ship ship, VlsPanel old = null)
        {
            Ship = ship;
            if (old != null)
            {
                _target = old._target;
                _editing = old._editing;
                _bank = old._bank;
                foreach (var p in old._picked) _picked[p.Key] = p.Value;
            }
            _pick = new Button2("Select Target", PickTarget);
            _fire = new Button2("FIRE", FireNow, Ui.Red, guarded: true);
            _clearTarget = new Button2("Clear", () => SetTarget(null));
            _open = new Button2("Open Hatches", OpenPicked);
            _clear = new Button2("Clear Selection", () => { _picked.Clear(); Refresh(); });
            _done = new Button2("Done, New Selection", () => Edit(null));
            _openAll = new Button2("Open All Hatches", () => { foreach (Order o in Mine()) Fire.SetHatches(o, true); });
            _fireAll = new Button2("Fire All", () => { foreach (Order o in Mine()) Fire.Shoot(o); if (_editing != null) Done(_editing); }, Ui.Red);
            _mode = new ModeSwitch("VLS DEFENSE MODE", "switch", "Hold", new[]
            {
                ("Automatic: the ship may fire its VLS at any target identified as hostile", "Fires at any hostile target"),
                ("Semi-Automatic: the ship asks before it fires its VLS at a hostile track in reach: weapons, aircraft, ships, submarines and land targets.\nIt asks once for each track, and then fires until the salvo is complete", "Asks to fire at hostile tracks"),
                ("Hold: the ship never fires its VLS by itself", "Fires only on your order")
            }, m => { Defense.Set(Ship, m); Refresh(); });
            Ui.Tip(_fire.Box, "Opens the hatches of the selected cells and launches as soon as they are open.\nCells without hatches launch straight away");
            Ui.Tip(_open.Box, "Gray when the selected cells have no hatches: those fire straight away");
            _scroll.Content = _cells;

            _sams = new Toggle("SAMs at Surface Targets", on => { Ship.SamsAtSurface = on; Defense.StopForbidden(Ship); });
            Ui.Tip(_sams.Root, "On: the ship may by itself fire surface-to-air missiles at ships and land targets,\nif the missile can attack them.\nOn Semi-Automatic it asks first. Your own orders are not affected");
            var top = new Grid();
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            top.Children.Add(Ui.Row(_pick.Box, _fire.Box, _targetText, _clearTarget.Box));
            Grid.SetColumn(_sams.Root, 1);
            top.Children.Add(_sams.Root);

            _ammoView = Frame.Scroll(_ammo);
            _queueView = Frame.Scroll(_queue);
            Fit(_ammoView, Size.Ammo, 118);
            Fit(_queueView, Size.Queue, 170);
            FrameworkElement deck = Overview(), cells = Ui.Console ? Ui.Display("CELLS", _scroll) : _scroll;
            var left = new Grid();
            left.Children.Add(Frame.Stack(
                (top, false),
                (deck, false),
                (Frame.Bar(Size.Ship, left, false, 1, () => _deckHeight, h => Refresh()), false),
                (cells, true),
                (Frame.Bar(Size.Ammo, left, false, -1, () => _ammoView.ActualHeight, h => Fit(_ammoView, Size.Ammo, 118)), false),
                (_ammoView, false),
                (Ui.Row(_selectedText, _open.Box, _clear.Box, _done.Box), false),
                (Ui.Row(_queueTitle, _openAll.Box, _fireAll.Box), false),
                (Frame.Bar(Size.Queue, left, false, -1, () => _queueView.ActualHeight, h => Fit(_queueView, Size.Queue, 170)), false),
                (Ui.Display("", _queueView, false), false)));
            _asks = new VlsAsks(Ship, Refresh);
            _inbound = new ThreatList("INBOUND AIR TARGETS", "Click to target.", AimAt);
            _contacts = new ThreatList("CONTACTS", "Click to target.", AimAt, "nearest first");
            Grid right = Frame.Stack(
                (_mode.Root, false),
                (_asks.Root, false),
                (Frame.Halves(_inbound.Root, _contacts.Root), true),
                (Salvos(), false));
            _body = Frame.Columns(left, right);
            foreach (string ammo in Types()) AddCard(ammo);
            Refresh();
        }

        /// <summary>As dragged by the player, else as high as its contents, up to a limit.</summary>
        private static void Fit(ScrollViewer v, Size size, float most)
        {
            float h = Settings.Get(size);
            v.Height = h > 0 ? h : float.NaN;
            v.MaxHeight = h > 0 ? float.PositiveInfinity : most;
        }

        /// <summary>How many the ship fires at one target by itself.</summary>
        private FrameworkElement Salvos()
        {
            Grid g = Frame.Steps(
                Salvo("AAW Salvo Size", "How many missiles the ship may have on their way to one target in the air, fired by itself.\nAnother salvo follows only if the first one misses.\nDefault: the salvo size of its tactical doctrine",
                    () => Ship.SamSalvo, n => Ship.SamSalvo = n),
                Salvo("ASuW Salvo Size", "How many missiles the ship may have on their way to one target at sea or on land, fired by itself on Automatic, or with your permission on Semi-Automatic.\nAnother salvo follows only if the target survives the first one.\nDefault: what the target is reckoned to take, four at most",
                    () => Ship.StrikeSalvo, n => Ship.StrikeSalvo = n),
                Frame.Percent("Cell Size", "Size of the cells in the cell window.\nThe bars between the parts of the panel can be dragged", Size.Cells));
            g.Margin = new Thickness(0, 6, 0, 0);
            return g;
        }

        private const int MaxSalvo = 16;

        /// <summary>A line of Frame.Steps for a salvo size; 0 is Default.</summary>
        public static (string, string, Func<string>, Func<int, bool>, Action<int>) Salvo(string name, string tip, Func<int> get, Action<int> set)
        {
            return (name, tip, () => get() == 0 ? "Default" : get().ToString(), d => get() + d >= 0 && get() + d <= MaxSalvo, d => set(get() + d));
        }

        public override void Close() { PickState.Cancel(); }

        public override void Tick()
        {
            float now = UnityEngine.Time.realtimeSinceStartup;
            if (now < _next) return;
            _next = now + 0.15f;
            Refresh();
        }

        // ---- drawing the ship ----

        /// <summary>The hull from above, bow to the right, with every cell. Drawn anew when the window gets wider or narrower.</summary>
        private void DrawShip()
        {
            float w = _scroll.ActualWidth > 80 ? _scroll.ActualWidth - 4 : 600;
            float h = Settings.Get(Size.Ship);
            if (h <= 0) h = Math.Max(96, Math.Min(210, w * 0.17f));
            if (_deck.Count > 0 && Math.Abs(w - _deckWidth) < 20 && Math.Abs(h - _deckHeight) < (Settings.Get(Size.Ship) > 0 ? 1 : 20)) return;
            _deckWidth = w;
            _deckHeight = h;
            _ship.Children.Clear();
            _deck.Clear();
            _marks.Clear();
            _ship.Width = w;
            _ship.Height = h;
            _ship.Children.Add(new Path
            {
                Data = Geometry.Parse("M4," + F(h * 0.12f) + " L" + F(w * 0.72f) + ",3 C" + F(w * 0.86f) + "," + F(h * 0.06f) + " " + F(w * 0.95f) + "," + F(h * 0.25f) + " " + F(w - 3) + "," + F(h / 2)
                    + " C" + F(w * 0.95f) + "," + F(h * 0.75f) + " " + F(w * 0.86f) + "," + F(h * 0.94f) + " " + F(w * 0.72f) + "," + F(h - 3) + " L4," + F(h * 0.88f) + " Z"),
                Stroke = Ui.Console ? Ui.Green : Ui.Line, StrokeThickness = 1.5f, Fill = Ui.Hull
            });
            View deck = Layout.OfShip(Ship.Plan, Ship.Hull, w, h);
            foreach (Group g in deck.Groups.Keys)
            {
                var f = deck.Groups[g];
                var frame = new Border { Width = f.w, Height = f.h, Background = Ui.Empty, BorderThickness = new Thickness(1) };
                Ui.Tip(frame, g.Name + ": " + g.Modules.Sum(m => m.Cells.Count) + " cells" + (Ship.Banks.Count > 1 ? "\nClick to show only these" : ""));
                Ui.OnClick(frame, () => ShowNext(g));
                At(_ship, frame, f.x, f.y);
                _marks.Add((g, frame));
                foreach (Block m in g.Modules)
                {
                    if (m.Ring) At(_ship, Plate(deck.Modules[m]), deck.Modules[m].x, deck.Modules[m].y);
                    foreach (Cell c in m.Cells)
                    {
                        var p = deck.Cells[c];
                        var box = new Border { Width = p.d, Height = p.d, IsHitTestVisible = false, CornerRadius = new CornerRadius(m.Round ? p.d / 2 : 0) };
                        At(_ship, box, p.x, p.y);
                        _deck[c] = new TubeBox { Box = box, Pips = m.Drum && p.d >= 16 ? Pips(_ship, c, p.x, p.y, p.d) : null };
                    }
                }
            }
            foreach (var v in deck.Vents) At(_ship, Duct(v.w, v.h), v.x, v.y);
        }

        /// <summary>A click on a frame shows its cells alone; the next click the next type in it, and at last everything again.</summary>
        private void ShowNext(Group g)
        {
            if (Ship.Banks.Count < 2) return;
            int i = _bank == null ? -1 : g.Banks.IndexOf(_bank);
            ShowBank(i + 1 < g.Banks.Count ? g.Banks[i + 1] : null);
        }

        public static void At(Canvas canvas, FrameworkElement e, float x, float y)
        {
            Canvas.SetLeft(e, x);
            Canvas.SetTop(e, y);
            canvas.Children.Add(e);
        }

        /// <summary>The lid of a round launcher.</summary>
        private static Border Plate((float x, float y, float w, float h) m)
        {
            return new Border { Width = m.w, Height = m.h, CornerRadius = new CornerRadius(m.w / 2), Background = Ui.Card, BorderBrush = Ui.Dim, BorderThickness = new Thickness(1), IsHitTestVisible = false };
        }

        private static Border Duct(float w, float h)
        {
            return new Border { Width = w, Height = h, Background = Ui.Line, CornerRadius = new CornerRadius(1), IsHitTestVisible = false };
        }

        /// <summary>The rounds of a revolving drum, around its hub.</summary>
        private static List<Border> Pips(Canvas canvas, Cell c, float x, float y, float d)
        {
            int n = Math.Min(c.Depth, 8);
            float size = d * 0.2f, r = d * 0.36f;
            var pips = new List<Border>();
            for (int i = 0; i < n; i++)
            {
                double a = 2 * Math.PI * i / n;
                var pip = new Border { Width = size, Height = size, CornerRadius = new CornerRadius(size / 2), IsHitTestVisible = false };
                Panel.SetZIndex(pip, 2);      // a chosen cell is raised to 1
                At(canvas, pip, x + d / 2 + r * (float)Math.Sin(a) - size / 2, y + d / 2 - r * (float)Math.Cos(a) - size / 2);
                pips.Add(pip);
            }
            return pips;
        }

        private static void Fill(TubeBox b, Cell c, Brush full)
        {
            int n = b.Pips.Count, lit = Math.Min(n, (int)Math.Ceiling(Ship.Left(c) * (double)n / Math.Max(1, c.Depth)));
            for (int i = 0; i < n; i++) b.Pips[i].Background = i < lit ? full : Ui.Line;
        }

        private void DrawOnShip(Cell c, TubeBox b, Dictionary<Tube, Order> orderOf)
        {
            Tube shown = c.Tubes.FirstOrDefault(t => t.Rounds().Any());
            string round = shown?.Rounds().First();
            bool chosen = c.Tubes.Any(Chosen), open = c.Tubes.Any(Hatches.IsOpen), queued = c.Tubes.Any(orderOf.ContainsKey), firing = c.Tubes.Any(t => orderOf.TryGetValue(t, out Order o) && o.Firing);
            bool dim = _bank != null && !_bank.Cells.Contains(c);
            string look = round + chosen + open + queued + firing + dim + (b.Pips != null ? Ship.Left(c) : 0);
            if (look == b.Look) return;
            bool was = b.Tip != null;
            b.Look = look;
            Brush color = round == null ? Ui.Gray : Ui.AmmoColor(Index(round));
            b.Box.Background = b.Pips != null ? Ui.Card : color;
            if (b.Pips != null) Fill(b, c, color);
            Brush edge = b.Pips != null ? Ui.Dim : null;
            b.Box.BorderBrush = chosen ? Ui.Bright : firing ? Ui.Red : queued ? Ui.Amber : open ? Ui.Green : edge;
            b.Box.BorderThickness = new Thickness(chosen ? 2 : firing || queued || open ? 1.5f : edge != null ? 1 : 0);
            b.Box.Opacity = round == null || dim ? 0.4f : 1f;
            // a chosen cell stands out: one pixel larger on each side
            if (chosen == was) return;
            b.Tip = chosen ? "" : null;
            float d = chosen ? 1 : -1;
            b.Box.Width += 2 * d;
            b.Box.Height += 2 * d;
            Canvas.SetLeft(b.Box, Canvas.GetLeft(b.Box) - d);
            Canvas.SetTop(b.Box, Canvas.GetTop(b.Box) - d);
            Panel.SetZIndex(b.Box, chosen ? 1 : 0);
        }

        private FrameworkElement Overview()
        {
            var stack = new StackPanel();
            stack.Children.Add(_summary);
            var view = new ScrollViewer { Content = _ship, HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled, Margin = new Thickness(0, 4, 0, 4) };
            stack.Children.Add(Ui.Display("", view, false));
            if (Ship.Banks.Count > 1)
            {
                var row = Ui.Row();
                void Add(Bank b, string text)
                {
                    var button = new Button2(text, () => ShowBank(b));
                    button.Box.Margin = new Thickness(0, 1, 6, 1);
                    row.Children.Add(button.Box);
                    _bankButtons.Add((b, button));
                }
                Add(null, "All VLS");
                foreach (Bank b in Ship.Banks) Add(b, b.Name + "  " + b.Cells.Count);
                stack.Children.Add(row);
            }
            return stack;
        }

        private void ShowBank(Bank b)
        {
            _bank = b;
            _size = 0;
            Refresh();
        }

        private static string F(float v) { return v.ToString("0.##", CultureInfo.InvariantCulture); }

        /// <summary>Draw the cells anew when the bank or the room for them has changed.</summary>
        private void Arrange()
        {
            float w = _scroll.ActualWidth > 80 ? _scroll.ActualWidth - 20 : 600, h = _scroll.ActualHeight > 60 ? _scroll.ActualHeight : 300;
            float zoom = Settings.Get(Size.Cells) / 100;
            if (_size > 0 && Math.Abs(w - _builtW) < 5 && Math.Abs(h - _builtH) < 25 && zoom == _zoom) return;
            _zoom = zoom;
            _builtW = w;
            _builtH = h;
            _size = 1;
            View v = Layout.OfCells(Ship.Plan, _bank, w, h, Ship.Hull, zoom);
            _cells.Width = v.Width;
            _cells.Height = v.Height;
            _cells.Children.Clear();
            _boxes.Clear();
            _strips.Clear();
            foreach (var g in v.Groups)
            {
                Bank only = _bank;
                string text = (only != null ? only.Name : g.Key.Name).ToUpperInvariant() + "  " + g.Key.Modules.Sum(m => m.Cells.Count(c => only == null || only.Cells.Contains(c))) + " cells";
                var title = Ui.Text(text, 12, Ui.Dim);
                title.Width = g.Value.w + 14;
                title.Height = Layout.Header - 2;
                title.Margin = new Thickness(0);
                title.TextTrimming = TextTrimming.CharacterEllipsis;
                Ui.Tip(title, text);
                At(_cells, title, g.Value.x, g.Value.y);
            }
            foreach (var d in v.Vents) At(_cells, Duct(d.w, d.h), d.x, d.y);
            foreach (var m in v.Modules)
            {
                if (m.Key.Ring) At(_cells, Plate(m.Value), m.Value.x, m.Value.y);
                foreach (Cell c in m.Key.Cells) if (_bank == null || _bank.Cells.Contains(c)) DrawCell(m.Key, c, v.Cells[c], v.Size);
            }
        }

        /// <summary>One cell. The bar under it, or at its lower rim on a round launcher, says whether its hatch is open.</summary>
        private void DrawCell(Block m, Cell c, (float x, float y, float d) at, float size)
        {
            float x = at.x, y = at.y, d = at.d, strip = Layout.Strip(size);
            if (!m.Ring) AddStrip(_cells, c, x, y + d, d, strip);
            if (c.Tubes.Count == 1)
            {
                TubeBox b = Place(_cells, c.Tubes[0], x, y, d, true, m.Round);
                if (m.Drum) b.Pips = Pips(_cells, c, x, y, d);
            }
            else
            {
                int n = c.Tubes.Count, side = (int)Math.Ceiling(Math.Sqrt(n));
                if (m.Round)
                {
                    // tubes within a round cell
                    var lid = new Border { Width = d, Height = d, CornerRadius = new CornerRadius(d / 2), Background = Ui.Card, BorderBrush = Ui.Dim, BorderThickness = new Thickness(1) };
                    Ui.OnClick(lid, () => ToggleCell(c));
                    At(_cells, lid, x, y);
                    double sin = Math.Sin(Math.PI / n);
                    float part = d * 0.92f * (float)(sin / (1 + sin)), r = (d * 0.94f - part) / 2;
                    int i = 0;
                    foreach (Tube t in c.Tubes.OrderBy(t => t.Number))
                    {
                        double a = 2 * Math.PI * (i++ - (n == 4 ? 0.5 : 0)) / n;
                        Place(_cells, t, x + d / 2 + r * (float)Math.Sin(a) - part / 2, y + d / 2 - r * (float)Math.Cos(a) - part / 2, part, false, true);
                    }
                }
                else
                {
                    float part = d / side;
                    foreach (Tube t in c.Tubes) Place(_cells, t, x + t.Col * part, y + t.Row * part, part - 1, false, false);
                }
                var name = Ui.Text(c.Label, size >= 40 ? 11 : 9, Ui.Bright);
                name.Margin = new Thickness(0);
                name.HorizontalAlignment = HorizontalAlignment.Center;
                float bw = d * 0.52f, bh = size >= 40 ? 15 : 12;
                var badge = new Border { Width = bw, Height = bh, Background = Ui.Dark, CornerRadius = new CornerRadius(2), Child = name, IsHitTestVisible = false };
                Panel.SetZIndex(badge, 5);
                At(_cells, badge, x + (d - 1 - bw) / 2, y + (d - 1 - bh) / 2);
            }
            if (m.Ring)
            {
                AddStrip(_cells, c, x + d * 0.25f, y + d * 0.76f, d * 0.5f, Math.Max(4, d * 0.13f));
                _strips[c].Bare = true;
            }
        }

        private void AddStrip(Canvas canvas, Cell c, float x, float y, float width, float height)
        {
            var text = Ui.Text("", Math.Max(4, height - 3));
            text.HorizontalAlignment = HorizontalAlignment.Center;
            text.Margin = new Thickness(0);
            var box = new Border { Width = width, Height = height, Child = text };
            Ui.OnClick(box, () => ToggleCell(c));
            Panel.SetZIndex(box, 4);
            At(canvas, box, x, y);
            _strips[c] = new TubeBox { Box = box, Text = text };
        }

        private TubeBox Place(Canvas canvas, Tube t, float x, float y, float size, bool whole, bool round)
        {
            // in a quad pack a small number in the outer corner; the cell's own name sits in the middle
            var text = Ui.Text(whole ? t.Cell.Label : t.Number.ToString(), whole ? (size >= 36 ? 12 : size >= 28 ? 10 : 9) : size >= 19 ? 9 : 8, Ui.Bright);
            text.HorizontalAlignment = whole || round ? HorizontalAlignment.Center : t.Col == 0 ? HorizontalAlignment.Left : HorizontalAlignment.Right;
            text.VerticalAlignment = whole || round ? VerticalAlignment.Center : t.Row == 0 ? VerticalAlignment.Top : VerticalAlignment.Bottom;
            text.Margin = whole || round ? new Thickness(0) : new Thickness(2, 0, 2, 0);
            text.TextAlignment = TextAlignment.Center;
            text.IsHitTestVisible = false;
            var box = new Border { Width = size, Height = size, Child = text, CornerRadius = new CornerRadius(round ? size / 2 : 0) };
            Ui.OnClick(box, () => Toggle(t));
            At(canvas, box, x, y);
            return _boxes[t] = new TubeBox { Box = box, Text = text };
        }

        // ---- choosing ----

        private IEnumerable<string> Types()
        {
            return Ship.Launchers.Where(l => l._vwp._associatedMagazine != null).SelectMany(l => l._vwp._associatedMagazine._ammunitionList).Select(a => a._ap._ammunitionFileName)
                .Concat(Ship.Tubes.SelectMany(t => t.Rounds())).Distinct();
        }

        /// <summary>The round a click on this tube would take; null when it is empty or all its rounds are in the queue.</summary>
        private static string Free(Tube t)
        {
            foreach (string r in t.Rounds()) if (t.Count(r) > Fire.Reserved(t, r)) return r;
            return null;
        }

        /// <summary>The target the clicks are for: that of the selected queue row, or of the next order.</summary>
        private Aim Target { get { return _editing != null ? _editing.Target : _target; } }

        private Shot Edited(Tube t) { return _editing?.Pending.FirstOrDefault(s => s.T == t); }
        private bool Chosen(Tube t) { return _editing != null ? Edited(t) != null : _picked.ContainsKey(t); }

        private bool Selectable(Tube t)
        {
            if (t.L.Inoperable.Value || _editing != null && _editing.Firing) return false;
            string r = Free(t);
            // without a target every hatch can be tried by hand, empty cells too
            return Target == null ? r != null || !t.Rounds().Any() : r != null && Suits(r);
        }

        private bool Suits(string ammo)
        {
            Aim target = Target;
            if (target == null || target.Gone) return true;
            if (target != _suitsFor) { _suits.Clear(); _suitsFor = target; }
            if (!_suits.TryGetValue(ammo, out bool ok)) _suits[ammo] = ok = Fire.Suits(Ship, ammo, target);
            return ok;
        }

        private void Toggle(Tube t)
        {
            Flip(t);
            Refresh();
            OpenForTarget();
        }

        private void Flip(Tube t)
        {
            if (_editing != null)
            {
                Shot s = Edited(t);
                if (s != null) Fire.DropCell(_editing, s);
                else if (Selectable(t)) Fire.AddCell(_editing, t, Free(t));
                else SelectOrderOf(t);
            }
            else if (!_picked.Remove(t))
            {
                if (Selectable(t)) _picked[t] = Free(t);
                else SelectOrderOf(t);
            }
        }

        /// <summary>A cell whose rounds are all in the queue: go to its row.</summary>
        private void SelectOrderOf(Tube t)
        {
            Order o = Mine().FirstOrDefault(q => q != _editing && q.Pending.Any(s => s.T == t));
            if (o != null) Edit(o);
        }

        /// <summary>The strip under a cell takes or drops everything in it.</summary>
        private void ToggleCell(Cell c)
        {
            List<Tube> tubes = c.Tubes.Where(Chosen).ToList();
            if (tubes.Count == 0) tubes = c.Tubes.Where(Selectable).ToList();
            foreach (Tube t in tubes) Flip(t);
            Refresh();
            OpenForTarget();
        }

        private void Edit(Order o)
        {
            Order last = _editing;
            _editing = o;
            _picked.Clear();
            if (last != null && last != o && last.Shots.Count == 0) Fire.Remove(last);
            Refresh();
        }

        private void More(string ammo)
        {
            Tube t = Ship.Tubes.FirstOrDefault(q => !Chosen(q) && Selectable(q) && Free(q) == ammo);
            if (t != null) Toggle(t);
        }

        private void Less(string ammo)
        {
            Tube t = Ship.Tubes.LastOrDefault(q => _editing != null ? Edited(q)?.Ammo == ammo : _picked.TryGetValue(q, out string a) && a == ammo);
            if (t != null) Toggle(t);
        }

        private void PickTarget()
        {
            if (PickState.Current != null) PickState.Cancel();
            else
            {
                // a selected row without a target gets this one; otherwise it is the start of the next order
                Order o = _editing;
                if (o != null && (o.Target == null || o.Target.Gone)) PickState.Start(Ship.Unit, t => Aimed(o, t));
                else { if (o != null) Edit(null); PickState.Start(Ship.Unit, SetTarget); }
            }
            Refresh();
        }

        /// <summary>A click on an inbound missile does the same as Select Target on the map.</summary>
        private void AimAt(ObjectBase unit)
        {
            PickState.Cancel();
            Order o = _editing;
            if (o != null && !o.Firing && (o.Target == null || o.Target.Gone)) { Aimed(o, new Aim(unit)); return; }
            // a second click on the track takes the selection back, unless its cells are already on their way
            bool again = o != null ? o.Target.Unit == unit && o.Pending.Any() && !o.Firing && !o.Armed : _target != null && _target.Unit == unit;
            if (o != null) Edit(null);
            SetTarget(again ? null : new Aim(unit));
        }

        /// <summary>The button at the top: the selected row, or else the cells just selected. Once given, the order goes on by itself and everything is clear for the next target.</summary>
        private void FireNow()
        {
            Order o = _editing;
            if (o == null)
            {
                if (_target == null) return;
                o = Fire.Add(Ship, _target, _picked, true);
                if (o == null) return;
            }
            if (o.Firing || o.Armed) { Volley.Decline(o); Fire.Hold(o); Refresh(); return; }
            Fire.ShootWhenOpen(o);
            PickState.Cancel();
            _target = null;
            Edit(null);
        }

        /// <summary>Fired from the queue: its row need not stay selected.</summary>
        private void Done(Order o)
        {
            if (o.Firing && _editing == o) Edit(null);
        }

        private void SetTarget(Aim target)
        {
            _target = target;
            Refresh();              // drops the cells that cannot engage it
            OpenForTarget();
        }

        private void Aimed(Order o, Aim target)
        {
            if (o.Firing) return;
            o.Target = target;
            o.Note = "";
            Refresh();
        }

        /// <summary>With a target the cells go into the queue. Without one their hatches just open, or shut again.</summary>
        private void OpenPicked()
        {
            if (_target != null) { OpenForTarget(); return; }
            Fire.OpenByHand(_picked.Keys.ToList(), !AllByHand);
            Refresh();
        }

        private bool AllByHand { get { var lids = _picked.Keys.Where(t => t.HasHatch).ToList(); return lids.Count > 0 && lids.All(Fire.IsByHand); } }

        /// <summary>Cells and a target: into the queue with them, and their hatches open at once. The row stays selected, so more cells can be added.</summary>
        private void OpenForTarget()
        {
            if (_editing != null || _target == null || _target.Gone || _picked.Count == 0) return;
            Order o = Fire.Add(Ship, _target, _picked, true);
            if (o != null) Edit(o);
        }

        private IEnumerable<Order> Mine() { return Fire.Queue.Where(o => o.Ship == Ship).ToList(); }

        // ---- refreshing ----

        private void Refresh()
        {
            if (Ship.Unit == null) return;
            foreach (Magazine m in Ship.Magazines) m.Sync();
            Ship.Seat();
            if (_target != null && _target.Gone) _target = null;
            if (_editing != null && !Fire.Queue.Contains(_editing)) _editing = null;
            Arrange();
            DrawShip();
            foreach (Tube t in _picked.Keys.Where(t => !Selectable(t) || Free(t) != _picked[t]).ToList()) _picked.Remove(t);

            foreach (string ammo in Types().ToList()) if (_cards.All(c => c.Ammo != ammo)) AddCard(ammo);
            var orderOf = new Dictionary<Tube, Order>();
            foreach (Order o in Mine()) foreach (Shot s in o.Pending) orderOf[s.T] = o;
            foreach (var kv in _boxes) Draw(kv.Key, kv.Value, orderOf.TryGetValue(kv.Key, out Order o) ? o : null);
            foreach (var kv in _strips) Draw(kv.Key, kv.Value);
            foreach (var kv in _deck) DrawOnShip(kv.Key, kv.Value, orderOf);
            _mode.Show(Ship.Mode, Ship.Unit._weaponStatus == ObjectBase.WeaponStatus.Hold);
            _sams.Show(Ship.SamsAtSurface);
            Aim aim = Target;
            Func<ObjectBase, bool> chosen = u => aim != null && aim.Unit == u;
            Func<ObjectBase, string> fired = u => Fire.FiredAt(u) == 0 ? "" : Fire.FiredAt(u) + " fired";
            _asks.Draw();
            _inbound.Draw(Inbound.For(Ship.Unit), chosen, u => Ship.IsAsking(u) ? "waits for you" : fired(u));
            _contacts.Draw(Inbound.Contacts(Ship.Unit), chosen, u => Ship.IsAsking(u) ? "waits for you" : fired(u));
            foreach (var m in _marks)
            {
                bool on = _bank != null && m.group.Banks.Contains(_bank);
                m.box.Opacity = _bank == null || on ? 1f : 0.6f;
                m.box.BorderBrush = on ? Ui.White : Ui.Line;
            }
            foreach (var b in _bankButtons) b.button.Set(null, true, b.bank == _bank);

            int loaded = Ship.Tubes.Count(t => t.Rounds().Any());
            _summary.Text = Ship.Launchers.Count + " launchers, " + Ship.Cells.Count + " cells, " + loaded + " of " + Ship.Tubes.Count + " tubes loaded" + (Ship.Tubes.Any(t => t.HasHatch) ? ", " + Ship.Cells.Count(c => c.Tubes.Any(Hatches.IsOpen)) + " hatches open" : "") + Waits() + ".  Bow to the right.";

            bool picking = PickState.Current != null;
            Aim target = Target;
            bool forRow = _editing != null && (_editing.Target == null || _editing.Target.Gone);
            _pick.Set(picking ? "Cancel" : forRow ? "Select Target for #" + _editing.No : "Select Target", true, picking);
            _targetText.Text = picking ? "Right-click a track, or a position on the map"
                : (_editing != null ? "#" + _editing.No + ": " : "") + (target == null ? "No target: cells can still be opened by hand" : target.Gone ? "Target destroyed" : Describe.Track(Ship.Unit, target));
            bool friendly = target != null && !picking && _targetText.Text.Contains("FRIENDLY");
            _targetText.Foreground = friendly ? Ui.Red : Ui.Console ? Ui.OnPanel : Ui.White;
            bool ready = _editing != null ? _editing.HasRounds && target != null && !target.Gone : target != null && _picked.Values.Any(a => a != null);
            bool busy = _editing != null && (_editing.Firing || _editing.Armed);
            _fire.Show(ready || busy);
            _fire.Set(busy ? "HOLD FIRE" : "FIRE", true, !busy);
            _clearTarget.Show(_editing == null && _target != null && !picking);
            foreach (AmmoCard c in _cards) Draw(c);

            int n = _picked.Count;
            _selectedText.Text = _editing != null ? (_editing.Firing ? "#" + _editing.No + " is firing" : "Editing #" + _editing.No + ": click cells to add or remove them")
                : n == 0 ? (_target == null ? "Select cells" : "Select cells to fire at this target") : n + (n == 1 ? " cell selected" : " cells selected");
            _open.Show(_editing == null);
            _clear.Show(_editing == null);
            _done.Show(_editing != null);
            bool shut = _target == null && AllByHand;
            bool lids = _picked.Keys.Any(t => t.HasHatch);
            _open.Set(shut ? "Close Hatches" : "Open Hatches", lids, lids && !shut);
            _clear.Set(null, n > 0, false);
            DrawQueue();
        }

        /// <summary>Seconds until this cell can fire again; 0 or less: it can, or nobody knows.</summary>
        private static double Wait(Tube t) { return t.L._vwp._perContainerReload ? Reload.Left(t.C) : t.Rounds().Any() ? -1 : Reload.Left(t.L); }

        private string Waits()
        {
            List<double> all = Ship.Cells.Select(c => Wait(c.Tubes[0])).Where(s => s > 0).ToList();
            return all.Count == 0 ? "" : ", " + all.Count + (all.Count == 1 ? " cell" : " cells") + " reloading, next in " + Reload.Clock(all.Min());
        }

        private void Draw(Cell c, TubeBox b)
        {
            bool moving = c.Tubes.Any(Hatches.IsMoving), open = c.Tubes.Any(Hatches.IsOpen);
            bool none = !c.Tubes.Any(t => t.HasHatch);
            string look = none ? "NO HATCH" : moving ? "MOVING" : open ? "OPEN" : "CLOSED";
            if (look == b.Look) return;
            b.Look = look;
            b.Box.Background = moving ? Ui.Amber : open ? Ui.Green : Ui.Empty;
            b.Text.Text = b.Bare || none && b.Box.Width < 54 ? "" : b.Box.Width >= 36 ? look : b.Box.Width >= 32 ? (moving ? "MOVE" : open ? "OPEN" : "SHUT") : "";
            b.Text.Foreground = moving || open ? Ui.Dark : Ui.Dim;
            if (none) b.Box.Opacity = 0.5f;
            Ui.Tip(b.Box, none ? "No hatch: fires straight away" + (c.Tubes.Count > 1 ? "\nClick to select the whole cell" : "") : "Hatch " + (moving ? "moving" : open ? "open" : "closed") + (c.Tubes.Count > 1 ? "\nClick to select the whole cell" : ""));
        }

        private void Draw(Tube t, TubeBox b, Order order)
        {
            string round = t.Rounds().FirstOrDefault();
            int count = t.Rounds().Count();
            bool picked = Chosen(t), open = Hatches.IsOpen(t), moving = Hatches.IsMoving(t), damaged = t.L.Inoperable.Value;
            bool suits = round != null && t.Rounds().Any(Suits);
            int left = b.Pips != null ? Ship.Left(t.Cell) : count;
            double seconds = Wait(t);
            string wait = seconds > 0 ? Reload.Clock(seconds) : "";
            string look = wait + round + "|" + left + picked + open + moving + damaged + suits + order?.No + order?.Firing;
            if (look == b.Look) return;
            b.Look = look;

            Brush color = round == null ? Ui.Empty : suits ? Ui.AmmoColor(Index(round)) : Ui.Gray;
            b.Box.Background = b.Pips != null ? Ui.Card : color;
            if (b.Pips != null) Fill(b, t.Cell, round == null ? Ui.Gray : color);
            b.Box.Opacity = round != null && !suits && order == null ? 0.45f : 1f;
            // selecting changes the outline only; the strip below tells the hatch
            b.Box.BorderBrush = damaged ? Ui.Red : picked ? Ui.Bright : order != null ? (order.Firing ? Ui.Red : Ui.Amber) : Ui.Line;
            b.Box.BorderThickness = new Thickness(picked ? 3 : damaged || order != null ? 2 : 1);
            if (t.Cell.Tubes.Count == 1) b.Text.Text = t.Cell.Label + (order != null ? "\n#" + order.No : wait != "" ? "\n" + wait : left > 1 ? "\n×" + left : "");

            string tip = "Cell " + t.Cell.Label + (t.Cell.Tubes.Count > 1 ? ", tube " + t.Number : "") + "\n"
                + (round == null ? "Empty" : string.Join(", ", t.Rounds().GroupBy(r => r).Select(g => (g.Count() > 1 ? g.Count() + " × " : "") + NameOf(g.Key))))
                + (b.Pips != null ? "\nRevolving drum: " + left + " of " + t.Cell.Depth + " left" : "")
                + (!t.HasHatch ? "\nNo hatch" : "\nHatch " + (moving ? "moving" : open ? "open" : "closed"))
                + (order != null ? "\nIn queue, #" + order.No : "") + (damaged ? "\nLauncher damaged" : "") + (round != null && !suits ? "\nCannot engage this target" : "");
            if (tip != b.Tip) { b.Tip = tip; Ui.Tip(b.Box, tip); }
        }

        private int Index(string ammo) { return _cards.FindIndex(c => c.Ammo == ammo); }

        private string NameOf(string ammo)
        {
            return Describe.Ammo(Ship.Unit, ammo);
        }

        private void AddCard(string ammo)
        {
            var c = new AmmoCard { Ammo = ammo, Count = Ui.Text("", 12), Range = Ui.Text("", 12, Ui.Dim), Chosen = Ui.Text("0", 13) };
            c.Less = new Button2("−", () => Less(ammo));
            c.More = new Button2("+", () => More(ammo));
            var swatch = new Border { Width = 12, Height = 12, Background = Ui.AmmoColor(_cards.Count), VerticalAlignment = VerticalAlignment.Center };
            c.Auto = new Toggle("Auto", on => { if (on) Ship.Barred.Remove(ammo); else Ship.Barred.Add(ammo); Defense.StopForbidden(Ship); });
            Ui.Tip(c.Auto.Root, "On: the ship may fire this missile from its VLS by itself, as Defense Mode allows.\nOff: only you can fire it");
            c.Auto.Root.Margin = new Thickness(6, 0, 4, 0);
            c.Box = new Border { Background = Ui.Card, Margin = new Thickness(0, 2, 6, 2), Padding = new Thickness(8, 2, 4, 2),
                Child = Ui.Row(swatch, Ui.Text(NameOf(ammo), 13), c.Count, c.Range, c.Less.Box, c.Chosen, c.More.Box, c.Auto.Root) };
            _cards.Add(c);
            _ammo.Children.Add(c.Box);
        }

        private void Draw(AmmoCard c)
        {
            int n = Ship.Tubes.Sum(t => t.Count(c.Ammo)), chosen = _editing != null ? _editing.Pending.Count(s => s.Ammo == c.Ammo) : _picked.Values.Count(a => a == c.Ammo);
            bool suits = Suits(c.Ammo);
            Aim target = Target != null && !Target.Gone ? Target : null;
            // types the magazine could hold but never has are left out
            c.Seen |= n > 0;
            c.Box.Visibility = c.Seen ? Visibility.Visible : Visibility.Collapsed;
            c.Count.Text = "× " + n;
            c.Auto.Show(!Ship.Barred.Contains(c.Ammo));
            c.Chosen.Text = chosen.ToString();
            c.Box.Opacity = n == 0 || !suits ? 0.45f : 1f;
            c.Less.Set(null, chosen > 0, false);
            c.More.Set(null, suits && Ship.Tubes.Any(t => !Chosen(t) && Selectable(t) && Free(t) == c.Ammo), false);
            string text = "";
            Brush color = Ui.Dim;
            if (target != null && !suits) text = target.IsPoint ? "needs a track" : "cannot engage";
            else if (target != null) Describe.Range(Ship.Unit, c.Ammo, target, out text, out color);
            c.Range.Text = text;
            c.Range.Foreground = color;
        }

        // ---- the queue ----

        private void DrawQueue()
        {
            var orders = Mine().ToList();
            if (!orders.SequenceEqual(_rows.Select(r => r.O)))
            {
                _queue.Children.Clear();
                _rows.Clear();
                foreach (Order o in orders) { OrderRow r = MakeRow(o); _rows.Add(r); _queue.Children.Add(r.Line); }
            }
            _queueTitle.Text = orders.Count == 0 ? "QUEUE  empty" : "QUEUE  " + orders.Count;
            _openAll.Show(orders.Count > 1);
            _fireAll.Show(orders.Count > 1);
            _openAll.Set(null, orders.Any(o => !o.HatchesWanted && o.HasHatches), false);
            _fireAll.Set(null, orders.Any(o => o.CanFire), orders.Any(o => o.CanFire));
            foreach (OrderRow r in _rows) Draw(r);
        }

        private OrderRow MakeRow(Order o)
        {
            var r = new OrderRow { O = o, Title = Ui.Text("", 13), State = Ui.Text("", 12, Ui.Dim) };
            r.Target = new Button2("Set Target", () => ChangeTarget(o));
            r.Hatch = new Button2("Open Hatches", () => Fire.SetHatches(o, !o.HatchesWanted));
            r.Fire = new Button2("Fire", () => { if (o.Firing || o.Armed) { Volley.Decline(o); Fire.Hold(o); } else { Fire.Shoot(o); Done(o); } }, Ui.Red);
            r.Remove = new Button2("Remove", () => { Volley.Decline(o); Fire.Remove(o); });
            r.Line = new Border { Background = Ui.Card, Margin = new Thickness(0, 2, 0, 2), Padding = new Thickness(8, 3, 4, 3), Child = Ui.Row(r.Title, r.State, r.Target.Box, r.Hatch.Box, r.Fire.Box, r.Remove.Box) };
            Ui.OnClick(r.Line, () => Edit(_editing == o ? null : o));
            Ui.Tip(r.Title, "Click to add or remove cells");
            return r;
        }

        private void ChangeTarget(Order o)
        {
            PickState.Start(Ship.Unit, t => Aimed(o, t));
            Refresh();
        }

        private void Draw(OrderRow r)
        {
            Order o = r.O;
            var rounds = o.Shots.Where(s => s.Ammo != null).GroupBy(s => s.Ammo).Select(g => g.Count() + " × " + NameOf(g.Key)).ToList();
            r.Title.Text = "#" + o.No + (o.Auto ? "  AUTO  " : "  ") + (o.Target == null ? "No target" : o.Target.Gone ? "Target destroyed" : Describe.Track(Ship.Unit, o.Target)) + "   "
                + (o.Shots.Count == 0 ? "no cells" : rounds.Count == 0 ? o.Shots.Count + " empty cells" : string.Join(", ", rounds));

            r.Line.BorderThickness = new Thickness(1);
            r.Line.BorderBrush = o == _editing ? Ui.Teal : Ui.Card;
            r.Line.Background = o == _editing ? Ui.Selected : Ui.Card;

            bool pending = o.Pending.Any(), moving = o.Pending.Any(s => Hatches.IsMoving(s.T));
            int left = o.LaunchedCount, bad = o.FailedCount;
            string state; Brush color = Ui.Dim;
            if (o.Firing)
            {
                state = "Firing " + left + "/" + o.Shots.Count + Reason(o.Pending);
                color = Ui.Amber;
            }
            else if (o.Shots.Count == 0) state = "Click cells to add them";
            else if (!pending) { state = left + " launched" + (bad > 0 ? ", " + bad + " not" + Reason(o.Shots.Where(s => s.State == ShotState.Failed)) : ""); color = bad > 0 ? Ui.Amber : Ui.Green; }
            else if (o.Armed) { state = "Fires when the hatches are open"; color = Ui.Amber; }
            else if (moving) { state = "Hatches moving"; color = Ui.Amber; }
            else if (!o.HasHatches) { state = o.CanFire ? "Ready to fire" : o.Target == null ? "Waiting for a target" : ""; color = o.CanFire ? Ui.Green : Ui.Dim; }
            else if (o.HatchesOpen) { state = o.CanFire ? "Hatches open, ready to fire" : "Hatches open"; color = Ui.Green; }
            else state = "Hatches closed";
            if (o.Note != "") state = o.Note + ". " + state;
            r.State.Text = state;
            r.State.Foreground = color;

            r.Target.Show(!o.Firing && (o.HasRounds || o.Shots.Count == 0));
            r.Target.Set(o.Target == null ? "Set Target" : "Change Target", true, false);
            r.Hatch.Show(!o.Firing && pending);
            r.Hatch.Set(o.HasHatches && o.HatchesWanted ? "Close Hatches" : "Open Hatches", o.HasHatches, o.HasHatches && !o.HatchesWanted);
            r.Fire.Show(o.HasRounds);
            r.Fire.Set(o.Firing || o.Armed ? "Hold Fire" : "Fire", o.Firing || o.Armed || o.CanFire, o.CanFire);
        }

        public static string Reason(IEnumerable<Shot> shots)
        {
            string note = shots.Select(s => s.Note).FirstOrDefault(n => !string.IsNullOrEmpty(n));
            return note == null ? "" : ": " + note;
        }
    }
}
