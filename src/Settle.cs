using SeaPower;
using UniRx;
using UnityEngine;
using Depth = SeaPower.AmmunitionParameters.SearchDepth;

namespace VlsCellMenu
{
    /// <summary>Speed and search depth of a type of torpedo, for this ship: the same settings as in the game's own weapon menu.</summary>
    internal static class Settle
    {
        private const float Clear = 0.1360713f;      // the game's distance from the layer and the limits: 30 ft

        // ---- speed ----

        /// <summary>-1: the game chooses.</summary>
        public static int Speed(ObjectBase unit, AmmunitionParameters a)
        {
            return unit._launchSpeedSettings.TryGetValue(a._ammunitionFileName, out ReactiveProperty<int> v) && v.Value >= 0 && v.Value < a._torpedoSpeedSettings.Count ? v.Value : -1;
        }

        public static bool HasSpeeds(AmmunitionParameters a) { return a._type == Ammunition.Type.Torpedo && a._torpedoSpeedSettings != null && a._torpedoSpeedSettings.Count > 1; }

        public static void NextSpeed(ObjectBase unit, AmmunitionParameters a)
        {
            int n = Speed(unit, a) + 1;
            if (n >= a._torpedoSpeedSettings.Count) n = -1;
            if (unit._launchSpeedSettings.TryGetValue(a._ammunitionFileName, out ReactiveProperty<int> v)) v.Value = n;
            else unit._launchSpeedSettings[a._ammunitionFileName] = new ReactiveProperty<int>(n);
        }

        public static string SpeedText(ObjectBase unit, AmmunitionParameters a)
        {
            int n = Speed(unit, a);
            if (n < 0) return "Speed: auto";
            Vector2 s = a._torpedoSpeedSettings[n];
            return s.x.ToString("0") + " kn, " + Ui.Nm(s.y);
        }

        // ---- depth ----

        /// <summary>Not for torpedoes that run straight or follow a wake: those stay just below the surface.</summary>
        public static bool HasDepth(AmmunitionParameters a)
        {
            return a._type == Ammunition.Type.Torpedo && a._guidanceType != AmmunitionParameters.GuidanceType.None && a._guidanceType != AmmunitionParameters.GuidanceType.WakeHoming;
        }

        public static Depth SearchDepth(ObjectBase unit, string ammo) { return unit._searchDepthSettings.TryGetValue(ammo, out ReactiveProperty<Depth> v) ? v.Value : Depth.None; }

        public static bool HasLayer(ObjectBase unit) { return Singleton<SeaPower.Environment>.InstanceExists() && Singleton<SeaPower.Environment>.Instance.getLayerHeight(unit.Position.Value) < 0f; }

        public static Depth After(Depth now, bool layer)
        {
            do now = now == Depth.Deep ? Depth.None : now + 1; while (!layer && (now == Depth.AboveLayer || now == Depth.BelowLayer));
            return now;
        }

        public static void NextDepth(ObjectBase unit, string ammo)
        {
            Depth next = After(SearchDepth(unit, ammo), HasLayer(unit));
            if (unit._searchDepthSettings.TryGetValue(ammo, out ReactiveProperty<Depth> v)) v.Value = next;
            else unit._searchDepthSettings[ammo] = new ReactiveProperty<Depth>(next);
        }

        public static string DepthText(ObjectBase unit, string ammo)
        {
            switch (SearchDepth(unit, ammo))
            {
                case Depth.Shallow: return "Shallow";
                case Depth.AboveLayer: return "Above layer";
                case Depth.BelowLayer: return "Below layer";
                case Depth.Deep: return "Deep";
                default: return "Depth: auto";
            }
        }

        /// <summary>The height to run at, below zero; null: leave it to the game.</summary>
        /// <param name="layer">0 or more: there is none here</param>
        /// <param name="least">a depth above which the waves are</param>
        /// <param name="floor">the sea bed</param>
        public static float? HeightFor(Depth setting, float layer, float min, float max, float least, float floor)
        {
            float y;
            switch (setting)
            {
                case Depth.Shallow: y = -(min + Clear); break;
                case Depth.AboveLayer: if (layer >= 0) return null; y = layer + Clear; break;
                case Depth.BelowLayer: if (layer >= 0) return null; y = layer - Clear; break;
                case Depth.Deep: y = -(max - Clear); break;
                default: return null;
            }
            y = Mathf.Max(y, -max * 0.9f);
            y = Mathf.Max(y, floor + 0.2267855f);
            return Mathf.Min(y, least);
        }

        /// <summary>The game heeds the search depth only for torpedoes sent down a bearing. With a submerged target it chooses by itself; here the player's choice comes first.</summary>
        public static void Launched(Torpedo t)
        {
            ObjectBase unit = t._launchPlatform, target = t.CurrentIntendedTargetObject;
            if (t._isSubmunition || target == null || unit == null || !unit.IsPlayerObject || !(unit is Vessel || unit is Submarine) || target.isWeapon() || !target.isSubmerged() || !HasDepth(t._ap)) return;
            float? y = HeightFor(SearchDepth(unit, t._ap._ammunitionFileName), Singleton<SeaPower.Environment>.Instance.getLayerHeight(t._geoPosition), t._ap._minDepthUnity, t._ap._maxDepthUnity, t.GetMinRunDepth(), TerrainUtils.GetHeightAt(t._geoPosition));
            if (y == null) return;
            if (t.CanControlDepthOverWire) t.OrderWireDepth(-y.Value * 220.47266f);      // otherwise it takes the target's depth at the end of the wire run
            t._heightToMaintain = y.Value;
            t.setSearchDepth(y.Value);
        }
    }
}
