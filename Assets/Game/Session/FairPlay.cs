using System;
using System.Diagnostics;
using Neon.Net;

namespace Neon.Pulse
{
    public sealed partial class DuelSession
    {
        // Capture the tick that was visible when the button was pressed, before polling
        // new remote batches. Both seats get the same target on that timeline.
        const int MinDelay = 3, MaxDelay = 18, ResumeTicks = 2 * Fight.Hz;
        const int GraceMs = 10000, SilentMs = 1200, AckPeriodMs = 100;
        readonly Stopwatch timer = Stopwatch.StartNew();
        int warmup, clockTicks, peerAge, peakRtt;
        int dropsA, dropsB;
        long lostAt = -1, lastAckAt, lastPeerAt;

        public int InputDelayTicks { get; private set; } = MinDelay;
        public int InputDelayMs => (InputDelayTicks * 1000 + Fight.Hz - 1) / Fight.Hz;
        public int ConfirmedTick { get; private set; }
        public int DroppedInputs => LocalSide == 0 ? dropsA : dropsB;
        public int RemoteDroppedInputs => LocalSide == 0 ? dropsB : dropsA;
        public int LastInputAgeTicks => LocalSide == 0 ? 0 : peerAge;
        public int RemoteInputAgeTicks => LocalSide == 0 ? peerAge : 0;
        public int DisconnectCount { get; private set; }
        public bool Resuming => warmup > 0;
        public int CountdownTicks => Resuming ? warmup : clockTicks;
        public int ForfeitSide { get; private set; } = -1;
        public bool HostUnavailable { get; private set; }
        public int ReconnectSecondsLeft => lostAt < 0 ? 0 :
            (int)Math.Max(0, (GraceMs - (timer.ElapsedMilliseconds - lostAt) + 999) / 1000);

        public string NetworkWarning
        {
            get
            {
                if (HostUnavailable) return "房主失联，未收到本场裁决";
                if (ForfeitSide == 1) return "客方超时或再次掉线，本场判负";
                if (Phase == DuelPhase.Reconnecting) return "连接中断，等待重连";
                if (!Room.Connected) return "";
                if (Room.RttMs >= 125 || Room.PendingBytes > 32768) return "高延迟，可能丢弃迟到输入";
                if (Room.RttMs >= 60) return "网络延迟较高";
                return "";
            }
        }

        sealed class Inputs
        {
            readonly int[] ticks = new int[MaxDelay + 1];
            readonly Order[] values = new Order[MaxDelay + 1];
            // A held shot is replaceable. When two presses share an observed frame,
            // prioritize guard over another action and deliberate presses over auto-fire.
            public bool Schedule(Order action, int target)
            {
                int index = target % ticks.Length;
                bool dropped = false;
                if (ticks[index] == target)
                {
                    if (action.Key == Act.Shot) return true;
                    if (values[index].Key == Act.Guard) return false;
                    dropped = values[index].Key != Act.Shot;
                }
                ticks[index] = target;
                values[index] = action;
                return !dropped;
            }
            public Order Take(int tick)
            {
                int index = tick % ticks.Length;
                if (ticks[index] != tick) return default;
                ticks[index] = 0;
                return values[index];
            }
            public void Clear() => Array.Clear(ticks, 0, ticks.Length);
        }

        void Schedule(int side, int observedTick, Order action)
        {
            int age = Fight.Tick - observedTick;
            if (side == 1) peerAge = Math.Max(0, age);
            int target = observedTick + InputDelayTicks;
            var inputs = side == 0 ? hostInputs : guestInputs;
            if (age < 0 || target <= Fight.Tick || !inputs.Schedule(action, target))
            {
                if (side == 0) dropsA = Math.Min(65535, dropsA + 1);
                else dropsB = Math.Min(65535, dropsB + 1);
            }
        }

        void ResetFairness()
        {
            lostAt = -1;
            warmup = clockTicks = peerAge = peakRtt = dropsA = dropsB = 0;
            ConfirmedTick = DisconnectCount = 0;
            InputDelayTicks = MinDelay;
            HostUnavailable = false;
            ForfeitSide = -1;
        }

        void SetDelay()
        {
            // Freeze the shared delay when live play starts. No retiming of pending guards.
            peakRtt = Math.Max(peakRtt, Math.Min(1000, Room.RttMs));
            InputDelayTicks = Math.Min(MaxDelay, MinDelay + (peakRtt * Fight.Hz + 999) / 1000);
        }

        void ForfeitGuest()
        {
            ResetInput();
            phase = DuelPhase.Finished;
            ForfeitSide = 1;
            Winner = 0;
            lostAt = -1;
            clockTicks = warmup = 0;
            hostReady = guestReady = false;
            proposed[0] = proposed[1] = null;
        }

        void NoteLoss()
        {
            if (lostAt >= 0 || phase == DuelPhase.Waiting || phase == DuelPhase.Finished ||
                phase == DuelPhase.Offline) return;
            ResetInput();
            warmup = 0;
            if (phase == DuelPhase.Preparing)
            {
                if (LocalSide == 0) { guestReady = false; proposed[1] = null; }
                return;
            }
            lostAt = timer.ElapsedMilliseconds;
            DisconnectCount++;
            if (LocalSide == 0 && DisconnectCount >= 2) ForfeitGuest();
        }

        bool GraceExpired()
        {
            if (lostAt < 0 || timer.ElapsedMilliseconds - lostAt < GraceMs) return false;
            if (LocalSide == 0) { ForfeitGuest(); return false; }
            // A client cannot award itself a win or loss if the authoritative process vanished.
            Abort("房主连接中断超过 10 秒，未收到本场裁决");
            HostUnavailable = true;
            return true;
        }

        void BeginLink()
        {
            bool recovering = lostAt >= 0;
            link = Room.SessionId;
            error = "";
            retry = 0;
            ResetInput();
            lastPeerAt = timer.ElapsedMilliseconds;
            lastAckAt = lastPeerAt - AckPeriodMs;
            awaitingWorld = LocalSide == 1;
            if (LocalSide == 0)
            {
                lostAt = -1;
                if (phase == DuelPhase.Waiting) phase = DuelPhase.Preparing;
                if (recovering)
                {
                    warmup = ResumeTicks;
                    peakRtt = 0;
                    SetDelay();
                }
                SendWorld();
            }
        }

        void SendAck()
        {
            long now = timer.ElapsedMilliseconds;
            if (now - lastAckAt < AckPeriodMs) return;
            lastAckAt = now;
            int tick = LocalSide == 0 ? ConfirmedTick : Fight?.Tick ?? 0;
            if (!Room.SendControl(new byte[] {
                Ack, (byte)Round, (byte)(tick & 255), (byte)(tick >> 8),
                (byte)(dropsA & 255), (byte)(dropsA >> 8), (byte)(dropsB & 255), (byte)(dropsB >> 8),
                (byte)(peerAge & 255), (byte)(peerAge >> 8) }))
                Room.DisconnectPeer();
        }

        void ReadAck(byte[] data)
        {
            Check(data.Length == 10);
            if (data[1] != Round) return;
            int tick = Short(data, 2);
            Check(tick <= (Fight?.Tick ?? 0));
            ConfirmedTick = Math.Max(ConfirmedTick, tick);
            if (LocalSide != 1) return;
            dropsA = Short(data, 4);
            dropsB = Short(data, 6);
            peerAge = Short(data, 8);
        }
    }
}
