using System.IO;
using HarmonyLib;
using UnityEngine;

namespace JazzpunkCoop
{
    // Clients never change level on their own. Any game code on a client that loads a different level
    // (Trigger_Level volumes, scripted exits, ~40 call sites) is turned into a request to the host;
    // the host loads it and everyone follows (Coop's follow loop). Going back to the menu ("intro") is not
    // forwarded: the client is pulled back to the host's level.
    public static class LevelSync
    {
        public static bool AllowLocalLoad; // set while Coop itself follows the host
        public static int Requested, Granted;

        public static bool ClientMustForward(string level)
        {
            var c = Coop.I;
            if (c == null || c.Net == null || c.Net.IsHost || c.Net.LocalId < 0 || AllowLocalLoad) return false;
            if (level == c.HostLevel) return false;
            if (level == "intro")
            {
                Plugin.Log.LogInfo("COOP client tried to return to menu; staying with host in " + c.HostLevel);
                return true;
            }
            Requested++;
            c.Net.Broadcast(Net.Build(MsgType.LevelRequest, w => { w.Write(c.Net.LocalId); w.Write(level); }), -1);
            Plugin.Log.LogInfo("COOP client asked host to load " + level);
            return true;
        }

        public static void HandleRequest(Coop coop, Msg m, BinaryReader r)
        {
            int actor = r.ReadInt32(); string level = r.ReadString();
            if (!coop.Net.IsHost || actor != m.From) return;
            if (level == Application.loadedLevelName || Application.isLoadingLevel) return;
            Granted++;
            Plugin.Log.LogInfo("COOP host loads " + level + " for player " + actor);
            Application.LoadLevel(level);
        }

        public static string NameOf(int index)
        {
            // Build index -> scene name (from mainData; no API for this in Unity 4).
            string[] names = { "intro", "Subway_Station_D_01", "Russian_Consolate_D_01", "koi_pond_03", "Subway_Part_Deux", "Sushi_Alley_02g",
                "Temple_01", "Subway_Part_Trois", "tiki_hotel_2", "Wetworks_03", "tiki_hotel_night_1", "travel_map", "Subway_Part_Quatre",
                "bachelor_pad_02", "pizza", "WeddingQuake", "Director_Intestines_01", "beatUpCar", "tiki_hotel_room_separated_1", "highway",
                "WQBachelorPad", "WQChapel", "WQSushi", "WQTiki", "WQCyberpunk", "WQChapel", "groceryStore", "groceryStoreMain" };
            return index >= 0 && index < names.Length ? names[index] : null;
        }
    }

    [HarmonyPatch(typeof(Application), "LoadLevel", new[] { typeof(string) })]
    static class LoadLevelByNamePatch
    {
        static bool Prefix(string name) { return !LevelSync.ClientMustForward(name); }
    }

    [HarmonyPatch(typeof(Application), "LoadLevel", new[] { typeof(int) })]
    static class LoadLevelByIndexPatch
    {
        static bool Prefix(int index)
        {
            string n = LevelSync.NameOf(index);
            return n == null || !LevelSync.ClientMustForward(n);
        }
    }
}
