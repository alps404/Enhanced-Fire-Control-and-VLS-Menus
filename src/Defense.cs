using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using SeaPower;

namespace VlsCellMenu
{
    internal enum DefenseMode { Automatic, SemiAutomatic, Hold }

    /// <summary>
    /// What the ship's own fire control may do with its VLS. Only the player's ships, only launchers of the VLS, and never the player's own orders.
    /// Automatic: any target identified as hostile. Semi-automatic: the same, each when the player permits it. Hold: nothing.
    /// </summary>
    internal static class Defense
    {
        private static readonly FieldInfo Unit = AccessTools.Field(typeof(AI), "_baseObject");
        private static readonly MethodInfo Attack = AccessTools.Method(typeof(AI), "AutoAttackOpponentInRange");
        private static readonly ConditionalWeakTable<EngageTask, object> VlsOnly = new ConditionalWeakTable<EngageTask, object>();

        private static int _deciding;            // the ship's fire control is choosing a launcher right now
        private static AI _vlsPass;              // the extra pass, in which only the VLS and arm launchers on Semi-Automatic take part

        public static bool Found { get { return Unit != null && Attack != null; } }

        /// <summary>May the ship's own fire control use this launcher against this target? Always true for anything but the player's VLS and close-in weapons.</summary>
        public static bool Allows(WeaponSystem w, ObjectBase target, string ammo = null, AmmunitionParameters ap = null)
        {
            if (w == null || w._baseObject == null || !w._baseObject.IsPlayerObject) return true;
            if (!Ship.IsVls(w)) return Ciws.MountOf(w)?.Allows(w, target) ?? Rails.Of(w)?.Allows(target) ?? Guns.Of(w)?.Allows(target) ?? !Ceased.Holds(w, target);
            Ship ship = Ship.Of(w._baseObject);
            if (ship == null) return true;
            return MayUse(ship, target, ammo, ap) && (ship.Mode == DefenseMode.Automatic || ship.Mode == DefenseMode.SemiAutomatic && ship.Released.Contains(target));
        }

        /// <summary>Whatever the switch says: is this missile one the ship's own fire control may take for this target?</summary>
        public static bool MayUse(Ship ship, ObjectBase target, string ammo, AmmunitionParameters ap)
        {
            if (ship.IsDeck) return !SamAtSurface(ap, target) || ship.Unit.TacticalDoctrine?.ShipsAutoUseSAMsAgainstSurfaceTargets?.ResolvedValue == true;
            return !(ammo != null && ship.Barred.Contains(ammo)) && (ship.SamsAtSurface || !SamAtSurface(ap, target));
        }

        /// <summary>Asked for every launcher the game wants to use, by its fire control or for an order in its queue.</summary>
        public static bool Vetoes(WeaponSystem w, string ammo, ObjectBase target, AmmunitionParameters ap = null)
        {
            if (w == null || w._baseObject == null || !w._baseObject.IsPlayerObject) return false;
            if (Guns.Of(w) is Gun gun && Guns.Vetoes(gun, ammo, target)) return true;
            bool vls = Ship.IsVls(w);
            Arm arm = vls ? null : Rails.Of(w);
            bool semi = arm != null && arm.Mode == DefenseMode.SemiAutomatic;
            if (!vls && Ciws.MountOf(w)?.IsOn(w) == false) return true;      // switched off: for the player's orders too
            if (_deciding > 0)
            {
                if (_vlsPass != null && !vls && !semi) return true;
                if (!Allows(w, target, ammo, ap)) { if (vls) try { AskFor(w, target, ammo, ap); } catch (Exception e) { Plugin.Log.LogError(e); } return true; }
                return Spent(w, target, vls, arm);
            }

            // an order in the queue: whose is it?
            List<EngageTask> tasks = w._baseObject._currentEngageTasks;
            if (tasks == null || target == null) return false;
            bool any = false, onlyVls = true;
            foreach (EngageTask t in tasks)
            {
                if (t._targetObject != target || t._ammoId != ammo) continue;
                if (!t._isAutoAttack) return false;      // the player's
                any = true;
                if (onlyVls && !VlsOnly.TryGetValue(t, out _)) onlyVls = false;
            }
            return any && (!vls && !semi && onlyVls || !Allows(w, target, ammo, ap) || Spent(w, target, vls, arm));
        }

        /// <summary>On Semi-Automatic: all is ready for the shot but the player's permission.</summary>
        private static void AskFor(WeaponSystem w, ObjectBase target, string ammo, AmmunitionParameters ap)
        {
            Ship ship = Ship.Of(w._baseObject);
            if (ship == null || ship.Mode != DefenseMode.SemiAutomatic || target == null || Volley.IsSurface(target) || ship.Released.Contains(target) || ship.Declined.Contains(target)) return;
            if (ammo != null && ship.Barred.Contains(ammo) || !InRange(w._baseObject, target, ammo)) return;
            ship.Ask(target);
        }

        private static bool InRange(ObjectBase unit, ObjectBase target, string ammo)
        {
            Ammunition a = ammo == null ? null : unit.getAmmunitionByName(ammo);
            if (a?._ap == null) return false;
            float d = Describe.Distance(unit, new Aim(target));
            var reach = unit.GetMaxEngagementRanges(target, a, requireOpenSensorChannel: false);
            return d >= a._ap._launchRangesInUnity.x && d <= reach.KinematicRange && d <= reach.SensorRange;
        }

        /// <summary>The salvo for this track is complete, or the track is one that Volley deals with.</summary>
        private static bool Spent(WeaponSystem w, ObjectBase target, bool vls, Arm arm)
        {
            if (target == null) return false;
            if (!vls && arm == null) return w is WeaponSystemLauncher && Ciws.MountOf(w) != null && Ciws.Left(w._baseObject, target, w) == 0;
            Ship ship = vls ? Ship.Of(w._baseObject) : arm.Deck;
            return ship != null && (Volley.IsSurface(target) && (vls || Volley.Strikes(ship, arm)) || Volley.Left(ship, target, w) == 0);
        }

        /// <summary>A surface-to-air missile sent at a ship, a surfaced submarine or something on land.</summary>
        public static bool SamAtSurface(AmmunitionParameters ap, ObjectBase target)
        {
            return ap != null && ap._targetType == Ammunition.Target.AAW && target != null && !target.IsAirUnit && !(target is WeaponBase);
        }

        public static int Salvo(AI ai, ObjectBase target, Ammunition ammo, int usual)
        {
            var unit = Unit.GetValue(ai) as ObjectBase;
            if (unit == null || !unit.IsPlayerObject || target == null || ammo?._ap == null || ammo._ap._type != Ammunition.Type.Missile) return usual;
            string name = ammo._ap._ammunitionFileName;
            Ship vls = Ship.Of(unit), deck = Ship.DeckOf(unit);
            foreach (Ship ship in new[] { vls, deck })
            {
                int stock = ship == null ? 0 : Stock(ship.IsDeck ? ship.Arms : ship.Launchers, name);
                if (stock > 0) return Volley.Setting(ship, target) == 0 ? usual : Math.Max(1, Math.Min(Volley.Left(ship, target), stock));
            }
            int rounds = Stock(Ciws.Launchers(unit), name);
            return rounds <= 0 || Ciws.Salvo(unit) == 0 ? usual : Math.Max(1, Math.Min(Ciws.Left(unit, target), rounds));
        }

        /// <summary>Rounds of this type these launchers have, in themselves and in their magazines, that no order has claimed.</summary>
        public static int Stock(List<WeaponSystemLauncher> launchers, string ammo)
        {
            int n = 0;
            foreach (WeaponMagazineSystem m in launchers.Select(l => l._vwp._associatedMagazine).Where(m => m != null).Distinct()) n += m.getAmmunitionCount(ammo);
            foreach (WeaponSystemLauncher l in launchers) n += l.getLoadedAmmoCount(ammo) - Fire.Reserved(l, ammo);
            return n;
        }

        // ---- the ship's fire control ----

        public static void Deciding(bool on) { _deciding = Math.Max(0, _deciding + (on ? 1 : -1)); }

        /// <summary>
        /// The ship has just looked for targets by its own weapons status. Look again with every hostile it holds a track on, for the VLS on Automatic or
        /// Semi-Automatic and arm launchers on Semi-Automatic alone.
        /// Ships and land targets are not part of it: see Volley.
        /// </summary>
        public static void AfterAttack(AI ai)
        {
            if (_vlsPass != null) return;
            var unit = Unit.GetValue(ai) as ObjectBase;
            if (unit == null || !unit.IsPlayerObject || unit._weaponStatus == ObjectBase.WeaponStatus.Hold) return;
            Ship ship = Ship.Of(unit);
            if ((ship == null || ship.Mode == DefenseMode.Hold) && Ship.DeckOf(unit)?.Semi != true) return;

            Dictionary<ObjectBase, int> before = ai._possibleTargetsWithPriorities;
            var targets = before.Where(t => !Volley.IsSurface(t.Key)).ToDictionary(t => t.Key, t => t.Value);
            foreach (ObjectBase o in ai._processedObjects)
                if (o != null && !Volley.IsSurface(o) && !targets.ContainsKey(o) && Hostile(unit, o)) targets[o] = unit.GetEngagePriority(o);
            if (targets.Count == 0) return;

            var had = new HashSet<EngageTask>(unit._currentEngageTasks);
            ai._possibleTargetsWithPriorities = targets.OrderBy(t => t.Value).ThenBy(t => (t.Key.transform.position - unit.transform.position).sqrMagnitude).ToDictionary(t => t.Key, t => t.Value);
            _vlsPass = ai;
            try { Attack.Invoke(ai, null); }
            finally
            {
                _vlsPass = null;
                ai._possibleTargetsWithPriorities = before;
                foreach (EngageTask t in unit._currentEngageTasks) if (!had.Contains(t)) VlsOnly.GetValue(t, _ => new object());
            }
        }

        public static bool Hostile(ObjectBase unit, ObjectBase o)
        {
            if (o == null || o.IsDestroyed || !(o.isUnit() || o is WeaponBase w && w._isInterceptable && w._dt >= 5f)) return false;
            Vehicle v = o.GetMapVehicle(unit._taskforce);
            return v != null && v.CurrentRelationship() == RelationsState.Hostile;
        }

        // ---- the switch ----

        private static float _next;

        public static void Tick()
        {
            float now = UnityEngine.Time.realtimeSinceStartup;
            if (now < _next) return;
            _next = now + 1f;
            List<Ship> mine = Ship.Known.Where(s => s.Unit.IsPlayerObject).ToList();
            foreach (Ship s in mine)
            {
                s.Released.RemoveWhere(t => t == null || t.IsDestroyed);
                s.Declined.RemoveWhere(t => t == null || t.IsDestroyed);
                StopForbidden(s);
            }
            foreach (Ship s in Ship.KnownArms.Where(s => s.Unit.IsPlayerObject))
            {
                s.Released.RemoveWhere(t => t == null || t.IsDestroyed);
                s.Declined.RemoveWhere(t => t == null || t.IsDestroyed);
                mine.Add(s);
            }
            Volley.Tick(mine);
        }

        public static void Set(Ship ship, DefenseMode mode)
        {
            ship.Mode = mode;
            ship.ForgetPermissions();
            StopForbidden(ship);
            Volley.ModeChanged(ship);
        }

        /// <summary>Break off what the ship had begun by itself and the switch no longer allows. A round on its way out is let go.</summary>
        public static void StopForbidden(Ship ship)
        {
            if (ship.Unit == null) return;
            foreach (WeaponSystemLauncher l in ship.Launchers)
                if (l._executingEngageTask && l._isAutoEngaging && !l._cantInterruptEngage && Fire.Current(l) == null && !Allows(l, l._targetObject, l._ammoForEngage?._ap?._ammunitionFileName, l._ammoForEngage?._ap)) l.EndEngageTask();

            foreach (EngageTask t in ship.Unit._currentEngageTasks.Where(t => t._isAutoAttack && !Allows(ship.Launchers[0], t._targetObject, t._ammoId, t._ammunition?._ap)).ToList())
            {
                List<WeaponSystem> users = ship.Unit._obp._weaponSystems.Where(w => Ship.Stock(w, t._ammoId) > 0).ToList();
                if (users.Count > 0 && users.All(Ship.IsVls)) ship.Unit.RemoveEngageTask(t);
            }
        }
    }
}
