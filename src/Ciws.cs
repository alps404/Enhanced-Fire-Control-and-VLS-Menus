using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using SeaPower;
using UnityEngine;

namespace VlsCellMenu
{
    internal enum Arms { Both, Guns, Missiles }

    /// <summary>One close-in weapon: a gun, a missile launcher such as RAM, or guns and missiles on one mount.</summary>
    internal sealed class Mount
    {
        public ObjectBase Unit;
        public readonly List<WeaponSystemCIWS> Guns = new List<WeaponSystemCIWS>();
        public readonly List<WeaponSystemLauncher> Missiles = new List<WeaponSystemLauncher>();
        public string Name = "", Place = "";
        /// <summary>Hold stands for OFF.</summary>
        public DefenseMode Mode = DefenseMode.Automatic;
        public Arms Use = Arms.Both;

        public bool Combined { get { return Guns.Count > 0 && Missiles.Count > 0; } }
        public IEnumerable<WeaponSystem> Weapons { get { return Guns.Cast<WeaponSystem>().Concat(Missiles); } }

        /// <summary>Not switched off, and not the half the player has ruled out.</summary>
        public bool IsOn(WeaponSystem w) { return Mode != DefenseMode.Hold && (Use == Arms.Both || w is WeaponSystemCIWS == (Use == Arms.Guns)); }

        /// <summary>May it fire at this target by itself?</summary>
        public bool Allows(WeaponSystem w, ObjectBase target) { return IsOn(w) && !Ceased.Holds(Unit, Kind.Ciws, target) && (Mode == DefenseMode.Automatic || Ciws.IsReleased(Unit, target)); }

        public ObjectBase Tracking
        {
            get
            {
                foreach (WeaponSystemCIWS g in Guns) if (g._currentClosestTarget != null) return g._currentClosestTarget;
                foreach (WeaponSystemLauncher l in Missiles) if (l._executingEngageTask && l._targetObject != null) return l._targetObject;
                return null;
            }
        }
    }

    /// <summary>The close-in weapons of the player's ships: which may fire, and at what.</summary>
    internal static class Ciws
    {
        private static readonly Dictionary<ObjectBase, List<Mount>> All = new Dictionary<ObjectBase, List<Mount>>();
        private static readonly Dictionary<WeaponSystem, Mount> ByWeapon = new Dictionary<WeaponSystem, Mount>();
        // Semi-Automatic: tracks the player has given permission to fire at
        private static readonly Dictionary<ObjectBase, HashSet<ObjectBase>> Released = new Dictionary<ObjectBase, HashSet<ObjectBase>>(), Declined = new Dictionary<ObjectBase, HashSet<ObjectBase>>();
        private static readonly MethodInfo Stop = AccessTools.Method(typeof(WeaponSystemCIWS), "StopEngage");
        private const float Short = 10.6f *       // the newest RAM reaches 10 nm
            27.559496f;

        public static bool Found { get { return Stop != null; } }

        public static List<Mount> Of(ObjectBase unit)
        {
            if (unit == null || unit._obp?._weaponSystems == null || !(unit is Vessel || unit is Submarine)) return null;
            if (All.TryGetValue(unit, out List<Mount> list)) return list;
            list = new List<Mount>();
            try { Build(unit, list); }
            catch (Exception e) { Plugin.Log.LogError("Could not read the CIWS of " + unit.DisplayNameShort + ": " + e); list.Clear(); }
            All[unit] = list;
            foreach (Mount m in list) foreach (WeaponSystem w in m.Weapons) ByWeapon[w] = m;
            return list;
        }

        /// <summary>Null for weapons of other kinds and for other sides' ships.</summary>
        public static Mount MountOf(WeaponSystem w)
        {
            ObjectBase unit = w?._baseObject;
            if (unit == null || !(w is WeaponSystemCIWS || w is WeaponSystemLauncher) || !unit.IsPlayerObject || Of(unit) == null) return null;
            return ByWeapon.TryGetValue(w, out Mount m) ? m : null;
        }

        private static void Build(ObjectBase unit, List<Mount> list)
        {
            foreach (WeaponSystemCIWS g in unit._obp._weaponSystems.OfType<WeaponSystemCIWS>())
            {
                Mount m = list.Find(q => q.Guns.Any(o => SameMount(o, g)));
                if (m == null) list.Add(m = new Mount { Unit = unit });
                m.Guns.Add(g);
            }
            foreach (WeaponSystemLauncher l in unit._obp._weaponSystems.OfType<WeaponSystemLauncher>().Where(l => l._weaponType == WeaponSystem.WeaponType.Missile && l._vwp != null && !Ship.IsVls(l)))
            {
                Mount m = list.Find(q => q.Weapons.Any(o => SameMount(o, l)));
                if (m == null)
                {
                    if (!IsCloseIn(l)) continue;
                    list.Add(m = new Mount { Unit = unit });
                }
                m.Missiles.Add(l);
            }
            foreach (Mount m in list)
            {
                WeaponSystem w = m.Weapons.First();
                m.Name = m.Combined ? Name(w) + " + " + Name(m.Missiles[0]) : Name(w);
                m.Place = Where(unit, w);
            }
            foreach (var g in list.GroupBy(m => m.Name + m.Place).Where(g => g.Count() > 1)) { int i = 0; foreach (Mount m in g) m.Place += " " + ++i; }
        }

        /// <summary>Guns and missiles that turn together: the same part of the model, or said so in the ship's file.</summary>
        private static bool SameMount(WeaponSystem a, WeaponSystem b)
        {
            GameObject x = a._vwp._mountObject, y = b._vwp._mountObject;
            if (x != null && ReferenceEquals(x, y) && !x.name.ToLowerInvariant().Contains("dummy")) return true;
            return a._vwp._sharesMountWithSystems != null && a._vwp._sharesMountWithSystems.Contains(b);
        }

        /// <summary>RAM and its like: short-ranged surface-to-air missiles that find their own way, on a mount of their own.</summary>
        private static bool IsCloseIn(WeaponSystemLauncher l)
        {
            if (Rails.IsArm(l)) return false;
            List<AmmunitionParameters> types = AmmoOf(l).Select(a => l._baseObject.getAmmunitionByName(a)?._ap).Where(a => a != null).ToList();
            return types.Count > 0 && (types.All(a => IsCloseIn(a, l._vwp._automatic)) || Known.IsMatch(l._systemName ?? "") && types.All(a => a._targetType == Ammunition.Target.AAW));
        }

        // launchers that are close-in weapons whatever a mod gives them to fire
        private static readonly System.Text.RegularExpressions.Regex Known = new System.Text.RegularExpressions.Regex(@"mk[-_ ]?49|sea_?ram|(^|[^a-z])ram([^a-z]|$)|rim-?116|hhq-?10", System.Text.RegularExpressions.RegexOptions.IgnoreCase);

        public static bool IsCloseIn(AmmunitionParameters a, bool automatic)
        {
            return a._targetType == Ammunition.Target.AAW && a._launchRangesInUnity.y <= Short && (automatic
                || a._guidanceType == AmmunitionParameters.GuidanceType.IRHoming || a._guidanceType == AmmunitionParameters.GuidanceType.AntiRadiationHoming || a._guidanceType == AmmunitionParameters.GuidanceType.ActiveRadarHoming);
        }

        /// <summary>Types in the launcher now, and in its magazine.</summary>
        public static IEnumerable<string> AmmoOf(WeaponSystemLauncher l)
        {
            var loaded = l._containers.SelectMany(c => c._weapons).Where(w => w != null && w._ap != null).Select(w => w._ap._ammunitionFileName);
            var stored = l._vwp._associatedMagazine?._ammunitionList?.Select(a => a._ap._ammunitionFileName) ?? Enumerable.Empty<string>();
            return loaded.Concat(stored).Distinct().ToList();
        }

        public static string Name(WeaponSystem w)
        {
            string n = w.DisplayName?.Value;
            return Readable(!string.IsNullOrEmpty(n) ? n : w._systemName ?? "");
        }

        /// <summary>Some mods give a launcher no name, and the game then shows its ID: "eu_Mk_36_SRBOC" becomes "Mk 36 SRBOC".</summary>
        public static string Readable(string name)
        {
            if (name.IndexOf('_') < 0 || name.IndexOf(' ') >= 0) return name;
            string s = System.Text.RegularExpressions.Regex.Replace(name, "^[a-z]{2,8}_(?=.)", "").Replace('_', ' ').Trim();
            s = System.Text.RegularExpressions.Regex.Replace(s, @"\b[a-z]+\d+\b", m => m.Value.ToUpperInvariant());
            return s == "" ? name : char.ToUpperInvariant(s[0]) + s.Substring(1);
        }

        /// <summary>Where on the ship: "Aft port".</summary>
        public static string Where(ObjectBase unit, WeaponSystem w)
        {
            GameObject o = w._vwp._mountObject;
            if (w._containers != null && w._containers.Count > 0 && w._containers[0]._gunObject != null) o = w._containers[0]._gunObject;
            if (o == null) return "";
            Vector3 p = unit.transform.InverseTransformPoint(o.transform.position);
            float half = Mathf.Max(unit._obp._length * 0.0148809375f * 0.5f, 0.1f);
            return (p.z > half * 0.33f ? "Forward" : p.z < -half * 0.33f ? "Aft" : "Midships") + (Mathf.Abs(p.x) < half * 0.02f ? "" : p.x > 0 ? " starboard" : " port");
        }

        // ---- permission ----

        public static bool IsReleased(ObjectBase unit, ObjectBase target) { return target != null && !Ceased.Holds(unit, Kind.Ciws, target) && Released.TryGetValue(unit, out HashSet<ObjectBase> set) && set.Contains(target); }

        /// <summary>The player has said no: the mounts still follow the track, but do not ask again.</summary>
        public static bool IsDeclined(ObjectBase unit, ObjectBase target) { return target != null && (Ceased.Holds(unit, Kind.Ciws, target) || Declined.TryGetValue(unit, out HashSet<ObjectBase> set) && set.Contains(target)); }

        public static void Decline(ObjectBase unit, ObjectBase target)
        {
            if (target == null) return;
            Release(unit, target, false);
            if (!Declined.TryGetValue(unit, out HashSet<ObjectBase> set)) Declined[unit] = set = new HashSet<ObjectBase>();
            set.Add(target);
        }

        public static void Release(ObjectBase unit, ObjectBase target, bool on)
        {
            if (target == null) return;
            if (Declined.TryGetValue(unit, out HashSet<ObjectBase> no)) no.Remove(target);
            if (!Released.TryGetValue(unit, out HashSet<ObjectBase> set)) Released[unit] = set = new HashSet<ObjectBase>();
            if (on) { set.Add(target); Ceased.Lift(unit, Kind.Ciws, target); } else set.Remove(target);
            foreach (Mount m in Of(unit)) StopForbidden(m);
        }

        public static void Set(Mount m, DefenseMode mode) { m.Mode = mode; Declined.Remove(m.Unit); Ceased.Lift(m.Unit, Kind.Ciws); StopForbidden(m); }
        public static void Set(Mount m, Arms use) { m.Use = use; StopForbidden(m); }

        // ---- salvo size of the missile launchers ----

        private static readonly Dictionary<ObjectBase, int> Salvos = new Dictionary<ObjectBase, int>();
        /// <summary>Missiles the launchers may have in the air at one threat, all together. 0: as the game would.</summary>
        public static int Salvo(ObjectBase unit) { return Salvos.TryGetValue(unit, out int n) ? n : 0; }
        public static void SetSalvo(ObjectBase unit, int n) { Salvos[unit] = n; }

        public static List<WeaponSystemLauncher> Launchers(ObjectBase unit) { return Of(unit)?.SelectMany(m => m.Missiles).ToList() ?? new List<WeaponSystemLauncher>(); }

        private static int InAir(WeaponSystemLauncher l, ObjectBase target)
        {
            return l._launchedWeapons == null ? 0 : l._launchedWeapons.Count(w => w != null && !w.IsDestroyed && !w.IsDefeatedShot && w.CurrentIntendedTargetObject == target);
        }

        /// <summary>Missiles in the air at this target, and launchers about to send one.</summary>
        private static int Committed(ObjectBase unit, ObjectBase target, WeaponSystem asking)
        {
            return Launchers(unit).Sum(l => InAir(l, target) + (l != asking && l._executingEngageTask && l._targetObject == target ? 1 : 0));
        }

        /// <summary>How many more may be sent at this target. No limit where the setting is Default.</summary>
        public static int Left(ObjectBase unit, ObjectBase target, WeaponSystem asking = null)
        {
            int n = Salvo(unit);
            return n == 0 ? int.MaxValue : Math.Max(0, n - Committed(unit, target, asking));
        }

        // ---- asked by the patches ----

        /// <summary>May this gun look for targets of its own?</summary>
        public static bool MayTrack(WeaponSystemCIWS g)
        {
            Mount m = MountOf(g);
            if (m == null || m.IsOn(g)) return true;
            if (g._isAutoEngaging || g._currentClosestTarget != null) Stop.Invoke(g, null);
            return false;
        }

        /// <summary>The gun is laid on its target and wants to open fire.</summary>
        public static bool MayFire(WeaponSystemCIWS g)
        {
            Mount m = MountOf(g);
            if (m == null) return true;
            return g._executingEngageTask && !g._autoEngageTask ? m.IsOn(g) : m.Allows(g, g._currentClosestTarget);
        }

        private static readonly Dictionary<ObjectBase, double> Asked = new Dictionary<ObjectBase, double>();

        /// <summary>A gun that is held back on Semi-Automatic: tell the player, now and then. Always false.</summary>
        public static bool Ask(WeaponSystemCIWS g)
        {
            Mount m = MountOf(g);
            double now = GameTime.missionElapsedTime;
            if (m == null || m.Mode != DefenseMode.SemiAutomatic || IsDeclined(m.Unit, g._currentClosestTarget) || Asked.TryGetValue(m.Unit, out double last) && now >= last && now - last < 20) return false;
            Asked[m.Unit] = now;
            Alert.Raise(m.Unit, "CIWS holds fire: waiting for your permission");
            return false;
        }

        private static void StopForbidden(Mount m)
        {
            foreach (WeaponSystemCIWS g in m.Guns)
            {
                if (g._isFiring && !MayFire(g)) g.StopFire();
                if (!m.IsOn(g) && g._executingEngageTask) g.EndEngageTask();
            }
            foreach (WeaponSystemLauncher l in m.Missiles)
                if (l._executingEngageTask && !l._cantInterruptEngage && !(l._isAutoEngaging ? m.Allows(l, l._targetObject) : m.IsOn(l))) l.EndEngageTask();
        }

        // ---- several times a second ----

        private static float _next;

        public static void Tick()
        {
            float now = Time.realtimeSinceStartup;
            if (now < _next) return;
            _next = now + 0.25f;
            foreach (ObjectBase dead in All.Keys.Where(u => u == null || u.IsDestroyed).ToList())
            {
                foreach (Mount m in All[dead]) foreach (WeaponSystem w in m.Weapons) ByWeapon.Remove(w);
                All.Remove(dead);
                Released.Remove(dead);
                Declined.Remove(dead);
                Asked.Remove(dead);
                Salvos.Remove(dead);
            }
            foreach (HashSet<ObjectBase> set in Released.Values.Concat(Declined.Values)) set.RemoveWhere(t => t == null || t.IsDestroyed);
            foreach (var kv in All.Where(kv => kv.Key.IsPlayerObject && kv.Value.Any(m => m.Missiles.Count > 0)).ToList())
            {
                List<Threat> threats = null;
                foreach (Mount m in kv.Value)
                {
                    StopForbidden(m);
                    if (m.Missiles.Count == 0 || m.Mode == DefenseMode.Hold || m.Use == Arms.Guns) continue;
                    if (threats == null) threats = Inbound.AtShip(kv.Key);
                    foreach (WeaponSystemLauncher l in m.Missiles) Launch(m, l, threats);
                }
            }
        }

        /// <summary>
        /// What the ship's own fire control may leave alone: a target released by the player, which it can count as dealt with already, and a missile of our own
        /// that has locked onto this ship, which it does not see as an enemy. And the rest of a salvo, once the first missile is on its way.
        /// </summary>
        private static void Launch(Mount m, WeaponSystemLauncher l, List<Threat> threats)
        {
            if (l._executingEngageTask || l._isReloading || l._isOffline || l.Inoperable.Value || l._isEmpty) return;
            foreach (Threat t in threats)
            {
                if (Ceased.Holds(m.Unit, Kind.Ciws, t.Unit)) continue;
                bool limit = Salvo(m.Unit) > 0;
                if (!(m.Mode == DefenseMode.SemiAutomatic ? IsReleased(m.Unit, t.Unit) : t.Friendly && t.Unit is Missile || limit && Committed(m.Unit, t.Unit, null) > 0)) continue;
                // up to the salvo size, or else one at a time from each launcher
                if (limit ? Left(m.Unit, t.Unit) == 0 : InAir(l, t.Unit) > 0) continue;
                string ammo = AmmoOf(l).FirstOrDefault(a => l.getLoadedAmmoCount(a) > 0 && Reaches(m.Unit, l, a, t));
                if (ammo == null || !Fire.CanUse(l, ammo, t.Unit)) continue;
                Fire.Engage(l, m.Unit, ammo, new Aim(t.Unit), GameTime.missionElapsedTime, own: true);
                return;
            }
        }

        /// <summary>For a launcher on Semi-Automatic: the first threat it could fire at and may not yet.</summary>
        public static ObjectBase Waiting(Mount m, List<Threat> threats)
        {
            if (m.Mode != DefenseMode.SemiAutomatic || m.Use == Arms.Guns) return null;
            foreach (Threat t in threats)
                if (!IsReleased(m.Unit, t.Unit) && !IsDeclined(m.Unit, t.Unit) && m.Missiles.Any(l => !l._isEmpty && !l.Inoperable.Value && AmmoOf(l).Any(a => l.getLoadedAmmoCount(a) > 0 && Reaches(m.Unit, l, a, t)))) return t.Unit;
            return null;
        }

        private static bool Reaches(ObjectBase unit, WeaponSystemLauncher l, string ammo, Threat t)
        {
            return unit.DoesAmmoMatchTarget(ammo, t.Unit, true) && l.targetIsInFiringArc(t.Unit.transform.position)
                && t.Range <= unit.GetMaxEngagementRanges(t.Unit, unit.getAmmunitionByName(ammo), requireOpenSensorChannel: false).KinematicRange;
        }
    }
}
