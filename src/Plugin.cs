using System;
using System.IO;
using AnchorChain;
using BepInEx;
using BepInEx.Bootstrap;
using BepInEx.Logging;
using HarmonyLib;
using SeaPower;
using UnityEngine;

namespace VlsCellMenu
{
    [ACPlugin(Plugin.Guid, Plugin.DisplayName, Plugin.Version)]
    public class Entry : IAnchorChainMod
    {
        public void TriggerEntryPoint()
        {
            GameObject host = Chainloader.ManagerObject;
            if (host == null)
            {
                Debug.LogWarning("[Enhanced Fire Control and VLS Menus] BepInEx is not running; the mod was not started.");
                return;
            }
            if (host.GetComponent<Plugin>() == null) host.AddComponent<Plugin>();
        }
    }

    [BepInPlugin(Guid, DisplayName, Version)]
    public class Plugin : BaseUnityPlugin
    {
        public const string Guid = "runeterra.vlscellmenu";
        public const string DisplayName = "Enhanced Fire Control and VLS Menus";
        public const string Version = "0.16.3";

        internal static ManualLogSource Log;
        /// <summary>Ticked in the game's Mods menu and every hook found.</summary>
        internal static bool On;

        private float _nextError;

        private void Awake()
        {
            Log = Logger;
            if (!IsTicked())
            {
                Log.LogInfo("Not ticked in the Mods menu; doing nothing.");
                return;
            }
            try
            {
                Patches.Apply(new Harmony(Guid));
                Settings.Load(Config);
                Sound.Host = gameObject;
                On = true;
                SettingsWindow.Register();
                Log.LogInfo("Enhanced Fire Control and VLS Menus " + Version + " ready.");
            }
            catch (Exception e)
            {
                new Harmony(Guid).UnpatchSelf();
                Log.LogError("A game function this mod needs has changed; the mod switched itself off. " + e);
            }
        }

        private void Update()
        {
            if (!On) return;
            try
            {
                Defense.Tick();
                Ciws.Tick();
                Fates.Tick();
                SubTubes.Tick();
                Preload.Tick();
                Gear.Tick();
                Ceased.Tick();
                Rails.Tick();
                Guns.Tick();
                Fire.Tick();
                Covers.Tick();
                Hatches.Tick();
                Tab.Tick();
            }
            catch (Exception e)
            {
                if (Time.realtimeSinceStartup < _nextError) return;
                _nextError = Time.realtimeSinceStartup + 10f;
                Log.LogError(e);
            }
        }

        /// <summary>Loaders may start a mod folder that is not ticked, so look the tick up in the game's own load order.</summary>
        private static bool IsTicked()
        {
            try
            {
                string mine = Path.GetFileName(Path.GetDirectoryName(typeof(Plugin).Assembly.Location));
                IniHandler ini = Utils.openPersistentIniFile("", "usersettings.ini", true, false);
                if (ini == null || string.IsNullOrEmpty(mine)) return true;
                int n = ini.readValue("LoadOrder", "NumberOfModFiles", 0, false);
                for (int i = 1; i <= n; i++)
                {
                    string[] p = ini.readValue("LoadOrder", "Mod" + i + "Directory", "", false).Split(',');
                    bool match = p[0].Trim().Equals(mine, StringComparison.OrdinalIgnoreCase) || (p.Length > 2 && p[2].Trim() == mine);
                    if (!match) continue;
                    return p.Length < 2 || !bool.TryParse(p[1].Trim(), out bool on) || on;
                }
            }
            catch (Exception e) { Log.LogWarning("Could not read the mod list: " + e.Message); }
            return true;
        }
    }
}
