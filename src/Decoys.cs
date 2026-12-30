using System;
using System.Collections.Generic;
using System.Linq;
using SeaPower;
using UnityEngine;

namespace VlsCellMenu
{
    /// <summary>One kind of countermeasure on Semi-Automatic: when the ship last wanted to use it, and what the player said no to.</summary>
    internal sealed class DecoyAsk
    {
        public double At = -100;
        public readonly HashSet<ObjectBase> Denied = new HashSet<ObjectBase>();
        public void Forget() { At = -100; Denied.Clear(); }
    }

    /// <summary>Chaff, Nulka and noisemakers of the player's ships: whether the ship may deploy them by itself. Hold stands for OFF.</summary>
    internal sealed class Decoys
    {
        public ObjectBase Unit;
        public readonly List<WeaponSystemChaff> Chaff = new List<WeaponSystemChaff>(), Nulka = new List<WeaponSystemChaff>();
        public readonly List<WeaponSystemLauncher> Noise = new List<WeaponSystemLauncher>();
        public readonly DecoyAsk ChaffAsk = new DecoyAsk(), NulkaAsk = new DecoyAsk(), NoiseAsk = new DecoyAsk();
        private DefenseMode _mode = DefenseMode.Automatic;
        public DefenseMode Mode
        {
            get { return _mode; }
            set { _mode = value; Ceased.Lift(Unit, Kind.Decoys); ChaffAsk.Forget(); NulkaAsk.Forget(); NoiseAsk.Forget(); }
        }

        /// <summary>The ship would deploy now and waits for the player.</summary>
        public bool WantsChaff { get { return Wants(ChaffAsk, 3) && Chaff.Any(CanLaunch); } }
        public bool WantsNulka { get { return Wants(NulkaAsk, 3) && Nulka.Any(CanLaunch); } }
        public bool WantsNoise { get { return Wants(NoiseAsk, 45); } }
        private bool Wants(DecoyAsk ask, double current) { return Mode == DefenseMode.SemiAutomatic && !IsCeased(ask) && GameTime.missionElapsedTime - ask.At < current; }

        /// <summary>What they are for: missiles, or torpedoes, that endanger the ship; nearest first.</summary>
        public List<ObjectBase> Dangers(DecoyAsk ask)
        {
            if (Unit._threats == null) return new List<ObjectBase>();
            return Unit._threats.Where(t => t != null && !t.IsDestroyed && (ask == NoiseAsk ? t is Torpedo : t is Missile)).OrderBy(t => (t.transform.position - Unit.transform.position).sqrMagnitude).ToList();
        }

        /// <summary>Cease Fire was pressed, and nothing new has come since.</summary>
        private bool IsCeased(DecoyAsk ask) { return Ceased.Is(Unit, Kind.Decoys) && Dangers(ask).All(t => Ceased.Holds(Unit, Kind.Decoys, t)); }

        /// <summary>Those that open their hatch first and would launch in a moment do not.</summary>
        public void ForgetOrders() { _orderedAt.Clear(); }

        /// <summary>Not against what is coming now. The ship asks again when something new comes.</summary>
        public void Deny(DecoyAsk ask)
        {
            ask.At = -100;
            ask.Denied.RemoveWhere(t => t == null || t.IsDestroyed);
            foreach (ObjectBase t in Dangers(ask)) ask.Denied.Add(t);
        }

        private static readonly Dictionary<ObjectBase, Decoys> All = new Dictionary<ObjectBase, Decoys>();
        private static int _ordered;      // the player is deploying right now

        public static Decoys Of(ObjectBase unit)
        {
            if (unit == null || unit._obp?._weaponSystems == null || !(unit is Vessel || unit is Submarine)) return null;
            if (!All.TryGetValue(unit, out Decoys d))
            {
                foreach (ObjectBase dead in All.Keys.Where(u => u == null || u.IsDestroyed).ToList()) All.Remove(dead);
                d = new Decoys { Unit = unit };
                foreach (WeaponSystemChaff c in unit._obp._weaponSystems.OfType<WeaponSystemChaff>()) (AirDecoys.Is(c) ? d.Nulka : d.Chaff).Add(c);
                d.Noise.AddRange(unit._obp._weaponSystems.OfType<WeaponSystemLauncher>().Where(l => l._weaponType == WeaponSystem.WeaponType.Noisemaker));
                All[unit] = d;
            }
            return d.Chaff.Count + d.Nulka.Count + d.Noise.Count == 0 ? null : d;
        }

        public static bool CanLaunch(WeaponSystemChaff c) { return AirDecoys.Ready(c); }

        // ---- asked by the patches ----

        /// <summary>Everything launched between these two is the player's order.</summary>
        public static void Ordered(bool on) { _ordered = Math.Max(0, _ordered + (on ? 1 : -1)); }

        public static bool MayLaunch(ObjectBase unit, bool chaff, WeaponSystemChaff launcher = null)
        {
            if (_ordered > 0 || unit == null || !unit.IsPlayerObject) return true;
            Decoys d = Of(unit);
            if (d == null) return true;
            if (launcher != null && d._orderedAt.TryGetValue(launcher, out double at) && GameTime.missionElapsedTime - at < Grace) return true;
            if (d.IsCeased(!chaff ? d.NoiseAsk : launcher != null && d.Nulka.Contains(launcher) ? d.NulkaAsk : d.ChaffAsk)) return false;
            if (d.Mode == DefenseMode.Automatic) return true;
            if (d.Mode == DefenseMode.SemiAutomatic)
            {
                bool nulka = launcher != null && d.Nulka.Contains(launcher);
                if (launcher != null && !CanLaunch(launcher)) return false;
                DecoyAsk ask = !chaff ? d.NoiseAsk : nulka ? d.NulkaAsk : d.ChaffAsk;
                if (ask.Denied.Count > 0 && d.Dangers(ask).All(ask.Denied.Contains)) return false;
                double now = GameTime.missionElapsedTime, last = ask.At;
                if (now - last > 20) Alert.Raise(unit, !chaff ? "Torpedo inbound: decoys wait for your permission" : nulka ? "Missile inbound: Nulka waits for your permission" : "Missile inbound: chaff waits for your permission");
                ask.At = now;
            }
            return false;
        }

        // ---- the player's buttons ----

        /// <summary>One from every chaff launcher that is ready, and no Nulka. On a ship with chaff alone the same call as the game's own key.</summary>
        public void Deploy()
        {
            double now = GameTime.missionElapsedTime;
            foreach (WeaponSystemChaff c in Chaff) _orderedAt[c] = now;
            ChaffAsk.At = -100;
            if (Nulka.Count == 0 && !AirDecoys.Bound) { Unit.LaunchChaff(message: true); return; }
            // the game's key makes no difference between chaff and Nulka, and the Enhanced Decoy Mod launches only one type at a time: ask the chaff launchers themselves
            int before = Chaff.Sum(AirDecoys.Rounds);
            foreach (WeaponSystemChaff c in Chaff) if (CanLaunch(c)) AirDecoys.Order(c);
            if (Chaff.Sum(AirDecoys.Rounds) < before) Out();
        }

        /// <summary>The words and the voice of the game's own key.</summary>
        private void Out()
        {
            try
            {
                Alert.Raise(Unit, Singleton<LanguageResourceHandler>.Instance.getText("OrderLog", "ChaffOut"));
                Singleton<VoiceMessage>.Instance.PlayVoiceMessage("ChaffOut", Unit);
            }
            catch (Exception e) { Plugin.Log.LogDebug("No message: " + e.Message); }
        }

        /// <param name="one">null: the first launcher that is ready</param>
        /// <param name="cell">-1: whichever is next</param>
        public bool LaunchNulka(WeaponSystemChaff one = null, int cell = -1)
        {
            WeaponSystemChaff c = one ?? Nulka.Find(CanLaunch);
            if (c == null || !CanLaunch(c)) return false;
            _orderedAt[c] = GameTime.missionElapsedTime;
            if (!AirDecoys.Launch(c, cell)) { _orderedAt.Remove(c); return false; }
            NulkaAsk.At = -100;
            return true;
        }

        // some launchers open first and launch a moment after the order
        private readonly Dictionary<WeaponSystemChaff, double> _orderedAt = new Dictionary<WeaponSystemChaff, double>();
        private const double Grace = 20;

        public static string AmmoIn(WeaponSystemLauncher l) { return Ciws.AmmoOf(l).FirstOrDefault(a => Ship.Stock(l, a) > 0); }

        public bool CanDrop(WeaponSystemLauncher l)
        {
            string ammo = AmmoIn(l);
            return ammo != null && !l._executingEngageTask && !l._isOffline && Fire.CanUse(l, ammo, null);
        }

        /// <summary>Null: the first launcher that is ready.</summary>
        public void Drop(WeaponSystemLauncher one = null)
        {
            WeaponSystemLauncher l = Noise.Find(q => (one == null || one == q) && CanDrop(q));
            if (l == null) return;
            NoiseAsk.At = -100;
            Fire.Engage(l, Unit, AmmoIn(l), new Aim(new GeoPosition(Unit.transform.position)), GameTime.missionElapsedTime);
        }
    }

    /// <summary>A line in the game's own message list, for when the panel is not open.</summary>
    internal static class Alert
    {
        public static void Raise(ObjectBase unit, string text)
        {
            try { Globals._mainGameViewModel?.RaiseAlert(unit, text); }
            catch (Exception e) { Plugin.Log.LogDebug("Message not shown: " + e.Message); }
        }
    }
}
