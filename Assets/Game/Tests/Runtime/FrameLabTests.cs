using System.Collections;
using Neon.Pulse;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Neon.Tests
{
    public sealed class FrameLabTests
    {
        [UnityTest] public IEnumerator OneRequestAlwaysSettlesOneTickIncludingHitStop()
        {
            yield return SceneManager.LoadSceneAsync("SampleScene",LoadSceneMode.Single);
            yield return null;
            var g=Object.FindFirstObjectByType<RelayController>().PulseGame;
            g.Automated=true;
            Assert.False(g.RequestTrainingStep());
            g.Preview(null);
            Assert.True(g.SetTrainingPause(true));
            var f=g.Data.Fight;
            g.Update(.8f);Assert.Zero(f.Tick);
            g.SimulatedA=new Order(Act.Blade);
            for(int i=1;i<=125;i++)
            {
                if(i==35||i==72)g.SimulatedA=new Order(Act.Blade);
                Assert.True(g.RequestTrainingStep());
                Assert.False(g.RequestTrainingStep());
                g.Update(i%2==0?.182f:.00001f);
                g.Update(.15f);
                Assert.AreEqual(i,f.Tick);
            }
            var damage=f.Rules.bladeDamage;
            Assert.AreEqual(damage[0]+damage[1]+damage[2],f.A.Stats.Damage);
            Assert.AreEqual(3,f.A.Stats.Hits);
            g.Activate(0);Assert.AreEqual(Act.Left,g.PendingInput.Key);
            g.Activate(6);Assert.AreEqual(Act.Idle,g.PendingInput.Key);
            g.Activate(5);g.Update(.6f);
            Assert.AreEqual(126,f.Tick);
            g.Back();Assert.False(g.RequestTrainingStep());
            g.Back();g.Update(.5f);Assert.AreEqual(126,f.Tick);
            g.Activate(4);g.Update(.05f);Assert.Greater(f.Tick,126);
            Assert.False(g.Data.FrameHold);
            Assert.True(g.RequestTrainingStep());g.Update(1);
            Assert.True(g.Data.FrameHold);
            g.Home();Assert.False(g.Data.FrameHold);
        }

        [UnityTest] public IEnumerator TrainingUsesButtonsInsteadOfStealingCustomPeriodBinding()
        {
            yield return SceneManager.LoadSceneAsync("SampleScene",LoadSceneMode.Single);
            yield return null;
            var g=Object.FindFirstObjectByType<RelayController>().PulseGame;
            g.Automated=true;g.Preview(null);
            var bindings=new BattleBindings();
            Assert.True(bindings.Bind(0,Command.Guard,Key.Period,out _));
            g.SetBindings(bindings);
            Assert.False(g.Data.StepKey);
            g.Activate(5);g.Update(.2f);
            Assert.True(g.Data.FrameHold);
            Assert.AreEqual(1,g.Data.Fight.Tick);
            g.Preview("arc");
            Assert.False(g.Data.FrameHold);
            Assert.AreEqual(0,g.Data.Fight.Tick);
            g.Home();
        }
    }
}
