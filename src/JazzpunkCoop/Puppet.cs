using System;
using System.IO;
using UnityEngine;

namespace JazzpunkCoop
{
    // The game's basic black human NPC (mesh "polymsh2", 376 verts, material "Human_NPC_01-human_white_tie_01").
    // Taken from the player's own game: kept alive in-session by a hidden template, and cached to
    // BepInEx/cache/coop_human_model.bin so levels without that NPC can still show it.
    public static class HumanModel
    {
        const string MeshName = "polymsh2"; const int MeshVerts = 376; const string MatPrefix = "Human_NPC_01-human_white_tie_01";
        static GameObject _template;
        public static string Kind = "none";
        static string CachePath { get { return Path.Combine(Path.Combine(BepInEx.Paths.BepInExRootPath, "cache"), "coop_human_model.bin"); } }

        public static GameObject Template
        {
            get
            {
                if (!_template) TryHarvest();
                if (!_template) TryLoadCache();
                return _template;
            }
        }

        public static void TryHarvest()
        {
            if (_template && Kind == "harvested") return;
            foreach (MeshFilter f in UnityEngine.Object.FindObjectsOfType(typeof(MeshFilter)))
            {
                var m = f.sharedMesh; var r = f.GetComponent<MeshRenderer>();
                if (!m || m.name != MeshName || m.vertexCount != MeshVerts || !r || !r.sharedMaterial || !r.sharedMaterial.name.StartsWith(MatPrefix)) continue;
                SetTemplate(m, r.sharedMaterial, "harvested");
                Plugin.Log.LogInfo("COOP human model harvested from " + f.name + " bounds=" + m.bounds);
                if (!File.Exists(CachePath)) WriteCache(m, r.sharedMaterial);
                return;
            }
        }

        static void SetTemplate(Mesh mesh, Material mat, string kind)
        {
            if (_template) UnityEngine.Object.Destroy(_template);
            _template = new GameObject("coop_human_template");
            UnityEngine.Object.DontDestroyOnLoad(_template);
            _template.AddComponent<MeshFilter>().sharedMesh = mesh;
            _template.AddComponent<MeshRenderer>().sharedMaterial = mat;
            _template.SetActive(false);
            Kind = kind;
        }

        static void WriteCache(Mesh m, Material mat)
        {
            try
            {
                Vector3[] v = m.vertices; Vector3[] n = m.normals; Vector2[] uv = m.uv; int[] tri = m.triangles;
                byte[] png = new byte[0];
                var tex = mat.mainTexture as Texture2D;
                if (tex)
                {
                    // Game textures are not CPU-readable: copy through a RenderTexture.
                    var rt = RenderTexture.GetTemporary(tex.width, tex.height, 0);
                    Graphics.Blit(tex, rt);
                    var prev = RenderTexture.active; RenderTexture.active = rt;
                    var copy = new Texture2D(tex.width, tex.height, TextureFormat.RGB24, false);
                    copy.ReadPixels(new Rect(0, 0, tex.width, tex.height), 0, 0); copy.Apply();
                    RenderTexture.active = prev; RenderTexture.ReleaseTemporary(rt);
                    png = copy.EncodeToPNG();
                }
                Directory.CreateDirectory(Path.GetDirectoryName(CachePath));
                using (var w = new BinaryWriter(File.Create(CachePath)))
                {
                    w.Write("JPCOOPHUMAN1"); w.Write(mat.shader.name);
                    Color c = mat.HasProperty("_Color") ? mat.color : Color.white; w.Write(c.r); w.Write(c.g); w.Write(c.b); w.Write(c.a);
                    w.Write(v.Length); foreach (var x in v) { w.Write(x.x); w.Write(x.y); w.Write(x.z); }
                    w.Write(n.Length); foreach (var x in n) { w.Write(x.x); w.Write(x.y); w.Write(x.z); }
                    w.Write(uv.Length); foreach (var x in uv) { w.Write(x.x); w.Write(x.y); }
                    w.Write(tri.Length); foreach (var x in tri) w.Write(x);
                    w.Write(png.Length); w.Write(png);
                }
                Plugin.Log.LogInfo("COOP human model cached: " + v.Length + " verts, " + tri.Length / 3 + " tris, png " + png.Length + " bytes");
            }
            catch (Exception e) { Plugin.Log.LogWarning("COOP could not cache human model: " + e.Message); }
        }

        static void TryLoadCache()
        {
            if (!File.Exists(CachePath)) return;
            try
            {
                using (var r = new BinaryReader(File.OpenRead(CachePath)))
                {
                    if (r.ReadString() != "JPCOOPHUMAN1") return;
                    string shader = r.ReadString();
                    var c = new Color(r.ReadSingle(), r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
                    var v = new Vector3[r.ReadInt32()]; for (int i = 0; i < v.Length; i++) v[i] = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
                    var n = new Vector3[r.ReadInt32()]; for (int i = 0; i < n.Length; i++) n[i] = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
                    var uv = new Vector2[r.ReadInt32()]; for (int i = 0; i < uv.Length; i++) uv[i] = new Vector2(r.ReadSingle(), r.ReadSingle());
                    var tri = new int[r.ReadInt32()]; for (int i = 0; i < tri.Length; i++) tri[i] = r.ReadInt32();
                    byte[] png = r.ReadBytes(r.ReadInt32());
                    var mesh = new Mesh();
                    mesh.name = MeshName + "_cached";
                    mesh.vertices = v;
                    if (n.Length == v.Length) mesh.normals = n;
                    if (uv.Length == v.Length) mesh.uv = uv;
                    mesh.triangles = tri;
                    if (n.Length != v.Length) mesh.RecalculateNormals();
                    mesh.RecalculateBounds();
                    Shader sh = Shader.Find(shader);
                    if (!sh) sh = Shader.Find("Diffuse");
                    if (!sh) sh = Shader.Find("VertexLit");
                    var mat = new Material(sh);
                    mat.name = MatPrefix + "_cached";
                    if (mat.HasProperty("_Color")) mat.color = c;
                    if (png.Length > 0) { var tex = new Texture2D(2, 2); tex.LoadImage(png); mat.mainTexture = tex; }
                    SetTemplate(mesh, mat, "cached");
                    Plugin.Log.LogInfo("COOP human model loaded from cache (shader " + sh.name + ")");
                }
            }
            catch (Exception e) { Plugin.Log.LogWarning("COOP bad model cache: " + e.Message); }
        }
    }

    public class Puppet : MonoBehaviour
    {
        public int Id; public string Kind;
        public static Camera FaceCam; // test bot override for the name tag
        Vector3 _target; float _yaw; bool _hasTarget;
        float _feetToPivot; // vertical offset from the remote player's transform position to the puppet pivot

        public static Puppet Create(int id, string name)
        {
            GameObject go;
            var tpl = HumanModel.Template;
            if (tpl) { go = (GameObject)Instantiate(tpl); go.SetActive(true); }
            else
            {
                // Fallback until the model has been seen once: a dark capsule.
                go = GameObject.CreatePrimitive(PrimitiveType.Capsule);
                Destroy(go.GetComponent<Collider>());
                go.renderer.material.color = Color.black;
            }
            go.name = "coop_player_" + id;
            var p = go.AddComponent<Puppet>();
            p.Id = id; p.Kind = tpl ? HumanModel.Kind : "capsule";

            // Feet alignment: everyone uses the same CharacterController, so put the mesh bottom on the remote player's feet.
            var mf = go.GetComponent<MeshFilter>();
            float meshBottom = (mf && mf.sharedMesh) ? mf.sharedMesh.bounds.min.y * go.transform.localScale.y : -1f;
            float meshTop = (mf && mf.sharedMesh) ? mf.sharedMesh.bounds.max.y * go.transform.localScale.y : 1f;
            var local = Coop.I.LocalPlayer;
            var cc = local ? local.GetComponent<CharacterController>() : null;
            float feet = cc ? (cc.center.y - cc.height * 0.5f) * local.transform.lossyScale.y : -1f;
            p._feetToPivot = feet - meshBottom;

            var tag = new GameObject("name");
            tag.transform.parent = go.transform;
            tag.transform.localPosition = new Vector3(0, meshTop + 0.35f, 0);
            var tm = tag.AddComponent<TextMesh>();
            tm.text = name; tm.characterSize = 0.06f; tm.fontSize = 48; tm.anchor = TextAnchor.LowerCenter;
            tm.font = (Font)Resources.GetBuiltinResource(typeof(Font), "Arial.ttf");
            tag.GetComponent<MeshRenderer>().sharedMaterial = tm.font.material;
            Plugin.Log.LogInfo("COOP puppet " + id + " created kind=" + p.Kind + " feetToPivot=" + p._feetToPivot + " meshBottom=" + meshBottom + " feet=" + feet);
            return p;
        }

        public void SetName(string n)
        {
            var tag = transform.Find("name");
            if (tag) tag.GetComponent<TextMesh>().text = n;
        }

        public Vector3 ShownPlayerPos { get { return transform.position - new Vector3(0, _feetToPivot, 0); } }

        public void SetTarget(PlayerState s)
        {
            _target = s.Pos + new Vector3(0, _feetToPivot, 0); _yaw = s.Yaw;
            if (!_hasTarget) { transform.position = _target; _hasTarget = true; }
        }

        void Update()
        {
            if (!_hasTarget) return;
            float k = 1f - Mathf.Exp(-15f * Time.deltaTime);
            transform.position = Vector3.Lerp(transform.position, _target, k);
            transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.Euler(0, _yaw, 0), k);
            var tag = transform.Find("name"); var cam = FaceCam ? FaceCam : Camera.main;
            if (tag && cam) tag.rotation = Quaternion.LookRotation(tag.position - cam.transform.position);
        }
    }
}
