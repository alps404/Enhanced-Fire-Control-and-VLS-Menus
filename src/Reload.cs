using System;
using System.Collections.Generic;
using System.Linq;
using SeaPower;

namespace VlsCellMenu
{
    /// <summary>How long until something is loaded again.</summary>
    internal static class Reload
    {
        /// <summary>Seconds left, 0 when the time is up or not known, below 0 when it is not reloading.</summary>
        public static double Left(WeaponSystem w)
        {
            if (w is WeaponSystemLauncher l)
            {
                double tube = Gear.Next(l);
                if (tube >= 0) return tube;
                if (w._vwp != null && w._vwp._perContainerReload)
                    return l._containers.SelectMany(c => c._cellReloadEnd).Select(e => e - GameTime.missionElapsedTime).Where(s => s > 0).DefaultIfEmpty(-1).Min();
            }
            return !w._isReloading ? -1 : Math.Max(0, w._remainingReloadTime);
        }

        /// <summary>Of this one cell or tube, where the launcher counts for each.</summary>
        public static double Left(WeaponContainer c) { return c._cellReloadEnd.Select(e => e - GameTime.missionElapsedTime).Where(s => s > 0).DefaultIfEmpty(-1).Min(); }

        /// <summary>"Reloading" with the time left. Of several, the one that is ready first.</summary>
        public static string Text(IEnumerable<WeaponSystem> weapons, string word = "Reloading")
        {
            double s = weapons.Select(Left).Where(t => t > 0).DefaultIfEmpty(0).Min();
            return s > 0 ? word + ", " + Clock(s) + " left" : word;
        }

        public static string Text(WeaponSystem w, string word = "Reloading") { return Text(new[] { w }, word); }

        public static string Clock(double seconds)
        {
            int s = (int)Math.Ceiling(seconds);
            return s / 60 + ":" + (s % 60).ToString("00");
        }
    }
}
