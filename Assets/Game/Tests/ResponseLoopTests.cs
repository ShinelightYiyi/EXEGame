using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using Neon.Pulse;

namespace Neon.Tests
{
    public sealed class ResponseLoopTests
    {
        CombatBook book;
        [SetUp] public void Setup()
        {
            book=ScriptableObject.CreateInstance<CombatBook>();
            SignalDefaults.Populate(book);
        }
        [TearDown] public void Cleanup()=>Object.DestroyImmediate(book);

        static List<Notice> Play(ResponseLoop loop)
        {
            var events=new List<Notice>();
            for(int tick=1;tick<=ResponseLoop.Duration;tick++)
            {
                loop.Step();
                var f=loop.Fight;
                Assert.AreEqual(tick,f.Tick);
                events.AddRange(f.Events);
                if(tick<ResponseLoop.Duration)Assert.IsFalse(loop.Complete);
                foreach(var e in f.Events)
                {
                    if(e.Kind==PulseEvent.Perfect)Assert.AreEqual("完美格挡",loop.Caption);
                    if(e.Kind==PulseEvent.Damage && e.Hit.Kind==AttackKind.Red)
                        Assert.AreEqual("红技重击",loop.Caption);
                }
            }
            Assert.IsTrue(loop.Complete);
            loop.Step();
            Assert.AreEqual(ResponseLoop.Duration,loop.Fight.Tick);
            Assert.IsEmpty(loop.Fight.Pending);
            Assert.IsFalse(loop.Fight.Ended);
            return events;
        }

        static int[] Times(List<Notice> events,PulseEvent kind)=>
            events.FindAll(e=>e.Kind==kind).ConvertAll(e=>e.Tick).ToArray();

        [Test] public void DefaultPassUsesThreeBladeOrdersAPerfectGuardAndAPaidRedCard()
        {
            var loop=new ResponseLoop(book);
            var f=loop.Fight;
            Assert.IsTrue(f.Training);
            Assert.IsFalse(f.Duel);
            Assert.AreEqual(6,f.A.Cell);
            Assert.AreEqual(6,f.B.Cell);
            var events=Play(loop);
            CollectionAssert.AreEqual(new[]{18,72,126},Times(events,PulseEvent.Swing));
            CollectionAssert.AreEqual(new[]{48,99,165,456},Times(events,PulseEvent.Damage));
            CollectionAssert.AreEqual(new[]{216,390},Times(events,PulseEvent.Cast));
            CollectionAssert.AreEqual(new[]{294},Times(events,PulseEvent.Guard));
            CollectionAssert.AreEqual(new[]{300},Times(events,PulseEvent.Perfect));
            CollectionAssert.AreEqual(new[]{165,300},Times(events,PulseEvent.Point));
            var damage=events.FindAll(e=>e.Kind==PulseEvent.Damage);
            CollectionAssert.AreEqual(new[]{9,11,18,30},damage.ConvertAll(e=>e.Value));
            foreach(var e in damage)
            {
                Assert.AreEqual(f.B.Id,e.Source);
                Assert.AreNotEqual(0,e.Hit.Landed & (1<<f.B.Id));
            }
            var heavy=damage[3].Hit;
            Assert.AreEqual(AttackKind.Red,heavy.Kind);
            Assert.AreEqual("wave",heavy.Cast.Skill.id);
            Assert.AreEqual(0,heavy.Cast.Slot);
            Assert.AreEqual(3,f.A.Stats.Paid);
            Assert.AreEqual(0,f.A.Sp);
            Assert.AreEqual(68,f.A.Stats.Damage);
            Assert.AreEqual(0,f.A.Stats.Lost);
            Assert.AreEqual(f.B.Max,f.B.Hp);
            Assert.AreEqual("红技重击",loop.Caption);
        }

        [Test] public void RebuildingStartsASeparatePassWithoutMutatingTheLibrary()
        {
            var wave=book.Find("wave");
            var first=new ResponseLoop(book);
            var events=Play(first);
            var again=new ResponseLoop(book);
            Assert.AreNotSame(first.Fight,again.Fight);
            Assert.AreEqual(0,again.Fight.Tick);
            Assert.AreEqual(0,again.Fight.A.Stats.Damage);
            Assert.AreSame(wave,book.Find("wave"));
            Assert.AreEqual(66,wave.beats[0].tick);
            Assert.AreEqual(3,wave.cost);
            CollectionAssert.AreEqual(Times(events,PulseEvent.Damage),Times(Play(again),PulseEvent.Damage));
        }

        [Test] public void SmallerWindowsRetainTheActualThirdHitAndOneTickPerfect()
        {
            book.rules.comboWindow=40;
            book.rules.perfectTicks=1;
            var events=Play(new ResponseLoop(book));
            CollectionAssert.AreEqual(new[]{18,58,98},Times(events,PulseEvent.Swing));
            CollectionAssert.AreEqual(new[]{48,85,137,456},Times(events,PulseEvent.Damage));
            CollectionAssert.AreEqual(new[]{300},Times(events,PulseEvent.Guard));
            CollectionAssert.AreEqual(new[]{300},Times(events,PulseEvent.Perfect));
        }

        [Test] public void InsufficientPointsNeverCreatesATransaction()
        {
            book.rules.startPoints=0;
            book.rules.hitsPerPoint=10;
            var loop=new ResponseLoop(book);
            var events=Play(loop);
            var red=events.Find(e=>e.Kind==PulseEvent.Damage && e.Hit.Kind==AttackKind.Red);
            Assert.AreEqual(456,red.Tick);
            Assert.AreEqual(-1,red.Hit.Cast.Slot);
            Assert.AreEqual(0,red.Hit.Cast.Paid);
            Assert.AreEqual(0,loop.Fight.A.Stats.Paid);
            Assert.AreEqual(1,loop.Fight.A.Sp);
            Assert.IsEmpty(Times(events,PulseEvent.Invalid));
        }

        [Test] public void OversizedTimingsDoNotStrandCastsOrAnnounceAFakeCombo()
        {
            book.rules.bladeTicks[0]=int.MaxValue;
            book.rules.perfectRecovery=int.MaxValue;
            book.Find("wave").beats[0].tick=int.MaxValue;
            var loop=new ResponseLoop(book);
            var events=Play(loop);
            Assert.IsEmpty(Times(events,PulseEvent.Swing));
            Assert.IsEmpty(Times(events,PulseEvent.Perfect));
            CollectionAssert.AreEqual(new[]{48,456},Times(events,PulseEvent.Damage));
            Assert.AreEqual(0,loop.Fight.A.Stats.Hits);
            Assert.AreEqual(0,loop.Fight.A.Stats.Paid);
            Assert.AreEqual(int.MaxValue,book.Find("wave").beats[0].tick);
            Assert.AreEqual(int.MaxValue,book.rules.bladeTicks[0]);
        }
    }
}
