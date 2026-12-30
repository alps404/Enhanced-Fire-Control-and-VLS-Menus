using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using HarmonyLib;
using SeaPower;

namespace VlsCellMenu
{
    internal enum Lid { None, Closed, Moving, Open }

    /// <summary>
    /// Nulka and other decoys that fly. The game knows them only as chaff. Euromod's Enhanced Decoy Mod makes them fly and gives their launchers cells with hatches;
    /// when it is there, it is asked for those. Without it they are launchers with rounds that all look the same.
    /// </summary>
    internal static class AirDecoys
    {
        private static readonly Regex Known = new Regex(@"nulka|mk[-_ ]?234|mk[-_ ]?53(?!\d)", RegexOptions.IgnoreCase);

        public static bool Is(WeaponSystemChaff c)
        {
            if (Bound) try { if (c._ammoInUse?._ap != null && (bool)_isAirDecoy.Invoke(null, new object[] { c })) return true; } catch (Exception e) { Failed(e); }
            return Known.IsMatch(c._ammoInUse?._ap?._ammunitionFileName ?? "") || Known.IsMatch(c._vwp?._ammunitionFileName ?? "") || Known.IsMatch(c._systemName ?? "");
        }

        // ---- the other mod ----

        private static bool _looked, _bound;
        private static MethodInfo _isAirDecoy, _usable, _containers, _gate, _hasQueued, _prepare, _loadedClouds, _request, _canPrepare;
        private static FieldInfo _manual, _cells, _loaded, _hatch, _opening, _closing, _open, _hold, _animation, _active;

        public static bool Bound { get { if (!_looked) Look(); return _bound; } }

        private static void Look()
        {
            _looked = true;
            Assembly a = AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(q => q.GetName().Name == "EnhancedDecoyMod");
            if (a == null) return;
            try { Bind(a); _bound = true; }
            catch (Exception e) { Plugin.Log.LogWarning("Enhanced Decoy Mod has changed; Nulka cells cannot be chosen: " + e.Message); }
        }

        internal static void Bind(Assembly a)
        {
            Type T(string n) => a.GetType("EnhancedDecoyMod." + n, true);
            MethodInfo M(Type t, string n, params Type[] args) => AccessTools.Method(t, n, args) ?? throw new MissingMethodException(t.Name, n);
            FieldInfo F(Type t, string n) => AccessTools.Field(t, n) ?? throw new MissingFieldException(t.Name, n);
            Type chaff = typeof(WeaponSystemChaff), launchers = T("AirDecoyLaunchers"), policy = T("ChaffLaunchPolicy"), box = T("AirDecoyContainers"), stock = T("ChaffInventory");
            Type cell = AccessTools.Inner(box, "Cell"), hatch = AccessTools.Inner(box, "Hatch");
            _isAirDecoy = M(policy, "IsAirDecoy", chaff);
            _usable = M(policy, "Usable", chaff, typeof(bool));
            _containers = M(launchers, "Containers", chaff);
            _gate = M(launchers, "Gate", typeof(ObjectBase));
            _manual = F(launchers, "Manual");
            _hasQueued = M(T("AirDecoyOrders"), "HasQueued", chaff);
            _prepare = M(stock, "Prepare", chaff);
            _canPrepare = AccessTools.PropertyGetter(stock, "CanPrepare") ?? throw new MissingMethodException("CanPrepare");
            _loadedClouds = M(T("Hooks"), "LoadedClouds", chaff);
            _active = F(T("AutoLaunchGate"), "ActiveDeployment");
            _cells = F(box, "cells");
            _loaded = F(cell, "Loaded");
            _hatch = F(cell, "Hatch");
            _opening = F(hatch, "Opening");
            _closing = F(hatch, "Closing");
            _open = F(hatch, "Open");
            _hold = F(hatch, "HoldUntil");
            _animation = F(hatch, "OpenAnimation");
            _request = M(hatch, "Request", typeof(double));
            if (_manual.FieldType != typeof(HashSet<WeaponSystemChaff>) || !typeof(IList).IsAssignableFrom(_cells.FieldType)) throw new MissingFieldException("types");
        }

        private static void Failed(Exception e)
        {
            _bound = false;
            Plugin.Log.LogWarning("Enhanced Decoy Mod could not be asked; Nulka cells cannot be chosen: " + (e.InnerException ?? e).Message);
        }

        private static IList Cells(WeaponSystemChaff c)
        {
            if (!Bound) return null;
            try { object box = _containers.Invoke(null, new object[] { c }); return box == null ? null : (IList)_cells.GetValue(box); }
            catch (Exception e) { Failed(e); return null; }
        }

        // ---- cells ----

        /// <summary>Zero when the rounds of this launcher cannot be told apart.</summary>
        public static int CellCount(WeaponSystemChaff c) { return Cells(c)?.Count ?? 0; }

        public static int Rounds(WeaponSystemChaff c) { string a = c._ammoInUse?._ap?._ammunitionFileName; return a == null ? 0 : c.getLoadedAmmoCount(a); }

        public static bool IsLoaded(WeaponSystemChaff c, int cell)
        {
            IList cells = Cells(c);
            if (cells == null || cell >= cells.Count) return false;
            // the other mod gives rounds their cells, from the first on, only when it first needs them
            bool given = cells.Cast<object>().Any(q => _loaded.GetValue(q) as ChaffCloud != null);
            return given ? _loaded.GetValue(cells[cell]) as ChaffCloud != null : cell < Rounds(c);
        }

        public static Lid Hatch(WeaponSystemChaff c, int cell)
        {
            IList cells = Cells(c);
            object h = cells == null || cell >= cells.Count ? null : _hatch.GetValue(cells[cell]);
            if (h == null || _animation.GetValue(h) == null) return Lid.None;
            return (bool)_opening.GetValue(h) || (bool)_closing.GetValue(h) ? Lid.Moving : (bool)_open.GetValue(h) ? Lid.Open : Lid.Closed;
        }

        /// <summary>By hand: stays open until it is closed, or its round has left.</summary>
        public static void MoveHatch(WeaponSystemChaff c, int cell, bool open)
        {
            Lid now = Hatch(c, cell);
            if (now != (open ? Lid.Closed : Lid.Open) || c.Inoperable.Value) return;
            object h = _hatch.GetValue(Cells(c)[cell]);
            if (open) _request.Invoke(h, new object[] { GameTime.missionElapsedTime + 1e9 });
            else _hold.SetValue(h, 0.0);
        }

        // ---- launching ----

        /// <summary>The order is given and the hatch still moves.</summary>
        public static bool IsWaiting(WeaponSystemChaff c) { return Bound && (bool)_hasQueued.Invoke(null, new object[] { c }); }

        /// <summary>The other mod lets a ship have one of these in the air at a time.</summary>
        public static bool OneFlies(ObjectBase unit) { return Bound && (long)_active.GetValue(_gate.Invoke(null, new object[] { unit })) != 0; }

        /// <summary>Could it launch on the player's order now?</summary>
        public static bool Ready(WeaponSystemChaff c)
        {
            if (c.Inoperable.Value || c._isOffline || !c.readyToLaunch()) return false;
            if (!Bound || !(c._baseObject is Vessel)) return true;
            try { return (bool)_usable.Invoke(null, new object[] { c, true }); } catch (Exception e) { Failed(e); return true; }
        }

        /// <param name="cell">-1: whichever is next</param>
        public static bool Launch(WeaponSystemChaff c, int cell = -1)
        {
            if (!Ready(c)) return false;
            if (cell >= 0 && Cells(c) is IList cells && !PutFirst(c, cells, cell)) return false;
            return Order(c);
        }

        /// <summary>The other mod launches the first round in its list, from the cell that round is in.</summary>
        private static bool PutFirst(WeaponSystemChaff c, IList cells, int cell)
        {
            if (cell >= cells.Count || !(bool)_canPrepare.Invoke(null, null)) return false;
            _prepare.Invoke(null, new object[] { c });
            var round = _loaded.GetValue(cells[cell]) as ChaffCloud;
            var list = (List<ChaffCloud>)_loadedClouds.Invoke(null, new object[] { c });
            if (round == null || list == null || !list.Remove(round)) return false;
            list.Insert(0, round);
            return true;
        }

        /// <summary>Launch as the player's order. With the other mod, chaff launchers of the same type go together.</summary>
        public static bool Order(WeaponSystemChaff c)
        {
            HashSet<WeaponSystemChaff> manual = Bound ? (HashSet<WeaponSystemChaff>)_manual.GetValue(null) : null;
            bool added = manual != null && manual.Add(c);
            Decoys.Ordered(true);
            int before = Rounds(c);
            try { c.launchChaff(); }
            finally
            {
                Decoys.Ordered(false);
                if (added) manual.Remove(c);
            }
            return Rounds(c) < before || IsWaiting(c);
        }
    }
}
