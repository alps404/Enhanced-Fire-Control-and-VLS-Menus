using System.Collections.Generic;
using System.Linq;
using SeaPower;
using UnityEngine;

namespace VlsCellMenu
{
    /// <summary>Something in the air coming towards the ship or another of its side, as its side sees it.</summary>
    internal sealed class Threat
    {
        public Vehicle Track;
        public ObjectBase Unit;
        public float Range, Seconds;     // range from this ship, in scene units; time until it reaches the one it is coming towards, at its present speed
        public int Bearing;
        public bool Hostile, Friendly;
        public ObjectBase Towards;       // null: this ship
    }

    internal static class Inbound
    {
        public static List<Threat> For(ObjectBase ship)
        {
            var list = new List<Threat>();
            Taskforce own = ship._taskforce;
            var tracks = own?.PlottingTable?.LocalVehicles;
            if (tracks == null) return list;
            List<ObjectBase> others = own._taskforceVessels.Concat(own._taskforceLandUnits).Where(o => o != null && o != ship && !o.IsDestroyed).ToList();
            foreach (Vehicle v in tracks.Values)
            {
                ObjectBase o = v?.BaseObject;
                if (o == null || o.IsDestroyed || !v.IsVisible()) continue;
                RelationsState side = o._taskforce == own ? RelationsState.Friendly : v.CurrentRelationship();
                if (side == RelationsState.Friendly)
                {
                    // one of ours matters only when it has locked onto one of ours
                    ObjectBase victim = LockedOn(o, ship, others);
                    if (victim == null) continue;
                    Threat f = Heading(ship.transform.position, victim.transform.position, v.Position.Value.ToUnity(), v.UnityVelocityVector);
                    f.Towards = victim == ship ? null : victim;
                    f.Track = v;
                    f.Unit = o;
                    f.Friendly = true;
                    list.Add(f);
                    continue;
                }
                if (side == RelationsState.Neutral || !InTheAir(o)) continue;
                Vector3 at = v.Position.Value.ToUnity();
                Threat t = Nearest(ship.transform.position, others.Select(u => u.transform.position).ToList(), at, v.UnityVelocityVector, out int which);
                if (t == null) continue;
                if (which >= 0) t.Towards = others[which];
                t.Track = v;
                t.Unit = o;
                t.Hostile = side == RelationsState.Hostile;
                list.Add(t);
            }
            return list.OrderBy(t => t.Seconds).ToList();
        }

        /// <summary>Only what is coming at this ship itself.</summary>
        public static List<Threat> AtShip(ObjectBase ship)
        {
            return For(ship).Where(t => t.Towards == null && (t.Friendly || Closing(ship.transform.position, t.Track.Position.Value.ToUnity(), t.Track.UnityVelocityVector) != null)).ToList();
        }

        /// <summary>Torpedoes the ship knows of and takes for a danger to itself.</summary>
        public static List<Threat> Torpedoes(ObjectBase ship)
        {
            var list = new List<Threat>();
            if (ship._threats == null) return list;
            foreach (ObjectBase o in ship._threats)
            {
                Vehicle v = o is Torpedo && !o.IsDestroyed ? o.GetMapVehicle(ship._taskforce) : null;
                if (v == null) continue;
                Threat t = Heading(ship.transform.position, ship.transform.position, v.Position.Value.ToUnity(), v.UnityVelocityVector);
                t.Track = v;
                t.Unit = o;
                t.Friendly = o._taskforce == ship._taskforce;
                t.Hostile = !t.Friendly && v.CurrentRelationship() == RelationsState.Hostile;
                list.Add(t);
            }
            return list.OrderBy(t => t.Seconds).ToList();
        }

        /// <summary>Ships, submarines and land targets the side has a track of, hostile or not yet identified, nearest first. They have no time of arrival.</summary>
        public static List<Threat> Contacts(ObjectBase ship)
        {
            var list = new List<Threat>();
            var tracks = ship._taskforce?.PlottingTable?.LocalVehicles;
            if (tracks == null) return list;
            foreach (Vehicle v in tracks.Values)
            {
                ObjectBase o = v?.BaseObject;
                if (o == null || o.IsDestroyed || o._taskforce == ship._taskforce || !(o is Vessel || o is Submarine || o is LandUnit) || !v.IsVisible()) continue;
                RelationsState side = v.CurrentRelationship();
                if (side == RelationsState.Friendly || side == RelationsState.Neutral) continue;
                Vector3 d = v.Position.Value.ToUnity() - ship.transform.position;
                d.y = 0;
                list.Add(new Threat { Track = v, Unit = o, Hostile = side == RelationsState.Hostile, Range = d.magnitude, Bearing = Bearing(d), Seconds = -1 });
            }
            return list.OrderBy(t => t.Range).Take(60).ToList();
        }

        /// <summary>For a submarine: the torpedoes coming at it, soonest first, and then its contacts.</summary>
        public static List<Threat> TorpedoesAndContacts(ObjectBase ship) { return Torpedoes(ship).Concat(Contacts(ship)).ToList(); }

        /// <summary>The ship, or other unit of its side, that this missile is homing on now; null for none.</summary>
        public static ObjectBase LockedOn(ObjectBase o, ObjectBase ship, IList<ObjectBase> others)
        {
            ObjectBase t = o is Missile m ? m.CurrentTarget : null;
            return t != null && (t == ship || others.Contains(t)) ? t : null;
        }

        /// <summary>For a missile known to be after this victim: listed on any course, as it may still be climbing or turning.</summary>
        public static Threat Heading(Vector3 ship, Vector3 victim, Vector3 at, Vector3 velocity)
        {
            Vector3 d = at - ship, left = at - victim;
            d.y = left.y = 0;
            Threat t = Closing(victim, at, velocity) ?? new Threat { Seconds = left.magnitude / Mathf.Max(velocity.magnitude, 0.01f) };
            t.Range = d.magnitude;
            t.Bearing = Bearing(d);
            return t;
        }

        /// <summary>Aircraft, helicopters, missiles and guided bombs; not missiles meant for something in the air, which no ship can engage.</summary>
        private static bool InTheAir(ObjectBase o) { return o is Missile m ? !m._isTargetAirborne : o.isAirTarget(); }

        /// <summary>This ship first; when it is not coming here, the one of the others it reaches soonest (which: its place in the list, else -1).</summary>
        public static Threat Nearest(Vector3 ship, IList<Vector3> others, Vector3 at, Vector3 velocity, out int which)
        {
            which = -1;
            Threat best = Closing(ship, at, velocity);
            if (best != null) return best;
            for (int i = 0; i < others.Count; i++)
            {
                Threat t = Closing(others[i], at, velocity);
                if (t == null || best != null && t.Seconds >= best.Seconds) continue;
                best = t;
                which = i;
            }
            if (best == null) return null;
            Vector3 d = at - ship;
            best.Range = Mathf.Sqrt(d.x * d.x + d.z * d.z);
            best.Bearing = Bearing(d);
            return best;
        }

        private static int Bearing(Vector3 d) { return ((int)Mathf.Round(Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg) + 360) % 360; }

        /// <summary>Null unless it is coming closer on a course within 60 degrees of the ship.</summary>
        public static Threat Closing(Vector3 ship, Vector3 at, Vector3 velocity)
        {
            float x = ship.x - at.x, z = ship.z - at.z, range = Mathf.Sqrt(x * x + z * z), speed = Mathf.Sqrt(velocity.x * velocity.x + velocity.z * velocity.z);
            if (range < 0.001f || speed < 0.0001f) return null;
            float closing = (velocity.x * x + velocity.z * z) / range;
            if (closing < speed * 0.5f) return null;
            return new Threat { Range = range, Seconds = range / closing, Bearing = Bearing(new Vector3(-x, 0, -z)) };
        }
    }
}
