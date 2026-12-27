using System;
using System.IO;
using Neon.Net;
using Loadout = Neon.Pulse.MatchRules.Loadout;

namespace Neon.Pulse
{
    public sealed partial class DuelSession
    {
        const byte SelectDeck = 1, Status = 2, World = 3, Batch = 4, Ack = 5;
        byte Flags => (byte)((hostReady ? 1 : 0) | (guestReady ? 2 : 0));
        static void Check(bool ok) { if (!ok) throw new InvalidDataException(); }

        static int Short(byte[] data, int i) => data[i] | (data[i + 1] << 8);

        bool Submit(Loadout choice)
        {
            using (var stream = new MemoryStream(20))
            using (var w = new BinaryWriter(stream))
            {
                w.Write(SelectDeck); w.Write((byte)Round);
                choice.Write(w, book);
                w.Write((ushort)MatchNumber);
                return Room.SendControl(stream.ToArray());
            }
        }

        bool SendOrder(Order order, int observed) => Room.SendInput(new[] {
            (byte)Round, order.Code, (byte)(observed & 255), (byte)(observed >> 8),
            (byte)(MatchNumber & 255), (byte)(MatchNumber >> 8)
        });

        void SendStatus()
        {
            if (!Room.SendControl(new[] { Status, (byte)Round, (byte)phase, Flags,
                (byte)(clockTicks & 255), (byte)(clockTicks >> 8), (byte)warmup, (byte)InputDelayTicks,
                (byte)(MatchNumber & 255), (byte)(MatchNumber >> 8) }))
                Abort("无法发送房间状态，请重新开房");
        }

        // Full synchronization is only needed at handshake and round setup. Never expose
        // the host's proposed replacements to the guest before both sides have locked in.
        void SendWorld()
        {
            int tick = Fight?.Tick ?? 0;
            using (var stream = new MemoryStream(96 + tick * 2))
            using (var w = new BinaryWriter(stream))
            {
                w.Write(World); w.Write((byte)phase); w.Write((byte)Round);
                w.Write((byte)WinsA); w.Write((byte)WinsB); w.Write((byte)DrawStreak);
                w.Write(Flags); w.Write((ushort)clockTicks);
                w.Write((byte)warmup); w.Write((byte)InputDelayTicks);
                w.Write((byte)DisconnectCount); w.Write((byte)(ForfeitSide + 1));
                w.Write((ushort)edgesA); w.Write((ushort)edgesB);
                w.Write((ushort)lateShotsA); w.Write((ushort)lateShotsB);
                w.Write((ushort)ConfirmedTick); w.Write((ushort)peerAge);
                if (guestReady) proposed[1].Write(w, book);
                if (Fight != null)
                {
                    w.Write(seed);
                    active[0].Write(w, book);
                    active[1].Write(w, book);
                    w.Write((ushort)tick);
                    w.Write(history, 0, 2 * tick);
                    w.Write(Fingerprint());
                }
                w.Write((ushort)MatchNumber);
                if (!Room.SendSnapshot(stream.ToArray())) Abort("无法发送房间快照，请重新开房");
            }
        }

        bool SendSteps(int start)
        {
            int count = Fight.Tick - start;
            var data = new byte[11 + 2 * count];
            data[0] = Batch;
            data[1] = (byte)Round;
            data[2] = (byte)(start & 255);
            data[3] = (byte)(start >> 8);
            data[4] = (byte)count;
            int stamp = Fingerprint();
            unchecked
            {
                for (int i = 0; i < 4; i++) data[5 + i] = (byte)(stamp >> (8 * i));
            }
            Buffer.BlockCopy(history, start * 2, data, 9, count * 2);
            data[data.Length - 2] = (byte)(MatchNumber & 255);
            data[data.Length - 1] = (byte)(MatchNumber >> 8);
            return Room.SendSnapshot(data);
        }

        // A consistency check, not a signature. Keep victory and essential counters in the
        // same reliable frame as the inputs that produced them.
        int Fingerprint()
        {
            var f = Fight;
            unchecked
            {
                int h = f.Tick * 31 + f.Seed;
                h = h * 31 + f.Pending.Count;
                h = h * 31 + f.Walls.Count;
                h = h * 31 + f.NextId;
                h = h * 31 + f.TargetAt;
                foreach (var u in f.Units)
                {
                    h = h * 31 + u.Cell; h = h * 31 + u.Hp;
                    h = h * 31 + u.Sp; h = h * 31 + u.Meter;
                    h = h * 31 + u.Fuel; h = h * 31 + u.Shield;
                    h = h * 31 + u.Destination; h = h * 31 + u.ActionStart;
                    h = h * 31 + (int)u.Action; h = h * 31 + u.Lock;
                    for (int i = 0; i < 2; i++) h = h * 31 + book.skills.IndexOf(u.Hand[i]);
                }
                return h * 31 + f.Winner;
            }
        }

        void ReadMessage(RoomMessage msg, Action<Fight> stepped)
        {
            byte[] d = msg.Data;
            // Every message carries a match number, including retransmitted ready and
            // input data. A delayed frame from round 1 of an older match is harmless.
            Check(d.Length >= 3);
            int game = Short(d, d.Length - 2);
            if (game < MatchNumber) return;
            if (game != MatchNumber)
            {
                Check(game == MatchNumber + 1 && LocalSide == 1 && RematchLocked &&
                    phase == DuelPhase.Finished && msg.Kind == RoomKind.Snapshot &&
                    d[0] == World && d[1] == (byte)DuelPhase.Preparing);
                NewMatch();
                awaitingWorld = true;
            }
            if (msg.Kind == RoomKind.Control && (d[0] == Vote || d[0] == Offer || d[0] == Confirm))
            {
                ReadVote(d);
                return;
            }
            if (msg.Kind == RoomKind.Control && d[0] == Ack)
            {
                Check(!awaitingWorld);
                ReadAck(d);
                return;
            }
            if (LocalSide == 0)
            {
                if (msg.Kind == RoomKind.Input)
                {
                    if (d.Length != 6 || !Order.Decode(d[1], out var order)) throw new InvalidDataException();
                    if (phase != DuelPhase.Fighting || Resuming || d[0] != Round || order.Key == Act.Idle) return;
                    Schedule(1, Short(d, 2), order);
                    return;
                }
                Check(msg.Kind == RoomKind.Control && d.Length == 20 && d[0] == SelectDeck);
                if ((phase != DuelPhase.Preparing && phase != DuelPhase.Intermission) ||
                    d[1] != Round || guestReady || Resuming) return;
                using (var r = new BinaryReader(new MemoryStream(d, 2, 16, false)))
                {
                    var next = Loadout.Read(r, book);
                    Check(next.CanReplace(active[1]));
                    proposed[1] = next;
                    guestReady = true;
                }
                OnReady();
                return;
            }
            if (d[0] == World)
            {
                Check(msg.Kind == RoomKind.Snapshot && d.Length <= MaxTicks * 2 + 96);
                Check(awaitingWorld || phase == DuelPhase.Preparing || phase == DuelPhase.Intermission);
                ReadWorld(d);
                return;
            }
            Check(!awaitingWorld);
            if (d[0] == Status)
            {
                Check(msg.Kind == RoomKind.Control && d.Length == 10 && d[1] == Round && d[3] <= 3);
                var next = (DuelPhase)d[2];
                Check(next == phase || (phase == DuelPhase.Countdown && next == DuelPhase.Fighting));
                phase = next;
                clockTicks = Short(d, 4);
                warmup = d[6];
                InputDelayTicks = d[7];
                Check(clockTicks <= BreakTicks && warmup <= ResumeTicks &&
                    InputDelayTicks >= MinDelay && InputDelayTicks <= MaxDelay);
                hostReady = (d[3] & 1) != 0;
                // A status already in transit can predate the local ready click.
                guestReady |= (d[3] & 2) != 0;
                return;
            }
            Check(msg.Kind == RoomKind.Snapshot && d[0] == Batch && d.Length >= 13);
            Check(phase == DuelPhase.Fighting && d[1] == Round && Short(d, 2) == Fight.Tick);
            int count = d[4];
            Check(count > 0 && count <= MaxBatch && d.Length == 11 + count * 2 && Fight.Tick + count <= MaxTicks);
            for (int i = 0; i < count; i++) Replay(d[9 + 2 * i], d[10 + 2 * i], stepped);
            int stamp = Short(d, 5) | (Short(d, 7) << 16);
            Check(stamp == Fingerprint());
            if (Fight.Ended) Score();
        }

        void Replay(byte first, byte second, Action<Fight> callback)
        {
            if (Fight.Ended || !Order.Decode(first, out var a) || !Order.Decode(second, out var b))
                throw new InvalidDataException();
            int offset = Fight.Tick * 2;
            history[offset] = first;
            history[offset + 1] = second;
            Fight.Step(a, b);
            callback?.Invoke(Fight);
        }

        void ReadWorld(byte[] d)
        {
            using (var stream = new MemoryStream(d, 0, d.Length - 2, false))
            using (var r = new BinaryReader(stream))
            {
                r.ReadByte();
                var next = (DuelPhase)r.ReadByte();
                Check(next == DuelPhase.Preparing || next == DuelPhase.Countdown || next == DuelPhase.Fighting ||
                    next == DuelPhase.Intermission || next == DuelPhase.Finished);
                if (!awaitingWorld) Check(next == DuelPhase.Countdown);
                phase = next;
                Round = r.ReadByte(); WinsA = r.ReadByte(); WinsB = r.ReadByte(); DrawStreak = r.ReadByte();
                Check(Round >= 1 && Round <= 6 && WinsA <= 2 && WinsB <= 2 && DrawStreak <= 2);
                Winner = WinsA >= 2 ? 0 : WinsB >= 2 ? 1 : DrawStreak >= 2 ? 2 : -1;
                int flags = r.ReadByte();
                Check(flags <= 3 && (flags == 0 || phase == DuelPhase.Preparing || phase == DuelPhase.Intermission));
                clockTicks = r.ReadUInt16();
                warmup = r.ReadByte();
                InputDelayTicks = r.ReadByte();
                DisconnectCount = r.ReadByte();
                ForfeitSide = r.ReadByte() - 1;
                edgesA = r.ReadUInt16(); edgesB = r.ReadUInt16();
                lateShotsA = r.ReadUInt16(); lateShotsB = r.ReadUInt16();
                ConfirmedTick = r.ReadUInt16(); peerAge = r.ReadUInt16();
                Check(InputDelayTicks >= MinDelay && InputDelayTicks <= MaxDelay &&
                    warmup <= ResumeTicks && DisconnectCount <= 2 && (ForfeitSide == -1 || ForfeitSide == 1));
                if (ForfeitSide == 1) Winner = 0;
                Check((Winner != -1) == (phase == DuelPhase.Finished));
                Check(clockTicks <= (phase == DuelPhase.Countdown ? StartTicks :
                    phase == DuelPhase.Intermission ? BreakTicks : 0));
                hostReady = (flags & 1) != 0;
                guestReady = (flags & 2) != 0;
                proposed[0] = null;
                proposed[1] = guestReady ? Loadout.Read(r, book) : null;
                if (phase == DuelPhase.Preparing)
                {
                    active[0] = active[1] = null;
                    OpponentDeck = Array.Empty<string>();
                    Fight = null;
                }
                else
                {
                    seed = r.ReadInt32();
                    active[0] = Loadout.Read(r, book);
                    active[1] = Loadout.Read(r, book);
                    int tick = r.ReadUInt16();
                    Check(tick <= MaxTicks && stream.Length - stream.Position == 2 * tick + 4);
                    Fight = CreateFight();
                    // Recovery must not replay obsolete audio/effects from the entire round.
                    for (int i = 0; i < tick; i++) Replay(r.ReadByte(), r.ReadByte(), null);
                    Fight.Events.Clear();
                    Check(r.ReadInt32() == Fingerprint());
                    Check(ForfeitSide == 1 || Fight.Ended == (phase == DuelPhase.Intermission || phase == DuelPhase.Finished));
                }
                Check(stream.Position == stream.Length);
                awaitingWorld = false;
                lostAt = -1;
                error = "";
                ResetInput();
            }
        }
    }
}
