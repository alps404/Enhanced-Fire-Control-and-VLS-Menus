using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using SeaPower;

namespace VlsCellMenu
{
    /// <summary>
    /// Torpedo tubes are loaded from the start of the mission. The files of some ships leave that out, such as the Ticonderoga's: their tubes stay empty until the first
    /// torpedo is ordered, then take minutes to load. The torpedoes come out of the ship's own magazine, so it has no more than before.
    /// </summary>
    internal static class Preload
    {
        private static readonly ConditionalWeakTable<ObjectBase, object> Seen = new ConditionalWeakTable<ObjectBase, object>();
        private static readonly FieldInfo Down = AccessTools.Field(typeof(WeaponSystemLauncher), "_triggerShutDown"), Asleep = AccessTools.Field(typeof(WeaponSystemLauncher), "_isSleeping");
        private static float _next;

        public static void Tick()
        {
            float now = UnityEngine.Time.realtimeSinceStartup;
            if (now < _next) return;
            _next = now + 1f;
            Taskforce mine = Globals._playerTaskforce;
            if (mine == null || !Singleton<SceneCreator>.InstanceExists() || !Singleton<SceneCreator>.Instance.IsLoadingDone) return;
            foreach (ObjectBase unit in mine._taskforceVessels.Concat(mine._taskforceSubmarines).ToList())
            {
                if (unit == null || unit.IsDestroyed || unit._obp?._weaponSystems == null || Seen.TryGetValue(unit, out _)) continue;
                Seen.Add(unit, new object());
                try { Fill(unit); Gear.Equip(unit); } catch (Exception e) { Plugin.Log.LogError("Could not load the torpedo tubes of " + unit.DisplayNameShort + ": " + e); }
            }
        }

        /// <summary>Tubes the game leaves empty until they are needed, and empties again when they have been idle.</summary>
        private static bool StaysEmpty(WeaponSystem w)
        {
            return w is WeaponSystemLauncher && w._weaponType == WeaponSystem.WeaponType.Torpedo && w._vwp?._associatedMagazine != null && !w._vwp._hasPreloadedAmmunition && !w._vwp._perContainerReload
                && w._vwp._loadingType != WeaponSystem.LoadingType.SpawnWhenNeeded && !SubTubes.Claims(w);
        }

        /// <summary>Only when nothing has been taken out of the magazine yet: in a saved game a tube may be empty because it has fired.</summary>
        public static int Fill(ObjectBase unit)
        {
            List<WeaponSystemLauncher> empty = unit._obp._weaponSystems.Where(StaysEmpty).Cast<WeaponSystemLauncher>().Where(l => l._state == WeaponSystemLauncher.State.Idle && !l._isReloading && !l._executingEngageTask
                && l._containers != null && l._containers.All(c => c._weapons.Count == 0 && c._failedWeapons.Count == 0) && IsFull(l._vwp._associatedMagazine)).ToList();
            int n = 0;
            foreach (WeaponSystemLauncher l in empty)
            {
                Ammunition round = l._vwp._associatedMagazine.getPreloadAmmunition(l._vwp._preloadAmmunitionIndex - 1);
                if (round == null) continue;
                foreach (WeaponContainer c in l._containers)
                {
                    if (l._vwp._associatedMagazine.getAmmunitionCount(round._ap._ammunitionFileName) == 0) break;
                    c.load(round, true);
                    n += c._weapons.Count;
                }
            }
            if (n > 0) Plugin.Log.LogInfo(unit.DisplayNameShort + ": " + n + " torpedoes loaded into tubes that were empty");
            return n;
        }

        private static bool IsFull(WeaponMagazineSystem m) { return m._ammunitionList.All(a => !m._initialAmmoCount.TryGetValue(a, out int first) || a._ap._magazineAmmoCount >= first); }

        /// <summary>The game sends the torpedoes back below when the tubes have been idle for a moment. They stay.</summary>
        public static bool MayUnload(WeaponSystemLauncher l)
        {
            if (!StaysEmpty(l) && !SubTubes.Manages(l) || l._state != WeaponSystemLauncher.State.Idle || l._baseObject == null || !l._baseObject.IsPlayerObject) return true;
            Down.SetValue(l, false);
            Asleep.SetValue(l, true);
            return false;
        }

        // ---- submarines ----

        /// <summary>A submarine's tube fires at once, but the game takes the torpedo out of the magazine only at that moment.</summary>
        public static bool TakesAtLaunch(Tube t)
        {
            WeaponParameters v = t.L._vwp;
            return v._loadingType == WeaponSystem.LoadingType.SpawnWhenNeeded && !v._perContainerReload && v._associatedMagazine != null && !t.Rounds().Any();
        }

        /// <summary>What each of these tubes would fire now, as far as the magazines go. Tubes that reload, or guide a torpedo, have nothing.</summary>
        /// <param name="rank">types in the order in which they go into the tubes; below 0: not at all</param>
        public static Dictionary<Tube, string> Chambered(IEnumerable<Tube> tubes, Func<string, int> rank)
        {
            var result = new Dictionary<Tube, string>();
            var own = new HashSet<Tube>(Fire.Queue.SelectMany(o => o.Shots).Where(IsOwn).Select(s => s.T));
            foreach (var g in tubes.Where(TakesAtLaunch).GroupBy(t => t.L._vwp._associatedMagazine))
            {
                IEnumerable<string> rounds = g.Key._ammunitionList.Where(a => rank(a._ap._ammunitionFileName) >= 0).OrderBy(a => rank(a._ap._ammunitionFileName))
                    .SelectMany(a => Enumerable.Repeat(a._ap._ammunitionFileName, Math.Max(0, a._ap._magazineAmmoCount - Fire.ReservedIn(g.Key, a._ap._ammunitionFileName))));
                List<Tube> free = g.Where(t => !t.L._isReloading && !t.L.IsTubeHoldingWire() && !own.Contains(t)).ToList();
                // first the tubes for which the player has chosen a type
                var left = rounds.ToList();
                foreach (Tube t in free) { string want = Gear.Wanted(t); if (want != null && left.Remove(want)) result[t] = want; }
                foreach (Tube t in free) if (!result.ContainsKey(t) && left.Count > 0) { result[t] = left[0]; left.RemoveAt(0); }
            }
            return result;
        }

        /// <summary>A torpedo still in the magazine, meant for one tube and no other.</summary>
        public static bool IsOwn(Shot s) { return s.FromStock && s.Pending && s.Among.Count == 1 && s.T.L._vwp._loadingType == WeaponSystem.LoadingType.SpawnWhenNeeded; }
    }
}
