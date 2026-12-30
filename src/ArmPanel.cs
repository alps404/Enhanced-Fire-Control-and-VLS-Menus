using System;
using System.Collections.Generic;
using System.Linq;
using Noesis;
using SeaPower;

namespace VlsCellMenu
{
    /// <summary>The menu for launchers with rails on an arm: what is on the rails and below deck, loading and unloading, and firing.</summary>
    internal sealed class ArmPanel : Page
    {
        private readonly Ship _deck;
        private readonly ObjectBase _unit;
        private readonly Grid _body;
        private Aim _target;
        private readonly List<Card> _cards = new List<Card>();
        private readonly List<string> _types = new List<string>();      // their place gives the colour
        private readonly Button2 _pick, _clear;
        private readonly TextBlock _targetText = Ui.Text("", 14, Ui.OnPanel);
        private readonly ModeSwitch _all;
        private readonly ThreatList _inbound, _contacts;
        private readonly VlsAsks _asks;
        private readonly CeaseButton _cease;
        private float _next;

        public override FrameworkElement Body { get { return _body; } }

        private sealed class Card
        {
            public Arm A;
            public DeckPanel.Group G;
            public Border Box, Lamp;
            public TextBlock State;
            public Permission Ask;
            public Button2 Unload, Fire, Raise;
            public Three Mode;
            public StackPanel List;
            public readonly List<Line> Lines = new List<Line>();
            public ObjectBase Waiting;
        }

        private sealed class Line { public string Ammo; public Border Root; public TextBlock Count, Range; public Button2 Load; }

        public static bool Has(Ship deck) { return deck.Launchers.Any(Rails.IsArm); }

        public ArmPanel(Ship deck)
        {
            _deck = deck;
            _unit = deck.Unit;
            _pick = new Button2("Select Target", () => { if (PickState.Current != null) PickState.Cancel(); else PickState.Start(_unit, Aimed); Refresh(); });
            _clear = new Button2("Clear", () => Aimed(null));
            _all = new ModeSwitch("ARM LAUNCHERS", "arm", "Manual", new[]
            {
                ("Automatic: the ship loads, unloads and fires by itself.\nWhat you load stays on the rails until the ship needs something else", "Loads and fires by itself"),
                ("Semi-Automatic: the ship chooses a round, loads it and trains the rails on its target, but fires only when you permit it.\nShips and land targets it asks about first, and loads for them once you agree.\nIt asks once for each track; your answer holds for all arm launchers", "Loads and aims, asks to fire"),
                ("Manual: the ship does nothing by itself, not even reload after a shot", "Loads and fires on your order")
            }, m => { foreach (Card c in _cards) Rails.Set(c.A, m); Refresh(); });
            void Aim(ObjectBase u) { PickState.Cancel(); Aimed(_target != null && _target.Unit == u ? null : new Aim(u)); }
            _inbound = new ThreatList("INBOUND AIR TARGETS", "Click to target.", Aim);
            _contacts = new ThreatList("CONTACTS", "Click to target.", Aim, "nearest first");

            _cease = new CeaseButton(_unit, Kind.Arms, Refresh);
            var cards = new WrapPanel();
            foreach (DeckPanel.Group g in DeckPanel.Groups(deck).Where(g => g.Look == Look.Rails))
            {
                Arm a = Rails.Of(g.Launchers[0]);
                if (a == null) continue;
                Card c = Make(a, g);
                _cards.Add(c);
                cards.Children.Add(c.Box);
            }
            _asks = new VlsAsks(deck, Refresh);
            Grid salvos = Frame.Steps(
                VlsPanel.Salvo("AAW Salvo Size", "How many missiles the arm launchers may have on their way to one target in the air, fired by themselves.\nAnother salvo follows only if the first one misses.\nDefault: the salvo size of the ship's tactical doctrine", () => deck.SamSalvo, n => deck.SamSalvo = n),
                VlsPanel.Salvo("ASuW Salvo Size", "How many missiles the arm launchers may have on their way to one target at sea or on land.\nAnother salvo follows only if the target survives the first one.\nOn Automatic a number here lets them attack hostile ships by themselves, at once.\nDefault: on Automatic as the game does, on Semi-Automatic what the target is reckoned to take, four at most", () => deck.StrikeSalvo, n => deck.StrikeSalvo = n));
            salvos.Margin = new Thickness(0, 6, 0, 0);
            Grid left = Frame.Stack((Ui.Row(_pick.Box, _cease.Box, _targetText, _clear.Box), false), (Ui.Display("LAUNCHERS", Frame.Scroll(cards)), true));
            _body = Frame.Columns(left, Frame.Stack((_all.Root, false), (_asks.Root, false), (Frame.Halves(_inbound.Root, _contacts.Root), true), (salvos, false)));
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

        // ---- cards ----

        private const float W = DeckPanel.W;

        private Card Make(Arm a, DeckPanel.Group g)
        {
            var c = new Card { A = a, G = g, State = Ui.Text("", 12, Ui.Dim), List = new StackPanel() };
            var s = new StackPanel { Width = W };
            c.Lamp = new Border { Width = 10, Height = 10, CornerRadius = new CornerRadius(5), Background = Ui.Gray, VerticalAlignment = VerticalAlignment.Center };
            s.Children.Add(Ui.Row(c.Lamp, Ui.Text(g.Name, 14), Ui.Text(g.Place, 12, Ui.Dim)));
            var picture = new Canvas { Width = W, Height = DeckPanel.H };
            DeckPanel.DrawRails(picture, g);
            s.Children.Add(picture);
            s.Children.Add(c.State);
            s.Children.Add(c.List);

            c.Unload = new Button2("Unload", () => { Rails.Unload(a); Refresh(); });
            Ui.Tip(c.Unload.Box, "Sends what is on the rails back to the magazine");
            c.Fire = new Button2("Fire", () => { Shoot(c); Refresh(); }, Ui.Red, guarded: true);
            Ui.Tip(c.Fire.Box, "Fires one loaded missile at the selected target. Press again for the next one");
            WrapPanel buttons = Ui.Row(c.Fire.Box, c.Unload.Box);
            if (a.PopsUp)
            {
                c.Raise = new Button2("Raise", () => { Rails.Raise(a, !a.Raised); Refresh(); });
                Ui.Tip(c.Raise.Box, "Brings the launcher up on deck without firing, and keeps it up.\nIt goes below for a moment to load, and comes back up");
                buttons.Children.Add(c.Raise.Box);
            }
            buttons.Margin = new Thickness(0, 6, 0, 2);
            s.Children.Add(buttons);

            c.Ask = new Permission("The arm launchers may fire at this target, without asking again", "The arm launchers leave this target alone until you turn a switch",
                () => { Rails.Release(a, c.Waiting); Refresh(); }, () => { Rails.Decline(a, c.Waiting); Refresh(); });
            s.Children.Add(c.Ask.Root);

            c.Mode = new Three(new[] { "AUTO", "SEMI", "MANUAL" }, new[] { Ui.Teal, Ui.Amber, Ui.Red }, i => { Rails.Set(a, (DefenseMode)i); Refresh(); });
            s.Children.Add(c.Mode.Root);
            c.Box = new Border { Background = Ui.Card, BorderBrush = Ui.Line, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(3), Margin = new Thickness(0, 4, 8, 4), Padding = new Thickness(10, 6, 10, 6), Child = s };
            return c;
        }

        private Line Add(Card c, string ammo)
        {
            var l = new Line { Ammo = ammo, Count = Ui.Text("", 12), Range = Ui.Text("", 12, Ui.Dim) };
            l.Load = new Button2("Load", () => { Rails.Load(c.A, ammo); Refresh(); });
            var row = new Grid { Width = W };
            foreach (bool grow in new[] { false, true, false }) row.ColumnDefinitions.Add(new ColumnDefinition { Width = grow ? new GridLength(1, GridUnitType.Star) : GridLength.Auto });
            TextBlock name = Ui.Text(Describe.Ammo(_unit, ammo), 13);
            name.TextTrimming = TextTrimming.CharacterEllipsis;
            var words = new StackPanel();
            words.Children.Add(name);
            words.Children.Add(Ui.Row(l.Count, l.Range));
            FrameworkElement[] parts = { new Border { Width = 12, Height = 12, Background = Ui.AmmoColor(Index(ammo)), Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center }, words, l.Load.Box };
            for (int i = 0; i < 3; i++) { Grid.SetColumn(parts[i], i); row.Children.Add(parts[i]); }
            l.Root = new Border { Child = row, BorderBrush = Ui.Line, BorderThickness = new Thickness(0, 1, 0, 0), Padding = new Thickness(0, 2, 0, 1) };
            c.Lines.Add(l);
            c.List.Children.Add(l.Root);
            return l;
        }

        private int Index(string ammo)
        {
            int i = _types.IndexOf(ammo);
            if (i < 0) { i = _types.Count; _types.Add(ammo); }
            return i;
        }

        private void Aimed(Aim target) { _target = target; Refresh(); }

        /// <summary>A loaded missile that is not already on its way to a target, if it suits this one.</summary>
        private Tube Ready(Card c)
        {
            if (_target == null || _target.Gone || c.A.L.Inoperable.Value || c.A.Moving) return null;
            foreach (Tube t in c.G.Tubes)
            {
                string r = t.Rounds().FirstOrDefault();
                if (r != null && Fire.Reserved(t, r) == 0 && Fire.Suits(_deck, r, _target)) return t;
            }
            return null;
        }

        private List<Order> Orders(Card c) { return Fire.Queue.Where(o => o.Ship == _deck && o.Pending.Any(s => s.T.L == c.A.L)).ToList(); }

        private void Shoot(Card c)
        {
            Tube t = Ready(c);
            if (t == null) { foreach (Order o in Orders(c)) { Volley.Decline(o); Fire.Remove(o); } return; }
            Order made = Fire.AddDeck(_deck, _target, new Dictionary<Tube, string> { [t] = t.Rounds().First() }, new (List<Tube>, string, int)[0]);
            if (made != null) Fire.ShootWhenOpen(made);
        }

        // ---- refreshing ----

        private void Refresh()
        {
            if (_unit == null) return;
            _deck.Seat();
            if (_target != null && _target.Gone) _target = null;
            bool picking = PickState.Current != null;
            _pick.Set(picking ? "Cancel" : "Select Target", true, picking || _target == null);
            _targetText.Text = picking ? "Right-click a track, or a position on the map" : _target == null ? "No target" : Describe.Track(_unit, _target);
            _targetText.Foreground = !picking && _targetText.Text.StartsWith("FRIENDLY") ? Ui.Red : Ui.OnPanel;
            _clear.Show(_target != null && !picking);
            bool same = _cards.Count > 0 && _cards.All(c => c.A.Mode == _cards[0].A.Mode);
            _all.Show(same ? _cards[0].A.Mode : (DefenseMode?)null, false);
            Func<ObjectBase, bool> chosen = u => _target != null && _target.Unit == u;
            Func<ObjectBase, string> tag = u => _deck.IsAsking(u) || _cards.Any(c => c.A.Waiting == u) ? "waits for you" : Fire.FiredAt(u) == 0 ? "" : Fire.FiredAt(u) + " fired";
            tag = _cease.Tag(tag);
            _cease.Draw();
            _inbound.Draw(Inbound.For(_unit), chosen, tag);
            _contacts.Draw(Inbound.Contacts(_unit), chosen, tag);
            _asks.Draw();
            foreach (Card c in _cards) Draw(c);
        }

        private void Draw(Card c)
        {
            Arm a = c.A;
            foreach (string ammo in Ciws.AmmoOf(a.L)) if (c.Lines.All(l => l.Ammo != ammo)) Add(c, ammo);
            List<Order> orders = Orders(c);
            foreach (DeckPanel.Box b in c.G.Boxes)
            {
                string round = b.T.Rounds().FirstOrDefault();
                bool ordered = round != null && Fire.Reserved(b.T, round) > 0;
                string look = round + ordered;
                if (look == b.Look) continue;
                b.Look = look;
                b.Paint(round == null ? Ui.Clear : Ui.AmmoColor(Index(round)));
                b.Outline.BorderBrush = ordered ? Ui.Red : Ui.Clear;
                b.Outline.BorderThickness = new Thickness(ordered ? 2 : 1);
                Ui.Tip(b.Outline, "Rail " + b.T.Number + "\n" + (round == null ? "Empty" : Describe.Ammo(_unit, round)));
            }
            int i = 0;
            foreach (Ammunition m in c.G.Magazines.SelectMany(m => m._ammunitionList))
                for (int k = 0; k < m._ap._magazineAmmoCount && i < c.G.Drum.Count; k++) c.G.Drum[i++].Background = Ui.AmmoColor(Index(m._ap._ammunitionFileName));
            for (; i < c.G.Drum.Count; i++) c.G.Drum[i].Background = Ui.Empty;

            bool damaged = a.L.Inoperable.Value, busy = a.L._executingEngageTask && !a.L._isAutoEngaging;
            foreach (Line l in c.Lines)
            {
                int loaded = c.G.Tubes.Sum(t => t.Count(l.Ammo)), stored = a.L.getMagazineAmmoCount(l.Ammo);
                bool suits = _target == null || Fire.Suits(_deck, l.Ammo, _target), full = loaded > 0 && c.G.Tubes.All(t => t.Rounds().Any());
                l.Count.Text = (loaded > 0 ? loaded + " on the rails, " : "") + stored + " in the magazine";
                string text = "";
                Brush color = Ui.Dim;
                if (_target != null && !suits) text = _target.IsPoint ? "needs a track" : "cannot engage";
                else if (_target != null) Describe.Range(_unit, l.Ammo, _target, out text, out color);
                l.Range.Text = text;
                l.Range.Foreground = color;
                l.Root.Opacity = loaded + stored == 0 || !suits ? 0.45f : 1f;
                bool wanted = a.Wanted == l.Ammo;
                l.Load.Set(wanted ? "Loading" : loaded > 0 ? full || stored == 0 ? "Loaded" : "Top Up" : "Load", !damaged && !busy && !wanted && !full && stored > 0, wanted);
            }

            Tube ready = Ready(c);
            c.Fire.Set(ready == null && orders.Count > 0 ? "Cancel" : "Fire", ready != null || orders.Count > 0, ready != null);
            c.Unload.Set(a.Unloading ? "Unloading" : "Unload", !damaged && !busy && !a.Unloading && a.Loaded > 0, false);
            c.Raise?.Set(a.Raised ? "Lower" : "Raise", !damaged && !a.L._isOffline, a.Raised);
            c.Mode.Show((int)a.Mode);
            ObjectBase w = c.Waiting = a.Waiting;
            c.Ask.Show(w == null ? null : Describe.FireAt(_unit, w));
            c.Box.BorderBrush = w != null ? Ui.Amber : Ui.Line;

            (string text, Brush color) s = State(c, orders);
            c.State.Text = s.text;
            c.State.Foreground = s.color == Ui.Gray ? Ui.Dim : s.color;
            c.Lamp.Background = s.color;
        }

        private (string, Brush) State(Card c, List<Order> orders)
        {
            Arm a = c.A;
            WeaponSystemLauncher l = a.L;
            if (l.Inoperable.Value) return ("Damaged", Ui.Red);
            if (l._isOffline) return ("Switched off", Ui.Gray);
            if (a.Unloading) return ("Unloading", Ui.Amber);
            if (a.Wanted != null) return (Reload.Text(l, "Loading " + Describe.Ammo(_unit, a.Wanted)), Ui.Amber);
            if (orders.Count > 0) return ("Firing at " + Describe.Track(_unit, orders[0].Target) + VlsPanel.Reason(orders[0].Pending), Ui.Red);
            if (l._state != WeaponSystemLauncher.State.Idle) return (l._ammoForEngage != null && a.OnRails == null && l._executingEngageTask ? "Loading " + Describe.Ammo(_unit, l._ammoForEngage._ap._ammunitionFileName) : "Loading gear moving", Ui.Amber);
            if (a.Waiting != null) return (Permission.Waiting, Ui.Amber);
            if (l._executingEngageTask) return ("Engaging" + (l._targetObject == null ? "" : " " + Describe.Track(_unit, new Aim(l._targetObject))), Ui.Red);
            string up = !a.PopsUp ? "" : l._systemState == WeaponSystem.SystemState.SystemOpen ? ", raised" : l._systemState == WeaponSystem.SystemState.OpeningSystem ? ", coming up" : l._systemState == WeaponSystem.SystemState.ClosingSystem ? ", going down" : ", below deck";
            if (a.OnRails != null) return ("Loaded: " + Describe.Ammo(_unit, a.OnRails) + up, Ui.Green);
            if (l._isReloading) return (Reload.Text(l), Ui.Amber);
            return c.G.Magazines.All(m => m._ammunitionList.All(q => q._ap._magazineAmmoCount == 0)) ? ("Out of missiles", Ui.Red) : ("Rails empty" + up, Ui.Dim);
        }
    }
}
