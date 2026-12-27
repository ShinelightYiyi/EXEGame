using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using Neon;
using Neon.Pulse;

// All sockets here belong to this process. No Unity, frame renderer, saved player data
// or external host is involved. A "presentation" is the state LEFT after one Pump.
internal static partial class SessionCheck
{
    static int qualityGroups;
    static void Quality(string result) => Console.WriteLine("PASS quality " + (++qualityGroups) + " " + result);
    const float OneTick = 1f / Fight.Hz;
    static void HostTo(Pair p, int tick)
    {
        Require(p.H.Fight.Tick <= tick, "Test tried to rewind the host");
        while (p.H.Fight.Tick < tick)
        {
            p.H.Pump(OneTick);
            Require(p.H.Phase == DuelPhase.Fighting, "Unexpected host state " + p.H.LastError);
        }
    }

    // One stationary defender, one shot. Use only normal public input paths. Stop
    // with the guest looking at the last displayed tick of the perfect window.
    static int ShotCue(Pair p)
    {
        p.Start(); Sync(p);
        p.H.Pump(OneTick, new Order(Act.Shot));
        HostTo(p, p.H.Fight.Tick - 1 + p.H.InputDelayTicks);
        int hit = p.H.Fight.Pending[0].At;
        HostTo(p, hit - p.H.InputDelayTicks);
        Sync(p);
        var f = p.G.Fight;
        Require(f.Pending.Count == 1 && f.Pending[0].Blockable && f.Pending[0].Hits(f.B) &&
            f.Pending[0].Warn <= f.Tick && f.Pending[0].At - f.Tick - p.G.InputDelayTicks == 0 &&
            f.B.GuardReady <= hit && f.B.StunUntil <= hit && !f.B.Moving && !f.B.Guarding,
            "Expected a usable last-tick guard cue");
        return hit;
    }

    static void GuardAtAge(Pair p, int age)
    {
        HostTo(p, p.G.Fight.Tick + age);
        p.G.Pump(0, new Order(Act.Guard));
        Until(() => p.H.RemoteInputAgeTicks == age, () => p.Pump(0), "No guest guard observed");
    }

    static void Deadline()
    {
        foreach (bool late in new[] { false, true })
        using (var p = new Pair())
        {
            int hit = ShotCue(p), delay = p.H.InputDelayTicks;
            GuardAtAge(p, delay - (late ? 0 : 1));
            HostTo(p, hit); Sync(p);
            CompareReplay(p.H.Fight, p.G.Fight);
            Require(p.H.Fight.B.Stats.Perfect == (late ? 0 : 1) &&
                p.H.RemoteMissedEdges == (late ? 1 : 0) && p.H.RemoteLateShotCount == 0 &&
                p.H.Fight.Rules.perfectTicks == 12, "Authoritative guard deadline changed");
            Quality($"displayed guard D={delay}, host age={p.H.RemoteInputAgeTicks}, " +
                $"perfect={p.G.Fight.B.Stats.Perfect}, missed edges={p.H.RemoteMissedEdges}");
        }
    }

    static void FrozenEdge()
    {
        using (var p = new Pair())
        {
            int hit = ShotCue(p);
            GuardAtAge(p, 1);
            HostTo(p, hit - 1); Sync(p);
            int hp = p.H.Fight.B.Hp;
            Require(p.H.RemoteMissedEdges == 0 && p.H.Fight.B.LastGuard < 0, "Guard not pending");
            Suspend(p); Rejoin(p);
            CompareReplay(p.H.Fight, p.G.Fight);
            p.Wait(DuelPhase.Fighting, .025f);
            Require(p.H.Fight.Tick == hit - 1, "Warm-up changed the impact timeline");
            p.G.Pump(0, new Order(Act.Guard));
            p.Pump(OneTick); Sync(p);
            CompareReplay(p.H.Fight, p.G.Fight);
            Quality($"one tick before impact, cold resume hp loss={hp - p.H.Fight.B.Hp}, " +
                $"perfect={p.H.Fight.B.Stats.Perfect}, reported missed edges={p.H.RemoteMissedEdges}");
        }
    }

    static void CatchUp()
    {
        using (var p = new Pair())
        {
            p.Start(); Sync(p);
            int start = p.G.Fight.Tick, maxBatch = 0, shown = 0, callbacks = 0, warnings = 0, hurts = 0;
            int deadline = start + p.H.InputDelayTicks + p.H.Fight.Rules.shotTicks;
            // Advance at 120 Hz while only the guest stops polling for < 0.5 seconds.
            p.H.Pump(OneTick, new Order(Act.Shot));
            HostTo(p, deadline + 1);
            Thread.Sleep(5);
            Until(() => p.H.Fight.Tick == p.G.Fight.Tick, () =>
            {
                int first = callbacks;
                p.G.Pump(.1f, default, f =>
                {
                    Require(f.Tick == start + ++callbacks, "Missing catch-up callback");
                    foreach (var e in f.Events)
                    {
                        if (e.Kind == PulseEvent.Warn) warnings++;
                        if (e.Kind == PulseEvent.Damage) hurts++;
                    }
                });
                if (p.G.Fight.Pending.Count > 0) shown++;
                maxBatch = Math.Max(maxBatch, callbacks - first);
            }, "Guest stalled");
            CompareReplay(p.H.Fight, p.G.Fight);
            Require(warnings == 1 && hurts == 1 && callbacks == deadline + 1 - start &&
                p.H.DisconnectCount == 0 && p.G.DisconnectCount == 0, "Catch-up damaged the event stream");
            Quality($"guest stall {callbacks} ticks; max callbacks/pump={maxBatch}, " +
                $"warning events={warnings}, presented threat samples={shown}, damage events={hurts}");
        }
    }

    static void Divergence()
    {
        // Simulate an inconsistent local model, without changing any packet.
        using (var p = new Pair())
        {
            p.Start(); Sync(p);
            int at = p.H.Fight.Tick;
            p.G.Fight.A.GuardReady = at + 500;
            int callbacks = 0, latent = 0;
            void Poll()
            {
                p.G.Pump(0, default, f => callbacks++);
            }
            for (int i = 0; i < 8; i++)
            {
                p.H.Pump(OneTick);
                Until(() => p.G.Phase == DuelPhase.Offline || p.G.Fight.Tick == p.H.Fight.Tick, Poll, "Drift poll");
                if (p.G.Phase == DuelPhase.Offline) break;
                latent++;
            }
            callbacks = 0;
            if (p.G.Phase != DuelPhase.Offline)
            {
                p.H.Pump(.10f, new Order(Act.Guard));
                HostTo(p, at + 8 + Math.Max(12, p.H.InputDelayTicks));
                Until(() => p.G.Phase == DuelPhase.Offline, Poll, "A divergent guard did not stop the match");
            }
            Require(p.G.Fight == null && p.G.Winner == -1 && !string.IsNullOrEmpty(p.G.LastError),
                "Guest kept a result after desync");
            Quality($"local guard-cooldown drift detected; undetected ticks={latent}, " +
                $"callbacks before rejected batch closed={callbacks}, result suppressed");
        }
    }

    static void WhiteDeadline()
    {
        for (int delay = 0; delay <= 1; delay++)
        using (var p = new Pair())
        {
            p.Start(); Sync(p);
            int start = p.H.Fight.Tick;
            p.H.Pump(OneTick, new Order(Act.Left));
            HostTo(p, start + p.H.InputDelayTicks);
            var strike = p.H.Fight.Pending[0];
            Require(strike.Kind == AttackKind.White && strike.Hits(p.H.Fight.B), "White warning fixture");
            int travel = p.H.Fight.Rules.moveTicks;
            HostTo(p, strike.At - travel - p.H.InputDelayTicks + delay);
            Sync(p);
            int left = strike.At - p.G.Fight.Tick - p.G.InputDelayTicks;
            int hp = p.H.Fight.B.Hp;
            p.H.Pump(OneTick);
            p.G.Pump(0, new Order(Act.Step, 1));
            Until(() => p.H.RemoteInputAgeTicks == 1, () => p.Pump(0), "No guest step observed");
            HostTo(p, strike.At); Sync(p);
            CompareReplay(p.H.Fight, p.G.Fight);
            int lost = hp - p.G.Fight.B.Hp;
            Require((lost > 0) == (delay > 0) && p.H.RemoteMissedEdges == 0, "Move deadline");
            Quality($"white hit: input lead={left}, travel={travel}, hp loss={lost}, missed edges=0");
        }
    }

    static void LiveEquivalent(Fight a, Fight b)
    {
        CompareReplay(a, b);
        Require(a.TargetAt == b.TargetAt && a.TargetCell == b.TargetCell, "Arena target drift");
        for (int i = 0; i < 2; i++)
        {
            var x = a.Units[i]; var y = b.Units[i];
            Require(x.GuardReady == y.GuardReady && x.DashReady == y.DashReady && x.CastReady == y.CastReady &&
                x.SwapReady == y.SwapReady && x.StunUntil == y.StunUntil && x.Arrival == y.Arrival &&
                x.Destination == y.Destination && x.Buffer.Code == y.Buffer.Code && x.BufferedUntil == y.BufferedUntil &&
                x.ComboUntil == y.ComboUntil && x.ShuffleEnd == y.ShuffleEnd && x.LastNormal == y.LastNormal &&
                x.BoostUntil == y.BoostUntil && x.Claimed == y.Claimed && x.GroundTicks == y.GroundTicks &&
                x.Shields.Count == y.Shields.Count && x.Stats.Evades == y.Stats.Evades,
                "Cooldown, movement, shield or target drift at " + a.Tick);
            for (int j = 0; j < x.Shields.Count; j++)
                Require(x.Shields[j].Until == y.Shields[j].Until && x.Shields[j].Value == y.Shields[j].Value,
                    "Shield expiry mismatch");
        }
        for (int i = 0; i < a.Pending.Count; i++)
        {
            var x = a.Pending[i]; var y = b.Pending[i];
            Require(x.Locked == y.Locked && x.Warn == y.Warn && x.Cast.GuardPaid == y.Cast.GuardPaid &&
                x.Beat.group == y.Beat.group && x.AimedAt == y.AimedAt && x.Cast.Charged == y.Cast.Charged,
                "Pending attack state drift at " + a.Tick);
        }
    }

    static void Exchanges()
    {
        using (var p = new Pair())
        {
            p.Start();
            var times = new List<long>(4096);
            int gc = GC.CollectionCount(0);
            for (int round = 1; round <= 2; round++)
            {
                Sync(p);
                int start = p.H.Fight.Tick;
                while (p.H.Phase == DuelPhase.Fighting)
                {
                    int t = p.H.Fight.Tick - start;
                    Order a = default, b = default;
                    switch (t)
                    {
                        case 0: a = new Order(Act.Shot); break;
                        case 26: b = new Order(Act.Guard); break;
                        case 64: b = new Order(Act.Shot); break;
                        case 88: a = new Order(Act.Guard); break;
                        case 134: a = new Order(Act.Step, 0, 1); b = new Order(Act.Dash, 1); break;
                        case 164: a = new Order(Act.Dash, -1); b = new Order(Act.Step, 0, 1); break;
                        case 198: a = new Order(Act.Left); b = new Order(Act.Right); break;
                        case 232: b = new Order(Act.Step, -1); break;
                        case 286: a = new Order(Act.Right); b = new Order(Act.Left); break;
                        case 322: a = new Order(Act.Step, 1); break;
                        case 370: a = b = new Order(Act.Step, 1); break;
                        case 396: a = b = new Order(Act.Blade); break;
                        case 448: a = b = new Order(Act.Shot); break;
                        case 504: a = b = new Order(Act.SwapLeft); break;
                        default: if (t >= 548) a = new Order(Act.Shot); break;
                    }
                    // Synthetic 60 Hz input cadence. Keep frame clocks frozen while
                    // waiting for a TCP read so OS scheduling cannot change the script.
                    if (b.Key != Act.Idle)
                    {
                        p.Pump(0, a, b);
                        Thread.Sleep(1);
                        p.Pump(0);
                        a = b = default;
                    }
                    long stamp = Stopwatch.GetTimestamp();
                    p.Pump(2 * OneTick, a, b);
                    times.Add(Stopwatch.GetTimestamp() - stamp);
                    Sync(p);
                    LiveEquivalent(p.H.Fight, p.G.Fight);
                    if (round == 1 && t == 222)
                    {
                        Require(p.H.Fight.Pending.Count > 0, "No pending attack at reconnect");
                        Suspend(p); Rejoin(p);
                        LiveEquivalent(p.H.Fight, p.G.Fight);
                        for (int i = 0; i < 80; i++) p.Pump(.025f);
                        p.Wait(DuelPhase.Fighting, 0);
                        Sync(p);
                    }
                    Require(t <= Fight.RoundTicks + Fight.Hz * 10, "Battle did not end");
                }
                var fight = p.H.Fight;
                Require(fight.Winner == 0 && fight.A.Stats.Perfect == 1 && fight.B.Stats.Perfect == 1 &&
                    fight.A.Stats.Skills == 2 && fight.B.Stats.Skills == 2 &&
                    fight.A.Cell != (round == 1 ? 5 : 9) && fight.B.Cell != (round == 1 ? 5 : 9) &&
                    p.H.DroppedInputs == 0 && p.H.RemoteDroppedInputs == 0, "Incomplete mixed exchange");
                Quality($"round {round} at {fight.Tick} ticks: both guarded, moved, dashed, cast twice, " +
                    $"swapped and fired; disconnects={p.H.DisconnectCount}, equal snapshots after each frame");
                if (round == 1)
                {
                    Require(p.G.Phase == DuelPhase.Intermission, "Wrong guest intermission");
                    var deck = new List<string>(p.book.deck);
                    var reserve = new List<string>(p.book.reserve);
                    (deck[2], reserve[0]) = (reserve[0], deck[2]);
                    Require(p.G.Ready(deck, reserve) && p.H.Ready(p.book.deck, p.book.reserve), "Sideboard choice");
                    p.Wait(DuelPhase.Countdown, 0);
                    PublicDeck(p.H, deck);
                    p.Wait(DuelPhase.Fighting, .025f);
                }
            }
            int collections = GC.CollectionCount(0) - gc;
            Require(p.H.Phase == DuelPhase.Finished && p.G.Phase == DuelPhase.Finished &&
                p.HostTicks == p.GuestTicks && p.H.WinsA == 2, "Callbacks or match result drifted");
            Playback(p);
            Require(p.H.SetRematch() && p.G.SetRematch(), "Rematch vote");
            FreshLobby(p, 2);
            p.Start();
            Require(p.H.Fight.A.Cell == 5 && p.G.Fight.B.Cell == 5, "Bad rematch spawn");
            times.Sort();
            double Us(int pct) => times[(times.Count - 1) * pct / 100] * 1000000.0 / Stopwatch.Frequency;
            Quality($"replay and fresh rematch; {times.Count} paired loopback pumps " +
                $"p50={Us(50):F1}us p95={Us(95):F1}us p99={Us(99):F1}us Gen0 during script={collections}");
        }
    }

    // Normal Pump calls only. Use the previous render sample, not the tick callback,
    // to choose inputs. The host remains at 60 Hz while guest cadence changes in play.
    static void RenderCadence()
    {
        using (var h = new DuelSession(Book()))
        using (var g = new DuelSession(Book()))
        using (var relay = new Lag(h, g, 30, true))
        {
            const int period = 300, shots = 12;
            var rates = new[] { 60, 30, 15 };
            int[] attempts = new int[3], perfect = new int[3], peak = new int[3], spikes = new int[3];
            bool[] pressed = new bool[shots], seen = new bool[shots];
            var timer = Stopwatch.StartNew();
            double ha = 0, ga = 0, hostDue = 0, guestDue = 0;
            int fired = 0, received = 0, initialRtt = -1;
            bool ready = false;
            while (timer.ElapsedMilliseconds < 18000)
            {
                relay.Pump();
                double now = timer.Elapsed.TotalMilliseconds;
                if (!ready && h.Phase == DuelPhase.Preparing && g.Phase == DuelPhase.Preparing &&
                    h.Room.RttMs >= 0 && g.Room.RttMs >= 0)
                {
                    Require(h.Ready(h.LocalDeck, h.LocalReserve) && g.Ready(g.LocalDeck, g.LocalReserve), "Timed ready");
                    ready = true;
                }
                if (now >= hostDue)
                {
                    Order order = default;
                    if (h.Phase == DuelPhase.Fighting)
                    {
                        if (initialRtt < 0) initialRtt = h.Room.RttMs;
                        int due = 16 + fired / 4 * period + fired % 4 * 62;
                        if (fired < shots && h.Fight.Tick >= due)
                        {
                            order = new Order(Act.Shot);
                            fired++;
                        }
                    }
                    h.Pump((float)Math.Min(.1, (now - ha) * .001), order);
                    ha = now;
                    hostDue = Math.Max(hostDue + 1000.0 / 60, now + 1);
                }
                if (now >= guestDue)
                {
                    Order order = default;
                    int before = g.Fight?.Tick ?? 0, stage = Math.Min(2, before / period);
                    if (g.Phase == DuelPhase.Fighting)
                    {
                        if (now - ga > 1500.0 / rates[stage]) spikes[stage]++;
                        foreach (var hit in g.Fight.Pending)
                        {
                            if (!hit.Blockable || !hit.Hits(g.Fight.B) || hit.Warn > before) continue;
                            int n = hit.Cast.Id - 1, left = hit.At - before - g.InputDelayTicks;
                            if (left < 0 || left >= g.Fight.Rules.perfectTicks || pressed[n]) continue;
                            pressed[n] = true;
                            attempts[n / 4]++;
                            order = new Order(Act.Guard);
                            break;
                        }
                    }
                    int batch = 0;
                    g.Pump((float)Math.Min(.1, (now - ga) * .001), order, f =>
                    {
                        batch++;
                        foreach (var e in f.Events)
                        {
                            if (e.Kind == PulseEvent.Strike && e.Hit.Owner.Side == 0)
                            {
                                int n = e.Hit.Cast.Id - 1;
                                Require(!seen[n], "Repeated strike during timed run");
                                seen[n] = true;
                                received++;
                            }
                            if (e.Kind == PulseEvent.Perfect) perfect[(e.Hit.Cast.Id - 1) / 4]++;
                        }
                    });
                    peak[stage] = Math.Max(peak[stage], batch);
                    ga = now;
                    guestDue = Math.Max(guestDue + 1000.0 / rates[stage], now + 1);
                }
                relay.Pump();
                Require(h.Phase != DuelPhase.Offline && g.Phase != DuelPhase.Offline, "Timed endpoint closed");
                if (received == shots && g.Fight.Tick >= period * 3 && g.LocalMissedEdges == h.RemoteMissedEdges) break;
                if (Math.Min(hostDue, guestDue) - now > 1) Thread.Sleep(1); else Thread.Yield();
            }
            Require(fired == shots && received == shots && h.Fight.B.Hp == g.Fight.B.Hp &&
                h.InputDelayTicks == g.InputDelayTicks && h.Fight.Rules.perfectTicks == 12 &&
                h.RemoteMissedEdges == g.LocalMissedEdges && h.DisconnectCount == 0,
                "Timed telemetry or resolution diverged");
            int total = 0;
            for (int i = 0; i < rates.Length; i++)
            {
                total += attempts[i] - perfect[i];
                Console.WriteLine($"  guest target {rates[i]}Hz, attacks=4 displayed perfect cues={attempts[i]} " +
                    $"perfect={perfect[i]} peak ticks/pump={peak[i]} frames>1.5x budget={spikes[i]}");
            }
            Require(total == h.RemoteMissedEdges, "Timed guard mismatch without late input");
            Quality($"30ms relay + jitter, measured initial RTT={initialRtt}ms, host target 60Hz, " +
                $"D={h.InputDelayTicks} ticks, guest late guards={total}/{shots}, same final HP={g.Fight.B.Hp}");
        }
    }

    static void QualityChecks()
    {
        Deadline();
        FrozenEdge();
        CatchUp();
        Divergence();
        WhiteDeadline();
        Exchanges();
        RenderCadence();
        Console.WriteLine("QUALITY_CHECK_OK " + qualityGroups + " groups");
    }
}
