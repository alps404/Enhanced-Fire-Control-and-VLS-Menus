using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using Noesis;
using SeaPower;
using Seeker = SeaPower.AmmunitionParameters.GuidanceType;
using V3 = UnityEngine.Vector3;

namespace VlsCellMenu
{
    /// <summary>Torpedoes a submarine still guides by wire: what they do, and the orders they take.</summary>
    internal static class Wires
    {
        private const float FeetPerUnit = 220.47266f, UnitsPerKnot = 0.0076554087f;
        private static readonly float[] Depths = { 50, 100, 150, 200, 300, 400, 500, 600, 800, 1000, 1250, 1500, 2000, 2500, 3000 };      // as in the game's own menu

        internal static readonly MethodInfo Switch = AccessTools.Method(typeof(SeekerBase), "setActive", new[] { typeof(bool) });
        public static bool Found { get { return Switch != null; } }

        // seekers the player has switched on: the game switches one off again while the target is far
        private static readonly ConditionalWeakTable<SeekerBase, Torpedo> On = new ConditionalWeakTable<SeekerBase, Torpedo>();

        public static List<Torpedo> Of(ObjectBase boat)
        {
            if (boat?._obp?._weaponSystems == null) return new List<Torpedo>();
            return boat._obp._weaponSystems.Where(w => w?._launchedWeapons != null).SelectMany(w => w._launchedWeapons).OfType<Torpedo>().Where(Guided).Distinct().ToList();
        }

        private static bool Guided(Torpedo t) { return t != null && !t.IsDestroyed && t._onWire && t._ap != null; }

        // ---- seeker ----

        /// <summary>Asked when the game wants to switch a seeker off. Once the wire is gone the game decides again.</summary>
        public static bool KeepsOn(SeekerBase s) { return On.TryGetValue(s, out Torpedo t) && Guided(t); }

        public static bool IsForced(Torpedo t) { return t._seeker != null && On.TryGetValue(t._seeker, out _); }
        public static bool HasSeeker(Torpedo t) { return t._seeker != null && t._seeker._guidanceType != Seeker.None; }

        /// <summary>On at once, however far the target is; or back to the game, which switches it on near the target.</summary>
        public static void Enable(Torpedo t, bool on)
        {
            if (!Guided(t) || !HasSeeker(t) || on == IsForced(t)) return;
            if (!on) { On.Remove(t._seeker); return; }
            On.Add(t._seeker, t);
            if (!t._seeker.isActive()) t._seeker.setActive(true);
        }

        /// <summary>Another way of homing, for this torpedo only.</summary>
        public static void Fit(Torpedo t, Seeker want)
        {
            if (!Guided(t) || t._seeker == null || t._seeker._guidanceType == want) return;
            bool forced = IsForced(t), active = t._seeker.isActive();
            On.Remove(t._seeker);
            Settle.Swap(t, want);
            if (forced) Enable(t, true); else if (active) t._seeker.setActive(true);
        }

        public static void NextSeeker(Torpedo t)
        {
            List<Seeker> all = Settle.Seekers(t._ap);
            if (all.Count > 1) Fit(t, all[(all.IndexOf(t._seeker._guidanceType) + 1) % all.Count]);
        }

        public static string SeekerStatus(Torpedo t)
        {
            if (!HasSeeker(t)) return "none";
            if (t._seekerMalfunction != null && t._seekerMalfunction.Value) return "failed";
            if (!t._seeker.isActive()) return "off";
            ObjectBase locked = t.CurrentStrongestTargetEcho?._objectBase;
            if (locked == null) return "on, searching";
            Vehicle v = t._launchPlatform?._taskforce == null ? null : locked.GetMapVehicle(t._launchPlatform._taskforce);
            return "locked on" + (v != null ? " " + v.Id : "");
        }

        // ---- speed ----

        /// <summary>The setting one step faster or slower; -1 when there is none the wire survives.</summary>
        public static int NextSpeed(Torpedo t, int step)
        {
            List<UnityEngine.Vector2> all = t._ap._torpedoSpeedSettings;
            if (all == null || all.Count < 2) return -1;
            float now = t.TransitVelocityInKnots;
            var fits = Enumerable.Range(0, all.Count).Where(i => step > 0 ? all[i].x > now + 0.01f && !Snaps(t, all[i].x) : all[i].x < now - 0.01f);
            return (step > 0 ? fits.OrderBy(i => all[i].x) : fits.OrderByDescending(i => all[i].x)).DefaultIfEmpty(-1).First();
        }

        public static bool Snaps(Torpedo t, float knots) { return knots > t._ap._maxSpeedOnWireInKnots; }

        public static void Speed(Torpedo t, int step) { int i = NextSpeed(t, step); if (i >= 0) t.SetWireSpeedSetting(i); }

        // ---- depth, in feet ----

        public static float Depth(Torpedo t) { return Math.Max(0, -t.transform.position.y * FeetPerUnit); }
        /// <summary>What it has been told to run at, or its depth now.</summary>
        public static float Ordered(Torpedo t) { return t.OrderedWireDepthFeet.Value >= 0 ? t.OrderedWireDepthFeet.Value : Depth(t); }

        /// <summary>The next depth of the game's list; -1: there is none.</summary>
        public static float NextDepth(float now, float most, int step)
        {
            if (step < 0) return Depths.Where(d => d < now - 5).DefaultIfEmpty(-1).Last();
            float next = Depths.Where(d => d > now + 5 && d <= most).DefaultIfEmpty(-1).First();
            return next;
        }

        public static float NextDepth(Torpedo t, int step) { return !t.CanControlDepthOverWire ? -1 : NextDepth(Ordered(t), t._ap._maxDepthUnity * FeetPerUnit, step); }
        public static void Dive(Torpedo t, int step) { float d = NextDepth(t, step); if (d >= 0) t.OrderWireDepth(d); }

        // ---- time to impact ----

        /// <summary>Seconds until a torpedo of this speed meets a target that holds its course; -1: never.</summary>
        /// <param name="to">from the torpedo to the target</param>
        public static float Meets(V3 to, V3 velocity, float speed)
        {
            to.y = velocity.y = 0;
            double a = V3.Dot(velocity, velocity) - (double)speed * speed, b = 2.0 * V3.Dot(to, velocity), c = V3.Dot(to, to);
            if (c < 1e-9) return 0;
            if (Math.Abs(a) < 1e-9) return b < -1e-9 ? (float)(-c / b) : -1;
            double d = b * b - 4 * a * c;
            if (d < 0) return -1;
            double r = Math.Sqrt(d), x = (-b - r) / (2 * a), y = (-b + r) / (2 * a), lo = Math.Min(x, y), hi = Math.Max(x, y);
            return lo > 0 ? (float)lo : hi > 0 ? (float)hi : -1;
        }

        /// <summary>By the boat's own track of the target, not by where it really is.</summary>
        public static float Time(Torpedo t, out Vehicle track)
        {
            ObjectBase target = t.CurrentIntendedTargetObject;
            track = target == null || target.IsDestroyed || t._launchPlatform?._taskforce == null ? null : target.GetMapVehicle(t._launchPlatform._taskforce);
            float speed = Math.Max(t._velocityInKnots, 1) * UnitsPerKnot;
            V3 from = t.transform.position;
            return track != null ? Meets(track.Position.Value.ToUnity() - from, track.UnityVelocityVector, speed) : Meets(t.AimPointGeoPosition.ToUnity() - from, V3.zero, speed);
        }
    }

    /// <summary>The list of them in the Torpedo Room, with the controls for each.</summary>
    internal sealed class WireList
    {
        private sealed class Row
        {
            public Torpedo T;
            public Border Root;
            public TextBlock Title, Time, Target, Speed, Depth, Run, Seeker;
            public Button2 Slower, Faster, Up, Down, Kind, On;
            public string FasterTip, DownTip, OnTip;
        }

        public readonly FrameworkElement Root;
        private readonly StackPanel _list = new StackPanel();
        private readonly TextBlock _note = Ui.Text("", 12, Ui.Dim);
        private readonly List<Row> _rows = new List<Row>();
        private readonly ObjectBase _boat;
        private readonly Func<Torpedo, int> _tube;

        public WireList(ObjectBase boat, Func<Torpedo, int> tube)
        {
            _boat = boat;
            _tube = tube;
            var s = new StackPanel();
            s.Children.Add(_note);
            s.Children.Add(_list);
            Root = Ui.Display("WIRE GUIDED TORPEDOES", Frame.Scroll(s));
        }

        public void Draw()
        {
            List<Torpedo> now = Wires.Of(_boat);
            if (!now.SequenceEqual(_rows.Select(r => r.T)))
            {
                // a row stays with its torpedo, so that a click never goes to another
                List<Row> old = _rows.ToList();
                _rows.Clear();
                _list.Children.Clear();
                foreach (Torpedo t in now) { Row r = old.Find(q => q.T == t) ?? Make(t); _rows.Add(r); _list.Children.Add(r.Root); }
            }
            _note.Text = now.Count == 0 ? "No torpedo on the wire" : now.Count + (now.Count == 1 ? " torpedo" : " torpedoes") + " on the wire. Shutting its outer door cuts it";
            foreach (Row r in _rows) Draw(r);
        }

        private Row Make(Torpedo t)
        {
            var r = new Row { T = t, Title = Ui.Text("", 13), Time = Ui.Text("", 14), Target = Ui.Text("", 12, Ui.Dim), Speed = Ui.Text("", 13), Depth = Ui.Text("", 13), Run = Ui.Text("", 12, Ui.Dim), Seeker = Ui.Text("", 12, Ui.Dim) };
            void Do(Action a) { if (t != null && !t.IsDestroyed && t._onWire) a(); Draw(); }
            r.Slower = new Button2("−", () => Do(() => Wires.Speed(t, -1)));
            r.Faster = new Button2("+", () => Do(() => Wires.Speed(t, 1)));
            r.Up = new Button2("−", () => Do(() => Wires.Dive(t, -1)));
            r.Down = new Button2("+", () => Do(() => Wires.Dive(t, 1)));
            r.Kind = new Button2("", () => Do(() => Wires.NextSeeker(t)));
            r.On = new Button2("Enable Seeker", () => Do(() => Wires.Enable(t, !Wires.IsForced(t))));
            Ui.Tip(r.Slower.Box, "Slower: quieter, and it runs farther");
            Ui.Tip(r.Up.Box, "Shallower");
            List<Seeker> all = Settle.Seekers(t._ap);
            Ui.Tip(r.Kind.Box, all.Count < 2 ? "This torpedo has one kind of seeker" : "How this torpedo homes: " + string.Join(", ", all.Select(Settle.SeekerName)) + ". Click for the next.\nA torpedo that is locked on has to find its target again");
            Ui.Tip(r.Time, "Time until it meets the target, if both hold their speed and the target its course");

            var head = new Grid();
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            r.Title.TextTrimming = TextTrimming.CharacterEllipsis;
            head.Children.Add(r.Title);
            Grid.SetColumn(r.Time, 1);
            head.Children.Add(r.Time);

            var g = new Grid { HorizontalAlignment = HorizontalAlignment.Left };
            for (int i = 0; i < 4; i++) g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            void Line(int row, string name, Button2 less, TextBlock value, Button2 more)
            {
                g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                TextBlock label = Ui.Text(name, 12, Ui.Dim);
                label.Width = 42;
                value.MinWidth = 128;
                value.Margin = new Thickness(6, 0, 6, 0);
                value.TextAlignment = TextAlignment.Center;
                FrameworkElement[] parts = { label, less.Box, value, more.Box };
                for (int i = 0; i < 4; i++) { if (parts[i] is Border b) b.Margin = new Thickness(0, 1, 0, 1); Grid.SetRow(parts[i], row); Grid.SetColumn(parts[i], i); g.Children.Add(parts[i]); }
            }
            Line(0, "Speed", r.Slower, r.Speed, r.Faster);
            Line(1, "Depth", r.Up, r.Depth, r.Down);

            var all2 = new StackPanel();
            foreach (FrameworkElement e in new FrameworkElement[] { head, Ui.Row(r.Target, r.Run), g, r.Seeker, Ui.Row(r.Kind.Box, r.On.Box) }) all2.Children.Add(e);
            r.Root = new Border { Background = Ui.Card, BorderBrush = Ui.Teal, BorderThickness = new Thickness(3, 1, 1, 1), Margin = new Thickness(0, 2, 0, 2), Padding = new Thickness(7, 3, 4, 3), Child = all2 };
            return r;
        }

        private static void Tip(Button2 b, ref string last, string text) { if (last == text) return; last = text; Ui.Tip(b.Box, text); }
        private static string Feet(float d) { return d.ToString("0") + " ft"; }

        private void Draw(Row r)
        {
            Torpedo t = r.T;
            int tube = _tube(t);
            r.Title.Text = (tube > 0 ? "Tube " + tube + "  " : "") + Describe.Ammo(_boat, t._ap._ammunitionFileName);
            float time = Wires.Time(t, out Vehicle track);
            r.Time.Text = time < 0 ? "no TTI" : "TTI " + (time >= 3600 ? ">1 h" : (int)time / 60 + ":" + ((int)time % 60).ToString("00"));
            r.Time.Foreground = time < 0 ? Ui.Amber : time < 60 ? Ui.Green : Ui.White;
            r.Target.Text = track == null ? "to a position" : "to " + track.Id + (track.Identified.Value ? " " + t.CurrentIntendedTargetObject.DisplayNameShort : "");
            r.Run.Text = Ui.Nm(Math.Max(0, t.RangeOnMap.Value)) + " of run left";

            float set = t.TransitVelocityInKnots, runs = t._velocityInKnots;
            r.Speed.Text = runs.ToString("0") + " kn" + (Math.Abs(set - runs) > 1 ? ", set " + set.ToString("0") : "");
            r.Slower.Set(null, Wires.NextSpeed(t, -1) >= 0, false);
            r.Faster.Set(null, Wires.NextSpeed(t, 1) >= 0, false);
            List<UnityEngine.Vector2> speeds = t._ap._torpedoSpeedSettings;
            Tip(r.Faster, ref r.FasterTip, speeds == null || speeds.Count < 2 ? "This torpedo has one speed" : speeds.Any(s => Wires.Snaps(t, s.x)) ? "Faster, and a shorter run.\nAbove " + t._ap._maxSpeedOnWireInKnots.ToString("0") + " kn the wire would part" : "Faster, and a shorter run");

            float deep = Wires.Depth(t), ordered = t.OrderedWireDepthFeet.Value;
            r.Depth.Text = Feet(deep) + (ordered >= 0 && Math.Abs(ordered - deep) > 10 ? ", set " + Feet(ordered) : "");
            r.Up.Set(null, Wires.NextDepth(t, -1) >= 0, false);
            r.Down.Set(null, Wires.NextDepth(t, 1) >= 0, false);
            Tip(r.Down, ref r.DownTip, t.CanControlDepthOverWire ? "Deeper. It keeps clear of the sea bed by itself" : "The depth of this torpedo cannot be steered over its wire");

            bool has = Wires.HasSeeker(t), forced = has && Wires.IsForced(t), active = has && t._seeker.isActive();
            string status = Wires.SeekerStatus(t);
            r.Seeker.Text = "Seeker " + status + (!has || forced || status == "failed" ? "" : active ? "" : ": comes on by itself near the target");
            r.Seeker.Foreground = status.StartsWith("locked") ? Ui.Green : status == "failed" ? Ui.Red : active ? Ui.Amber : Ui.Dim;
            int kinds = has ? Settle.Seekers(t._ap).Count : 0;
            r.Kind.Show(has);
            if (has) r.Kind.Set("Seeker: " + Settle.SeekerName(t._seeker._guidanceType), kinds > 1, false);
            r.On.Show(has);
            r.On.Set(forced ? "Seeker Automatic" : "Enable Seeker", has && (forced || !active), !forced && !active);
            Tip(r.On, ref r.OnTip, forced ? "You have switched it on. Click to leave it to the torpedo again, which switches it on near the target" : active ? "It is on already" : "Switches the seeker on now, at any distance. It homes on the first target it finds");
        }
    }
}
