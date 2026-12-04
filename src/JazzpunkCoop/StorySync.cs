using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEngine;

namespace JazzpunkCoop
{
    // Story progress made by ANY player, carried by the game's own save keys.
    // Every 2 s each peer calls Save() on every saveable component with PSSaveLoad.Save captured in memory
    // (nothing written to disk). A key whose value changed and then held still for a poll is story progress:
    // sent to the host, which applies it and relays it. Keys that keep changing (pigeons, ambient NPCs) are
    // ambient and never sent. Receivers write their own current keys plus the change into coop_story.txt
    // and call the game's own Load() on exactly the components that own the changed keys.
    public static class StorySync
    {
        public const string File_ = "coop_story.txt";
        public static bool Disabled;                 // -coopNoStory (QA control)
        public static int Sent, Received, Applied, AppliedKeys, Unknown, AmbientCount;

        static readonly HashSet<string> PlayerKeys = new HashSet<string>(StringComparer.Ordinal)
        { "myPos", "myAngles", "myPar", "MainCamChildren", "activeItemStr", "itemManagerDisabled", "gameTimestamp", "savedLevelStr" };

        // Classes whose saved state is the acting player's own (sitting, riding, in VR, holding the item) or whose
        // Load() is not repeatable (CerealItem instantiates a whistle each time): never shared, never Load()ed here.
        // From reading every Load() in the decompiled game (see NOTES.md, "Story sync from any player").
        static readonly HashSet<string> PrivateClasses = new HashSet<string>(StringComparer.Ordinal)
        { "BenchSitControl", "SitController", "EatSitControl", "VIPSitControl", "DirSitController", "KoiTrain", "PizzaLaptop",
          "PizzaCutter", "PizzaShovel", "PackageItem", "CerealItem",
          // Ambient: pigeons that fly off when anyone walks near and land somewhere else on each game.
          "PigeonFlyer",
          // The Tiki hotel elevator: a physical object players ride; each game runs its own.
          "Elevator" };
        // Keys saved by generic classes (JazzSaveTrans) that belong to a private object above.
        static readonly HashSet<string> PrivateKeys = new HashSet<string>(StringComparer.Ordinal) { "tikiElevPos", "tikiElevAngles" };

        // QA: keys that are the acting player's own state in this level (never compared between players).
        public static List<string> PrivateKeyList()
        {
            var l = new List<string>();
            foreach (var kv in Probe()) if (IsPrivate(kv.Value) || PrivateKeys.Contains(kv.Key)) l.Add(kv.Key);
            return l;
        }
        public static int Private;

        static bool IsPrivate(Entry e)
        {
            if (e.Owners.Count == 0) return false;
            foreach (var o in e.Owners) if (!o || !PrivateClasses.Contains(o.GetType().Name)) return false;
            return true;
        }

        const float PollEvery = 2f, SettleAfterLoad = 4f;
        const int AmbientAfter = 4;                  // changed in this many polls in one level visit -> ambient

        // ---- capture --------------------------------------------------------------------------------------
        public static bool Probing;
        static MonoBehaviour _cur;
        class Entry { public object Val; public readonly List<MonoBehaviour> Owners = new List<MonoBehaviour>(); }
        static Dictionary<string, Entry> _probe;

        static readonly Dictionary<Type, MethodInfo> SaveM = new Dictionary<Type, MethodInfo>(), LoadM = new Dictionary<Type, MethodInfo>();
        static MethodInfo Find(Dictionary<Type, MethodInfo> cache, Type t, string name)
        {
            MethodInfo m;
            if (cache.TryGetValue(t, out m)) return m;
            for (var x = t; x != null && x != typeof(MonoBehaviour) && m == null; x = x.BaseType)
                m = x.GetMethod(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly, null, Type.EmptyTypes, null);
            cache[t] = m;
            return m;
        }

        // Called from the PSSaveLoad.Save prefix. Returns true when the call was captured (skip the real write).
        public static bool Record(object v, string key)
        {
            if (!Probing) return false;
            if (key == null || v == null) return true;
            Entry e;
            if (!_probe.TryGetValue(key, out e)) { e = new Entry(); _probe[key] = e; }
            e.Val = v;
            if (_cur != null && !e.Owners.Contains(_cur)) e.Owners.Add(_cur);
            return true;
        }

        static Dictionary<string, Entry> Probe()
        {
            _probe = new Dictionary<string, Entry>(StringComparer.Ordinal);
            Probing = true;
            try
            {
                foreach (MonoBehaviour mb in UnityEngine.Object.FindObjectsOfType(typeof(MonoBehaviour)))
                {
                    if (!mb || mb is PlayerController || mb.GetType().Assembly == typeof(StorySync).Assembly) continue;
                    var m = Find(SaveM, mb.GetType(), "Save");
                    if (m == null) continue;
                    _cur = mb;
                    try { m.Invoke(mb, null); }
                    catch (Exception ex) { Plugin.Log.LogWarning("COOP story: " + mb.GetType().Name + ".Save threw " + (ex.InnerException ?? ex).Message); }
                }
            }
            finally { Probing = false; _cur = null; }
            var r = _probe; _probe = null;
            foreach (var k in PlayerKeys) r.Remove(k);
            return r;
        }

        // ---- values ------------------------------------------------------------------------------------------
        static bool Same(object a, object b)
        {
            if (a == null || b == null) return a == b;
            if (a is Vector3 && b is Vector3) return ((Vector3)a - (Vector3)b).sqrMagnitude < 0.05f * 0.05f;
            if (a is float && b is float) return Mathf.Abs((float)a - (float)b) < 0.01f;
            if (a is string[] && b is string[]) return string.Join("\u0001", (string[])a) == string.Join("\u0001", (string[])b);
            return a.Equals(b);
        }

        static bool Write(BinaryWriter w, object v)
        {
            if (v is string) { w.Write((byte)0); w.Write((string)v); }
            else if (v is bool) { w.Write((byte)1); w.Write((bool)v); }
            else if (v is int) { w.Write((byte)2); w.Write((int)v); }
            else if (v is float) { w.Write((byte)3); w.Write((float)v); }
            else if (v is Vector3) { var x = (Vector3)v; w.Write((byte)4); w.Write(x.x); w.Write(x.y); w.Write(x.z); }
            else if (v is string[]) { var a = (string[])v; w.Write((byte)5); w.Write(a.Length); foreach (var s in a) w.Write(s ?? ""); }
            else return false;
            return true;
        }

        static object Read(BinaryReader r)
        {
            switch (r.ReadByte())
            {
                case 0: return r.ReadString();
                case 1: return r.ReadBoolean();
                case 2: return r.ReadInt32();
                case 3: return r.ReadSingle();
                case 4: return new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
                case 5: { int n = r.ReadInt32(); var a = new string[n]; for (int i = 0; i < n; i++) a[i] = r.ReadString(); return a; }
            }
            throw new IOException("bad story value type");
        }

        public static string Show(object v)
        {
            if (v is Vector3) { var x = (Vector3)v; return "(" + x.x.ToString("F1") + "," + x.y.ToString("F1") + "," + x.z.ToString("F1") + ")"; }
            if (v is string[]) return "[" + string.Join("|", (string[])v) + "]";
            return v == null ? "null" : v.ToString();
        }

        // ---- per-level tracking -----------------------------------------------------------------------------
        class Track { public object Val; public int Changes; public bool Dirty; public bool AmbientLogged; }
        static Dictionary<string, Track> _base;
        static string _level; static float _readyAt, _nextPoll;
        static readonly List<string> _log = new List<string>(); // for the bot report
        public static List<string> TakeLog() { var l = new List<string>(_log); _log.Clear(); return l; }

        public static void OnLevelLoaded() { _base = null; _level = null; }

        static bool Ready(Coop c)
        {
            if (Disabled || c == null || c.Net == null || c.Net.LocalId < 0) return false;
            if (Application.isLoadingLevel || c.LocalPlayer == null) return false;
            string lvl = Application.loadedLevelName;
            if (lvl.IndexOf("WQ") == 0 || lvl == "WeddingQuake") return false;
            if (Snapshot.ClientApplying || Snapshot.Pending != null) return false;
            if (!c.Net.IsHost && (c.HostLevel != lvl || c.SnapshotDoneAt < 0 && c.AwaitingSnapshot)) return false;
            return true;
        }

        public static void Tick(Coop c)
        {
            float now = Time.realtimeSinceStartup;
            if (!Ready(c))
            {
                // A snapshot replaces our state: take a fresh baseline once it has settled.
                if (c != null && c.Net != null && (Snapshot.ClientApplying || Snapshot.Pending != null)) { _base = null; _readyAt = now + SettleAfterLoad; }
                return;
            }
            if (_level != Application.loadedLevelName) { _level = Application.loadedLevelName; _base = null; _readyAt = now + SettleAfterLoad; }
            if (now < _readyAt || now < _nextPoll) return;
            _nextPoll = now + PollEvery;

            var cur = Probe();
            if (_base == null)
            {
                _base = new Dictionary<string, Track>(StringComparer.Ordinal);
                foreach (var kv in cur) _base[kv.Key] = new Track { Val = kv.Value.Val };
                Plugin.Log.LogInfo("COOP story baseline: " + cur.Count + " keys in " + _level);
                return;
            }
            var outgoing = new List<KeyValuePair<string, object>>();
            foreach (var kv in cur)
            {
                Track t;
                if (!_base.TryGetValue(kv.Key, out t)) { _base[kv.Key] = new Track { Val = kv.Value.Val, Changes = 1, Dirty = true }; continue; }
                if (!Same(t.Val, kv.Value.Val)) { t.Val = kv.Value.Val; t.Changes++; t.Dirty = true; continue; }
                if (!t.Dirty) continue;
                t.Dirty = false; // held still for one poll
                if (IsPrivate(kv.Value) || PrivateKeys.Contains(kv.Key)) continue;
                if (t.Changes >= AmbientAfter)
                {
                    if (!t.AmbientLogged) { t.AmbientLogged = true; AmbientCount++; Plugin.Log.LogInfo("COOP story: " + kv.Key + " is ambient (changed " + t.Changes + "x), not shared"); }
                    continue;
                }
                outgoing.Add(new KeyValuePair<string, object>(kv.Key, t.Val));
            }
            if (outgoing.Count > 0) Send(c, outgoing, -1);
        }

        static void Send(Coop c, List<KeyValuePair<string, object>> keys, int except)
        {
            string lvl = Application.loadedLevelName;
            var ok = new List<KeyValuePair<string, object>>();
            foreach (var kv in keys) { var ms = new BinaryWriter(new MemoryStream()); if (Write(ms, kv.Value)) ok.Add(kv); }
            if (ok.Count == 0) return;
            byte[] frame = Net.Build(MsgType.StoryDelta, w =>
            {
                w.Write(lvl); w.Write(ok.Count);
                foreach (var kv in ok) { w.Write(kv.Key); Write(w, kv.Value); }
            });
            c.Net.Broadcast(frame, except);
            if (except < 0)
            {
                Sent++;
                var names = new List<string>(); foreach (var kv in ok) names.Add(kv.Key + "=" + Show(kv.Value));
                string line = "story sent " + string.Join(", ", names.ToArray());
                Plugin.Log.LogInfo("COOP " + line); _log.Add(line);
            }
        }

        // ---- receive -----------------------------------------------------------------------------------------
        public static void Handle(Coop c, Msg m, BinaryReader r)
        {
            string lvl = r.ReadString(); int n = r.ReadInt32();
            var keys = new List<KeyValuePair<string, object>>();
            for (int i = 0; i < n; i++) { string k = r.ReadString(); keys.Add(new KeyValuePair<string, object>(k, Read(r))); }
            Received++;
            if (c.Net.IsHost) Relay(c, m.From, lvl, keys);
            if (Disabled) { Plugin.Log.LogInfo("COOP story delta ignored (-coopNoStory)"); return; }
            if (lvl != Application.loadedLevelName) { Plugin.Log.LogInfo("COOP story delta for " + lvl + " ignored (in " + Application.loadedLevelName + ")"); return; }
            Apply(keys, m.From);
        }

        static void Relay(Coop c, int from, string lvl, List<KeyValuePair<string, object>> keys)
        {
            byte[] frame = Net.Build(MsgType.StoryDelta, w => { w.Write(lvl); w.Write(keys.Count); foreach (var kv in keys) { w.Write(kv.Key); Write(w, kv.Value); } });
            c.Net.Broadcast(frame, from);
        }

        static void Apply(List<KeyValuePair<string, object>> keys, int from)
        {
            var cur = Probe();
            var changed = new Dictionary<string, object>(StringComparer.Ordinal);
            foreach (var kv in keys)
            {
                if (PlayerKeys.Contains(kv.Key)) continue;
                Entry e;
                if (!cur.TryGetValue(kv.Key, out e)) { Unknown++; Plugin.Log.LogInfo("COOP story: key " + kv.Key + " not saved by anything here, skipped"); continue; }
                if (IsPrivate(e) || PrivateKeys.Contains(kv.Key)) { Private++; continue; }
                if (!Same(e.Val, kv.Value)) changed[kv.Key] = kv.Value;
            }
            if (changed.Count == 0) return;

            var owners = new List<MonoBehaviour>();
            foreach (var k in changed.Keys) foreach (var o in cur[k].Owners) if (o && !PrivateClasses.Contains(o.GetType().Name) && !owners.Contains(o)) owners.Add(o);

            string path = Path.Combine(Application.persistentDataPath, File_);
            string prev = LoadMenu._loadFileStr;
            var loaded = new List<string>();
            try
            {
                if (File.Exists(path)) File.Delete(path);
                LoadMenu._loadFileStr = File_;
                // Loads may read keys saved by other components (e.g. PhreakPhone reads cartridgePickedUp), so write all.
                foreach (var kv in cur) { object v; PSSaveLoad.Save(changed.TryGetValue(kv.Key, out v) ? v : kv.Value.Val, kv.Key); }
                foreach (var o in owners)
                {
                    var lm = Find(LoadM, o.GetType(), "Load");
                    if (lm == null) continue;
                    loaded.Add(o.GetType().Name);
                    try { lm.Invoke(o, null); }
                    catch (Exception ex) { Plugin.Log.LogWarning("COOP story: " + o.GetType().Name + ".Load threw " + (ex.InnerException ?? ex).Message); }
                }
            }
            finally { LoadMenu._loadFileStr = prev; }

            Applied++; AppliedKeys += changed.Count;
            var names = new List<string>(); foreach (var kv in changed) names.Add(kv.Key + "=" + Show(kv.Value));
            string line = "story applied from " + from + ": " + string.Join(", ", names.ToArray()) + " -> Load() on " + (loaded.Count > 0 ? string.Join(",", loaded.ToArray()) : "nothing (no Load reads it back)");
            Plugin.Log.LogInfo("COOP " + line); _log.Add(line);

            // New baseline: what we now hold is not our own change, never echo it back.
            if (_base != null)
                foreach (var kv in Probe()) { Track t; if (_base.TryGetValue(kv.Key, out t)) { t.Val = kv.Value.Val; t.Dirty = false; } else _base[kv.Key] = new Track { Val = kv.Value.Val }; }
        }
    }
}
