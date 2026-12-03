using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;

namespace JazzpunkCoop
{
    // Command-line driven bot for headless-ish checks:
    //   -probeLevel <sceneName>   load this scene once the menu is up
    //   -probeDump                write BepInEx/probe/<scene>.txt after the scene settles
    //   -probeQuit                quit after the dump
    public class Probe : MonoBehaviour
    {
        float _delay = 3f;
        string _level, _tree; bool _dump, _quit, _requested, _done;
        float _menuSeenAt = -1f, _levelLoadedAt = -1f;

        void Awake()
        {
            string[] a = Environment.GetCommandLineArgs();
            for (int i = 0; i < a.Length; i++)
            {
                if (a[i] == "-probeLevel" && i + 1 < a.Length) _level = a[i + 1];
                if (a[i] == "-probeDump") _dump = true;
                if (a[i] == "-probeQuit") _quit = true;
                if (a[i] == "-probeDelay" && i + 1 < a.Length) _delay = float.Parse(a[i + 1]);
                if (a[i] == "-probeTree" && i + 1 < a.Length) _tree = a[i + 1];
            }
            Plugin.Log.LogInfo("PROBE args level=" + (_level ?? "-") + " dump=" + _dump + " quit=" + _quit);
        }

        public void MenuStarted() { if (_menuSeenAt < 0) _menuSeenAt = Time.realtimeSinceStartup; }

        void OnLevelWasLoaded(int idx)
        {
            if (_requested && Application.loadedLevelName == _level) _levelLoadedAt = Time.realtimeSinceStartup;
        }

        void Update()
        {
            float t = Time.realtimeSinceStartup;
            if (_level != null && !_requested && _menuSeenAt >= 0 && t - _menuSeenAt > _delay)
            {
                _requested = true;
                Plugin.Log.LogInfo("PROBE loading " + _level);
                Application.LoadLevel(_level);
            }
            if (_levelLoadedAt >= 0 && !_done && t - _levelLoadedAt > 8f)
            {
                _done = true;
                if (Application.loadedLevelName != _level) Plugin.Log.LogError("PROBE redirected: asked " + _level + ", now in " + Application.loadedLevelName);
                else if (_dump) Dump();
                if (_quit) { Plugin.Log.LogInfo("PROBE quit"); Application.Quit(); }
            }
            if (_level != null && _requested && _levelLoadedAt < 0 && _menuSeenAt >= 0 && t - _menuSeenAt > 90f && !_done)
            {
                _done = true; Plugin.Log.LogError("PROBE timeout: level never loaded");
                if (_quit) Application.Quit();
            }
        }

        static string PathOf(Transform t)
        {
            var parts = new List<string>();
            for (; t != null; t = t.parent) parts.Insert(0, t.name);
            return string.Join("/", parts.ToArray());
        }

        static void DumpTree(StringBuilder sb, Transform t, int depth)
        {
            if (depth > 8) return;
            var comps = new List<string>();
            foreach (Component c in t.GetComponents<Component>())
            {
                if (!c || c is Transform) continue;
                string d = c.GetType().Name;
                var mf = c as MeshFilter; if (mf && mf.sharedMesh) d += "(" + mf.sharedMesh.name + " v" + mf.sharedMesh.vertexCount + ")";
                var mr = c as MeshRenderer; if (mr && mr.sharedMaterial) d += "(" + mr.sharedMaterial.name + "/" + mr.sharedMaterial.shader.name + (mr.sharedMaterial.HasProperty("_Color") ? "/" + mr.sharedMaterial.color : "") + ")";
                comps.Add(d);
            }
            sb.AppendLine(new string(' ', depth * 2 + 2) + t.name + " lp=" + t.localPosition + " ls=" + t.localScale + " [" + string.Join(", ", comps.ToArray()) + "]");
            for (int i = 0; i < t.childCount; i++) DumpTree(sb, t.GetChild(i), depth + 1);
        }

        void Dump()
        {
            var sb = new StringBuilder();
            string lvl = Application.loadedLevelName;
            sb.AppendLine("# scene " + lvl + " (index " + Application.loadedLevel + ")");

            Plugin.Log.LogInfo("PROBE dump step A player");
            var pc = FindObjectOfType(typeof(PlayerController)) as PlayerController;
            sb.AppendLine("player: " + (pc ? PathOf(pc.transform) + " pos=" + pc.transform.position : "none"));
            if (pc)
                foreach (Component c in pc.GetComponents<Component>()) sb.AppendLine("  player component: " + c.GetType().FullName);
            Camera cam = Camera.main;
            sb.AppendLine("main camera: " + (cam ? PathOf(cam.transform) : "none"));

            Plugin.Log.LogInfo("PROBE dump step B census");
            // Script census: which game MonoBehaviour types are live in this scene, and how many.
            var counts = new Dictionary<string, int>();
            var all = FindObjectsOfType(typeof(MonoBehaviour));
            foreach (UnityEngine.Object o in all)
            {
                string n = o.GetType().FullName;
                int v; counts.TryGetValue(n, out v); counts[n] = v + 1;
            }
            var keys = new List<string>(counts.Keys); keys.Sort();
            sb.AppendLine("## MonoBehaviour types (" + keys.Count + " types, " + all.Length + " instances)");
            foreach (var k in keys) sb.AppendLine(counts[k].ToString().PadLeft(5) + " " + k);

            Plugin.Log.LogInfo("PROBE dump step C triggers");
            // Trigger volumes: story beats usually hang off these.
            sb.AppendLine("## trigger colliders");
            int trig = 0;
            foreach (Collider c in FindObjectsOfType(typeof(Collider)))
            {
                if (!c.isTrigger) continue;
                trig++;
                var scripts = new List<string>();
                foreach (MonoBehaviour m in c.GetComponents<MonoBehaviour>()) if (m) scripts.Add(m.GetType().Name);
                sb.AppendLine("  " + PathOf(c.transform) + " [" + string.Join(",", scripts.ToArray()) + "]");
            }
            sb.AppendLine("trigger count: " + trig);

            Plugin.Log.LogInfo("PROBE dump step D paths");
            // Name uniqueness: an object-id scheme by path needs to know how many paths collide.
            var paths = new Dictionary<string, int>(); int dup = 0, total = 0;
            foreach (Transform t in FindObjectsOfType(typeof(Transform)))
            {
                total++; string p = PathOf(t); int v;
                if (paths.TryGetValue(p, out v)) { dup++; paths[p] = v + 1; } else paths[p] = 1;
            }
            sb.AppendLine("## skinned meshes (path | mesh | materials | anim)");
            foreach (SkinnedMeshRenderer r in FindObjectsOfType(typeof(SkinnedMeshRenderer)))
            {
                var mats = new List<string>();
                foreach (Material m in r.sharedMaterials) if (m) mats.Add(m.name + "/" + (m.shader ? m.shader.name : "?") + (m.HasProperty("_Color") ? "/" + m.color : ""));
                Transform root = r.transform.root;
                string anim = (root.GetComponentInChildren<Animator>() ? "Animator" : "") + (root.GetComponentInChildren<Animation>() ? "Animation" : "");
                sb.AppendLine("  " + PathOf(r.transform) + " | " + (r.sharedMesh ? r.sharedMesh.name + " v" + r.sharedMesh.vertexCount : "-") + " | " + string.Join(",", mats.ToArray()) + " | " + anim);
            }
            var humans = new Dictionary<string, int>();
            foreach (MeshRenderer r in FindObjectsOfType(typeof(MeshRenderer)))
            {
                if (!r.sharedMaterial || r.sharedMaterial.name.ToLower().IndexOf("human") < 0) continue;
                var f = r.GetComponent<MeshFilter>();
                string k = (f && f.sharedMesh ? f.sharedMesh.name + " v" + f.sharedMesh.vertexCount : "-") + " | " + r.sharedMaterial.name + " | tex=" + (r.sharedMaterial.mainTexture ? r.sharedMaterial.mainTexture.name : "-") + " | e.g. " + PathOf(r.transform);
                string key = k.Substring(0, k.IndexOf(" | e.g."));
                int v; if (humans.TryGetValue(key, out v)) humans[key] = v + 1; else { humans[key] = 1; humans[key + "##ex"] = 0; sb.AppendLine("  human-ex " + k); }
            }
            sb.AppendLine("## human mesh/material census");
            foreach (var kv in humans) if (!kv.Key.EndsWith("##ex")) sb.AppendLine(kv.Value.ToString().PadLeft(5) + " " + kv.Key);
            if (_tree != null)
            {
                int n = 0;
                foreach (MonoBehaviour m in FindObjectsOfType(typeof(MonoBehaviour)))
                {
                    if (m.GetType().Name != _tree || n++ >= 3) continue;
                    sb.AppendLine("## tree of " + _tree + " #" + n + " at " + PathOf(m.transform));
                    DumpTree(sb, m.transform, 0);
                }
            }
            sb.AppendLine("transforms: " + total + ", duplicate paths: " + dup);

            Plugin.Log.LogInfo("PROBE dump step E write");
            string dir = Path.Combine(BepInEx.Paths.BepInExRootPath, "probe");
            Directory.CreateDirectory(dir);
            string file = Path.Combine(dir, lvl + ".txt");
            File.WriteAllText(file, sb.ToString());
            Plugin.Log.LogInfo("PROBE dump written " + file + " types=" + keys.Count + " triggers=" + trig + " player=" + (pc != null));
        }
    }
}
