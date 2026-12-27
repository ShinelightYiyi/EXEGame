using System.Collections;
using Neon.Pulse;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Neon.Tests
{
    public sealed class RehearsalTests
    {
        [UnityTest] public IEnumerator ReplayingAnAlternativeFightCannotRewindTheExpedition()
        {
            yield return SceneManager.LoadSceneAsync("SampleScene",LoadSceneMode.Single);
            yield return null;
            var g=Object.FindFirstObjectByType<RelayController>().PulseGame;
            g.Automated=true;
            var slot=new MemoryRunSlot();g.SetRunSlot(slot);
            var d=g.Data;
            void Reach(Panel page)
            {
                for(int i=0;i<400&&(g.Busy||d.Page!=page);i++)g.Update(.08f);
                Assert.AreEqual(page,d.Page);
                Assert.False(g.Busy);
            }
            Assert.False(g.BeginRehearsal());
            g.Activate(0);Reach(Panel.Presets);
            d.SeedInput="7";g.Activate(0);Reach(Panel.Briefing);
            var pilot=new Pilot(435,2);
            g.TestPilot=f=>pilot.Think(f,f.A);
            g.Activate(0);Reach(Panel.Field);
            Assert.False(g.BeginRehearsal());
            Reach(Panel.Recap);
            var original=d.Fight;
            var tape=d.Trip.Tape.ToArray();
            var offers=d.Trip.Offers.ToArray();
            int count=d.Moments.Count,life=d.Trip.Life,damage=d.Trip.Totals.Damage;
            string before=slot.Data;
            Assert.IsNotEmpty(before);
            g.TestPilot=null;
            g.Activate(2);
            Assert.True(d.CanPractise);
            Assert.True(g.FocusReplay(100));
            Assert.False(g.BeginRehearsal(-1));
            Assert.True(g.BeginRehearsal());
            Assert.AreEqual(0,d.Fight.Tick);
            Assert.False(g.BeginRehearsal());
            Assert.False(g.RequestTrainingStep());
            g.Update(.5f);Assert.AreEqual(0,d.Fight.Tick);
            g.Update(.51f);Assert.AreEqual(0,d.Fight.Tick);
            g.Update(.1f);Assert.Greater(d.Fight.Tick,0);
            g.Activate(4);Assert.AreEqual(0,d.Fight.Tick);
            Assert.AreEqual(Fight.Hz,d.Countdown);
            for(int i=0;i<850&&!d.Fight.Ended;i++)g.Update(.18f);
            Assert.True(d.Fight.Ended);
            Assert.GreaterOrEqual(d.PracticeHp,0);
            int stop=d.Fight.Tick;
            g.Update(1f);Assert.AreEqual(stop,d.Fight.Tick);
            Assert.True(d.Rehearsing);
            Assert.AreNotSame(original,d.Fight);
            g.Activate(5);
            Assert.True(d.FreezeReplay);Assert.True(d.Reviewing);
            Assert.AreEqual(100,d.Fight.Tick);
            Assert.AreEqual(d.ReferenceHp,d.Fight.A.Hp);
            Assert.True(g.FocusReplay(d.ReplayEnd));
            g.Activate(4);
            Assert.AreEqual(d.ReplayEnd-Fight.Hz,d.Fight.Tick);
            g.Back();
            Assert.AreEqual(d.ReplayEnd,d.Fight.Tick);
            Assert.True(d.FreezeReplay);
            g.Back();
            Assert.AreEqual(Panel.Recap,d.Page);
            Assert.AreSame(original,d.Fight);
            Assert.AreSame(original,d.Trip.Fight);
            Assert.AreEqual(Node.Spoils,d.Trip.Node);
            Assert.AreEqual(1,d.Trip.Battles);
            Assert.AreEqual(count,d.Moments.Count);
            Assert.AreEqual(life,d.Trip.Life);
            Assert.AreEqual(damage,d.Trip.Totals.Damage);
            CollectionAssert.AreEqual(tape,d.Trip.Tape);
            CollectionAssert.AreEqual(offers,d.Trip.Offers);
            Assert.AreEqual(before,slot.Data);
            g.Activate(0);Reach(Panel.Loot);
            Assert.True(d.Trip.CanTake(0));
            g.Home();
        }
    }
}
