using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using SeaPower;
using UnityEngine;

namespace VlsCellMenu
{
    /// <summary>
    /// The pause between two missiles from the VLS of a submarine. The game counts it for each launcher, or not at all where the files give none; once the hatches stand open everything would leave together.
    /// Here one pause holds for the whole boat.
    /// </summary>
    internal static class Pace
    {
        public const double Ballistic = 10, Cruise = 3;      // where the files say nothing; the Euromod gives its other launchers the same
        private static readonly Dictionary<ObjectBase, (double at, double pause)> Last = new Dictionary<ObjectBase, (double at, double pause)>();
        private static readonly Regex Strategic = new Regex(@"slbm|ssbn", RegexOptions.IgnoreCase);

        private static bool Rules(WeaponSystemLauncher l) { return l != null && l._baseObject is Submarine && l._baseObject.IsPlayerObject && Ship.IsVls(l); }

        /// <summary>Seconds after this missile until the next may leave.</summary>
        public static double After(WeaponSystemLauncher l, AmmunitionParameters a)
        {
            if (Settings.MissileDelay > 0) return Settings.MissileDelay;
            double rate = l._vwp._fireRatePerMinute > 0 && l._vwp._fireRatePerMinute != 60 ? 60.0 / l._vwp._fireRatePerMinute : 0;      // 60 is what the game assumes without an entry
            double shared = l._baseObject._sharedLaunchIntervals != null && l._systemName != null && l._baseObject._sharedLaunchIntervals.TryGetValue(l._systemName, out float s) ? s : 0;
            double given = Math.Max(rate, shared);
            return given > 0 ? given : IsBallistic(l, a) ? Ballistic : Cruise;
        }

        internal static bool IsBallistic(WeaponSystemLauncher l, AmmunitionParameters a) { return a != null && a._maxLoftAltUnity > 450f || Strategic.IsMatch(l._systemName ?? ""); }      // 100,000 ft

        public static void Launched(WeaponSystemLauncher l, AmmunitionParameters a)
        {
            if (!Rules(l)) return;
            foreach (ObjectBase dead in Last.Keys.Where(u => u == null || u.IsDestroyed).ToList()) Last.Remove(dead);
            Last[l._baseObject] = (GameTime.missionElapsedTime, After(l, a));
        }

        /// <summary>Seconds this launcher still has to wait for the missile before it; 0: none.</summary>
        public static double Left(WeaponSystemLauncher l)
        {
            if (Last.Count == 0 || !Rules(l) || !Last.TryGetValue(l._baseObject, out var last)) return 0;
            double gone = GameTime.missionElapsedTime - last.at;
            return gone < 0 ? 0 : Math.Max(0, last.pause - gone);
        }
    }
}
