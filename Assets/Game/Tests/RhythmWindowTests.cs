using Neon.Pulse;
using NUnit.Framework;
using UnityEngine;

namespace Neon.Tests
{
    // Uses only player orders and observed actions. No hand edits to locks,
    // skill points, combo state, buffs or positions after the round starts.
    public sealed class RhythmWindowTests
    {
        CombatBook book;
        static readonly Order Blade=new(Act.Blade),Gun=new(Act.Shot),Guard=new(Act.Guard);

        [SetUp] public void SetUp()
        {
            book=ScriptableObject.CreateInstance<CombatBook>();
            SignalDefaults.Populate(book);
        }
        [TearDown] public void TearDown()=>Object.DestroyImmediate(book);

        Fight Duel()
        {
            var f=new Fight(book,1,true);
            f.AddHero(0,6,book.openings.standard);
            f.AddHero(1,6,book.openings.standard);
            return f;
        }

        static void Advance(Fight f,int tick)
        {
            while(f.Tick<tick&&!f.Ended)f.Step();
            Assert.AreEqual(tick,f.Tick);
        }

        Fight Cut(int stage)
        {
            var f=Duel();
            for(int i=0;i<=stage;i++)
            {
                if(i>0)Advance(f,f.A.Lock-1);
                f.Step(Blade);
                Assert.AreEqual(i,f.A.Variant);
            }
            return f;
        }

        [Test] public void EachBladeHasItsOwnBufferedMovementBladeAndCastBoundaries()
        {
            int[] recovery={40,37,61};
            for(int stage=0;stage<3;stage++)
            foreach(var order in new[]{Blade,new Order(Act.Left),new Order(Act.Step,0,-1)})
            foreach(int shift in new[]{-1,0,6,12})
            {
                var f=Cut(stage);
                int start=f.Tick;
                int ready=start+recovery[stage]-(order.Key==Act.Left?4:0);
                Assert.AreEqual(ready,order.Key==Act.Left?f.A.CastReady:f.A.Lock);
                int press=ready-book.rules.bufferTicks+shift;
                Advance(f,press-1);
                f.Step(order);
                Advance(f,ready);
                bool starts=order.Key==Act.Step?f.A.Depart==ready:
                    f.A.Action==order.Key&&f.A.ActionStart==ready;
                Assert.AreEqual(shift>=0,starts,$"stage={stage} {order.Key} shift={shift}");
            }
        }

        [Test] public void MovementPermitsOneBufferedFollowUpOnArrival()
        {
            var f=Duel();
            f.Step(new Order(Act.Step,0,-1));
            int arrival=f.A.Arrival;
            f.Step(Blade);
            Assert.IsTrue(f.A.Moving);
            Advance(f,arrival-1);
            Assert.IsFalse(f.A.Action==Act.Blade);
            f.Step();
            Assert.AreEqual(2,f.A.Cell);
            Assert.AreEqual(Act.Blade,f.A.Action);
            Assert.AreEqual(arrival,f.A.ActionStart);
        }

        [Test] public void AShotCanMoveImmediatelyButGuardOpensLaterThanRefire()
        {
            var moving=Duel();
            moving.Step(Gun);
            moving.Step(new Order(Act.Step,0,-1));
            Assert.IsTrue(moving.A.Moving);
            var blocked=Duel();
            blocked.Step(Gun);
            Assert.AreEqual(blocked.A.Lock+1,blocked.A.GuardReady);
            Advance(blocked,blocked.A.Lock-1);
            blocked.Step(Guard);
            Assert.IsFalse(blocked.A.Guarding);
            blocked.Step(Guard);
            Assert.IsTrue(blocked.A.Guarding);
        }

        [Test] public void DeliberateStepReplacesQueuedBladeButHeldGunDoesNot()
        {
            foreach(var follow in new[]{new Order(Act.Step,1),Gun,Guard})
            {
                var f=Cut(0);
                int ready=f.A.Lock;
                Advance(f,ready-book.rules.bufferTicks-1);
                f.Step(Blade);
                Assert.AreEqual(ready,f.A.BufferedUntil);
                Advance(f,ready-7);
                f.Step(follow);
                Advance(f,ready);
                if(follow.Key==Act.Step)Assert.AreEqual(ready,f.A.Depart);
                if(follow.Key==Act.Shot)Assert.AreEqual(Act.Blade,f.A.Action);
                if(follow.Key==Act.Guard)
                {
                    Assert.AreEqual(Act.Idle,f.A.Action);
                    Assert.IsFalse(f.A.Guarding);
                }
            }
        }

        [Test] public void GuardEdgesAndWhiffRecoveryAreInclusiveAtTheirRealTick()
        {
            foreach(int lead in new[]{24,23,12,11,0})
            {
                var f=Duel();
                f.Step(default,Gun);
                int hit=f.Pending[0].At;
                Advance(f,hit-lead-1);
                f.Step(Guard);
                Advance(f,hit);
                Assert.AreEqual(lead<=11?1:0,f.A.Stats.Perfect);
                Assert.AreEqual(lead>=12&&lead<=23?1:0,f.A.Stats.Blocks);
                Assert.AreEqual(lead==24?6:lead>11?2:0,f.A.Stats.Lost);
                if(lead==24)
                {
                    Assert.AreEqual(hit+book.rules.missRecovery,f.A.Lock);
                    int recovery=f.A.Lock;
                    Advance(f,recovery-book.rules.bufferTicks-1);
                    f.Step(Blade);
                    Advance(f,recovery);
                    Assert.AreEqual(Act.Blade,f.A.Action);
                }
            }
        }

        [Test] public void SwitchingAfterOneShotPaysAtTheSecondHit()
        {
            var f=Duel();
            f.Step(Gun);
            Advance(f,f.A.Lock-1);
            f.Step(Blade);
            Advance(f,72);
            Assert.AreEqual(0,f.A.Stats.Earned);
            f.Step();
            Assert.AreEqual(2,f.A.Stats.Hits);
            Assert.AreEqual(1,f.A.Stats.Links);
            Assert.AreEqual(1,f.A.Stats.Earned);
            Assert.AreEqual(0,f.A.Meter);
        }
    }
}
