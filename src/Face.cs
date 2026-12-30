using System;
using System.Collections.Generic;
using System.Linq;
using SeaPower;
using UnityEngine;

namespace VlsCellMenu
{
    /// <summary>A launcher seen from the front: a place for every round, where the model has it.</summary>
    internal static class Face
    {
        /// <summary>The places of one container: x to the right, y up.</summary>
        public static List<Vector2> PlacesIn(WeaponSystemLauncher l, WeaponContainer c, int rounds)
        {
            GameObject frame = l._vwp._containerBaseObject != null ? l._vwp._containerBaseObject : l._vwp._mountObject;
            Vector3 at = Vector3.zero;
            if (c._gunObject != null && frame != null && c._gunObject != frame) at = Quaternion.Inverse(frame.transform.rotation) * (c._gunObject.transform.position - frame.transform.position);
            var list = new List<Vector2>();
            for (int i = 0; i < rounds; i++)
            {
                Vector3 a = c._attachmentPositions != null && c._attachmentPositions.Count == rounds && rounds > 1 ? c._attachmentPositions[i] : Vector3.zero;
                list.Add(new Vector2(at.x + a.x, at.y + a.y));
            }
            return list;
        }

        /// <summary>Room for this many rounds in one container.</summary>
        public static int Room(WeaponContainer c) { return Math.Max(1, Math.Max(c._attachmentPositions?.Count ?? 1, c._weapons.Count)); }

        /// <summary>Centres and one size for all, to fill w by h without overlap. Places the model has on top of each other are laid out in rows instead.</summary>
        public static List<Vector2> Fit(List<Vector2> places, float w, float h, float largest, out float size)
        {
            int n = places.Count;
            size = 0;
            if (n == 0) return places;
            if (n > 1)
            {
                float near = float.MaxValue;
                for (int i = 0; i < n; i++)
                    for (int j = 0; j < i; j++) near = Mathf.Min(near, Mathf.Max(Mathf.Abs(places[i].x - places[j].x), Mathf.Abs(places[i].y - places[j].y)));
                float x0 = places.Min(p => p.x), x1 = places.Max(p => p.x), y0 = places.Min(p => p.y), y1 = places.Max(p => p.y);
                if (near > 0.0004f)
                {
                    float scale = Mathf.Min(w / (x1 - x0 + near), h / (y1 - y0 + near));
                    if (near * scale > largest) scale = largest / near;
                    size = near * scale;
                    if (size >= 7)
                        return places.Select(p => new Vector2(w / 2 + (p.x - (x0 + x1) / 2) * scale, h / 2 - (p.y - (y0 + y1) / 2) * scale)).ToList();
                }
            }
            // rows, as square as the room allows
            int best = 1;
            for (int cols = 1; cols <= n; cols++)
            {
                float s = Mathf.Min(largest, Mathf.Min(w / cols, h / ((n + cols - 1) / cols)));
                if (s > size + 0.01f || cols == 1) { size = s; best = cols; }
            }
            var grid = new List<Vector2>();
            int rows = (n + best - 1) / best;
            for (int i = 0; i < n; i++) grid.Add(new Vector2(w / 2 + (i % best - (best - 1) / 2f) * size, h / 2 + (i / best - (rows - 1) / 2f) * size));
            return grid;
        }
    }
}
