using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using SeaPower;

namespace VlsCellMenu
{
    /// <summary>
    /// Lids the menu holds open. The game's open animation may also move other parts (a dome that bursts); those wait until launch.
    /// </summary>
    internal static class Hatches
    {
        private sealed class Hold
        {
            public Tube T;
            public ObjectCodeAnimation Original;   // the game's open animation, put back when the hold ends
            public ObjectCodeAnimation Burst;      // the parts of it that are not the lid
            public bool Swapped, Leaving;
        }

        private static readonly Dictionary<WeaponContainer, Hold> Held = new Dictionary<WeaponContainer, Hold>();
        private static readonly Dictionary<WeaponContainer, ObjectCodeAnimation> BurstAtLaunch = new Dictionary<WeaponContainer, ObjectCodeAnimation>();
        internal static readonly MethodInfo ShowWeapons = AccessTools.Method(typeof(WeaponContainer), "ToggleWeaponsVisibility", new[] { typeof(bool) });

        public static bool IsOpen(Tube t) { return t.ByLauncher ? t.L._systemState == WeaponSystem.SystemState.SystemOpen : t.HasHatch && t.C._areHatchesOpen && !t.C._playCloseAnimation; }
        public static bool IsMoving(Tube t) { return t.ByLauncher ? t.L._systemState == WeaponSystem.SystemState.OpeningSystem || t.L._systemState == WeaponSystem.SystemState.ClosingSystem : t.HasHatch && (t.C._playOpenAnimation || t.C._playCloseAnimation); }
        /// <summary>Nothing over the missile: the hatch is open, or there is none. A missile tube of a submarine is also flooded.</summary>
        public static bool IsClear(Tube t) { return (!t.HasHatch || IsOpen(t)) && SubTubes.IsWet(t) && Covers.IsOpen(t); }
        private static bool Holds(WeaponContainer c) { return Held.TryGetValue(c, out Hold h) && !h.Leaving; }

        // hatches to shut although nothing holds them any more: after a launch the game leaves them open
        // when the ship has other shots of the same missile waiting
        private static readonly Dictionary<WeaponContainer, (Tube t, double due)> Shutting = new Dictionary<WeaponContainer, (Tube, double)>();

        /// <summary>See to it that this hatch ends up shut, unless something still wants it open.</summary>
        public static void Shut(Tube t, double delay)
        {
            if (!IsOpen(t) && !IsMoving(t)) return;
            if (t.ByLauncher) { if (!Whole.ContainsKey(t.L)) Whole[t.L] = false; }
            else Shutting[t.C] = (t.Slots[0], GameTime.missionElapsedTime + delay);
        }

        // ---- one hatch over a whole launcher ----

        private static readonly Dictionary<WeaponSystemLauncher, bool> Whole = new Dictionary<WeaponSystemLauncher, bool>();      // true: to be kept open, false: to be shut
        private static bool _shutting;

        /// <summary>May the game shut the hatch of this launcher?</summary>
        public static bool MayShut(WeaponSystem w) { return _shutting || Whole.Count == 0 || !(w is WeaponSystemLauncher l) || !Whole.TryGetValue(l, out bool open) || !open; }

        private static void MoveWhole(HashSet<Tube> wanted)
        {
            foreach (WeaponSystemLauncher l in Whole.Keys.ToList()) Whole[l] = false;
            foreach (Tube t in wanted.Where(t => t.ByLauncher))
            {
                Whole[t.L] = true;
                if (t.L._systemState == WeaponSystem.SystemState.SystemClosed && !t.L.Inoperable.Value && SubTubes.IsWet(t)) t.L.openSystem();
            }
            foreach (WeaponSystemLauncher l in Whole.Where(w => !w.Value).Select(w => w.Key).ToList())
            {
                if (l._baseObject == null || l._systemState == WeaponSystem.SystemState.SystemClosed || l._systemState == WeaponSystem.SystemState.ClosingSystem) { Whole.Remove(l); continue; }
                if (l._systemState != WeaponSystem.SystemState.SystemOpen || l._executingEngageTask || GameTime.missionElapsedTime - l._lastLaunchTime < 4) continue;
                _shutting = true;
                try { l.closeSystem(0); } finally { _shutting = false; }
                Whole.Remove(l);      // once: asked again each frame it would begin anew and never move
            }
        }

        private static void ShutLeftOpen(HashSet<Tube> wanted)
        {
            if (Shutting.Count == 0) return;
            double now = GameTime.missionElapsedTime;
            foreach (var kv in Shutting.ToList())
            {
                WeaponContainer c = kv.Key;
                Tube t = kv.Value.t;
                if (t.L._baseObject == null || wanted.Contains(t) || !IsOpen(t) && !IsMoving(t)) { Shutting.Remove(c); continue; }
                if (now < kv.Value.due || Held.ContainsKey(c) || Launching(t.L) || c._playCloseAnimation) continue;
                if (c._playOpenAnimation) { c.update(); continue; }
                if (LidHeldByNeighbour(t)) { Forget(c); continue; }
                if (Neighbours(t).Any(n => n.C._playCloseAnimation)) { Forget(c); continue; }
                c._triggerCloseAnimation = false;
                c.closeHatches();
            }
        }

        /// <summary>The launcher is about to fire: its hatches are the game's business.</summary>
        private static bool Launching(WeaponSystemLauncher l)
        {
            return l._executingEngageTask && l._engageState >= WeaponSystem.EngageState.OpeningHatches && l._engageState <= WeaponSystem.EngageState.Launch;
        }

        public static void Tick()
        {
            HashSet<Tube> wanted = Fire.WantedOpen();
            MoveWhole(wanted);
            wanted.RemoveWhere(t => t.ByLauncher);
            ShutLeftOpen(wanted);
            foreach (Tube t in wanted)
            {
                if (!Held.TryGetValue(t.C, out Hold h)) Held[t.C] = h = new Hold { T = t };
                h.Leaving = false;
            }
            if (Held.Count == 0) return;
            foreach (Hold h in Held.Values.ToList())
            {
                if (h.T.L._baseObject == null) { Held.Remove(h.T.C); continue; }
                if (!wanted.Contains(h.T)) h.Leaving = true;
                Step(h);
            }
        }

        private static void Step(Hold h)
        {
            WeaponContainer c = h.T.C;
            if (h.Leaving)
            {
                if (c._playOpenAnimation) { c.update(); if (c._playOpenAnimation) return; }
                Held.Remove(c);
                Restore(h);
                if (!c._areHatchesOpen) return;
                if (LidHeldByNeighbour(h.T)) Forget(c);
                else c.closeHatches();
                return;
            }

            if (c._areHatchesOpen)
            {
                if (c._playCloseAnimation) return;   // let it shut first, then open again
                c._triggerCloseAnimation = false;
                foreach (Tube n in Neighbours(h.T)) if (!Held.ContainsKey(n.C) && !n.C._playCloseAnimation) Forget(n.C);
                return;
            }
            if (c._playOpenAnimation) { c.update(); return; }

            if (!SubTubes.IsWet(h.T) || !Covers.IsOpen(h.T)) return;      // stays shut until the player has flooded the tube, and under an outer cover
            bool lidOpen = false;
            foreach (Tube n in Neighbours(h.T))
            {
                if (n.C._playOpenAnimation || n.C._playCloseAnimation) return;   // the shared lid is moving
                lidOpen |= n.C._areHatchesOpen;
            }
            Swap(h);
            if (lidOpen) MarkOpen(c);
            else { c.openHatches(); c.update(); }
        }

        private static IEnumerable<Tube> Neighbours(Tube t) { return t.Cell.Tubes.Where(n => n.C != t.C && n == n.Slots[0]); }
        private static bool LidHeldByNeighbour(Tube t) { return Neighbours(t).Any(n => Holds(n.C)); }

        private static void Forget(WeaponContainer c)
        {
            c._areHatchesOpen = false;
            c._triggerCloseAnimation = false;
        }

        private static void MarkOpen(WeaponContainer c)
        {
            ShowWeapons.Invoke(c, new object[] { true });
            c._areHatchesOpen = true;
        }

        /// <summary>Split the open animation into the lid and the rest. An animation that never names the lid is left whole.</summary>
        private static void Split(WeaponContainer c, out ObjectCodeAnimation lid, out ObjectCodeAnimation rest)
        {
            lid = rest = null;
            ObjectCodeAnimation a = c._openAnimation;
            if (a == null || !a._sequences.Any(s => c._hatches.Contains(s._animObject)) || a._sequences.All(s => c._hatches.Contains(s._animObject))) return;
            lid = new ObjectCodeAnimation(a);
            lid._sequences.RemoveAll(s => !c._hatches.Contains(s._animObject));
            rest = new ObjectCodeAnimation(a);
            rest._sequences.RemoveAll(s => c._hatches.Contains(s._animObject));
        }

        private static void Swap(Hold h)
        {
            if (h.Swapped) return;
            Split(h.T.C, out ObjectCodeAnimation lid, out ObjectCodeAnimation rest);
            if (lid == null) return;
            h.Original = h.T.C._openAnimation;
            h.Burst = rest;
            h.T.C._openAnimation = lid;
            h.Swapped = true;
        }

        private static void Restore(Hold h)
        {
            if (!h.Swapped) return;
            h.T.C._openAnimation = h.Original;
            h.Swapped = false;
        }

        // ---- called from the patches ----

        /// <summary>A round left this tube: burst its dome and hand the lid back to the game, which shuts it.</summary>
        public static void Launched(WeaponContainer c, bool leftTheTube)
        {
            if (Held.TryGetValue(c, out Hold h))
            {
                if (leftTheTube && h.Burst != null) { h.Burst.setOpenState(); h.Burst = null; }
                if (!Fire.WantedOpen().Contains(h.T)) { Held.Remove(c); Restore(h); Shut(h.T, 4); }
            }
            else if (BurstAtLaunch.TryGetValue(c, out ObjectCodeAnimation burst))
            {
                BurstAtLaunch.Remove(c);
                if (leftTheTube) burst.setOpenState();
            }
        }

        /// <summary>The game wants to shut this hatch. False: leave it.</summary>
        public static bool AllowClose(WeaponContainer c)
        {
            if (Held.Count == 0) return true;
            if (Held.ContainsKey(c)) return false;
            Tube t = TubeOf(c);
            if (t == null || !LidHeldByNeighbour(t)) return true;
            Forget(c);
            return false;
        }

        /// <summary>The ship itself is about to fire from a tube whose shared lid the menu already holds open.</summary>
        public static void BeforeGameOpens(WeaponContainer c)
        {
            if (Held.Count == 0 || c._areHatchesOpen || c._playOpenAnimation || c._playCloseAnimation || Held.ContainsKey(c)) return;
            Tube t = TubeOf(c);
            if (t == null || !Neighbours(t).Any(n => Holds(n.C) && IsOpen(n))) return;
            Split(c, out _, out ObjectCodeAnimation rest);
            if (rest != null) BurstAtLaunch[c] = rest;
            MarkOpen(c);
        }

        private static Tube TubeOf(WeaponContainer c)
        {
            return Ship.Of(c._weaponSystem?._baseObject)?.Find(c);
        }
    }
}
