using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using SeaPower;
using UnityEngine;

namespace VlsCellMenu
{
    /// <summary>
    /// Torpedo tubes loaded one at a time. The game empties a whole mount to change the type, and reloads it only when every tube is empty; here each tube of a mount that has a magazine
    /// can hold a type of its own, be loaded again at any time, and is refilled as soon as it has fired. A mount takes as long for all its tubes as its files say.
    /// </summary>
    internal static class Gear
    {
        private sealed class Job { public WeaponSystemLauncher L; public WeaponContainer C; public int Slot; public string Ammo; public double Left; public bool ByPlayer; }
        private sealed class Rack { public string[] Plan, Last; }

        private static readonly List<Job> Jobs = new List<Job>();
        private static readonly ConditionalWeakTable<WeaponContainer, Rack> Racks = new ConditionalWeakTable<WeaponContainer, Rack>();
        private static readonly HashSet<ObjectBase> Ships = new HashSet<ObjectBase>();
        private static double _last;
        private static float _next;

        // ---- which launchers ----

        /// <summary>A mount with tubes that hold their torpedoes, and a magazine to change them from.</summary>
        public static bool Fits(WeaponSystem w)
        {
            return w is WeaponSystemLauncher l && w._weaponType == WeaponSystem.WeaponType.Torpedo && w._vwp?._associatedMagazine != null && !w._vwp._perContainerReload && w._vwp._loadingType != WeaponSystem.LoadingType.SpawnWhenNeeded && !SubTubes.Claims(w)
                && l._containers != null && l._containers.Count > 0 && l._containers.All(c => c._attachmentPositions.Count > 0);
        }

        /// <summary>A tube of a submarine: it takes its torpedo from the magazine as it fires, so the type is only chosen.</summary>
        public static bool OnlyChosen(WeaponSystemLauncher l) { return l._weaponType == WeaponSystem.WeaponType.Torpedo && l._vwp._associatedMagazine != null && !l._vwp._perContainerReload && l._vwp._loadingType == WeaponSystem.LoadingType.SpawnWhenNeeded && !SubTubes.Claims(l); }

        private static bool IsMine(WeaponSystemLauncher l) { return Fits(l) && l._baseObject != null && l._baseObject.IsPlayerObject; }

        /// <summary>An anti-torpedo torpedo. Some files leave out the game's own mark; those are known by name.</summary>
        public static bool IsAntiTorpedo(AmmunitionParameters a)
        {
            if (a == null || a._type != Ammunition.Type.Torpedo) return false;
            string name = ((a._ammunitionFileName ?? "") + " " + (a._displayedName ?? "")).ToLowerInvariant();
            return a._antiTorpedo || name.Contains("mk58") || name.Contains("mk 58") || name.Contains("mk-58") || name.Contains("craw") || name.Contains("anti-torpedo") || name.Contains("antitorpedo");
        }

        // ---- what is where ----

        private static Rack Of(WeaponContainer c)
        {
            Rack r = Racks.GetValue(c, k => new Rack { Plan = new string[k._attachmentPositions.Count], Last = new string[k._attachmentPositions.Count] });
            return r;
        }

        private static WeaponBase At(WeaponContainer c, int slot) { return c._weapons.Find(w => w != null && w._attachmentNumber == slot); }
        private static bool IsEmpty(WeaponSystemLauncher l) { return l._containers.All(c => c._weapons.Count == 0); }
        private static bool HasDuds(WeaponSystemLauncher l) { return l._containers.Any(c => c._failedWeapons.Count > 0); }
        private static int Slots(WeaponSystemLauncher l) { return l._containers.Sum(c => c._attachmentPositions.Count); }
        private static double Each(WeaponSystemLauncher l) { return Math.Max(0, l._vwp._magazineReloadTime) / Slots(l); }

        /// <summary>Rounds in the magazine that no tube is waiting for.</summary>
        private static int Spare(WeaponMagazineSystem m, string ammo, Job but = null)
        {
            return ammo == null ? 0 : m.getAmmunitionCount(ammo) - Jobs.Count(j => j != but && j.Ammo == ammo && j.L._vwp._associatedMagazine == m);
        }

        /// <summary>The type the player wants in this tube, or the ship's own habit; null: whatever comes.</summary>
        public static string Wanted(Tube t) { return Racks.TryGetValue(t.C, out Rack r) && t.Slot < r.Plan.Length ? r.Plan[t.Slot] : null; }

        /// <summary>What is being loaded into this tube, and in how many seconds it is ready; null: nothing.</summary>
        public static string Loading(Tube t, out double seconds)
        {
            seconds = 0;
            foreach (Job j in Jobs)
            {
                if (j.L != t.L) continue;
                seconds += j.Left;          // one after the other
                if (j.C == t.C && j.Slot == t.Slot) return j.Ammo;
            }
            return null;
        }

        /// <summary>Seconds until the next tube of this mount is ready; below 0: none is being loaded.</summary>
        public static double Next(WeaponSystemLauncher l) { Job j = Jobs.Find(q => q.L == l); return j == null ? -1 : j.Left; }
        public static bool IsLoading(WeaponSystemLauncher l, string ammo) { return Jobs.Any(j => j.L == l && j.Ammo == ammo); }

        // ---- changing a tube ----

        /// <summary>Why this tube cannot be loaded now, or null.</summary>
        public static string Why(Tube t)
        {
            WeaponSystemLauncher l = t.L;
            if (OnlyChosen(l)) return l.Inoperable.Value ? "damaged" : null;
            if (!Fits(l) || t.Slot >= t.C._attachmentPositions.Count) return "cannot be reloaded";
            if (l.Inoperable.Value) return "damaged";
            if (l._state != WeaponSystemLauncher.State.Idle || HasDuds(l)) return "the launcher is moving its load";
            WeaponBase r = At(t.C, t.Slot);
            if (r == null) return null;
            string ammo = r._ap._ammunitionFileName;
            if (Fire.Reserved(t, ammo) > 0) return "it belongs to an order";
            return MayTake(l, ammo) ? null : "it is about to be fired";
        }

        /// <summary>Not the round the launcher is about to fire.</summary>
        private static bool MayTake(WeaponSystemLauncher l, string ammo) { return !l._executingEngageTask || l._ammoForEngage?._ap?._ammunitionFileName != ammo || l.getLoadedAmmoCount(ammo) > 1; }

        /// <summary>The player's order: this type into this tube, now and whenever it is loaded again.</summary>
        public static bool Load(Tube t, string ammo)
        {
            if (Why(t) != null) return false;
            WeaponSystemLauncher l = t.L;
            Job old = Jobs.Find(j => j.C == t.C && j.Slot == t.Slot);
            if (old != null && old.Ammo == ammo) { old.ByPlayer = true; Of(t.C).Plan[t.Slot] = ammo; return true; }
            WeaponBase r = Fits(l) ? At(t.C, t.Slot) : null;
            bool there = r != null && r._ap._ammunitionFileName == ammo;
            if (!there && Spare(l._vwp._associatedMagazine, ammo) <= 0) return false;
            Of(t.C).Plan[t.Slot] = ammo;
            if (there || OnlyChosen(l) || IsEmpty(l) && l._isReloading) return true;      // an empty mount that reloads gets it with the rest
            if (old != null) { old.Ammo = ammo; old.Left = Each(l); old.ByPlayer = true; return true; }
            if (r != null) TakeOut(l, t.C, r);
            Begin(l, t.C, t.Slot, ammo, true);
            return true;
        }

        private static void Begin(WeaponSystemLauncher l, WeaponContainer c, int slot, string ammo, bool byPlayer) { Jobs.Add(new Job { L = l, C = c, Slot = slot, Ammo = ammo, Left = Each(l), ByPlayer = byPlayer }); }

        internal static void TakeOut(WeaponSystemLauncher l, WeaponContainer c, WeaponBase r)
        {
            string ammo = r._ap._ammunitionFileName;
            c._weapons.Remove(r);
            l._vwp._associatedMagazine.increaseAmmunitionCount(ammo);
            l.decreaseLoadedAmmoCount(ammo);
            r.destroyObject(false, false);
            WeaponBase other = l._containers.SelectMany(q => q._weapons).FirstOrDefault(w => w != null);
            l._ammunitionOnWeapon = other == null ? null : l._vwp._associatedMagazine.getAmmunitionByName(other._ap._ammunitionFileName);
        }

        internal static WeaponBase PutIn(WeaponSystemLauncher l, WeaponContainer c, int slot, string ammo)
        {
            WeaponMagazineSystem m = l._vwp._associatedMagazine;
            Ammunition a = m.getAmmunitionByName(ammo);
            if (a == null || m.getAmmunitionCount(ammo) <= 0 || c.IsAttachmentOccupied(slot) || !c.RestoreWeaponAt(a, slot)) return null;
            m.decreaseAmmunitionCount(ammo);
            l.increaseLoadedAmmoCount(ammo);
            l._ammunitionOnWeapon = a;
            return At(c, slot);
        }

        // ---- the ship's own habits ----

        /// <summary>At the start of a mission: a ship that carries anti-torpedo torpedoes has one in a tube on each side. A tube that has fired it is loaded with the next.</summary>
        public static int Equip(ObjectBase unit)
        {
            Ships.Add(unit);
            int n = 0;
            var mounts = unit._obp._weaponSystems.Where(Fits).Cast<WeaponSystemLauncher>().Where(IsMine).ToList();
            foreach (var side in mounts.GroupBy(l => Side(unit, l)))
            {
                if (side.Any(l => l._containers.Any(c => c._weapons.Any(w => w != null && IsAntiTorpedo(w._ap))))) continue;
                WeaponSystemLauncher l = side.Where(q => AntiTorpedo(q._vwp._associatedMagazine) != null).OrderBy(Slots).LastOrDefault();
                if (l == null) continue;
                string ammo = AntiTorpedo(l._vwp._associatedMagazine);
                WeaponContainer c = l._containers[l._containers.Count - 1];
                int slot = c._attachmentPositions.Count - 1;
                Of(c).Plan[slot] = ammo;
                WeaponBase r = At(c, slot);
                // in a saved game that has gone on for a while it waits for the next reload
                if (r == null || !IsUntouched(l._vwp._associatedMagazine) || l._state != WeaponSystemLauncher.State.Idle || !MayTake(l, r._ap._ammunitionFileName)) continue;
                TakeOut(l, c, r);
                if (PutIn(l, c, slot, ammo) != null) n++;
            }
            if (n > 0) Plugin.Log.LogInfo(unit.DisplayNameShort + ": " + n + " anti-torpedo torpedoes loaded");
            return n;
        }

        private static string AntiTorpedo(WeaponMagazineSystem m)
        {
            return m._ammunitionList.Where(a => a._ap._magazineAmmoCount > 0 && IsAntiTorpedo(a._ap)).OrderBy(a => a._ap._antiTorpedo ? 0 : 1).Select(a => a._ap._ammunitionFileName).FirstOrDefault();
        }

        private static int Side(ObjectBase unit, WeaponSystemLauncher l)
        {
            string where = Ciws.Where(unit, l);
            return where.EndsWith("port") ? -1 : where.EndsWith("starboard") ? 1 : 0;
        }

        /// <summary>Nothing has been fired from it yet: what is missing is in the tubes.</summary>
        private static bool IsUntouched(WeaponMagazineSystem m)
        {
            var fed = m._associatedWeaponSystems?.OfType<WeaponSystemLauncher>().Distinct().ToList() ?? new List<WeaponSystemLauncher>();
            return m._ammunitionList.All(a => !m._initialAmmoCount.TryGetValue(a, out int first) || a._ap._magazineAmmoCount + fed.Sum(l => l.getLoadedAmmoCount(a._ap._ammunitionFileName)) >= first);
        }

        /// <summary>What goes into an empty tube: the type chosen for it, else what it had before, else what the ship starts with.</summary>
        private static string Refill(WeaponSystemLauncher l, WeaponContainer c, int slot)
        {
            Rack r = Of(c);
            WeaponMagazineSystem m = l._vwp._associatedMagazine;
            var types = new List<string> { r.Plan[slot], r.Last[slot], m.getPreloadAmmunition(l._vwp._preloadAmmunitionIndex - 1)?._ap._ammunitionFileName };
            types.AddRange(m._ammunitionList.Select(a => a._ap._ammunitionFileName));
            return types.FirstOrDefault(a => Spare(m, a) > 0);
        }

        // ---- as time goes by ----

        public static void Tick()
        {
            double now = GameTime.missionElapsedTime, gone = now - _last;
            _last = now;
            Jobs.RemoveAll(j => j.L == null || j.L._baseObject == null || j.L._baseObject.IsDestroyed || gone < 0);
            if (gone > 0)
                foreach (Job j in Jobs.GroupBy(q => q.L).Select(g => g.First()).ToList())
                {
                    WeaponSystemLauncher l = j.L;
                    if (l._isReloading && IsEmpty(l)) { Jobs.RemoveAll(q => q.L == l); continue; }      // the game loads the whole mount
                    if (l._isReloading || l._state != WeaponSystemLauncher.State.Idle || l.Inoperable.Value || l.IsTubeHoldingWire()) continue;
                    j.Left -= gone;
                    if (j.Left > 0) continue;
                    Jobs.Remove(j);
                    PutIn(l, j.C, j.Slot, j.Ammo);
                }

            float real = Time.realtimeSinceStartup;
            if (real < _next) return;
            _next = real + 0.5f;
            Ships.RemoveWhere(u => u == null || u.IsDestroyed);
            foreach (ObjectBase unit in Ships) foreach (WeaponSystemLauncher l in unit._obp._weaponSystems.Where(Fits).Cast<WeaponSystemLauncher>()) if (IsMine(l)) TopUp(l);
        }

        /// <summary>The game waits until the last tube is empty. Here an empty tube is loaded at once, while the others stay ready.</summary>
        public static void TopUp(WeaponSystemLauncher l)
        {
            foreach (WeaponContainer c in l._containers) foreach (WeaponBase w in c._weapons) if (w?._ap != null && w._attachmentNumber >= 0 && w._attachmentNumber < c._attachmentPositions.Count) Of(c).Last[w._attachmentNumber] = w._ap._ammunitionFileName;
            if (l._isReloading || l._state != WeaponSystemLauncher.State.Idle || l.Inoperable.Value || l._isOffline || HasDuds(l) || IsEmpty(l) && l._executingEngageTask) return;
            foreach (WeaponContainer c in l._containers)
                for (int i = 0; i < c._attachmentPositions.Count; i++)
                {
                    if (c.IsAttachmentOccupied(i) || Jobs.Any(j => j.C == c && j.Slot == i)) continue;
                    string ammo = Refill(l, c, i);
                    if (ammo != null) Begin(l, c, i, ammo, false);
                }
        }

        // ---- called from the patches ----

        /// <summary>The reload time of an emptied mount is over. The game would load it only for the next order, or leave it empty.</summary>
        public static void Elapsed(WeaponSystemLauncher l)
        {
            if (!IsMine(l) || l._isReloading || l._state != WeaponSystemLauncher.State.Idle || l._executingEngageTask || !IsEmpty(l) || HasDuds(l)) return;
            foreach (WeaponContainer c in l._containers)
                for (int i = 0; i < c._attachmentPositions.Count; i++)
                {
                    string ammo = Refill(l, c, i);
                    if (ammo != null) PutIn(l, c, i, ammo);
                }
        }

        /// <summary>The game has loaded one type into the whole mount: give the tubes that are to hold another type theirs.</summary>
        public static void Arrange(WeaponContainer c, List<GameObject> shown)
        {
            if (!Racks.TryGetValue(c, out Rack rack) || rack.Plan.All(p => p == null)) return;
            WeaponSystemLauncher l = c._weaponSystem;
            if (l == null || !IsMine(l)) return;
            Ammunition before = l._ammunitionOnWeapon;
            for (int i = 0; i < rack.Plan.Length; i++)
            {
                string want = rack.Plan[i];
                WeaponBase r = At(c, i);
                if (want == null || r == null || r._ap._ammunitionFileName == want || Spare(l._vwp._associatedMagazine, want) <= 0 || !MayTake(l, r._ap._ammunitionFileName)) continue;
                int at = shown == null ? -1 : shown.IndexOf(r.gameObject);
                TakeOut(l, c, r);
                WeaponBase now = PutIn(l, c, i, want);
                if (at >= 0) { if (now != null) shown[at] = now.gameObject; else shown.RemoveAt(at); }
            }
            l._ammunitionOnWeapon = before;
        }

        /// <summary>A launcher looks for the round it is to fire. The game knows one type for the whole mount, and would send every other torpedo below to load that; here one tube is changed.</summary>
        /// <returns>true: the answer is in result</returns>
        public static bool Serve(WeaponSystemLauncher l, ref int result)
        {
            if (l._ammoForEngage?._ap == null || l._state != WeaponSystemLauncher.State.Idle || !IsMine(l) || l.IsTubeHoldingWire()) return false;
            string ammo = l._ammoForEngage._ap._ammunitionFileName;
            if (l._containers.Any(c => c.HasAmmo(ammo))) { l._ammunitionOnWeapon = l._ammoForEngage; return false; }
            List<Job> jobs = Jobs.Where(j => j.L == l).ToList();
            if (HasDuds(l) || IsEmpty(l) && jobs.Count == 0) return false;
            result = -1;
            if (!l._executingEngageTask || jobs.Any(j => j.Ammo == ammo)) return true;
            if (Spare(l._vwp._associatedMagazine, ammo) <= 0) { result = -2; return true; }
            Job other = jobs.Find(j => !j.ByPlayer);
            if (other != null) { other.Ammo = ammo; return true; }

            Ship ship = Ship.Holding(l);
            WeaponContainer best = null;
            int slot = -1, rank = int.MaxValue;
            foreach (WeaponContainer c in l._containers)
                for (int i = 0; i < c._attachmentPositions.Count; i++)
                {
                    if (jobs.Any(j => j.C == c && j.Slot == i)) continue;
                    WeaponBase r = At(c, i);
                    Tube t = ship?.Find(c)?.Slots.Find(q => q.Slot == i);
                    if (r != null && t != null && Fire.Reserved(t, r._ap._ammunitionFileName) > 0) continue;
                    int k = r == null ? 0 : IsAntiTorpedo(r._ap) ? 2 : 1;
                    if (k < rank) { rank = k; best = c; slot = i; }
                }
            if (best == null) return true;
            WeaponBase old = At(best, slot);
            if (old != null) TakeOut(l, best, old);
            Begin(l, best, slot, ammo, false);
            return true;
        }
    }
}
