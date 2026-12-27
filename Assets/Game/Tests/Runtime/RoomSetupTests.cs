using System.Collections;
using Neon.Pulse;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Neon.Tests
{
    public sealed class RoomSetupTests
    {
        [UnityTest]
        public IEnumerator InviteLoadingAndScopeAreExplicitAndNeverAutoConnect()
        {
            yield return SceneManager.LoadSceneAsync("SampleScene",LoadSceneMode.Single);
            yield return null;
            var g=Object.FindFirstObjectByType<RelayController>().PulseGame;
            g.Automated=true;
            var d=g.Data;
            void SetupPage()
            {
                g.Activate(1);
                for(int i=0;i<40&&g.Busy;i++)g.Update(.08f);
                g.Activate(2);
                for(int i=0;i<40&&g.Busy;i++)g.Update(.08f);
                Assert.AreEqual(Panel.Connect,d.Page);
            }
            const string sample="NR 192.168.12.4:51234 #000504";
            Assert.False(g.LoadInvitation(sample));
            Assert.False(g.TryInvitation(out _));
            SetupPage();
            Assert.True(RoomInvite.ValidCode(d.RoomCode));
            Assert.False(d.LocalOnly);
            g.Activate(8);Assert.True(d.LocalOnly);
            g.Activate(8);Assert.False(d.LocalOnly);
            g.Activate(5);Assert.AreEqual(2,d.Edit);
            Assert.True(g.LoadInvitation(sample));
            Assert.AreEqual(Panel.Connect,d.Page);
            Assert.AreEqual(-1,d.Edit);
            Assert.AreEqual("000504",d.RoomCode);
            Assert.AreEqual("51234",d.PortText);
            Assert.False(g.LoadInvitation("NR 1.2.3.4:1024 #000234"));
            Assert.AreEqual("192.168.12.4",d.Address);
            Assert.AreEqual("000504",d.RoomCode);
            d.PortText="0";g.Activate(2);
            Assert.AreEqual(Panel.Connect,d.Page);
            g.Home();g.LoopbackOnly=true;
            SetupPage();g.Activate(8);
            Assert.True(d.LocalOnly);Assert.True(d.PinLocal);
            Assert.False(g.LoadInvitation(sample));
            Assert.True(g.LoadInvitation("NR 127.0.0.1:29652 #000504"));
            Assert.False(g.TryInvitation(out _));
            g.Home();
        }
    }
}
