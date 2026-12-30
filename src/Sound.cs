using System;
using System.Collections.Generic;
using SeaPower;
using UnityEngine;

namespace VlsCellMenu
{
    internal enum Click { None, Select, Button, Switch }

    internal static class Sound
    {
        public static GameObject Host;
        private static readonly Dictionary<Click, AudioClip> Clips = new Dictionary<Click, AudioClip>();
        private static AudioSource _source;
        private static bool _broken;

        public static void Play(Click c)
        {
            if (c == Click.None || _broken || Host == null || !Settings.Sounds) return;
            try
            {
                if (_source == null)
                {
                    _source = Host.AddComponent<AudioSource>();
                    _source.playOnAwake = false;
                    _source.spatialBlend = 0f;
                    _source.ignoreListenerPause = true;      // the panel is used while the game is paused, too
                }
                if (_source.outputAudioMixerGroup == null && Singleton<EnvironmentAudioManager>.Instance != null)
                    _source.outputAudioMixerGroup = Singleton<EnvironmentAudioManager>.Instance.getMixer()?.FindMatchingGroups("Sfx")[0];   // follows the effects volume
                if (!Clips.TryGetValue(c, out AudioClip clip))
                {
                    float[] f = Assets.Samples(Assets.Bytes(c.ToString().ToLowerInvariant() + ".wav"), out int rate);
                    clip = AudioClip.Create("vls " + c, f.Length, 1, rate, false);
                    clip.SetData(f, 0);
                    Clips[c] = clip;
                }
                _source.PlayOneShot(clip, 0.7f);
            }
            catch (Exception e)
            {
                _broken = true;
                Plugin.Log.LogWarning("No panel sounds: " + e.Message);
            }
        }
    }
}
