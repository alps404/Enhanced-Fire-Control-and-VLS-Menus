using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using Noesis;
using UnityEngine;

namespace VlsCellMenu
{
    /// <summary>The pictures and sounds inside this DLL.</summary>
    internal static class Assets
    {
        private static readonly Dictionary<string, TextureSource> Pictures = new Dictionary<string, TextureSource>();

        public static byte[] Bytes(string name)
        {
            using (Stream s = typeof(Assets).Assembly.GetManifestResourceStream(name))
            {
                if (s == null) throw new FileNotFoundException(name);
                var b = new byte[s.Length];
                int at = 0, n;
                while (at < b.Length && (n = s.Read(b, at, b.Length - at)) > 0) at += n;
                return b;
            }
        }

        /// <summary>Null when it cannot be loaded; the panel then does without.</summary>
        public static TextureSource Picture(string name)
        {
            if (Pictures.TryGetValue(name, out TextureSource p)) return p;
            try
            {
                MethodInfo load = Type.GetType("UnityEngine.ImageConversion, UnityEngine.ImageConversionModule", true).GetMethod("LoadImage", new[] { typeof(Texture2D), typeof(byte[]) });
                var t = new Texture2D(2, 2, UnityEngine.TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave };
                load.Invoke(null, new object[] { t, Bytes(name) });
                t.wrapMode = TextureWrapMode.Repeat;
                t.filterMode = FilterMode.Bilinear;
                p = new TextureSource(t);
            }
            catch (Exception e) { Plugin.Log.LogWarning("Picture " + name + ": " + e.Message); p = null; }
            return Pictures[name] = p;
        }

        /// <summary>The picture repeated over the whole area at its own size.</summary>
        public static Noesis.Brush Tile(string name, float size, Noesis.Brush otherwise)
        {
            TextureSource p = Picture(name);
            if (p == null) return otherwise;
            return new ImageBrush(p) { TileMode = TileMode.Tile, Stretch = Stretch.Fill, ViewportUnits = BrushMappingMode.Absolute, Viewport = new Noesis.Rect(0, 0, size, size) };
        }

        /// <summary>The samples of a 16-bit mono WAV written by tools/make_assets.py (44-byte header).</summary>
        public static float[] Samples(byte[] wav, out int rate)
        {
            rate = BitConverter.ToInt32(wav, 24);
            var f = new float[(wav.Length - 44) / 2];
            for (int i = 0; i < f.Length; i++) f[i] = BitConverter.ToInt16(wav, 44 + i * 2) / 32768f;
            return f;
        }
    }
}
