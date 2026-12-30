using System;
using Noesis;
using SeaPower;

namespace VlsCellMenu
{
    /// <summary>Words for targets and weapons.</summary>
    internal static class Describe
    {
        public static string Ammo(ObjectBase unit, string ammo)
        {
            Ammunition a = unit.getAmmunitionByName(ammo);
            return a?._ap == null ? ammo : a._ap._displayedName;
        }

        public static void Range(ObjectBase unit, string ammo, Aim target, out string text, out Brush color)
        {
            text = ""; color = Ui.Dim;
            Ammunition a = unit.getAmmunitionByName(ammo);
            if (a?._ap == null) return;
            float d = Distance(unit, target);
            var reach = unit.GetMaxEngagementRanges(target.Unit, a, requireOpenSensorChannel: false, bearingFirePos: target.IsPoint ? target.World(unit) : (UnityEngine.Vector3?)null);
            color = Ui.Amber;
            if (d < a._ap._launchRangesInUnity.x) text = "too close";
            else if (d > reach.KinematicRange) text = "out of range (" + Ui.Nm(reach.KinematicRange) + ")";
            else if (d > reach.SensorRange) text = "beyond fire control (" + Ui.Nm(reach.SensorRange) + ")";
            else { text = "in range"; color = Ui.Green; }
        }

        /// <summary>The question every weapon asks.</summary>
        public static string FireAt(ObjectBase unit, ObjectBase target) { return "Fire at " + Track(unit, new Aim(target)) + "?"; }

        public static float Distance(ObjectBase unit, Aim target) { return target.From(unit).magnitude; }

        /// <summary>Only what the player's side knows: the name appears once the track is identified.</summary>
        public static string Track(ObjectBase unit, Aim target)
        {
            if (target.IsPoint)
            {
                UnityEngine.Vector3 d = target.From(unit);
                int bearing = ((int)Math.Round(Math.Atan2(d.x, d.z) * 180 / Math.PI) + 360) % 360;
                return "Map position  bearing " + bearing.ToString("000") + "°  " + Ui.Nm(d.magnitude);
            }
            Vehicle v = target.Unit.GetMapVehicle(unit._taskforce);
            if (target.Unit._taskforce == unit._taskforce || v != null && v.CurrentRelationship() == RelationsState.Friendly)
                return "FRIENDLY  " + target.Unit.DisplayNameShort + "  " + Ui.Nm(Distance(unit, target));
            if (v == null) return "Track lost";
            return "Track " + v.Id + (v.Identified.Value ? "  " + target.Unit.DisplayNameShort : "  unidentified") + "  " + Ui.Nm(Distance(unit, target));
        }
    }
}
