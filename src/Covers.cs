using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using SeaPower;
using UnityEngine;
using Data = SeaPower.ObjectCodeAnimationSequence.Data;
using Sequence = SeaPower.ObjectCodeAnimationSequence;

namespace VlsCellMenu
{
    /// <summary>A door in the casing of a submarine that lies over the hatches of one or more missile tubes.</summary>
    internal sealed class Shield
    {
        public WeaponSystemLauncher L;
        public readonly List<GameObject> Parts = new List<GameObject>();
        public ObjectCodeAnimation Open, Close;
        public Door State;
        public readonly List<Cell> Cells = new List<Cell>();
        public double Needed = double.MinValue;      // when something last had need of it
    }

    /// <summary>
    /// The outer covers of boats such as the Oscar and the Charlie class. The files move them either with the whole launcher, all at once, or as the first half of each tube's own hatch.
    /// On the player's submarines they are taken out of both, and move one by one, apart from the hatches.
    /// </summary>
    internal static class Covers
    {
        private static readonly HashSet<WeaponSystemLauncher> Mine = new HashSet<WeaponSystemLauncher>();
        private static readonly Dictionary<WeaponSystemLauncher, string> Saved = new Dictionary<WeaponSystemLauncher, string>();
        private static readonly FieldInfo SystemOpens = AccessTools.Field(typeof(WeaponSystem), "_openSystemAnimation"), SystemCloses = AccessTools.Field(typeof(WeaponSystem), "_closeSystemAnimation");
        private static float _next;
        private const string Key = "FireControlCovers";
        private const float Together = 0.1f;

        public static bool Found { get { return SystemOpens != null && SystemCloses != null; } }

        // ---- reading the files ----

        /// <summary>From when to when a part moves; false: it never does.</summary>
        internal static bool Moves(Sequence s, out float from, out float to)
        {
            from = to = 0;
            bool moves = false;
            for (int i = 1; i < s._sequenceData.Count; i++)
            {
                Data a = s._sequenceData[i - 1], b = s._sequenceData[i];
                if ((a._position - b._position).sqrMagnitude < 1e-12f && (a._rotation - b._rotation).sqrMagnitude < 1e-8f) continue;
                if (!moves) from = a._time;
                to = b._time;
                moves = true;
            }
            return moves;
        }

        private static List<(GameObject part, float from, float to)> Timetable(ObjectCodeAnimation a)
        {
            var list = new List<(GameObject part, float from, float to)>();
            if (a == null) return list;
            foreach (var g in a._sequences.Where(s => s._animObject != null && !s._useSpawnedObject).GroupBy(s => s._animObject))
            {
                float from = float.MaxValue, to = float.MinValue;
                foreach (Sequence s in g) if (Moves(s, out float f, out float t)) { from = Mathf.Min(from, f); to = Mathf.Max(to, t); }
                if (from <= to) list.Add((g.Key, from, to));
            }
            return list;
        }

        /// <summary>The tube's own hatch, where its animation first moves covers out of the way; null where it does not. Of the parts the files call hatches it is the one that moves last.</summary>
        internal static GameObject OwnHatch(WeaponSystemLauncher l, WeaponContainer c, out List<GameObject> covers)
        {
            covers = null;
            var all = Timetable(c._openAnimation);
            var hatches = all.Where(p => l._containers.Any(q => q._hatches.Contains(p.part))).ToList();
            if (hatches.Count < 2) return null;
            var own = hatches.OrderBy(p => p.from).Last();
            covers = all.Where(p => p.part != own.part && p.to <= own.from + Together).Select(p => p.part).ToList();
            return covers.Count == 0 ? null : own.part;
        }

        /// <summary>The part of an animation that moves these, beginning at once.</summary>
        internal static ObjectCodeAnimation Only(ObjectCodeAnimation a, ICollection<GameObject> parts)
        {
            if (a == null) return null;
            var those = a._sequences.Where(s => parts.Contains(s._animObject)).ToList();
            if (those.Count == 0) return null;
            float start = float.MaxValue;
            foreach (Sequence s in those) if (Moves(s, out float from, out _)) start = Mathf.Min(start, from);
            if (start == float.MaxValue) start = 0;
            var only = new ObjectCodeAnimation();
            foreach (Sequence s in those)
            {
                var copy = new Sequence(s);
                copy._sequenceData.Clear();
                int first = Math.Max(0, s._sequenceData.FindLastIndex(d => d._time <= start));
                for (int i = first; i < s._sequenceData.Count; i++) copy._sequenceData.Add(Later(s._sequenceData[i], -start));
                only.addSequence(copy);
            }
            return only;
        }

        private static Data Later(Data d, float by)
        {
            var copy = new Data();
            foreach (FieldInfo f in typeof(Data).GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)) f.SetValue(copy, f.GetValue(d));
            copy._time = Mathf.Max(0, d._time + by);
            return copy;
        }

        /// <summary>Where a part is, seen from above, in the ship's frame.</summary>
        private static Vector2 Middle(GameObject part, Transform ship)
        {
            try { if (Bounded(part, ship, out Vector2 middle)) return middle; }
            catch (Exception e) { Plugin.Log.LogDebug("Cover placed by its hinge: " + e.Message); }
            Vector3 at = ship.InverseTransformPoint(part.transform.position);
            return new Vector2(at.x, at.z);
        }

        private static bool Bounded(GameObject part, Transform ship, out Vector2 middle)
        {
            Vector2 lo = new Vector2(float.MaxValue, float.MaxValue), hi = -lo;
            foreach (MeshFilter f in part.GetComponentsInChildren<MeshFilter>(true))
            {
                if (f.sharedMesh == null) continue;
                Bounds b = f.sharedMesh.bounds;
                for (int i = 0; i < 8; i++)
                {
                    Vector3 p = ship.InverseTransformPoint(f.transform.TransformPoint(b.center + Vector3.Scale(b.extents, new Vector3((i & 1) * 2 - 1, (i & 2) - 1, (i & 4) / 2 - 1))));
                    lo = new Vector2(Mathf.Min(lo.x, p.x), Mathf.Min(lo.y, p.z));
                    hi = new Vector2(Mathf.Max(hi.x, p.x), Mathf.Max(hi.y, p.z));
                }
            }
            middle = (lo + hi) / 2;
            return hi.x >= lo.x;
        }

        /// <summary>Find the covers of a submarine and tell its cells which lie over them. Nothing is changed yet.</summary>
        public static void Read(Ship ship)
        {
            foreach (WeaponSystemLauncher l in ship.Launchers)
            {
                List<Cell> cells = ship.Cells.Where(c => c.Tubes[0].L == l && !c.Tubes[0].ByLauncher).ToList();
                if (cells.Count == 0) continue;
                try { if (!OfLauncher(ship, l, cells)) OfTubes(l, cells); }
                catch (Exception e)
                {
                    Plugin.Log.LogError("Outer covers of " + ship.Unit.DisplayNameShort + " left to the game: " + e);
                    foreach (Cell c in cells) { c.Shields.Clear(); c.Under = null; }
                }
            }
        }

        private static bool OfLauncher(Ship ship, WeaponSystemLauncher l, List<Cell> cells)
        {
            var open = (ObjectCodeAnimation)SystemOpens.GetValue(l);
            var close = (ObjectCodeAnimation)SystemCloses.GetValue(l);
            if (open == null || close == null || !l._containers.Any(c => c._openAnimation != null)) return false;
            var all = Timetable(open);
            // a launcher that rises out of the casing is no cover: the game goes on raising it
            if (all.Count == 0 || open._sequences.Any(s => s._useSpawnedObject) || all.Any(p => l._containers.Any(c => c._gunObject != null && c._gunObject.transform.IsChildOf(p.part.transform)))) return false;
            float start = all.Min(p => p.from), end = all.Where(p => p.from < start + Together).Min(p => p.to);
            var outer = all.Where(p => p.from < end - Together).Select(p => p.part).ToList();
            var inner = all.Select(p => p.part).Except(outer).ToList();

            Transform at = ship.Unit.transform;
            var where = all.ToDictionary(p => p.part, p => Middle(p.part, at));
            GameObject Nearest(Vector2 to, IEnumerable<GameObject> of) { return of.OrderBy(p => (where[p] - to).sqrMagnitude).First(); }
            // a slanted tube begins well aft of its mouth, so go by its hatch
            var mouth = cells.ToDictionary(c => c, c => { GameObject lid = c.Tubes[0].C._hatches.Find(q => q != null); return lid != null ? Middle(lid, at) : c.Pos; });
            var found = new List<Shield>();
            foreach (var g in cells.GroupBy(c => Nearest(mouth[c], outer)))
            {
                var s = new Shield { L = l };
                s.Parts.Add(g.Key);
                s.Cells.AddRange(g);
                found.Add(s);
            }
            // the second leaf of a cover, and what opens only once the covers are out of the way
            foreach (GameObject p in all.Select(p => p.part).Where(p => found.All(s => s.Parts[0] != p))) found.OrderBy(s => (where[s.Parts[0]] - where[p]).sqrMagnitude).First().Parts.Add(p);
            foreach (Shield s in found)
            {
                s.Open = Only(open, s.Parts);
                s.Close = Only(close, s.Parts);
                if (s.Close == null) return false;
            }
            foreach (Shield s in found) foreach (Cell c in s.Cells) c.Shields.Add(s);
            // several cells under one large hatch below the cover are flooded together
            if (inner.Count > 0) foreach (var g in cells.GroupBy(c => Nearest(mouth[c], inner)).Where(g => g.Count() > 1)) foreach (Cell c in g) c.Under = g.First();
            return true;
        }

        private static void OfTubes(WeaponSystemLauncher l, List<Cell> cells)
        {
            var found = new Dictionary<GameObject, Shield>();
            foreach (Cell cell in cells)
                foreach (WeaponContainer c in cell.Tubes.Select(t => t.C).Distinct())
                {
                    if (OwnHatch(l, c, out List<GameObject> covers) == null || Only(c._closeAnimation, covers) == null) continue;
                    foreach (GameObject part in covers)
                    {
                        if (!found.TryGetValue(part, out Shield s))
                        {
                            s = new Shield { L = l, Open = Only(c._openAnimation, new[] { part }), Close = Only(c._closeAnimation, new[] { part }) };
                            if (s.Close == null) continue;
                            s.Parts.Add(part);
                            found[part] = s;
                        }
                        if (!s.Cells.Contains(cell)) { s.Cells.Add(cell); cell.Shields.Add(s); }
                    }
                }
        }

        // ---- what the rest of the mod asks ----

        public static bool Has(Ship s) { return s != null && s.Cells.Any(c => c.Shields.Count > 0); }
        private static List<Shield> Of(Cell c) { return c.Shields.Count > 0 && Mine.Contains(c.Shields[0].L) ? c.Shields : None; }
        private static readonly List<Shield> None = new List<Shield>();
        private static List<Shield> Of(IEnumerable<Cell> cells) { return cells.SelectMany(Of).Distinct().ToList(); }

        /// <summary>Nothing over the hatch of this tube. Also where there is no cover, or the game still moves it.</summary>
        public static bool IsOpen(Tube t) { return Of(t.Cell).All(s => s.State == Door.Open); }
        public static bool IsMoving(Cell c) { return Of(c).Any(s => s.State == Door.Opening || s.State == Door.Closing); }

        /// <summary>A tube can lie under the edges of two covers: open when both are.</summary>
        public static Door State(Cell c)
        {
            List<Shield> all = Of(c);
            return all.Any(s => s.State == Door.Opening) ? Door.Opening : all.Any(s => s.State == Door.Closing) ? Door.Closing : all.Count > 0 && all.All(s => s.State == Door.Open) ? Door.Open : Door.Shut;
        }

        public static string WhyNotOpen(IEnumerable<Cell> cells)
        {
            List<Shield> all = Of(cells);
            return all.Count == 0 ? "there is no outer cover" : all.Any(s => s.L.Inoperable.Value) ? "the launcher is damaged" : all.All(s => s.State == Door.Opening || s.State == Door.Open) ? "the covers are open" : all.Any(s => s.State == Door.Closing) ? "the covers are moving" : null;
        }

        private static string WhyNotShut(Shield s)
        {
            if (s.L.Inoperable.Value) return "the launcher is damaged";
            if (s.State == Door.Opening || s.State == Door.Closing) return "the covers are moving";
            if (Used(s)) return "shut the hatches under them first";
            return s.L._executingEngageTask ? "a launch is under way" : null;
        }

        private static bool Used(Shield s) { return s.Cells.Any(c => c.Tubes.Any(t => Hatches.IsOpen(t) || Hatches.IsMoving(t))); }

        public static string WhyNotShut(IEnumerable<Cell> cells) { return Of(cells).Where(s => s.State != Door.Shut).Select(WhyNotShut).FirstOrDefault(w => w != null); }

        /// <summary>Shut covers among these: the button opens. None: it shuts.</summary>
        public static bool WantsOpening(IEnumerable<Cell> cells) { return Of(cells).Any(s => s.State == Door.Shut || s.State == Door.Closing); }

        /// <summary>Open the covers over these cells, or shut them when all are open. A tube under the edge of a neighbour's cover moves that one too.</summary>
        public static void Switch(IEnumerable<Cell> cells)
        {
            List<Cell> all = cells.ToList();
            if (WantsOpening(all)) { if (WhyNotOpen(all) == null) foreach (Shield s in Of(all)) Begin(s, true); }
            else if (WhyNotShut(all) == null) foreach (Shield s in Of(all)) Begin(s, false);
        }

        /// <summary>What a shot still waits for, or null.</summary>
        public static string Waits(Tube t) { return IsOpen(t) ? null : State(t.Cell) == Door.Opening ? "the outer cover of cell " + t.Cell.Label + " is opening" : null; }

        /// <summary>The game is about to open the hatch of this container. False: not yet, its covers come first.</summary>
        public static bool Clear(WeaponSystemLauncher l, WeaponContainer c)
        {
            if (Mine.Count == 0 || !Mine.Contains(l)) return true;
            Tube t = Ship.Of(l._baseObject)?.Find(c);
            if (t == null || IsOpen(t)) return true;
            Need(t);
            return false;
        }

        private static void Need(Tube t)
        {
            foreach (Shield s in Of(t.Cell))
            {
                s.Needed = GameTime.missionElapsedTime;
                if (s.State == Door.Shut) Begin(s, true);
            }
        }

        // ---- moving them ----

        private static void Begin(Shield s, bool open)
        {
            if (s.L.Inoperable.Value || s.State != (open ? Door.Shut : Door.Open)) return;
            (open ? s.Open : s.Close).playAnim();
            s.State = open ? Door.Opening : Door.Closing;
            s.Needed = GameTime.missionElapsedTime;
            WeaponContainer c = s.Cells[0].Tubes[0].C;
            if (c._hatchSoundClip == null || c._audioSource == null) return;
            c._audioSource.clip = c._hatchSoundClip;
            c._audioSource.Stop();
            Singleton<EffectsManager>.Instance.PlayWorldSound(c._audioSource);
        }

        public static void Tick()
        {
            float real = Time.realtimeSinceStartup;
            if (real >= _next)
            {
                _next = real + 0.5f;
                Mine.RemoveWhere(l => l == null || l._baseObject == null || l._baseObject.IsDestroyed);
                foreach (WeaponSystemLauncher l in Saved.Keys.Where(l => l == null || l._baseObject == null).ToList()) Saved.Remove(l);
                Taskforce tf = Globals._playerTaskforce;
                if (tf != null && Singleton<SceneCreator>.InstanceExists() && Singleton<SceneCreator>.Instance.IsLoadingDone)
                    foreach (ObjectBase unit in tf._taskforceSubmarines.ToList()) if (unit != null && !unit.IsDestroyed) Begin(Ship.Of(unit));
            }
            if (Mine.Count == 0) return;
            foreach (Tube t in Fire.WantedOpen()) if (!t.ByLauncher && t.Cell.Shields.Count > 0 && SubTubes.IsWet(t)) Need(t);
            double now = GameTime.missionElapsedTime;
            foreach (Shield s in All())
            {
                if (s.State == Door.Opening) { if (!s.Open.update()) s.State = Door.Open; }
                else if (s.State == Door.Closing) { if (!s.Close.update()) s.State = Door.Shut; }
                // without manual tubes the boat looks after them itself
                else if (s.State == Door.Open && !Settings.ManualTubes) { if (Used(s) || s.L._executingEngageTask) s.Needed = now; else if (now - s.Needed > 30 || now < s.Needed) Begin(s, false); }
            }
        }

        private static List<Shield> All() { return Mine.Where(l => l._baseObject != null).Select(l => l._baseObject).Distinct().Select(Ship.Of).Where(s => s != null).SelectMany(s => Of(s.Cells)).ToList(); }

        // ---- taking over ----

        /// <summary>From now on the covers of the player's boat move on their own. The game finds the launcher open and each hatch without a cover.</summary>
        internal static void Begin(Ship ship)
        {
            if (ship == null || !Has(ship)) return;
            foreach (WeaponSystemLauncher l in ship.Launchers)
            {
                if (Mine.Contains(l)) continue;
                List<Shield> mine = ship.Cells.Where(c => c.Tubes[0].L == l).SelectMany(c => c.Shields).Distinct().ToList();
                if (mine.Count == 0 || l._executingEngageTask || l._systemState == WeaponSystem.SystemState.OpeningSystem || l._systemState == WeaponSystem.SystemState.ClosingSystem || l._containers.Any(c => c._playOpenAnimation || c._playCloseAnimation)) continue;
                bool byTube = false;
                foreach (WeaponContainer c in l._containers)
                {
                    GameObject own = OwnHatch(l, c, out List<GameObject> covers);
                    if (own == null || !mine.Any(s => covers.Contains(s.Parts[0]))) continue;
                    byTube = true;
                    List<GameObject> rest = c._openAnimation._sequences.Select(s => s._animObject).Except(covers).ToList();
                    c._openAnimation = Only(c._openAnimation, rest);
                    c._closeAnimation = Only(c._closeAnimation, rest) ?? c._closeAnimation;
                }
                string[] kept = Saved.TryGetValue(l, out string text) ? text.Split('|') : null;
                Saved.Remove(l);
                for (int i = 0; i < mine.Count; i++)
                {
                    bool open = byTube ? mine[i].Cells.Any(c => c.Tubes.Any(t => t.C._areHatchesOpen)) : l._systemState == WeaponSystem.SystemState.SystemOpen;
                    if (kept != null && kept.Length == mine.Count) open |= kept[i] == "1" && byTube;
                    if (kept != null && kept.Length == mine.Count && !byTube) open = kept[i] == "1";
                    mine[i].State = open ? Door.Open : Door.Shut;
                    if (open) mine[i].Open.setOpenState(); else mine[i].Open.setClosedState();
                }
                if (!byTube) { SystemOpens.SetValue(l, null); SystemCloses.SetValue(l, null); }
                Mine.Add(l);
                Plugin.Log.LogInfo(ship.Unit.DisplayNameShort + ", " + l._systemName + ": " + mine.Count + " outer covers: " + string.Join("; ", mine.Select(s => s.Parts[0].name + " over " + string.Join(" ", s.Cells.Select(c => c.Label)))));
            }
        }

        // ---- saved games ----

        internal static string Write(WeaponSystemLauncher l)
        {
            if (!Mine.Contains(l)) return null;
            Ship ship = Ship.Of(l._baseObject);
            return ship == null ? null : string.Join("|", ship.Cells.Where(c => c.Tubes[0].L == l).SelectMany(c => c.Shields).Distinct().Select(s => s.State == Door.Open || s.State == Door.Opening ? "1" : "0"));
        }

        public static void Save(WeaponSystemLauncher l, IniHandler ini, string section)
        {
            string text = Write(l);
            if (!string.IsNullOrEmpty(text)) ini.writeValue(section, Key, text);
        }

        internal static void Keep(WeaponSystemLauncher l, string text) { Saved[l] = text; }

        public static void Read(WeaponSystemLauncher l, IniHandler ini, string section)
        {
            if (!ini.doesKeyExist(section, Key)) return;
            string text = ini.readValue(section, Key, "", performLogging: false);
            if (!string.IsNullOrEmpty(text)) Keep(l, text);
        }
    }
}
