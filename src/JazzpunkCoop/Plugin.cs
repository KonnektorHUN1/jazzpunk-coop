using BepInEx;
using BepInEx.Configuration;
using HarmonyLib;
using UnityEngine;

namespace JazzpunkCoop
{
    [BepInPlugin("jazzpunk.coop", "Jazzpunk Coop", "0.4.0")]
    public class Plugin : BaseUnityPlugin
    {
        internal static BepInEx.Logging.ManualLogSource Log;
        internal static Probe Bot;
        internal static Plugin I;

        // BepInEx/config/jazzpunk.coop.cfg. Command-line -coop* arguments override these (used by the test bots).
        internal ConfigEntry<string> Mode, HostAddress, PlayerName, Bind;
        internal ConfigEntry<int> Port;
        internal ConfigEntry<KeyCode> MenuKey;
        internal ConfigEntry<bool> SteamEnabled, PlayerCollision;

        void Awake()
        {
            I = this;
            Log = Logger;
            Mode = Config.Bind("Network", "Mode", "Off", new ConfigDescription("What to do at game start: Off, Host or Join. You can also host/join from the in-game menu.", new AcceptableValueList<string>("Off", "Host", "Join")));
            HostAddress = Config.Bind("Network", "HostAddress", "", "Join mode: the host's IP address or host name.");
            Port = Config.Bind("Network", "Port", 27960, "TCP port. The host must allow it through the firewall/router.");
            Bind = Config.Bind("Network", "Bind", "", "Host mode: local address to listen on. Empty = all interfaces.");
            PlayerName = Config.Bind("Player", "Name", "player", "Name shown above your head.");
            PlayerCollision = Config.Bind("Player", "Collision", true, "Players can't walk through each other (you get gently pushed out).");
            MenuKey = Config.Bind("UI", "MenuKey", KeyCode.F8, "Opens the co-op menu.");
            SteamEnabled = Config.Bind("Steam", "Enabled", true, "Host a friends-only Steam lobby (invites, Join Game) when hosting, and accept Steam invites.");

            DontDestroyOnLoad(gameObject);
            Application.runInBackground = true; // co-op peers must keep simulating when unfocused
            gameObject.AddComponent<Coop>();
            gameObject.AddComponent<Menu>();
            Bot = gameObject.AddComponent<Probe>();
            gameObject.AddComponent<Bot>();
            new Harmony("jazzpunk.coop").PatchAll(typeof(Plugin).Assembly);
            MultiplayerMenu.InitBot();
            SteamLobby.ParseCommandLine();
            Log.LogInfo("Jazzpunk Coop 0.4.0 loaded");
        }
    }

    [HarmonyPatch(typeof(MainMenu), "Start")]
    static class MainMenuStartPatch
    {
        static void Postfix() { if (Plugin.Bot) Plugin.Bot.MenuStarted(); if (Coop.I) Coop.I.MenuReady = true; }
    }

    // Focus change opens the pause menu (timeScale 0). In co-op an unfocused window must keep simulating.
    [HarmonyPatch(typeof(PlayerController), "OnApplicationFocus")]
    static class NoFocusPausePatch
    {
        static bool Prefix() { return Coop.I == null || Coop.I.Net == null; }
    }
}
