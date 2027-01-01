using System.Collections.Generic;
using System.Linq;
using SeaPower;
using UniRx;
using UnityEngine;
using Depth = SeaPower.AmmunitionParameters.SearchDepth;
using LaunchSeeker = SeaPower.AmmunitionParameters.LaunchSeekerMode;
using Seeker = SeaPower.AmmunitionParameters.GuidanceType;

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

        // ---- seeker ----

        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<ObjectBase, Dictionary<string, Seeker>> Fitted = new System.Runtime.CompilerServices.ConditionalWeakTable<ObjectBase, Dictionary<string, Seeker>>();

        /// <summary>The ways this torpedo can home. One with both kinds of sonar can use either alone; some have a wake homer against ships too.</summary>
        public static List<Seeker> Seekers(AmmunitionParameters a)
        {
            var list = new List<Seeker>();
            if (a._type != Ammunition.Type.Torpedo) return list;
            var has = new List<Seeker> { a._guidanceType };
            if (a._hasVesselAttackGuidance) has.Add(a._vesselAttackGuidanceType);
            bool both = has.Contains(Seeker.ActivePassiveSonarHoming) || has.Contains(Seeker.ActiveSonarHoming) && has.Contains(Seeker.PassiveSonarHoming);
            if (both || has.Contains(Seeker.PassiveSonarHoming)) list.Add(Seeker.PassiveSonarHoming);
            if (both || has.Contains(Seeker.ActiveSonarHoming)) list.Add(Seeker.ActiveSonarHoming);
            if (has.Contains(Seeker.ActivePassiveSonarHoming)) list.Add(Seeker.ActivePassiveSonarHoming);
            if (has.Contains(Seeker.WakeHoming)) list.Add(Seeker.WakeHoming);
            return list;
        }

        /// <summary>None: the game chooses, by what the target is.</summary>
        public static Seeker SeekerOf(ObjectBase unit, AmmunitionParameters a)
        {
            LaunchSeeker own = unit._launchSeekerModeSettings.TryGetValue(a._ammunitionFileName, out ReactiveProperty<LaunchSeeker> v) ? v.Value : LaunchSeeker.Auto;
            if (own == LaunchSeeker.Primary) return a.PrimaryLaunchGuidanceType;
            if (own == LaunchSeeker.Secondary) return a._vesselAttackGuidanceType;
            return Fitted.TryGetValue(unit, out var mine) && mine.TryGetValue(a._ammunitionFileName, out Seeker s) ? s : Seeker.None;
        }

        public static void NextSeeker(ObjectBase unit, AmmunitionParameters a)
        {
            List<Seeker> all = Seekers(a);
            int i = all.IndexOf(SeekerOf(unit, a)) + 1;
            Set(unit, a, i < all.Count ? all[i] : Seeker.None);
        }

        /// <summary>The game's own setting where it knows the choice, so that its menu shows the same; the others are kept here.</summary>
        internal static void Set(ObjectBase unit, AmmunitionParameters a, Seeker s)
        {
            string ammo = a._ammunitionFileName;
            LaunchSeeker own = s == Seeker.None ? LaunchSeeker.Auto : a._hasVesselAttackGuidance && s == a._vesselAttackGuidanceType && s != a.PrimaryLaunchGuidanceType ? LaunchSeeker.Secondary : s == a.PrimaryLaunchGuidanceType ? LaunchSeeker.Primary : LaunchSeeker.Auto;
            if (unit._launchSeekerModeSettings.TryGetValue(ammo, out ReactiveProperty<LaunchSeeker> v)) v.Value = own;
            else unit._launchSeekerModeSettings[ammo] = new ReactiveProperty<LaunchSeeker>(own);
            Dictionary<string, Seeker> mine = Fitted.GetOrCreateValue(unit);
            if (own == LaunchSeeker.Auto && s != Seeker.None) mine[ammo] = s; else mine.Remove(ammo);
        }

        public static string SeekerName(Seeker s)
        {
            switch (s)
            {
                case Seeker.PassiveSonarHoming: return "Passive";
                case Seeker.ActiveSonarHoming: return "Active";
                case Seeker.ActivePassiveSonarHoming: return "Active/Passive";
                case Seeker.WakeHoming: return "Wake homing";
                case Seeker.None: return "auto";
                default: return s.ToString();
            }
        }

        public static string SeekerText(ObjectBase unit, AmmunitionParameters a)
        {
            List<Seeker> all = Seekers(a);
            return "Seeker: " + (all.Count == 1 ? SeekerName(all[0]) : SeekerName(SeekerOf(unit, a)));
        }

        /// <summary>The button for it, or null: nothing to home with. With one kind of seeker it only says which.</summary>
        public static Button2 SeekerButton(ObjectBase unit, AmmunitionParameters a, string who, System.Action changed)
        {
            List<Seeker> all = a == null ? new List<Seeker>() : Seekers(a);
            if (all.Count == 0) return null;
            var b = new Button2("", () => { if (all.Count > 1) NextSeeker(unit, a); changed(); });
            Ui.Tip(b.Box, all.Count == 1 ? "This torpedo has one kind of seeker" : "How it homes: " + string.Join(", ", all.Select(SeekerName)) + ". Click for the next.\nAuto: the game chooses by the target. Applies to every torpedo of this type " + who + " fires from now on"
                + (all.Contains(Seeker.PassiveSonarHoming) ? "\nPassive: listens, and gives no warning. Quiet or stopped targets are hard to hear" : "") + (all.Contains(Seeker.ActiveSonarHoming) ? "\nActive: pings. Finds quiet targets, and the target hears it" : "") + (all.Contains(Seeker.WakeHoming) ? "\nWake homing: follows the wake of a ship. Not for submerged targets" : ""));
            return b;
        }

        public static void Show(Button2 b, ObjectBase unit, AmmunitionParameters a) { if (b != null) b.Set(SeekerText(unit, a), Seekers(a).Count > 1, Seekers(a).Count > 1 && SeekerOf(unit, a) != Seeker.None); }

        /// <summary>At launch, after the game has fitted its seeker: the one chosen here, where the game has no such setting.</summary>
        public static void Fit(Torpedo t)
        {
            ObjectBase unit = t._launchPlatform;
            if (unit == null || t._ap == null || t._seeker == null || !unit.IsPlayerObject) return;
            if (!Fitted.TryGetValue(unit, out var mine) || !mine.TryGetValue(t._ap._ammunitionFileName, out Seeker want)) return;
            if (SeekerOf(unit, t._ap) != want || t._seeker._guidanceType == want) return;
            Swap(t, want);
        }

        /// <summary>Another seeker into a torpedo.</summary>
        internal static void Swap(Torpedo t, Seeker want)
        {
            ObjectBase unit = t._launchPlatform;
            Ammunition.SeekerMode mode = t._seeker._mode;      // which targets it takes stays as the game has set it
            t._seeker.destroy();
            t.initSeeker(want);
            t._seeker.init(unit, t, t._ap);
            t._seeker._mode = mode;
            t._seeker.MarkLaunch(unit);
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
