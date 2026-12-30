using System;
using System.Collections.Generic;
using System.Linq;
using SeaPower;

namespace VlsCellMenu
{
    internal enum Kind { None, Ciws, Guns, Arms, Missiles, Torpedoes, Decoys }

    /// <summary>
    /// The Cease Fire button of each menu: the weapons of that menu stop, and by themselves do not take up again any track known at that moment.
    /// A new track is engaged as the switches say. It ends with Resume Fire, a turn of a switch, or for one track with an order or permission to fire at it.
    /// </summary>
    internal static class Ceased
    {
        private static readonly Dictionary<(ObjectBase, Kind), HashSet<ObjectBase>> Held = new Dictionary<(ObjectBase, Kind), HashSet<ObjectBase>>();

        public static Kind KindOf(WeaponSystem w)
        {
            if (w is WeaponSystemChaff) return Kind.Decoys;
            if (w is WeaponSystemGun) return Kind.Guns;
            if (Ciws.MountOf(w) != null) return Kind.Ciws;
            if (!(w is WeaponSystemLauncher l) || l._vwp == null || Ship.IsVls(l)) return Kind.None;
            if (l._weaponType == WeaponSystem.WeaponType.Noisemaker) return Kind.Decoys;
            if (l._weaponType == WeaponSystem.WeaponType.Torpedo) return Kind.Torpedoes;
            return l._weaponType != WeaponSystem.WeaponType.Missile ? Kind.None : Rails.IsArm(l) ? Kind.Arms : Kind.Missiles;
        }

        public static bool Holds(ObjectBase unit, Kind kind, ObjectBase target) { return target != null && Held.Count > 0 && Held.TryGetValue((unit, kind), out HashSet<ObjectBase> set) && set.Contains(target); }
        public static bool Holds(WeaponSystem w, ObjectBase target) { return target != null && Held.Count > 0 && Holds(w._baseObject, KindOf(w), target); }

        public static bool Is(ObjectBase unit, Kind kind) { return Held.ContainsKey((unit, kind)) || Orders(unit, kind).Any(Waits); }

        private static bool Waits(Order o) { return o.Note == Fire.HeldNote && !o.Firing && !o.Armed; }

        private static IEnumerable<Order> Orders(ObjectBase unit, Kind kind) { return Fire.Queue.Where(o => o.Ship.Unit == unit && o.Ship.IsDeck && o.Pending.Any(s => KindOf(s.T.L) == kind)); }

        public static void Cease(ObjectBase unit, Kind kind)
        {
            List<WeaponSystem> weapons = unit._obp._weaponSystems.Where(w => KindOf(w) == kind).ToList();
            var known = new HashSet<ObjectBase>();
            if (kind == Kind.Decoys) Decoys.Of(unit)?.ForgetOrders();
            if (kind == Kind.Decoys) known.UnionWith(unit._threats ?? new List<ObjectBase>());
            else
            {
                known.UnionWith(Inbound.For(unit).Select(t => t.Unit));
                if (kind != Kind.Ciws) known.UnionWith(Inbound.Contacts(unit).Select(t => t.Unit));
            }
            foreach (WeaponSystem w in weapons)
            {
                if (w._executingEngageTask) known.Add(w._targetObject);
                if (w is WeaponSystemCIWS c) known.Add(c._currentClosestTarget);
            }
            foreach (Order o in Orders(unit, kind).ToList())
            {
                known.Add(o.Target?.Unit);
                // the arm launchers have no list of orders in which a held one could wait
                if (o.Auto || kind == Kind.Arms) Fire.Remove(o);
                else if (o.Firing || o.Armed) { Fire.Hold(o); o.Note = Fire.HeldNote; }
            }
            known.RemoveWhere(t => t == null || t.IsDestroyed);
            if (known.Count > 0) Held[(unit, kind)] = known;

            var taken = new HashSet<EngageTask>();
            foreach (WeaponSystem w in weapons)
            {
                if (w is WeaponSystemCIWS g && g._isFiring) g.StopFire();
                if (!w._executingEngageTask || w is WeaponSystemLauncher l && l._cantInterruptEngage) continue;
                if (w._takenEngageTask != null) taken.Add(w._takenEngageTask);
                w.EndEngageTask();
            }
            // what waits in the ship's own queue for these weapons, and for no others
            if (unit._currentEngageTasks == null) return;
            foreach (EngageTask t in unit._currentEngageTasks.ToList())
            {
                List<WeaponSystem> users = unit._obp._weaponSystems.Where(w => w._vwp != null && Ship.Stock(w, t._ammoId) > 0).ToList();
                if (taken.Contains(t) || users.Count > 0 && users.All(weapons.Contains)) unit.RemoveEngageTask(t);
            }
        }

        public static void Resume(ObjectBase unit, Kind kind)
        {
            Held.Remove((unit, kind));
            foreach (Order o in Orders(unit, kind).Where(Waits).ToList()) Fire.ShootWhenOpen(o);
        }

        /// <summary>A switch was turned: that is the player's newest word.</summary>
        public static void Lift(ObjectBase unit, Kind kind) { Held.Remove((unit, kind)); }

        /// <summary>The player wants this one fired at.</summary>
        public static void Lift(ObjectBase unit, Kind kind, ObjectBase target)
        {
            if (!Holds(unit, kind, target)) return;
            HashSet<ObjectBase> set = Held[(unit, kind)];
            set.Remove(target);
            if (set.Count == 0) Held.Remove((unit, kind));
        }

        public static void Tick()
        {
            if (Held.Count == 0) return;
            foreach (var h in Held.ToList())
            {
                h.Value.RemoveWhere(t => t == null || t.IsDestroyed);
                if (h.Value.Count == 0 || h.Key.Item1 == null || h.Key.Item1.IsDestroyed) Held.Remove(h.Key);
            }
        }
    }

    /// <summary>CEASE FIRE, and RESUME FIRE while that holds.</summary>
    internal sealed class CeaseButton
    {
        private readonly Button2 _button;
        private readonly ObjectBase _unit;
        private readonly Kind _kind;
        public Noesis.Border Box { get { return _button.Box; } }

        public CeaseButton(ObjectBase unit, Kind kind, Action refresh)
        {
            _unit = unit;
            _kind = kind;
            _button = new Button2("CEASE FIRE", () => { if (Ceased.Is(unit, kind)) Ceased.Resume(unit, kind); else Ceased.Cease(unit, kind); refresh(); }, Ui.Red);
            Ui.Tip(Box, kind == Kind.Decoys
                ? "The ship stops deploying countermeasures against what is coming now. Against something new it acts as the switch says.\nPress again to resume. Your own buttons still work"
                : "Stops all weapons of this menu at once. By themselves they leave every track known now alone; a new one is engaged as the switches say."
                    + (kind == Kind.Missiles || kind == Kind.Torpedoes ? "\nYour orders are held, not cancelled." : "") + "\nPress again to resume. An order from you, or a turn of a switch, comes first");
        }

        public void Draw() { bool on = Ceased.Is(_unit, _kind); _button.Set(on ? "RESUME FIRE" : "CEASE FIRE", true, on); }

        /// <summary>For the lists of tracks.</summary>
        public Func<ObjectBase, string> Tag(Func<ObjectBase, string> other) { return u => Ceased.Holds(_unit, _kind, u) ? "cease fire" : other(u); }
    }
}
