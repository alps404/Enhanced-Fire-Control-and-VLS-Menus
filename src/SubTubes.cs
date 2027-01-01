using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using SeaPower;

namespace VlsCellMenu
{
    internal enum Water { Dry, Flooding, Flooded, Draining }
    internal enum Door { Shut, Opening, Open, Closing }

    /// <summary>One torpedo tube of a submarine, or the water in one of its missile tubes.</summary>
    internal sealed class Chamber
    {
        public WeaponSystemLauncher L;
        public WeaponContainer C;
        public Water Water;
        public double Left;            // seconds until the pumps are done
        public Door Door;
        public double DoorLeft;        // only for a door the model does not have
        public string Coming;          // the type being loaded
        public double LoadLeft;
        public WeaponBase Fired;       // the last weapon that left this tube
        public string Last;            // and its type
        public bool IsMissileTube;     // in the VLS: water only, its hatch is the business of Hatches
    }

    /// <summary>
    /// The torpedo tubes of the player's submarines, worked by hand: load a dry tube, flood it, open its outer door, fire. The game does all that by itself at the moment of launch and shuts the door
    /// after three seconds. Here nothing moves without an order: the door stays as it is, and shutting it cuts the wire of a torpedo still guided through it. Missile tubes have to be flooded too.
    /// Submarines of other sides are left to the game.
    /// </summary>
    internal static class SubTubes
    {
        private static readonly Dictionary<WeaponContainer, Chamber> All = new Dictionary<WeaponContainer, Chamber>();
        private static readonly HashSet<WeaponSystemLauncher> Mine = new HashSet<WeaponSystemLauncher>();       // torpedo tubes taken over from the game
        private static readonly Dictionary<WeaponSystemLauncher, string> Saved = new Dictionary<WeaponSystemLauncher, string>();
        private static readonly Dictionary<WeaponSystemLauncher, bool> Submerged = new Dictionary<WeaponSystemLauncher, bool>();
        private static readonly HashSet<object> Told = new HashSet<object>();
        private static readonly FieldInfo Pending = AccessTools.Field(typeof(WeaponSystemLauncher), "_failedUnloadPending"), OpenAnimation = AccessTools.Field(typeof(WeaponSystem), "_openSystemAnimation");
        private static double _last;
        private static float _next;
        private static bool _shutting;        // this mod itself asks the game to shut a door
        private const string Key = "FireControlTubes";
        private const double DoorTime = 4;

        public static bool Found { get { return Pending != null && OpenAnimation != null; } }

        // ---- which tubes ----

        /// <summary>A torpedo tube in the hull of one of the player's submarines, whether or not it has been taken over yet.</summary>
        public static bool Claims(WeaponSystem w)
        {
            return w is WeaponSystemLauncher l && l._baseObject is Submarine && Settings.ManualTubes && l._weaponType == WeaponSystem.WeaponType.Torpedo && l._baseObject.IsPlayerObject && l._vwp != null && !l._vwp._perContainerReload && !l._vwp._isMountRotatable
                && l._containers != null && l._containers.Count > 0 && l._containers.All(c => c._attachmentPositions.Count == 1);
        }

        public static bool Has(Ship deck) { return deck != null && deck.Launchers.Any(Claims); }

        /// <summary>Worked by hand from now on.</summary>
        public static bool Manages(WeaponSystemLauncher l) { return Mine.Count > 0 && Mine.Contains(l); }

        /// <summary>Null until the tube has been taken over, a moment after the mission has loaded.</summary>
        public static Chamber Of(WeaponContainer c) { return c != null && All.TryGetValue(c, out Chamber h) ? h : null; }

        internal static ObjectCodeAnimation SystemDoor(WeaponSystemLauncher l) { return (ObjectCodeAnimation)OpenAnimation.GetValue(l); }
        /// <summary>The files of some boats make the door part of the launcher, not of the tube.</summary>
        private static bool ByLauncher(Chamber h) { return h.C._openAnimation == null && h.L._containers.Count == 1 && SystemDoor(h.L) != null; }

        public static WeaponBase Round(Chamber h) { return h.C._weapons.Find(w => w != null && w._ap != null && !w.isLaunched()); }
        public static string Ammo(Chamber h) { return Round(h)?._ap._ammunitionFileName; }
        public static bool HasDud(Chamber h) { return h.C._failedWeapons.Count > 0; }

        /// <summary>The torpedo this tube still guides by wire, or null.</summary>
        public static WeaponBase Guided(Chamber h)
        {
            if (h.Fired != null && !h.Fired.IsDestroyed && h.Fired._onWire) return h.Fired;
            return h.L._containers.Count == 1 && h.L.IsTubeHoldingWire() ? h.L.FirstWeaponOnWire() : null;
        }

        // ---- what the player may do now; null: go ahead ----

        public static string WhyNotLoad(Chamber h)
        {
            if (h.L.Inoperable.Value) return "the tube is damaged";
            if (h.L._vwp._associatedMagazine == null) return "there is no magazine";
            if (h.Door != Door.Shut) return "shut the outer door first";
            if (h.Water != Water.Dry) return "drain the tube first";
            string ammo = Ammo(h);
            if (ammo != null && Fire.Reserved(h.C, ammo) > 0) return "it belongs to an order";
            return null;
        }

        public static string WhyNotFlood(Chamber h)
        {
            if (h.L.Inoperable.Value) return "the tube is damaged";
            return h.Coming != null ? "it is being loaded" : h.Water == Water.Flooded ? "it is flooded" : null;
        }

        public static string WhyNotDrain(Chamber h)
        {
            if (h.L.Inoperable.Value) return "the tube is damaged";
            if (h.Water == Water.Dry) return "it is dry";
            if (h.IsMissileTube) return HatchShut(h) ? null : "shut the hatch first";
            return h.Door != Door.Shut ? "shut the outer door first" : null;
        }

        public static string WhyNotOpen(Chamber h)
        {
            if (h.L.Inoperable.Value) return "the tube is damaged";
            return h.Water != Water.Flooded ? "flood the tube first" : h.Door == Door.Closing ? "the door is moving" : null;
        }

        public static string WhyNotShut(Chamber h) { return h.L.Inoperable.Value ? "the tube is damaged" : h.Door == Door.Opening ? "the door is moving" : null; }

        // ---- the player's orders ----

        public static bool Flood(Chamber h)
        {
            if (WhyNotFlood(h) != null) return false;
            if (h.Water == Water.Flooding) return true;
            h.Left = Settings.FloodTime * (h.Water == Water.Draining ? Share(h.Left, Settings.DrainTime) : 1);      // turned round half way: the other half is still to go
            h.Water = Water.Flooding;
            return true;
        }

        public static bool Drain(Chamber h)
        {
            if (WhyNotDrain(h) != null) return false;
            if (h.Water == Water.Draining) return true;
            h.Left = Settings.DrainTime * (h.Water == Water.Flooding ? Share(h.Left, Settings.FloodTime) : 1);
            h.Water = Water.Draining;
            return true;
        }

        private static double Share(double left, double all) { return all <= 0 ? 0 : 1 - Math.Max(0, Math.Min(1, left / all)); }

        public static bool Open(Chamber h)
        {
            if (WhyNotOpen(h) != null) return false;
            if (h.Door != Door.Shut) return true;
            h.Door = Door.Opening;
            h.DoorLeft = DoorTime;
            h.C._triggerCloseAnimation = false;
            if (h.C._openAnimation != null) h.C.openHatches();
            else if (ByLauncher(h)) h.L.openSystem();
            return true;
        }

        /// <summary>A torpedo still on the wire loses it.</summary>
        public static bool Shut(Chamber h)
        {
            if (WhyNotShut(h) != null) return false;
            if (h.Door != Door.Open) return true;
            CutWire(h);
            h.Door = Door.Closing;
            h.DoorLeft = DoorTime;
            if (h.C._openAnimation != null) h.C.closeHatches();
            else if (ByLauncher(h)) { _shutting = true; try { h.L.closeSystem(0); } finally { _shutting = false; } }
            return true;
        }

        private static void CutWire(Chamber h)
        {
            WeaponBase w = Guided(h);
            if (w == null) return;
            w.BreakWire();
            Alert.Raise(h.L._baseObject, "Outer door shut: the wire of " + w._ap._displayedName + " is cut");
        }

        /// <summary>Another round into a dry tube. The one in it goes back to the magazine at once.</summary>
        public static bool Load(Chamber h, string ammo)
        {
            if (WhyNotLoad(h) != null) return false;
            if (h.Coming == ammo || h.Coming == null && Ammo(h) == ammo) return true;
            if (!Calibre.Fits(h.L, ammo) || Spare(h.L._vwp._associatedMagazine, ammo) <= 0) return false;
            WeaponBase old = Round(h);
            if (old != null) Gear.TakeOut(h.L, h.C, old);
            h.C.ClearFailedWeapons();
            h.Coming = ammo;
            h.LoadLeft = Math.Max(0, h.L._vwp._magazineReloadTime);
            return true;
        }

        public static void StopLoading(Chamber h) { h.Coming = null; h.LoadLeft = 0; }

        /// <summary>Rounds in the magazine that are not on their way into a tube.</summary>
        public static int Spare(WeaponMagazineSystem m, string ammo) { return m.getAmmunitionCount(ammo) - All.Values.Count(h => h.Coming == ammo && h.L._vwp._associatedMagazine == m); }

        // ---- firing ----

        /// <summary>Flooded, and the outer door is open.</summary>
        public static bool IsReady(Chamber h) { return h != null && h.Water == Water.Flooded && h.Door == Door.Open && h.Coming == null; }

        /// <summary>What an order for this tube still waits for, or null.</summary>
        public static string Waits(Tube t)
        {
            if (!Manages(t.L)) return WaitsForWater(t);
            Chamber h = Of(t.C);
            if (h == null || IsReady(h)) return null;
            string tube = "tube " + t.Number;
            switch (h.Water)
            {
                case Water.Dry: case Water.Draining: return "flood " + tube;
                case Water.Flooding: return tube + " is flooding, " + Reload.Clock(h.Left) + " left";
                default: return h.Door == Door.Opening ? "the outer door of " + tube + " is opening" : "open the outer door of " + tube;
            }
        }

        private static bool CanFire(WeaponContainer c, string ammo) { return c.HasAmmo(ammo) && IsReady(Of(c)); }

        /// <summary>Has this launcher a tube that the boat may fire such a round from now?</summary>
        public static bool HasReady(WeaponSystemLauncher l, string ammo) { return l._containers.Any(c => CanFire(c, ammo) && Fire.Reserved(c, ammo) == 0); }

        /// <summary>For the boat's own fire control, and for orders given on the map.</summary>
        public static bool MayUse(WeaponSystemLauncher l, string ammo)
        {
            if (!(l._baseObject is Submarine)) return true;
            if (Manages(l)) return HasReady(l, ammo);
            Ship ship = Ship.IsVls(l) ? Ship.Of(l._baseObject) : null;
            if (ship == null) return true;
            List<Tube> tubes = ship.Tubes.Where(t => t.L == l).ToList();
            return tubes.Count == 0 || !NeedsWater(tubes[0]) || tubes.Any(t => IsWet(t) && t.Count(ammo) > Fire.Reserved(t, ammo));
        }

        /// <summary>The tube the launcher fires from. -1: wait, -2: there is none.</summary>
        public static int Choose(WeaponSystemLauncher l)
        {
            string ammo = l._ammoForEngage?._ap?._ammunitionFileName;
            if (ammo == null) return -1;
            Shot s = Fire.Current(l);
            if (s != null)
            {
                if (s.State != ShotState.Assigned || !s.T.C.HasAmmo(ammo)) return -2;
                return IsReady(Of(s.T.C)) && !l.IsTubeHoldingWire() ? s.T.Index : -1;
            }
            if (Ship.Stock(l, ammo) == 0) return -2;
            if (!l.IsTubeHoldingWire())
                for (int i = 0; i < l._containers.Count; i++) if (CanFire(l._containers[i], ammo) && Fire.Reserved(l._containers[i], ammo) == 0) return i;
            // an order given on the map: back to the boat's list, until some tube is ready for it
            if (l._executingEngageTask) l.ReturnEngageTask();
            return -1;
        }

        /// <summary>A launch, or a misfire: the tube stays flooded and its door open. The game begins to reload by itself; here the player does.</summary>
        public static void Launched(WeaponSystemLauncher l, WeaponContainer c, bool left)
        {
            Chamber h = Of(c);
            if (h == null || !Manages(l)) return;
            string ammo = l._ammoForEngage?._ap?._ammunitionFileName;
            if (ammo != null) h.Last = ammo;
            if (left) h.Fired = l._launchedWeapons.LastOrDefault();
            StopReload(l);
        }

        private static void StopReload(WeaponSystemLauncher l)
        {
            l._isReloading = false;
            foreach (WeaponSystem w in l._vwp._sharesReloadWithSystems) if (w is WeaponSystemLauncher q && Manages(q)) q._isReloading = false;
        }

        /// <summary>The game would shut the launcher's own door after a launch.</summary>
        public static bool MayShut(WeaponSystem w) { return _shutting || Hatches.MayShut(w) && (Mine.Count == 0 || Mine.Count == 0 || !(w is WeaponSystemLauncher l) || !Manages(l) || SystemDoor(l) == null || !l._containers.Any(c => Of(c) is Chamber h && ByLauncher(h))); }

        // ---- missile tubes ----

        /// <summary>Must this cell be flooded before its hatch opens? Only for missiles that can be launched submerged: others leave at the surface, from a dry tube.</summary>
        public static bool NeedsWater(Tube t)
        {
            WeaponSystemLauncher l = t.L;
            if (t.OnDeck || l == null || !(l._baseObject is Submarine) || !Settings.ManualTubes || !l._baseObject.IsPlayerObject) return false;
            if (Submerged.TryGetValue(l, out bool yes)) return yes;
            List<string> types = Ciws.AmmoOf(l).ToList();
            if (types.Count == 0) return false;
            return Submerged[l] = types.Any(a => (l._baseObject.getAmmunitionByName(a)?._ap._maxDepthUnity ?? 0) > 0);
        }

        /// <summary>The water under one hatch. Dry when the mission starts.</summary>
        public static Chamber OfCell(Cell cell)
        {
            Tube t = (cell.Under ?? cell).Tubes[0];
            if (All.TryGetValue(t.C, out Chamber h)) return h;
            return All[t.C] = new Chamber { L = t.L, C = t.C, IsMissileTube = true };
        }

        public static bool IsWet(Tube t) { return !NeedsWater(t) || OfCell(t.Cell).Water == Water.Flooded; }

        private static string WaitsForWater(Tube t)
        {
            if (IsWet(t)) return Covers.Waits(t);
            Chamber h = OfCell(t.Cell);
            return h.Water == Water.Flooding ? "cell " + t.Cell.Label + " is flooding, " + Reload.Clock(h.Left) + " left" : "flood cell " + t.Cell.Label;
        }

        private static bool HatchShut(Chamber h)
        {
            Ship ship = Ship.Of(h.L._baseObject);
            Cell cell = ship?.Find(h.C)?.Cell;
            return cell == null || ship.Cells.Where(c => c == cell || c.Under == cell).All(c => c.Tubes.All(t => !Hatches.IsOpen(t) && !Hatches.IsMoving(t)));
        }

        /// <summary>The container of a launcher whose hatch the game wants to open.</summary>
        public static bool IsWet(WeaponSystemLauncher l, WeaponContainer c)
        {
            if (!(l._baseObject is Submarine) || !l._baseObject.IsPlayerObject || !Settings.ManualTubes) return true;
            Tube t = Ship.Of(l._baseObject)?.Find(c);
            return t == null || IsWet(t);
        }

        // ---- as time goes by ----

        public static void Tick()
        {
            double now = GameTime.missionElapsedTime, gone = now - _last;
            _last = now;
            if (gone < 0) gone = 0;
            if (All.Count > 0) foreach (Chamber h in All.Values.ToList()) Step(h, gone);

            float real = UnityEngine.Time.realtimeSinceStartup;
            if (real < _next) return;
            _next = real + 1f;
            foreach (Chamber h in All.Values.Where(h => h.L == null || h.L._baseObject == null || h.L._baseObject.IsDestroyed).ToList()) { All.Remove(h.C); Mine.Remove(h.L); Submerged.Remove(h.L); }
            foreach (WeaponSystemLauncher l in Saved.Keys.Where(l => l._baseObject == null).ToList()) Saved.Remove(l);
            Taskforce tf = Globals._playerTaskforce;
            if (!Settings.ManualTubes || tf == null || !Singleton<SceneCreator>.InstanceExists() || !Singleton<SceneCreator>.Instance.IsLoadingDone) return;
            foreach (ObjectBase unit in tf._taskforceSubmarines.ToList())
            {
                if (unit == null || unit.IsDestroyed || unit._obp?._weaponSystems == null) continue;
                try { Begin(unit); Remind(unit); } catch (Exception e) { Plugin.Log.LogError("Torpedo tubes of " + unit.DisplayNameShort + ": " + e); }
            }
        }

        internal static void Step(Chamber h, double gone)
        {
            if (h.L == null || h.L._baseObject == null || h.L.Inoperable.Value) return;
            if (h.Water == Water.Flooding || h.Water == Water.Draining)
            {
                h.Left -= gone;
                if (h.Left <= 0) { h.Left = 0; h.Water = h.Water == Water.Flooding ? Water.Flooded : Water.Dry; }
            }
            if (h.IsMissileTube) return;
            MoveDoor(h, gone);
            if (h.Coming == null) return;
            h.LoadLeft -= gone;
            if (h.LoadLeft > 0) return;
            string ammo = h.Coming;
            StopLoading(h);
            Gear.PutIn(h.L, h.C, 0, ammo);
        }

        private static void MoveDoor(Chamber h, double gone)
        {
            if (h.Door != Door.Opening && h.Door != Door.Closing) return;
            bool opening = h.Door == Door.Opening, done;
            WeaponContainer c = h.C;
            if (c._openAnimation != null)
            {
                // the game moves a closing door by itself, an opening one only when it is about to fire
                if (opening && c._playOpenAnimation) c.update();
                done = opening ? c._areHatchesOpen : !c._areHatchesOpen && !c._playCloseAnimation;
            }
            else if (ByLauncher(h)) done = h.L._systemState == (opening ? WeaponSystem.SystemState.SystemOpen : WeaponSystem.SystemState.SystemClosed);
            else done = (h.DoorLeft -= gone) <= 0;
            if (done) h.Door = opening ? Door.Open : Door.Shut;
        }

        /// <summary>An order waits for a tube: say so once, for the panel may be closed.</summary>
        private static void Remind(ObjectBase unit)
        {
            if (Told.Count > 500) Told.Clear();
            foreach (Order o in Fire.Queue.Where(o => o.Ship.Unit == unit && (o.Firing || o.Armed)))
                foreach (Shot s in o.Pending)
                {
                    string wait = Waits(s.T);
                    if (wait != null && (wait.StartsWith("flood") || wait.StartsWith("open")) && Told.Add(s)) { Alert.Raise(unit, "Order #" + o.No + " waits: " + wait); break; }
                }
            if (unit._currentEngageTasks == null) return;
            List<WeaponSystemLauncher> all = unit._obp._weaponSystems.OfType<WeaponSystemLauncher>().Where(l => Manages(l) || Ship.IsVls(l)).ToList();
            foreach (EngageTask task in unit._currentEngageTasks)
            {
                if (task == null || task._isAutoAttack) continue;
                List<WeaponSystemLauncher> those = all.Where(l => Ship.Stock(l, task._ammoId) > 0).ToList();
                if (those.Count == 0 || those.Any(l => MayUse(l, task._ammoId)) || !Told.Add((task._ammoId, task._targetObject))) continue;
                Alert.Raise(unit, Describe.Ammo(unit, task._ammoId) + " ordered, but " + (those.Any(Manages) ? "no tube is ready with one: load, flood and open a tube in the Torpedo Room" : "its tubes are dry: flood one in the VLS menu"));
            }
        }

        // ---- taking over ----

        /// <summary>Take the tubes over once the game has nothing under way in them. They start loaded, dry and shut.</summary>
        internal static void Begin(ObjectBase unit)
        {
            Ship deck = Ship.DeckOf(unit);
            if (deck == null) return;
            var fresh = deck.Launchers.Where(l => !Mine.Contains(l) && Claims(l) && !l._executingEngageTask && l._state == WeaponSystemLauncher.State.Idle).ToList();
            if (fresh.Count == 0) return;
            var empty = new List<Chamber>();
            foreach (WeaponSystemLauncher l in fresh)
            {
                Mine.Add(l);
                Pending.SetValue(l, false);
                Correct(l);
                string[] kept = Saved.TryGetValue(l, out string text) ? text.Split('|') : null;
                Saved.Remove(l);
                bool wire = l.IsTubeHoldingWire();
                for (int i = 0; i < l._containers.Count; i++)
                {
                    WeaponContainer c = l._containers[i];
                    var h = All[c] = new Chamber { L = l, C = c };
                    if (kept != null && i < kept.Length && Restore(h, kept[i])) continue;
                    if (wire) { h.Water = Water.Flooded; SetOpen(h); continue; }
                    c.ClearFailedWeapons();
                    if (c._openAnimation != null ? c._areHatchesOpen : ByLauncher(h) && l._systemState != WeaponSystem.SystemState.SystemClosed) { h.Door = Door.Open; Shut(h); }
                    if (Round(h) == null) empty.Add(h);
                }
            }
            foreach (var g in empty.Where(h => h.L._vwp._associatedMagazine != null).GroupBy(h => h.L._vwp._associatedMagazine)) Fill(g.Key, g.ToList());
            foreach (WeaponSystemLauncher l in fresh) StopReload(l);
        }

        /// <summary>A saved campaign keeps the number of loaded rounds, but not the rounds: back into the magazine with those.</summary>
        private static void Correct(WeaponSystemLauncher l)
        {
            if (l._loadedAmmunitionCount == null) return;
            foreach (string ammo in l._loadedAmmunitionCount.Keys.ToList())
                for (int over = l._loadedAmmunitionCount[ammo] - l._containers.Sum(c => c._weapons.Count(w => w?._ap != null && w._ap._ammunitionFileName == ammo)); over > 0; over--)
                {
                    l._vwp._associatedMagazine?.increaseAmmunitionCount(ammo);
                    l.decreaseLoadedAmmoCount(ammo);
                }
        }

        /// <summary>Types in the proportion in which the boat carries them. A tube the game was reloading goes on with that.</summary>
        private static void Fill(WeaponMagazineSystem m, List<Chamber> tubes)
        {
            var given = new Dictionary<string, int>();
            foreach (Chamber h in tubes)
            {
                string ammo = m._ammunitionList.Select(a => a._ap).Where(a => Spare(m, a._ammunitionFileName) > 0 && Calibre.Fits(h.L, a._ammunitionFileName))
                    .OrderByDescending(a => { given.TryGetValue(a._ammunitionFileName, out int n); return (double)(Spare(m, a._ammunitionFileName) + n) / (n + 1); })
                    .ThenBy(a => Ship.IsStrike(a) ? 0 : 1).Select(a => a._ammunitionFileName).FirstOrDefault();
                if (ammo == null) continue;
                given[ammo] = given.TryGetValue(ammo, out int k) ? k + 1 : 1;
                if (h.L._isReloading) { h.Coming = ammo; h.LoadLeft = Math.Max(0, h.L._remainingReloadTime); }
                else Gear.PutIn(h.L, h.C, 0, ammo);
            }
        }

        private static void SetOpen(Chamber h)
        {
            h.Door = Door.Open;
            if (h.C._openAnimation != null) { h.C._openAnimation.setOpenState(); Hatches.ShowWeapons.Invoke(h.C, new object[] { true }); h.C._areHatchesOpen = true; }
            else if (ByLauncher(h)) { SystemDoor(h.L).setOpenState(); h.L._systemState = WeaponSystem.SystemState.SystemOpen; }
        }

        /// <summary>The player has switched this off: the game works the tubes again, with what is in them.</summary>
        public static void Stop()
        {
            foreach (Chamber h in All.Values.Where(h => !h.IsMissileTube && h.L?._baseObject != null))
            {
                if (h.Door == Door.Shut || h.Door == Door.Closing) continue;
                if (h.C._openAnimation != null) { h.C._areHatchesOpen = true; h.C._playOpenAnimation = false; h.C.closeHatches(); }
                else if (ByLauncher(h)) { _shutting = true; try { h.L.closeSystem(0); } finally { _shutting = false; } }
            }
            List<WeaponSystemLauncher> mine = Mine.ToList();
            All.Clear();
            Mine.Clear();
            Submerged.Clear();
            // an empty tube takes its time, as it would have
            foreach (WeaponSystemLauncher l in mine) if (l != null && l._baseObject != null && l._vwp._associatedMagazine != null && l._containers.All(c => c._weapons.Count == 0) && !l._isReloading) l.StartReload();
        }

        // ---- saved games ----

        public static void Save(WeaponSystemLauncher l, IniHandler ini, string section)
        {
            string text = Write(l);
            if (text != null) ini.writeValue(section, Key, text);
        }

        public static void Read(WeaponSystemLauncher l, IniHandler ini, string section)
        {
            if (!ini.doesKeyExist(section, Key)) return;
            string text = ini.readValue(section, Key, "", performLogging: false);
            if (!string.IsNullOrEmpty(text)) Keep(l, text);
        }

        internal static void Keep(WeaponSystemLauncher l, string text)
        {
            if (l._weaponType == WeaponSystem.WeaponType.Torpedo) { Saved[l] = text; return; }
            string[] parts = text.Split('|');
            for (int i = 0; i < parts.Length && i < l._containers.Count; i++)
            {
                if (parts[i] == "") continue;
                var h = new Chamber { L = l, C = l._containers[i], IsMissileTube = true };
                if (Restore(h, parts[i])) All[h.C] = h;
            }
        }

        /// <summary>For each tube: water, seconds, door, seconds of loading, type being loaded.</summary>
        internal static string Write(WeaponSystemLauncher l)
        {
            if (!l._containers.Any(All.ContainsKey)) return null;
            string N(double v) { return v.ToString("0.#", CultureInfo.InvariantCulture); }
            return string.Join("|", l._containers.Select(c => All.TryGetValue(c, out Chamber h) ? h.Water + ":" + N(h.Left) + ":" + h.Door + ":" + N(h.LoadLeft) + ":" + h.Coming : ""));
        }

        private static bool Restore(Chamber h, string text)
        {
            string[] p = text.Split(':');
            if (p.Length != 5 || !Enum.TryParse(p[0], out Water water) || !Enum.TryParse(p[2], out Door door) || !double.TryParse(p[1], NumberStyles.Float, CultureInfo.InvariantCulture, out double left) || !double.TryParse(p[3], NumberStyles.Float, CultureInfo.InvariantCulture, out double load)) return false;
            h.Water = water;
            h.Left = left;
            if (h.IsMissileTube) return true;
            if (p[4] != "") { h.Coming = p[4]; h.LoadLeft = load; }
            if (door == Door.Open || door == Door.Opening) SetOpen(h);
            return true;
        }
    }
}
