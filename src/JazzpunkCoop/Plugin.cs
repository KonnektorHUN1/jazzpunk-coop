using BepInEx;
using HarmonyLib;
using UnityEngine;

namespace JazzpunkCoop
{
    // Smoke test: proves BepInEx plugins load and HarmonyX can patch game methods on Unity 4.7.2 / old Mono.
    [BepInPlugin("jazzpunk.coop", "Jazzpunk Coop", "0.1.0")]
    public class Plugin : BaseUnityPlugin
    {
        internal static BepInEx.Logging.ManualLogSource Log;
        internal static Probe Bot;
        float _next;

        void Awake()
        {
            Log = Logger;
            DontDestroyOnLoad(gameObject);
            Application.runInBackground = true; // co-op peers must keep simulating when unfocused
            gameObject.AddComponent<Coop>();
            Bot = gameObject.AddComponent<Probe>();
            gameObject.AddComponent<Bot>();
            new Harmony("jazzpunk.coop.probe").PatchAll(typeof(Plugin).Assembly);
            Log.LogInfo("PROBE loaded, patches applied");
        }

        void OnLevelWasLoaded(int level)
        {
            Log.LogInfo("PROBE level loaded: " + level + " " + Application.loadedLevelName);
        }

        void Update()
        {
            if (Time.realtimeSinceStartup < _next) return;
            _next = Time.realtimeSinceStartup + 5f;
            var pc = Object.FindObjectOfType(typeof(PlayerController)) as PlayerController;
            Log.LogInfo("PROBE tick level=" + Application.loadedLevelName + " player=" + (pc != null ? pc.transform.position.ToString() : "none"));
        }
    }

    [HarmonyPatch(typeof(MainMenu), "Start")]
    static class MainMenuStartPatch
    {
        static void Postfix() { Plugin.Log.LogInfo("PROBE Harmony postfix: MainMenu.Start ran"); if (Plugin.Bot) Plugin.Bot.MenuStarted(); if (Coop.I) Coop.I.MenuReady = true; }
    }

    [HarmonyPatch(typeof(PlayerController), "Start")]
    static class PlayerStartPatch
    {
        static void Postfix(PlayerController __instance) { Plugin.Log.LogInfo("PROBE Harmony postfix: PlayerController.Start on " + __instance.name); }
    }
}

namespace JazzpunkCoop
{
    // Focus change opens the pause menu (timeScale 0). In co-op an unfocused window must keep simulating.
    [HarmonyLib.HarmonyPatch(typeof(PlayerController), "OnApplicationFocus")]
    static class NoFocusPausePatch
    {
        static bool Prefix() { return Coop.I == null || Coop.I.Net == null; }
    }
}
