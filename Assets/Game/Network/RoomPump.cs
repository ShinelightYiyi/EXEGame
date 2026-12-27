using System;
using System.Collections.Generic;
using System.Net.Sockets;
using static Neon.Net.RoomWire;

namespace Neon.Net
{
    public sealed partial class LanRoom
    {
        const int ConnectTimeout = 7000, HandshakeTimeout = 5000, PingInterval = 1000, PingTimeout = 12000;
        const int MaxQueuedBytes = 2 * 1024 * 1024, MaxQueuedFrames = 256;
        const int BytesPerPump = 256 * 1024, CallsPerPump = 128;
        readonly Queue<byte[]> outbound = new Queue<byte[]>();
        readonly Queue<RoomMessage> inbound = new Queue<RoomMessage>();
        readonly byte[] header = new byte[HeaderSize];
        byte[] body;
        int incomingBytes, sent, read, sequence;
        bool awaitingPong;
        long started, pingAt;

        // A true return means copied into the current session's FIFO, not delivery confirmation.
        public bool SendInput(byte[] data) => !IsHost && Send(RoomKind.Input, data, MaxInputBytes);
        public bool SendSnapshot(byte[] data) => IsHost && Send(RoomKind.Snapshot, data, MaxSnapshotBytes);
        public bool SendControl(byte[] data) => Send(RoomKind.Control, data, MaxControlBytes);

        bool Send(RoomKind kind, byte[] data, int max)
        {
            if (!Connected || data == null || data.Length > max ||
                (kind != RoomKind.Control && data.Length == 0)) return false;
            // Keep a few slots for the heartbeat even under backpressure.
            if (outbound.Count >= MaxQueuedFrames - 4 ||
                PendingBytes + data.Length + HeaderSize > MaxQueuedBytes - 256) return false;
            return Enqueue((byte)kind, data);
        }

        bool Enqueue(byte type, byte[] data)
        {
            if (outbound.Count >= MaxQueuedFrames ||
                PendingBytes + data.Length + HeaderSize > MaxQueuedBytes) return false;
            byte[] frame = Frame(type, data);
            outbound.Enqueue(frame);
            PendingBytes += frame.Length;
            return true;
        }

        public bool TryReceive(out RoomMessage message)
        {
            if (inbound.Count == 0) { message = default; return false; }
            message = inbound.Dequeue();
            incomingBytes -= message.Data.Length + HeaderSize;
            return true;
        }

        void ClearQueues()
        {
            outbound.Clear();
            inbound.Clear();
            incomingBytes = PendingBytes = sent = read = 0;
            body = null;
            awaitingPong = false;
        }

        static bool Temporary(SocketError error) => error == SocketError.WouldBlock ||
            error == SocketError.InProgress || error == SocketError.IOPending ||
            error == SocketError.NoBufferSpaceAvailable || error == SocketError.Interrupted;

        // Rejection messages are best effort. Never wait on an untrusted or half-closed socket.
        static void SendReject(Socket socket, byte reason)
        {
            var frame = Frame(Reject, new[] { reason });
            try { socket.Send(frame, 0, frame.Length, SocketFlags.None, out _); }
            catch (Exception e) when (TransportError(e)) { }
        }

        void Refuse(byte reason)
        {
            SendReject(peer, reason);
            Drop(Reason(reason), true);
        }

        void Authenticate(byte type, byte[] data)
        {
            if (type == Reject)
            {
                // A full room may still hold the old socket. Retry that case until the
                // deadline. A different room must never become the automatic resume target.
                ReconnectRejected = PeerBound && !IsHost && data[0] != Full;
                Drop(Reason(data[0]), true);
                return;
            }
            if (type == Accept)
            {
                if (!Same(Proof(Accept, key, challenge, response), data, 0))
                { Drop("无法确认房间身份", true); return; }
                Established(response);
                return;
            }
            byte mismatch = Mismatch(data, rules);
            if (mismatch != 0) { Refuse(mismatch); return; }
            if (type == Challenge)
            {
                challenge = data;
                response = Hello(rules);
                byte[] reply = new byte[HelloSize + ProofSize];
                Buffer.BlockCopy(response, 0, reply, 0, HelloSize);
                Buffer.BlockCopy(Proof(Reply, key, challenge, response), 0, reply, HelloSize, ProofSize);
                Enqueue(Reply, reply);
            }
            else
            {
                if (!Same(Proof(Reply, key, challenge, data), data, HelloSize))
                { Refuse(PeerBound ? SeatMismatch : CodeMismatch); return; }
                Enqueue(Accept, Proof(Accept, key, challenge, data));
                Established(data);
            }
        }

        // Check direction, transport state and length before allocating a payload buffer.
        bool ValidHeader(byte type, int size)
        {
            if (header[0] != 0x4e || header[1] != 0x52 || header[2] != 0 || size < 0)
                return false;
            if (State == RoomState.Handshaking)
            {
                if (type == Reject) return size == 1;
                if (IsHost) return type == Reply && size == HelloSize + ProofSize;
                return challenge == null ? type == Challenge && size == HelloSize :
                    type == Accept && size == ProofSize;
            }
            if (!Connected) return false;
            switch (type)
            {
                case Ping: case Pong: return size == 4;
                case (byte)RoomKind.Input: return IsHost && size > 0 && size <= MaxInputBytes;
                case (byte)RoomKind.Snapshot: return !IsHost && size > 0 && size <= MaxSnapshotBytes;
                case (byte)RoomKind.Control: return size <= MaxControlBytes;
                default: return false;
            }
        }

        void Deliver(byte type, byte[] data)
        {
            if (!Connected) { Authenticate(type, data); return; }
            if (type == Ping)
            {
                if (!Enqueue(Pong, data)) Drop("心跳队列已满", true);
                return;
            }
            if (type == Pong)
            {
                if (awaitingPong && ReadInt(data, 0) == sequence)
                {
                    awaitingPong = false;
                    RttMs = (int)Math.Min(int.MaxValue, watch.ElapsedMilliseconds - pingAt);
                }
                return;
            }
            if (inbound.Count >= MaxQueuedFrames ||
                incomingBytes + data.Length + HeaderSize > MaxQueuedBytes)
            {
                Drop("接收队列已满，连接已关闭", true);
                return;
            }
            incomingBytes += data.Length + HeaderSize;
            inbound.Enqueue(new RoomMessage((RoomKind)type, data));
        }

        void ReceiveFrames()
        {
            int budget = BytesPerPump;
            for (int calls = 0; calls < CallsPerPump && budget > 0 && peer != null; calls++)
            {
                byte[] target = body ?? header;
                int length = Math.Min(target.Length - read, budget);
                int bytes = peer.Receive(target, read, length, SocketFlags.None, out var error);
                if (Temporary(error)) return;
                if (error != SocketError.Success || bytes == 0)
                {
                    Drop("对方已断开连接", !Connected);
                    return;
                }
                budget -= bytes;
                read += bytes;
                if (read < target.Length) continue;
                read = 0;
                if (body == null)
                {
                    int size = ReadInt(header, 4);
                    if (!ValidHeader(header[3], size))
                    {
                        Drop("消息类型、方向或长度无效", true);
                        return;
                    }
                    if (size > 0) { body = new byte[size]; continue; }
                }
                byte[] complete = body ?? Array.Empty<byte>();
                body = null;
                Deliver(header[3], complete);
            }
        }

        void Flush()
        {
            int budget = BytesPerPump;
            for (int calls = 0; calls < CallsPerPump && budget > 0 && outbound.Count != 0; calls++)
            {
                var data = outbound.Peek();
                int n = peer.Send(data, sent, Math.Min(data.Length - sent, budget), SocketFlags.None, out var error);
                if (Temporary(error)) return;
                if (error != SocketError.Success || n == 0) { Drop("消息发送失败", !Connected); return; }
                budget -= n;
                PendingBytes -= n;
                sent += n;
                if (sent == data.Length) { outbound.Dequeue(); sent = 0; }
            }
        }

        /// <summary>Bounded, nonblocking network work. Does not advance game time or invoke game callbacks.</summary>
        public void Pump()
        {
            if (disposed) return;
            try
            {
                if (IsHost && listeners.Count != 0) AcceptGuests();
                if (peer == null) return;
                long now = watch.ElapsedMilliseconds;
                if (State == RoomState.Connecting)
                {
                    if (now - started >= ConnectTimeout) { Drop("连接超时，请检查地址和端口", true); return; }
                    if (!attempt.Done) return;
                    if (!attempt.Succeeded) { Drop("无法连接房主，请检查地址和端口", true); return; }
                    attempt = null;
                    BeginHandshake();
                }
                if (State == RoomState.Handshaking && now - started >= HandshakeTimeout)
                { Drop("握手超时", true); return; }
                ReceiveFrames();
                if (peer == null) return;
                if (Connected)
                {
                    now = watch.ElapsedMilliseconds;
                    if (awaitingPong && now - pingAt >= PingTimeout) { Drop("连接超时"); return; }
                    if (!awaitingPong && now - pingAt >= PingInterval)
                    {
                        var ping = new byte[4];
                        PutInt(ping, 0, unchecked(++sequence));
                        if (!Enqueue(Ping, ping)) { Drop("发送队列已满", true); return; }
                        awaitingPong = true;
                        pingAt = now;
                    }
                }
                Flush();
            }
            catch (Exception e) when (TransportError(e))
            {
                if (IsHost && peer == null) Fail("监听中断，请重新开房");
                else Drop("连接中断，请检查双方网络", !Connected);
            }
        }
    }
}
