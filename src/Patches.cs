using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using SeaPower;
using SeapowerUI;
using SeapowerUI.ViewModels;
using UnityEngine;

namespace VlsCellMenu
{
    internal static class Patches
    {
        private static readonly FieldInfo Malfunction = AccessTools.Field(typeof(WeaponSystemLauncher), "_lastLaunchMalfunction");

        public static void Apply(Harmony h)
        {
            if (Malfunction == null || Hatches.ShowWeapons == null || !Defense.Found || !Ciws.Found || !Rails.Found || !SubTubes.Found || !Covers.Found || !Wires.Found) throw new MissingMemberException("launcher internals");
            Type l = typeof(WeaponSystemLauncher);
            Hook(h, AccessTools.Method(l, "getContainer"), nameof(ChooseCell), nameof(ChooseCellAfter));
            Hook(h, AccessTools.Method(l, "closeHatches", new[] { typeof(int), typeof(float) }), nameof(CloseHatch), null);
            Hook(h, AccessTools.Method(l, "openHatches", new[] { typeof(int) }), nameof(OpenHatch), null);
            Hook(h, AccessTools.Method(l, "launch", new[] { typeof(int), typeof(ObjectBase), typeof(Vector3), typeof(Vector3), typeof(float) }), nameof(LaunchBefore), nameof(LaunchAfter));
            Hook(h, AccessTools.Method(l, "unloadSystem"), nameof(RailsUnload), null);
            Hook(h, AccessTools.Method(l, "triggerLoadSystem"), nameof(RailsLoad), null);
            Hook(h, AccessTools.Method(typeof(WeaponSystem), "closeSystem"), nameof(RailsLower), null);
            Hook(h, AccessTools.Method(l, "BeginFailedCleanup"), nameof(CleansUp), null);
            Hook(h, AccessTools.Method(l, "SaveStateToFile", new[] { typeof(IniHandler), typeof(string), typeof(bool) }), null, nameof(TubesSaved));
            Hook(h, AccessTools.Method(l, "LoadStateFromFile", new[] { typeof(IniHandler), typeof(string), typeof(bool) }), null, nameof(TubesRead));
            Hook(h, AccessTools.Method(l, "RequestPrep"), nameof(RailsPrepare), null);
            Hook(h, AccessTools.Method(l, "OnReloadTimerElapsed"), null, nameof(MountReady));
            Hook(h, AccessTools.Method(typeof(WeaponContainer), "load", new[] { typeof(Ammunition), typeof(bool) }), null, nameof(MountLoaded));
            Hook(h, AccessTools.Method(typeof(WeaponContainer), "load", new[] { typeof(Ammunition), typeof(List<GameObject>).MakeByRefType() }), null, nameof(MountLoadedByGear));
            Hook(h, AccessTools.Method(typeof(Torpedo), "TorpedoLaunchSettings"), null, nameof(TorpedoSet));
            Hook(h, Wires.Switch, nameof(SeekerSwitched), null);
            Hook(h, AccessTools.Method(l, "TryHandOverToBearingLauncher"), nameof(HandOver), null);
            Hook(h, AccessTools.Method(typeof(WeaponSelector), "isWeaponSystemUsable",
                new[] { typeof(WeaponSystem), typeof(Ammunition), typeof(ObjectBase), typeof(bool), typeof(bool), typeof(bool) }), null, nameof(Usable));
            HarmonyMethod Own(string n) => new HarmonyMethod(typeof(Patches), n);
            h.Patch(Need(AccessTools.Method(typeof(AI), "SelectLauncherAmmoForAutoEngage")), prefix: Own(nameof(DecideBefore)), finalizer: Own(nameof(DecideAfter)));
            h.Patch(Need(AccessTools.Method(typeof(AI), "SelectGunAmmoForAutoEngage")), prefix: Own(nameof(GunDecideBefore)), finalizer: Own(nameof(GunDecideAfter)));
            Hook(h, AccessTools.Method(typeof(WeaponSystemGun), "fire"), nameof(NavalGunFires), null);
            Hook(h, AccessTools.Method(typeof(AI), "AutoAttackOpponentInRange"), null, nameof(AttackAfter));
            h.Patch(Need(AccessTools.Method(typeof(AI), "AutoAttackSalvoSize")), postfix: new HarmonyMethod(typeof(Patches), nameof(Salvo)) { priority = Priority.Last });   // after the limits of other mods
            Hook(h, AccessTools.Method(typeof(WeaponBase), "CommonLaunchSettings"), null, nameof(Away));
            Hook(h, AccessTools.Method(typeof(WeaponBase), "destroyObject"), nameof(Ended), null);
            Hook(h, AccessTools.Method(typeof(TaskforceWeaponReportExtensions), "RecordWeaponHitUnit"), nameof(HitUnit), null);
            Hook(h, AccessTools.Method(typeof(TaskforceWeaponReportExtensions), "RecordWeaponHitWeapon"), nameof(HitWeapon), null);
            Hook(h, AccessTools.Method(typeof(WeaponSystemCIWS), "AquireTarget"), nameof(GunTracks), null);
            Hook(h, AccessTools.Method(typeof(WeaponSystemCIWS), "StartFire"), nameof(GunFires), null);
            Hook(h, AccessTools.Method(typeof(WeaponSystemChaff), "launchChaff"), nameof(ChaffGoes), null);
            h.Patch(Need(AccessTools.Method(typeof(ObjectBase), "LaunchChaff")), prefix: Own(nameof(ChaffOrdered)), finalizer: Own(nameof(ChaffOrderedAfter)));
            Hook(h, AccessTools.Method(typeof(Vessel), "launchNoisemaker"), nameof(NoiseGoes), null);
            Hook(h, AccessTools.Method(typeof(Submarine), "launchNoisemaker"), nameof(NoiseGoes), null);
            Hook(h, AccessTools.Method(typeof(ObjectBase), "CeaseFire"), null, nameof(CeasedFire));
            Hook(h, AccessTools.Constructor(typeof(UnitStatusViewModel), new[] { typeof(MainGameViewModel) }), null, nameof(StatusCreated));
            Hook(h, AccessTools.Method(typeof(UnitStatusViewModel), "SwitchUnit"), null, nameof(StatusSwitched));
            Hook(h, AccessTools.Constructor(typeof(UnitStatusView), Type.EmptyTypes), null, nameof(StatusViewCreated));
        }

        private static void Hook(Harmony h, MethodBase target, string before, string after)
        {
            if (target == null) throw new MissingMethodException("a function used by " + (before ?? after));
            h.Patch(target,
                before == null ? null : new HarmonyMethod(typeof(Patches), before),
                after == null ? null : new HarmonyMethod(typeof(Patches), after));
        }

        private static MethodBase Need(MethodBase m) { return m ?? throw new MissingMethodException("a function of the ship's fire control"); }

        private static void Guard(Action a)
        {
            try { a(); } catch (Exception e) { Plugin.Log.LogError(e); }
        }

        // ---- which cell fires ----

        private static bool ChooseCell(WeaponSystemLauncher __instance, ref int __result)
        {
            if (SubTubes.Manages(__instance))
            {
                __result = -1;
                try { __result = SubTubes.Choose(__instance); } catch (Exception e) { Plugin.Log.LogError(e); }
                return false;
            }
            Shot s = Fire.Current(__instance);
            if (s == null || s.FromStock && s.State == ShotState.Assigned) return !Served(__instance, ref __result);
            __result = -2;   // out of ammunition: the game ends the engagement
            if (s.State != ShotState.Assigned) return false;
            WeaponContainer c = s.T.C;
            if (__instance._vwp._perContainerReload)
            {
                if (__instance.getMagazineAmmoCount(s.Ammo) > 0) __result = c.HasReadyCell() ? s.T.Index : -1;
            }
            else if (c.HasAmmo(s.Ammo)) { s.T.PutFirst(); __result = s.T.Index; }
            return false;
        }

        private static bool Served(WeaponSystemLauncher l, ref int result)
        {
            int answer = result;
            try { if (!Gear.Serve(l, ref answer)) return false; } catch (Exception e) { Plugin.Log.LogError(e); return false; }
            result = answer;
            return true;
        }

        private static void ChooseCellAfter(WeaponSystemLauncher __instance, ref int __result)
        {
            if (__result < 0 || __instance._ammoForEngage == null || SubTubes.Manages(__instance)) return;
            Shot current = Fire.Current(__instance);
            if (current != null && !current.FromStock) return;
            ObjectBase unit = __instance._baseObject;
            if (unit == null || !unit.IsPlayerObject || Fire.Queue.Count == 0 && !Ship.IsVls(__instance)) return;
            try
            {
                Ship ship = Ship.Holding(__instance);
                if (ship == null) return;
                string ammo = __instance._ammoForEngage._ap._ammunitionFileName;
                int n = __instance._containers.Count;
                bool dry = false;
                for (int k = 0; k < n; k++)
                {
                    int i = (__result + k) % n;
                    Tube t = ship.Find(__instance._containers[i]);
                    if (t == null || (t.Mag != null && !t.C.HasReadyCell())) continue;
                    if (!SubTubes.IsWet(t)) { dry = true; continue; }
                    Tube.Seat(t.Slots);
                    Tube free = t.Slots.Find(q => q.Count(ammo) > Fire.Reserved(q, ammo));
                    if (free != null) { free.PutFirst(); __result = i; return; }
                }
                // every round of this type waits for the player: hold, rather than fire one of those
                if (dry || current == null && !Fire.LeavesRoundsFor(__instance, ammo)) __result = -1;
            }
            catch (Exception e) { Plugin.Log.LogError(e); }
        }

        private static void Usable(WeaponSystem w, Ammunition ammo, ObjectBase targetObject, ref bool __result)
        {
            if (!__result || Fire.Asking || ammo?._ap == null) return;
            string name = ammo._ap._ammunitionFileName;
            if (w is WeaponSystemLauncher l && !SubTubes.MayUse(l, name)) { __result = false; return; }
            if (!Fire.LeavesRoundsFor(w, name) || Defense.Vetoes(w, name, targetObject, ammo._ap)) __result = false;
        }

        // ---- Defense Mode ----

        private static void DecideBefore() { Defense.Deciding(true); }
        private static void DecideAfter() { Defense.Deciding(false); }
        private static void AttackAfter(AI __instance) { Guard(() => Defense.AfterAttack(__instance)); }

        private static void Salvo(AI __instance, ObjectBase targetObject, Ammunition ammo, ref int __result)
        {
            try { __result = Defense.Salvo(__instance, targetObject, ammo, __result); }
            catch (Exception e) { Plugin.Log.LogError(e); }
        }

        private static void Away(WeaponBase __instance, ObjectBase targetObject, WeaponSystem weaponSystem, bool isSubmunition)
        {
            Guard(() =>
            {
                if (isSubmunition) { Fates.Dropped(__instance._parentWeapon, __instance); return; }
                if (__instance is Torpedo fish) Settle.Fit(fish);
                Fates.Launched(__instance, targetObject, weaponSystem);
                Volley.Away(__instance, targetObject, weaponSystem);
            });
        }

        private static void Ended(WeaponBase __instance) { Guard(() => Fates.Ended(__instance)); }
        private static void HitUnit(WeaponBase weapon, ObjectBase hitObject) { Guard(() => Fates.Hit(weapon, hitObject)); }
        private static void HitWeapon(WeaponBase weapon) { Guard(() => Fates.Hit(weapon, null)); }

        private static bool HandOver(WeaponSystemLauncher __instance) { return Fire.Current(__instance) == null; }

        // ---- CIWS ----

        private static bool GunTracks(WeaponSystemCIWS __instance)
        {
            try { return Ciws.MayTrack(__instance); } catch (Exception e) { Plugin.Log.LogError(e); return true; }
        }

        private static bool GunFires(WeaponSystemCIWS __instance)
        {
            try { return Ciws.MayFire(__instance) || Ciws.Ask(__instance); } catch (Exception e) { Plugin.Log.LogError(e); return true; }
        }

        // ---- naval guns ----

        private static void GunDecideBefore() { Guns.Deciding(true); }
        private static void GunDecideAfter() { Guns.Deciding(false); }

        private static bool NavalGunFires(WeaponSystemGun __instance)
        {
            try { return Guns.MayFire(__instance); } catch (Exception e) { Plugin.Log.LogError(e); return true; }
        }

        // ---- countermeasures ----

        private static void ChaffOrdered() { Decoys.Ordered(true); }
        private static void ChaffOrderedAfter() { Decoys.Ordered(false); }

        private static bool ChaffGoes(WeaponSystemChaff __instance)
        {
            // asked every frame while a missile is near; between salvos there is nothing to ask for
            try { return !__instance.readyToLaunch() || Decoys.MayLaunch(__instance._baseObject, true, __instance); } catch (Exception e) { Plugin.Log.LogError(e); return true; }
        }

        private static bool NoiseGoes(ObjectBase __instance)
        {
            try { return Decoys.MayLaunch(__instance, false); } catch (Exception e) { Plugin.Log.LogError(e); return true; }
        }

        // ---- hatches ----

        private static bool CloseHatch(WeaponSystemLauncher __instance, int containerId)
        {
            return !SubTubes.Manages(__instance) && Hatches.AllowClose(__instance._containers[containerId]);
        }

        private static bool OpenHatch(WeaponSystemLauncher __instance, int containerId, ref bool __result)
        {
            try
            {
                bool tube = SubTubes.Manages(__instance);
                if (tube ? !SubTubes.IsReady(SubTubes.Of(__instance._containers[containerId])) : !SubTubes.IsWet(__instance, __instance._containers[containerId])) { __result = false; return false; }
                if (tube) return true;
                if (!Covers.Clear(__instance, __instance._containers[containerId])) { __result = false; return false; }
            }
            catch (Exception e) { Plugin.Log.LogError(e); }
            // the last step before a launch: here an arm on Semi-Automatic waits
            try { if (!Rails.MayFire(__instance)) { __result = false; return false; } } catch (Exception e) { Plugin.Log.LogError(e); }
            // the pause between two missiles of a submarine; the hatch may open meanwhile
            try { if ((__instance._containers[containerId]._areHatchesOpen || __instance._containers[containerId]._openAnimation == null) && Pace.Left(__instance) > 0) { __result = false; return false; } } catch (Exception e) { Plugin.Log.LogError(e); }
            Guard(() => Hatches.BeforeGameOpens(__instance._containers[containerId]));
            return true;
        }

        // ---- rails ----

        private static bool RailsUnload(WeaponSystemLauncher __instance, ref bool __result)
        {
            try { if (Rails.MayUnload(__instance) && Preload.MayUnload(__instance)) return true; } catch (Exception e) { Plugin.Log.LogError(e); return true; }
            __result = true;
            return false;
        }

        private static bool RailsLoad(WeaponSystemLauncher __instance)
        {
            try { return !SubTubes.Manages(__instance) && Rails.MayLoad(__instance); } catch (Exception e) { Plugin.Log.LogError(e); return true; }
        }

        private static bool RailsPrepare(WeaponSystemLauncher __instance)
        {
            try { return !SubTubes.Manages(__instance) && Rails.MayPrepare(__instance); } catch (Exception e) { Plugin.Log.LogError(e); return true; }
        }

        private static bool RailsLower(WeaponSystem __instance)
        {
            try { return SubTubes.MayShut(__instance) && Rails.MayLower(__instance); } catch (Exception e) { Plugin.Log.LogError(e); return true; }
        }

        // ---- submarines ----

        private static bool CleansUp(WeaponSystemLauncher __instance) { return !SubTubes.Manages(__instance); }
        private static void TubesSaved(WeaponSystemLauncher __instance, IniHandler ini, string sectionName, bool isCampaignStateSave) { if (!isCampaignStateSave) Guard(() => { SubTubes.Save(__instance, ini, sectionName); Covers.Save(__instance, ini, sectionName); }); }
        private static void TubesRead(WeaponSystemLauncher __instance, IniHandler ini, string sectionName, bool isCampaignStateSave) { if (!isCampaignStateSave) Guard(() => { SubTubes.Read(__instance, ini, sectionName); Covers.Read(__instance, ini, sectionName); }); }

        // ---- torpedoes ----

        private static void MountReady(WeaponSystemLauncher __instance) { Guard(() => Gear.Elapsed(__instance)); }
        private static void MountLoaded(WeaponContainer __instance) { Guard(() => Gear.Arrange(__instance, null)); }
        private static void MountLoadedByGear(WeaponContainer __instance, List<GameObject> spawnedObjects) { Guard(() => Gear.Arrange(__instance, spawnedObjects)); }
        private static void TorpedoSet(Torpedo __instance) { Guard(() => Settle.Launched(__instance)); }

        private static bool SeekerSwitched(SeekerBase __instance, bool active) { return active || !Wires.KeepsOn(__instance); }

        // ---- launches ----

        private static void LaunchBefore(WeaponSystemLauncher __instance, out int __state)
        {
            Rails.Launching(__instance);
            __state = __instance._ammoForEngage == null ? 0 : Ship.Stock(__instance, __instance._ammoForEngage._ap._ammunitionFileName);
        }

        private static void LaunchAfter(WeaponSystemLauncher __instance, int containerIdx, bool __result, int __state)
        {
            Rails.Launching(null);
            if (containerIdx >= 0 && containerIdx < __instance._containers.Count) Guard(() => SubTubes.Launched(__instance, __instance._containers[containerIdx], __result));
            if (containerIdx < 0 || containerIdx >= __instance._containers.Count || __instance._ammoForEngage == null) return;
            if (__result) Guard(() => Pace.Launched(__instance, __instance._ammoForEngage._ap));
            Guard(() =>
            {
                ObjectBase unit = __instance._baseObject;
                Ship ship = unit != null && unit.IsPlayerObject ? Ship.Holding(__instance) : null;
                if (ship == null) return;
                WeaponContainer c = __instance._containers[containerIdx];
                string ammo = __instance._ammoForEngage._ap._ammunitionFileName;
                List<Tube> slots = ship.Find(c)?.Slots;
                Tube t = Fire.Current(__instance)?.T ?? slots?.Find(q => q.Count(ammo) > Fire.Reserved(q, ammo)) ?? slots?.Find(q => q.Count(ammo) > 0);
                if (__result)
                {
                    Fire.Count(__instance, c, __instance._targetObject);
                    if (!ship.IsDeck || Rails.IsArm(__instance)) Volley.Launched(ship, __instance._targetObject, ammo);
                }
                if (t != null && t.Mag != null && Ship.Stock(__instance, ammo) < __state) t.Mag.Spent(t, ammo);
                Fire.Fired(__instance, containerIdx, __result, (bool)Malfunction.GetValue(__instance));
                Hatches.Launched(c, __result);
            });
        }

        private static void CeasedFire(ObjectBase __instance, bool report)
        {
            if (report) Guard(() => Fire.CeaseFire(__instance));
        }

        // ---- the Unit Status window ----

        private static void StatusCreated(UnitStatusViewModel __instance) { Guard(() => Tab.AddTo(__instance)); }
        private static void StatusSwitched(UnitStatusViewModel __instance) { Guard(() => Tab.UnitChanged(__instance)); }
        private static void StatusViewCreated(UnitStatusView __instance) { Guard(() => Tab.ViewCreated(__instance)); }
    }
}
