using System;
using Neon.Pulse;

internal static partial class SessionCheck
{
    static int rematchGroups;
    static void Verified(string name) => Console.WriteLine("PASS rematch " + (++rematchGroups) + " " + name);

    static void EndMatch(Pair p)
    {
        Require(!p.H.CanRematch && !p.G.CanRematch && p.G.OpenReplay() == null && !p.H.SetRematch(),
            "Rematch or replay allowed before settlement");
        p.Start();
        p.Wait(DuelPhase.Finished, .25f, new Order(Act.Shot));
        p.Same();
        Require(p.H.Winner == 0 && p.H.CanRematch && p.G.CanRematch, "Expected normal settlement");
    }

    static void FreshLobby(Pair p, int game)
    {
        p.Wait(DuelPhase.Preparing, 0);
        foreach (var s in new[] { p.H, p.G })
            Require(s.MatchNumber == game && s.Round == 1 && s.Winner == -1 && s.ForfeitSide == -1 &&
                s.Fight == null && s.OpponentDeck.Count == 0 && s.ReplayTicks == 0 &&
                s.WinsA == 0 && s.WinsB == 0 && s.DrawStreak == 0 && s.DisconnectCount == 0 &&
                s.ConfirmedTick == 0 && s.DroppedInputs == 0 && s.CoalescedShots == 0 &&
                !s.LocalReady && !s.RemoteReady && !s.LocalRematch && !s.RemoteRematch &&
                !s.RematchLocked && s.Room.PeerBound, "Rematch retained prior state");
    }

    static void Playback(Pair p)
    {
        int count = p.H.Fight.Tick;
        int hc = p.HostTicks, gc = p.GuestTicks;
        var a = p.H.OpenReplay(-1);
        var b = p.G.OpenReplay(0);
        Require(a.EndTick == count && b.EndTick == count && b.Fight.Tick == 0 && b.Fight.Events.Count == 0,
            "Replay extent or initial effects");
        for (int i = 0; i < count; i++)
        {
            Require(a.Step() && b.Step(), "Unexpected replay cutoff");
            CompareReplay(a.Fight, b.Fight);
        }
        Require(a.Ended && b.Ended && !a.Step() && !b.Step(), "Replay stepped past the final input");
        CompareReplay(p.H.Fight, a.Fight); CompareReplay(p.G.Fight, b.Fight);
        var tail = p.G.OpenReplay(count - 25);
        Require(tail.Fight.Tick == count - 25 && tail.Fight.Events.Count == 0, "Seek replayed historical effects");
        while (tail.Step()) { }
        CompareReplay(p.G.Fight, tail.Fight);
        var past = p.H.OpenReplay(int.MaxValue);
        Require(past.Ended && !past.Step() && past.Fight.Events.Count == 0, "Seek past end");
        int hp = p.H.Fight.A.Hp;
        past.Fight.A.Hp = 0;
        Require(p.H.Fight.A.Hp == hp && !ReferenceEquals(past.Fight, p.H.Fight) && p.H.Fight.Tick == count &&
            p.HostTicks == hc && p.GuestTicks == gc, "Replay altered live state or callbacks");
    }

    static void HostFirst()
    {
        using (var p = new Pair())
        {
            EndMatch(p);
            Playback(p);
            Verified("both replay cursors, every tick, clamped seeks, detached state, no live callbacks");
            int hostLink = p.H.Room.SessionId, guestLink = p.G.Room.SessionId;
            Require(p.H.SetRematch() && !p.H.SetRematch(), "Duplicate host click");
            Until(() => p.G.RemoteRematch, () => p.Pump(0), "Guest did not see host vote");
            Require(!p.H.RematchLocked && p.G.Phase == DuelPhase.Finished && !p.G.LocalRematch, "Unilateral rematch");
            Require(p.G.SetRematch(), "Guest accept");
            FreshLobby(p, 2);
            Require(p.H.Room.SessionId == hostLink && p.G.Room.SessionId == guestLink, "Rematch reconnected TCP");
            Verified("host first, duplicate click ignored, both return to fresh preparation on the same connection");
            p.Start();
            int tick = p.G.Fight.Tick;
            Require(p.G.Room.SendInput(GuestEdge(p.G, Act.Guard, tick, 1, 1)), "Old-match fixture");
            p.Pump(0); p.Pump(0); p.Pump(.25f); Sync(p);
            Require(p.H.Fight.B.LastGuard < 0 && p.H.RemoteDroppedInputs == 0,
                "First-round input from prior match applied");
            p.Wait(DuelPhase.Finished, .25f);
            Require(p.H.Winner == 2 && p.G.Winner == 2, "Second match draw score");
            Require(p.G.Room.SendControl(new byte[] { 6, 1, 0, 1, 1, 0 }), "Stale vote fixture");
            for (int i = 0; i < 20; i++) p.Pump(0);
            Require(!p.H.RemoteRematch, "Old vote leaked");
            Require(p.G.SetRematch(), "Guest first intent");
            Until(() => p.H.RemoteRematch, () => p.Pump(0), "Guest vote not received");
            Require(p.H.SetRematch(), "Host confirm");
            FreshLobby(p, 3);
            Verified("old match input and vote isolation, draw accepted, guest first, second rematch");
        }
    }

    static void CancellationRaces()
    {
        using (var p = new Pair())
        {
            EndMatch(p);
            Require(p.G.SetRematch(), "Guest initial intent");
            Until(() => p.H.RemoteRematch, () => p.Pump(0), "Guest intent not received");
            Require(p.H.SetRematch() && p.H.RematchLocked && !p.H.SetRematch(false),
                "Host can revoke a committed proposal");
            // The offer is in transit. The guest withdraws without ever seeing it.
            Require(p.G.SetRematch(false), "Guest withdrawal while offer in flight");
            Until(() => !p.H.RematchLocked && !p.H.RemoteRematch && p.G.RemoteRematch,
                () => p.Pump(0), "Stale offer not superseded");
            Require(p.H.Phase == DuelPhase.Finished && p.G.Phase == DuelPhase.Finished &&
                !p.G.RematchLocked && p.H.LocalRematch && !p.G.LocalRematch, "Cancelled match auto-started");
            Require(p.G.SetRematch(), "Reconfirm");
            Until(() => p.G.RematchLocked, () => p.Pump(0), "No guest commit");
            Require(!p.G.SetRematch(false), "Guest revoked after confirmation");
            FreshLobby(p, 2);
            Verified("in-flight offer cancelled, stale revision ignored, explicit reconfirm required");

            EndMatch(p);
            Require(p.H.SetRematch() && p.G.SetRematch() && p.H.SetRematch(false),
                "Simultaneous host withdrawal before proposal");
            Until(() => p.H.RemoteRematch && !p.G.RemoteRematch, () => p.Pump(0), "Host withdrawal not delivered");
            Require(p.H.Phase == DuelPhase.Finished && p.G.Phase == DuelPhase.Finished, "Withdrawal ignored");
            Require(p.H.SetRematch(), "Finalize crossed votes");
            FreshLobby(p, 3);
            Verified("simultaneous votes, host cancels before proposal and reaffirms");
        }
    }

    static void ResultLoss()
    {
        using (var p = new Pair())
        {
            EndMatch(p);
            Require(p.G.SetRematch(), "Pending guest vote");
            Until(() => p.H.RemoteRematch, () => p.Pump(0), "No peer vote");
            p.H.Close();
            Until(() => !p.G.Room.Connected, () => p.G.Pump(0), "Host exit not detected");
            Require(!p.G.CanRematch && !p.G.LocalRematch && !p.G.SetRematch() &&
                p.G.Phase == DuelPhase.Finished && p.G.Winner == 0 && p.G.ReplayTicks > 0, "Lost final score or replay");
            p.G.Close();
            Require(p.G.OpenReplay() == null && p.G.ReplayTicks == 0, "Explicit close retained cursor source");
            Verified("peer leaves after vote, result and local replay remain, Close clears the session");
        }
        using (var p = new Pair())
        {
            p.Start();
            p.Pump(.25f, new Order(Act.Shot)); p.Pump(.25f); Sync(p);
            Suspend(p); Rejoin(p); p.Wait(DuelPhase.Fighting, .25f);
            p.Pump(.25f); Sync(p);
            p.G.Room.DisconnectPeer();
            p.Wait(DuelPhase.Finished, .01f);
            Require(!p.H.CanRematch && !p.G.CanRematch && !p.G.SetRematch() && !p.H.SetRematch(),
                "Forfeit allowed a rematch");
            Playback(p);
            Require(!p.G.Fight.Ended && p.G.OpenReplay(p.G.ReplayTicks).Ended, "Forfeit tape lacked an endpoint");
            Verified("forfeit locks rematch, rejoined guest replays the partial final round from recovered history");
        }
    }

    static void LocalReplay()
    {
        Fight Begin()
        {
            var book = Book();
            var f = new Fight(book, 481, true);
            var deck = new System.Collections.Generic.List<string>(book.deck);
            (deck[0], deck[1]) = (deck[1], deck[0]);
            f.AddHero(0, 9, deck); f.AddHero(1, 9);
            return f;
        }
        var original = Begin();
        var pairs = new System.Collections.Generic.List<byte>();
        while (!original.Ended)
        {
            var shot = new Order(Act.Shot);
            pairs.Add(shot.Code); pairs.Add(default(Order).Code);
            original.Step(shot);
        }
        var data = pairs.ToArray();
        var start = Begin();
        Require(DuelReplay.FromLocal(null, data) == null && DuelReplay.FromLocal(start, null) == null &&
            DuelReplay.FromLocal(original, data) == null && DuelReplay.FromLocal(new Fight(Book()), data) == null &&
            DuelReplay.FromLocal(new Fight(Book(), 1, true, true), data) == null &&
            DuelReplay.FromLocal(start, Array.Empty<byte>()) == null && DuelReplay.FromLocal(start, new byte[3]) == null &&
            DuelReplay.FromLocal(start, new byte[20402]) == null, "Local replay accepted invalid bounds");
        var bad = (byte[])data.Clone();
        bad[bad.Length - 1] = 255;
        Require(DuelReplay.FromLocal(start, bad) == null, "Invalid local order");
        Array.Resize(ref bad, data.Length - 2);
        Require(DuelReplay.FromLocal(start, bad) == null, "Truncated round accepted");
        pairs.Add(default(Order).Code); pairs.Add(default(Order).Code);
        Require(DuelReplay.FromLocal(start, pairs.ToArray()) == null && start.Tick == 0,
            "Trailing commands accepted or validation modified the start model");
        var cursor = DuelReplay.FromLocal(start, data, original.Tick - 30);
        Require(cursor != null && cursor.Fight.Tick == original.Tick - 30 && cursor.Fight.Events.Count == 0,
            "Local replay seek");
        Array.Clear(data, 0, data.Length);
        while (cursor.Step()) { }
        CompareReplay(original, cursor.Fight);
        Require(!cursor.Step() && cursor.Ended, "Local replay past end");
        Verified("local duel replay, custom deck, copied pairs, invalid bounds and unfinished/extra commands rejected");
    }

    static void RematchChecks()
    {
        HostFirst();
        CancellationRaces();
        ResultLoss();
        LocalReplay();
        Console.WriteLine("REMATCH_CHECK_OK " + rematchGroups + " groups");
    }
}
