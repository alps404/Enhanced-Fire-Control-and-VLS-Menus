using System;
using System.Collections.Generic;
using System.Linq;
using SeaPower;

namespace VlsCellMenu
{
    internal enum Against { Both, Air, Surface }

    /// <summary>One naval gun: what it may be used against, and whether the ship may fire it by itself.</summary>
    internal sealed class Gun
    {
        public ObjectBase Unit;
        public WeaponSystemGun G;
        public DefenseMode Mode = DefenseMode.Automatic;
        public Against Use = Against.Both;
        public readonly HashSet<ObjectBase> Released = new HashSet<ObjectBase>(), Declined = new HashSet<ObjectBase>();
        internal double Asked = -100;

        /// <summary>The engagement under way is the ship's own idea. The game marks only the first of several guns that fire together, so ask the task.</summary>
        public bool IsOwn { get { return G._takenEngageTask != null ? G._takenEngageTask._isAutoAttack : G._isAutoEngaging; } }

        /// <summary>The player has not ruled this kind of target out. Holds for the player's orders too.</summary>
        public bool Fits(ObjectBase target) { return target == null || Use == Against.Both || target.isAirTarget() == (Use == Against.Air); }

        /// <summary>May the ship engage it with this gun by itself?</summary>
        public bool Allows(ObjectBase target) { return Mode != DefenseMode.Hold && Fits(target) && (target == null || !Declined.Contains(target) && !Ceased.Holds(Unit, Kind.Guns, target)); }

        /// <summary>On Semi-Automatic: the target the gun follows and may not fire at yet.</summary>
        public ObjectBase Waiting
        {
            get { return Mode == DefenseMode.SemiAutomatic && G._executingEngageTask && G._targetObject != null && IsOwn && !Released.Contains(G._targetObject) ? G._targetObject : null; }
        }
    }

    /// <summary>The guns of the player's ships, apart from the close-in weapons.</summary>
    internal static class Guns
    {
        private static readonly Dictionary<ObjectBase, List<Gun>> All = new Dictionary<ObjectBase, List<Gun>>();

        public static List<Gun> Of(ObjectBase unit)
        {
            if (unit == null || unit._obp?._weaponSystems == null || !(unit is Vessel || unit is Submarine)) return null;
            if (!All.TryGetValue(unit, out List<Gun> list))
                All[unit] = list = unit._obp._weaponSystems.OfType<WeaponSystemGun>().Where(g => g._vwp != null).Select(g => new Gun { Unit = unit, G = g }).ToList();
            return list;
        }

        /// <summary>Null for weapons of other kinds and for other sides' ships.</summary>
        public static Gun Of(WeaponSystem w)
        {
            ObjectBase unit = w is WeaponSystemGun ? w._baseObject : null;
            return unit == null || !unit.IsPlayerObject ? null : Of(unit)?.Find(g => g.G == w);
        }

        // ---- the player's buttons ----

        public static void Set(Gun g, DefenseMode mode)
        {
            g.Mode = mode;
            Ceased.Lift(g.Unit, Kind.Guns);
            g.Released.Clear();
            g.Declined.Clear();
            StopForbidden(g);
        }

        public static void Set(Gun g, Against use) { g.Use = use; StopForbidden(g); }

        public static void Release(Gun g, ObjectBase target) { if (target == null) return; g.Released.Add(target); Ceased.Lift(g.Unit, Kind.Guns, target); }

        /// <summary>Stop, and leave this target alone until the switch is turned or the player orders fire at it.</summary>
        public static void Cease(Gun g, ObjectBase target)
        {
            if (target != null) { g.Released.Remove(target); g.Declined.Add(target); }
            if (!g.G._executingEngageTask) return;
            EngageTask t = g.G._takenEngageTask;
            if (t != null && !t._isAutoAttack) g.Unit.RemoveEngageTask(t);
            g.G.EndEngageTask();
        }

        /// <summary>The type to use against this target: one made for it before one that will do, then the longest reach. Null when nothing fits or reaches.</summary>
        public static string RoundFor(Gun g, ObjectBase target)
        {
            if (target == null) return null;
            string best = null;
            float reach = -1;
            bool second = true;
            float d = Describe.Distance(g.Unit, new Aim(target));
            foreach (string name in Rounds(g).Where(r => r.count > 0).Select(r => r.name))
            {
                Ammunition a = g.Unit.getAmmunitionByName(name);
                if (a?._ap == null || !g.Unit.DoesAmmoMatchTarget(name, target, out bool other)) continue;
                float r = g.Unit.GetMaxEngagementRanges(target, a, requireOpenSensorChannel: false).KinematicRange;
                if (d > r || d < a._ap._launchRangesInUnity.x || other && !second || other == second && r <= reach) continue;
                best = name; reach = r; second = other;
            }
            return best;
        }

        public static List<(string name, int count)> Rounds(Gun g)
        {
            WeaponMagazineSystem m = g.G._vwp._associatedMagazine;
            if (m != null) return m._ammunitionList.Select(a => (a._ap._ammunitionFileName, a._ap._magazineAmmoCount)).ToList();
            string one = g.G._ammoForEngage?._ap?._ammunitionFileName;
            return one == null ? new List<(string, int)>() : new List<(string, int)> { (one, g.G.getLoadedAmmoCount(one)) };
        }

        public static bool CanFire(Gun g, ObjectBase target)
        {
            return target != null && !target.IsDestroyed && !g.G.Inoperable.Value && !g.G._isOffline && g.Fits(target) && (!g.G._vwp._engageOnlyInsideArc || g.G.targetIsInFiringArc(target.transform.position)) && RoundFor(g, target) != null;
        }

        /// <summary>The player's order for this one gun. Comes before what the gun is doing.</summary>
        public static bool Engage(Gun g, ObjectBase target)
        {
            if (!CanFire(g, target)) return false;
            string ammo = RoundFor(g, target);
            WeaponSystemGun w = g.G;
            if (w._executingEngageTask) w.EndEngageTask();
            g.Declined.Remove(target);
            Ceased.Lift(g.Unit, Kind.Guns, target);
            var task = new EngageTask(ammo, target, g.Unit, 1, g.Unit.GetEngagePriority(target));
            w._takenEngageTask = task;
            w._ammoForEngage = task._ammunition;
            w._engageTaskPriority = task._priority;
            w._ignoreIfUndetected = task._ignoreIfUndetected;
            w._isTargetObjectRequired = true;
            w._alignmentUID = task._uid;
            w._targetObject = target;
            w._currentTargetPoint = task._curentTargetPoint;
            w._targetPosition = task.TargetPosition;
            w._isAutoEngaging = false;
            w._engageStartTime = GameTime.missionElapsedTime;
            w._engageDelay = 0f;
            w._executingEngageTask = true;
            return true;
        }

        // ---- asked by the patches ----

        private static int _deciding;
        /// <summary>Between these two the ship's fire control is choosing a gun.</summary>
        public static void Deciding(bool on) { _deciding = Math.Max(0, _deciding + (on ? 1 : -1)); }

        /// <summary>The game wants to give this gun a target, by its own choice or for an order in its queue.</summary>
        public static bool Vetoes(Gun g, string ammo, ObjectBase target)
        {
            if (!g.Fits(target)) return true;
            if (_deciding > 0) return !g.Allows(target);
            bool any = false;
            foreach (EngageTask t in g.Unit._currentEngageTasks ?? new List<EngageTask>())
            {
                if (t._targetObject != target || t._ammoId != ammo) continue;
                if (!t._isAutoAttack) return false;      // the player's
                any = true;
            }
            return any && !g.Allows(target);
        }

        /// <summary>The gun is laid on its target and wants to open fire.</summary>
        public static bool MayFire(WeaponSystemGun w)
        {
            Gun g = Of(w);
            ObjectBase t = w._targetObject;
            if (g == null || t == null) return true;
            if (!g.Fits(t)) return false;
            if (!g.IsOwn) return true;
            if (!g.Allows(t)) return false;
            if (g.Waiting == null) return true;
            double now = GameTime.missionElapsedTime;
            if (now < g.Asked || now - g.Asked > 20) { g.Asked = now; Alert.Raise(g.Unit, Ciws.Name(w) + " is laid on its target: waiting for your permission"); }
            return false;
        }

        // ---- each frame ----

        private static void StopForbidden(Gun g)
        {
            WeaponSystemGun w = g.G;
            if (w._executingEngageTask && w._targetObject != null && !(g.IsOwn ? g.Allows(w._targetObject) : g.Fits(w._targetObject))) w.EndEngageTask();
        }

        public static void Tick()
        {
            foreach (ObjectBase dead in All.Keys.Where(u => u == null || u.IsDestroyed).ToList()) All.Remove(dead);
            foreach (var kv in All)
            {
                if (kv.Value.Count == 0 || !kv.Key.IsPlayerObject) continue;
                foreach (Gun g in kv.Value)
                {
                    g.Released.RemoveWhere(t => t == null || t.IsDestroyed);
                    g.Declined.RemoveWhere(t => t == null || t.IsDestroyed);
                    StopForbidden(g);
                }
                if (kv.Value.Any(g => g.Mode == DefenseMode.Hold || g.Use != Against.Both || g.Declined.Count > 0) || Ceased.Is(kv.Key, Kind.Guns)) DropOrders(kv.Key);
            }
        }

        /// <summary>Orders in the queue that no gun may carry out would wait there for good, and break off what the guns are doing.</summary>
        private static void DropOrders(ObjectBase unit)
        {
            if (unit._currentEngageTasks == null) return;
            foreach (EngageTask t in unit._currentEngageTasks.Where(t => t._targetObject != null && t._ammunition?._ap?._type == Ammunition.Type.Projectile).ToList())
            {
                List<WeaponSystem> users = unit._obp._weaponSystems.Where(w => w._vwp != null && (w.getMagazineAmmoCount(t._ammoId) > 0 || w.getLoadedAmmoCount(t._ammoId) > 0)).ToList();
                if (users.Count == 0 || !users.All(w => Of(w) is Gun g && !(t._isAutoAttack ? g.Allows(t._targetObject) : g.Fits(t._targetObject)))) continue;
                unit.RemoveEngageTask(t);
                if (!t._isAutoAttack) Alert.Raise(unit, "No gun fires: they are set to " + (t._targetObject.isAirTarget() ? "surface targets" : "air targets") + " only");
            }
        }
    }
}
