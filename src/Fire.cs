using System;
using System.Collections.Generic;
using System.Linq;
using SeaPower;
using UnityEngine;

namespace VlsCellMenu
{
    internal enum ShotState { Ready, Assigned, Launched, Failed }

    internal sealed class Shot
    {
        public Tube T;
        public string Ammo;          // null: open the hatch only
        public ShotState State;
        public EngageTask Task;
        public int Tries;
        public double NotBefore;
        public string Note = "";
        /// <summary>Not the round in one tube, but any of this type the launcher has loaded or can load; the launcher may be exchanged for another of these.</summary>
        public List<Tube> Among;
        public bool FromStock { get { return Among != null; } }
        public bool Pending { get { return State == ShotState.Ready || State == ShotState.Assigned; } }
    }

    /// <summary>One line of the queue: a target and the tubes meant for it.</summary>
    internal sealed class Order
    {
        private static int _last;
        public readonly int No = ++_last;
        public Ship Ship;
        public Aim Target;
        public readonly List<Shot> Shots = new List<Shot>();
        public bool HatchesWanted, Firing;
        /// <summary>The player has pressed Fire: launch as soon as the hatches are open.</summary>
        public bool Armed;
        /// <summary>The ship's own, made on Automatic or to complete a salvo.</summary>
        public bool Auto;
        /// <summary>When it was made, or last launched something.</summary>
        public double Changed = GameTime.missionElapsedTime;
        public string Note = "";

        public IEnumerable<Shot> Pending { get { return Shots.Where(s => s.Pending); } }
        public bool HasRounds { get { return Pending.Any(s => s.Ammo != null); } }
        public bool HasHatches { get { return Pending.Any(s => s.T.HasHatch); } }
        /// <summary>Every missile can leave: cells without hatches always can.</summary>
        public bool HatchesOpen { get { return (HatchesWanted || !HasHatches) && Pending.Any() && Pending.All(s => Hatches.IsClear(s.T)); } }
        public bool CanFire { get { return !Firing && Target != null && !Target.Gone && HasRounds && HatchesOpen; } }
        public int LaunchedCount { get { return Shots.Count(s => s.State == ShotState.Launched); } }
        public int FailedCount { get { return Shots.Count(s => s.State == ShotState.Failed); } }
    }

    internal static class Fire
    {
        public static readonly List<Order> Queue = new List<Order>();
        private static readonly Dictionary<WeaponSystemLauncher, Shot> Active = new Dictionary<WeaponSystemLauncher, Shot>();
        private const int MaxTries = 6;

        // hatches opened by hand, without a target: no part of the queue. The first tube of each container.
        private static readonly HashSet<Tube> ByHand = new HashSet<Tube>();
        private static readonly Dictionary<ObjectBase, int> Shots = new Dictionary<ObjectBase, int>();

        public static bool IsByHand(Tube t) { return ByHand.Contains(t.Key); }

        public static void OpenByHand(IEnumerable<Tube> tubes, bool open)
        {
            foreach (Tube t in tubes.Where(t => t.HasHatch))
                if (open) ByHand.Add(t.Key);
                else if (ByHand.Remove(t.Key)) Hatches.Shut(t, 0);
        }

        /// <summary>Missiles that have left the player's VLS for this target.</summary>
        public static int FiredAt(ObjectBase target) { return target != null && Shots.TryGetValue(target, out int n) ? n : 0; }

        public static void Count(WeaponSystemLauncher l, WeaponContainer c, ObjectBase target)
        {
            if (target != null) Shots[target] = FiredAt(target) + 1;
            foreach (Tube t in ByHand.Where(t => t.C == c || t.ByLauncher && t.L == l).ToList()) ByHand.Remove(t);
        }

        /// <summary>True while this mod asks the game whether a launcher is usable, so its own reservations do not count.</summary>
        public static bool Asking;

        // ---- the player's buttons ----

        public static Order Add(Ship ship, Aim target, IEnumerable<KeyValuePair<Tube, string>> rounds, bool openHatches)
        {
            var o = new Order { Ship = ship, Target = target, HatchesWanted = openHatches };
            foreach (var r in rounds) o.Shots.Add(new Shot { T = r.Key, Ammo = r.Value });
            if (o.Shots.Count == 0) return null;
            Queue.Add(o);
            // from now on the order looks after these hatches; what stood open stays open
            foreach (Shot s in o.Shots) if (ByHand.Remove(s.T.Key)) o.HatchesWanted = true;
            return o;
        }

        /// <summary>An order for launchers outside the VLS: rounds picked in their tubes, and rounds still to be loaded.</summary>
        public const string HeldNote = "Held by Cease Fire";

        public static Order AddDeck(Ship deck, Aim target, IEnumerable<KeyValuePair<Tube, string>> rounds, IEnumerable<(List<Tube> among, string ammo, int n)> stock)
        {
            var o = new Order { Ship = deck, Target = target };
            foreach (var r in rounds) o.Shots.Add(new Shot { T = r.Key, Ammo = r.Value });
            foreach (var s in stock) for (int i = 0; i < s.n; i++) o.Shots.Add(new Shot { T = s.among[0], Ammo = s.ammo, Among = s.among });
            if (o.Shots.Count == 0) return null;
            foreach (Shot s in o.Shots) Ceased.Lift(deck.Unit, Ceased.KindOf(s.T.L), target.Unit);
            Queue.Add(o);
            return o;
        }

        /// <summary>Rounds of this type in this magazine that the queue has yet to load.</summary>
        public static int ReservedIn(WeaponMagazineSystem m, string ammo)
        {
            return Queue.Sum(o => o.Shots.Count(s => s.FromStock && s.Pending && s.Ammo == ammo && s.T.L._vwp._associatedMagazine == m));
        }

        public static void Shoot(Order o)
        {
            if (!o.CanFire) return;
            // a hatch opened without a target may sit over a round this target rules out
            foreach (Shot s in o.Pending) { s.Tries = 0; s.NotBefore = 0; s.Note = ""; }
            o.Note = "";
            o.Armed = false;
            o.Firing = true;
        }

        /// <summary>One press for the lot: open the hatches and launch once they are open.</summary>
        public static void ShootWhenOpen(Order o)
        {
            if (o.Firing || !o.HasRounds || o.Target == null || o.Target.Gone) return;
            o.HatchesWanted = true;
            o.Note = "";
            o.Armed = true;
            Shoot(o);
        }

        public static void Hold(Order o)
        {
            o.Firing = false;
            o.Armed = false;
            foreach (Shot s in o.Shots.Where(s => s.State == ShotState.Assigned).ToList()) Release(s, "");
        }

        public static void Remove(Order o)
        {
            Hold(o);
            Queue.Remove(o);
            foreach (Shot s in o.Shots) Hatches.Shut(s.T, 0);
        }

        public static void SetHatches(Order o, bool open)
        {
            o.HatchesWanted = open;
            if (!open) o.Armed = false;
            if (!open) foreach (Shot s in o.Shots) Hatches.Shut(s.T, 0);
        }

        /// <summary>One more cell for a queued order. Its hatch follows the others.</summary>
        public static bool AddCell(Order o, Tube t, string ammo)
        {
            if (o.Firing || o.Pending.Any(s => s.T == t)) return false;   // a cell added now would launch by itself
            o.Shots.Add(new Shot { T = t, Ammo = ammo });
            return true;
        }

        public static void DropCell(Order o, Shot s)
        {
            if (s.State == ShotState.Assigned) Release(s, "");
            if (!s.Pending) return;
            o.Shots.Remove(s);
            Hatches.Shut(s.T, 0);
        }

        /// <summary>Follows the game's own rules, also for which weapons may be sent to a bare position.</summary>
        public static bool Suits(Ship ship, string ammo, Aim target)
        {
            if (ammo == null || target == null) return false;
            if (!target.IsPoint) return target.Unit != null && ship.Unit.DoesAmmoMatchTarget(ammo, target.Unit, true);
            Ammunition a = ship.Unit.getAmmunitionByName(ammo);
            return a?._ap != null && !ship.Unit.DoesEngageRequiresTarget(a._ap) && !ship.Unit.CrewVisionBlocksAmmo(a._ap, null);
        }

        // ---- reservations ----

        /// <summary>Rounds of this type in this one tube that belong to the queue.</summary>
        public static int Reserved(Tube t, string ammo) { return Queue.Sum(o => o.Shots.Count(s => s.T == t && s.Ammo == ammo && s.Pending && !s.FromStock)); }

        /// <summary>Rounds of this type in this container that belong to the queue. Null counts every type.</summary>
        public static int Reserved(WeaponContainer c, string ammo)
        {
            int n = 0;
            foreach (Order o in Queue)
                foreach (Shot s in o.Shots)
                    if (s.T.C == c && s.Ammo != null && s.Pending && !s.FromStock && (ammo == null || s.Ammo == ammo)) n++;
            return n;
        }

        public static int Reserved(WeaponSystemLauncher l, string ammo)
        {
            int n = 0;
            foreach (Order o in Queue)
                foreach (Shot s in o.Shots)
                    if (s.T.L == l && s.Ammo == ammo && s.Pending) n++;
            return n;
        }

        /// <summary>May the ship's own fire control use this launcher, or are all its rounds spoken for?</summary>
        public static bool LeavesRoundsFor(WeaponSystem w, string ammo)
        {
            if (Queue.Count == 0 || !(w is WeaponSystemLauncher l)) return true;
            int mine = Reserved(l, ammo);
            return mine == 0 || Ship.Stock(l, ammo) > mine;
        }

        /// <summary>The first tube of every container whose hatch is to be open.</summary>
        public static HashSet<Tube> WantedOpen()
        {
            var set = new HashSet<Tube>();
            foreach (Order o in Queue)
                if (o.HatchesWanted)
                    foreach (Shot s in o.Shots)
                        if (s.Pending && s.T.HasHatch) set.Add(s.T.Key);
            foreach (Tube t in ByHand) set.Add(t);
            return set;
        }

        // ---- each frame ----

        public static void Tick()
        {
            Ship.Purge();
            for (int i = Queue.Count - 1; i >= 0; i--)
                if (Queue[i].Ship.Unit == null || Queue[i].Ship.Unit.IsDestroyed) Queue.RemoveAt(i);
            foreach (WeaponSystemLauncher l in Active.Keys.Where(l => l._baseObject == null || l._baseObject.IsDestroyed).ToList()) Active.Remove(l);
            foreach (var a in Active.Where(a => a.Value.State != ShotState.Assigned && a.Key._takenEngageTask != a.Value.Task).ToList()) Active.Remove(a.Key);
            ByHand.RemoveWhere(t => t.L == null || t.L._baseObject == null || t.L._baseObject.IsDestroyed);
            foreach (ObjectBase dead in Shots.Keys.Where(u => u == null || u.IsDestroyed).ToList()) Shots.Remove(dead);
            // a destroyed target takes its order with it; the hatches shut
            foreach (Order o in Queue.Where(o => o.Target != null && o.Target.Gone).ToList()) Remove(o);
            double now = GameTime.missionElapsedTime;
            Queue.RemoveAll(o => o.Ship.IsDeck && !o.Pending.Any() && now - o.Changed > 20);
            if (Queue.Count == 0) return;

            foreach (Order o in Queue)
            {
                foreach (Shot s in o.Shots)
                {
                    if (s.State == ShotState.Assigned) Watch(s, now);
                    else if (s.State == ShotState.Ready && (s.FromStock ? s.Among.All(t => t.L.Inoperable.Value) : s.T.L.Inoperable.Value)) { s.State = ShotState.Failed; s.Note = "launcher damaged"; }
                }
                if (o.Armed && !o.HasRounds) o.Armed = false;
                if (o.Armed) Shoot(o);
                if (!o.Firing) continue;
                foreach (Shot s in o.Shots) if (s.State == ShotState.Ready && s.Ammo != null && now >= s.NotBefore) TryAssign(o, s, now);
                if (!o.HasRounds) o.Firing = false;
            }
        }

        private static void Watch(Shot s, double now)
        {
            WeaponSystemLauncher l = s.T.L;
            if (l._executingEngageTask && l._takenEngageTask == s.Task) { s.Note = (s.FromStock ? null : SubTubes.Waits(s.T)) ?? Turn(l) ?? (Gear.IsLoading(l, s.Ammo) && l.getLoadedAmmoCount(s.Ammo) == 0 ? "loading a tube" : Words(l)); return; }
            Active.Remove(l);          // the game broke the engagement off
            s.Task = null;
            s.State = ShotState.Ready;
            s.NotBefore = now + 2;
            if (++s.Tries >= MaxTries) { s.State = ShotState.Failed; s.Note = "not launched: " + (s.Note == "" ? "broken off by the game" : s.Note); }
        }

        private static void TryAssign(Order o, Shot s, double now)
        {
            ObjectBase unit = o.Ship.Unit, target = o.Target.Unit;   // null: a position
            if (s.FromStock) s.T = Loader(s, target);
            WeaponSystemLauncher l = s.T.L;
            if (Active.ContainsKey(l)) { s.Note = "waiting for its launcher"; return; }
            if (s.FromStock ? Ship.Stock(l, s.Ammo) == 0 : s.T.Count(s.Ammo) == 0) { s.State = ShotState.Failed; s.Note = s.FromStock ? "none left" : o.Ship.IsDeck ? "tube is empty" : "cell is empty"; return; }
            if (!Suits(o.Ship, s.Ammo, o.Target)) { s.State = ShotState.Failed; s.Note = "cannot engage this target"; return; }
            string tube = s.FromStock ? null : SubTubes.Waits(s.T);
            if (tube != null) { s.Note = tube; s.NotBefore = now + 0.25; return; }
            if (l._isOffline) { s.Note = "launcher switched off"; return; }
            string turn = Turn(l);
            if (turn != null) { s.Note = turn; s.NotBefore = now + 0.25; return; }
            if (target != null && target._taskforce != unit._taskforce && target.GetMapVehicle(unit._taskforce) == null) { s.Note = "track lost"; s.NotBefore = now + 1; return; }
            if (l._executingEngageTask)
            {
                // the player's order goes before the ship's own, unless that round is already on its way out
                if (o.Auto || !l._isAutoEngaging || l._cantInterruptEngage) { s.Note = "waiting for its launcher"; return; }
                l.ReturnEngageTask();
            }
            if (!CanUse(l, s.Ammo, target)) { s.Note = l.IsTubeHoldingWire() ? "tube is guiding a torpedo" : l._isReloading ? Reload.Text(l, "launcher reloading") : "launcher not ready"; s.NotBefore = now + 0.5; return; }
            s.Task = Engage(l, unit, s.Ammo, o.Target, now);
            s.State = ShotState.Assigned;
            s.Note = "";
            Active[l] = s;
        }

        /// <summary>A submarine sends its missiles off one after the other: how long this launcher has to wait, or null.</summary>
        private static string Turn(WeaponSystemLauncher l)
        {
            double left = Pace.Left(l);
            return left > 0 ? "next launch in " + Reload.Clock(left) : null;
        }

        /// <summary>The launcher to take the round from: one that is free, best with such a round loaded, else an empty one, and rather not one whose loaded rounds are meant for another order.</summary>
        private static Tube Loader(Shot s, ObjectBase target)
        {
            Tube best = s.T;
            int rank = int.MaxValue;
            foreach (Tube t in s.Among)
            {
                WeaponSystemLauncher l = t.L;
                if (l.Inoperable.Value || Ship.Stock(l, s.Ammo) == 0) continue;
                int promised = l._containers.Sum(c => Reserved(c, null)), here = l.getLoadedAmmoCount(s.Ammo) - l._containers.Sum(c => Reserved(c, s.Ammo));
                bool free = !Active.ContainsKey(l) && !l._isOffline && !l._executingEngageTask && CanUse(l, s.Ammo, target);
                int r = (free ? 0 : 10) + (here > 0 ? 0 : promised > 0 ? 5 : l._containers.All(c => c._weapons.Count == 0) ? 1 : 2);
                if (r < rank) { rank = r; best = t; }
            }
            return best;
        }

        /// <summary>Hand the launcher an engagement the way the ship's own queue does, but for this launcher only.</summary>
        /// <param name="own">the ship's decision, not the player's</param>
        public static EngageTask Engage(WeaponSystemLauncher l, ObjectBase unit, string ammo, Aim aim, double now, bool own = false)
        {
            ObjectBase target = aim.Unit;
            var task = aim.IsPoint ? new EngageTask(ammo, aim.Point.ToUnity(), unit, 1) : new EngageTask(ammo, target, unit, 1, unit.GetEngagePriority(target));
            AmmunitionParameters ap = task._ammunition._ap;

            bool illuminate = ap.GuidanceTypeForTarget(target) == AmmunitionParameters.GuidanceType.SemiActiveRadarHoming
                || ap._midCourseCorrection == AmmunitionParameters.MidCourseCorrection.RadioCommand;
            if (illuminate)
                foreach (SensorSystem radar in l._vwp._associatedSearchSensors)
                {
                    if (!radar.IsOn.Value && !radar._wasSetOn) radar.Enable(allowMessage: true, turnOffAfterEngage: true);
                    radar._turnOffTime = now + 20.0;
                }

            l._takenEngageTask = task;
            l._ammoForEngage = task._ammunition;
            l._engageTaskPriority = task._priority;
            l._ignoreIfUndetected = task._ignoreIfUndetected;
            l._isTargetObjectRequired = task._isTargetObjectRequired;
            l._alignmentUID = task._uid;
            l._targetObject = target;
            l._currentTargetPoint = task._curentTargetPoint;
            l._targetPosition = task.TargetPosition;
            l._offsetVector = Vector3.zero;
            l._isAutoEngaging = own;
            l._engageStartTime = now;
            l._engageDelay = 0f;
            l._executingEngageTask = true;

            if (!l._vwp._engageOnlyInsideArc && !(unit is LandUnit))
            {
                unit.ClearPrepAlignment();
                unit._alignmentTasks.Add(new AlignUnitToTarget(unit, task, l) { _firingArcs = l._vwp._firingArcs });
            }

            return task;
        }

        /// <summary>The game's own word on whether the launcher can take an engagement now, apart from this mod's reservations.</summary>
        public static bool CanUse(WeaponSystemLauncher l, string ammo, ObjectBase target)
        {
            Asking = true;
            try { return WeaponSelector.isWeaponSystemUsable(l, ammo, target, ignoreSensors: true); }
            finally { Asking = false; }
        }

        private static void Release(Shot s, string note)
        {
            WeaponSystemLauncher l = s.T.L;
            if (l._executingEngageTask && l._takenEngageTask == s.Task) l.EndEngageTask();
            Active.Remove(l);
            s.Task = null;
            s.State = ShotState.Ready;
            s.Note = note;
        }

        // ---- called from the patches ----

        /// <summary>The shot this launcher is working on for the queue, or null.</summary>
        public static Shot Current(WeaponSystemLauncher l)
        {
            return Active.Count > 0 && Active.TryGetValue(l, out Shot s) && l._takenEngageTask != null && l._takenEngageTask == s.Task ? s : null;
        }

        public static void Fired(WeaponSystemLauncher l, int container, bool left, bool dud)
        {
            Shot s = Current(l);
            if (s == null || s.State != ShotState.Assigned || (!left && !dud)) return;
            s.State = left ? ShotState.Launched : ShotState.Failed;
            s.Note = left ? "" : "misfire";
            Order o = Queue.Find(q => q.Shots.Contains(s));
            if (o != null) o.Changed = GameTime.missionElapsedTime;
            if (left) Active.Remove(l);
        }

        /// <summary>The player ordered this ship to cease fire: keep the hatches as they are, stop launching.</summary>
        public static void CeaseFire(ObjectBase unit)
        {
            foreach (Order o in Queue.ToList())
                if (o.Ship.Unit == unit && o.Auto) { Volley.Decline(o); Remove(o); }
                else if (o.Ship.Unit == unit && (o.Firing || o.Armed)) { Hold(o); o.Note = HeldNote; }
        }

        private static string Words(WeaponSystemLauncher l)
        {
            switch (l._engageState)
            {
                case WeaponSystem.EngageState.TargetTooFar:
                case WeaponSystem.EngageState.TargetTooFarToOpenSystem: return "target too far";
                case WeaponSystem.EngageState.TargetTooClose: return "target too close";
                case WeaponSystem.EngageState.NoLOSToTarget: return "no line of sight";
                case WeaponSystem.EngageState.TargetIsBeyondFCRHorizon:
                case WeaponSystem.EngageState.TargetIsNotDetectableByFCR: return "fire control cannot see the target";
                case WeaponSystem.EngageState.TargetIsNotDetectableBySearchSensor: return "search radar cannot see the target";
                case WeaponSystem.EngageState.TargetIsNotInFiringArcs:
                case WeaponSystem.EngageState.TargetIsNotInVerticalArc: return "target outside the firing arc";
                case WeaponSystem.EngageState.PrelaunchSensorAlignment:
                case WeaponSystem.EngageState.PrelaunchSensorCheck: return "aligning fire control";
                case WeaponSystem.EngageState.CheckingAbort: return "waiting for a fire-control channel";
                case WeaponSystem.EngageState.AligningLauncher:
                case WeaponSystem.EngageState.WarmingUp: return "working out the solution";
                default: return "launching";
            }
        }
    }
}
