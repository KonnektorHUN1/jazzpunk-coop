using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using HarmonyLib;
using UnityEngine;

namespace JazzpunkCoop
{
    // Story sync by the game's own save system. The host saves into coop_snapshot.txt (never the player's
    // save slots) exactly like MainMenu.SaveGame does, sends the ES2 file; the client loads it with the game's
    // own load path (LoadMenu.LoadFile, or an in-place "Load" broadcast if it is already in that level).
    // The client keeps its own inventory (ItemManager.EZLoad skipped) and is moved off the host's position.
    public static class Snapshot
    {
        public const string File_ = "coop_snapshot.txt";
        const int Chunk = 30000;
        public static bool ClientApplying;       // client: between starting a snapshot load and its end
        public static bool NoSnapshot;           // QA control: -coopNoSnapshot on a client
        public static int Sent, AppliedCount, Ignored;
        public static float AppliedAt = -1;
        public static string LastLevel;
        static float _applyClearAt = -1;
        static byte[] _rx; static int _rxGot, _rxId = -1; static string _rxLevel;
        public static bool HostSavingForLoad;    // host: it just loaded a save; resend once the level is up

        static string PathOf(string f) { return Path.Combine(Application.persistentDataPath, f); }

        public static bool CanMake { get { return Coop.I != null && Coop.I.LocalPlayer != null && Application.loadedLevelName.IndexOf("WQ") != 0 && Application.loadedLevelName != "WeddingQuake"; } }

        public static byte[] Make()
        {
            string path = PathOf(File_);
            if (File.Exists(path)) File.Delete(path);
            string prev = LoadMenu._loadFileStr;
            LoadMenu._loadFileStr = File_;
            try
            {
                PSSaveLoad.Save(Application.loadedLevelName, "savedLevelStr");
                PSSaveLoad.Save(DateTime.Now.ToString("MM-dd-yy HH-mm-ss"), "gameTimestamp");
                NecroTool.BroadcastAll("Save");
            }
            finally { LoadMenu._loadFileStr = prev; }
            if (!File.Exists(path)) { Plugin.Log.LogError("COOP snapshot: ES2 did not write " + path); return null; }
            return File.ReadAllBytes(path);
        }

        // Host: send to one peer (join) or everyone (peer == null).
        public static void Send(Peer peer)
        {
            var coop = Coop.I; if (!CanMake) return;
            byte[] data = Make(); if (data == null) return;
            string level = Application.loadedLevelName;
            int id = ++Sent; int total = (data.Length + Chunk - 1) / Chunk;
            for (int i = 0; i < total; i++)
            {
                int off = i * Chunk, len = Math.Min(Chunk, data.Length - off); int idx = i;
                byte[] frame = Net.Build(MsgType.Snapshot, w => { w.Write(id); w.Write(level); w.Write(idx); w.Write(total); w.Write(data.Length); w.Write(off); w.Write(len); w.Write(data, off, len); });
                if (peer != null) coop.Net.SendRaw(peer, frame); else coop.Net.Broadcast(frame, -1);
            }
            Plugin.Log.LogInfo("COOP snapshot " + id + " sent: " + level + ", " + data.Length + " bytes, " + total + " chunks" + (peer != null ? " to " + peer.Id : " to all"));
        }

        // Client: returns true when a complete snapshot is ready to apply.
        public static void Receive(BinaryReader r)
        {
            int id = r.ReadInt32(); string level = r.ReadString(); int idx = r.ReadInt32(); int total = r.ReadInt32();
            int size = r.ReadInt32(); int off = r.ReadInt32(); int len = r.ReadInt32(); byte[] part = r.ReadBytes(len);
            if (id != _rxId) { _rxId = id; _rx = new byte[size]; _rxGot = 0; _rxLevel = level; }
            Buffer.BlockCopy(part, 0, _rx, off, len); _rxGot += len;
            if (_rxGot < size) return;
            byte[] data = _rx; _rx = null; _rxId = -1;
            Plugin.Log.LogInfo("COOP snapshot " + id + " received: " + level + ", " + data.Length + " bytes");
            if (NoSnapshot) { Ignored++; Plugin.Log.LogInfo("COOP snapshot ignored (-coopNoSnapshot)"); Coop.I.SnapshotDone(level); return; }
            File.WriteAllBytes(PathOf(File_), data);
            Pending = level;
        }

        public static string Pending; // client: complete snapshot waiting for the game to be ready

        public static void ApplyPending()
        {
            string level = Pending; Pending = null;
            Apply(level);
        }

        static void Apply(string level)
        {
            LastLevel = level;
            ClientApplying = true;
            if (Application.loadedLevelName == level && Coop.I.LocalPlayer != null)
            {
                // Same as LoadMenu.OnLevelWasLoaded after a file load, without reloading the level.
                string prev = LoadMenu._loadFileStr;
                LoadMenu._loadFileStr = File_;
                try { NecroTool.BroadcastAll("Load"); }
                finally { LoadMenu._loadFileStr = prev; }
                Plugin.Log.LogInfo("COOP snapshot applied in place (" + level + ")");
                Finish();
            }
            else
            {
                Plugin.Log.LogInfo("COOP snapshot: loading " + level + " from it");
                LevelSync.AllowLocalLoad = true;
                try { LoadMenu.LoadFile(File_); } finally { LevelSync.AllowLocalLoad = false; }
                // LoadMenu.OnLevelWasLoaded broadcasts "Load"; Coop.OnLevelWasLoaded calls Finish.
            }
        }

        public static void OnLevelLoaded()
        {
            if (ClientApplying && _applyClearAt < 0) Finish();
        }

        static void Finish()
        {
            AppliedCount++; AppliedAt = Time.realtimeSinceStartup;
            _applyClearAt = Time.realtimeSinceStartup + 1f; // keep EZLoad skipped for LoadMenu's broadcast this frame
            Coop.I.SnapshotDone(LastLevel);
        }

        public static void Tick()
        {
            if (_applyClearAt >= 0 && Time.realtimeSinceStartup >= _applyClearAt) { _applyClearAt = -1; ClientApplying = false; }
        }

        // QA oracle: run the game's Save into coop_verify.txt and capture every key/value it writes.
        public static bool Capturing;
        static readonly SortedDictionary<string, string> Captured = new SortedDictionary<string, string>(StringComparer.Ordinal);

        public static List<string> VerifyDump()
        {
            Captured.Clear();
            string prev = LoadMenu._loadFileStr;
            LoadMenu._loadFileStr = "coop_verify.txt";
            Capturing = true;
            try { PSSaveLoad.Save(Application.loadedLevelName, "savedLevelStr"); NecroTool.BroadcastAll("Save"); }
            finally { Capturing = false; LoadMenu._loadFileStr = prev; }
            var l = new List<string>();
            foreach (var kv in Captured) l.Add(kv.Key + "=" + kv.Value);
            return l;
        }

        // Keys the game reads while a snapshot is applied: the only ones the game's own loading restores.
        public static readonly SortedDictionary<string, bool> LoadedKeys = new SortedDictionary<string, bool>(StringComparer.Ordinal);
        public static void NoteLoad(string id)
        {
            if (!ClientApplying || id == null) return;
            int i = id.IndexOf("?tag="); if (i >= 0) id = id.Substring(i + 5);
            LoadedKeys[id] = true;
        }

        public static void Capture(object v, string id)
        {
            if (!Capturing) return;
            Captured[id] = Fmt(v);
        }

        static string Fmt(object v)
        {
            if (v == null) return "null";
            if (v is Vector3) { var x = (Vector3)v; return "(" + x.x.ToString("F1") + "," + x.y.ToString("F1") + "," + x.z.ToString("F1") + ")"; }
            if (v is float) return ((float)v).ToString("F2");
            if (v is string[]) return "[" + string.Join("|", (string[])v) + "]";
            return v.ToString().Replace("\n", "\\n");
        }
    }

    [HarmonyPatch(typeof(PSSaveLoad), "Save", new[] { typeof(object), typeof(string) })]
    static class CaptureSavePatch
    {
        static bool Prefix(object valueObj, string idStr)
        {
            if (StorySync.Record(valueObj, idStr)) return false; // story poll: captured in memory, no disk write
            Snapshot.Capture(valueObj, idStr);
            return true;
        }
    }

    [HarmonyPatch]
    static class NoteLoadPatch
    {
        static IEnumerable<System.Reflection.MethodBase> TargetMethods()
        {
            foreach (var n in new[] { "Exists", "Load", "LoadBool", "LoadString", "LoadFloat", "LoadVector3", "LoadInt", "LoadStrArr" })
            {
                var m = AccessTools.Method(typeof(PSSaveLoad), n, new[] { typeof(string) });
                if (m != null) yield return m;
            }
        }
        static void Prefix(string idStr) { Snapshot.NoteLoad(idStr); }
    }

    // Client keeps its own inventory when it loads the host's snapshot.
    [HarmonyPatch(typeof(ItemManager), "EZLoad")]
    static class KeepOwnItemsPatch
    {
        static bool Prefix()
        {
            if (!Snapshot.ClientApplying) return true;
            Plugin.Log.LogInfo("COOP snapshot: kept own inventory (EZLoad skipped)");
            return false;
        }
    }

    // Host loaded a save: once that level is up, resend the snapshot to everyone.
    [HarmonyPatch(typeof(LoadMenu), "LoadFile")]
    static class HostLoadFilePatch
    {
        static void Prefix(string fileStr)
        {
            var c = Coop.I;
            if (c != null && c.Net != null && c.Net.IsHost && fileStr != Snapshot.File_) Snapshot.HostSavingForLoad = true;
        }
    }
}
