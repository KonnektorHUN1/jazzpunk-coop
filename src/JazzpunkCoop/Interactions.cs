using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using HarmonyLib;
using UnityEngine;

namespace JazzpunkCoop
{
    // Object ids: "/" joined segments "name[k]", k = index among same-named siblings (roots: among same-named
    // roots ordered by position at level load). Paths alone are ambiguous in Jazzpunk (up to 97% duplicates),
    // so every id travels with the object's world position and resolution falls back to the nearest match.
    public static class ObjectId
    {
        static readonly Dictionary<int, int> RootIndex = new Dictionary<int, int>();

        public static void OnLevelLoaded()
        {
            RootIndex.Clear();
            var roots = new List<Transform>();
            foreach (Transform t in UnityEngine.Object.FindObjectsOfType(typeof(Transform))) if (t.parent == null) roots.Add(t);
            roots.Sort((a, b) =>
            {
                int c = string.CompareOrdinal(a.name, b.name);
                if (c != 0) return c;
                c = Key(a.position).CompareTo(Key(b.position));
                return c;
            });
            string prev = null; int k = 0;
            foreach (var r in roots) { k = r.name == prev ? k + 1 : 0; prev = r.name; RootIndex[r.GetInstanceID()] = k; }
        }

        static string Key(Vector3 p) { return Mathf.RoundToInt(p.x * 100).ToString("D9") + Mathf.RoundToInt(p.y * 100).ToString("D9") + Mathf.RoundToInt(p.z * 100).ToString("D9"); }

        static int SiblingIndexByName(Transform t)
        {
            if (t.parent == null) { int k; return RootIndex.TryGetValue(t.GetInstanceID(), out k) ? k : -1; }
            int idx = 0;
            for (int i = 0; i < t.parent.childCount; i++)
            {
                var c = t.parent.GetChild(i);
                if (c == t) return idx;
                if (c.name == t.name) idx++;
            }
            return -1;
        }

        public static string Of(GameObject go)
        {
            var parts = new List<string>();
            for (var t = go.transform; t != null; t = t.parent) parts.Insert(0, Escape(t.name) + "[" + SiblingIndexByName(t) + "]");
            return string.Join("/", parts.ToArray());
        }

        static string Escape(string s) { return s.Replace("%", "%25").Replace("/", "%2F").Replace("[", "%5B"); }
        static string Unescape(string s) { return s.Replace("%5B", "[").Replace("%2F", "/").Replace("%25", "%"); }

        public static GameObject Find(string id, Vector3 pos)
        {
            string[] segs = id.Split('/');
            Transform cur = null;
            for (int s = 0; s < segs.Length; s++)
            {
                int b = segs[s].LastIndexOf('[');
                string name = Unescape(segs[s].Substring(0, b));
                int k = int.Parse(segs[s].Substring(b + 1, segs[s].Length - b - 2));
                Transform next = null;
                if (s == 0)
                {
                    foreach (Transform t in UnityEngine.Object.FindObjectsOfType(typeof(Transform)))
                        if (t.parent == null && t.name == name && (k < 0 || SiblingIndexByName(t) == k)) { next = t; break; }
                }
                else
                {
                    int idx = 0;
                    for (int i = 0; i < cur.childCount; i++)
                    {
                        var c = cur.GetChild(i);
                        if (c.name != name) continue;
                        if (idx == k) { next = c; break; }
                        idx++;
                    }
                }
                if (next == null) { cur = null; break; }
                cur = next;
            }
            if (cur != null && (cur.position - pos).sqrMagnitude < 1f) return cur.gameObject;
            // Fallback: nearest object with the same leaf name within 1 m.
            string leaf = segs[segs.Length - 1];
            leaf = Unescape(leaf.Substring(0, leaf.LastIndexOf('[')));
            GameObject best = null; float bestD = 1f;
            foreach (Transform t in UnityEngine.Object.FindObjectsOfType(typeof(Transform)))
            {
                if (t.name != leaf) continue;
                float d = (t.position - pos).sqrMagnitude;
                if (d < bestD) { bestD = d; best = t.gameObject; }
            }
            return best ?? (cur != null ? cur.gameObject : null);
        }
    }

    public static class Interactions
    {
        public static bool Replaying; // true while we apply a remote interaction
        public static int Sent, Received, Applied, Unresolved, Forwarded;
        public static bool NoReplay; // QA control run: receive but do not apply

        // Most restrictive policy of all scripts on the object that receive "Activate".
        public static string PolicyOf(GameObject go)
        {
            string best = null;
            foreach (MonoBehaviour m in go.GetComponents<MonoBehaviour>())
            {
                if (!m) continue;
                string p;
                if (!PolicyTable.ByClass.TryGetValue(m.GetType().Name, out p)) continue;
                if (p == "level" || (p == "player" && best != "level") || best == null) best = p;
            }
            return best;
        }

        public static bool Active
        {
            get { return Coop.I != null && Coop.I.Net != null && Coop.I.Net.LocalId >= 0 && Application.loadedLevelName.IndexOf("WQ") != 0; }
        }

        // Called for a local "use" on target. Returns true if the vanilla SendMessage should run locally.
        public static bool Local(GameObject target)
        {
            if (!Active || target == null) return true;
            string policy = PolicyOf(target);
            if (policy == null) return true; // nothing on it reacts to Activate
            var net = Coop.I.Net;
            string id = ObjectId.Of(target); Vector3 pos = target.transform.position;
            if (policy == "world")
            {
                net.Broadcast(Net.Build(MsgType.Interact, w => { w.Write(net.LocalId); w.Write(id); Wv(w, pos); }), -1);
                Sent++;
                Plugin.Log.LogInfo("COOP interact out " + policy + " " + id);
                SeedFor(id); // vanilla Activate runs right after this returns
                return true;
            }
            if (policy == "level" && !net.IsHost)
            {
                // Level exits run on the host; we follow its level change.
                net.Broadcast(Net.Build(MsgType.InteractRequest, w => { w.Write(net.LocalId); w.Write(id); Wv(w, pos); }), -1);
                Forwarded++;
                Plugin.Log.LogInfo("COOP interact forwarded to host " + id);
                return false;
            }
            Plugin.Log.LogInfo("COOP interact local-only " + policy + " " + id);
            return true;
        }

        // Same UnityEngine.Random seed on every peer right before a shared Activate: random choices made
        // immediately (e.g. PrayingMantis timings) come out the same. Later random calls still diverge.
        static void SeedFor(string id)
        {
            uint h = 2166136261;
            foreach (char c in id) { h ^= c; h *= 16777619; }
            UnityEngine.Random.seed = (int)h;
        }

        static void Wv(BinaryWriter w, Vector3 v) { w.Write(v.x); w.Write(v.y); w.Write(v.z); }
        static Vector3 Rv(BinaryReader r) { return new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle()); }

        public static void Handle(Coop coop, Msg m, BinaryReader r)
        {
            var net = coop.Net;
            switch (m.Type)
            {
                case MsgType.Interact:
                case MsgType.InteractRequest:
                    {
                        int actor = r.ReadInt32(); string id = r.ReadString(); Vector3 pos = Rv(r);
                        if (net.IsHost && actor != m.From) return;
                        if (net.IsHost && m.Type == MsgType.Interact) net.Broadcast(Net.Build(MsgType.Interact, w => { w.Write(actor); w.Write(id); Wv(w, pos); }), m.From);
                        Received++;
                        var go = ObjectId.Find(id, pos);
                        if (go == null) { Unresolved++; Plugin.Log.LogWarning("COOP interact unresolved " + id); return; }
                        if (Coop.I.Bot != null) Coop.I.Bot.BeforeRemote(id, go);
                        if (NoReplay) return;
                        Replaying = true;
                        SeedFor(id);
                        try { go.SendMessage("Activate", SendMessageOptions.DontRequireReceiver); Applied++; }
                        catch (Exception e) { Plugin.Log.LogWarning("COOP interact replay threw: " + e.Message); }
                        finally { Replaying = false; }
                        Plugin.Log.LogInfo("COOP interact in from " + actor + " " + id + (m.Type == MsgType.InteractRequest ? " (host runs level exit)" : ""));
                    }
                    break;
                case MsgType.Checkpoint:
                    {
                        string tag = r.ReadString();
                        if (net.IsHost) net.Broadcast(Net.Build(MsgType.Checkpoint, w => w.Write(tag)), m.From);
                        if (Coop.I.Bot != null) Coop.I.Bot.OnCheckpoint(tag);
                    }
                    break;
            }
        }

        // Compact, rounding-tolerant fingerprint of an object's subtree (what an interaction usually changes).
        public static string Signature(GameObject go)
        {
            var sb = new StringBuilder();
            Sig(sb, go.transform, 0);
            return sb.ToString();
        }

        static void Sig(StringBuilder sb, Transform t, int depth)
        {
            if (depth > 6) return;
            var p = t.localPosition; var e = t.localEulerAngles;
            sb.Append(t.name).Append(t.gameObject.activeSelf ? "+" : "-")
              .Append(Mathf.RoundToInt(p.x * 10)).Append(',').Append(Mathf.RoundToInt(p.y * 10)).Append(',').Append(Mathf.RoundToInt(p.z * 10))
              .Append('@').Append(Mathf.RoundToInt(e.x / 10) % 36).Append(',').Append(Mathf.RoundToInt(e.y / 10) % 36).Append(',').Append(Mathf.RoundToInt(e.z / 10) % 36);
            var rd = t.renderer; if (rd) sb.Append(rd.enabled ? "R" : "r");
            var cl = t.collider; if (cl) sb.Append(cl.enabled ? "C" : "c");
            foreach (MonoBehaviour m in t.GetComponents<MonoBehaviour>()) if (m) sb.Append(m.enabled ? "M" : "m");
            sb.Append(';');
            for (int i = 0; i < t.childCount; i++) Sig(sb, t.GetChild(i), depth + 1);
        }
    }

    [HarmonyPatch(typeof(Player_Activate), "Activate")]
    static class PlayerActivatePatch
    {
        static bool Prefix(Player_Activate __instance, float ____rayDistNum, LogoMenu ____logoCls)
        {
            if (!Interactions.Active) return true;
            if (____logoCls != null && ____logoCls._showBln) return true;
            if (Subway1._magazineUpBln) return true;
            var t = __instance.transform;
            RaycastHit hit;
            if (!Physics.Raycast(new Ray(t.position, t.forward), out hit, ____rayDistNum)) return true;
            return Interactions.Local(hit.transform.gameObject);
        }
    }
}
