using System;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using Neon.Net;

internal static class NetworkCheck
{
    const string Code = "904261", Rules = "test-rules-01";
    static int passed;

    static void Require(bool ok, string text)
    {
        if (!ok) throw new InvalidOperationException(text);
    }

    static void Pass(string text) { Console.WriteLine("PASS " + (++passed) + " " + text); }

    static void Until(Func<bool> ready, params LanRoom[] rooms)
    {
        var timer = Stopwatch.StartNew();
        do
        {
            foreach (var r in rooms) r.Pump();
            if (ready()) return;
            Thread.Sleep(1);
        } while (timer.ElapsedMilliseconds < 7000);
        foreach (var r in rooms)
            Console.Error.WriteLine(r.State + ": " + r.LastError + " pending " + r.PendingBytes);
        throw new TimeoutException("Loopback check timed out");
    }

    static void Link(LanRoom h, LanRoom g)
    {
        Require(g.Join("127.0.0.1", h.Port, Code, Rules), g.LastError);
        Until(() => h.Connected && g.Connected, h, g);
    }

    static void Message(LanRoom room, RoomKind kind, byte[] expected)
    {
        Require(room.TryReceive(out var msg), "Missing " + kind);
        Require(msg.Kind == kind && msg.Data.Length == expected.Length, "Wrong message or size");
        for (int i = 0; i < expected.Length; i++)
            Require(msg.Data[i] == expected[i], "Changed payload");
    }

    static void CheckLocalOnly()
    {
        using (var guest = new LanRoom())
        {
            Require(!guest.Join("example.invalid", 1, Code, Rules), "DNS name accepted");
            Require(!guest.Join("192.0.2.1", 1, Code, Rules), "Non-LAN address accepted");
            Require(!guest.Join("127.0.0.1", 0, Code, Rules), "Bad destination port");
            Require(!guest.Host(0, "", Rules), "Empty code accepted");
            Require(!guest.Host(0, new string('x', 65), Rules), "Oversized code accepted");
            Require(!guest.Host(0, Code, ""), "Empty rules accepted");
            Require(guest.Host(0, Code, Rules), guest.LastError);
            Require(guest.LocalAddresses.Length == 1 && guest.LocalAddresses[0] == "127.0.0.1", "Unexpected listener");
            Require(guest.Port > 0 && guest.State == RoomState.Listening, "Listener not ready");
            Pass("loopback-only bind and local argument validation");
        }
    }

    static void CheckRejected(LanRoom h, string code, string rules, string error)
    {
        using (var wrong = new LanRoom())
        {
            Require(wrong.Join("localhost", h.Port, code, rules), wrong.LastError);
            Until(() => wrong.State == RoomState.Failed && h.State == RoomState.Listening, h, wrong);
            Require(wrong.LastError.Contains(error), "Wrong rejection: " + wrong.LastError);
            Require(h.SessionId == 0 && wrong.SessionId == 0, "Rejected handshake created a session");
        }
    }

    static void CheckBadFrames(LanRoom h)
    {
        using (var socket = new TcpClient(AddressFamily.InterNetwork))
        {
            socket.Connect(IPAddress.Loopback, h.Port);
            Until(() => h.State == RoomState.Handshaking, h);
            // An incomplete header must stay pending. No body is allocated for this invalid length.
            byte[] header = { 0x4e, 0x52, 0, 2, 255, 255, 255, 127 };
            socket.GetStream().Write(header, 0, 3);
            for (int i = 0; i < 5; i++) h.Pump();
            Require(h.State == RoomState.Handshaking, "Incomplete header mishandled");
            socket.GetStream().Write(header, 3, 5);
            Until(() => h.State == RoomState.Listening, h);
            Require(h.LastError.Contains("长度") && !h.TryReceive(out _), "Malformed frame accepted");
        }
        Pass("split header and invalid size rejected before allocation");

        var server = new TcpListener(IPAddress.Loopback, 0);
        server.Start();
        try
        {
            using (var g = new LanRoom())
            {
                Require(g.Join("localhost", ((IPEndPoint)server.LocalEndpoint).Port, Code, Rules), g.LastError);
                Until(() => server.Pending(), g);
                using (var s = server.AcceptTcpClient())
                {
                    var old = new byte[58];
                    old[0] = 0x4e; old[1] = 0x52; old[3] = 1; old[4] = 50;
                    old[8] = (byte)(LanRoom.ProtocolVersion + 1);
                    s.GetStream().Write(old, 0, old.Length);
                    Until(() => g.State == RoomState.Failed, g);
                    Require(g.LastError.Contains("版本"), "Invalid protocol accepted");
                }
            }
        }
        finally { server.Stop(); }
        Pass("protocol mismatch rejected");
    }

    static void CheckPayloads(LanRoom h, LanRoom g)
    {
        var input = new byte[LanRoom.MaxInputBytes];
        var snapshot = new byte[LanRoom.MaxSnapshotBytes];
        var control = new byte[LanRoom.MaxControlBytes];
        var rng = new Random(71);
        rng.NextBytes(input); rng.NextBytes(snapshot); rng.NextBytes(control);
        Require(!h.SendInput(input) && !g.SendSnapshot(snapshot), "Direction checks");
        Require(!h.SendSnapshot(null) && !g.SendInput(Array.Empty<byte>()), "Empty game frame");
        Require(!g.SendInput(new byte[input.Length + 1]) &&
            !h.SendSnapshot(new byte[snapshot.Length + 1]) &&
            !g.SendControl(new byte[control.Length + 1]), "Length checks");
        var copy = (byte[])input.Clone();
        Require(g.SendInput(copy) && g.SendControl(control), "Queue input/control");
        copy[0] ^= 255;
        Require(h.SendControl(Array.Empty<byte>()) && h.SendSnapshot(snapshot) &&
            h.SendControl(new byte[] { 99 }), "Queue snapshot/control");
        h.Pump();
        Require(h.PendingBytes > 0, "Single Pump exceeded I/O budget");
        RoomMessage first = default, second = default, third = default;
        int received = 0;
        Until(() =>
        {
            while (g.TryReceive(out var msg))
            {
                if (received == 0) first = msg;
                if (received == 1) second = msg;
                if (received == 2) third = msg;
                received++;
            }
            return received == 3 && h.PendingBytes == 0 && g.PendingBytes == 0;
        }, h, g);
        Require(first.Kind == RoomKind.Control && first.Data.Length == 0, "Empty control");
        Require(second.Kind == RoomKind.Snapshot && second.Data.Length == snapshot.Length, "Large snapshot");
        Require(third.Kind == RoomKind.Control && third.Data[0] == 99, "Order changed");
        for (int i = 0; i < snapshot.Length; i++) Require(snapshot[i] == second.Data[i], "Snapshot corruption");
        Message(h, RoomKind.Input, input);
        Message(h, RoomKind.Control, control);
        Require(!g.TryReceive(out _) && !h.TryReceive(out _), "Duplicate payload");
        Pass("role/size checks, write copy, reliable duplex messages and split 512 KiB snapshot");

        int queued = 0;
        while (queued < 1000 && g.SendControl(new[] { (byte)queued })) queued++;
        Require(queued > 0 && queued < 256, "No send backpressure");
        int consumed = 0;
        Until(() =>
        {
            while (h.TryReceive(out var frame))
            {
                Require(frame.Kind == RoomKind.Control && frame.Data[0] == (byte)consumed, "FIFO order");
                consumed++;
            }
            return consumed == queued;
        }, h, g);
        Require(g.SendControl(new byte[] { 123 }), "Queue did not recover");
        RoomMessage recovered = default;
        Until(() => h.TryReceive(out recovered), h, g);
        Require(recovered.Data[0] == 123, "Bad recovery frame");
        Pass("bounded queues, FIFO and backpressure recovery");
    }

    static void CheckPair()
    {
        using (var h = new LanRoom())
        using (var g = new LanRoom())
        {
            Require(h.Host(0, Code, Rules), h.LastError);
            int port = h.Port;
            CheckRejected(h, "wrong", Rules, "房间码");
            CheckRejected(h, Code, "different", "规则");
            Pass("wrong room code and rule digest rejected");
            CheckBadFrames(h);
            Link(h, g);
            Until(() => h.RttMs >= 0 && g.RttMs >= 0, h, g);
            Require(h.SessionId == 1 && g.SessionId == 1 && h.IsHost && !g.IsHost, "Session role");
            Require(h.RemoteAddress == "127.0.0.1" && g.RemoteAddress == "127.0.0.1", "Unexpected address");
            Pass("two real TCP sockets connected, RTT " + h.RttMs + "/" + g.RttMs + " ms");

            using (var extra = new LanRoom())
            {
                Require(extra.Join("127.0.0.1", port, Code, Rules), extra.LastError);
                Until(() => extra.State == RoomState.Failed, h, g, extra);
                Require(extra.LastError.Contains("已满") && h.Connected && g.Connected, "Extra client broke existing room");
            }
            Pass("third player rejected, existing pair preserved");
            CheckPayloads(h, g);
            Require(h.SendControl(new byte[] { 1 }), "Queue prior-session data");
            g.Close();
            Until(() => h.State == RoomState.Listening, h);
            Require(h.PendingBytes == 0 && !h.TryReceive(out _), "Leaked old session");
            Link(h, g);
            Require(h.SessionId == 2 && g.SessionId == 2 && !g.TryReceive(out _), "Rejoin isolation");
            Pass("client exit, host resumes listening, clean rejoin");

            h.Close();
            Until(() => g.State == RoomState.Disconnected, g);
            Require(h.Host(port, Code, Rules), h.LastError);
            Require(g.Reconnect(), g.LastError);
            Until(() => h.Connected && g.Connected, h, g);
            Require(h.SessionId == 3 && g.SessionId == 3, "Reconnect session");
            Require(g.SendInput(new byte[] { 17 }), "Reconnect input rejected");
            RoomMessage post = default;
            Until(() => h.TryReceive(out post), h, g);
            Require(post.Kind == RoomKind.Input && post.Data[0] == 17, "No input after reconnect");
            Pass("same port reopen, Reconnect and post-reconnect input");
            g.Close(); h.Close();
            Require(!g.Reconnect() && g.State == RoomState.Idle && h.State == RoomState.Idle, "Unexpected reconnect after Close");
        }
    }

    public static int Main()
    {
        try
        {
            CheckLocalOnly();
            CheckPair();
            Console.WriteLine("NETWORK_CHECK_OK " + passed + " groups");
            return 0;
        }
        catch (Exception e)
        {
            Console.Error.WriteLine(e);
            return 1;
        }
    }
}
