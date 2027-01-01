using System.Linq;
using System.Text.RegularExpressions;
using SeaPower;

namespace VlsCellMenu
{
    /// <summary>The bore of torpedo tubes, for boats that have more than one: 533 and 650 mm on many Russian ones, 400 mm on others. The files name it in the launcher; a weapon has that of the tubes its magazine feeds.</summary>
    internal static class Calibre
    {
        private static readonly Regex Bore = new Regex(@"(?<!\d)([3-6]\d\d)[ _-]*mm", RegexOptions.IgnoreCase), Wide = new Regex(@"(^|_)65-?7\d|650[ _-]*mm", RegexOptions.IgnoreCase), Usual = new Regex(@"(^|_)53-?[3-6]\d|(^|_)(set-?65|uset-?80|test-?71|fizik|ugst)|533[ _-]*mm", RegexOptions.IgnoreCase);

        /// <summary>In millimetres; 0: the files do not tell.</summary>
        public static int Of(WeaponSystemLauncher l)
        {
            int n = From(l._systemName);
            return n > 0 ? n : From(l.DisplayName?.Value);
        }

        internal static int From(string name)
        {
            Match m = name == null ? null : Bore.Match(name);
            return m != null && m.Success ? int.Parse(m.Groups[1].Value) : 0;
        }

        /// <summary>Does this weapon go into this tube? The tube must be fed from a magazine that has it, and where a magazine feeds tubes of both kinds a weapon known to be of the other one is refused.</summary>
        public static bool Fits(WeaponSystemLauncher l, string ammo)
        {
            WeaponMagazineSystem m = l._vwp?._associatedMagazine;
            if (m == null || m.getAmmunitionByName(ammo) == null) return false;
            int tube = Of(l), weapon = OfWeapon(ammo);
            return tube == 0 || weapon == 0 || tube == weapon || !(tube == 533 && weapon == 650 || tube == 650 && weapon == 533);
        }

        /// <summary>Only for those whose name tells; 0 for the others.</summary>
        internal static int OfWeapon(string ammo) { return ammo == null ? 0 : Wide.IsMatch(ammo) ? 650 : Usual.IsMatch(ammo) ? 533 : 0; }
    }
}
