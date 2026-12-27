using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using Neon;
using Neon.Net;
using Neon.Pulse;

internal static class SessionCheck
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
            for (int i = 0; i < 5000 && timer.ElapsedMilliseconds < 7000; i++)
            {
                Pump(dt, a, b);
                if (H.Phase == target && G.Phase == target) return;
                Thread.Sleep(1);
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

    static void Match()
    {
        using (var p = new Pair())
        {
            var h = p.H; var g = p.G;
            p.Start();
            var fire = new Order(Act.Shot);
            for (int i = 0; i < 8; i++) { p.Pump(.1f, fire); Thread.Sleep(1); }
            Require(h.Fight.B.Hp < h.Fight.B.Max, "Expected some damage before disconnect");
            g.Close();
            for (int i = 0; i < 500 && h.Room.Connected; i++) { h.Pump(0); Thread.Sleep(1); }
            Require(h.Phase == DuelPhase.Reconnecting, "Host did not suspend");
            int paused = h.Fight.Tick;
            h.Pump(.25f, fire);
            Require(paused == h.Fight.Tick, "Player kept attacking an absent guest");
            Require(g.Join("127.0.0.1", h.Room.Port, Code), g.LastError);
            int old = p.GuestTicks;
            p.Wait(DuelPhase.Fighting, 0);
            p.Same();
            Require(old == p.GuestTicks, "Historical replay duplicated live callbacks");
            Pass("fight suspension and input-history recovery");

            int hostPort = h.Room.Port;
            h.Room.Close();
            Require(h.Room.Host(hostPort, Code, MatchRules.Digest(p.book)), "Listener restart");
            int session = g.Room.SessionId;
            for (int i = 0; i < 500 && g.Room.SessionId == session; i++)
            {
                p.Pump(.05f);
                Thread.Sleep(1);
            }
            Require(g.Room.SessionId != session, "Guest did not automatically reconnect");
            p.Wait(DuelPhase.Fighting, 0);
            p.Same();
            Pass("client reconnect after temporary host socket loss");

            p.Wait(DuelPhase.Intermission, .1f, fire);
            p.Same();
            Require(h.WinsA == 1 && h.WinsB == 0 && h.Round == 1, "First score");
            var main = new List<string>(p.book.deck);
            var bench = new List<string>(p.book.reserve);
            (main[2], bench[0]) = (bench[0], main[2]);
            (main[5], bench[1]) = (bench[1], main[5]);
            Require(!h.Ready(main, bench), "Two swaps accepted");
            (main[5], bench[1]) = (bench[1], main[5]);
            Require(h.Ready(main, bench), h.LastError);
            Require(g.Ready(p.book.deck, p.book.reserve), g.LastError);
            p.Wait(DuelPhase.Countdown, 0);
            p.Same();
            Require(h.Round == 2 && g.Fight.A.Stack[0].id == main[2], "Guest missed selected card");
            Pass("legal sideboard swap, rejected double swap, shared round start");
            p.Wait(DuelPhase.Fighting);
            p.Wait(DuelPhase.Intermission, .1f, default, fire);
            p.Same();
            Require(h.WinsA == 1 && h.WinsB == 1, "Guest's input did not win second round");
            Require(h.CountdownTicks > 14 * Fight.Hz && h.CountdownTicks <= 15 * Fight.Hz, "Between-round clock");
            p.Wait(DuelPhase.Countdown, .25f);
            Require(h.Round == 3 && h.Fight.A.Stack[0].id == main[2], "Timed-out deck not preserved");
            p.Wait(DuelPhase.Fighting);
            p.Wait(DuelPhase.Finished, .1f, fire);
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

    public static int Main()
    {
        try
        {
            var x = Book(); var y = Book();
            y.rules.bladeDamage[1]++;
            Require(MatchRules.Digest(x) != MatchRules.Digest(y), "Changed normal damage not detected");
            y = Book(); y.skills[0].beats[0].power++;
            Require(MatchRules.Digest(x) != MatchRules.Digest(y), "Changed skill not detected");
            Pass("rule digest changes for both normal and skill edits");
            Match();
            Draws();
            Console.WriteLine("SESSION_CHECK_OK " + groups + " groups");
            return 0;
        }
        catch (Exception e) { Console.Error.WriteLine(e); return 1; }
    }
}
