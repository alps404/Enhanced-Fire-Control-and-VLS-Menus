using System;
using System.Collections.Generic;
using System.Linq;
using SeaPower;
using UnityEngine;

namespace VlsCellMenu
{
    /// <summary>A missile hatch of a submarine seen from above: its outline is taken from the boat's own model. x: starboard, y: towards the bow, as for the cells.</summary>
    internal sealed class Cover
    {
        public readonly List<Vector2> Edge;
        public readonly Vector2 Min, Max;
        /// <summary>From the model, not assumed.</summary>
        public readonly bool Real;

        public Cover(List<Vector2> edge, bool real)
        {
            Edge = edge;
            Real = real;
            Min = new Vector2(edge.Min(p => p.x), edge.Min(p => p.y));
            Max = new Vector2(edge.Max(p => p.x), edge.Max(p => p.y));
        }

        public float Largest { get { return Mathf.Max(Max.x - Min.x, Max.y - Min.y); } }

        /// <summary>From the ship into a square of this size, bow to the right.</summary>
        public Vector2 On(Vector2 p, float size)
        {
            float s = (size - 2) / Largest;
            return new Vector2(size / 2 + (p.y - (Min.y + Max.y) / 2) * s, size / 2 + (p.x - (Min.x + Max.x) / 2) * s);
        }

        /// <summary>Where the rounds sit under the hatch and how large each is, in a square of this size. True to the model, and a little larger where the hatch leaves room.</summary>
        public List<Vector2> Places(List<Vector2> at, float size, out float part)
        {
            int n = at.Count;
            Vector2 mid = at.Aggregate(Vector2.zero, (a, b) => a + b) / n;
            float pitch = float.MaxValue;
            for (int i = 0; i < n; i++) for (int j = 0; j < i; j++) pitch = Mathf.Min(pitch, (at[i] - at[j]).magnitude);
            List<Vector2> off = at.Select(p => p - mid).ToList();
            Vector2 middle = mid;
            float room = Room(mid);
            if (room <= 0) { middle = (Min + Max) / 2; room = Room(middle); }
            if (n > 1 && pitch < 0.0015f)
            {
                // all in one spot in the files: around the middle, the seventh in it
                int round = n == 7 ? 6 : n;
                off = Enumerable.Range(0, n).Select(i => i >= round ? Vector2.zero : new Vector2(-(float)Math.Cos(2 * Math.PI * i / round), (float)Math.Sin(2 * Math.PI * i / round))).ToList();
                pitch = n == 1 ? 1 : 2 * (float)Math.Sin(Math.PI / round);
            }
            float far = off.Max(o => o.magnitude), scale = n == 1 ? 1 : room * 0.95f / (far + pitch * 0.47f), s = (size - 2) / Largest;
            part = n == 1 ? room * 1.6f * s : pitch * 0.94f * scale * s;
            return off.Select(o => On(middle + o * scale, size)).ToList();
        }

        /// <summary>From a point inside to the nearest part of the edge; 0 or less for a point outside.</summary>
        private float Room(Vector2 p)
        {
            float least = float.MaxValue;
            for (int i = 0; i < Edge.Count; i++)
            {
                Vector2 a = Edge[i], d = Edge[(i + 1) % Edge.Count] - a;
                float l = d.magnitude;
                if (l < 1e-6f) continue;
                least = Mathf.Min(least, (d.x * (p.y - a.y) - d.y * (p.x - a.x)) / l);      // the edge runs anticlockwise
            }
            return least;
        }

        // ---- finding it ----

        /// <summary>The hatch over this cell. Where the model does not tell, a round one.</summary>
        public static Cover Of(Cell cell, Transform ship)
        {
            Tube t = cell.Tubes[0];
            try
            {
                Cover real = From(Parts(t), ship, cell.Pos);
                if (real != null) return real;
            }
            catch (Exception e) { Plugin.Log.LogDebug("Hatch of cell " + cell.Number + " drawn round: " + e.Message); }
            List<Vector2> at = cell.Tubes.Select(q => q.Pos).ToList();
            float r = at.Max(p => (p - cell.Pos).magnitude) + 0.006f;
            return new Cover(Enumerable.Range(0, 24).Select(i => cell.Pos + new Vector2((float)Math.Cos(2 * Math.PI * i / 24), (float)Math.Sin(2 * Math.PI * i / 24)) * r).ToList(), false);
        }

        private static IEnumerable<GameObject> Parts(Tube t)
        {
            if (!t.HasHatch || Hatches.IsOpen(t) || Hatches.IsMoving(t)) return new GameObject[0];
            if (t.ByLauncher) return SubTubes.SystemDoor(t.L)._sequences.Select(s => s._animObject).Where(o => o != null).Distinct();
            return t.Cell.Own != null ? new[] { t.Cell.Own } : t.C._hatches.Where(h => h != null);
        }

        private static Cover From(IEnumerable<GameObject> parts, Transform ship, Vector2 cell)
        {
            foreach (GameObject part in parts)
            {
                var points = new List<Vector2>();
                foreach (MeshFilter f in part.GetComponentsInChildren<MeshFilter>(true))
                {
                    Mesh m = f.sharedMesh;
                    if (m == null) continue;
                    Vector3[] all;
                    if (m.isReadable) all = m.vertices;
                    else { Bounds b = m.bounds; all = Enumerable.Range(0, 8).Select(i => b.center + Vector3.Scale(b.extents, new Vector3((i & 1) * 2 - 1, (i & 2) - 1, (i & 4) / 2 - 1))).ToArray(); }
                    foreach (Vector3 v in all) { Vector3 p = ship.InverseTransformPoint(f.transform.TransformPoint(v)); points.Add(new Vector2(p.x, p.z)); }
                }
                Cover lid = Around(points, cell);
                if (lid != null) return lid;
            }
            return null;
        }

        /// <summary>The outline of these points, if it can be a hatch: 0.3 to 11 m, and at its cell.</summary>
        internal static Cover Around(List<Vector2> points, Vector2 cell)
        {
            List<Vector2> edge = Outline(points);
            if (edge.Count < 3) return null;
            var lid = new Cover(Thin(edge), true);
            float big = lid.Largest, small = Mathf.Min(lid.Max.x - lid.Min.x, lid.Max.y - lid.Min.y);
            if (big < 0.004f || big > 0.16f || small < big * 0.2f || ((lid.Min + lid.Max) / 2 - cell).magnitude > big) return null;
            return lid;
        }

        /// <summary>The convex hull, anticlockwise.</summary>
        internal static List<Vector2> Outline(IEnumerable<Vector2> points)
        {
            List<Vector2> p = points.Select(q => ((int)Math.Round(q.x * 1e5), (int)Math.Round(q.y * 1e5))).Distinct().OrderBy(q => q.Item1).ThenBy(q => q.Item2).Select(q => new Vector2(q.Item1 / 1e5f, q.Item2 / 1e5f)).ToList();
            if (p.Count < 3) return p;
            List<Vector2> Half(IEnumerable<Vector2> q)
            {
                var h = new List<Vector2>();
                foreach (Vector2 c in q)
                {
                    while (h.Count > 1 && ((double)h[h.Count - 1].x - h[h.Count - 2].x) * ((double)c.y - h[h.Count - 2].y) - ((double)h[h.Count - 1].y - h[h.Count - 2].y) * ((double)c.x - h[h.Count - 2].x) <= 1e-12) h.RemoveAt(h.Count - 1);
                    h.Add(c);
                }
                h.RemoveAt(h.Count - 1);
                return h;
            }
            List<Vector2> lower = Half(p);
            p.Reverse();
            lower.AddRange(Half(p));
            return lower;
        }

        /// <summary>Without corners too close together to be seen.</summary>
        private static List<Vector2> Thin(List<Vector2> edge)
        {
            if (edge.Count < 12) return edge;
            float least = Mathf.Max(edge.Max(p => p.x) - edge.Min(p => p.x), edge.Max(p => p.y) - edge.Min(p => p.y)) * 0.015f;
            var kept = new List<Vector2>();
            foreach (Vector2 p in edge) if (kept.Count == 0 || (p - kept[kept.Count - 1]).magnitude > least) kept.Add(p);
            return kept;
        }
    }
}
