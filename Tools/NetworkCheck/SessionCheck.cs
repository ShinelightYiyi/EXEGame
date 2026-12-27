using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using Neon;
using Neon.Net;
using Neon.Pulse;

internal static partial class SessionCheck
{
    const string Code = "093451";
    static int groups;
    static CombatBook Book()
    {
        var b = new CombatBook();
        SignalDefaults.Populate(b);
        return b;
    }

    static void Require(bool ok, string message)
    {
        if (!ok) throw new InvalidOperationException(message);
    }

    static void Pass(string text) { Console.WriteLine("PASS session " + (++groups) + " " + text); }

    sealed class Pair : IDisposable
    {
        public readonly CombatBook book = Book();
        public readonly DuelSession H, G;
        public int HostTicks, GuestTicks;
        public Pair()
        {
            H = new DuelSession(book); G = new DuelSession(Book());
            Require(H.Host(0, Code), H.LastError);
            Require(G.Join("127.0.0.1", H.Room.Port, Code), G.LastError);
            Wait(DuelPhase.Preparing, 0);
            Require(H.OpponentDeck.Count == 0 && G.OpponentDeck.Count == 0, "Deck leaked in lobby");
        }
        public void Dispose() { H.Dispose(); G.Dispose(); }

        public void Pump(float dt, Order a = default, Order b = default)
        {
            H.Pump(dt, a, f => { Require(f.Tick > 0, "Host callback"); HostTicks++; });
            G.Pump(dt, b, f => { Require(f.Tick > 0, "Guest callback"); GuestTicks++; });
            Require(H.Phase != DuelPhase.Offline && G.Phase != DuelPhase.Offline, "Disconnected: " + H.LastError + G.LastError);
        }

        public void Wait(DuelPhase target, float dt = .1f, Order a = default, Order b = default)
        {
            var timer = Stopwatch.StartNew();
            for (int i = 0; i < 20000 && timer.ElapsedMilliseconds < 10000; i++)
            {
                Pump(dt, a, b);
                if (H.Phase == target && G.Phase == target) return;
                if (dt == 0 || (i % 32) == 0) Thread.Sleep(1);
                else Thread.Yield();
            }
            throw new Exception("Expected " + target + ", got " + H.Phase + "/" + G.Phase +
                " " + H.Room.State + "/" + G.Room.State + " " + H.LastError + " " + G.LastError);
        }

        public void Start()
        {
            Require(!G.Ready(book.deck, book.deck), "Bad reserve accepted");
            Require(G.Ready(book.deck, book.reserve), G.LastError);
            Require(!G.Ready(book.deck, book.reserve), "Ready accepted twice");
            Require(H.Ready(book.deck, book.reserve), H.LastError);
            Wait(DuelPhase.Countdown, 0);
            Require(H.CountdownTicks == 3 * Fight.Hz && G.CountdownTicks == H.CountdownTicks, "Countdown");
            Require(H.LocalSide == 0 && G.LocalSide == 1, "Wrong player assignment");
            Wait(DuelPhase.Fighting, .05f);
        }

        public void Same()
        {
            var a = H.Fight;
            var b = G.Fight;
            Require(a.Tick == b.Tick && a.Seed == b.Seed && a.Winner == b.Winner &&
                a.A.Hp == b.A.Hp && a.B.Hp == b.B.Hp && a.A.Sp == b.A.Sp && a.B.Sp == b.B.Sp &&
                a.Pending.Count == b.Pending.Count && a.A.Cell == b.A.Cell && a.B.Cell == b.B.Cell &&
                H.Round == G.Round && H.WinsA == G.WinsA && H.WinsB == G.WinsB &&
                H.DrawStreak == G.DrawStreak && H.Winner == G.Winner, "Simulation divergence");
        }
    }

    static void PublicDeck(DuelSession s, IList<string> opponent)
    {
        var deck = s.OpponentDeck;
        Require(deck.Count == 6 && deck.IsReadOnly, "Public deck must be read-only");
        var expected = new List<string>(opponent);
        expected.Sort(StringComparer.Ordinal);
        for (int i = 0; i < 6; i++)
            Require(deck[i] == expected[i], "Public deck included order, bench or pending replacement");
        try { deck[0] = "mutation"; throw new Exception("Writable deck"); }
        catch (NotSupportedException) { }
    }

    static byte[] GuestEdge(DuelSession client, Act key, int tick, int round = 1, int game = 0)
    {
        if (game == 0) game = client.MatchNumber;
        return new byte[] { (byte)round, new Order(key).Code, (byte)(tick & 255), (byte)(tick >> 8),
            (byte)(game & 255), (byte)(game >> 8) };
    }

    static void InputFlow()
    {
        using (var p = new Pair())
        {
            p.Start();
            var shot = new Order(Act.Shot);
            var h = p.H; var g = p.G;
            for (int i = 0; i < 100; i++) p.Pump(0);
            p.Same();
            int start = h.Fight.Tick + h.InputDelayTicks;
            for (int i = 0; i < 500; i++) p.Pump(0, shot, shot);
            Require(h.CoalescedShots == 499 && g.CoalescedShots == 499, "Same-tick repeats sent");
            int gap = h.Fight.Rules.shotInterval;
            for (int i = 0; h.Fight.Tick <= start + gap && i < 100; i++)
            {
                p.Pump(1f / Fight.Hz, shot, shot);
                if (h.Fight.Tick == start || h.Fight.Tick == start + gap)
                    Require(h.Fight.A.ActionStart == h.Fight.Tick && h.Fight.B.ActionStart == h.Fight.Tick,
                        "Merged shots changed first or next legal fire tick");
                Thread.Sleep(1);
            }
            Require(h.CoalescedShots > 510 && g.CoalescedShots > 510, "No cooldown suppression");
            Require(h.DroppedInputs == 0 && h.RemoteDroppedInputs == 0, "Merged shots counted as losses");
            Pass("500 same-tick shots per peer merged, first shot and legal fire interval preserved");
        }
        using (var p = new Pair())
        {
            p.Start();
            var h = p.H; var g = p.G;
            for (int i = 0; i < 100; i++) p.Pump(0);
            p.Same();
            int start = h.Fight.Tick + h.InputDelayTicks;
            foreach (var action in new[] { Act.Shot, Act.Guard, Act.Blade })
                p.Pump(0, new Order(action), new Order(action));
            for (int i = 0; i < 100; i++) p.Pump(0);
            for (int i = 0; i < 10; i++) p.Pump(1f / Fight.Hz);
            Require(h.Fight.A.LastGuard == start && h.Fight.B.LastGuard == start, "Guard lost at equal tick");
            Require(g.Room.SendInput(GuestEdge(g, Act.Shot, 0)), "Late shot send");
            var w = Stopwatch.StartNew();
            while (w.ElapsedMilliseconds < 1000 && g.DroppedInputs < 2) { p.Pump(0); Thread.Sleep(1); }
            Require(h.LocalMissedEdges == 1 && h.RemoteMissedEdges == 1 && h.RemoteLateShotCount == 1 &&
                g.LocalMissedEdges == 1 && g.RemoteMissedEdges == 1 && g.LateShotCount == 1 &&
                g.RemoteLateShotCount == 0 && h.DroppedInputs == 1 && g.DroppedInputs == 2,
                "Per-side edge/shot counts or totals");
            Require(h.DuelLatent && g.DuelLatent, "Late feedback absent");
            g.Room.DisconnectPeer();
            p.Wait(DuelPhase.Countdown, 0);
            Require(g.LocalMissedEdges == 1 && g.LateShotCount == 1 && g.RemoteMissedEdges == 1,
                "Reconnect lost breakdown");
            g.Close();
            Require(g.OpponentDeck.Count == 0 && g.DroppedInputs == 0 && !g.DuelLatent, "Close did not reset");
            Pass("same-tick guard wins over shot and blade, counters and warning follow ack and reconnect");
        }
    }

    static void Match()
    {
        using (var p = new Pair())
        {
            var h = p.H; var g = p.G;
            p.Start();
            PublicDeck(h, p.book.deck); PublicDeck(g, p.book.deck);
            Require(h.Fight.A.Cell == 5 && h.Fight.B.Cell == 5, "Odd round spawn");
            var fire = new Order(Act.Shot);
            for (int i = 0; i < 8; i++) { p.Pump(.1f, fire); Thread.Sleep(1); }
            Require(h.Fight.B.Hp < h.Fight.B.Max, "Expected some damage before disconnect");
            g.Room.DisconnectPeer();
            for (int i = 0; i < 500 && h.Room.Connected; i++) { h.Pump(0); Thread.Sleep(1); }
            Require(h.Phase == DuelPhase.Reconnecting, "Host did not suspend");
            int paused = h.Fight.Tick;
            h.Pump(.25f, fire);
            Require(paused == h.Fight.Tick, "Player kept attacking an absent guest");
            Require(g.Reconnect(), g.LastError);
            int old = p.GuestTicks;
            p.Wait(DuelPhase.Countdown, 0);
            Require(h.Resuming && g.Resuming && h.CountdownTicks == 240 && g.CountdownTicks == 240, "Resume countdown");
            p.Same();
            p.Pump(.25f, fire, fire);
            Require(h.Fight.Tick == paused && g.Fight.Tick == paused, "Recovery window advanced simulation");
            Require(old == p.GuestTicks, "Historical replay duplicated live callbacks");
            PublicDeck(g, p.book.deck);
            Pass("fight suspension and input-history recovery");

            p.Wait(DuelPhase.Fighting, .02f);
            p.Wait(DuelPhase.Intermission, 1f / 120, fire);
            p.Same();
            Require(h.WinsA == 1 && h.WinsB == 0 && h.Round == 1, "First score");
            var main = new List<string>(p.book.deck);
            var bench = new List<string>(p.book.reserve);
            (main[2], bench[0]) = (bench[0], main[2]);
            (main[5], bench[1]) = (bench[1], main[5]);
            Require(!h.Ready(main, bench), "Two swaps accepted");
            (main[5], bench[1]) = (bench[1], main[5]);
            Require(h.Ready(main, bench), h.LastError);
            PublicDeck(g, p.book.deck);
            Require(g.Ready(p.book.deck, p.book.reserve), g.LastError);
            p.Wait(DuelPhase.Countdown, 0);
            p.Same();
            Require(h.Round == 2 && g.Fight.A.Stack[0].id == main[2], "Guest missed selected card");
            Require(h.Fight.A.Cell == 9 && h.Fight.B.Cell == 9, "Even round spawn");
            PublicDeck(h, p.book.deck); PublicDeck(g, main);
            Pass("legal sideboard swap, sorted public decks, hidden pending changes and even round spawn");
            p.Wait(DuelPhase.Fighting);
            p.Wait(DuelPhase.Intermission, 1f / 120, default, fire);
            p.Same();
            Require(h.WinsA == 1 && h.WinsB == 1, "Guest's input did not win second round");
            Require(h.CountdownTicks > 14 * Fight.Hz && h.CountdownTicks <= 15 * Fight.Hz, "Between-round clock");
            p.Wait(DuelPhase.Countdown, .25f);
            Require(h.Round == 3 && h.Fight.A.Stack[0].id == main[2], "Timed-out deck not preserved");
            p.Wait(DuelPhase.Fighting);
            p.Wait(DuelPhase.Finished, 1f / 120, fire);
            p.Same();
            Require(h.Winner == 0 && h.WinsA == 2 && h.WinsB == 1, "Best-of-three score");
            Pass("both peers deal damage, 15-second automatic deck retention and 2:1 result");
        }
    }

    static void Draws()
    {
        using (var p = new Pair())
        {
            p.Start();
            p.Wait(DuelPhase.Intermission, .25f);
            p.Same();
            Require(p.H.DrawStreak == 1 && p.H.WinsA + p.H.WinsB == 0, "Draw incorrectly scored");
            p.Wait(DuelPhase.Finished, .25f);
            p.Same();
            Require(p.H.Winner == 2 && p.H.DrawStreak == 2 && p.H.Round == 2, "Consecutive draws");
            Require(p.HostTicks == 2 * (Fight.RoundTicks + 10 * Fight.Hz) &&
                p.GuestTicks == p.HostTicks, "Dropped or repeated tick callbacks");
            Pass("two 75+10 second draws, 20400 live callbacks per endpoint");
        }
    }

    public static int Main(string[] args)
    {
        try
        {
            if (args.Length == 1 && args[0] == "--quality-only") { QualityChecks(); return 0; }
            if (args.Length == 1 && args[0] == "--recovery-only") { RecoveryChecks(); return 0; }
            var x = Book(); var y = Book();
            y.rules.bladeDamage[1]++;
            Require(MatchRules.Digest(x) != MatchRules.Digest(y), "Changed normal damage not detected");
            y = Book(); y.skills[0].beats[0].power++;
            Require(MatchRules.Digest(x) != MatchRules.Digest(y), "Changed skill not detected");
            Pass("rule digest changes for both normal and skill edits");
            Match();
            InputFlow();
            Draws();
            Disconnects();
            TimeoutAndHostLoss();
            foreach (int delay in new[] { 30, 60, 100, 150 })
            {
                Latency(delay, false);
                Latency(delay, true);
            }
            Console.WriteLine("SESSION_CHECK_OK " + groups + " groups");
            RecoveryChecks();
            QualityChecks();
            return 0;
        }
        catch (Exception e) { Console.Error.WriteLine(e); return 1; }
    }
}
