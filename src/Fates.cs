using System.Collections.Generic;
using System.Linq;
using SeaPower;

namespace VlsCellMenu
{
    /// <summary>
    /// What became of the missiles and torpedoes counted as fired: those that ended without hitting their target have missed, whether they were shot down, decoyed or just went astray.
    /// </summary>
    internal static class Fates
    {
        private sealed class Round { public ObjectBase Target; public bool Hit, Over; }

        private static readonly Dictionary<WeaponBase, Round> All = new Dictionary<WeaponBase, Round>();
        // of rounds whose object the game has used again for a new one
        private static readonly Dictionary<ObjectBase, int> Before = new Dictionary<ObjectBase, int>();

        /// <summary>Rounds that will not hit any more. One that follows a decoy counts from the moment it does, and no longer should it find the target again.</summary>
        public static int MissedAt(ObjectBase target)
        {
            if (target == null) return 0;
            Before.TryGetValue(target, out int n);
            foreach (var r in All) if (r.Value.Target == target && !r.Value.Hit && (r.Value.Over || Decoyed(r.Key))) n++;
            return System.Math.Min(n, Fire.FiredAt(target));
        }

        private static bool Decoyed(WeaponBase w)
        {
            if (w == null) return false;
            ObjectBase t = w.CurrentTarget, lure = w._seeker?._lockedOnCountermeasure;
            return t != null && (t._type == ObjectBase.ObjectType.Chaff || t._type == ObjectBase.ObjectType.Noisemaker) || lure != null && !lure.IsDestroyed;
        }

        // ---- told by the patches ----

        public static void Launched(WeaponBase w, ObjectBase target, WeaponSystem from)
        {
            Forget(w);
            if (target == null || from?._baseObject == null || !from._baseObject.IsPlayerObject || !(from is WeaponSystemLauncher l) || Ship.Holding(l) == null) return;
            All[w] = new Round { Target = target };
        }

        /// <summary>A rocket has let go of its torpedo: from here on it is the torpedo that counts.</summary>
        public static void Dropped(WeaponBase rocket, WeaponBase torpedo)
        {
            Forget(torpedo);
            if (rocket == null || !All.TryGetValue(rocket, out Round r)) return;
            All.Remove(rocket);
            All[torpedo] = r;
        }

        /// <param name="what">null: a weapon in the air</param>
        public static void Hit(WeaponBase w, ObjectBase what)
        {
            if (w != null && All.TryGetValue(w, out Round r) && (what == null || what == r.Target)) r.Hit = true;
        }

        public static void Ended(WeaponBase w) { if (All.TryGetValue(w, out Round r)) r.Over = true; }

        private static void Forget(WeaponBase w)
        {
            if (!All.TryGetValue(w, out Round r)) return;
            if (!r.Hit && r.Target != null) Before[r.Target] = (Before.TryGetValue(r.Target, out int n) ? n : 0) + 1;
            All.Remove(w);
        }

        // ---- several times a second ----

        private static float _next;

        public static void Tick()
        {
            float now = UnityEngine.Time.realtimeSinceStartup;
            if (now < _next) return;
            _next = now + 0.25f;
            // shot down: its wreck may fall for a while before the game removes it
            foreach (var r in All) if (!r.Value.Over && (r.Key == null || r.Key.IsDestroyed || r.Key._externalDestructionNotified)) r.Value.Over = true;
            foreach (WeaponBase w in All.Where(r => r.Value.Target == null || r.Value.Target.IsDestroyed).Select(r => r.Key).ToList()) All.Remove(w);
            foreach (ObjectBase t in Before.Keys.Where(t => t == null || t.IsDestroyed).ToList()) Before.Remove(t);
        }
    }
}
