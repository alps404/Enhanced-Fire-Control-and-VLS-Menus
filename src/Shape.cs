using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEngine;

namespace VlsCellMenu
{
    internal enum Vent { None, Middle, Inboard }

    /// <summary>Cells that belong together on deck: a module of a square launcher, or one round launcher.</summary>
    internal sealed class Block
    {
        public string Name;
        public readonly List<Cell> Cells = new List<Cell>();
        public Vector2 Min, Max;
        public bool Ring;            // cells in a circle around a hub
        public bool Round;           // round tubes
        public bool Pack;            // five or more rounds side by side under each hatch
        public bool Drum;            // each cell is a revolving drum with several rounds under one hatch
        public bool Covered;         // outer covers over the hatches
        public int Side;             // -1 or 1: the row along that edge of a submarine
        public Vent Vent;            // where the exhaust duct lies
        public Vector2 Mid { get { return (Min + Max) / 2; } }

        public void Measure()
        {
            Min = new Vector2(Cells.Min(c => c.Pos.x), Cells.Min(c => c.Pos.y));
            Max = new Vector2(Cells.Max(c => c.Pos.x), Cells.Max(c => c.Pos.y));
        }
    }

    /// <summary>Modules side by side that are shown under one title.</summary>
    internal sealed class Group
    {
        public string Name;
        public readonly List<Block> Modules = new List<Block>();
        public readonly List<Bank> Banks = new List<Bank>();
        public Vector2 Min, Max;
        public Vector2 Mid { get { return (Min + Max) / 2; } }
        public void Measure()
        {
            Min = new Vector2(Modules.Min(m => m.Min.x), Modules.Min(m => m.Min.y));
            Max = new Vector2(Modules.Max(m => m.Max.x), Modules.Max(m => m.Max.y));
        }
    }

    /// <summary>All VLS along one stretch of the ship: aft, midships, forward.</summary>
    internal sealed class Zone
    {
        public string Name;
        public readonly List<Group> Groups = new List<Group>();
        public IEnumerable<Block> Modules { get { return Groups.SelectMany(g => g.Modules); } }
        public IEnumerable<Cell> Cells { get { return Modules.SelectMany(m => m.Cells); } }
        public Vector2 Min { get { return new Vector2(Groups.Min(g => g.Min.x), Groups.Min(g => g.Min.y)); } }
        public Vector2 Max { get { return new Vector2(Groups.Max(g => g.Max.x), Groups.Max(g => g.Max.y)); } }
    }

    /// <summary>The cells of one type within a zone.</summary>
    internal sealed class Bank
    {
        public string Name;
        public int Type;             // index into the types
        public readonly HashSet<Cell> Cells = new HashSet<Cell>();
    }

    /// <summary>Finds the modules, their shapes and their neighbours from nothing but where the cells are, what the launcher is called and how many rounds lie under each hatch.</summary>
    internal sealed class Plan
    {
        public readonly List<Zone> Zones = new List<Zone>();       // stern first
        public readonly List<Bank> Banks = new List<Bank>();

        private const float ZoneGap = 0.06f, GroupGap = 0.055f;    // 4 m

        private static readonly Regex Tubular = new Regex(@"mk[ ._-]*(48|56)(?!\d)|mark[ ._-]*(48|56)(?!\d)|camm|lmvls", RegexOptions.IgnoreCase),
            MiddleVent = new Regex(@"mk[ ._-]*(41|48|56)(?!\d)|mark[ ._-]*(41|48|56)(?!\d)|sylver", RegexOptions.IgnoreCase),
            SideVent = new Regex(@"(mk|mark)[ ._-]*57(?!\d)", RegexOptions.IgnoreCase);

        /// <param name="types">display names, in the order of the ship's launchers</param>
        public Plan(IList<Cell> cells, IList<string> types)
        {
            List<Block> modules = Modules(cells);
            foreach (Block m in modules) Style(m);

            // zones
            foreach (Block m in modules.OrderBy(m => m.Min.y))
            {
                Zone z = Zones.LastOrDefault();
                if (z == null || m.Min.y - z.Max.y > ZoneGap) Zones.Add(z = new Zone());
                var g = new Group();
                g.Modules.Add(m);
                g.Measure();
                z.Groups.Add(g);
            }
            // the first is not aft when it lies ahead of the middle of the ship, as on the Kirov
            for (int i = 0; i < Zones.Count; i++)
                Zones[i].Name = Zones.Count == 1 ? "" : i == 0 && Zones[i].Min.y < 0 ? "Aft" : i == Zones.Count - 1 && Zones[i].Max.y > 0 ? "Forward" : "Midships";
            var middle = Zones.Where(z => z.Name == "Midships").ToList();
            if (middle.Count > 1) for (int i = 0; i < middle.Count; i++) middle[i].Name += " " + (i + 1);

            foreach (Zone z in Zones)
            {
                foreach (var g in z.Cells.GroupBy(c => types.IndexOf(c.Type)).OrderBy(g => g.Key))
                {
                    var b = new Bank { Type = g.Key, Name = (z.Name + " " + types[g.Key]).Trim() };
                    foreach (Cell c in g) b.Cells.Add(c);
                    Banks.Add(b);
                }
                foreach (Group g in z.Groups) g.Banks.AddRange(Banks.Where(b => g.Modules[0].Cells.Any(b.Cells.Contains)));
                Join(z.Groups, (a, b) => Gap(a.Min.x, a.Max.x, b.Min.x, b.Max.x) <= GroupGap && Gap(a.Min.y, a.Max.y, b.Min.y, b.Max.y) <= GroupGap && a.Banks.SequenceEqual(b.Banks)
                    // one in the middle of the other: they cannot be framed apart
                    || Gap(a.Min.x, a.Max.x, b.Min.x, b.Max.x) < -0.002f && Gap(a.Min.y, a.Max.y, b.Min.y, b.Max.y) < -0.002f);
                foreach (Group g in z.Groups)
                {
                    g.Name = string.Join(" + ", g.Banks.Select(b => b.Name));
                    var same = z.Groups.Where(o => o != g && o.Banks.SequenceEqual(g.Banks)).ToList();
                    if (same.Count > 0 && Math.Abs(g.Mid.x) > 0.02f) g.Name += g.Mid.x < 0 ? " port" : " stbd";
                }
            }
            Label();
        }

        /// <summary>The empty deck between two stretches; negative when they overlap.</summary>
        public static float Gap(float lo1, float hi1, float lo2, float hi2) { return Math.Max(lo1, lo2) - Math.Min(hi1, hi2); }

        private static void Join(List<Group> groups, Func<Group, Group, bool> together)
        {
            for (int i = 0; i < groups.Count; i++)
                for (int j = i + 1; j < groups.Count; j++)
                {
                    if (!together(groups[i], groups[j])) continue;
                    groups[i].Modules.AddRange(groups[j].Modules);
                    groups[i].Banks.AddRange(groups[j].Banks.Except(groups[i].Banks).ToList());
                    groups[i].Measure();
                    groups.RemoveAt(j);
                    i = -1;
                    break;
                }
        }

        private static List<Block> Modules(IList<Cell> cells)
        {
            var modules = new List<Block>();
            foreach (var launcher in cells.GroupBy(c => c.Module))
            {
                List<Cell> all = launcher.ToList();
                float pitch = Pitch(all);
                // a launcher can hold several round ones, or lie in two places
                List<List<Cell>> close = Clusters(all, pitch * 1.25f);
                foreach (List<Cell> c in close.Where(IsRing).ToList())
                {
                    var ring = new Block { Ring = true };
                    ring.Cells.AddRange(c);
                    modules.Add(ring);
                    foreach (Cell one in c) all.Remove(one);
                }
                foreach (List<Cell> c in Clusters(all, pitch * 2.2f))
                {
                    bool apart = Apart(c);
                    foreach (var row in c.GroupBy(q => apart ? q.Pos.x < 0 ? -1 : 1 : 0))
                    {
                        var m = new Block { Side = row.Key };
                        m.Cells.AddRange(row);
                        modules.Add(m);
                    }
                }
            }
            foreach (Block m in modules) m.Measure();
            // several launchers can share one module, each with some of its cells
            for (int i = 0; i < modules.Count; i++)
                for (int j = i + 1; j < modules.Count; j++)
                {
                    Block a = modules[i], b = modules[j];
                    if (a.Ring || b.Ring || a.Side * b.Side < 0 || a.Cells.Count < 2 && b.Cells.Count < 2) continue;
                    float reach = Math.Min(a.Cells.Count < 2 ? float.MaxValue : Pitch(a.Cells), b.Cells.Count < 2 ? float.MaxValue : Pitch(b.Cells)) * 1.08f;
                    if (Gap(a.Min.x, a.Max.x, b.Min.x, b.Max.x) > reach || Gap(a.Min.y, a.Max.y, b.Min.y, b.Max.y) > reach) continue;
                    if (!a.Cells.Any(p => b.Cells.Any(q => (p.Pos - q.Pos).magnitude <= reach))) continue;
                    a.Cells.AddRange(b.Cells);
                    a.Measure();
                    modules.RemoveAt(j);
                    i = -1;
                    break;
                }
            return modules;
        }

        /// <summary>Hatches along both edges of a submarine, with room for another row between them: two launchers to the eye.</summary>
        private static bool Apart(List<Cell> cells)
        {
            if (cells.Any(c => c.Lid == null || Math.Abs(c.Pos.x) < 0.002f)) return false;
            var port = cells.Where(c => c.Pos.x < 0).ToList();
            var starboard = cells.Where(c => c.Pos.x > 0).ToList();
            return port.Count > 1 && starboard.Count > 1 && starboard.Min(c => c.Lid.Min.x) - port.Max(c => c.Lid.Max.x) >= cells.Average(c => c.Lid.Max.x - c.Lid.Min.x);
        }

        /// <summary>The distance from a cell to its nearest neighbour.</summary>
        public static float Pitch(IList<Cell> cells)
        {
            float d = float.MaxValue;
            for (int i = 0; i < cells.Count; i++)
                for (int j = i + 1; j < cells.Count; j++)
                {
                    float g = (cells[i].Pos - cells[j].Pos).magnitude;
                    if (g > 0.002f) d = Math.Min(d, g);
                }
            return d == float.MaxValue ? 0.012f : d;
        }

        private static List<List<Cell>> Clusters(IEnumerable<Cell> cells, float reach)
        {
            var left = cells.ToList();
            var found = new List<List<Cell>>();
            while (left.Count > 0)
            {
                var c = new List<Cell> { left[0] };
                left.RemoveAt(0);
                for (int i = 0; i < c.Count; i++)
                    for (int j = left.Count - 1; j >= 0; j--)
                        if ((left[j].Pos - c[i].Pos).magnitude <= reach) { c.Add(left[j]); left.RemoveAt(j); }
                found.Add(c);
            }
            return found;
        }

        public static Vector2 Centre(IList<Cell> cells)
        {
            Vector2 sum = Vector2.zero;
            foreach (Cell c in cells) sum += c.Pos;
            return sum / cells.Count;
        }

        /// <summary>Five or more cells, all as far from the middle.</summary>
        private static bool IsRing(List<Cell> cells)
        {
            if (cells.Count < 5) return false;
            Vector2 mid = Centre(cells);
            float r = cells.Average(c => (c.Pos - mid).magnitude);
            return r > 0.002f && cells.All(c => Math.Abs((c.Pos - mid).magnitude - r) < r * 0.1f);
        }

        private static void Style(Block m)
        {
            string name = m.Cells[0].System + " " + m.Cells[0].Type;
            m.Covered = m.Cells.Any(c => c.Shields.Count > 0);
            m.Pack = m.Cells.All(c => c.Tubes.Count >= 5);
            m.Drum = !m.Pack && m.Cells.All(c => c.Depth >= 5);
            m.Round = m.Ring || m.Drum || m.Cells.All(c => c.Lid != null) || Tubular.IsMatch(name);
            m.Vent = m.Ring || m.Drum ? Vent.None : SideVent.IsMatch(name) ? Vent.Inboard : MiddleVent.IsMatch(name) ? Vent.Middle : Vent.None;
        }

        /// <summary>A letter for each module, a number for each of its cells, in the order the panel shows them: left to right, then down; around a round launcher clockwise from the top.</summary>
        private void Label()
        {
            int n = 0;
            foreach (Zone z in Zones)
            {
                View v = Layout.Of(new List<Zone> { z }, null, 30, null);
                foreach (Group g in z.Groups.OrderBy(g => Round(v.Groups[g].y)).ThenBy(g => v.Groups[g].x).ToList())
                    foreach (Block m in g.Modules.OrderBy(m => Round(v.Modules[m].y)).ThenBy(m => v.Modules[m].x).ToList())
                    {
                        string letter = n < 26 ? "" : ((char)('A' + n / 26 - 1)).ToString();
                        letter += (char)('A' + n++ % 26);
                        m.Name = "Launcher " + letter;
                        IEnumerable<Cell> order;
                        if (m.Ring)
                        {
                            Vector2 mid = Centre(m.Cells);
                            order = m.Cells.OrderBy(c => { double a = Math.Atan2(c.Pos.y - mid.y, mid.x - c.Pos.x); return a < -0.2 ? a + 2 * Math.PI : a; });
                        }
                        else { var at = Layout.OfModule(m).At; order = m.Cells.OrderBy(c => at[c].row).ThenBy(c => at[c].col); }
                        int i = 0;
                        foreach (Cell c in order.ToList())
                        {
                            c.Number = ++i;
                            c.Label = i + letter;
                            // tubes of a quad pack: same order, seen from above with the bow to the right
                            int side = (int)Math.Ceiling(Math.Sqrt(c.Tubes.Count)), k = 0;
                            foreach (var column in c.Tubes.OrderBy(t => t.Pos.y).ToList().Select((t, q) => (t, q)).GroupBy(p => p.q / Math.Max(1, side)))
                            {
                                int row = 0;
                                foreach (Tube t in column.Select(p => p.t).OrderBy(t => t.Pos.x)) { t.Col = k; t.Row = row; t.Number = row++ * side + k + 1; }
                                k++;
                            }
                        }
                    }
            }
        }

        private static int Round(float y) { return (int)Math.Round(y / 4); }
    }
}
