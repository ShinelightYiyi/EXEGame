using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using Neon.Net;
using Neon.Pulse;

// Local, in-memory fixtures only. Never log addresses, room codes, deck IDs or replay payloads.
internal static partial class SessionCheck
{
    static int recoveryGroups;
    static void Recovered(string label)
    {
        Console.WriteLine("PASS recovery " + (++recoveryGroups) + " " + label);
    }

    static void Until(Func<bool> ready, Action pump, string error, int timeout = 3000)
    {
        var w = Stopwatch.StartNew();
        while (!ready() && w.ElapsedMilliseconds < timeout) { pump(); Thread.Sleep(1); }
        Require(ready(), error);
    }

    static void Sync(Pair p)
    {
        Until(() => p.H.Fight.Tick == p.G.Fight.Tick, () => p.Pump(0), "Guest did not catch up");
        p.Same();
    }

    static void Suspend(Pair p)
    {
        p.G.Room.DisconnectPeer();
        Until(() => p.H.Phase == DuelPhase.Reconnecting, () => p.H.Pump(0), "Host did not suspend");
        Require(p.H.DisconnectCount == 1 && p.H.ReconnectSecondsLeft > 0, "Incorrect disconnect quota");
    }

    static void Rejoin(Pair p)
    {
        int old = p.GuestTicks;
        int tick = p.H.Fight.Tick;
        p.Wait(DuelPhase.Countdown, 0);
        Require(p.H.Resuming && p.G.Resuming && p.G.CountdownTicks == 2 * Fight.Hz,
            "Recovery countdown missing");
        Require(p.H.Fight.Tick == tick && p.G.Fight.Tick == tick && old == p.GuestTicks,
            "Historical simulation emitted live events");
        p.Same();
    }

    static void LobbyAndCountdown()
    {
        using (var p = new Pair())
        {
            Require(p.G.Ready(p.book.deck, p.book.reserve), "Guest lobby submit");
            Until(() => p.H.RemoteReady, () => p.Pump(0), "Host did not see lobby submit");
            p.G.Room.DisconnectPeer();
            p.Wait(DuelPhase.Preparing, 0);
            Require(!p.H.RemoteReady && !p.G.LocalReady && p.H.DisconnectCount == 0 &&
                p.G.DisconnectCount == 0 && p.H.Fight == null && p.G.OpponentDeck.Count == 0,
                "Pregame disconnect consumed grace or leaked a draft");
            Require(p.H.Ready(p.book.deck, p.book.reserve) && p.G.Ready(p.book.deck, p.book.reserve),
                "Ready after pregame disconnect");
            p.Wait(DuelPhase.Countdown, 0);
            p.Pump(.125f);
            int remaining = p.H.CountdownTicks;
            Require(remaining > 0 && remaining < 360, "Expected an active countdown");
            Suspend(p);
            p.H.Pump(.25f);
            Require(p.H.CountdownTicks == remaining, "Original countdown advanced while disconnected");
            Rejoin(p);
            for (int n = 0; n < 8; n++) p.Pump(.25f, new Order(Act.Guard), new Order(Act.Guard));
            Until(() => !p.G.Resuming, () => p.Pump(0), "Recovery countdown did not end");
            Require(p.H.CountdownTicks == remaining && p.H.Fight.Tick == 0, "Countdown not restored");
            p.Wait(DuelPhase.Fighting);
            p.Pump(.2f);
            Sync(p);
            Require(p.H.Fight.A.LastGuard < 0 && p.H.Fight.B.LastGuard < 0, "Frozen guard carried over");
            Recovered("lobby ready cleared without penalty, resumed original countdown, no queued guards");
        }
    }

    static void VersionsWhilePaused()
    {
        var legacy = Book(); legacy.version = 1;
        bool refused = false;
        try { using (var invalid = new DuelSession(legacy)) { } }
        catch (ArgumentException) { refused = true; }
        Require(refused, "Old data version accepted");
        using (var p = new Pair())
        {
            p.Start();
            p.Pump(.1f);
            Suspend(p);
            int paused = p.H.Fight.Tick;
            var other = Book(); other.rules.perfectTicks++;
            using (var wrong = new DuelSession(other))
            {
                Require(wrong.Join("127.0.0.1", p.H.Room.Port, Code), "Start mismatch join");
                Until(() => wrong.Room.State == RoomState.Failed && p.H.Room.State == RoomState.Listening,
                    () => { p.H.Pump(.05f); wrong.Pump(0); }, "Mismatch was not rejected");
                Require(wrong.Fight == null && wrong.OpponentDeck.Count == 0 && wrong.LastError.Length > 0,
                    "Mismatched version received game state");
            }
            Require(p.H.Fight.Tick == paused && p.H.DisconnectCount == 1 && p.H.Winner == -1,
                "Failed handshake altered frozen match");
            Rejoin(p);
            Recovered("old data and mismatched combat rules rejected without consuming the valid recovery");
        }
    }

    static void IntervalRecovery()
    {
        using (var p = new Pair())
        {
            p.Start();
            p.Wait(DuelPhase.Intermission, .25f, new Order(Act.Shot));
            var main = new List<string>(p.book.deck);
            var spare = new List<string>(p.book.reserve);
            (main[2], spare[0]) = (spare[0], main[2]);
            Require(p.G.Ready(main, spare), "Sideboard submit");
            Until(() => p.H.RemoteReady, () => p.Pump(0), "Sideboard missing at host");
            for (int n = 0; n < 15; n++) p.Pump(.25f);
            int left = p.H.CountdownTicks;
            Suspend(p);
            for (int n = 0; n < 100; n++) p.H.Pump(.25f);
            Require(p.H.CountdownTicks == left, "Frozen sideboard timeout");
            Rejoin(p);
            p.Wait(DuelPhase.Intermission, .25f);
            Require(p.H.LocalReady == false && p.H.RemoteReady && p.G.LocalReady &&
                p.G.LocalDeck[2] == main[2] && p.H.Round == 1 && p.H.WinsA == 1,
                "Pending sideboard or score changed");
            PublicDeck(p.H, p.book.deck);
            Require(p.H.Ready(p.book.deck, p.book.reserve), "Host confirm after recovery");
            p.Wait(DuelPhase.Fighting);
            PublicDeck(p.H, main);
            Require(p.G.Round == 2 && p.G.Fight.A.Cell == 9 && p.G.Fight.B.Cell == 9, "Wrong resumed spawn");
            int t = p.G.Fight.Tick;
            Require(p.G.Room.SendInput(new byte[] { 1, new Order(Act.Guard).Code, (byte)t, (byte)(t >> 8) }),
                "Old-round fixture");
            p.Pump(0); p.Pump(0); p.Pump(.25f);
            Sync(p);
            Require(p.H.Fight.B.LastGuard < 0 && p.H.RemoteMissedEdges == 0, "Old-round edge accepted");
            Recovered("intermission freeze, locked guest swap, unchanged public view, old-round input ignored");
        }
    }

    static void MaxHistory()
    {
        using (var p = new Pair())
        {
            p.Start();
            const int end = Fight.RoundTicks + 10 * Fight.Hz;
            while (p.H.Fight.Tick < end - 1)
                p.Pump(Math.Min(30, end - 1 - p.H.Fight.Tick) / (float)Fight.Hz);
            Sync(p);
            Require(p.H.Fight.Tick == end - 1, "Overtime boundary missed");
            Suspend(p);
            var watch = Stopwatch.StartNew();
            Rejoin(p);
            long ms = watch.ElapsedMilliseconds;
            p.Wait(DuelPhase.Intermission, .25f);
            Require(p.H.DrawStreak == 1 && p.G.DrawStreak == 1 &&
                p.H.Fight.Tick == end && p.G.Fight.Tick == end, "Final tick double-scored");
            Recovered("10199 ticks rebuilt, final overtime tick once, loopback reconnect incl. replay " + ms + " ms");
        }
    }

    static void Stalls()
    {
        using (var p = new Pair())
        {
            p.Start();
            int tick = p.H.Fight.Tick;
            p.Pump(float.NaN); p.Pump(float.PositiveInfinity); p.Pump(-.25f);
            Require(p.H.Fight.Tick == tick, "Bad dt advanced the clock");
            p.Pump(10);
            Require(p.H.Fight.Tick == tick + 30, "Frame cap broken");
            for (int n = 0; n < 30; n++) p.H.Pump(1f / Fight.Hz);
            Sync(p);
            Require(p.H.DisconnectCount == 0, "Short stall treated as disconnect");
            var elapsed = Stopwatch.StartNew();
            Until(() => p.H.Phase == DuelPhase.Reconnecting, () => p.H.Pump(0), "No silence detection", 3500);
            Require(elapsed.ElapsedMilliseconds >= 950 && p.H.DisconnectCount == 1, "Unexpected silence handling");
            int frozen = p.H.Fight.Tick;
            p.H.Pump(.25f, new Order(Act.Shot));
            Require(p.H.Fight.Tick == frozen, "Host advanced while guest stalled");
            Rejoin(p);
            Recovered("invalid delta, 30-tick frame cap, short catch-up and real 1.2s heartbeat timeout");
        }
    }

    static void CompareReplay(Fight expected, Fight actual)
    {
        Require(expected.Tick == actual.Tick && expected.Seed == actual.Seed &&
            expected.Pending.Count == actual.Pending.Count && expected.NextId == actual.NextId &&
            expected.Winner == actual.Winner && expected.Walls.Count == actual.Walls.Count,
            "Replay timeline differs at " + expected.Tick);
        for (int i = 0; i < expected.Pending.Count; i++)
        {
            var e = expected.Pending[i]; var a = actual.Pending[i];
            Require(e.At == a.At && e.Mask == a.Mask && e.Owner.Side == a.Owner.Side &&
                e.Cast.Id == a.Cast.Id && e.Nullified == a.Nullified, "Replay pending strike mismatch");
        }
        for (int i = 0; i < 2; i++)
        {
            var e = expected.Units[i]; var a = actual.Units[i];
            Require(e.Hp == a.Hp && e.Sp == a.Sp && e.Meter == a.Meter && e.Shield == a.Shield &&
                e.Cell == a.Cell && e.Fuel == a.Fuel && e.Lock == a.Lock && e.Action == a.Action &&
                e.GuardAt == a.GuardAt && e.LastGuard == a.LastGuard && e.Stats.Damage == a.Stats.Damage &&
                e.Stats.Perfect == a.Stats.Perfect && e.Stats.Skills == a.Stats.Skills &&
                e.Stack.Count == a.Stack.Count && e.Bin.Count == a.Bin.Count, "Replay unit differs at " + expected.Tick);
            for (int j = 0; j < 2; j++)
                Require(e.Hand[j]?.id == a.Hand[j]?.id && e.Refill[j] == a.Refill[j], "Replay hand mismatch");
            for (int j = 0; j < e.Stack.Count; j++) Require(e.Stack[j].id == a.Stack[j].id, "Draw pile mismatch");
            for (int j = 0; j < e.Bin.Count; j++) Require(e.Bin[j].id == a.Bin[j].id, "Discard pile mismatch");
        }
    }

    static void ReplayAcrossLoss()
    {
        using (var p = new Pair())
        {
            p.Start();
            Sync(p);
            int seed = p.H.Fight.Seed;
            const int end = 218;
            var host = new Order[end + 1]; var guest = new Order[end + 1];
            Fight Reference()
            {
                var f = new Fight(Book(), seed, true);
                f.AddHero(0, 5); f.AddHero(1, 5);
                return f;
            }
            var reference = Reference();
            while (reference.Tick < p.H.Fight.Tick) reference.Step();
            while (reference.Tick < end)
            {
                int now = reference.Tick;
                if (now == 93)
                {
                    Require(reference.Pending.Count > 0, "No strike pending when disconnected");
                    // Neither peer may retain an input which has not reached its target tick.
                    p.Pump(0, new Order(Act.Step, 0, 1), new Order(Act.Dash, 0, 1));
                    Suspend(p);
                    Rejoin(p);
                    CompareReplay(reference, p.G.Fight);
                    p.Wait(DuelPhase.Fighting, .25f);
                    Require(p.H.Fight.Tick == now, "Warm-up advanced live replay");
                }
                var a = now == 6 ? new Order(Act.Shot) : now == 65 ? new Order(Act.Left) :
                    now == 165 ? new Order(Act.Step, 0, 1) : default;
                var b = now == 32 ? new Order(Act.Guard) : now == 67 ? new Order(Act.Right) :
                    now == 136 ? new Order(Act.Shot) : default;
                if (a.Key != Act.Idle || b.Key != Act.Idle)
                {
                    int accepted = now + p.H.InputDelayTicks;
                    host[accepted] = a; guest[accepted] = b;
                    p.Pump(0, a, b);
                    Thread.Sleep(1);
                    p.Pump(0);
                }
                p.Pump(1f / Fight.Hz);
                Sync(p);
                reference.Step(host[now + 1], guest[now + 1]);
                CompareReplay(reference, p.H.Fight);
                CompareReplay(reference, p.G.Fight);
            }
            Require(reference.B.Stats.Perfect == 1 && reference.A.Stats.Skills == 1 &&
                reference.B.Stats.Skills == 1 && p.H.DroppedInputs + p.G.DroppedInputs == 0,
                "Mixed replay fixture did not exercise guards and cards");
            var repeat = Reference();
            for (int i = 1; i <= end; i++) repeat.Step(host[i], guest[i]);
            CompareReplay(reference, repeat);
            Recovered("218-step offline replay vs both peers, pending attack retained, unscheduled inputs cleared");
        }
    }

    static void RepeatedRooms()
    {
        using (var p = new Pair())
        {
            int port = p.H.Room.Port;
            for (int game = 0; game < 3; game++)
            {
                if (game > 0)
                {
                    p.H.Close(); p.G.Close();
                    Require(p.H.Host(port, Code) && p.G.Join("127.0.0.1", port, Code), "Same-port reopen");
                    p.Wait(DuelPhase.Preparing, 0);
                }
                foreach (var s in new[] { p.H, p.G })
                    Require(s.Winner == -1 && s.ForfeitSide == -1 && s.Round == 1 && s.WinsA == 0 &&
                        s.WinsB == 0 && s.DrawStreak == 0 && s.Fight == null && s.OpponentDeck.Count == 0 &&
                        s.DisconnectCount == 0 && !s.LocalReady && !s.RemoteReady && s.DroppedInputs == 0,
                        "Previous match state escaped into the next match");
                p.Start();
                if (game == 0)
                {
                    p.Wait(DuelPhase.Finished, .25f);
                    Require(p.H.Winner == 2 && p.G.Winner == 2, "First game draw missing");
                }
                else if (game == 1)
                {
                    p.Wait(DuelPhase.Finished, .25f, new Order(Act.Shot));
                    Require(p.H.Winner == 0 && p.G.Winner == 0, "Second game result missing");
                }
                else
                {
                    p.Pump(.25f); Sync(p);
                    Require(p.H.Fight.A.Hp == p.H.Fight.A.Max && p.H.Fight.B.Hp == p.H.Fight.B.Max,
                        "Prior actions replayed after reopen");
                }
            }
            Recovered("three matches on one ephemeral port, draw then win then clean restart");
        }
    }

    // Normal joins between owned fixtures. No actual player data is used.
    static void SeatBinding()
    {
        using (var p = new Pair())
        using (var replacement = new DuelSession(Book()))
        {
            p.Start();
            p.Pump(.25f);
            Suspend(p);
            Require(replacement.Join("127.0.0.1", p.H.Room.Port, Code), "Replacement join");
            Until(() => replacement.Fight != null || replacement.Room.State == RoomState.Failed ||
                replacement.Phase == DuelPhase.Offline, () => { p.H.Pump(0); replacement.Pump(0); },
                "No join policy response");
            Require(replacement.Room.State == RoomState.Failed && replacement.Fight == null &&
                replacement.OpponentDeck.Count == 0 && replacement.Room.SessionId == 0 &&
                p.H.DisconnectCount == 1 && p.H.Phase == DuelPhase.Reconnecting && p.H.Room.PeerBound,
                "New session received a reserved seat or altered recovery state");
            Rejoin(p);
            Require(p.G.Room.PeerBound, "Original seat no longer bound");
            Recovered("same-code replacement rejected before snapshot, original guest still resumes");
        }
        using (var p = new Pair())
        {
            p.Start();
            int port = p.H.Room.Port;
            p.H.Close();
            Require(p.H.Host(port, Code), "Recreate room");
            Until(() => p.G.Phase == DuelPhase.Offline || p.G.Phase == DuelPhase.Preparing,
                () => { p.H.Pump(.01f); p.G.Pump(.01f); }, "Unidentified replacement lobby");
            Require(p.H.Phase == DuelPhase.Waiting && p.G.Phase == DuelPhase.Offline &&
                !p.H.Room.PeerBound && !p.G.Room.PeerBound && p.G.HostUnavailable &&
                p.G.Winner == -1 && p.G.Fight == null, "Guest auto-joined a replacement room");
            Require(p.G.Join("127.0.0.1", port, Code), "Explicit new join");
            p.Wait(DuelPhase.Preparing, 0);
            Require(p.H.Room.PeerBound && p.G.Room.PeerBound && p.G.OpponentDeck.Count == 0 &&
                !p.G.LocalReady && !p.G.HostUnavailable, "Clean explicit join failed");
            Recovered("same-code replacement lobby not auto-joined, deliberate new join binds a new seat");
        }
    }

    static void RecoveryChecks()
    {
        LobbyAndCountdown();
        VersionsWhilePaused();
        IntervalRecovery();
        MaxHistory();
        Stalls();
        ReplayAcrossLoss();
        RepeatedRooms();
        SeatBinding();
        Console.WriteLine("RECOVERY_CHECK_OK " + recoveryGroups + " groups");
    }
}
