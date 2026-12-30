using System;
using System.Collections.Generic;
using System.Linq;
using Noesis;
using SeaPower;

namespace VlsCellMenu
{
    /// <summary>The countermeasure menu: chaff, Nulka and noisemaker launchers, what is left in each, and who decides.</summary>
    internal sealed class DecoyPanel : Page
    {
        private readonly Decoys _decoys;
        private readonly ObjectBase _unit;
        private readonly Grid _body;
        private readonly ModeSwitch _mode;
        private readonly ThreatList _missiles, _torpedoes;
        private readonly Button2 _chaff, _nulka, _noise;
        private Permission _chaffAsk, _nulkaAsk, _noiseAsk;
        // the Nulka cell the player has picked; null: whichever is next
        private WeaponSystemChaff _from;
        private int _cell;
        private readonly List<Card> _cards = new List<Card>();
        private readonly CeaseButton _cease;
        private float _next;

        public override FrameworkElement Body { get { return _body; } }

        private sealed class Card
        {
            public WeaponSystem W;
            public Border Box, Lamp;
            public TextBlock Left, State;
            public Button2 Go, Lid;
            public int Room;
            public readonly List<(Border box, TextBlock text)> Lids = new List<(Border, TextBlock)>();      // Nulka cells
            public readonly List<Border> Rounds = new List<Border>();
        }

        public DecoyPanel(Decoys decoys)
        {
            _decoys = decoys;
            _unit = decoys.Unit;
            _mode = new ModeSwitch("COUNTERMEASURES", "decoy", "Off", new[]
            {
                ("Automatic: the ship deploys chaff and Nulka against missiles and noisemakers against torpedoes by itself", "Deploys by itself"),
                ("Semi-Automatic: the ship asks, and deploys when you press the button.\nA message appears when it wants to", "Asks you before deploying"),
                ("Off: the ship never deploys anything by itself.\nThe buttons here and the game's own keys still work", "Deploys only on your order")
            }, m => { _decoys.Mode = m; Refresh(); });
            _missiles = new ThreatList("INBOUND MISSILES", "", u => { }, misses: false);
            _torpedoes = new ThreatList("INBOUND TORPEDOES", "", u => { }, misses: false);
            _chaff = new Button2("DEPLOY CHAFF", () => { _decoys.Deploy(); Refresh(); }, Ui.Red, guarded: true);
            Ui.Tip(_chaff.Box, "Fires one from every chaff launcher that is ready. Nulka stays where it is");
            _nulka = new Button2("LAUNCH NULKA", () => { Launch(); Refresh(); }, Ui.Red, guarded: true);
            Ui.Tip(_nulka.Box, "Launches one Nulka: from the cell you picked below, else from the first launcher that is ready");
            _noise = new Button2("DEPLOY NOISEMAKER", () => { _decoys.Drop(); Refresh(); }, Ui.Red, guarded: true);
            Ui.Tip(_noise.Box, "Launches one noisemaker");
            _chaff.Show(_decoys.Chaff.Count > 0);
            _nulka.Show(_decoys.Nulka.Count > 0);
            _noise.Show(_decoys.Noise.Count > 0);

            _cease = new CeaseButton(_unit, Kind.Decoys, Refresh);
            var cards = new StackPanel();
            Permission Section(string title, IEnumerable<WeaponSystem> weapons, DecoyAsk ask, Action permit)
            {
                var row = new WrapPanel();
                foreach (WeaponSystem w in weapons) { Card c = Make(w); _cards.Add(c); row.Children.Add(c.Box); }
                if (row.Children.Count == 0) return null;
                cards.Children.Add(Ui.Text(title, 12, Ui.Dim));
                var p = new Permission("Deploys now", "Not against what is coming now. The ship asks again when something new comes", () => { permit(); Refresh(); }, () => { _decoys.Deny(ask); Refresh(); });
                p.Root.MaxWidth = 560;
                p.Root.HorizontalAlignment = HorizontalAlignment.Left;
                cards.Children.Add(p.Root);
                cards.Children.Add(row);
                return p;
            }
            _chaffAsk = Section("CHAFF", _decoys.Chaff, _decoys.ChaffAsk, _decoys.Deploy);
            _nulkaAsk = Section("NULKA", _decoys.Nulka, _decoys.NulkaAsk, Launch);
            _noiseAsk = Section("NOISEMAKERS", _decoys.Noise, _decoys.NoiseAsk, () => _decoys.Drop());

            Grid left = Frame.Stack((Ui.Row(_chaff.Box, _nulka.Box, _noise.Box, _cease.Box), false), (Ui.Display("LAUNCHERS", Frame.Scroll(cards)), true));
            _body = Frame.Columns(left, Frame.Stack((_mode.Root, false), (Frame.Halves(_missiles.Root, _torpedoes.Root), true)));
            Refresh();
        }

        public override void Tick()
        {
            float now = UnityEngine.Time.realtimeSinceStartup;
            if (now < _next) return;
            _next = now + 0.15f;
            Refresh();
        }

        private const float W = 250;
        private const int Shown = 60;

        // ---- Nulka ----

        private void Launch() { if (_decoys.LaunchNulka(_from, _from == null ? -1 : _cell)) _from = null; }

        private void Pick(WeaponSystemChaff c, int cell)
        {
            if (_from == c && _cell == cell) _from = null; else { _from = c; _cell = cell; }
            Refresh();
        }

        private bool IsPicked(WeaponSystemChaff c, int cell) { return _from == c && _cell == cell; }

        /// <summary>The cells of one launcher, each with a bar that tells its hatch, as in the VLS menu.</summary>
        private void DrawCells(Canvas on, Card c, WeaponSystemChaff w, int cells)
        {
            const float strip = 13, gap = 8, high = 74;
            float d = Math.Min(high - strip - 6, (W - 24 - (cells - 1) * gap) / cells), x = (W - cells * d - (cells - 1) * gap) / 2, y = (high - d - strip) / 2;
            VlsPanel.At(on, new Border { Width = cells * (d + gap) + gap, Height = d + strip + 6, Background = Ui.Hull, BorderBrush = Ui.Dim, BorderThickness = new Thickness(1.5f), CornerRadius = new CornerRadius(4) }, x - gap, y - 3);
            for (int i = 0; i < cells; i++)
            {
                int cell = i;
                TextBlock name = Ui.Text((i + 1).ToString(), 13, Ui.Bright);
                name.Margin = new Thickness(0);
                name.HorizontalAlignment = HorizontalAlignment.Center;
                var b = new Border { Width = d, Height = d, CornerRadius = new CornerRadius(d / 2), BorderBrush = Ui.Dim, BorderThickness = new Thickness(1), Background = Ui.Empty, Child = name };
                Ui.Tip(b, "Cell " + (i + 1) + "\nClick to launch from this one, or to open its hatch");
                Ui.OnClick(b, () => Pick(w, cell));
                VlsPanel.At(on, b, x + i * (d + gap), y);
                c.Rounds.Add(b);
                TextBlock lid = Ui.Text("", d >= 42 ? 9 : 7, Ui.Dim);
                lid.Margin = new Thickness(0);
                lid.HorizontalAlignment = HorizontalAlignment.Center;
                var bar = new Border { Width = d, Height = strip - 1, Background = Ui.Empty, Child = lid };
                Ui.OnClick(bar, () => Pick(w, cell));
                VlsPanel.At(on, bar, x + i * (d + gap), y + d + 1);
                c.Lids.Add((bar, lid));
            }
        }

        private void DrawNulka(Card c, WeaponSystemChaff w, bool ready)
        {
            for (int i = 0; i < c.Lids.Count; i++)
            {
                bool picked = IsPicked(w, i);
                c.Rounds[i].Background = AirDecoys.IsLoaded(w, i) ? Ui.AmmoColor(0) : Ui.Empty;
                c.Rounds[i].BorderBrush = picked ? Ui.Bright : Ui.Dim;
                c.Rounds[i].BorderThickness = new Thickness(picked ? 3 : 1);
                Lid lid = AirDecoys.Hatch(w, i);
                c.Lids[i].box.Background = lid == Lid.Moving ? Ui.Amber : lid == Lid.Open ? Ui.Green : Ui.Empty;
                c.Lids[i].text.Text = lid == Lid.None ? "NO HATCH" : lid.ToString().ToUpperInvariant();
                c.Lids[i].text.Foreground = lid == Lid.Moving || lid == Lid.Open ? Ui.Dark : Ui.Dim;
            }
            bool here = _from == w && c.Lids.Count > 0;
            c.Go.Set("Launch", ready && (!here || AirDecoys.IsLoaded(w, _cell)), here && ready);
            Lid mine = here ? AirDecoys.Hatch(w, _cell) : Lid.None;
            c.Lid.Show(c.Lids.Count > 0);
            c.Lid.Set(mine == Lid.Open ? "Close Hatch" : "Open Hatch", !w.Inoperable.Value && !AirDecoys.IsWaiting(w) && (mine == Lid.Open || mine == Lid.Closed), false);
        }

        // ---- cards ----

        private Card Make(WeaponSystem w)
        {
            var c = new Card { W = w, Left = Ui.Text("", 12), State = Ui.Text("", 12, Ui.Dim) };
            var s = new StackPanel { Width = W };
            c.Lamp = new Border { Width = 10, Height = 10, CornerRadius = new CornerRadius(5), Background = Ui.Gray, VerticalAlignment = VerticalAlignment.Center };
            s.Children.Add(Ui.Row(c.Lamp, Ui.Text(Ciws.Name(w), 14), Ui.Text(Ciws.Where(_unit, w), 12, Ui.Dim)));

            var picture = new Canvas { Width = W, Height = 74 };
            var nulka = w is WeaponSystemChaff n && _decoys.Nulka.Contains(n) ? n : null;
            int cells = nulka == null ? 0 : AirDecoys.CellCount(nulka);
            if (cells > 0 && cells <= 8) DrawCells(picture, c, nulka, cells); else DrawTubes(picture, c, w);
            s.Children.Add(picture);
            c.State.TextTrimming = TextTrimming.CharacterEllipsis;
            s.Children.Add(c.State);
            s.Children.Add(c.Left);
            if (nulka != null)
            {
                // of the picked cell when it is in this launcher
                c.Go = new Button2("Launch", () => { if (_from != nulka) _from = null; if (_decoys.LaunchNulka(nulka, _from == null ? -1 : _cell)) _from = null; Refresh(); }, Ui.Red);
                Ui.Tip(c.Go.Box, "Launches one Nulka from this launcher: from the cell you picked, else from the next one");
                c.Lid = new Button2("Open Hatch", () => { if (_from == nulka) AirDecoys.MoveHatch(nulka, _cell, AirDecoys.Hatch(nulka, _cell) == Lid.Closed); Refresh(); });
                Ui.Tip(c.Lid.Box, "Opens or closes the hatch of the cell you picked. A launch opens it by itself");
                s.Children.Add(Ui.Row(c.Go.Box, c.Lid.Box));
            }
            else if (w is WeaponSystemLauncher tube)      // chaff goes from all launchers at once
            {
                c.Go = new Button2("Deploy", () => { _decoys.Drop(tube); Refresh(); }, Ui.Red);
                s.Children.Add(Ui.Row(c.Go.Box));
            }
            c.Box = new Border { Background = Ui.Card, BorderBrush = Ui.Line, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(3), Margin = new Thickness(0, 4, 8, 4), Padding = new Thickness(10, 6, 10, 6), Child = s };
            return c;
        }

        /// <summary>The launcher from above: one tube for each salvo it holds, as far as they can be told apart.</summary>
        private static void DrawTubes(Canvas picture, Card c, WeaponSystem w)
        {
            c.Room = Math.Max(1, Room(w));
            int room = Math.Min(Shown, c.Room);
            List<UnityEngine.Vector2> at = Face.Fit(Enumerable.Repeat(UnityEngine.Vector2.zero, room).ToList(), W - 24, 58, 26, out float size);
            float x0 = at.Min(p => p.x) - size / 2 - 5, x1 = at.Max(p => p.x) + size / 2 + 5, y0 = at.Min(p => p.y) - size / 2 - 5, y1 = at.Max(p => p.y) + size / 2 + 5;
            VlsPanel.At(picture, new Border { Width = x1 - x0, Height = y1 - y0, Background = Ui.Hull, BorderBrush = Ui.Dim, BorderThickness = new Thickness(1.5f), CornerRadius = new CornerRadius(4) }, 12 + x0, 8 + y0);
            foreach (UnityEngine.Vector2 p in at)
            {
                float d = size * 0.82f;
                var b = new Border { Width = d, Height = d, CornerRadius = new CornerRadius(d / 2), BorderBrush = Ui.Dim, BorderThickness = new Thickness(1), Background = Ui.Empty };
                VlsPanel.At(picture, b, 12 + p.x - d / 2, 8 + p.y - d / 2);
                c.Rounds.Add(b);
            }
        }

        /// <summary>How many of the circles are full. Where there are more rounds than circles, the first shot already empties one.</summary>
        internal static int Lit(int rounds, int room, int circles)
        {
            if (rounds <= 0) return 0;
            return room <= circles ? Math.Min(rounds, circles) : Math.Max(1, Math.Min(circles, rounds * circles / room));
        }

        private static int Room(WeaponSystem w)
        {
            if (w is WeaponSystemLauncher l) return l._containers.Sum(Face.Room);
            return Math.Max(Loaded(w), w._vwp._associatedMagazine != null ? w._vwp._maxAmmoCount : w._vwp._internalAmmoCount);
        }

        private static int Loaded(WeaponSystem w)
        {
            if (w is WeaponSystemLauncher l) return l._containers.Sum(c => c._weapons.Count(r => r != null && !r.isLaunched()));
            string ammo = (w as WeaponSystemChaff)?._ammoInUse?._ap?._ammunitionFileName;
            return ammo == null ? 0 : w.getLoadedAmmoCount(ammo);
        }

        private void Refresh()
        {
            if (_unit == null) return;
            _mode.Show(_decoys.Mode, false);
            _cease.Draw();
            _missiles.Draw(Inbound.AtShip(_unit).Where(t => t.Unit is Missile).ToList(), u => false, _cease.Tag(u => ""));
            _torpedoes.Draw(Inbound.Torpedoes(_unit), u => false, _cease.Tag(u => ""));
            if (_from != null && AirDecoys.CellCount(_from) <= _cell) _from = null;
            bool chaff = _decoys.WantsChaff, nulka = _decoys.WantsNulka, noise = _decoys.WantsNoise;
            string Ask(bool wants, DecoyAsk ask, string what)
            {
                if (!wants) return null;
                ObjectBase t = _decoys.Dangers(ask).FirstOrDefault();
                return what + (t == null ? "?" : " against " + Describe.Track(_unit, new Aim(t)) + "?");
            }
            _chaffAsk?.Show(Ask(chaff, _decoys.ChaffAsk, "Deploy chaff"));
            _nulkaAsk?.Show(Ask(nulka, _decoys.NulkaAsk, "Launch Nulka"));
            _noiseAsk?.Show(Ask(noise, _decoys.NoiseAsk, "Deploy a noisemaker"));
            _chaff.Set(null, _decoys.Chaff.Any(Decoys.CanLaunch), chaff);
            _nulka.Set(null, _from != null ? Decoys.CanLaunch(_from) && AirDecoys.IsLoaded(_from, _cell) : _decoys.Nulka.Any(Decoys.CanLaunch), nulka);
            _noise.Set(null, _decoys.Noise.Any(_decoys.CanDrop), noise);
            bool flies = _decoys.Nulka.Count > 0 && AirDecoys.OneFlies(_unit);
            foreach (Card c in _cards)
            {
                int left = Loaded(c.W), stored = c.W._vwp._associatedMagazine == null ? 0 : c.W._vwp._associatedMagazine._ammunitionList.Sum(a => a._ap._magazineAmmoCount);
                if (c.Lids.Count == 0)
                {
                    // amber: being loaded from the magazine now
                    int full = Lit(left, c.Room, c.Rounds.Count), coming = c.W._isReloading ? Lit(left + stored, c.Room, c.Rounds.Count) : 0;
                    for (int i = 0; i < c.Rounds.Count; i++) c.Rounds[i].Background = i < full ? Ui.Green : i < coming ? Ui.Amber : Ui.Empty;
                }
                c.Left.Text = left + " ready" + (stored > 0 ? ", " + stored + " in the magazine" : "");
                var q = c.W as WeaponSystemChaff;
                bool isNulka = q != null && _decoys.Nulka.Contains(q), asks = q == null ? noise : isNulka ? nulka : chaff;
                bool ready = q != null ? Decoys.CanLaunch(q) : _decoys.CanDrop((WeaponSystemLauncher)c.W);
                (string text, Brush color) s = c.W.Inoperable.Value ? ("Damaged", Ui.Red)
                    : c.W._isOffline ? ("Switched off", Ui.Gray)
                    : isNulka && AirDecoys.IsWaiting(q) ? ("Opening the hatch, then launches", Ui.Amber)
                    : ready && asks ? (Permission.Waiting, Ui.Amber)
                    : ready ? ("Ready", Ui.Green)
                    : left + stored == 0 ? ("Empty", Ui.Red)
                    : c.W._executingEngageTask ? ("Launching", Ui.Amber)
                    : isNulka && flies && left > 0 ? ("Waits: another Nulka is in the air", Ui.Amber)
                    : q != null && !q._isReloading && q._timeToNextLaunch > 0 ? ("Next in " + (int)Math.Ceiling(q._timeToNextLaunch) + " s", Ui.Amber)
                    : (Reload.Text(c.W), Ui.Amber);
                c.State.Text = s.text;
                c.State.Foreground = s.color == Ui.Gray ? Ui.Dim : s.color;
                c.Lamp.Background = s.color;
                c.Box.BorderBrush = ready && asks ? Ui.Amber : Ui.Line;
                if (isNulka) DrawNulka(c, q, ready); else c.Go?.Set(null, ready, ready && asks);
            }
        }
    }
}
