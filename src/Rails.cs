using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using SeaPower;

namespace VlsCellMenu
{
    /// <summary>A launcher with rails on an arm, fed from a magazine: what the player wants on the rails, and what the ship may do with it by itself. Hold stands for Manual.</summary>
    internal sealed class Arm
    {
        public ObjectBase Unit;
        public WeaponSystemLauncher L;
        public DefenseMode Mode = DefenseMode.Automatic;
        /// <summary>The player wants this type on the rails; null when that is done.</summary>
        public string Wanted;
        public bool Unloading;
        /// <summary>The player loaded what is on the rails: it stays there on Automatic too, until the ship needs something else.</summary>
        public bool Kept;
        /// <summary>The ship's record of these launchers: the player's word on a target holds for all its arm launchers.</summary>
        public Ship Deck;
        /// <summary>Targets this launcher gave up because the player wanted something else on its rails.</summary>
        public readonly HashSet<ObjectBase> Dropped = new HashSet<ObjectBase>();
        /// <summary>For a launcher that hides below deck: the player wants it up.</summary>
        public bool Raised;
        internal bool Lowering, Closed;
        public bool PopsUp { get { return L._openSystemAnimation != null; } }
        internal bool Started;
        internal double Since, Asked = -100;

        public int Loaded { get { return L._containers.Sum(c => c._weapons.Count); } }
        public string OnRails { get { return L._containers.SelectMany(c => c._weapons).Select(w => w._ap._ammunitionFileName).FirstOrDefault(); } }
        /// <summary>The loading gear is at work.</summary>
        public bool Moving { get { return L._state != WeaponSystemLauncher.State.Idle || Wanted != null || Unloading; } }

        /// <summary>On Semi-Automatic: the target the ship has the rails trained on and may not fire at yet.</summary>
        public ObjectBase Waiting
        {
            get { return Mode == DefenseMode.SemiAutomatic && L._executingEngageTask && L._isAutoEngaging && Fire.Current(L) == null && L._targetObject != null && !Deck.Released.Contains(L._targetObject) ? L._targetObject : null; }
        }

        /// <summary>May the ship engage this target with it by itself?</summary>
        public bool Allows(ObjectBase target) { return Mode != DefenseMode.Hold && Wanted == null && !Unloading && (target == null || !Dropped.Contains(target) && !Ceased.Holds(Unit, Kind.Arms, target) && (Mode != DefenseMode.SemiAutomatic || !Deck.Declined.Contains(target))); }
    }

    internal static class Rails
    {
        private static readonly Dictionary<WeaponSystemLauncher, Arm> All = new Dictionary<WeaponSystemLauncher, Arm>();
        private static readonly FieldInfo Down = F("_triggerShutDown"), Asleep = F("_isSleeping"), TopUp = F("_sameTypeTopUp"), LoadNext = F("_topUpAfterReload"), Discarding = F("_failedUnloadPending"), Used = AccessTools.Field(typeof(WeaponSystem), "_lastUsageTime");
        private static bool _lowering;
        private static FieldInfo F(string n) { return AccessTools.Field(typeof(WeaponSystemLauncher), n); }

        public static bool Found { get { return Down != null && Asleep != null && TopUp != null && LoadNext != null && Used != null && Discarding != null; } }

        /// <summary>One to four missiles on something that turns, with more of them below deck.</summary>
        public static bool IsArm(WeaponSystemLauncher l)
        {
            return l != null && l._weaponType == WeaponSystem.WeaponType.Missile && l._vwp != null && l._vwp._isMountRotatable && !l._vwp._perContainerReload && l._vwp._associatedMagazine != null
                && l._containers != null && l._containers.Count > 0 && l._containers.Sum(Face.Room) <= 4 && !Ship.IsVls(l);
        }

        /// <summary>Null for launchers of other kinds and for other sides' ships.</summary>
        public static Arm Of(WeaponSystem w)
        {
            if (!(w is WeaponSystemLauncher l)) return null;
            if (All.TryGetValue(l, out Arm a)) return a == null || !a.Unit.IsPlayerObject ? null : a;
            ObjectBase unit = l._baseObject;
            if (unit == null || !(unit is Vessel || unit is Submarine)) return null;
            Ship deck = IsArm(l) ? Ship.Holding(l) : null;
            All[l] = a = deck != null ? new Arm { Unit = unit, L = l, Deck = deck } : null;
            return a == null || !unit.IsPlayerObject ? null : a;
        }

        // ---- the player's buttons ----

        /// <summary>Put this type on the rails, after what is there has gone back below.</summary>
        public static void Load(Arm a, string ammo)
        {
            if (a.OnRails == ammo && !HasRoom(a, ammo)) { a.Wanted = null; return; }
            Drop(a);
            a.Wanted = ammo;
            a.Unloading = a.Started = false;
            a.Since = GameTime.missionElapsedTime;
        }

        public static void Unload(Arm a)
        {
            a.Wanted = null;
            if (a.Loaded == 0 && !a.Moving) return;
            Drop(a);
            a.Unloading = true;
            a.Started = false;
            a.Since = GameTime.missionElapsedTime;
        }

        /// <summary>The player's hand on the loading gear comes before what the ship is doing with it.</summary>
        private static void Drop(Arm a)
        {
            if (!a.L._executingEngageTask || a.L._cantInterruptEngage) return;
            if (a.L._isAutoEngaging) { if (a.L._targetObject != null && a.Mode == DefenseMode.SemiAutomatic) a.Dropped.Add(a.L._targetObject); a.L.EndEngageTask(); }
        }

        public static void Set(Arm a, DefenseMode mode)
        {
            a.Mode = mode;
            Ceased.Lift(a.Unit, Kind.Arms);
            a.Dropped.Clear();
            a.Deck.Declined.Clear();
            if (!a.Deck.Arms.Any(l => l != a.L && Of(l)?.Mode == DefenseMode.SemiAutomatic)) a.Deck.ForgetPermissions();
            a.Kept = false;
            StopForbidden(a);
            Volley.ModeChanged(a.Deck);
        }

        /// <summary>Good for all arm launchers of the ship, and for every salvo at this target.</summary>
        public static void Release(Arm a, ObjectBase target) { a.Deck.Permit(target, true); }

        /// <summary>Not at this one: the ship turns to something else.</summary>
        public static void Decline(Arm a, ObjectBase target)
        {
            if (target == null) return;
            a.Deck.Permit(target, false);
            foreach (WeaponSystemLauncher l in a.Deck.Arms) if (Of(l) is Arm other) StopForbidden(other);
        }

        private static void StopForbidden(Arm a)
        {
            WeaponSystemLauncher l = a.L;
            if (l._executingEngageTask && l._isAutoEngaging && Fire.Current(l) == null && !l._cantInterruptEngage && !a.Allows(l._targetObject)) l.EndEngageTask();
        }

        private static bool HasRoom(Arm a, string ammo)
        {
            Ammunition m = Below(a, ammo);
            return m != null && a.L._containers.Any(c => c.LoadableCount(m) > 0);
        }

        /// <summary>This type, if the magazine has any left.</summary>
        private static Ammunition Below(Arm a, string ammo) { return a.L._vwp._associatedMagazine._ammunitionList.Find(m => m._ap._ammunitionFileName == ammo && m._ap._magazineAmmoCount > 0); }

        /// <summary>Up on deck without firing, or back below.</summary>
        public static void Raise(Arm a, bool up)
        {
            a.Raised = up;
            a.Lowering = !up;
            a.Closed = false;
            Lift(a);
        }

        private static void Lift(Arm a)
        {
            WeaponSystemLauncher l = a.L;
            if (!a.PopsUp || !a.Raised && !a.Lowering || l.Inoperable.Value) return;
            if (a.Lowering && (l._executingEngageTask || l._systemState == WeaponSystem.SystemState.SystemClosed)) { a.Lowering = false; return; }
            // the loading gear moves it by itself
            if (l._executingEngageTask || l._isReloading || l._isOffline || l._state != WeaponSystemLauncher.State.Idle || (bool)Down.GetValue(l)) return;
            if (a.Raised) { if (l._systemState == WeaponSystem.SystemState.SystemClosed) l.openSystem(); return; }
            if (a.Closed || l._systemState != WeaponSystem.SystemState.SystemOpen) return;
            if (!l._isInRestPosition) { Used.SetValue(l, -1000.0); return; }      // turns back first
            a.Closed = _lowering = true;
            try { l.closeSystem(0f); } finally { _lowering = false; }
        }

        /// <summary>The game lowers a launcher that has been idle for a while. Not one the player has raised, unless to load it.</summary>
        public static bool MayLower(WeaponSystem w)
        {
            if (_lowering || !(w is WeaponSystemLauncher l) || l._openSystemAnimation == null || l._state != WeaponSystemLauncher.State.Idle) return true;
            Arm a = Of(l);
            if (a == null || !a.Raised) return true;
            Asleep.SetValue(l, true);
            return false;
        }

        // ---- each frame ----

        public static void Tick()
        {
            foreach (WeaponSystemLauncher dead in All.Keys.Where(l => l._baseObject == null || l._baseObject.IsDestroyed).ToList()) All.Remove(dead);
            foreach (Arm a in All.Values.Where(a => a != null && a.Unit.IsPlayerObject).ToList())
            {
                a.Dropped.RemoveWhere(t => t == null || t.IsDestroyed);
                if (a.Loaded == 0 && !a.Moving) a.Kept = false;
                StopForbidden(a);
                Step(a);
                Lift(a);
            }
        }

        private static void Step(Arm a)
        {
            WeaponSystemLauncher l = a.L;
            if (a.Wanted == null && !a.Unloading || l.Inoperable.Value) return;
            bool idle = l._state == WeaponSystemLauncher.State.Idle, down = (bool)Down.GetValue(l), next = (bool)LoadNext.GetValue(l);
            if (a.Started)
            {
                Used.SetValue(l, GameTime.missionElapsedTime);      // else the arm turns back to its place of rest half way
                if (a.Wanted != null)
                {
                    // the game loads whatever the last engagement asked for: see that it is still this
                    if (!l._executingEngageTask && Below(a, a.Wanted) is Ammunition m) l._ammoForEngage = m;
                    if (!idle || next) return;
                    if (a.OnRails == a.Wanted) { a.Kept = true; a.Wanted = null; }
                    else if (Below(a, a.Wanted) == null) a.Wanted = null;
                    else a.Started = false;       // the ship came in between
                    return;
                }
                if (down || !idle) return;
                a.Unloading = false;
                return;
            }
            // wait for the shot, the reload or the unloading under way
            if (l._executingEngageTask || !idle || down || next || l._isOffline || (bool)Discarding.GetValue(l)) return;
            if (a.Unloading)
            {
                if (a.Loaded == 0) { a.Unloading = false; return; }
                Down.SetValue(l, true);
                a.Started = true;
                return;
            }
            Ammunition ammo = Below(a, a.Wanted);
            if (ammo == null) { a.Wanted = null; return; }
            l._ammoForEngage = ammo;
            TopUp.SetValue(l, a.OnRails == a.Wanted);
            // after a shot the arm is already going through its reload time: load at the end of that
            if (!l._isReloading) l.StartReload();
            LoadNext.SetValue(l, true);
            Asleep.SetValue(l, false);
            a.Started = true;
        }

        // ---- asked by the patches ----

        /// <summary>The game sends a round back below when the launcher has been idle for a moment. Not when it is to stay.</summary>
        public static bool MayUnload(WeaponSystemLauncher l)
        {
            Arm a = Of(l);
            if (a == null || a.Unloading || a.Mode == DefenseMode.Automatic && !a.Kept && !a.Raised || l._state != WeaponSystemLauncher.State.Idle) return true;
            Down.SetValue(l, false);
            Asleep.SetValue(l, true);
            return false;
        }

        private static WeaponSystemLauncher _launching;
        public static void Launching(WeaponSystemLauncher l) { _launching = l; }

        /// <summary>On Manual nothing goes on the rails by itself, neither after a shot nor to be ready for one.</summary>
        public static bool MayLoad(WeaponSystemLauncher l)
        {
            Arm a = Of(l);
            if (a == null || a.Mode != DefenseMode.Hold || a.Wanted != null || (bool)Discarding.GetValue(l)) return true;
            return _launching != l && l._executingEngageTask && !l._isAutoEngaging;
        }

        public static bool MayPrepare(WeaponSystemLauncher l) { Arm a = Of(l); return a == null || a.Mode != DefenseMode.Hold && !a.Moving; }

        /// <summary>The rails are trained on the target. On Semi-Automatic they stay so until the player gives permission.</summary>
        public static bool MayFire(WeaponSystemLauncher l)
        {
            Arm a = Of(l);
            ObjectBase t = a?.Waiting;
            if (t == null) return true;
            double now = GameTime.missionElapsedTime;
            if (now < a.Asked || now - a.Asked > 20) { a.Asked = now; Alert.Raise(a.Unit, Ciws.Name(l) + " is ready to fire: waiting for your permission"); }
            return false;
        }
    }
}
