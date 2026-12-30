using SeaPower;
using UnityEngine;

namespace VlsCellMenu
{
    /// <summary>What an order is aimed at: a track, or a position on the map.</summary>
    internal sealed class Aim
    {
        public readonly ObjectBase Unit;      // null: a position
        public readonly GeoPosition Point;
        public readonly bool IsPoint;

        public Aim(ObjectBase unit) { Unit = unit; }
        public Aim(GeoPosition point) { Point = point; IsPoint = true; }

        public bool Gone { get { return !IsPoint && (Unit == null || Unit.IsDestroyed); } }

        /// <summary>Where the ship believes it is, in the scene.</summary>
        public Vector3 World(ObjectBase ship)
        {
            if (IsPoint) return Point.ToUnity();
            Vehicle v = Unit.GetMapVehicle(ship._taskforce);
            return v != null ? v.Position.Value.ToUnity() : Unit.transform.position;
        }

        public Vector3 From(ObjectBase ship)
        {
            Vector3 d = World(ship) - ship.transform.position;
            d.y = 0;
            return d;
        }
    }
}
