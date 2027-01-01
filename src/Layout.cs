using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace VlsCellMenu
{
    /// <summary>
    /// The rows and columns of a module. Order and neighbours are those on deck (bow to the right, starboard down).
    /// </summary>
    internal sealed class Spread<T>
    {
        public readonly Dictionary<T, (int col, int row)> At = new Dictionary<T, (int col, int row)>();
        public int Cols, Rows;

        /// <param name="along">towards the bow</param>
        /// <param name="across">towards starboard</param>
        /// <param name="tol">differences below this count as the same row or column</param>
        /// <param name="fallbackRows">rows to use when the positions do not make a sensible grid</param>
        public Spread(IList<T> items, Func<T, float> along, Func<T, float> across, float tol, int fallbackRows)
        {
            var cols = Ranks(items, along, tol, out Cols);
            var rows = Ranks(items, across, tol, out Rows);
            foreach (T t in items) At[t] = (cols[t], rows[t]);
            if (At.Values.Distinct().Count() == items.Count && Cols * Rows <= Math.Max(9, items.Count * 2)) return;
            // stacked or skewed: one after the other
            for (int i = 0; i < items.Count; i++) At[items[i]] = (i / fallbackRows, i % fallbackRows);
            Cols = (items.Count + fallbackRows - 1) / fallbackRows;
            Rows = Math.Min(items.Count, fallbackRows);
        }

        private static Dictionary<T, int> Ranks(IList<T> items, Func<T, float> f, float tol, out int count)
        {
            var d = new Dictionary<T, int>();
            count = 0;
            float start = 0;
            foreach (T t in items.OrderBy(f))
            {
                if (count == 0 || f(t) - start > tol) { count++; start = f(t); }
                d[t] = count - 1;
            }
            return d;
        }
    }

    /// <summary>Where the ship begins and ends, in its own frame.</summary>
    internal sealed class Hull
    {
        public float Stern, Bow, HalfBeam;
        /// <summary>A submarine's outline; null for a ship.</summary>
        public Silhouette Boat;
        public float Along(float y) { return (y - Stern) / (Bow - Stern); }
    }

    /// <summary>Everything placed, in pixels.</summary>
    internal sealed class View
    {
        public float Size, Width, Height;    // Size: of a cell; a drum is larger
        public bool Fits;
        public readonly Dictionary<Group, (float x, float y, float w, float h)> Groups = new Dictionary<Group, (float x, float y, float w, float h)>();
        public readonly Dictionary<Block, (float x, float y, float w, float h)> Modules = new Dictionary<Block, (float x, float y, float w, float h)>();
        public readonly Dictionary<Cell, (float x, float y, float d)> Cells = new Dictionary<Cell, (float x, float y, float d)>();
        public readonly List<(float x, float y, float w, float h)> Vents = new List<(float x, float y, float w, float h)>();
    }

    internal static class Layout
    {
        public const float Gap = 3, Header = 20;
        private static readonly float[] Sizes = { 46, 40, 36, 32, 28, 24 };

        /// <summary>The height of the bar under a cell that tells its hatch.</summary>
        public static float Strip(float size) { return size >= 36 ? 12 : size >= 32 ? 10 : 7; }

        public static Spread<Cell> OfModule(Block m) { return new Spread<Cell>(m.Cells, c => c.Pos.y, c => c.Pos.x, Plan.Pitch(m.Cells) * 0.6f, m.Cells.Count > 16 ? 8 : 2); }

        // ---- the two pictures ----

        /// <summary>The cell view: the largest cells with which everything fits without scrolling; the smallest if none do.</summary>
        public static View OfCells(Plan plan, Bank only, float width, float height, Hull hull, float zoom = 1)
        {
            View v = null;
            foreach (float size in Sizes)
            {
                v = Of(plan.Zones, only, size, null, only == null ? hull : null, width);
                if (v.Width <= width && v.Height <= height) break;
            }
            return zoom == 1 ? v : Of(plan.Zones, only, Math.Max(10, v.Size * zoom), null, only == null ? hull : null, width);
        }

        /// <summary>The ship drawing: everything where it is on the ship. The cells are drawn larger than life, or they could not be told apart.</summary>
        public static View OfShip(Plan plan, Hull hull, float width, float height)
        {
            for (float size = Math.Max(20, height * 0.1f); ; size -= 1)
            {
                View v = Of(plan.Zones, null, size, (width, height), hull);
                if (v.Fits || size <= 4) return v;
            }
        }

        /// <param name="only">leave out the other banks</param>
        /// <param name="deck">the size of the ship drawing; null for the cell view</param>
        /// <param name="hull">place along the ship by it; null: close together</param>
        public static View Of(IList<Zone> zones, Bank only, float size, (float w, float h)? deck, Hull hull = null, float width = 0)
        {
            var v = new View { Size = size, Fits = true };
            bool onShip = deck != null;
            float moduleGap = onShip ? Math.Max(3, size * 0.35f) : 8, groupGap = onShip ? 5 : 18, pad = onShip ? 4 : 0, head = onShip ? 0 : Header;
            float scaleX = onShip ? deck.Value.w / (hull.Bow - hull.Stern) : 0, scaleY = onShip ? deck.Value.h * 0.94f / (2 * hull.HalfBeam) : 0;

            // each zone by itself: modules within groups, groups within the zone
            var parts = new List<(Zone zone, View view)>();
            var inners = new List<(Zone zone, List<Group> groups, Dictionary<Group, View> inner)>();
            foreach (Zone z in zones)
            {
                var groups = z.Groups.Where(g => only == null || g.Banks.Contains(only)).ToList();
                if (groups.Count == 0) continue;
                var inner = new Dictionary<Group, View>();
                foreach (Group g in groups)
                {
                    var modules = g.Modules.Where(m => only == null || m.Cells.Any(only.Cells.Contains)).ToList();
                    var cut = modules.ToDictionary(m => m, m => Cut(m, size, onShip));
                    float[] mx = Solve(modules.Select(m => new Item(m.Min.y, m.Max.y, m.Min.x, m.Max.x, cut[m].Width)).ToList(), moduleGap, true, out float gw);
                    // a row that follows the side of the ship keeps a little of its slant
                    float slant = onShip ? scaleY : size / 0.012f * 0.25f;
                    var rows = modules.Select(m => new Item(m.Min.x, m.Max.x, m.Min.y, m.Max.y, cut[m].Height) { Target = (m.Mid.x - g.Mid.x) * slant }).ToList();
                    float[] my = Solve(rows, moduleGap, false, out float gh, Spanned(rows), true);
                    var gv = new View();
                    float wide = onShip ? 0 : Math.Min(190, 6.6f * (g.Name.Length + 10));
                    for (int i = 0; i < modules.Count; i++) Copy(cut[modules[i]], gv, pad + mx[i] - cut[modules[i]].Width / 2, pad + head + my[i] - cut[modules[i]].Height / 2);
                    gv.Width = Math.Max(gw + 2 * pad, wide);
                    gv.Height = gh + 2 * pad + head;
                    inner[g] = gv;
                }
                inners.Add((z, groups, inner));
            }
            View Zoned(Zone z, List<Group> groups, Dictionary<Group, View> inner, float high)
            {
                Vector2 mid = (z.Min + z.Max) / 2;
                var along = groups.Select(g => new Item(g.Min.y, g.Max.y, g.Min.x, g.Max.x, inner[g].Width) { Target = (g.Mid.y - mid.y) * scaleX }).ToList();
                var across = groups.Select(g => new Item(g.Min.x, g.Max.x, g.Min.y, g.Max.y, inner[g].Height) { Target = onShip ? (g.Mid.x - mid.x) * scaleY : hull != null ? g.Mid.x / hull.HalfBeam * high / 2 : 0 }).ToList();
                float[] x = Solve(along, groupGap, true, out float w, onShip ? Spanned(along) : 0);
                float[] y = Solve(across, onShip ? groupGap : 8, false, out float h, onShip ? Math.Min(deck.Value.h * 0.9f, Spanned(across)) : high, onShip);
                var zv = new View { Width = w, Height = h };
                for (int i = 0; i < groups.Count; i++)
                {
                    View gv = inner[groups[i]];
                    float gx = x[i] - gv.Width / 2, gy = y[i] - gv.Height / 2;
                    Copy(gv, zv, gx, gy);
                    zv.Groups[groups[i]] = (gx, gy, gv.Width, gv.Height);
                }
                return zv;
            }
            // in the cell view launchers at the sides of the ship go up to the sides, as far as the tallest zone leaves room
            float highest = onShip || hull == null || inners.Count == 0 ? 0 : inners.Max(i => Zoned(i.zone, i.groups, i.inner, 0).Height);
            // the two rows of a submarine do not meet in the middle
            if (!onShip && hull?.Boat != null && inners.Any(i => i.groups.Any(g => g.Mid.x < -0.02f) && i.groups.Any(g => g.Mid.x > 0.02f))) highest += size;
            foreach (var (z, groups, inner) in inners) parts.Add((z, Zoned(z, groups, inner, highest)));

            // the zones along the ship
            float room = onShip ? deck.Value.w : width;
            var items = parts.Select(p =>
            {
                float at = (p.zone.Min.y + p.zone.Max.y) / 2;
                return new Item(p.zone.Min.y, p.zone.Max.y, 0, 0, p.view.Width) { Target = hull == null ? 0 : hull.Along(at) * room - room / 2 };
            }).ToList();
            float[] zx = Solve(items, onShip ? groupGap : 24, true, out float total, hull == null ? 0 : room);
            float tall = parts.Count == 0 ? 0 : parts.Max(p => p.view.Height);
            v.Width = total;
            v.Height = onShip ? deck.Value.h : tall;
            if (onShip && (total > deck.Value.w || tall > deck.Value.h * 0.9f)) v.Fits = false;
            for (int i = 0; i < parts.Count; i++)
            {
                View p = parts[i].view;
                float top = (v.Height - p.Height) / 2;
                if (onShip)
                {
                    float mid = (parts[i].zone.Min.x + parts[i].zone.Max.x) / 2;
                    top = Math.Max(v.Height * 0.03f, Math.Min(v.Height * 0.97f - p.Height, top + mid * scaleY));
                    if (Math.Abs(zx[i] - total / 2 - items[i].Target) > deck.Value.w * 0.03f) v.Fits = false;
                }
                Copy(p, v, zx[i] - p.Width / 2, top);
            }
            // larger than life, but nothing may stray far from its place
            if (onShip) foreach (var m in v.Modules) if (Math.Abs(m.Value.x + m.Value.w / 2 - hull.Along(m.Key.Mid.y) * deck.Value.w) > deck.Value.w * 0.075f) v.Fits = false;
            return v;
        }

        private static float Spanned(List<Item> items) { return items.Max(i => i.Target + i.Size / 2) - items.Min(i => i.Target - i.Size / 2); }

        private static void Copy(View from, View to, float dx, float dy)
        {
            foreach (var g in from.Groups) to.Groups[g.Key] = (g.Value.x + dx, g.Value.y + dy, g.Value.w, g.Value.h);
            foreach (var m in from.Modules) to.Modules[m.Key] = (m.Value.x + dx, m.Value.y + dy, m.Value.w, m.Value.h);
            foreach (var c in from.Cells) to.Cells[c.Key] = (c.Value.x + dx, c.Value.y + dy, c.Value.d);
            foreach (var e in from.Vents) to.Vents.Add((e.x + dx, e.y + dy, e.w, e.h));
        }

        // ---- one module ----

        private static View Cut(Block m, float size, bool onShip)
        {
            var v = new View();
            if (m.Ring)
            {
                // the true angles; the radius that just keeps the cells apart
                Vector2 mid = Plan.Centre(m.Cells);
                float r = (size + (onShip ? 1.5f : Gap + 1)) / (2 * (float)Math.Sin(Math.PI / m.Cells.Count)), rim = onShip ? Math.Max(1.5f, size * 0.15f) : 6, half = r + size / 2 + rim;
                foreach (Cell c in m.Cells)
                {
                    Vector2 d = (c.Pos - mid).normalized;
                    v.Cells[c] = (half + d.y * r - size / 2, half + d.x * r - size / 2, size);
                }
                v.Width = v.Height = 2 * half;
            }
            else
            {
                Spread<Cell> at = OfModule(m);
                float d = m.Pack ? (float)Math.Round(size * (onShip ? 1.8f : 2.2f)) : m.Drum ? (float)Math.Round(size * (onShip ? 1.8f : 1.9f)) : m.Cells.Any(c => c.Lid != null && c.Tubes.Count > 1) ? (float)Math.Round(size * 1.6f) : size;
                float gap = onShip ? (size >= 8 ? 2 : 1) : Gap, strip = onShip ? 0 : m.Covered ? 2 * Strip(size) + 1 : Strip(size);
                float duct = m.Vent == Vent.None ? 0 : Math.Max(2, (float)Math.Round(size * (m.Vent == Vent.Middle ? 0.14f : 0.2f)));
                // the duct runs between the two rows of cells, whichever way the module is turned
                bool upright = m.Vent == Vent.Middle && at.Cols == 2, flat = m.Vent == Vent.Middle && !upright && at.Rows == 2;
                float dx = 0, dy = 0;
                bool port = (m.Min.x + m.Max.x) < 0;
                if (m.Vent == Vent.Inboard && !port) dy = duct + gap;
                foreach (Cell c in m.Cells)
                {
                    var p = at.At[c];
                    v.Cells[c] = (dx + p.col * (d + gap) + (upright && p.col == 1 ? duct + gap : 0), dy + p.row * (d + strip + gap) + (flat && p.row == 1 ? duct + gap : 0), d);
                }
                v.Width = at.Cols * (d + gap) - gap + (upright ? duct + gap : 0);
                v.Height = at.Rows * (d + strip + gap) - gap + (flat || m.Vent == Vent.Inboard ? duct + gap : 0);
                if (upright) v.Vents.Add((d + gap, 0, duct, v.Height - strip));
                if (flat) v.Vents.Add((0, d + strip + gap, v.Width, duct));
                if (m.Vent == Vent.Inboard) v.Vents.Add((0, port ? v.Height - duct : 0, v.Width, duct));
            }
            v.Modules[m] = (0, 0, v.Width, v.Height);
            return v;
        }

        // ---- putting things in order along one direction ----

        private sealed class Item
        {
            public readonly float Lo, Hi, OtherLo, OtherHi, Size;     // where it lies on the ship; its length on the screen
            public float Target;                                      // where its middle should be, from the middle of the room
            public float Mid { get { return (Lo + Hi) / 2; } }
            public Item(float lo, float hi, float otherLo, float otherHi, float size) { Lo = lo; Hi = hi; OtherLo = otherLo; OtherHi = otherHi; Size = size; }
        }

        /// <summary>
        /// The middle of each item on the screen. What lies on one line on the ship stays on one line, what lies behind something else stays behind it,
        /// and nothing overlaps. Within that, items go as near to their targets as they can, or to the middle.
        /// </summary>
        /// <param name="alongShip">which direction settles two items that overlap on the ship</param>
        /// <param name="loose">what is apart in the other direction already may stand beside each other in this one</param>
        /// <param name="room">at least this much space, if known; then the targets count</param>
        private static float[] Solve(List<Item> items, float gap, bool alongShip, out float total, float room = 0, bool loose = false)
        {
            const float apart = 0.003f, same = 0.008f;
            int n = items.Count;
            var line = new int[n];           // items on one line share a position
            var lines = new List<List<int>>();
            foreach (int i in Enumerable.Range(0, n).OrderBy(i => items[i].Mid))
            {
                List<int> last = lines.LastOrDefault();
                if (last == null || items[i].Mid - items[last[0]].Mid > same || last.Any(j => Apart(items[j], items[i]))) lines.Add(last = new List<int>());
                last.Add(i);
                line[i] = lines.Count - 1;
            }
            bool Apart(Item a, Item b)
            {
                bool here = Plan.Gap(a.Lo, a.Hi, b.Lo, b.Hi) > apart, there = Plan.Gap(a.OtherLo, a.OtherHi, b.OtherLo, b.OtherHi) > apart;
                return here && !(loose && there) || !here && !there && alongShip;
            }
            int k = lines.Count;
            var need = new float[k, k];
            for (int a = 0; a < k; a++)
                for (int b = a + 1; b < k; b++)
                    foreach (int i in lines[a]) foreach (int j in lines[b]) if (Apart(items[i], items[j])) need[a, b] = Math.Max(need[a, b], (items[i].Size + items[j].Size) / 2 + gap);
            float[] half = lines.Select(l => l.Max(i => items[i].Size) / 2).ToArray();

            var min = new float[k];
            total = 0;
            for (int b = 0; b < k; b++)
            {
                min[b] = half[b];
                for (int a = 0; a < b; a++) min[b] = Math.Max(min[b], min[a] + need[a, b]);
                total = Math.Max(total, min[b] + half[b]);
            }
            bool aim = room > 0;
            total = Math.Max(total, room);
            var max = new float[k];
            for (int a = k - 1; a >= 0; a--)
            {
                max[a] = total - half[a];
                for (int b = a + 1; b < k; b++) max[a] = Math.Min(max[a], max[b] - need[a, b]);
            }
            var at = new float[k];
            if (!aim) for (int a = 0; a < k; a++) at[a] = (min[a] + max[a]) / 2;
            else
            {
                // pushed forward from the first, pushed back from the last: the mean of the two keeps every distance too
                float whole = total;
                float[] goal = lines.Select((l, a) => Math.Max(min[a], Math.Min(max[a], whole / 2 + l.Average(i => items[i].Target)))).ToArray();
                float[] up = (float[])goal.Clone(), down = (float[])goal.Clone();
                for (int b = 0; b < k; b++) for (int a = 0; a < b; a++) up[b] = Math.Max(up[b], up[a] + need[a, b]);
                for (int a = k - 1; a >= 0; a--) for (int b = a + 1; b < k; b++) down[a] = Math.Min(down[a], down[b] - need[a, b]);
                for (int a = 0; a < k; a++) at[a] = (up[a] + down[a]) / 2;
            }
            return Enumerable.Range(0, n).Select(i => at[line[i]]).ToArray();
        }
    }
}
