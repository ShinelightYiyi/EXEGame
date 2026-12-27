using Neon.Pulse;
using NUnit.Framework;

namespace Neon.Tests
{
    public sealed class RoomInviteTests
    {
        [TestCase("10.0.0.1",1024)]
        [TestCase("127.0.0.1",65535)]
        [TestCase("169.254.0.3",29651)]
        [TestCase("172.16.1.2",31000)]
        [TestCase("172.31.255.254",28625)]
        [TestCase("192.168.128.2",2355)]
        public void ReadablePrivateInvitePreservesLeadingZeroes(string address,int port)
        {
            Assert.True(RoomInvite.TryCreate(address,port,"004939",out var share));
            Assert.True(RoomInvite.TryRead("  "+share+"\n",out var parsed));
            Assert.AreEqual(share.Address,parsed.Address);
            Assert.AreEqual(port,parsed.Port);
            Assert.AreEqual("004939",parsed.Code);
        }
        [TestCase("NR 172.32.3.4:28625 #000000")]
        [TestCase("NR 172.15.9.1:28625 #000000")]
        [TestCase("NR 192.169.2.1:28625 #000000")]
        [TestCase("NR 0.0.0.0:28625 #000000")]
        [TestCase("NR example.test:28625 #000000")]
        [TestCase("NR 127.0.000.1:28625 #000000")]
        [TestCase("NR 127.1:28625 #000000")]
        [TestCase("NR 127.0.256.1:28625 #000000")]
        [TestCase("NR 127.0.0.1:28625 # 12345")]
        [TestCase("NR 127.0.0.1:28625 #0000123")]
        [TestCase("NR 127.0.0.1:28625 #１２３４５６")]
        [TestCase("NR 127.0.0.1:65536 #000000")]
        [TestCase("NR 127.0.0.1:1023 #000000")]
        [TestCase("NR 127.0.0.1:2000 #000000\nOPEN")]
        [TestCase("NR 127.0.0.1:3256\0 #000000")]
        [TestCase(null)]
        public void InvalidAndExternalDestinationsHaveNoResult(string value)
        {
            Assert.False(RoomInvite.TryRead(value,out var parsed));
            Assert.IsNull(parsed.Address);
        }
    }
}
