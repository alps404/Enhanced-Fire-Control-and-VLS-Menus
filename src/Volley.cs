using System;
using System.Collections.Generic;
using System.Linq;
using SeaPower;
using UnityEngine;

namespace VlsCellMenu
{
    /// <summary>
    /// How many missiles the ship's VLS, and its arm launchers, send at one track, and the strike missiles they send by themselves or ask to send. Kept apart from the game's own count of
    /// what a target needs, which other mods lower to one or two for the whole fleet. Its launches are orders in the queue, marked Auto.
    /// </summary>
    internal static class Volley
    {
        /// <summary>One ship's salvo at one track. It ends when none of its missiles is left in the air; then another may follow.</summary>
        private sealed class Salvo
        {
            public Ship Ship;
            public ObjectBase Target;
            public string Ammo;
            public int Fired;
            public double Last, NotBefore;   // NotBefore: after an attempt that came to nothing
            public bool Declined;          // the player took the ship's own order out of the queue
            public readonly List<WeaponBase> Flying = new List<WeaponBase>();
        }

        private static readonly List<Salvo> Salvos = new List<Salvo>();
        private const double Look = 6, GiveUp = 90, Linger = 6;
        private const int MaxStrikes = 4;       // targets one ship strikes by itself at the same time

        private static Salvo Find(Ship ship, ObjectBase target) { return Salvos.Find(s => s.Ship == ship && s.Target == target); }

        private static Salvo Get(Ship ship, ObjectBase target)
        {
            Salvo s = Find(ship, target);
            if (s == null) Salvos.Add(s = new Salvo { Ship = ship, Target = target });
            return s;
        }

        /// <summary>Ships, surfaced submarines and everything on land: what strike missiles are for.</summary>
        public static bool IsSurface(ObjectBase o) { return o is LandUnit || o is Vessel v && !v.isSubmerged(); }

        /// <summary>The player's setting for this kind of target; 0: default.</summary>
        public static int Setting(Ship ship, ObjectBase target) { return target.isAirTarget() ? ship.SamSalvo : ship.StrikeSalvo; }

        /// <summary>Missiles the ship may still send at this target by itself. No limit where the setting is Default.</summary>
        public static int Left(Ship ship, ObjectBase target, WeaponSystem asking = null)
        {
            int n = target == null ? 0 : Setting(ship, target);
            return n == 0 ? int.MaxValue : Math.Max(0, n - Committed(ship, target, asking));
        }

        private static int Committed(Ship ship, ObjectBase target, WeaponSystem asking)
        {
            return (Find(ship, target)?.Fired ?? 0) + Waiting(ship, target).Sum(o => o.Pending.Count())
                + (ship.IsDeck ? ship.Arms : ship.Launchers).Count(l => l != asking && l._executingEngageTask && l._isAutoEngaging && l._targetObject == target && Fire.Current(l) == null);
        }

        private static IEnumerable<Order> Waiting(Ship ship, ObjectBase target)
        {
            return Fire.Queue.Where(o => o.Auto && o.Ship == ship && o.Target.Unit == target && o.Pending.Any());
        }

        /// <summary>Does this arm launcher attack ships and land targets by our rules? On Automatic only once the player has set a salvo size: the game itself seldom does.</summary>
        public static bool Strikes(Ship deck, Arm a) { return a.Mode == DefenseMode.SemiAutomatic || a.Mode == DefenseMode.Automatic && deck.StrikeSalvo > 0; }

        /// <summary>The launchers that may fire at this target now without asking.</summary>
        private static List<WeaponSystemLauncher> Able(Ship ship, ObjectBase target)
        {
            if (!ship.IsDeck) return ship.Mode == DefenseMode.Automatic || ship.Mode == DefenseMode.SemiAutomatic && ship.Released.Contains(target) ? ship.Launchers : None;
            bool surface = IsSurface(target);
            return ship.Arms.Where(l => Usable(l) && Rails.Of(l) is Arm a && a.Allows(target) && (a.Mode == DefenseMode.SemiAutomatic ? ship.Released.Contains(target) : !surface || Strikes(ship, a))).ToList();
        }

        private static readonly List<WeaponSystemLauncher> None = new List<WeaponSystemLauncher>();
        private static bool Usable(WeaponSystemLauncher l) { return !l.Inoperable.Value && !l._isOffline; }

        /// <summary>The launchers that could, if the player gave permission.</summary>
        private static List<WeaponSystemLauncher> Asking(Ship ship, ObjectBase target)
        {
            if (!ship.Semi || ship.Declined.Contains(target)) return None;
            return !ship.IsDeck ? ship.Launchers : ship.Arms.Where(l => Usable(l) && Rails.Of(l) is Arm a && a.Mode == DefenseMode.SemiAutomatic && a.Allows(target)).ToList();
        }

        // ---- told by the launchers ----

        public static void Launched(Ship ship, ObjectBase target, string ammo)
        {
            if (target == null) return;
            Salvo s = Get(ship, target);
            s.Fired++;
            s.Ammo = ammo;
            s.Last = GameTime.missionElapsedTime;
        }

        public static void Away(WeaponBase weapon, ObjectBase target, WeaponSystem from)
        {
            if (target == null || from?._baseObject == null || !from._baseObject.IsPlayerObject) return;
            Ship ship = Ship.IsVls(from) ? Ship.Of(from._baseObject) : Rails.Of(from)?.Deck;
            if (ship != null) Get(ship, target).Flying.Add(weapon);
        }

        /// <summary>The player removed or held an order of the ship's own: leave that track alone until the switch is turned.</summary>
        public static void Decline(Order o)
        {
            if (!o.Auto) return;
            Get(o.Ship, o.Target.Unit).Declined = true;
            o.Auto = false;          // from here on it is the player's
        }

        public static void ModeChanged(Ship ship)
        {
            foreach (Salvo s in Salvos.Where(s => s.Ship == ship)) s.Declined = false;
            DropForbidden(ship);
        }

        // ---- each second ----

        public static void Tick(IEnumerable<Ship> ships)
        {
            double now = GameTime.missionElapsedTime;
            Salvos.RemoveAll(s => s.Ship.Unit == null || s.Ship.Unit.IsDestroyed || s.Target == null || s.Target.IsDestroyed);
            foreach (Salvo s in Salvos)
            {
                s.Flying.RemoveAll(w => w == null || w.IsDestroyed || w.IsDefeatedShot);
                if (s.Flying.Count == 0 && now - s.Last > Look) s.Fired = 0;
            }
            Salvos.RemoveAll(s => s.Fired == 0 && s.Flying.Count == 0 && !s.Declined && now >= s.NotBefore);

            foreach (Order o in Fire.Queue.Where(o => o.Auto).ToList())
            {
                if (now - o.Changed < (o.Pending.Any() ? GiveUp : Linger)) continue;
                if (o.LaunchedCount == 0) Get(o.Ship, o.Target.Unit).NotBefore = now + GiveUp;
                Fire.Remove(o);
            }
            foreach (Ship ship in ships)
            {
                DropForbidden(ship);
                if (ship.Unit._weaponStatus == ObjectBase.WeaponStatus.Hold || !ship.IsDeck && ship.Mode == DefenseMode.Hold) continue;
                TopUp(ship, now);
                Strike(ship);
            }
        }

        private static void DropForbidden(Ship ship)
        {
            foreach (Order o in Fire.Queue.Where(o => o.Auto && o.Ship == ship && o.Pending.Any()).ToList())
            {
                Shot next = o.Pending.First();
                List<WeaponSystemLauncher> able = Able(ship, o.Target.Unit);
                bool may = ship.IsDeck ? o.Pending.All(s => s.Among.All(t => able.Contains(t.L))) : Defense.Allows(next.T.L, o.Target.Unit, next.Ammo, ship.Unit.getAmmunitionByName(next.Ammo)?._ap);
                if (ship.Unit._weaponStatus == ObjectBase.WeaponStatus.Hold || !may || !Defense.Hostile(ship.Unit, o.Target.Unit))
                    Fire.Remove(o);
            }
        }

        /// <summary>The ship has begun to engage something in the air: send the rest of the salvo.</summary>
        private static void TopUp(Ship ship, double now)
        {
            foreach (Salvo s in Salvos.Where(s => s.Ship == ship && s.Fired > 0 && !s.Declined && now >= s.NotBefore && now - s.Last < 30 && s.Target.isAirTarget() && ship.SamSalvo > 0).ToList())
            {
                int n = Left(ship, s.Target);
                List<WeaponSystemLauncher> able = Able(ship, s.Target);
                if (n == 0 || able.Count == 0 || !Defense.Hostile(ship.Unit, s.Target) || !Defense.MayUse(ship, s.Target, s.Ammo, ship.Unit.getAmmunitionByName(s.Ammo)?._ap)) continue;
                Send(ship, able, s.Target, s.Ammo, n);
            }
        }

        /// <summary>Ships and land targets in reach: attack them, or ask first.</summary>
        private static void Strike(Ship ship)
        {
            if (!ship.Semi && ship.IsDeck && ship.StrikeSalvo == 0) return;
            ObjectBase unit = ship.Unit;
            List<ObjectBase> known = unit._ai?._processedObjects;
            if (known == null) return;
            int busy = Fire.Queue.Count(o => o.Auto && o.Ship == ship && o.Pending.Any() && IsSurface(o.Target.Unit));
            foreach (ObjectBase o in known.Where(o => o != null && IsSurface(o) && !o.Disabled && Defense.Hostile(unit, o))
                .OrderBy(o => unit.GetEngagePriority(o)).ThenBy(o => (o.transform.position - unit.transform.position).sqrMagnitude).ToList())
            {
                Salvo s = Find(ship, o);
                if (s != null && (s.Declined || GameTime.missionElapsedTime < s.NotBefore) || Waiting(ship, o).Any()) continue;
                List<WeaponSystemLauncher> from = Able(ship, o);
                bool ask = from.Count == 0;
                if (ask) from = Asking(ship, o);
                if (from.Count == 0 || !ask && busy >= MaxStrikes) continue;
                string ammo = Choose(ship, from, o);
                if (ammo == null) continue;
                int n = ship.StrikeSalvo > 0 ? Left(ship, o) : Needed(ship, o, ammo);
                if (n == 0) continue;
                if (ask) { if (!ship.Released.Contains(o)) ship.Ask(o); }
                else if (Send(ship, from, o, ammo, n)) busy++;
            }
        }

        /// <summary>Default: what the game reckons the target takes, less what the whole side has on its way, and no more than four.</summary>
        private static int Needed(Ship ship, ObjectBase target, string ammo)
        {
            float each = Math.Max(0.1f, ship.Unit.getAmmunitionByName(ammo)._ap._saturationValue);
            int want = Math.Max(1, Math.Min(4, (int)Math.Ceiling(target.MissilesToSaturateValue / each)));
            int others = target._incomingWeapons == null ? 0 : target._incomingWeapons.Count(w => w is Missile && !w.IsDestroyed && w._launchPlatform != ship.Unit && w._taskforce == ship.Unit._taskforce);
            return Math.Max(0, want - Committed(ship, target, null) - others);
        }

        /// <summary>The shortest-ranged missile that reaches; one made for the job before one that merely can, and surface-to-air missiles last.</summary>
        private static string Choose(Ship ship, List<WeaponSystemLauncher> from, ObjectBase target)
        {
            string best = null;
            (bool, bool, float) rank = default;
            float range = new Aim(target).From(ship.Unit).magnitude;
            IEnumerable<string> types = ship.IsDeck ? from.SelectMany(Ciws.AmmoOf).Distinct().Where(a => Defense.Stock(from, a) > 0) : ship.Tubes.Where(t => Usable(t.L)).Select(Free).Where(a => a != null).Distinct();
            foreach (string name in types.ToList())
            {
                AmmunitionParameters ap = ship.Unit.getAmmunitionByName(name)?._ap;
                if (ap == null || ap._type != Ammunition.Type.Missile || IsNuclear(name, ap) || !Defense.MayUse(ship, target, name, ap)) continue;
                float reach = Reach(ship.Unit, name, target, out bool second);
                if (range > reach || range < ap._launchRangesInUnity.x) continue;
                var r = (Defense.SamAtSurface(ap, target), second, reach);
                if (best == null || r.CompareTo(rank) < 0) { best = name; rank = r; }
            }
            return best;
        }

        /// <summary>Never the ship's own decision.</summary>
        private static bool IsNuclear(string name, AmmunitionParameters ap)
        {
            return name.IndexOf("nuc", StringComparison.OrdinalIgnoreCase) >= 0 || (ap._displayedName ?? "").IndexOf("nuclear", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        /// <summary>How far the missile flies against this target; -1 when it cannot attack it.</summary>
        private static float Reach(ObjectBase unit, string ammo, ObjectBase target, out bool second)
        {
            if (!unit.DoesAmmoMatchTarget(ammo, target, out second)) return -1;
            return unit.GetMaxEngagementRanges(target, unit.getAmmunitionByName(ammo), requireOpenSensorChannel: false).KinematicRange;
        }

        private static string Free(Tube t)
        {
            foreach (string r in t.Rounds()) if (t.Count(r) > Fire.Reserved(t, r)) return r;
            return null;
        }

        /// <summary>Spread over the launchers, idle ones first, so that the missiles leave close together.</summary>
        private static bool Send(Ship ship, List<WeaponSystemLauncher> from, ObjectBase target, string ammo, int n)
        {
            if (ship.IsDeck)
            {
                List<WeaponSystemLauncher> with = from.Where(l => Ship.Stock(l, ammo) > 0).ToList();
                n = Math.Min(n, Defense.Stock(with, ammo));
                if (with.Count == 0 || n <= 0) return false;
                Order mine = Fire.AddDeck(ship, new Aim(target), new Dictionary<Tube, string>(), new[] { (with.Select(l => ship.Tubes.First(t => t.L == l)).ToList(), ammo, n) });
                mine.Auto = true;
                Fire.ShootWhenOpen(mine);
                return true;
            }
            var rounds = ship.Tubes.Where(t => Usable(t.L) && Free(t) == ammo)
                .GroupBy(t => t.L).SelectMany(g => g.Select((t, i) => (t, i)))
                .OrderBy(p => p.i).ThenBy(p => p.t.L._executingEngageTask).Take(n).ToDictionary(p => p.t, p => ammo);
            Order o = Fire.Add(ship, new Aim(target), rounds, true);
            if (o == null) return false;
            o.Auto = true;
            Fire.ShootWhenOpen(o);
            return true;
        }
    }
}
