using System;
using System.Collections.Generic;

namespace Neon.Pulse
{
    public sealed partial class DuelSession
    {
        const byte Vote = 6, Offer = 7, Confirm = 8;
        int myRevision, theirRevision;
        public int MatchNumber { get; private set; } = 1;
        public bool LocalRematch { get; private set; }
        public bool RemoteRematch { get; private set; }
        public bool RematchLocked { get; private set; }
        public bool CanRematch => phase == DuelPhase.Finished && ForfeitSide < 0 &&
            MatchNumber < ushort.MaxValue && Room.Connected && !awaitingWorld && Room.SessionId == link;

        // A vote can be withdrawn until the local peer has committed to a proposal.
        // The guest must acknowledge the exact revision observed by the host.
        public bool SetRematch(bool ready = true)
        {
            if (!CanRematch || RematchLocked || ready == LocalRematch || myRevision >= ushort.MaxValue)
                return false;
            if (!SendVote(Vote, ++myRevision, ready)) return false;
            LocalRematch = ready;
            return TryOffer();
        }

        void ClearVotes()
        {
            LocalRematch = RemoteRematch = RematchLocked = false;
            myRevision = theirRevision = 0;
        }

        bool SendVote(byte kind, int revision, bool ready = true)
        {
            if (Room.SendControl(new byte[] { kind, (byte)(revision & 255), (byte)(revision >> 8),
                (byte)(ready ? 1 : 0), (byte)(MatchNumber & 255), (byte)(MatchNumber >> 8) })) return true;
            // Keep the score and replay available even after losing the link.
            Room.DisconnectPeer();
            ClearVotes();
            return false;
        }

        bool TryOffer()
        {
            if (LocalSide == 0 && LocalRematch && RemoteRematch && !RematchLocked)
            {
                if (!SendVote(Offer, theirRevision)) return false;
                RematchLocked = true;
            }
            return true;
        }

        void ReadVote(byte[] data)
        {
            Check(data.Length == 6 && data[3] <= 1);
            if (!CanRematch) return;
            int revision = Short(data, 1);
            if (data[0] == Vote)
            {
                if (revision <= theirRevision) return;
                Check(revision == theirRevision + 1);
                theirRevision = revision;
                RemoteRematch = data[3] != 0;
                // Any later guest vote supersedes an earlier outstanding proposal.
                if (LocalSide == 0) RematchLocked = false;
                TryOffer();
                return;
            }
            if (data[0] == Offer)
            {
                Check(LocalSide == 1);
                if (RematchLocked || !LocalRematch || !RemoteRematch || revision != myRevision) return;
                if (SendVote(Confirm, revision)) RematchLocked = true;
                return;
            }
            Check(LocalSide == 0 && data[0] == Confirm);
            if (!RematchLocked || !LocalRematch || !RemoteRematch || revision != theirRevision) return;
            NewMatch();
            SendWorld();
        }

        void NewMatch()
        {
            ResetMatch();
            MatchNumber++;
            phase = DuelPhase.Preparing;
        }

        // Replay the last authoritative timeline locally. Never present future input codes,
        // expose a network handle, or move the live model backwards.
        public int ReplayTicks => phase == DuelPhase.Finished ? Fight?.Tick ?? 0 : 0;

        public DuelReplay OpenReplay(int fromTick = 0)
        {
            if (ReplayTicks == 0) return null;
            var copy = new Fight(book, seed, true);
            int start = MatchRules.SpawnCell(Round);
            copy.AddHero(0, start, active[0].Main);
            copy.AddHero(1, start, active[1].Main);
            return new DuelReplay(copy, history, ReplayTicks, fromTick);
        }
    }

    // Each cursor has its own read-only input copy and a detached simulation. Presentation
    // can read Fight.Events after Step. Seeking to the starting tick emits no old effects.
    public sealed class DuelReplay
    {
        readonly byte[] tape;
        public Fight Fight { get; }
        public int EndTick => tape.Length / 2;
        public bool Ended => Fight.Ended || Fight.Tick >= EndTick;

        // Local-only factory. The caller supplies a fresh, disposable duel model initialized
        // with the original seed, starting cells and decks. Never pass the live game here.
        public static DuelReplay FromLocal(Fight start, byte[] history, int fromTick = 0)
        {
            if (start == null || !start.Duel || start.Training || start.Tick != 0 || start.Ended ||
                start.Units.Count != 2 || start.Pending.Count != 0 || start.Walls.Count != 0 ||
                history == null || history.Length == 0 || (history.Length & 1) != 0 ||
                history.Length > 2 * (Fight.RoundTicks + 10 * Fight.Hz)) return null;

            // Verify a complete local round without advancing the supplied model on failure.
            // Reconstruct the exact initial draw order, including custom player loadouts.
            var verify = new Fight(start.Book, start.Seed, true);
            for (int side = 0; side < 2; side++)
            {
                var u = start.Units[side];
                if (u == null || u.Side != side || u.Enemy != null || !u.Alive || u.Cell < 0 ||
                    u.Cell >= 16 || u.Action != Act.Idle || u.Moving) return null;
                var deck = new List<string>(2 + u.Stack.Count);
                foreach (var skill in u.Hand) if (skill != null) deck.Add(skill.id);
                foreach (var skill in u.Stack) deck.Add(skill.id);
                verify.AddHero(side, u.Cell, deck);
            }
            for (int i = 0; i < history.Length; i += 2)
            {
                if (verify.Ended || !Order.Decode(history[i], out var a) ||
                    !Order.Decode(history[i + 1], out var b)) return null;
                verify.Step(a, b);
            }
            if (!verify.Ended) return null;
            return new DuelReplay(start, history, history.Length / 2, fromTick);
        }

        internal DuelReplay(Fight fight, byte[] history, int count, int from)
        {
            Fight = fight;
            tape = new byte[count * 2];
            Buffer.BlockCopy(history, 0, tape, 0, tape.Length);
            int start = Math.Min(count, Math.Max(0, from));
            while (Fight.Tick < start && Step()) { }
            Fight.Events.Clear();
        }

        public bool Step()
        {
            if (Ended) return false;
            int i = Fight.Tick * 2;
            if (!Order.Decode(tape[i], out var a) || !Order.Decode(tape[i + 1], out var b))
                throw new InvalidOperationException("本局回看记录不完整");
            Fight.Step(a, b);
            return true;
        }
    }
}
