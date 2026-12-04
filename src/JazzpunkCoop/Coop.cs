using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace JazzpunkCoop
{
    public class PlayerState
    {
        public int Id; public string Level = ""; public Vector3 Pos; public float Yaw, Pitch; public float ReceivedAt;
    }

    // Session: host-authoritative level, everyone sends own transform at 20 Hz, host relays.
    public class Coop : MonoBehaviour
    {
        public static Coop I;
        public Net Net;
        public string Name = "player";
        public bool MenuReady;
        public Bot Bot;
        public readonly Dictionary<int, PlayerState> Remote = new Dictionary<int, PlayerState>();
        public readonly Dictionary<int, Puppet> Puppets = new Dictionary<int, Puppet>();
        public readonly Dictionary<int, string> Names = new Dictionary<int, string>();
        string _hostLevel; // client: level the host is in
        bool _awaitingSnapshot; // client: host said a snapshot follows the Welcome
        public float SnapshotDoneAt = -1;
        bool _offsetPending; float _offsetUntil;
        float _resendAt = -1; // host: resend snapshot after loading a save
        public string HostLevel { get { return _hostLevel; } }
        public bool AwaitingSnapshot { get { return _awaitingSnapshot; } }
        float _nextSend;
        PlayerController _pc; Camera _cam;
        const float SendInterval = 0.05f;

        void Awake()
        {
            I = this;
            var cfg = Plugin.I;
            string mode = cfg.Mode.Value, addr = cfg.HostAddress.Value, bind = cfg.Bind.Value;
            int port = cfg.Port.Value; Name = cfg.PlayerName.Value;
            // Command-line arguments (test bots) override the config file.
            string[] a = Environment.GetCommandLineArgs();
            for (int i = 0; i < a.Length; i++)
            {
                if (a[i] == "-coopNoReplay") Interactions.NoReplay = true;
                if (a[i] == "-coopNoSnapshot") Snapshot.NoSnapshot = true;
                if (a[i] == "-coopNoStory") StorySync.Disabled = true;
                if (a[i] == "-coopOff") mode = "Off";
                if (i + 1 >= a.Length) continue;
                if (a[i] == "-coopHost") { mode = "Host"; port = int.Parse(a[i + 1]); }
                if (a[i] == "-coopJoin") { mode = "Join"; int c = a[i + 1].LastIndexOf(':'); addr = a[i + 1].Substring(0, c); port = int.Parse(a[i + 1].Substring(c + 1)); }
                if (a[i] == "-coopName") { Name = a[i + 1]; _nameFromArgs = true; }
                if (a[i] == "-coopBind") bind = a[i + 1];
            }
            if (mode == "Host") StartHost(port, bind);
            else if (mode == "Join") StartJoin(addr, port);
            else Plugin.Log.LogInfo("COOP off at start (F8 opens the co-op menu)");
        }

        public string Status = "offline";
        bool _nameFromArgs;

        // Steam persona name when Steam is up (it is not yet when the plugin loads), else the config name.
        // An explicit -coopName (test bots) wins.
        void ResolveName()
        {
            if (_nameFromArgs) return;
            string steam = SteamLobby.PersonaName();
            Name = !string.IsNullOrEmpty(steam) ? steam : Plugin.I.PlayerName.Value;
        }

        public bool StartHost(int port, string bind)
        {
            Stop();
            try
            {
                ResolveName();
                Net = new Net(); Net.Host(port, bind); Names[0] = Name;
                Status = "hosting on port " + port;
                Plugin.Log.LogInfo("COOP hosting on " + port + (string.IsNullOrEmpty(bind) ? "" : " (" + bind + ")"));
                return true;
            }
            catch (Exception e) { Status = "host failed: " + e.Message; Plugin.Log.LogError("COOP " + Status); Net = null; return false; }
        }

        public bool StartJoin(string addr, int port)
        {
            Stop();
            if (string.IsNullOrEmpty(addr)) { Status = "join: no host address"; return false; }
            try
            {
                ResolveName();
                Net = new Net(); Net.Join(addr, port, Name);
                Status = "connected to " + addr + ":" + port;
                Plugin.Log.LogInfo("COOP joining " + addr + ":" + port);
                return true;
            }
            catch (Exception e) { Status = "join failed: " + e.Message; Plugin.Log.LogError("COOP " + Status); Net = null; return false; }
        }

        public bool StartJoinSteam(ulong hostSteamId)
        {
            Stop();
            ResolveName();
            Net = new Net(); Net.JoinSteam(hostSteamId, Name);
            Status = "connected via Steam";
            Plugin.Log.LogInfo("COOP joining Steam host " + hostSteamId);
            return true;
        }

        float _nextPing;

        public void Stop()
        {
            if (Net == null) return;
            Net.Close(); Net = null;
            foreach (var p in Puppets.Values) if (p) Destroy(p.gameObject);
            Puppets.Clear(); Remote.Clear(); Names.Clear();
            _hostLevel = null; _awaitingSnapshot = false;
            Status = "offline";
            Plugin.Log.LogInfo("COOP stopped");
        }

        void OnApplicationQuit() { if (Net != null) Net.Close(); }

        void OnLevelWasLoaded(int idx)
        {
            _pc = null; _cam = null;
            ObjectId.OnLevelLoaded();
            HumanModel.TryHarvest();
            foreach (var p in Puppets.Values) if (p) Destroy(p.gameObject);
            Puppets.Clear();
            if (Net != null && Net.IsHost)
            {
                SendLevel();
                if (Snapshot.HostSavingForLoad) { Snapshot.HostSavingForLoad = false; _resendAt = Time.realtimeSinceStartup + 3f; }
            }
            Snapshot.OnLevelLoaded();
            StorySync.OnLevelLoaded();
        }

        public void SnapshotDone(string level)
        {
            _awaitingSnapshot = false; _hostLevel = level; SnapshotDoneAt = Time.realtimeSinceStartup;
            _offsetPending = true; _offsetUntil = Time.realtimeSinceStartup + 15f;
        }

        // After loading the host's save we stand where the host stood: step aside.
        void OffsetFromHost()
        {
            if (!_offsetPending || Snapshot.ClientApplying || Application.isLoadingLevel) return;
            if (Time.realtimeSinceStartup > _offsetUntil) { _offsetPending = false; return; }
            var pc = LocalPlayer; PlayerState host;
            if (!pc || !Remote.TryGetValue(0, out host) || host.Level != Application.loadedLevelName) return;
            _offsetPending = false;
            Vector3 d = pc.transform.position - host.Pos; d.y = 0;
            if (d.magnitude >= 1f) return;
            // Only step onto real floor: the Director level, for one, has no floor 1.6 m behind the spawn.
            foreach (var off in new[] { new Vector3(0.8f, 0, -1.4f), new Vector3(-0.8f, 0, -1.4f), new Vector3(1.4f, 0, 0), new Vector3(-1.4f, 0, 0), new Vector3(0, 0, 1.4f) })
            {
                Vector3 back = Quaternion.Euler(0, host.Yaw, 0) * off;
                float floorY;
                if (!GroundBelow(host.Pos + back, out floorY) || Mathf.Abs(floorY - GroundOr(host.Pos)) > 0.6f) continue;
                pc.transform.position = host.Pos + back;
                Plugin.Log.LogInfo("COOP stepped aside from host after snapshot (" + back.magnitude.ToString("F2") + " m)");
                return;
            }
            Plugin.Log.LogInfo("COOP no floor next to host: not stepping aside (push-apart separates us)");
        }

        // First non-trigger collider below p (from 1 m above, up to 3 m down).
        static bool GroundBelow(Vector3 p, out float y)
        {
            y = 0; float best = float.MaxValue; bool found = false;
            foreach (var h in Physics.RaycastAll(p + Vector3.up, Vector3.down, 4f))
            {
                if (h.collider.isTrigger || h.collider is CharacterController) continue;
                if (h.distance < best) { best = h.distance; y = h.point.y; found = true; }
            }
            return found;
        }
        static float GroundOr(Vector3 p) { float y; return GroundBelow(p, out y) ? y : p.y - 1f; }

        // Fell out of the world (falling 5 s and 30 m below a teammate in this level): go to that teammate.
        float _airSince = -1;
        void FallRescue()
        {
            var pc = LocalPlayer; if (!pc || Snapshot.ClientApplying || Application.isLoadingLevel) { _airSince = -1; return; }
            var cc = pc.GetComponent<CharacterController>(); if (!cc || !cc.enabled) { _airSince = -1; return; }
            if (cc.isGrounded) { _airSince = -1; return; }
            if (_airSince < 0) { _airSince = Time.realtimeSinceStartup; return; }
            if (Time.realtimeSinceStartup - _airSince < 5f) return;
            foreach (var s in Remote.Values)
            {
                if (s.Level != Application.loadedLevelName || s.Pos.y < pc.transform.position.y + 30f) continue;
                pc.transform.position = s.Pos + Quaternion.Euler(0, s.Yaw, 0) * new Vector3(0, 0.2f, -1f);
                _airSince = -1;
                Plugin.Log.LogWarning("COOP fell out of the world: moved next to player " + s.Id);
                return;
            }
        }

        void SendNames()
        {
            var copy = new Dictionary<int, string>(Names);
            Net.Broadcast(Net.Build(MsgType.Names, w => { w.Write(copy.Count); foreach (var kv in copy) { w.Write(kv.Key); w.Write(kv.Value); } }), -1);
        }

        void SendLevel()
        {
            string lvl = Application.loadedLevelName;
            Net.Broadcast(Net.Build(MsgType.Level, w => w.Write(lvl)), -1);
            Plugin.Log.LogInfo("COOP host level -> " + lvl);
        }

        void Update()
        {
            SteamLobby.Tick();
            if (Net == null) return;
            if (Time.realtimeSinceStartup >= _nextPing) { _nextPing = Time.realtimeSinceStartup + 1f; Net.Broadcast(Net.Build(MsgType.Ping, null), -1); Net.CheckSteamTimeouts(); }
            foreach (var m in Net.Drain()) { Handle(m); if (Net == null) break; }
            if (Net == null) return; // stopped while handling (lost the host)
            Snapshot.Tick();
            if (!Net.IsHost && Snapshot.Pending != null && MenuReady && !Application.isLoadingLevel) Snapshot.ApplyPending();
            if (Net.IsHost && _resendAt >= 0 && Time.realtimeSinceStartup >= _resendAt) { _resendAt = -1; Snapshot.Send(null); }
            OffsetFromHost();
            StorySync.Tick(this);

            // Client: follow the host's level once the game has booted to the menu.
            if (!Net.IsHost && MenuReady && !_awaitingSnapshot && !Snapshot.ClientApplying && Snapshot.Pending == null && _hostLevel != null && _hostLevel != Application.loadedLevelName && !Application.isLoadingLevel)
            {
                Plugin.Log.LogInfo("COOP following host to " + _hostLevel);
                LevelSync.AllowLocalLoad = true;
                try { Application.LoadLevel(_hostLevel); } finally { LevelSync.AllowLocalLoad = false; }
            }

            if (Time.realtimeSinceStartup >= _nextSend && Net.LocalId >= 0)
            {
                _nextSend = Time.realtimeSinceStartup + SendInterval;
                var st = LocalState();
                if (st != null) Net.Broadcast(EncodeState(st), -1);
            }
            UpdatePuppets();
            PushApart();
            FallRescue();
        }

        // Players can't stand inside each other: push the local player out of any puppet, through the game's own
        // CharacterController (so walls still block). No physics collider on puppets: nothing for triggers to see.
        const float PersonalSpace = 0.6f;
        void PushApart()
        {
            if (!Plugin.I.PlayerCollision.Value || Snapshot.ClientApplying || _offsetPending) return;
            var pc = LocalPlayer; if (!pc) return;
            var cc = pc.GetComponent<CharacterController>(); if (!cc || !cc.enabled) return;
            Vector3 me = pc.transform.position;
            foreach (var p in Puppets.Values)
            {
                if (!p || !p.gameObject.activeSelf) continue;
                Vector3 other = p.ShownPlayerPos;
                if (Mathf.Abs(other.y - me.y) > 1.5f) continue;
                Vector3 d = me - other; d.y = 0;
                float dist = d.magnitude;
                if (dist >= PersonalSpace) continue;
                if (dist < 0.01f) d = (pc.transform.position.x + p.Id) % 2 < 1 ? Vector3.right : Vector3.left; // exactly on top: pick a side
                float push = Mathf.Min(PersonalSpace - dist, 4f * Time.deltaTime); // at most 4 m/s
                cc.Move(d.normalized * push);
            }
        }

        public PlayerController LocalPlayer
        {
            get { if (!_pc) { _pc = FindObjectOfType(typeof(PlayerController)) as PlayerController; _cam = Camera.main; } return _pc; }
        }

        public PlayerState LocalState()
        {
            var pc = LocalPlayer;
            if (!pc) return null;
            var t = pc.transform;
            return new PlayerState
            {
                Id = Net.LocalId, Level = Application.loadedLevelName, Pos = t.position, Yaw = t.eulerAngles.y,
                Pitch = _cam ? _cam.transform.localEulerAngles.x : 0f
            };
        }

        static byte[] EncodeState(PlayerState s)
        {
            return Net.Build(MsgType.State, w =>
            {
                w.Write(s.Id); w.Write(s.Level);
                w.Write(s.Pos.x); w.Write(s.Pos.y); w.Write(s.Pos.z); w.Write(s.Yaw); w.Write(s.Pitch);
            });
        }

        void Handle(Msg m)
        {
            var r = new BinaryReader(new MemoryStream(m.Body));
            switch (m.Type)
            {
                case MsgType.Hello:
                    if (!Net.IsHost) break;
                    {
                        string n = r.ReadString();
                        var who = Net.FindClient(m.From);
                        if (who != null && who.SteamId != 0) { string sn = SteamLobby.FriendName(who.SteamId); if (!string.IsNullOrEmpty(sn)) n = sn; } // Steam peers: name from Steam
                        Names[m.From] = n;
                        var peer = Net.FindClient(m.From);
                        string lvl = Application.loadedLevelName;
                        int id = m.From;
                        bool snap = Snapshot.CanMake;
                        Net.Send(peer, MsgType.Welcome, w => { w.Write(id); w.Write(lvl); w.Write(snap); });
                        Plugin.Log.LogInfo("COOP player " + id + " (" + n + ") joined");
                        SendNames();
                        if (snap) Snapshot.Send(peer);
                    }
                    break;
                case MsgType.Welcome:
                    Net.SetLocalId(r.ReadInt32()); _hostLevel = r.ReadString(); _awaitingSnapshot = r.ReadBoolean();
                    Plugin.Log.LogInfo("COOP welcomed as " + Net.LocalId + ", host in " + _hostLevel);
                    break;
                case MsgType.Names:
                    if (Net.IsHost) break;
                    {
                        int count = r.ReadInt32();
                        for (int i = 0; i < count; i++) { int id = r.ReadInt32(); string nm = r.ReadString(); Names[id] = nm; }
                        foreach (var kv in Puppets) { string nm; if (kv.Value && Names.TryGetValue(kv.Key, out nm)) kv.Value.SetName(nm); }
                    }
                    break;
                case MsgType.Level:
                    _hostLevel = r.ReadString();
                    Plugin.Log.LogInfo("COOP host moved to " + _hostLevel);
                    break;
                case MsgType.State:
                    {
                        var s = new PlayerState
                        {
                            Id = r.ReadInt32(), Level = r.ReadString(),
                            Pos = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle()), Yaw = r.ReadSingle(), Pitch = r.ReadSingle(),
                            ReceivedAt = Time.realtimeSinceStartup
                        };
                        if (Net.IsHost)
                        {
                            if (s.Id != m.From) break; // clients may only speak for themselves
                            Net.Broadcast(EncodeState(s), m.From);
                        }
                        if (s.Id == Net.LocalId) break;
                        Remote[s.Id] = s;
                    }
                    break;
                case MsgType.Interact:
                case MsgType.InteractRequest:
                case MsgType.Checkpoint:
                    Interactions.Handle(this, m, r);
                    break;
                case MsgType.Snapshot:
                    if (!Net.IsHost) Snapshot.Receive(r);
                    break;
                case MsgType.StoryDelta:
                    StorySync.Handle(this, m, r);
                    break;
                case MsgType.LevelRequest:
                    LevelSync.HandleRequest(this, m, r);
                    break;
                case MsgType.Leave:
                    Plugin.Log.LogInfo("COOP peer " + m.From + " left (" + Net.LastError + ")");
                    if (Net.IsHost) { Remove(m.From); Names.Remove(m.From); SendNames(); }
                    else { Plugin.Log.LogWarning("COOP lost connection to host"); SteamLobby.Leave(); Stop(); Status = "lost connection to host"; MultiplayerMenu.Feedback = "Lost connection to host"; }
                    break;
            }
        }

        void Remove(int id)
        {
            Remote.Remove(id);
            Puppet p;
            if (Puppets.TryGetValue(id, out p)) { if (p) Destroy(p.gameObject); Puppets.Remove(id); }
        }

        void UpdatePuppets()
        {
            string lvl = Application.loadedLevelName;
            foreach (var s in Remote.Values)
            {
                Puppet p; Puppets.TryGetValue(s.Id, out p);
                bool show = s.Level == lvl && LocalPlayer != null;
                if (!show) { if (p) p.gameObject.SetActive(false); continue; }
                if (!p)
                {
                    string n; Names.TryGetValue(s.Id, out n);
                    p = Puppet.Create(s.Id, n ?? ("player " + s.Id));
                    Puppets[s.Id] = p;
                }
                p.gameObject.SetActive(true);
                p.SetTarget(s);
            }
        }

        void OnGUI()
        {
            if (Net == null) return;
            GUI.Label(new Rect(8, 8, 600, 22), "co-op " + (Net.IsHost ? "HOST" : "CLIENT") + " id=" + Net.LocalId + " players=" + (Remote.Count + 1) + " model=" + HumanModel.Kind + " act out/in/miss=" + Interactions.Sent + "/" + Interactions.Applied + "/" + Interactions.Unresolved);
        }
    }
}
