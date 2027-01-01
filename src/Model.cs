using System;
using System.Collections.Generic;
using System.Linq;
using SeaPower;
using UnityEngine;

namespace VlsCellMenu
{
    /// <summary>One missile tube: the place of one round. Usually a container of a VLS launcher; a container that takes two to four rounds (a quad pack) has as many tubes.</summary>
    internal sealed class Tube
    {
        public WeaponSystemLauncher L;
        public WeaponContainer C;
        public int Index;            // in the launcher's container list
        public Cell Cell;
        public List<Tube> Slots;     // all tubes of this container, itself included
        public int Slot;             // which of them this is
        public Magazine Mag;         // set when the launcher feeds its cells straight from a magazine
        public int Number;           // within its cell, 1-based
        public int Col, Row;         // in its cell, as shown
        public Vector2 Pos;

        /// <summary>Some launchers have no lids that move: such a tube is always ready to fire.</summary>
        public bool HasHatch { get { return (C._openAnimation != null || ByLauncher) && !OnDeck; } }
        /// <summary>One hatch over the whole launcher, as on the payload tubes of the Virginia class and the converted Ohio class. The files make it part of the launcher, not of its containers.</summary>
        public bool ByLauncher;
        /// <summary>The tube that stands for all under one hatch.</summary>
        public Tube Key { get { return ByLauncher ? Cell.Tubes[0] : Slots[0]; } }
        /// <summary>Not a VLS: the launcher trains, loads and opens its doors by itself, so none of that is shown.</summary>
        public bool OnDeck;

        /// <summary>The ammunition names in this tube right now.</summary>
        public IEnumerable<string> Rounds()
        {
            if (Mag != null) return Mag.Contents[this];
            IEnumerable<WeaponBase> w = C._weapons.Where(r => r != null && !r.isLaunched() && r._ap != null);
            if (Slots.Count > 1) w = w.Where(r => Seats.TryGetValue(r, out object seat) && (int)seat == Slot);
            return w.Select(r => r._ap._ammunitionFileName);
        }

        // the game does not say which place in a pack a round has, so each gets one the first time it is seen
        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<WeaponBase, object> Seats = new System.Runtime.CompilerServices.ConditionalWeakTable<WeaponBase, object>();

        public static void Seat(List<Tube> slots)
        {
            if (slots.Count < 2 || slots[0].Mag != null) return;
            List<WeaponBase> rounds = slots[0].C._weapons;
            if (rounds.All(r => r == null || Seats.TryGetValue(r, out _))) return;
            var free = Enumerable.Range(0, slots.Count).Except(rounds.Where(r => r != null && Seats.TryGetValue(r, out _)).Select(r => { Seats.TryGetValue(r, out object s); return (int)s; }).ToList()).ToList();
            foreach (WeaponBase r in rounds)
            {
                if (r == null || free.Count == 0 || Seats.TryGetValue(r, out _)) continue;
                int seat = free.Contains(r._attachmentNumber) ? r._attachmentNumber : free[0];      // in a mount with a place for each round, the game's own place
                free.Remove(seat);
                Seats.Add(r, seat);
            }
        }

        /// <summary>The game launches the first round of its type in the container: make that the one in this tube.</summary>
        public void PutFirst()
        {
            if (Mag != null || Slots.Count < 2) return;
            int i = C._weapons.FindIndex(r => r != null && Seats.TryGetValue(r, out object seat) && (int)seat == Slot);
            if (i <= 0) return;
            WeaponBase w = C._weapons[i];
            C._weapons.RemoveAt(i);
            C._weapons.Insert(0, w);
        }

        public int Count(string ammo) { return Rounds().Count(r => r == ammo); }

        /// <summary>Make this the first of n tubes that share its container.</summary>
        public void Split(int n)
        {
            Slots = new List<Tube> { this };
            for (int i = 1; i < n; i++) Slots.Add(new Tube { L = L, C = C, Index = Index, Cell = Cell, Slots = Slots, Slot = i, Pos = Pos, OnDeck = OnDeck, ByLauncher = ByLauncher });
        }
    }

    /// <summary>What is under one lid: one tube, or four in a quad pack.</summary>
    internal sealed class Cell
    {
        public readonly List<Tube> Tubes = new List<Tube>();
        public Vector2 Pos;          // x starboard, y towards the bow, in the ship's own frame
        public int Module, Number;   // Module: the game's launcher
        public string Label = "";    // 3B: third cell of the second launcher
        public string System = "", Type = "";   // the launcher's name in the files, and as shown
        public int Depth = 1;        // rounds under the hatch when full
        public Cover Lid;              // on submarines: the hatch as the model has it
        public GameObject Own;         // the hatch itself, where the files name its outer covers first
        public readonly List<Shield> Shields = new List<Shield>();      // outer covers over the hatch, on some submarines
        public Cell Under;             // the cell that stands for all that are flooded together with this one
    }

    /// <summary>
    /// The game lets a "per container reload" launcher fire any magazine round from any cell, so it never says which round sits where.
    /// This keeps that record: the magazine is laid out over the cells in ini order, and a cell is emptied when it fires.
    /// </summary>
    internal sealed class Magazine
    {
        public readonly WeaponMagazineSystem Source;
        public readonly List<Tube> Tubes = new List<Tube>();
        public readonly Dictionary<Tube, List<string>> Contents = new Dictionary<Tube, List<string>>();
        private readonly Dictionary<Tube, List<string>> _loadout = new Dictionary<Tube, List<string>>();

        public Magazine(WeaponMagazineSystem source, List<Tube> tubes)
        {
            Source = source;
            var load = tubes.ToDictionary(t => t, t => new List<string>());

            var types = new List<(string ammo, int n, int per)>();
            foreach (Ammunition a in source._ammunitionList)
            {
                int n = source._initialAmmoCount.TryGetValue(a, out int first) ? Math.Max(first, a._ap._magazineAmmoCount) : a._ap._magazineAmmoCount;
                types.Add((a._ap._ammunitionFileName, n, Math.Max(1, a._ap._density)));
            }
            int needed = types.Sum(t => (t.n + t.per - 1) / t.per);
            int squeeze = tubes.Count == 0 ? 1 : Math.Max(1, (needed + tubes.Count - 1) / tubes.Count);
            int at = 0;
            foreach (var (ammo, count, per) in types)
            {
                int left = count;
                while (left > 0 && tubes.Count > 0)
                {
                    int put = Math.Min(left, per * squeeze);
                    for (int i = 0; i < put; i++) load[tubes[at % tubes.Count]].Add(ammo);
                    left -= put;
                    at++;
                }
            }
            foreach (Tube first in tubes)
            {
                // a pack of up to four: one round to a tube
                List<string> rounds = load[first];
                first.Mag = this;
                first.Split(rounds.Count <= 4 ? rounds.Count : 1);
                foreach (Tube t in first.Slots)
                {
                    t.Mag = this;
                    _loadout[t] = first.Slots.Count == 1 ? rounds : new List<string> { rounds[t.Slot] };
                    Contents[t] = new List<string>(_loadout[t]);
                    Tubes.Add(t);
                }
            }
            Sync();
        }

        public void Spent(Tube t, string ammo) { Contents[t].Remove(ammo); }

        /// <summary>Bring the record back in line with the real count (a loaded save, replenishment, another mod).</summary>
        public void Sync()
        {
            foreach (Ammunition a in Source._ammunitionList)
            {
                string ammo = a._ap._ammunitionFileName;
                int real = a._ap._magazineAmmoCount;
                int have = Tubes.Sum(t => Contents[t].Count(r => r == ammo));
                if (have > real)
                {
                    // the game empties cells from the first one up; cells in the queue are given up last
                    foreach (Tube t in Tubes.OrderBy(t => Fire.Reserved(t, ammo) > 0 ? 1 : 0).ToList())
                        while (have > real && Contents[t].Remove(ammo)) have--;
                }
                else if (have < real)
                {
                    foreach (Tube t in Tubes)
                    {
                        int room = _loadout[t].Count(r => r == ammo) - Contents[t].Count(r => r == ammo);
                        for (; room > 0 && have < real; room--) { Contents[t].Add(ammo); have++; }
                    }
                    while (have < real && Tubes.Count > 0)
                    {
                        Tube least = Tubes[0];
                        foreach (Tube t in Tubes) if (Contents[t].Count < Contents[least].Count) least = t;
                        Contents[least].Add(ammo);
                        have++;
                    }
                }
            }
        }
    }

    internal sealed class Ship
    {
        public ObjectBase Unit;
        public DefenseMode Mode = DefenseMode.SemiAutomatic;
        /// <summary>On Semi-Automatic: targets the player has let these launchers fire at, or not, until the switch is turned.</summary>
        public readonly HashSet<ObjectBase> Released = new HashSet<ObjectBase>(), Declined = new HashSet<ObjectBase>();
        // targets the ship's fire control would fire at now, and when it last wanted to
        private readonly Dictionary<ObjectBase, double> _asked = new Dictionary<ObjectBase, double>();
        private double _told = -100;
        private bool _news;
        private const double Current = 6;

        /// <summary>Is anything of this record on Semi-Automatic? The arm launchers have a switch each.</summary>
        public bool Semi { get { return IsDeck ? Arms.Any(l => Rails.Of(l)?.Mode == DefenseMode.SemiAutomatic) : Mode == DefenseMode.SemiAutomatic; } }

        /// <summary>The ship wants to fire at it and waits for the player.</summary>
        public bool IsAsking(ObjectBase target)
        {
            double now = GameTime.missionElapsedTime;
            return Semi && target != null && !target.IsDestroyed && !Released.Contains(target) && !Declined.Contains(target) && !(IsDeck && Ceased.Holds(Unit, Kind.Arms, target))
                && _asked.TryGetValue(target, out double at) && now >= at && now - at < Current;
        }

        public List<ObjectBase> Asking() { return _asked.Keys.Where(IsAsking).OrderBy(t => (t.transform.position - Unit.transform.position).sqrMagnitude).ToList(); }

        public void Ask(ObjectBase target)
        {
            double now = GameTime.missionElapsedTime;
            foreach (ObjectBase old in _asked.Where(a => a.Key == null || a.Key.IsDestroyed || now < a.Value).Select(a => a.Key).ToList()) _asked.Remove(old);
            if (!_asked.TryGetValue(target, out double last) || now - last > 60) _news = true;
            _asked[target] = now;
            // a missile is urgent; an aircraft or a ship that waits for an answer is not worth a message every few seconds
            if (now >= _told && now - _told < (_news || target is WeaponBase ? 20 : 120)) return;
            _told = now;
            _news = false;
            Alert.Raise(Unit, (IsDeck ? "Arm launchers are" : "VLS is") + " ready to fire: waiting for your permission");
        }

        public void Permit(ObjectBase target, bool yes)
        {
            if (target == null) return;
            (yes ? Released : Declined).Add(target);
            (yes ? Declined : Released).Remove(target);
            if (yes && IsDeck) Ceased.Lift(Unit, Kind.Arms, target);
        }

        public void ForgetPermissions()
        {
            Released.Clear();
            Declined.Clear();
            _asked.Clear();
        }

        /// <summary>Missiles in the VLS the ship may not use by itself.</summary>
        public readonly HashSet<string> Barred = new HashSet<string>();
        /// <summary>Rounds the ship fires at a target by itself. 0: as the game would.</summary>
        public int SamSalvo, StrikeSalvo;
        /// <summary>May the ship by itself fire surface-to-air missiles at ships and land targets?</summary>
        public bool SamsAtSurface;
        public readonly List<WeaponSystemLauncher> Launchers = new List<WeaponSystemLauncher>();
        public readonly List<Tube> Tubes = new List<Tube>();
        public readonly List<Cell> Cells = new List<Cell>();
        public Plan Plan;
        public List<Bank> Banks { get { return Plan.Banks; } }
        public readonly List<string> Types = new List<string>();
        public readonly List<Magazine> Magazines = new List<Magazine>();
        public readonly Dictionary<WeaponContainer, Tube> ByContainer = new Dictionary<WeaponContainer, Tube>();
        public Hull Hull;

        private static readonly Dictionary<ObjectBase, Ship> All = new Dictionary<ObjectBase, Ship>();
        private static float _nextPurge;
        public static IEnumerable<Ship> Known { get { return All.Values.Where(s => s.Launchers.Count > 0 && s.Unit != null && !s.Unit.IsDestroyed); } }

        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<WeaponSystem, object> Slanted = new System.Runtime.CompilerServices.ConditionalWeakTable<WeaponSystem, object>();

        public static bool IsVls(WeaponSystem w)
        {
            if (!(w is WeaponSystemLauncher) || w._vwp == null || w._containers == null || w._containers.Count == 0) return false;
            if (string.Equals(w._vwp._moduleName, "VLS", StringComparison.OrdinalIgnoreCase)) return true;
            // the files call the Kirov's SS-N-19 tubes, and most of those on submarines, just a launcher
            if (w._weaponType != WeaponSystem.WeaponType.Missile || w._vwp._isMountRotatable || !(w._baseObject is Vessel || w._baseObject is Submarine)) return false;
            if (Slanted.TryGetValue(w, out object known)) return (bool)known;
            WeaponContainer c = w._containers[0];
            if (c._gunObject == null) return false;
            float up = Vector3.Dot(c._gunObject.transform.forward, w._baseObject.transform.up);
            bool vls = BuiltIn(up, w._containers.Count, c._openAnimation != null);
            Slanted.Add(w, vls);
            return vls;
        }

        /// <summary>Is a fixed launcher part of the hull? Upright ones are. Slanted ones are when they are several tubes under hatches; canisters on deck, such as Harpoon's, are not.</summary>
        /// <param name="up">sine of the angle at which the tubes point up</param>
        public static bool BuiltIn(float up, int tubes, bool hatches) { return up > 0.85f || up > 0.49f && tubes > 1 && hatches; }

        /// <summary>The unit's VLS, or null when it has none.</summary>
        public static Ship Of(ObjectBase unit)
        {
            if (unit == null || unit._obp == null || unit._obp._weaponSystems == null) return null;
            if (All.TryGetValue(unit, out Ship s)) return s.Launchers.Count == 0 ? null : s;
            s = new Ship { Unit = unit };
            try { s.Build(); }
            catch (Exception e)
            {
                Plugin.Log.LogError("Could not read the VLS of " + unit.DisplayNameShort + ": " + e);
                s.Launchers.Clear();
            }
            All[unit] = s;
            return s.Launchers.Count == 0 ? null : s;
        }

        // ---- torpedo tubes, anti-ship and anti-submarine missiles outside the VLS ----

        private static readonly Dictionary<ObjectBase, Ship> Decks = new Dictionary<ObjectBase, Ship>();
        public bool IsDeck;

        private List<WeaponSystemLauncher> _arms;
        /// <summary>Those of its launchers that have rails on an arm.</summary>
        public List<WeaponSystemLauncher> Arms { get { return _arms ?? (_arms = IsDeck ? Launchers.Where(Rails.IsArm).ToList() : new List<WeaponSystemLauncher>()); } }
        /// <summary>Ships with arm launchers.</summary>
        public static IEnumerable<Ship> KnownArms { get { return Decks.Values.Where(s => s.Launchers.Count > 0 && s.Unit != null && !s.Unit.IsDestroyed && s.Arms.Count > 0); } }

        /// <summary>The launchers of the unit that are neither VLS nor CIWS: those that carry something to attack ships, submarines or land targets with, and all with rails on an arm; null for none.</summary>
        public static Ship DeckOf(ObjectBase unit)
        {
            if (unit == null || unit._obp?._weaponSystems == null || !(unit is Vessel || unit is Submarine)) return null;
            if (!Decks.TryGetValue(unit, out Ship s))
            {
                s = new Ship { Unit = unit, IsDeck = true };
                try { s.BuildDeck(); }
                catch (Exception e)
                {
                    Plugin.Log.LogError("Could not read the torpedo tubes and missile launchers of " + unit.DisplayNameShort + ": " + e);
                    s.Launchers.Clear();
                }
                Decks[unit] = s;
                if (unit.IsPlayerObject) Plugin.Log.LogInfo(unit.DisplayNameShort + ": " + string.Join(", ", unit._obp._weaponSystems.OfType<WeaponSystemLauncher>().Where(l => l._weaponType == WeaponSystem.WeaponType.Missile && !IsVls(l))
                    .Select(l => l._systemName + (Rails.IsArm(l) && s.Launchers.Contains(l) ? " (arm)" : s.Launchers.Contains(l) ? " (missiles)" : Ciws.MountOf(l) != null ? " (CIWS)" : " (no menu)"))));
            }
            return s.Launchers.Count == 0 ? null : s;
        }

        /// <summary>The record this launcher is part of: the ship's VLS, or its other launchers; null when no menu shows it.</summary>
        public static Ship Holding(WeaponSystemLauncher l)
        {
            if (IsVls(l)) return Of(l._baseObject);
            Ship s = DeckOf(l._baseObject);
            return s != null && s.Launchers.Contains(l) ? s : null;
        }

        /// <summary>Meant for ships, submarines or land targets.</summary>
        public static bool IsStrike(AmmunitionParameters a)
        {
            return a != null && (a._type == Ammunition.Type.Missile || a._type == Ammunition.Type.Torpedo) && a._subType != Ammunition.Type.MOSS && a._subType != Ammunition.Type.Sonobuoy
                && (a._targetType == Ammunition.Target.ASuW || a._targetType == Ammunition.Target.ASW);
        }

        private void BuildDeck()
        {
            List<Mount> closeIn = Ciws.Of(Unit);
            foreach (WeaponSystemLauncher l in Unit._obp._weaponSystems.OfType<WeaponSystemLauncher>())
            {
                if (l._weaponType != WeaponSystem.WeaponType.Torpedo && l._weaponType != WeaponSystem.WeaponType.Missile || l._vwp == null || l._containers == null || l._containers.Count == 0 || IsVls(l)) continue;
                if (closeIn != null && closeIn.Any(m => m.Missiles.Contains(l))) continue;
                if (!Rails.IsArm(l) && !Ciws.AmmoOf(l).Any(a => IsStrike(Unit.getAmmunitionByName(a)?._ap)) && !l._containers.Any(c => IsStrike(c._loadedAmmunition?._ap))) continue;
                Launchers.Add(l);
                for (int i = 0; i < l._containers.Count; i++)
                {
                    WeaponContainer c = l._containers[i];
                    var cell = new Cell { Module = Launchers.Count, Number = i + 1 };
                    var t = new Tube { L = l, C = c, Index = i, Cell = cell, OnDeck = true };
                    t.Split(Math.Min(24, Face.Room(c)));
                    cell.Tubes.AddRange(t.Slots);
                    Cells.Add(cell);
                    Tubes.AddRange(t.Slots);
                    ByContainer[c] = t;
                }
            }
            Seat();
        }

        /// <summary>Forget ships of a mission that has ended.</summary>
        public static void Purge()
        {
            if (Time.realtimeSinceStartup < _nextPurge) return;
            _nextPurge = Time.realtimeSinceStartup + 5f;
            foreach (ObjectBase dead in All.Keys.Where(u => u == null).ToList()) All.Remove(dead);
            foreach (ObjectBase dead in Decks.Keys.Where(u => u == null).ToList()) Decks.Remove(dead);
        }

        private void Build()
        {
            foreach (WeaponSystem w in Unit._obp._weaponSystems) if (IsVls(w)) Launchers.Add((WeaponSystemLauncher)w);
            if (Launchers.Count == 0) return;

            var byLid = new Dictionary<object, Cell>();
            for (int m = 0; m < Launchers.Count; m++)
            {
                WeaponSystemLauncher l = Launchers[m];
                int number = 0;
                bool whole = Unit is Submarine && SubTubes.SystemDoor(l) != null && l._containers.All(c => c._openAnimation == null);
                for (int i = 0; i < l._containers.Count; i++)
                {
                    WeaponContainer c = l._containers[i];
                    // on the Charlie class the first hatch in the files is an outer cover, and neighbours share it
                    GameObject own = Unit is Submarine && !whole ? Covers.OwnHatch(l, c, out _) : null;
                    object lid = whole ? (object)l : own != null ? own : c._hatches.Count > 0 && c._hatches[0] != null ? c._hatches[0] : null;
                    if (lid == null || !byLid.TryGetValue(lid, out Cell cell))
                    {
                        cell = new Cell { Module = m + 1, Number = ++number, Own = own };
                        Cells.Add(cell);
                        if (lid != null) byLid[lid] = cell;
                    }
                    var t = new Tube { L = l, C = c, Index = i, Cell = cell, Number = cell.Tubes.Count + 1, ByLauncher = whole };
                    cell.Tubes.Add(t);
                    Tubes.Add(t);
                    ByContainer[c] = t;
                }
            }
            foreach (Cell c in Cells)
            {
                Vector2 sum = Vector2.zero;
                foreach (Tube t in c.Tubes) sum += t.Pos = Local(t);
                c.Pos = sum / c.Tubes.Count;
            }

            foreach (var g in Tubes.Where(t => t.L._vwp._perContainerReload && t.L._vwp._associatedMagazine != null).GroupBy(t => t.L._vwp._associatedMagazine))
            {
                var tubes = g.ToList();
                var mag = new Magazine(g.Key, tubes);
                Magazines.Add(mag);
            }
            // from here on a container that takes several rounds counts as several tubes
            foreach (Tube t in Tubes.Where(t => t.Slots == null)) 
            {
                int n = Math.Max(t.C._weapons.Count, t.C._loadedAmmunition?._ap == null ? 0 : t.C._attachmentPositions.Count * t.C.SlotDensity(t.C._loadedAmmunition._ap));
                t.Split(n >= 2 && n <= (Unit is Submarine ? 8 : 4) ? n : 1);
                if (Unit is Submarine && t.Slots.Count > 1 && t.C._attachmentPositions.Count == t.Slots.Count && t.C._gunObject != null)
                    foreach (Tube s in t.Slots) { Vector3 p = Unit.transform.InverseTransformPoint(t.C._gunObject.transform.TransformPoint(t.C._attachmentPositions[s.Slot])); s.Pos = new Vector2(p.x, p.z); }
            }
            foreach (Cell c in Cells)
            {
                List<Tube> all = c.Tubes.SelectMany(t => t.Slots).ToList();
                c.Tubes.Clear();
                c.Tubes.AddRange(all);
            }
            List<Tube> every = Tubes.SelectMany(t => t.Slots).ToList();
            Tubes.Clear();
            Tubes.AddRange(every);
            Seat();

            foreach (WeaponSystemLauncher l in Launchers) if (!Types.Contains(TypeName(l))) Types.Add(TypeName(l));
            foreach (Cell c in Cells)
            {
                WeaponSystemLauncher l = c.Tubes[0].L;
                c.System = l._systemName ?? "";
                c.Type = TypeName(l);
                c.Depth = Depth(c);
                if (Unit is Submarine) c.Lid = Cover.Of(c, Unit.transform);
            }
            if (Unit is Submarine) Covers.Read(this);
            Plan = new Plan(Cells, Types);
            Hull = Measure();
        }

        /// <summary>Rounds under this cell's hatch when full. A revolving drum shows as a cell that is loaded again from the launcher's own magazine.</summary>
        private static int Depth(Cell c)
        {
            Tube t = c.Tubes[0];
            if (c.Tubes.Count > 1) return c.Tubes.Count;
            if (t.Mag != null) return Math.Max(1, t.Mag.Contents[t].Count);
            WeaponMagazineSystem m = t.L._vwp._associatedMagazine;
            int own = Math.Max(1, t.C._weapons.Count);
            if (m == null) return own;
            int cells = m._associatedWeaponSystems.OfType<WeaponSystemLauncher>().Distinct().Where(IsVls).Sum(l => l._containers.Count);
            int all = m._ammunitionList.Sum(a => m._initialAmmoCount.TryGetValue(a, out int first) ? Math.Max(first, a._ap._magazineAmmoCount) : a._ap._magazineAmmoCount);
            return Math.Max(own, all / Math.Max(1, cells));
        }

        /// <summary>Rounds left in a drum: the loaded one, and its share of the magazine.</summary>
        public static int Left(Cell c)
        {
            Tube t = c.Tubes[0];
            int loaded = c.Tubes.Sum(q => q.Rounds().Count());
            WeaponMagazineSystem m = t.L._vwp._associatedMagazine;
            if (t.Mag != null || m == null) return loaded;
            var fed = m._associatedWeaponSystems.OfType<WeaponSystemLauncher>().Distinct().Where(IsVls).SelectMany(l => l._containers).ToList();
            int pool = m._ammunitionList.Sum(a => a._ap._magazineAmmoCount), i = fed.IndexOf(t.C);
            return i < 0 ? loaded : loaded + pool / fed.Count + (i < pool % fed.Count ? 1 : 0);
        }

        /// <summary>The ends of the hull. Its model need not have its middle amidships, so the mesh is asked first.</summary>
        private Hull Measure()
        {
            float half = Mathf.Max(Unit._obp._length * 0.0148809375f * 0.5f, 0.1f), reach = Cells.Max(c => Mathf.Abs(c.Pos.x)) * 1.15f;
            var h = new Hull { Stern = -half, Bow = half, HalfBeam = Mathf.Max(half * 0.12f, reach) };
            try { FromMesh(h, half, reach); }
            catch (Exception e) { Plugin.Log.LogDebug("Hull of " + Unit.DisplayNameShort + " taken from its length: " + e.Message); }
            if (Unit is Submarine) Boat(h, reach);
            float margin = half * 0.03f;
            h.Stern = Mathf.Min(h.Stern, Cells.Min(c => c.Pos.y) - margin);
            h.Bow = Mathf.Max(h.Bow, Cells.Max(c => c.Pos.y) + margin);
            return h;
        }

        private void Boat(Hull h, float reach)
        {
            try { h.Boat = Silhouette.Of(Unit, Unit._obp._length * 0.0148809375f); }
            catch (Exception e) { Plugin.Log.LogDebug("Outline of " + Unit.DisplayNameShort + " not taken from its model: " + e.Message); }
            if (h.Boat == null) h.Boat = Silhouette.Plain(h.Stern, h.Bow, Mathf.Max((h.Bow - h.Stern) * 0.05f, reach), Cells.Select(c => c.Pos.y));
            h.Stern = h.Boat.Stern;
            h.Bow = h.Boat.Bow;
            h.HalfBeam = Mathf.Max(h.Boat.HalfBeam, reach);
        }

        private void FromMesh(Hull h, float half, float reach)
        {
            float stern = float.MaxValue, bow = float.MinValue, beam = 0;
            foreach (MeshCollider part in Unit.GetComponentsInChildren<MeshCollider>(true))
            {
                if (part.sharedMesh == null) continue;
                Bounds b = part.sharedMesh.bounds;
                float lo = float.MaxValue, hi = float.MinValue, side = 0;
                for (int i = 0; i < 8; i++)
                {
                    var corner = b.center + Vector3.Scale(b.extents, new Vector3((i & 1) * 2 - 1, (i & 2) - 1, (i & 4) / 2 - 1));
                    Vector3 p = Unit.transform.InverseTransformPoint(part.transform.TransformPoint(corner));
                    lo = Mathf.Min(lo, p.z);
                    hi = Mathf.Max(hi, p.z);
                    side = Mathf.Max(side, Mathf.Abs(p.x));
                }
                // the hull is the one part about as long as the ship
                if (hi - lo < half * 1.6f || hi - lo > half * 2.4f) continue;
                stern = Mathf.Min(stern, lo);
                bow = Mathf.Max(bow, hi);
                beam = Mathf.Max(beam, side);
            }
            if (bow <= stern) return;
            h.Stern = stern;
            h.Bow = bow;
            h.HalfBeam = Mathf.Max(beam, reach);
        }

        private static string TypeName(WeaponSystemLauncher l)
        {
            string n = l.DisplayName?.Value;
            return Ciws.Readable(!string.IsNullOrEmpty(n) ? n : !string.IsNullOrEmpty(l._systemName) ? l._systemName : "VLS");
        }

        private Vector2 Local(Tube t)
        {
            if (t.C._gunObject == null) return Vector2.zero;
            Vector3 p = Unit.transform.InverseTransformPoint(t.C._gunObject.transform.position);
            return new Vector2(p.x, p.z);
        }

        /// <summary>Give rounds that were loaded since a place in their pack.</summary>
        public void Seat() { foreach (Tube t in ByContainer.Values) Tube.Seat(t.Slots); }

        /// <summary>The first tube of this container.</summary>
        public Tube Find(WeaponContainer c) { return ByContainer.TryGetValue(c, out Tube t) ? t : null; }

        /// <summary>Rounds of a type the launcher could fire, wherever the game keeps them.</summary>
        public static int Stock(WeaponSystem l, string ammo) { return l.getLoadedAmmoCount(ammo) + l.getMagazineAmmoCount(ammo); }
    }
}
