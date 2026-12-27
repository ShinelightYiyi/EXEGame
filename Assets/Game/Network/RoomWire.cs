using System;
using System.Security.Cryptography;
using System.Text;

namespace Neon.Net
{
    public enum RoomState { Idle, Listening, Connecting, Handshaking, Connected, Disconnected, Failed }
    public enum RoomKind : byte { Input = 16, Snapshot = 17, Control = 18 }

    public readonly struct RoomMessage
    {
        public readonly RoomKind Kind;
        public readonly byte[] Data;
        internal RoomMessage(RoomKind kind, byte[] data) { Kind = kind; Data = data; }
    }

    // The wire never reads runtime type names, object graphs or a peer-supplied array count.
    internal static class RoomWire
    {
        internal const int HeaderSize = 8;
        internal const byte Challenge = 1, Reply = 2, Accept = 3, Reject = 4, Ping = 5, Pong = 6;
        internal const int ProofSize = 32, LabelSize = 34, HelloSize = LabelSize + 16;
        internal const byte VersionMismatch = 1, RulesMismatch = 2, CodeMismatch = 3, Full = 4, SeatMismatch = 5;
        static readonly UTF8Encoding Utf8 = new UTF8Encoding(false, true);

        internal static byte[] RoomKey(string code)
        {
            if (string.IsNullOrWhiteSpace(code) || code.Length > 64 || Utf8.GetByteCount(code) > 64)
                throw new ArgumentException("请输入 1 至 64 字节的房间码");
            return Utf8.GetBytes(code);
        }

        internal static byte[] Rules(string text)
        {
            if (string.IsNullOrWhiteSpace(text) || text.Length > 1048576)
                throw new ArgumentException("规则标识为空或过长");
            using (var hash = SHA256.Create()) return hash.ComputeHash(Utf8.GetBytes(text));
        }

        internal static void PutInt(byte[] bytes, int at, int value)
        {
            unchecked
            {
                bytes[at] = (byte)value;
                bytes[at + 1] = (byte)(value >> 8);
                bytes[at + 2] = (byte)(value >> 16);
                bytes[at + 3] = (byte)(value >> 24);
            }
        }

        internal static int ReadInt(byte[] bytes, int at) =>
            bytes[at] | (bytes[at + 1] << 8) | (bytes[at + 2] << 16) | (bytes[at + 3] << 24);

        internal static byte[] Frame(byte kind, byte[] body)
        {
            var frame = new byte[HeaderSize + body.Length];
            frame[0] = 0x4e; frame[1] = 0x52; frame[2] = 0; frame[3] = kind;
            PutInt(frame, 4, body.Length);
            Buffer.BlockCopy(body, 0, frame, HeaderSize, body.Length);
            return frame;
        }

        internal static byte[] Hello(byte[] rules)
        {
            var result = new byte[HelloSize];
            result[0] = (byte)(LanRoom.ProtocolVersion & 255);
            result[1] = (byte)(LanRoom.ProtocolVersion >> 8);
            Buffer.BlockCopy(rules, 0, result, 2, 32);
            var nonce = new byte[16];
            using (var rng = RandomNumberGenerator.Create()) rng.GetBytes(nonce);
            Buffer.BlockCopy(nonce, 0, result, LabelSize, nonce.Length);
            return result;
        }

        internal static byte Mismatch(byte[] hello, byte[] rules)
        {
            if ((hello[0] | (hello[1] << 8)) != LanRoom.ProtocolVersion) return VersionMismatch;
            return Same(rules, hello, 2) ? (byte)0 : RulesMismatch;
        }

        // Domain-separated proofs bind both fresh nonces and both protocol labels.
        internal static byte[] Proof(byte role, byte[] key, byte[] host, byte[] guest)
        {
            var input = new byte[1 + HelloSize * 2];
            input[0] = role;
            Buffer.BlockCopy(host, 0, input, 1, HelloSize);
            Buffer.BlockCopy(guest, 0, input, 1 + HelloSize, HelloSize);
            using (var mac = new HMACSHA256(key)) return mac.ComputeHash(input);
        }

        // The label is distinct from the Reply and Accept proof labels. The binding is
        // never transmitted. It is for accidental room/seat reuse on a trusted LAN only.
        internal static byte[] SeatKey(byte[] roomKey, byte[] host, byte[] guest) =>
            Proof(0x80, roomKey, host, guest);

        internal static bool Same(byte[] expected, byte[] received, int offset)
        {
            int difference = 0;
            for (int i = 0; i < expected.Length; i++)
                difference |= expected[i] ^ received[offset + i];
            return difference == 0;
        }

        internal static string Reason(byte reason)
        {
            switch (reason)
            {
                case VersionMismatch: return "联机协议版本不同，请使用相同版本";
                case RulesMismatch: return "双方战斗规则不同，请检查游戏配置";
                case CodeMismatch: return "房间码错误，请重新输入";
                case Full: return "房间已满，请稍后再试";
                case SeatMismatch: return "该房间已绑定原访客，请与房主重新开房";
                default: return "房主拒绝了连接";
            }
        }
    }
}
