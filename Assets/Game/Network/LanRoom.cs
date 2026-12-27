using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.Cryptography;
using static Neon.Net.RoomWire;

namespace Neon.Net
{
    /// <summary>Single owner thread. Call Pump once per game frame, including while in menus.</summary>
    public sealed partial class LanRoom : IDisposable
    {
        public const int DefaultPort = 28625, ProtocolVersion = 1;
        public const int MaxInputBytes = 4096, MaxSnapshotBytes = 524288, MaxControlBytes = 16384;
        public RoomState State { get; private set; } = RoomState.Idle;
        public bool Connected => State == RoomState.Connected;
        public bool IsHost { get; private set; }
        public bool PeerBound { get; private set; }
        public bool ReconnectRejected { get; private set; }
        public int Port { get; private set; }
        public int SessionId { get; private set; }
        public int RttMs { get; private set; } = -1;
        public int PendingBytes { get; private set; }
        public string LastError { get; private set; } = "";
        public string RemoteAddress { get; private set; } = "";
        public string[] LocalAddresses { get; private set; } = Array.Empty<string>();

        readonly List<Socket> listeners = new List<Socket>();
        readonly Stopwatch watch = Stopwatch.StartNew();
        Socket peer;
        ConnectAttempt attempt;
        IPAddress destination;
        byte[] key, rules, challenge, response;
        bool disposed, bindFirstPeer;
        int listenerCursor;

        // The completion callback never touches LanRoom, including after Close or Reconnect.
        sealed class ConnectAttempt
        {
            readonly Socket socket;
            internal volatile bool Done;
            internal bool Succeeded;
            internal ConnectAttempt(Socket socket) { this.socket = socket; }

            internal void Begin(IPAddress ip, int port)
            {
                socket.BeginConnect(ip, port, Finish, null);
            }

            void Finish(IAsyncResult ar)
            {
                try { socket.EndConnect(ar); Succeeded = true; }
                catch (SocketException) { }
                catch (ObjectDisposedException) { }
                finally { Done = true; }
            }
        }

        static bool LocalRange(IPAddress address)
        {
            if (address == null || address.AddressFamily != AddressFamily.InterNetwork) return false;
            byte[] a = address.GetAddressBytes();
            return a[0] == 127 || a[0] == 10 || (a[0] == 172 && a[1] >= 16 && a[1] <= 31)
                || (a[0] == 192 && a[1] == 168) || (a[0] == 169 && a[1] == 254);
        }

        static bool ParseHost(string text, out IPAddress result)
        {
            result = null;
            if (string.IsNullOrWhiteSpace(text)) return false;
            text = text.Trim();
            if (string.Equals(text, "localhost", StringComparison.OrdinalIgnoreCase)) text = "127.0.0.1";
            return IPAddress.TryParse(text, out result) && LocalRange(result) && result.ToString() == text;
        }

        static List<IPAddress> BindAddresses(bool allowLan)
        {
            var addresses = new List<IPAddress> { IPAddress.Loopback };
            if (!allowLan) return addresses;
            foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (nic.OperationalStatus != OperationalStatus.Up) continue;
                foreach (var info in nic.GetIPProperties().UnicastAddresses)
                {
                    var ip = info.Address;
                    if (LocalRange(ip) && !IPAddress.IsLoopback(ip) && !addresses.Contains(ip))
                        addresses.Add(ip);
                }
            }
            return addresses;
        }

        static bool TransportError(Exception e) =>
            e is SocketException || e is ObjectDisposedException || e is ArgumentException ||
            e is InvalidOperationException || e is NetworkInformationException ||
            e is NotSupportedException || e is CryptographicException || e is System.Security.SecurityException;

        static Socket Tcp() => new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);

        bool Setup(int port, string code, string rulesId, bool hosting)
        {
            if (disposed) return Fail("房间已释放");
            Close();
            if (port < (hosting ? 0 : 1) || port > 65535) return Fail("端口无效");
            try
            {
                key = RoomKey(code);
                rules = Rules(rulesId);
            }
            catch (ArgumentException e) { return Fail(e.Message); }
            catch (CryptographicException) { return Fail("无法初始化握手"); }
            Port = port;
            IsHost = hosting;
            return true;
        }

        // Port 0 selects an ephemeral port. No wildcard or public-address bind.
        public bool Host(int port, string code, string rules, bool allowLan = false) =>
            Host(port, code, rules, allowLan, false);

        public bool Host(int port, string code, string rules, bool allowLan, bool bindPeer)
        {
            if (!Setup(port, code, rules, true)) return false;
            bindFirstPeer = bindPeer;
            try
            {
                var addresses = BindAddresses(allowLan);
                if (allowLan && addresses.Count < 2) return Fail("找不到局域网 IPv4 地址，请检查网络");
                var local = new List<string>();
                foreach (var address in addresses)
                {
                    var listener = Tcp();
                    listeners.Add(listener);
                    listener.Blocking = false;
                    listener.Bind(new IPEndPoint(address, Port));
                    if (Port == 0) Port = ((IPEndPoint)listener.LocalEndPoint).Port;
                    listener.Listen(4);
                    local.Add(address.ToString());
                }
                LocalAddresses = local.ToArray();
                State = RoomState.Listening;
                return true;
            }
            catch (Exception e) when (TransportError(e))
            {
                return Fail("开房失败，请检查本地网络或更换端口");
            }
        }

        public bool Join(string address, int port, string code, string rules) =>
            Join(address, port, code, rules, false);

        public bool Join(string address, int port, string code, string rules, bool bindPeer)
        {
            if (!Setup(port, code, rules, false)) return false;
            bindFirstPeer = bindPeer;
            if (!ParseHost(address, out destination)) return Fail("请输入本机或局域网 IPv4 地址");
            return StartConnect();
        }

        public bool Reconnect()
        {
            if (disposed || IsHost || destination == null || key == null ||
                (State != RoomState.Disconnected && State != RoomState.Failed)) return false;
            return StartConnect();
        }

        bool StartConnect()
        {
            try
            {
                LastError = "";
                ReconnectRejected = false;
                State = RoomState.Connecting;
                RemoteAddress = destination.ToString();
                started = watch.ElapsedMilliseconds;
                peer = Tcp();
                attempt = new ConnectAttempt(peer);
                attempt.Begin(destination, Port);
                return true;
            }
            catch (Exception e) when (TransportError(e))
            {
                Drop("连接失败，请检查地址和端口", true);
                return false;
            }
        }

        static void DisposeSocket(Socket socket)
        {
            if (socket == null) return;
            try { socket.Dispose(); }
            catch (SocketException) { }
        }

        void AcceptGuests()
        {
            // Bound the number of socket accepts and polls independently of interface count.
            for (int n = 0; n < Math.Min(8, listeners.Count); n++)
            {
                Socket server = listeners[listenerCursor];
                listenerCursor = (listenerCursor + 1) % listeners.Count;
                if (!server.Poll(0, SelectMode.SelectRead)) continue;
                Socket incoming;
                try { incoming = server.Accept(); }
                catch (SocketException e) when (Temporary(e.SocketErrorCode) ||
                    e.SocketErrorCode == SocketError.ConnectionReset ||
                    e.SocketErrorCode == SocketError.ConnectionAborted) { continue; }
                try
                {
                    incoming.Blocking = false;
                    var remote = ((IPEndPoint)incoming.RemoteEndPoint).Address;
                    if (!LocalRange(remote)) continue;
                    if (peer != null) { SendReject(incoming, Full); continue; }
                    peer = incoming;
                    incoming = null;
                    RemoteAddress = remote.ToString();
                    BeginHandshake();
                }
                finally { DisposeSocket(incoming); }
            }
        }

        void BeginHandshake()
        {
            peer.Blocking = false;
            peer.NoDelay = true;
            State = RoomState.Handshaking;
            started = watch.ElapsedMilliseconds;
            LastError = "";
            if (!IsHost) return;
            challenge = Hello(rules);
            Enqueue(Challenge, challenge);
        }

        void Established(byte[] guestHello)
        {
            // Pin the original seat before any application frame can be delivered.
            // Keep the same binding across retries, including a lost final handshake response.
            if (bindFirstPeer && !PeerBound)
            {
                var bound = SeatKey(key, challenge, guestHello);
                Array.Clear(key, 0, key.Length);
                key = bound;
                PeerBound = true;
            }
            challenge = response = null;
            State = RoomState.Connected;
            SessionId = SessionId == int.MaxValue ? 1 : SessionId + 1;
            pingAt = watch.ElapsedMilliseconds - PingInterval;
        }

        void Drop(string error, bool failed = false)
        {
            attempt = null;
            DisposeSocket(peer);
            peer = null;
            challenge = response = null;
            RemoteAddress = "";
            RttMs = -1;
            ClearQueues();
            LastError = error;
            State = IsHost && listeners.Count != 0 ? RoomState.Listening :
                failed ? RoomState.Failed : RoomState.Disconnected;
        }

        bool Fail(string error)
        {
            Close();
            State = RoomState.Failed;
            LastError = error;
            return false;
        }

        // Release only the current TCP stream. Keep listener or reconnect credentials.
        public void DisconnectPeer()
        {
            if (peer != null) Drop("对端同步超时，请重新连接");
        }

        /// <summary>Immediately cancel this session, discard queued messages and release listeners.</summary>
        public void Close()
        {
            Drop("");
            foreach (var socket in listeners) DisposeSocket(socket);
            listeners.Clear();
            listenerCursor = 0;
            if (key != null) Array.Clear(key, 0, key.Length);
            key = rules = null;
            PeerBound = bindFirstPeer = ReconnectRejected = false;
            destination = null;
            LocalAddresses = Array.Empty<string>();
            Port = 0;
            IsHost = false;
            State = RoomState.Idle;
        }

        public void Dispose()
        {
            Close();
            disposed = true;
        }
    }
}
