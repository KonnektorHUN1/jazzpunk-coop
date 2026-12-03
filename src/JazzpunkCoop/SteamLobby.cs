using System;
using System.Collections.Generic;
using Steamworks;
using UnityEngine;

namespace JazzpunkCoop
{
    // Steam invites + P2P under Jazzpunk's own app id (250260), through the game's own Steamworks.NET
    // (Assembly-CSharp-firstpass) and steam_api.dll. The game calls SteamAPI.RunCallbacks every frame
    // (SteamManager.Update), so Callback<T>/CallResult<T> work. Old ISteamNetworking P2P with relay
    // (playbook networking-steam-spacewar.md, "A game with its own old Steamworks").
    //
    // Host: CreateLobby(friends-only) -> rich presence connect "+connect_lobby <id>" -> overlay invite or
    //       InviteUserToLobby from our menu. Accepts P2P sessions from lobby members.
    // Joiner: invite accepted in game (GameLobbyJoinRequested), "Join Game" in Steam (GameRichPresenceJoinRequested),
    //       or game launched by Steam with +connect_lobby <id> -> JoinLobby -> LobbyEnter -> P2P to the lobby owner.
    public static class SteamLobby
    {
        static bool _hooked;
        static CallResult<LobbyCreated_t> _created;
        static Callback<LobbyEnter_t> _enter;
        static Callback<GameLobbyJoinRequested_t> _joinReq;
        static Callback<GameRichPresenceJoinRequested_t> _rpJoin;
        static Callback<P2PSessionRequest_t> _p2pReq;
        static Callback<P2PSessionConnectFail_t> _p2pFail;
        public static ulong Lobby;          // lobby we are in (host or joiner)
        static ulong _pendingJoinLobby;      // from the command line, applied once the menu is up
        static float _nextAccept, _friendsAt = -1;
        static List<KeyValuePair<string, ulong>> _friends = new List<KeyValuePair<string, ulong>>();
        static readonly byte[] _buf = new byte[1 << 17];

        // SteamManager.Initialized creates a second SteamManager if none exists (and that throws), so read its fields.
        public static bool Disabled; // [Steam] Enabled = false, or -coopNoSteam (all bot tests)

        // QA: -coopFakeSteam <n> replaces Steam with UDP on 127.0.0.1:28000+n and fake SteamID 1000+n. It exercises
        // everything after the Steam calls (P2P peers, framing, timeouts, snapshots) without a Steam account.
        static int _fake = -1; static System.Net.Sockets.UdpClient _fakeUdp;
        public static bool Fake { get { return _fake >= 0; } }
        public static ulong FakeId(int n) { return 1000UL + (ulong)n; }

        public static bool Available
        {
            get
            {
                if (Fake) return true;
                if (Disabled) return false;
                try
                {
                    var inst = HarmonyLib.Traverse.Create(typeof(SteamManager)).Field("s_instance").GetValue() as SteamManager;
                    return inst != null && HarmonyLib.Traverse.Create(inst).Field("m_bInitialized").GetValue<bool>();
                }
                catch { return false; }
            }
        }

        public static void ParseCommandLine()
        {
            string[] a = Environment.GetCommandLineArgs();
            Disabled = !Plugin.I.SteamEnabled.Value || Array.IndexOf(a, "-coopNoSteam") >= 0;
            if (Disabled) Plugin.Log.LogInfo("COOP steam: disabled");
            for (int i = 0; i < a.Length - 1; i++)
            {
                if (a[i] == "+connect_lobby" || a[i] == "-steamjoin") { ulong id; if (ulong.TryParse(a[i + 1], out id)) _pendingJoinLobby = id; }
                if (a[i] == "-coopFakeSteam") { _fake = int.Parse(a[i + 1]); _fakeUdp = new System.Net.Sockets.UdpClient(new System.Net.IPEndPoint(System.Net.IPAddress.Loopback, 28000 + _fake)); Plugin.Log.LogInfo("COOP steam: FAKE mode, id " + FakeId(_fake)); }
            }
            if (_pendingJoinLobby != 0) Plugin.Log.LogInfo("COOP steam: will join lobby " + _pendingJoinLobby + " from the command line");
        }

        static void Hook()
        {
            if (_hooked || !Available || Fake) return;
            _hooked = true;
            _created = CallResult<LobbyCreated_t>.Create(OnCreated);
            _enter = Callback<LobbyEnter_t>.Create(OnEnter);
            _joinReq = Callback<GameLobbyJoinRequested_t>.Create(p => { Plugin.Log.LogInfo("COOP steam: invite accepted for lobby " + p.m_steamIDLobby.m_SteamID); Join(p.m_steamIDLobby.m_SteamID); });
            _rpJoin = Callback<GameRichPresenceJoinRequested_t>.Create(p => { Plugin.Log.LogInfo("COOP steam: Join Game: " + p.m_rgchConnect); JoinFromConnectString(p.m_rgchConnect); });
            _p2pReq = Callback<P2PSessionRequest_t>.Create(OnP2PRequest);
            _p2pFail = Callback<P2PSessionConnectFail_t>.Create(p => Plugin.Log.LogWarning("COOP steam: P2P connect failed with " + p.m_steamIDRemote.m_SteamID + " error " + p.m_eP2PSessionError));
            SteamNetworking.AllowP2PPacketRelay(true);
            Plugin.Log.LogInfo("COOP steam: ready as " + SteamUser.GetSteamID().m_SteamID + " (" + SteamFriends.GetPersonaName() + ")");
        }

        static void JoinFromConnectString(string s)
        {
            if (s == null) return;
            int i = s.IndexOf("+connect_lobby");
            ulong id; if (i >= 0 && ulong.TryParse(s.Substring(i + 14).Trim().Split(' ')[0], out id)) Join(id);
        }

        public static void HostLobby()
        {
            Hook();
            if (!Available) return;
            if (Lobby != 0) return;
            if (Fake) { Lobby = FakeId(_fake); MultiplayerMenu.Feedback = "Steam lobby ready - invite friends"; Plugin.Log.LogInfo("COOP steam: FAKE lobby " + Lobby); return; }
            _created.Set(SteamMatchmaking.CreateLobby(ELobbyType.k_ELobbyTypeFriendsOnly, 4));
            Plugin.Log.LogInfo("COOP steam: creating friends-only lobby");
        }

        static void OnCreated(LobbyCreated_t r, bool ioFail)
        {
            if (ioFail || r.m_eResult != EResult.k_EResultOK) { MultiplayerMenu.Feedback = "Steam lobby failed (" + r.m_eResult + ")"; Plugin.Log.LogWarning("COOP steam: " + MultiplayerMenu.Feedback); return; }
            if (Lobby == r.m_ulSteamIDLobby) return; // arrives twice on real Steam
            Lobby = r.m_ulSteamIDLobby;
            var id = new CSteamID(Lobby);
            SteamMatchmaking.SetLobbyData(id, "jazzpunkcoop", "1");
            SteamMatchmaking.SetLobbyData(id, "host", SteamFriends.GetPersonaName());
            SteamFriends.SetRichPresence("connect", "+connect_lobby " + Lobby);
            SteamFriends.SetRichPresence("status", "Hosting Jazzpunk co-op");
            MultiplayerMenu.Feedback = "Steam lobby ready - invite friends";
            Plugin.Log.LogInfo("COOP steam: lobby " + Lobby + " created");
        }

        public static void Join(ulong lobby)
        {
            Hook();
            if (!Available || lobby == 0) return;
            if (Coop.I.Net != null && Coop.I.Net.IsHost) { Plugin.Log.LogInfo("COOP steam: ignoring join request while hosting"); return; }
            Coop.I.Stop();
            if (Fake) { Lobby = lobby; Coop.I.StartJoinSteam(lobby); MultiplayerMenu.Feedback = "Connected via Steam"; return; } // fake lobby id = host's fake SteamID
            SteamMatchmaking.JoinLobby(new CSteamID(lobby));
            MultiplayerMenu.Feedback = "Joining Steam lobby...";
        }

        static void OnEnter(LobbyEnter_t e)
        {
            var lobby = new CSteamID(e.m_ulSteamIDLobby);
            var owner = SteamMatchmaking.GetLobbyOwner(lobby).m_SteamID;
            var me = SteamUser.GetSteamID().m_SteamID;
            Lobby = e.m_ulSteamIDLobby;
            Plugin.Log.LogInfo("COOP steam: entered lobby " + Lobby + " response " + e.m_EChatRoomEnterResponse + " owner " + owner);
            if (owner == me) return; // host's own enter
            if (e.m_EChatRoomEnterResponse != 1) { MultiplayerMenu.Feedback = "Could not join lobby (" + e.m_EChatRoomEnterResponse + ")"; return; }
            Coop.I.StartJoinSteam(owner);
            MultiplayerMenu.Feedback = "Connected via Steam";
        }

        static bool IsMember(ulong user)
        {
            if (Lobby == 0) return false;
            var lobby = new CSteamID(Lobby);
            int n = SteamMatchmaking.GetNumLobbyMembers(lobby);
            for (int i = 0; i < n; i++) if (SteamMatchmaking.GetLobbyMemberByIndex(lobby, i).m_SteamID == user) return true;
            return false;
        }

        static void OnP2PRequest(P2PSessionRequest_t r)
        {
            ulong who = r.m_steamIDRemote.m_SteamID;
            var net = Coop.I.Net;
            bool ok = net != null && (net.IsHost ? IsMember(who) : net.SteamHost == who);
            Plugin.Log.LogInfo("COOP steam: P2P request from " + who + (ok ? " accepted" : " refused"));
            if (ok) SteamNetworking.AcceptP2PSessionWithUser(r.m_steamIDRemote);
        }

        public static void Leave()
        {
            if (Fake) { Lobby = 0; return; }
            if (Lobby != 0 && Available) { SteamMatchmaking.LeaveLobby(new CSteamID(Lobby)); SteamFriends.ClearRichPresence(); Plugin.Log.LogInfo("COOP steam: left lobby " + Lobby + ", rich presence cleared"); }
            Lobby = 0;
        }

        public static bool OpenInviteOverlay()
        {
            if (!Available || Lobby == 0) return false;
            if (!SteamUtils.IsOverlayEnabled()) return false;
            SteamFriends.ActivateGameOverlayInviteDialog(new CSteamID(Lobby));
            return true;
        }

        public static List<KeyValuePair<string, ulong>> OnlineFriends()
        {
            if (!Available) return _friends;
            if (Time.realtimeSinceStartup < _friendsAt) return _friends;
            _friendsAt = Time.realtimeSinceStartup + 2f;
            var l = new List<KeyValuePair<string, ulong>>();
            int n = SteamFriends.GetFriendCount(EFriendFlags.k_EFriendFlagImmediate);
            for (int i = 0; i < n; i++)
            {
                var f = SteamFriends.GetFriendByIndex(i, EFriendFlags.k_EFriendFlagImmediate);
                if (SteamFriends.GetFriendPersonaState(f) == EPersonaState.k_EPersonaStateOffline) continue;
                l.Add(new KeyValuePair<string, ulong>(SteamFriends.GetFriendPersonaName(f), f.m_SteamID));
            }
            l.Sort((x, y) => string.Compare(x.Key, y.Key, StringComparison.OrdinalIgnoreCase));
            if (l.Count != _friends.Count) Plugin.Log.LogInfo("COOP steam: invite page lists " + l.Count + " online friends");
            _friends = l;
            return l;
        }

        public static bool Invite(ulong friend)
        {
            if (!Available || Lobby == 0) return false;
            bool ok = SteamMatchmaking.InviteUserToLobby(new CSteamID(Lobby), new CSteamID(friend));
            Plugin.Log.LogInfo("COOP steam: invite to " + friend + (ok ? " sent" : " failed"));
            return ok;
        }

        public static string PersonaName()
        {
            if (Fake || !Available) return null;
            try { return SteamFriends.GetPersonaName(); } catch { return null; }
        }

        public static string FriendName(ulong id)
        {
            if (Fake || !Available) return null;
            try { return SteamFriends.GetFriendPersonaName(new CSteamID(id)); } catch { return null; }
        }

        public static bool Send(ulong to, byte[] frame)
        {
            if (Fake) { _fakeUdp.Send(frame, frame.Length, new System.Net.IPEndPoint(System.Net.IPAddress.Loopback, 28000 + (int)(to - 1000UL))); return true; }
            return SteamNetworking.SendP2PPacket(new CSteamID(to), frame, (uint)frame.Length, EP2PSend.k_EP2PSendReliable, 0);
        }

        // Main thread, every frame.
        public static void Tick()
        {
            if (!Available) return;
            Hook();
            if (_pendingJoinLobby != 0 && Coop.I != null && Coop.I.MenuReady) { ulong l = _pendingJoinLobby; _pendingJoinLobby = 0; Join(l); }
            var net = Coop.I != null ? Coop.I.Net : null;
            if (Fake)
            {
                while (_fakeUdp.Available > 0)
                {
                    var ep = new System.Net.IPEndPoint(System.Net.IPAddress.Any, 0);
                    byte[] d = _fakeUdp.Receive(ref ep);
                    if (net != null) net.InjectSteam(1000UL + (ulong)(ep.Port - 28000), d, d.Length);
                }
                return;
            }
            uint size; CSteamID from;
            while (SteamNetworking.IsP2PPacketAvailable(out size, 0))
            {
                byte[] b = size <= _buf.Length ? _buf : new byte[size];
                if (!SteamNetworking.ReadP2PPacket(b, size, out size, out from, 0)) break;
                if (net != null) net.InjectSteam(from.m_SteamID, b, (int)size);
            }
            // Host: accept sessions of lobby members by polling too (the callback alone was not enough elsewhere).
            if (net != null && net.IsHost && Lobby != 0 && Time.realtimeSinceStartup >= _nextAccept)
            {
                _nextAccept = Time.realtimeSinceStartup + 2f;
                var lobby = new CSteamID(Lobby); int n = SteamMatchmaking.GetNumLobbyMembers(lobby);
                for (int i = 0; i < n; i++) SteamNetworking.AcceptP2PSessionWithUser(SteamMatchmaking.GetLobbyMemberByIndex(lobby, i));
            }
        }
    }
}
