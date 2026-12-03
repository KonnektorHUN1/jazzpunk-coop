using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace JazzpunkCoop
{
    // "Multiplayer" entry inside Jazzpunk's own main menu (title screen and pause menu). The game draws our items
    // itself: we only swap MainMenu._titleArr, so font, colours, highlight, mouse/keyboard/gamepad navigation and
    // sounds are the game's own. Selections are caught in a SelectMenuItem prefix.
    //
    // Test hook: -botMP "Multiplayer|Join by IP|@addr=127.0.0.1|Connect" selects items by text (or sets the address
    // field) one step per second once the main menu is up; -botMPShot <step> <file> screenshots after that step.
    public static class MultiplayerMenu
    {
        public const string Entry = "Multiplayer";
        enum Page { None, Root, JoinIp, Invite }
        static Page _page = Page.None;
        static string[] _returnArr;        // the game's list to go back to
        static string[] _items;            // what we put in _titleArr
        static string _addr, _port;
        static int _editing = -1;          // 0 = address, 1 = port
        static int _friendPage;
        static readonly List<KeyValuePair<string, ulong>> _friendItems = new List<KeyValuePair<string, ulong>>();
        public static string Feedback = "";

        static Traverse T(MainMenu m) { return Traverse.Create(m); }
        static string[] Titles(MainMenu m) { return T(m).Field("_titleArr").GetValue<string[]>(); }
        static void SetTitles(MainMenu m, string[] a) { T(m).Field("_titleArr").SetValue(a); T(m).Field("_selectedIndexNum").SetValue(0); }

        static string[] WithEntry(string[] arr)
        {
            if (arr == null || Array.IndexOf(arr, Entry) >= 0) return arr;
            var l = new List<string>(arr);
            int at = l.IndexOf("Options"); if (at < 0) at = l.Count;
            l.Insert(at, Entry);
            return l.ToArray();
        }

        // Called every MainMenu.OnGUI: put "Multiplayer" into the game's lists and the current one, and redraw our page.
        public static void BeforeGui(MainMenu m)
        {
            var t = T(m);
            var begin = t.Field("_titleBeginArr").GetValue<string[]>();
            var full = t.Field("_titleFullArr").GetValue<string[]>();
            var nb = WithEntry(begin); var nf = WithEntry(full);
            if (nb != begin) t.Field("_titleBeginArr").SetValue(nb);
            if (nf != full) t.Field("_titleFullArr").SetValue(nf);
            var cur = Titles(m);
            if (_page == Page.None)
            {
                // The game also builds trimmed copies (e.g. without "Load" when there are no saves): patch whatever
                // top-level list is showing.
                if (cur != null && Array.IndexOf(cur, Entry) < 0 && Array.IndexOf(cur, "Options") >= 0
                    && (Array.IndexOf(cur, "Start New Game") >= 0 || Array.IndexOf(cur, "Continue") >= 0))
                    t.Field("_titleArr").SetValue(WithEntry(cur));
                return;
            }
            if (cur != _items) { _page = Page.None; _editing = -1; return; } // the game switched lists (menu closed/reopened)
            Build();
            Array.Copy(_items, cur, Math.Min(cur.Length, _items.Length)); // live text (status, typed address) in the same array
            if (_items.Length != cur.Length) { t.Field("_titleArr").SetValue(_items); }
        }

        static List<string> PlayerLines(Coop coop)
        {
            var ids = new List<int>(coop.Names.Keys);
            if (!ids.Contains(coop.Net.LocalId) && coop.Net.LocalId >= 0) ids.Add(coop.Net.LocalId);
            ids.Sort();
            var l = new List<string>();
            if (coop.Net.LocalId < 0) { l.Add("Connecting..."); return l; }
            foreach (int id in ids)
            {
                string n; if (!coop.Names.TryGetValue(id, out n)) n = id == coop.Net.LocalId ? coop.Name : "player " + id;
                string tag = id == 0 ? " (host)" : "";
                if (id == coop.Net.LocalId) tag += " (you)";
                l.Add(n + tag);
            }
            return l;
        }

        static string Caret { get { return ((int)(Time.realtimeSinceStartup * 2) % 2 == 0) ? "_" : " "; } }

        static void Build()
        {
            var coop = Coop.I; bool on = coop.Net != null; var l = new List<string>();
            switch (_page)
            {
                case Page.Root:
                    if (!on)
                    {
                        l.Add("Host Game"); l.Add("Join by IP");
                        if (Feedback.Length > 0) l.Add(Feedback);
                    }
                    else
                    {
                        // Everyone in the session, by (Steam) name: host first, then by id.
                        var actions = new List<string>();
                        if (coop.Net.IsHost && SteamLobby.Available) actions.Add("Invite Steam Friends");
                        actions.Add(coop.Net.IsHost ? "Stop Hosting" : "Disconnect");
                        var players = PlayerLines(coop);
                        int room = 7 - actions.Count - 1; // keep the actions and Back
                        if (players.Count > room) { players = players.GetRange(0, room - 1); players.Add("+" + (PlayerLines(coop).Count - (room - 1)) + " more"); }
                        l.AddRange(players); l.AddRange(actions);
                        if (Feedback.Length > 0 && l.Count < 6 && !Feedback.StartsWith("Connect")) l.Add(Feedback);
                    }
                    l.Add("Back");
                    break;
                case Page.JoinIp:
                    l.Add("Address: " + _addr + (_editing == 0 ? Caret : ""));
                    l.Add("Port: " + _port + (_editing == 1 ? Caret : ""));
                    l.Add("Connect");
                    if (Feedback.Length > 0) l.Add(Feedback);
                    l.Add("Back");
                    break;
                case Page.Invite:
                    _friendItems.Clear();
                    l.Add("Open Steam Overlay");
                    var friends = SteamLobby.OnlineFriends();
                    int per = 3, start = _friendPage * per;
                    if (start >= friends.Count) { _friendPage = 0; start = 0; }
                    for (int i = start; i < friends.Count && i < start + per; i++)
                    {
                        string label = "Invite " + friends[i].Key;
                        _friendItems.Add(new KeyValuePair<string, ulong>(label, friends[i].Value));
                        l.Add(label);
                    }
                    if (friends.Count > per) l.Add("More Friends");
                    if (Feedback.Length > 0) l.Add(Feedback);
                    l.Add("Back");
                    break;
            }
            while (l.Count > 7) l.RemoveAt(l.Count - 2); // the menu animates 7 slots; keep Back
            if (_items == null || _items.Length != l.Count) _items = l.ToArray();
            else for (int i = 0; i < l.Count; i++) _items[i] = l[i];
        }

        static void Show(MainMenu m, Page p)
        {
            if (_page == Page.None) _returnArr = Titles(m);
            _page = p; _editing = -1; Feedback = "";
            _items = null; Build();
            SetTitles(m, _items);
            NecroSoundManager.PlaySnd("sfx/guiSwitch");
        }

        static void Close(MainMenu m)
        {
            _page = Page.None; _editing = -1; Feedback = "";
            SetTitles(m, _returnArr);
            NecroSoundManager.PlaySnd("sfx/guiSwitch");
        }

        // SelectMenuItem prefix: true = let the game handle it.
        public static bool Select(MainMenu m, int index)
        {
            var cur = Titles(m);
            if (cur == null || index < 0 || index >= cur.Length) return true;
            string item = cur[index];
            if (_page == Page.None) { if (item == Entry) { Show(m, Page.Root); return false; } return true; }
            if (_editing >= 0) return false; // Enter while typing is handled in Tick
            var coop = Coop.I; var cfg = Plugin.I;
            if (item == "Back") { if (_page == Page.Root) Close(m); else Show(m, Page.Root); return false; }
            switch (_page)
            {
                case Page.Root:
                    if (item == "Host Game")
                    {
                        if (coop.StartHost(cfg.Port.Value, cfg.Bind.Value))
                        {
                            Feedback = SteamLobby.Available ? "Creating Steam lobby..." : "Hosting on port " + cfg.Port.Value;
                            SteamLobby.HostLobby();
                        }
                        else Feedback = coop.Status;
                    }
                    else if (item == "Join by IP") { _addr = cfg.HostAddress.Value; _port = cfg.Port.Value.ToString(); Show(m, Page.JoinIp); }
                    else if (item == "Invite Steam Friends") { Show(m, Page.Invite); }
                    else if (item == "Stop Hosting" || item == "Disconnect") { SteamLobby.Leave(); coop.Stop(); Feedback = ""; }
                    break;
                case Page.JoinIp:
                    if (item.StartsWith("Address:")) { _editing = 0; Lock(m, true); }
                    else if (item.StartsWith("Port:")) { _editing = 1; Lock(m, true); }
                    else if (item == "Connect")
                    {
                        int p; if (!int.TryParse(_port, out p)) p = cfg.Port.Value;
                        cfg.HostAddress.Value = _addr.Trim(); cfg.Port.Value = p; cfg.Config.Save();
                        Feedback = coop.StartJoin(_addr.Trim(), p) ? "Connecting to " + _addr.Trim() + "..." : coop.Status;
                        if (coop.Net != null) Show(m, Page.Root);
                    }
                    break;
                case Page.Invite:
                    if (item == "Open Steam Overlay") Feedback = SteamLobby.OpenInviteOverlay() ? "Overlay opened" : "Overlay unavailable - pick a friend below";
                    else if (item == "More Friends") _friendPage++;
                    else foreach (var f in _friendItems) if (f.Key == item) Feedback = SteamLobby.Invite(f.Value) ? "Invite sent" : "Invite failed";
                    break;
            }
            NecroSoundManager.PlaySnd("sfx/guiSwitch");
            return false;
        }

        static void Lock(MainMenu m, bool on) { T(m).Field("_lockdownBln").SetValue(on); }

        // Typing for the IP page (the game's menu input is locked meanwhile).
        public static void Tick(MainMenu m)
        {
            if (_editing < 0 || m == null) return;
            foreach (char c in Input.inputString)
            {
                if (c == '\b') { if (_editing == 0 && _addr.Length > 0) _addr = _addr.Substring(0, _addr.Length - 1); if (_editing == 1 && _port.Length > 0) _port = _port.Substring(0, _port.Length - 1); }
                else if (c == '\n' || c == '\r') { _editing = -1; Lock(m, false); }
                else if (_editing == 0 && (char.IsLetterOrDigit(c) || c == '.' || c == '-' || c == ':') && _addr.Length < 64) _addr += c;
                else if (_editing == 1 && char.IsDigit(c) && _port.Length < 5) _port += c;
            }
            if (Input.GetKeyDown(KeyCode.Escape)) { _editing = -1; Lock(m, false); }
        }

        // ---- test bot -------------------------------------------------------------------------------------------
        static string[] _botSteps; static int _botStep; static float _botNext = -1; static int _shotStep = -1; static string _shotFile;
        static float _shotAt = -1;

        public static void InitBot()
        {
            string[] a = Environment.GetCommandLineArgs();
            for (int i = 0; i < a.Length - 1; i++)
            {
                if (a[i] == "-botMP") _botSteps = a[i + 1].Split('|');
                if (a[i] == "-botMPShot" && i + 2 < a.Length) { _shotStep = int.Parse(a[i + 1]); _shotFile = a[i + 2]; }
            }
        }

        // Never log Steam friends' names or the player's own persona name.
        static string Redacted(string[] cur)
        {
            if (cur == null) return "";
            var l = new List<string>();
            foreach (var x in cur)
            {
                if (x.StartsWith("Invite ") && x != "Invite Steam Friends") l.Add("Invite <friend>");
                else if (x.EndsWith("(host)") || x.EndsWith("(you)") || x.EndsWith("(host) (you)")) l.Add("<player>" + x.Substring(x.IndexOf(" (")));
                else l.Add(x);
            }
            return string.Join(", ", l.ToArray());
        }

        public static void BotTick(MainMenu m)
        {
            if (_shotAt > 0 && Time.realtimeSinceStartup >= _shotAt) { _shotAt = -1; Application.CaptureScreenshot(_shotFile); Plugin.Log.LogInfo("MPBOT screenshot " + _shotFile); }
            if (_botSteps == null || _botStep >= _botSteps.Length || m == null) return;
            if (_botNext < 0) { _botNext = Time.realtimeSinceStartup + 3f; if (_shotStep == 0) _shotAt = Time.realtimeSinceStartup + 2.4f; return; }
            if (Time.realtimeSinceStartup < _botNext) return;
            _botNext = Time.realtimeSinceStartup + 1.2f;
            string s = _botSteps[_botStep++];
            if (s.StartsWith("@wait=")) { _botNext = Time.realtimeSinceStartup + float.Parse(s.Substring(6)); }
            else if (s == "@toggle") { m.SendMessage("ToggleMenu", SendMessageOptions.DontRequireReceiver); Plugin.Log.LogInfo("MPBOT toggled the game menu"); }
            else if (s.StartsWith("@addr=")) { _addr = s.Substring(6); Plugin.Log.LogInfo("MPBOT set address " + _addr); }
            else if (s.StartsWith("@port=")) { _port = s.Substring(6); }
            else
            {
                var cur = Titles(m); int idx = cur == null ? -1 : Array.IndexOf(cur, s);
                Plugin.Log.LogInfo("MPBOT select '" + s + "' -> index " + idx + " in [" + Redacted(cur) + "]");
                if (idx >= 0) Traverse.Create(m).Method("SelectMenuItem", new[] { typeof(int) }).GetValue(idx);
            }
            if (_botStep == _shotStep) _shotAt = Time.realtimeSinceStartup + 0.6f;
        }
    }

    [HarmonyPatch(typeof(MainMenu), "OnGUI")]
    static class MainMenuOnGuiPatch
    {
        static void Prefix(MainMenu __instance) { MultiplayerMenu.BeforeGui(__instance); }
    }

    [HarmonyPatch(typeof(MainMenu), "SelectMenuItem")]
    static class MainMenuSelectPatch
    {
        static bool Prefix(MainMenu __instance, int indexNum) { return MultiplayerMenu.Select(__instance, indexNum); }
    }

    [HarmonyPatch(typeof(MainMenu), "Update")]
    static class MainMenuUpdatePatch
    {
        static void Postfix(MainMenu __instance) { MultiplayerMenu.Tick(__instance); MultiplayerMenu.BotTick(__instance); }
    }
}
