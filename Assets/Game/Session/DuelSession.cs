using System;
using System.Collections.Generic;
using System.IO;
using Neon.Net;
using Loadout = Neon.Pulse.MatchRules.Loadout;

namespace Neon.Pulse
{
    public enum DuelPhase { Offline, Waiting, Preparing, Countdown, Fighting, Intermission, Finished, Reconnecting }

    // The host owns the clock, card validation, step numbers and round transitions.
    // The guest never predicts a result. It reproduces the exact accepted order pairs.
    public sealed partial class DuelSession : IDisposable
    {
        const int StartTicks = 3 * Fight.Hz, BreakTicks = 15 * Fight.Hz;
        const int MaxTicks = Fight.RoundTicks + 10 * Fight.Hz, MaxBatch = Fight.Hz / 4;
        readonly CombatBook book;
        readonly string digest;
        readonly Loadout defaults;
        readonly Loadout[] active = new Loadout[2], proposed = new Loadout[2];
        readonly byte[] history = new byte[MaxTicks * 2];
        readonly Inputs hostInputs = new Inputs(), guestInputs = new Inputs();
        DuelPhase phase;
        int link, seed;
        bool awaitingWorld, hostReady, guestReady;
        double fraction;
        float retry;
        string error = "";

        public LanRoom Room { get; } = new LanRoom();
        public DuelPhase Phase
        {
            get
            {
                if (phase == DuelPhase.Offline || phase == DuelPhase.Finished) return phase;
                if (!Room.Connected || awaitingWorld)
                    return phase == DuelPhase.Waiting ? DuelPhase.Waiting : DuelPhase.Reconnecting;
                return Resuming ? DuelPhase.Countdown : phase;
            }
        }
        public int LocalSide { get; private set; }
        public int Round { get; private set; } = 1;
        public int WinsA { get; private set; }
        public int WinsB { get; private set; }
        public int DrawStreak { get; private set; }
        public int Winner { get; private set; } = -1;
        public bool LocalReady => LocalSide == 0 ? hostReady : guestReady;
        public bool RemoteReady => LocalSide == 0 ? guestReady : hostReady;
        public string LastError => error.Length > 0 ? error : Room.LastError;
        public Fight Fight { get; private set; }
        Loadout Mine => proposed[LocalSide] ?? active[LocalSide] ?? defaults;
        public IList<string> LocalDeck => Mine.Main.AsReadOnly();
        public IList<string> LocalReserve => Mine.Spare.AsReadOnly();
        // Display only the six committed card IDs. Never expose order, replacements or reserve.
        public IList<string> OpponentDeck { get; private set; } = Array.Empty<string>();

        public DuelSession(CombatBook book)
        {
            if (book == null || book.rules == null || book.version != 2 || book.skills == null ||
                book.skills.Count > ushort.MaxValue || book.deck == null || book.reserve == null)
                throw new ArgumentException("缺少第二版对战数据库");
            this.book = book;
            digest = MatchRules.Digest(book);
            defaults = new Loadout(book.openings?.standard ?? book.deck, book.reserve);
        }

        public bool Host(int port, string code, bool allowLan = false)
        {
            Close();
            LocalSide = 0;
            if (!Room.Host(port, code, digest, allowLan, bindPeer: true)) return false;
            phase = DuelPhase.Waiting;
            return true;
        }

        public bool Join(string address, int port, string code)
        {
            Close();
            LocalSide = 1;
            if (!Room.Join(address, port, code, digest, bindPeer: true)) return false;
            phase = DuelPhase.Waiting;
            return true;
        }

        public bool Reconnect()
        {
            if (LocalSide == 0 || !Room.Reconnect()) return false;
            error = "";
            retry = 2;
            return true;
        }

        public void Close()
        {
            Room.Close();
            phase = DuelPhase.Offline;
            MatchNumber = 1;
            link = 0;
            ResetMatch();
        }

        void ResetMatch()
        {
            ResetFairness();
            ClearVotes();
            error = "";
            Fight = null;
            clockTicks = WinsA = WinsB = DrawStreak = seed = 0;
            fraction = retry = 0;
            Round = 1;
            Winner = -1;
            hostReady = guestReady = awaitingWorld = false;
            active[0] = active[1] = proposed[0] = proposed[1] = null;
            OpponentDeck = Array.Empty<string>();
            hostInputs.Clear(); guestInputs.Clear();
            Array.Clear(history, 0, history.Length);
        }

        public void Dispose() { Close(); Room.Dispose(); }

        public bool Ready(IList<string> deck, IList<string> reserve)
        {
            if ((Phase != DuelPhase.Preparing && Phase != DuelPhase.Intermission) || LocalReady) return false;
            if (deck == null || reserve == null || deck.Count != 6 || reserve.Count != 2)
            { error = "需要 6 张主牌和 2 张备牌"; return false; }
            var problems = SignalDeck.Check(book, deck, reserve);
            if (problems.Count > 0) { error = problems[0]; return false; }
            var selection = new Loadout(deck, reserve);
            if (!selection.CanReplace(active[LocalSide]))
            { error = "局间可交换一张主牌与一张备牌，或保持原样"; return false; }
            error = "";
            proposed[LocalSide] = selection;
            if (LocalSide == 0)
            {
                hostReady = true;
                OnReady();
            }
            else
            {
                if (!Submit(selection))
                {
                    proposed[1] = null;
                    error = "提交牌组失败，请重试";
                    return false;
                }
                guestReady = true;
            }
            return true;
        }

        void OnReady()
        {
            if (hostReady && guestReady) StartRound();
            else SendStatus();
        }

        void ResetInput()
        {
            fraction = 0;
            shotHeld = false;
            lastShotObserved = -1;
            hostInputs.Clear();
            guestInputs.Clear();
        }

        Fight CreateFight()
        {
            var f = new Fight(book, seed, true);
            // The same path constructs new rounds and replays an authoritative snapshot.
            var visible = new List<string>(active[1 - LocalSide].Main);
            visible.Sort(StringComparer.Ordinal);
            OpponentDeck = visible.AsReadOnly();
            int start = MatchRules.SpawnCell(Round);
            f.AddHero(0, start, active[0].Main);
            f.AddHero(1, start, active[1].Main);
            return f;
        }

        void StartRound()
        {
            if (phase == DuelPhase.Intermission) Round++;
            for (int i = 0; i < 2; i++)
            {
                active[i] = proposed[i] ?? active[i];
                proposed[i] = null;
            }
            hostReady = guestReady = false;
            error = "";
            ConfirmedTick = 0;
            BeginDelaySample();
            phase = DuelPhase.Countdown;
            clockTicks = StartTicks;
            seed = unchecked(Environment.TickCount + Round * 73939);
            Fight = CreateFight();
            ResetInput();
            SendWorld();
        }

        void Score()
        {
            if (Fight.Winner == 0) WinsA++;
            if (Fight.Winner == 1) WinsB++;
            DrawStreak = Fight.Winner == 2 ? DrawStreak + 1 : 0;
            Winner = WinsA >= 2 ? 0 : WinsB >= 2 ? 1 : DrawStreak >= 2 ? 2 : -1;
            phase = Winner >= 0 ? DuelPhase.Finished : DuelPhase.Intermission;
            clockTicks = Winner >= 0 ? 0 : BreakTicks;
            hostReady = guestReady = false;
            ResetInput();
        }

        public void Pump(float dt, Order local = default, Action<Fight> stepped = null)
        {
            if (phase == DuelPhase.Offline) return;
            dt = dt > 0 && !float.IsInfinity(dt) ? Math.Min(.25f, dt) : 0;
            // User input refers to the most recently displayed state, never to a
            // newly received batch that the player has not yet seen.
            int observed = Phase == DuelPhase.Fighting && link == Room.SessionId ? Fight.Tick : -1;
            int observedRound = Round;
            if (observed >= 0 && MergeHeldShot(local, observed)) local = default;
            Room.Pump();
            if (GraceExpired()) return;
            if (Room.ReconnectRejected)
            {
                Abort("无法确认原房间，请与房主重新开房");
                HostUnavailable = true;
                return;
            }
            if (!Room.Connected)
            {
                NoteLoss();
                if (LocalSide == 1 && phase != DuelPhase.Waiting && phase != DuelPhase.Finished &&
                    (Room.State == RoomState.Disconnected || Room.State == RoomState.Failed))
                {
                    retry -= dt;
                    if (retry <= 0) Reconnect();
                }
                return;
            }
            if (Room.SessionId != link) BeginLink();
            try
            {
                while (Room.TryReceive(out var msg))
                {
                    lastPeerAt = timer.ElapsedMilliseconds;
                    ReadMessage(msg, stepped);
                }
            }
            catch (InvalidDataException) { Abort("联机消息或战斗状态不一致，请重新开房"); return; }
            catch (EndOfStreamException) { Abort("联机消息不完整，请重新开房"); return; }
            if (!Room.Connected) return;
            if ((phase != DuelPhase.Finished || RematchLocked) &&
                timer.ElapsedMilliseconds - lastPeerAt > SilentMs)
            {
                Room.DisconnectPeer();
                NoteLoss();
                return;
            }
            if (awaitingWorld) return;
            SendAck();
            if (!Room.Connected) { NoteLoss(); return; }
            if (observed >= 0 && observedRound == Round && Phase == DuelPhase.Fighting &&
                local.Key != Act.Idle && Order.Decode(local.Code, out var order))
            {
                if (LocalSide == 0) Schedule(0, observed, order);
                else if (!SendOrder(order, observed)) { Room.DisconnectPeer(); NoteLoss(); return; }
            }
            fraction += (double)dt * Fight.Hz;
            int steps = (int)fraction;
            fraction -= steps;
            if (steps > 0 && LocalSide == 0) Advance(steps, stepped);
            else if (LocalSide == 1)
            {
                if (Resuming) warmup = Math.Max(1, warmup - steps);
                else if (clockTicks > 0) clockTicks = Math.Max(0, clockTicks - steps);
            }
            // Flush this frame now; incoming replies are handled at the next Pump.
            Room.Pump();
            if (!Room.Connected) NoteLoss();
        }

        void Abort(string reason)
        {
            Close();
            error = reason;
        }

        void Advance(int steps, Action<Fight> stepped)
        {
            if (Resuming || phase == DuelPhase.Countdown) SetDelay();
            if (Resuming)
            {
                int before = warmup;
                warmup = Math.Max(0, warmup - steps);
                if (!Resuming || before / 30 != warmup / 30) SendStatus();
                return;
            }
            if (phase == DuelPhase.Countdown || phase == DuelPhase.Intermission)
            {
                int previous = clockTicks;
                clockTicks = Math.Max(0, clockTicks - steps);
                if (clockTicks == 0)
                {
                    if (phase == DuelPhase.Intermission) StartRound();
                    else { phase = DuelPhase.Fighting; SendStatus(); }
                }
                else if (previous / 30 != clockTicks / 30) SendStatus();
                return;
            }
            if (phase != DuelPhase.Fighting) return;
            int start = Fight.Tick;
            for (int i = 0; i < steps && !Fight.Ended; i++)
            {
                var a = hostInputs.Take(Fight.Tick + 1);
                var b = guestInputs.Take(Fight.Tick + 1);
                int offset = Fight.Tick * 2;
                history[offset] = a.Code;
                history[offset + 1] = b.Code;
                Fight.Step(a, b);
                stepped?.Invoke(Fight);
            }
            // Flush the final counters before the batch that moves both views to results.
            if (Fight.Ended) SendAck(true);
            bool sent = SendSteps(start);
            if (Fight.Ended) Score();
            if (!sent) { Room.DisconnectPeer(); NoteLoss(); }
        }
    }
}
