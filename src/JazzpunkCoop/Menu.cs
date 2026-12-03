using System;
using UnityEngine;

namespace JazzpunkCoop
{
    // In-game co-op menu (F8 by default): name, host address, port; Host / Join / Disconnect.
    // Values are written back to BepInEx/config/jazzpunk.coop.cfg.
    // Test hooks: -botMenuJoin <s> presses Join <s> seconds after the main menu is up;
    //             -botMenuShot <s> <file> opens the menu and takes a screenshot.
    public class Menu : MonoBehaviour
    {
        public static bool Open;
        string _name, _addr, _port;
        Rect _rect = new Rect(-1, -1, 380, 250);
        static Texture2D _bg;
        float _menuReadyAt = -1, _botJoinAfter = -1, _botShotAfter = -1; string _botShotFile; bool _botJoined, _botShot; float _captureAt = -1, _closeAt = -1;

        void Awake()
        {
            var c = Plugin.I;
            _name = c.PlayerName.Value; _addr = c.HostAddress.Value; _port = c.Port.Value.ToString();
            string[] a = Environment.GetCommandLineArgs();
            for (int i = 0; i < a.Length; i++)
            {
                if (a[i] == "-botMenuJoin" && i + 1 < a.Length) _botJoinAfter = float.Parse(a[i + 1]);
                if (a[i] == "-botMenuShot" && i + 2 < a.Length) { _botShotAfter = float.Parse(a[i + 1]); _botShotFile = a[i + 2]; }
            }
        }

        void Update()
        {
            if (Input.GetKeyDown(Plugin.I.MenuKey.Value)) SetOpen(!Open);
            if (_menuReadyAt < 0 && Coop.I != null && Coop.I.MenuReady) _menuReadyAt = Time.realtimeSinceStartup;
            if (_menuReadyAt < 0) return;
            float t = Time.realtimeSinceStartup - _menuReadyAt;
            if (_botJoinAfter >= 0 && !_botJoined && t >= _botJoinAfter) { _botJoined = true; SetOpen(true); Plugin.Log.LogInfo("COOP bot pressed Join in the menu"); DoJoin(); SetOpen(false); }
            if (_botShotAfter >= 0 && !_botShot && t >= _botShotAfter) { _botShot = true; SetOpen(true); _captureAt = Time.realtimeSinceStartup + 0.5f; }
            // Real-time timers: Invoke uses game time, which is frozen (timeScale 0) on the main menu.
            if (_captureAt > 0 && Time.realtimeSinceStartup >= _captureAt) { _captureAt = -1; Application.CaptureScreenshot(_botShotFile); _closeAt = Time.realtimeSinceStartup + 1f; }
            if (_closeAt > 0 && Time.realtimeSinceStartup >= _closeAt) { _closeAt = -1; SetOpen(false); }
        }


        void SetOpen(bool open)
        {
            Open = open;
            Screen.showCursor = open;
            Screen.lockCursor = !open; // PlayerController re-locks on its own once showCursor is false
        }

        void Remember()
        {
            var c = Plugin.I;
            c.PlayerName.Value = string.IsNullOrEmpty(_name) ? "player" : _name.Trim();
            c.HostAddress.Value = _addr.Trim();
            int p; if (int.TryParse(_port, out p) && p > 0 && p < 65536) c.Port.Value = p;
            Coop.I.Name = c.PlayerName.Value;
            c.Config.Save();
        }

        public void DoHost() { Remember(); Coop.I.StartHost(Plugin.I.Port.Value, Plugin.I.Bind.Value); }
        public void DoJoin() { Remember(); Coop.I.StartJoin(Plugin.I.HostAddress.Value, Plugin.I.Port.Value); }

        void OnGUI()
        {
            if (!Open) return;
            GUI.depth = -10000; // above the game's own OnGUI menus and logo
            // The game's OnGUI code leaves global GUI state changed (fade alpha in GUI.color etc.): reset it.
            GUI.color = Color.white; GUI.backgroundColor = Color.white; GUI.contentColor = Color.white;
            GUI.matrix = Matrix4x4.identity; GUI.enabled = true; GUI.skin = null;
            if (_rect.x < 0) { _rect.x = Screen.width - _rect.width - 20; _rect.y = Screen.height - _rect.height - 20; } // right side: the game's menu is on the left
            if (!_bg) { _bg = new Texture2D(1, 1); _bg.SetPixel(0, 0, new Color(0.08f, 0.08f, 0.1f, 0.97f)); _bg.Apply(); }
            _rect = GUI.Window(0x7a2c, _rect, Draw, "Jazzpunk co-op");
            GUI.BringWindowToFront(0x7a2c);
        }

        void Draw(int id)
        {
            GUI.color = Color.white; GUI.contentColor = Color.white;
            GUI.DrawTexture(new Rect(0, 0, _rect.width, _rect.height), _bg); // inside the window: drawn under its contents
            var coop = Coop.I;
            bool on = coop.Net != null;
            GUILayout.Label("Status: " + coop.Status + (on ? "   players: " + (coop.Remote.Count + 1) : ""));
            GUILayout.BeginHorizontal(); GUILayout.Label("Your name", GUILayout.Width(110)); _name = GUILayout.TextField(_name, 24); GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal(); GUILayout.Label("Host address", GUILayout.Width(110)); _addr = GUILayout.TextField(_addr, 64); GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal(); GUILayout.Label("Port", GUILayout.Width(110)); _port = GUILayout.TextField(_port, 5); GUILayout.EndHorizontal();
            GUILayout.Space(6);
            GUILayout.BeginHorizontal();
            GUI.enabled = !on;
            if (GUILayout.Button("Host")) DoHost();
            if (GUILayout.Button("Join")) DoJoin();
            GUI.enabled = on;
            if (GUILayout.Button("Disconnect")) coop.Stop();
            GUI.enabled = true;
            GUILayout.EndHorizontal();
            GUILayout.Space(4);
            GUILayout.Label("Host: start a level, then press Host; friends join with your address.\nThe host's port must be reachable (router/firewall).");
            if (GUILayout.Button("Close (" + Plugin.I.MenuKey.Value + ")")) SetOpen(false);
            GUI.DragWindow();
        }
    }
}
