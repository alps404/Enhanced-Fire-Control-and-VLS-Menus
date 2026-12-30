using System;
using BepInEx.Configuration;

namespace VlsCellMenu
{
    internal enum Style { Standard, Console }

    /// <summary>Sizes the player can change. Scale and Cells are in percent.</summary>
    internal enum Size { Scale, Cells, Side, Ship, Ammo, Queue }

    internal static class Settings
    {
        private static ConfigEntry<Style> _style;
        private static ConfigEntry<bool> _sounds;
        private static ConfigFile _file;
        private static readonly ConfigEntry<float>[] Sizes = new ConfigEntry<float>[6];

        // usual, least, most; 0 as the usual size: as large as its contents ask for
        private static readonly (float usual, float min, float max)[] Limits = { (100, 60, 200), (100, 50, 300), (292, 200, 700), (0, 60, 700), (0, 34, 700), (0, 34, 700) };

        /// <summary>Goes up with every change of style; panels built before are built anew.</summary>
        public static int Version { get; private set; }

        public static void Load(ConfigFile file)
        {
            _style = file.Bind("Panel", "Style", Style.Standard, "Standard: like the other menus. Console: a fire control console.");
            _file = file;
            _sounds = file.Bind("Panel", "Sounds", true, "Clicks when selecting, pressing a button or turning the switch.");
            foreach (Size s in Enum.GetValues(typeof(Size))) Sizes[(int)s] = file.Bind("Sizes", s.ToString(), 0f, "Set by dragging the bars in the panel, or with its size buttons. 0: the usual size.");
        }

        /// <summary>0 only for the parts whose usual size follows their contents.</summary>
        public static float Get(Size s)
        {
            float v = Sizes[(int)s]?.Value ?? 0;
            var l = Limits[(int)s];
            return v <= 0 ? l.usual : Math.Max(l.min, Math.Min(l.max, v));
        }

        public static bool Fits(Size s, float v) { return v >= Limits[(int)s].min && v <= Limits[(int)s].max; }

        /// <summary>0: back to the usual size. Written to disk by Save.</summary>
        public static void Set(Size s, float v)
        {
            if (Sizes[(int)s] == null) return;
            if (v != 0) v = Math.Max(Limits[(int)s].min, Math.Min(Limits[(int)s].max, v));
            bool auto = _file.SaveOnConfigSet;
            _file.SaveOnConfigSet = false;
            Sizes[(int)s].Value = v;
            _file.SaveOnConfigSet = auto;
        }

        public static void Save() { _file?.Save(); }

        public static void ResetSizes()
        {
            foreach (Size s in Enum.GetValues(typeof(Size))) Set(s, 0);
            Save();
            Version++;
        }

        public static Style Style
        {
            get { return _style?.Value ?? Style.Standard; }
            set
            {
                if (_style == null || _style.Value == value) return;
                _style.Value = value;
                Ui.Use(value);
                Version++;
            }
        }

        public static bool Sounds
        {
            get { return _sounds?.Value ?? false; }
            set { if (_sounds != null) _sounds.Value = value; }
        }
    }
}
