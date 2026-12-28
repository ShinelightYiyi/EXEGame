using System.Collections;
using System.Reflection;
using Neon.Pulse;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Neon.Tests
{
    public sealed class EffectLifetimeTests
    {
        [UnityTest] public IEnumerator SeekingInsideDroneLifetimeRestoresOnlyTheBody()
        {
            yield return SceneManager.LoadSceneAsync("SampleScene",LoadSceneMode.Single);
            yield return null;
            var g=Object.FindFirstObjectByType<RelayController>().PulseGame;
            g.Automated=true;
            var v=g.BoardView;
            var fx=(IList)typeof(Playfield).GetField("particles",BindingFlags.NonPublic|BindingFlags.Instance).GetValue(v);
            g.Preview("drone");
            var f=g.Data.Fight;
            void Jump(int target)
            {
                while(f.Tick<target)f.Step();
                v.Begin(f,0,true);
            }
            Jump(17);Assert.AreEqual(0,fx.Count);
            Jump(18);Assert.AreEqual(1,fx.Count);
            Jump(119);Assert.AreEqual(1,fx.Count);
            object body=fx[0];
            Assert.Zero((int)body.GetType().GetField("Handle").GetValue(body));
            Assert.AreEqual(101f/120,(float)body.GetType().GetField("Age").GetValue(body),.0001f);
            v.AdvanceHidden(1);
            Assert.AreEqual(1,fx.Count,"Body lifetime uses battle ticks");
            Jump(191);Assert.AreEqual(1,fx.Count);
            Jump(192);Assert.AreEqual(0,fx.Count);
        }

        [UnityTest] public IEnumerator LeavingOverlayDoesNotBankAHiddenImpact()
        {
            yield return SceneManager.LoadSceneAsync("SampleScene",LoadSceneMode.Single);
            yield return null;
            var g=Object.FindFirstObjectByType<RelayController>().PulseGame;
            g.Automated=true;
            var loop=new ResponseLoop(g.Data.Book);
            var v=g.BoardView;
            v.Begin(loop.Fight,0,true);
            while(loop.Fight.Tick<165)loop.Step();
            foreach(var e in loop.Fight.Events)v.Receive(e);
            var flags=BindingFlags.NonPublic|BindingFlags.Instance;
            var fx=(IList)typeof(Playfield).GetField("particles",flags).GetValue(v);
            var power=typeof(Playfield).GetField("contactStrength",flags);
            Assert.Greater(fx.Count,0);
            Assert.Greater((float)power.GetValue(v),0);
            v.AdvanceHidden(1);
            Assert.AreEqual(0,fx.Count);
            Assert.Zero((float)power.GetValue(v));
            Assert.AreEqual(165,loop.Fight.Tick);
        }
    }
}
