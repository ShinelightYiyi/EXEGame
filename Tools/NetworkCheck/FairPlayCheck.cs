using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using Neon.Pulse;

internal static partial class SessionCheck
{
    static void Disconnects()
    {
        using (var p = new Pair())
        {
            p.Start();
            p.G.Room.DisconnectPeer();
            p.Wait(DuelPhase.Countdown, 0);
            Require(p.H.Resuming && p.G.Resuming && p.H.DisconnectCount == 1, "First reconnect");
            p.Wait(DuelPhase.Fighting, .025f);
            p.Same();
            p.G.Room.DisconnectPeer();
            p.Wait(DuelPhase.Finished, .02f);
            Require(p.H.DisconnectCount == 2 && p.H.ForfeitSide == 1 && p.G.ForfeitSide == 1, "Forfeit");
            Require(p.H.Winner == 0 && p.G.Winner == 0, "Host and guest disagree on forfeit");
            Pass("automatic reconnect and second loss forfeiture");
        }
    }

    static void TimeoutAndHostLoss()
    {
        using (var left = new Pair())
        using (var right = new Pair())
        {
            left.Start();
            right.Start();
            left.G.Close();
            right.H.Close();
            var elapsed = Stopwatch.StartNew();
            while (elapsed.ElapsedMilliseconds < 13500)
            {
                left.H.Pump(.01f);
                right.G.Pump(.01f);
                if (left.H.Phase == DuelPhase.Finished && right.G.HostUnavailable) break;
                Thread.Sleep(5);
            }
            Require(elapsed.ElapsedMilliseconds >= 10000, "Ended before ten seconds");
            Require(left.H.Winner == 0 && left.H.ForfeitSide == 1, "Timed out guest");
            Require(right.G.Phase == DuelPhase.Offline && right.G.HostUnavailable && right.G.Winner == -1,
                "Client must not award itself a result on loss of the host");
            Pass("10 second reconnection deadline and missing authoritative host");
        }
    }

    // A loopback-only relay delays complete runs of TCP bytes, without reading or changing
    // any game message. Each direction gets half the target round-trip duration.
    sealed class Lag : IDisposable
    {
        sealed class Pipe
        {
            readonly TcpClient from, to;
            readonly Queue<byte[]> chunks = new Queue<byte[]>();
            readonly Queue<double> due = new Queue<double>();
            readonly bool jitter;
            int sequence;
            public int ExtraOnce;
            public Pipe(TcpClient from, TcpClient to, bool jitter)
            {
                this.from = from; this.to = to; this.jitter = jitter;
            }
            public void Pump(double now, double delay)
            {
                int n = Math.Min(32768, from.Available);
                if (n > 0)
                {
                    byte[] data = new byte[n];
                    int read = from.GetStream().Read(data, 0, n);
                    if (read != n) Array.Resize(ref data, read);
                    chunks.Enqueue(data);
                    // Deterministic bounded jitter on real TCP. FIFO keeps a delayed
                    // chunk in front of the chunks behind it, as a stalled TCP stream would.
                    sequence++;
                    double variation = jitter ? (sequence * 7 % 5 - 2) + (sequence % 17 == 0 ? 6 : 0) : 0;
                    due.Enqueue(now + delay + variation + ExtraOnce);
                    ExtraOnce = 0;
                    Require(chunks.Count < 2048, "Relay backlog");
                }
                while (due.Count > 0 && due.Peek() <= now)
                {
                    due.Dequeue();
                    var data = chunks.Dequeue();
                    to.GetStream().Write(data, 0, data.Length);
                }
            }
        }

        readonly TcpListener listener = new TcpListener(IPAddress.Loopback, 0);
        readonly TcpClient upstream = new TcpClient(AddressFamily.InterNetwork);
        readonly TcpClient downstream;
        readonly Pipe a, b;
        readonly double delay;
        readonly Stopwatch timer = Stopwatch.StartNew();
        public void StallGuest() { b.ExtraOnce = 150; }
        public Lag(DuelSession h, DuelSession g, int rtt, bool jitter)
        {
            delay = rtt * .5;
            listener.Start();
            Require(h.Host(0, Code), h.LastError);
            upstream.Connect(IPAddress.Loopback, h.Room.Port);
            Require(g.Join("127.0.0.1", ((IPEndPoint)listener.LocalEndpoint).Port, Code), g.LastError);
            while (!listener.Pending() && timer.ElapsedMilliseconds < 3000) Thread.Sleep(1);
            Require(listener.Pending(), "Relay local connection");
            downstream = listener.AcceptTcpClient();
            upstream.NoDelay = downstream.NoDelay = true;
            upstream.SendTimeout = downstream.SendTimeout = 1000;
            a = new Pipe(upstream, downstream, jitter);
            b = new Pipe(downstream, upstream, jitter);
        }
        public void Pump()
        {
            double now = timer.Elapsed.TotalMilliseconds;
            a.Pump(now, delay);
            b.Pump(now, delay);
        }
        public void Dispose()
        {
            listener.Stop();
            upstream.Dispose();
            downstream.Dispose();
        }
    }

    static void Latency(int rtt, bool jitter)
    {
        using (var h = new DuelSession(Book()))
        using (var g = new DuelSession(Book()))
        using (var lag = new Lag(h, g, rtt, jitter))
        {
            bool chosen = false, started = false, staleSent = false;
            int launched = 0, guarded = 0, sameTick = -1;
            bool sentSame = false;
            void Observe(Fight f)
            {
                // Sample an exact simulation tick even when jitter delivers multiple
                // ticks during one render frame. Normal guard tests below use Pump.
                if (f.Tick != sameTick) return;
                Require(g.Room.SendInput(new byte[] { 1, new Order(Act.Guard).Code,
                    (byte)(f.Tick & 255), (byte)(f.Tick >> 8) }), "Same-tick guard send");
                sentSame = true;
            }
            var timer = Stopwatch.StartNew();
            double last = timer.Elapsed.TotalMilliseconds;
            while (timer.ElapsedMilliseconds < 12000)
            {
                lag.Pump();
                double now = timer.Elapsed.TotalMilliseconds;
                if (now - last < 1.5) { Thread.Yield(); continue; }
                float dt = (float)((now - last) * .001);
                last = now;
                if (!chosen && h.Phase == DuelPhase.Preparing && g.Phase == DuelPhase.Preparing &&
                    h.Room.RttMs >= 0 && g.Room.RttMs >= 0)
                {
                    // Both sides earn the second point by guarding the first shot perfectly.
                    // Arc's 42-tick windup leaves time to test normal guards even at 150 ms.
                    var deck = new List<string>(h.LocalDeck);
                    (deck[1], deck[2]) = (deck[2], deck[1]);
                    Require(h.Ready(deck, h.LocalReserve) && g.Ready(deck, g.LocalReserve), "Ready");
                    chosen = true;
                }
                if (!started && h.Phase == DuelPhase.Fighting && g.Phase == DuelPhase.Fighting)
                {
                    Require(h.InputDelayTicks == g.InputDelayTicks && h.InputDelayTicks >= 3 &&
                        h.InputDelayTicks <= 24, "Unequal or invalid delay");
                    if (rtt >= 100) Require(h.DuelLatent && g.DuelLatent, "Missing RTT alert");
                    started = true;
                }
                Order a = default, b = default;
                if (started)
                {
                    int tick = Math.Min(h.Fight.Tick, g.Fight.Tick);
                    if (launched == guarded && launched < 4 && tick >= 10 + launched * 85)
                    {
                        var attack = new Order(launched < 2 ? Act.Shot : Act.Right);
                        if (launched % 2 == 0) a = attack;
                        else b = attack;
                        launched++;
                    }
                    if (launched > guarded)
                    {
                        var defender = guarded % 2 == 0 ? g : h;
                        // First pair targets seven ticks before impact, second pair targets
                        // fifteen. The production twelve-tick perfect window stays unchanged.
                        int lead = guarded < 2 ? 7 : 15;
                        foreach (var hit in defender.Fight.Pending)
                        {
                            if (hit.Owner.Side == defender.LocalSide ||
                                hit.At - defender.Fight.Tick - defender.InputDelayTicks > lead) continue;
                            if (defender == h) a = new Order(Act.Guard); else b = new Order(Act.Guard);
                            guarded++;
                            break;
                        }
                    }
                    if (sameTick < 0 && h.Fight.Tick >= 375)
                    {
                        sameTick = h.Fight.Tick;
                        a = new Order(Act.Guard);
                    }
                    if (tick > 445 && !staleSent)
                    {
                        Require(h.DroppedInputs == 0 && h.RemoteDroppedInputs == 0,
                            "Live input lost at " + rtt + " ms, delay=" + h.InputDelayTicks);
                        if (jitter)
                        {
                            // A real fresh edge, delayed far beyond its deadline.
                            lag.StallGuest();
                            b = new Order(Act.Guard);
                        }
                        else Require(g.Room.SendInput(new byte[] { 1, new Order(Act.Guard).Code, 0, 0 }), "Stale test");
                        staleSent = true;
                    }
                    if (tick >= 505 && g.DroppedInputs == 1) break;
                }
                // Give jitter runs the full countdown for multiple RTT samples.
                float hostDt = !jitter && h.Phase == DuelPhase.Countdown ? .075f : dt;
                h.Pump(hostDt, a); g.Pump(dt, b, Observe);
                lag.Pump();
                Require(h.Phase != DuelPhase.Offline && g.Phase != DuelPhase.Offline, "Session closed");
            }
            Require(started && guarded == 4, "Timed out in delayed guard scenario");
            foreach (var side in new[] { h, g })
            {
                Require(side.Fight.Rules.perfectTicks == 12, "Window changed");
                Require(side.Fight.A.Stats.Perfect == 1 && side.Fight.B.Stats.Perfect == 1 &&
                    side.Fight.A.Stats.Blocks == 1 && side.Fight.B.Stats.Blocks == 1,
                    "Asymmetric guard outcome at " + rtt + " ms");
                Require(side.ConfirmedTick > 0, "Missing tick acknowledgment");
                int expected = sameTick + side.InputDelayTicks;
                Require(sentSame && side.Fight.A.LastGuard == expected && side.Fight.B.LastGuard == expected,
                    "Equal observation guards did not share the target tick or a late guard was accepted");
            }
            Require(h.RemoteDroppedInputs == 1 && g.DroppedInputs == 1 &&
                h.RemoteMissedEdges == 1 && g.LocalMissedEdges == 1 && g.LateShotCount == 0, "Late edge totals");
            Pass($"RTT {rtt} ms, jitter {jitter}, measured {h.Room.RttMs} ms, delay {h.InputDelayTicks} ticks, " +
                $"A/B one perfect + one block each, same guard tick {h.Fight.A.LastGuard}, ack {h.ConfirmedTick}, late edge 1");
        }
    }
}
