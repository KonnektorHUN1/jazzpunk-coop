using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Threading;

namespace JazzpunkCoop
{
    // Wire format: [u16 length][u8 type][payload]; length counts type+payload. Little-endian via BinaryWriter.
    public enum MsgType : byte { Hello = 1, Welcome = 2, State = 3, Level = 4, Leave = 5, Names = 6, Interact = 7, InteractRequest = 8, Checkpoint = 9, LevelRequest = 10, Snapshot = 11, Ping = 12, StoryDelta = 13 }

    public class Msg
    {
        public MsgType Type; public int From; public byte[] Body;
    }

    public class Peer
    {
        public int Id; public string Name = "?";
        public TcpClient Tcp; public NetworkStream Stream;
        public ulong SteamId;            // != 0: a Steam P2P peer (no socket)
        public float LastHeard;          // Steam peers: realtime of the last packet
        public readonly object WriteLock = new object();
        public volatile bool Alive = true;
    }

    // Thread-based TCP for .NET 3.5 / Unity 4 Mono. Receive threads push to a queue; Unity's main thread drains it.
    public class Net
    {
        public bool IsHost { get; private set; }
        public bool Connected { get { return IsHost || (_server != null && _server.Alive); } }
        public int LocalId { get; private set; }

        TcpListener _listener; Thread _acceptThread;
        readonly List<Peer> _clients = new List<Peer>(); // host only
        Peer _server; // client only
        readonly Queue<Msg> _inbox = new Queue<Msg>();
        int _nextId = 1;
        public volatile string LastError;

        public void Host(int port, string bind)
        {
            IsHost = true; LocalId = 0;
            _listener = new TcpListener(string.IsNullOrEmpty(bind) ? IPAddress.Any : IPAddress.Parse(bind), port);
            _listener.Start();
            _acceptThread = new Thread(AcceptLoop) { IsBackground = true, Name = "coop-accept" };
            _acceptThread.Start();
        }

        public void Join(string host, int port, string name)
        {
            IsHost = false; LocalId = -1;
            var tcp = new TcpClient(); tcp.NoDelay = true;
            tcp.Connect(host, port);
            _server = new Peer { Id = 0, Tcp = tcp, Stream = tcp.GetStream() };
            StartReader(_server);
            Send(_server, MsgType.Hello, w => w.Write(name ?? "player"));
        }

        void AcceptLoop()
        {
            while (true)
            {
                TcpClient c;
                try { c = _listener.AcceptTcpClient(); } catch (Exception e) { LastError = "accept: " + e.Message; return; }
                c.NoDelay = true;
                Peer p;
                lock (_clients) { p = new Peer { Id = _nextId++, Tcp = c, Stream = c.GetStream() }; _clients.Add(p); }
                StartReader(p);
            }
        }

        void StartReader(Peer p)
        {
            var t = new Thread(() => ReadLoop(p)) { IsBackground = true, Name = "coop-read-" + p.Id };
            t.Start();
        }

        void ReadLoop(Peer p)
        {
            var r = new BinaryReader(p.Stream);
            try
            {
                while (p.Alive)
                {
                    int len = r.ReadUInt16();
                    var type = (MsgType)r.ReadByte();
                    byte[] body = r.ReadBytes(len - 1);
                    if (body.Length != len - 1) throw new EndOfStreamException();
                    lock (_inbox) _inbox.Enqueue(new Msg { Type = type, From = p.Id, Body = body });
                }
            }
            catch (Exception e) { LastError = "peer " + p.Id + ": " + e.Message; }
            p.Alive = false;
            lock (_inbox) _inbox.Enqueue(new Msg { Type = MsgType.Leave, From = p.Id, Body = new byte[0] });
            if (IsHost) lock (_clients) _clients.Remove(p);
            try { p.Tcp.Close(); } catch { }
        }

        public List<Msg> Drain()
        {
            var l = new List<Msg>();
            lock (_inbox) while (_inbox.Count > 0) l.Add(_inbox.Dequeue());
            return l;
        }

        public static byte[] Build(MsgType t, Action<BinaryWriter> body)
        {
            var ms = new MemoryStream();
            var w = new BinaryWriter(ms);
            w.Write((ushort)0); w.Write((byte)t);
            if (body != null) body(w);
            w.Flush();
            byte[] b = ms.ToArray();
            int len = b.Length - 2;
            if (len > ushort.MaxValue) throw new InvalidOperationException("message too large");
            b[0] = (byte)(len & 0xff); b[1] = (byte)(len >> 8);
            return b;
        }

        public void SendRaw(Peer p, byte[] frame)
        {
            if (p == null || !p.Alive) return;
            if (p.SteamId != 0) { if (!SteamLobby.Send(p.SteamId, frame)) LastError = "steam send to " + p.SteamId + " failed"; return; }
            try { lock (p.WriteLock) p.Stream.Write(frame, 0, frame.Length); }
            catch (Exception e) { LastError = "send " + p.Id + ": " + e.Message; p.Alive = false; }
        }

        public void Send(Peer p, MsgType t, Action<BinaryWriter> body) { SendRaw(p, Build(t, body)); }

        public Peer FindClient(int id) { lock (_clients) foreach (var c in _clients) if (c.Id == id) return c; return null; }

        // Host: to every client except `except`. Client: to the host.
        public void Broadcast(byte[] frame, int except)
        {
            if (!IsHost) { SendRaw(_server, frame); return; }
            Peer[] list; lock (_clients) list = _clients.ToArray();
            foreach (var c in list) if (c.Id != except) SendRaw(c, frame);
        }

        public void SetLocalId(int id) { LocalId = id; }

        // ---- Steam P2P peers (main thread only) ----------------------------------------------------------------
        public ulong SteamHost { get { return (!IsHost && _server != null) ? _server.SteamId : 0; } }

        public void JoinSteam(ulong hostSteamId, string name)
        {
            IsHost = false; LocalId = -1;
            _server = new Peer { Id = 0, SteamId = hostSteamId, LastHeard = UnityEngine.Time.realtimeSinceStartup };
            Send(_server, MsgType.Hello, w => w.Write(name ?? "player"));
        }

        // A P2P packet carries exactly one frame ([u16 len][u8 type][body]).
        public void InjectSteam(ulong from, byte[] data, int len)
        {
            if (len < 3) return;
            Peer p = null;
            if (IsHost)
            {
                lock (_clients) foreach (var c in _clients) if (c.SteamId == from) { p = c; break; }
                if (p == null)
                {
                    if ((MsgType)data[2] != MsgType.Hello) return; // strangers must start with Hello
                    lock (_clients) { p = new Peer { Id = _nextId++, SteamId = from }; _clients.Add(p); }
                }
            }
            else
            {
                if (_server == null || _server.SteamId != from) return;
                p = _server;
            }
            p.LastHeard = UnityEngine.Time.realtimeSinceStartup;
            int flen = data[0] | (data[1] << 8);
            if (flen + 2 > len) return;
            var body = new byte[flen - 1];
            Buffer.BlockCopy(data, 3, body, 0, flen - 1);
            lock (_inbox) _inbox.Enqueue(new Msg { Type = (MsgType)data[2], From = p.Id, Body = body });
        }

        // Steam P2P has no disconnect event: a peer silent for 20 s is gone (everyone pings every second).
        public void CheckSteamTimeouts()
        {
            float now = UnityEngine.Time.realtimeSinceStartup;
            var dead = new List<Peer>();
            if (IsHost) { lock (_clients) foreach (var c in _clients) if (c.SteamId != 0 && now - c.LastHeard > 20f) dead.Add(c); }
            else if (_server != null && _server.SteamId != 0 && _server.Alive && now - _server.LastHeard > 20f) dead.Add(_server);
            foreach (var d in dead)
            {
                d.Alive = false; LastError = "steam peer " + d.Id + " timed out";
                if (IsHost) lock (_clients) _clients.Remove(d);
                lock (_inbox) _inbox.Enqueue(new Msg { Type = MsgType.Leave, From = d.Id, Body = new byte[0] });
            }
        }

        public void Close()
        {
            try { if (_listener != null) _listener.Stop(); } catch { }
            if (_server != null) { _server.Alive = false; try { _server.Tcp.Close(); } catch { } }
            lock (_clients) { foreach (var c in _clients) { c.Alive = false; try { c.Tcp.Close(); } catch { } } _clients.Clear(); }
        }
    }
}
