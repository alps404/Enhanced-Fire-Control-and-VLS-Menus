using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using UnityEngine;

namespace VlsCellMenu
{
    /// <summary>A submarine from above: the hull with its planes, and the sail. Taken from the boat's own model; where that cannot be read, a plain submarine.</summary>
    internal sealed class Silhouette
    {
        /// <summary>How much of the drawing's height the hull itself takes; the planes get the rest.</summary>
        private const float Body = 0.7f;

        public float Stern, Bow;
        /// <summary>Half the width of the hull amidships, without planes.</summary>
        public float Half;
        /// <summary>From the model, not assumed.</summary>
        public bool Real;
        /// <summary>Half the width at places along the boat, from the stern.</summary>
        public readonly List<Vector2> Edge = new List<Vector2>();
        public readonly List<Vector2> Sail = new List<Vector2>();

        /// <summary>What half the height of the drawing stands for.</summary>
        public float HalfBeam { get { return Half / Body; } }

        // ---- from the model ----

        public static Silhouette Of(Component unit, float length)
        {
            var parts = new List<(Vector3[] at, int[] corners)>();
            void Add(Transform from, Mesh m)
            {
                if (m == null || !m.isReadable) return;
                Vector3 e = m.bounds.extents;
                if (Mathf.Max(from.TransformVector(new Vector3(e.x, 0, 0)).magnitude, from.TransformVector(new Vector3(0, e.y, 0)).magnitude, from.TransformVector(new Vector3(0, 0, e.z)).magnitude) < length * 0.005f) return;
                Vector3[] at = m.vertices;
                for (int i = 0; i < at.Length; i++) at[i] = unit.transform.InverseTransformPoint(from.TransformPoint(at[i]));
                parts.Add((at, m.triangles));
            }
            foreach (MeshFilter f in unit.GetComponentsInChildren<MeshFilter>(false)) Add(f.transform, f.sharedMesh);
            Silhouette s = From(parts, length);
            if (s != null) return s;
            parts.Clear();
            foreach (MeshCollider c in unit.GetComponentsInChildren<MeshCollider>(false)) Add(c.transform, c.sharedMesh);
            return From(parts, length);
        }

        /// <param name="parts">corners in the boat's frame: x starboard, y up, z towards the bow</param>
        /// <param name="length">of the boat, by its files</param>
        internal static Silhouette From(List<(Vector3[] at, int[] corners)> parts, float length)
        {
            // the hull is the longest part that is not longer than the boat; masts, arrays and the like must not stretch it
            var ends = parts.Where(p => p.at.Length > 2).Select(p => (p, lo: p.at.Min(v => v.z), hi: p.at.Max(v => v.z))).Where(p => p.hi - p.lo < length * 1.25f).ToList();
            if (ends.Count == 0) return null;
            var hull = ends.OrderByDescending(p => p.hi - p.lo).First();
            float stern = hull.lo, bow = hull.hi, spare = (bow - stern) * 0.12f;
            foreach (var p in ends)
            {
                if (p.lo > hull.lo - spare) stern = Mathf.Min(stern, p.lo);
                if (p.hi < hull.hi + spare) bow = Mathf.Max(bow, p.hi);
            }
            if (bow - stern < length * 0.75f) return null;

            // closer together at the ends, where the outline bends
            const int n = 180;
            var z = new float[n];
            for (int i = 0; i < n; i++) z[i] = stern + (bow - stern) * (1 - (float)Math.Cos(Math.PI * (i + 0.5) / n)) / 2;
            var wide = new float[n];
            var top = new float[n];
            for (int i = 0; i < n; i++) top[i] = float.MinValue;
            Cut(ends.Select(p => p.p), z, (i, a) => { wide[i] = Mathf.Max(wide[i], Mathf.Abs(a.x)); top[i] = Mathf.Max(top[i], a.y); });
            if (wide.Count(w => w > 0) < n * 0.9f) return null;

            var mid = Enumerable.Range(n / 4, n / 2).ToList();
            var s = new Silhouette { Stern = stern, Bow = bow, Real = true, Half = Middle(mid.Select(i => wide[i])) };
            if (s.Half < (bow - stern) * 0.02f || s.Half > (bow - stern) * 0.2f) return null;
            for (int i = 0; i < n; i++) s.Edge.Add(new Vector2(z[i], Mathf.Min(wide[i], s.Half * 3)));

            // the sail: what stands well above the deck, other than the rudder
            float deck = Middle(mid.Select(i => top[i])) + s.Half * 0.35f;
            var sail = new float[n];
            Cut(ends.Select(p => p.p), z, (i, a) => sail[i] = Mathf.Max(sail[i], Mathf.Abs(a.x)), deck);
            int from = -1, best = -1, until = -1;
            for (int i = 0; i <= n; i++)
            {
                bool on = i < n && sail[i] > s.Half * 0.04f && z[i] > stern + (bow - stern) * 0.2f && z[i] < bow - (bow - stern) * 0.06f;
                if (on && from < 0) from = i;
                if (on || from < 0) continue;
                if (best < 0 || z[i - 1] - z[from] > z[until] - z[best]) { best = from; until = i - 1; }
                from = -1;
            }
            if (best >= 0 && z[until] - z[best] > (bow - stern) * 0.02f) for (int i = best; i <= until; i++) s.Sail.Add(new Vector2(z[i], Mathf.Min(sail[i], s.Half * 2)));
            return s;
        }

        /// <summary>Where the edges of the model cross each place along the boat.</summary>
        private static void Cut(IEnumerable<(Vector3[] at, int[] corners)> parts, float[] z, Action<int, Vector3> cross, float above = float.MinValue)
        {
            foreach (var (at, corners) in parts)
                for (int t = 0; t + 2 < corners.Length; t += 3)
                    for (int k = 0; k < 3; k++)
                    {
                        Vector3 a = at[corners[t + k]], b = at[corners[t + (k + 1) % 3]];
                        if (a.z > b.z) { Vector3 c = a; a = b; b = c; }
                        if (a.z == b.z || a.y < above && b.y < above) continue;
                        int i = Array.BinarySearch(z, a.z);
                        for (i = i < 0 ? ~i : i; i < z.Length && z[i] <= b.z; i++)
                        {
                            Vector3 p = a + (b - a) * ((z[i] - a.z) / (b.z - a.z));
                            if (p.y >= above) cross(i, p);
                        }
                    }
        }

        private static float Middle(IEnumerable<float> of) { List<float> v = of.OrderBy(x => x).ToList(); return v[v.Count / 2]; }

        // ---- without it ----

        /// <param name="taken">places along the boat that have hatches; the sail stands clear of them</param>
        public static Silhouette Plain(float stern, float bow, float half, IEnumerable<float> taken)
        {
            var s = new Silhouette { Stern = stern, Bow = bow, Half = half };
            float length = bow - stern;
            for (int i = 0; i <= 120; i++)
            {
                float u = (1 - (float)Math.Cos(Math.PI * i / 120)) / 2, w = 1;
                if (u > 0.9f) w = (float)Math.Sqrt(Math.Max(0, 1 - Math.Pow((u - 0.9f) / 0.1f, 2)));
                else if (u < 0.3f) w = 0.1f + 0.9f * (float)Math.Sin(Math.PI / 2 * u / 0.3f);
                if (u > 0.06f && u < 0.1f) w = 1.25f;      // stern planes
                s.Edge.Add(new Vector2(stern + length * u, half * w));
            }
            List<float> full = taken.Select(y => (y - stern) / length).ToList();
            float at = Enumerable.Range(0, 51).Select(i => 0.3f + i * 0.01f).OrderBy(c => full.Any(y => Math.Abs(y - c) < 0.07f) ? 1 : 0).ThenBy(c => Math.Abs(c - 0.68f)).First();
            for (int i = 0; i <= 24; i++)
            {
                float u = i / 24f;
                s.Sail.Add(new Vector2(stern + length * (at - 0.05f + 0.1f * u), half * 0.3f * (float)Math.Sqrt(Math.Max(0, u < 0.6f ? u / 0.6f : 1 - Math.Pow((u - 0.6f) / 0.4f, 2)))));
            }
            return s;
        }

        // ---- drawing ----

        /// <summary>The outlines for a drawing of this size, bow to the right.</summary>
        public string HullPath(Hull hull, float w, float h) { return Path(Edge, hull, w, h); }
        public string SailPath(Hull hull, float w, float h) { return Sail.Count < 3 ? null : Path(Sail, hull, w, h); }

        private string Path(List<Vector2> edge, Hull hull, float w, float h)
        {
            float scale = h * 0.47f / hull.HalfBeam, most = Edge.Max(p => p.y), side = Half * scale;
            // planes reach further out than there is room: drawn shorter
            float beyond = most > Half ? Mathf.Min(scale, (h * 0.485f - side) / (most - Half)) : scale;
            string P(Vector2 p, int sign)
            {
                float y = p.y <= Half ? p.y * scale : side + (p.y - Half) * beyond;
                return F(3 + hull.Along(p.x) * (w - 6)) + "," + F(h / 2 + sign * y);
            }
            var s = new StringBuilder("M");
            s.Append(string.Join(" L", edge.Select(p => P(p, -1)).Concat(Enumerable.Reverse(edge).Select(p => P(p, 1)))));
            return s.Append(" Z").ToString();
        }

        private static string F(float v) { return v.ToString("0.##", CultureInfo.InvariantCulture); }
    }
}
