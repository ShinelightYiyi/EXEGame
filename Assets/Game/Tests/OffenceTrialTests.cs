using NUnit.Framework;
using UnityEngine;
using Neon.Pulse;

namespace Neon.Tests
{
    public sealed class OffenceTrialTests
    {
        CombatBook book;
        [SetUp] public void Setup()
        {
            book=ScriptableObject.CreateInstance<CombatBook>();
            SignalDefaults.Populate(book);
        }
        [TearDown] public void Cleanup()=>Object.DestroyImmediate(book);

        static void To(OffenceTrial t,int tick)
        {
            while(t.Fight.Tick<tick && !t.Complete)t.Step();
            Assert.AreEqual(tick,t.Fight.Tick);
        }
        static void At(OffenceTrial t,int tick,Act key)
        {
            To(t,tick-1);
            t.Step(new Order(key));
        }
        static void Follow(OffenceTrial t)
        {
            for(int i=0;i<1500 && !t.Success;i++)
            {
                var key=t.Next;
                bool press=key!=Act.Idle && t.TargetTick==t.Fight.Tick+1 &&
                    t.Timing.Phase!=InputPhase.Buffered;
                t.Step(press?new Order(key):default);
            }
            Assert.IsTrue(t.Success,t.Hint);
            Assert.AreEqual(t.Required,t.Progress);
        }

        [Test] public void GunBladePaysOnContactAndPausesExactlyOnce()
        {
            var t=new OffenceTrial(book,0);
            var f=t.Fight;
            Assert.IsTrue(f.Training);
            Assert.AreEqual(0,f.A.Sp);
            Assert.AreEqual(Act.Shot,t.Next);
            At(t,1,Act.Shot);
            Assert.AreEqual(Act.Blade,t.Next);
            Assert.AreEqual(37,t.TargetTick);
            Assert.AreEqual(100,t.Deadline);
            At(t,37,Act.Blade);
            Assert.AreEqual(InputPhase.Buffered,t.Timing.Phase);
            To(t,72);
            Assert.AreEqual(1,t.Progress);
            Assert.AreEqual(0,t.Earned);
            Assert.IsFalse(t.Success);
            t.Step();
            Assert.IsTrue(t.Success);
            Assert.AreEqual(73,t.SuccessTick);
            Assert.AreEqual(1,t.Links);
            Assert.AreEqual(1,t.Earned);
            Assert.AreEqual(2,t.Hits);
            Assert.AreEqual(15,t.Damage);
            Assert.AreEqual(f.B.Max,f.B.Hp);
            Assert.AreEqual(6,f.B.Cell);
            To(t,t.SuccessTick+OffenceTrial.PauseTicks-1);
            Assert.IsFalse(t.Complete);
            t.Step(new Order(Act.Blade));
            Assert.IsTrue(t.Complete);
            t.Step();
            Assert.AreEqual(t.SuccessTick+OffenceTrial.PauseTicks,f.Tick);
        }

        [Test] public void StaleInputDoesNotRefreshAndTheTrueLastLinkTickStillCounts()
        {
            var t=new OffenceTrial(book,0);
            At(t,1,Act.Shot);
            At(t,30,Act.Blade);
            Assert.AreEqual(1,t.Early);
            At(t,37,Act.Blade);
            Assert.AreEqual(InputPhase.Stale,t.Timing.Phase);
            Assert.AreEqual(42,t.Fight.A.BufferedUntil);
            Assert.AreEqual(43,t.TargetTick);
            To(t,43);
            Assert.AreEqual(Act.Idle,t.Fight.A.Action);
            At(t,100,Act.Blade);
            To(t,130);
            Assert.IsTrue(t.Success);
            Assert.AreEqual(0,t.Late);
        }

        [Test] public void ExpiredAndReversedLinksCanRetryWithoutResettingTheFight()
        {
            var late=new OffenceTrial(book,0);
            At(late,1,Act.Shot);
            At(late,101,Act.Blade);
            To(late,131);
            Assert.AreEqual(1,late.Late);
            Assert.AreEqual(0,late.Links);
            Assert.IsFalse(late.Success);
            Follow(late);
            var reversed=new OffenceTrial(book,0);
            At(reversed,1,Act.Blade);
            At(reversed,41,Act.Shot);
            To(reversed,74);
            Assert.AreEqual(1,reversed.Links);
            Assert.AreEqual(1,reversed.Earned);
            Assert.IsFalse(reversed.Success);
            Follow(reversed);
            Assert.AreEqual(2,reversed.Links);
        }

        [Test] public void ComboRequiresThreeHitsNotThreeInputsOrAThirdSwing()
        {
            var t=new OffenceTrial(book,1);
            At(t,1,Act.Blade);
            At(t,35,Act.Blade);
            At(t,72,Act.Blade);
            To(t,116);
            Assert.AreEqual(2,t.Progress);
            Assert.IsFalse(t.Success);
            t.Step();
            Assert.AreEqual(117,t.SuccessTick);
            Assert.AreEqual(3,t.Hits);
            Assert.AreEqual(38,t.Damage);

            var miss=new OffenceTrial(book,1);
            At(miss,1,Act.Blade);
            At(miss,35,Act.Blade);
            miss.Fight.B.Cell=10; // Negative fixture: only the middle hit misses.
            To(miss,68);
            miss.Fight.B.Cell=6;
            At(miss,72,Act.Blade);
            To(miss,117);
            Assert.AreEqual(2,miss.Hits);
            Assert.IsFalse(miss.Success);
            Follow(miss);
        }

        [Test] public void LateBladeRestartsAndAConflictingShotUsesTheCombatReset()
        {
            var t=new OffenceTrial(book,1);
            At(t,1,Act.Blade);
            At(t,92,Act.Blade);
            Assert.AreEqual(1,t.Late);
            Assert.AreEqual(0,t.Fight.A.Variant);
            At(t,132,Act.Shot);
            Assert.AreEqual(1,t.Conflicts);
            Assert.AreEqual(0,t.Fight.A.Combo);
            Follow(t);
        }

        [Test] public void LeftSlotUsesRealPaymentAndWaitsForTheDamageEvent()
        {
            var t=new OffenceTrial(book,2);
            Assert.AreEqual("volta",t.Card.id);
            Assert.IsFalse(t.FallbackCard);
            At(t,1,Act.Shot);
            At(t,37,Act.Blade);
            To(t,73);
            Assert.AreEqual(1,t.Fight.A.Sp);
            Assert.AreEqual(Act.Left,t.Next);
            At(t,79,Act.Left);
            Assert.AreEqual(1,t.Fight.A.Stats.Paid);
            Assert.AreEqual(0,t.Fight.A.Sp);
            To(t,132);
            Assert.IsFalse(t.Success);
            t.Step();
            Assert.AreEqual(133,t.SuccessTick);
            Assert.AreEqual(25,t.Damage);
            Assert.AreEqual(1,t.Fight.A.Stats.Connected["volta"]);
        }

        [Test] public void PayingWithoutLandingDoesNotPassAndRedrawAllowsRetry()
        {
            var t=new OffenceTrial(book,2);
            At(t,1,Act.Shot);
            At(t,37,Act.Blade);
            At(t,79,Act.Left);
            t.Fight.B.Cell=10;
            To(t,133);
            Assert.AreEqual(1,t.Fight.A.Stats.Paid);
            Assert.IsFalse(t.Success);
            t.Fight.B.Cell=6;
            Follow(t);
            Assert.AreEqual(2,t.Fight.A.Stats.Paid);
        }

        [Test] public void UnsupportedDeckUsesALocalFallbackAndInvalidSkillInputCannotPay()
        {
            var adjacent=book.Find("twin");
            adjacent.cost=1;
            book.skills.Clear();
            book.skills.Add(adjacent);
            book.enemies.Clear();
            var t=new OffenceTrial(book,2);
            Assert.IsTrue(t.FallbackCard);
            At(t,1,Act.Left);
            Assert.AreEqual(0,t.Fight.A.Stats.Paid);
            Assert.AreEqual(1,t.Conflicts);
            Follow(t);
            Assert.AreEqual(1,book.skills.Count);
            Assert.AreSame(adjacent,book.skills[0]);
            Assert.AreEqual(1,t.Fight.A.Stats.Paid);
        }

        [Test] public void CustomMeterAndZeroCancelUseRealRules()
        {
            book.rules.maxPoints=1;
            book.rules.hitsPerPoint=5;
            var t=new OffenceTrial(book,0);
            At(t,1,Act.Shot);
            At(t,37,Act.Blade);
            To(t,73);
            Assert.AreEqual(1,t.Links);
            Assert.IsFalse(t.Success);
            Follow(t);
            Assert.AreEqual(1,t.Earned);
            book.rules.guardCancel=0;
            book.rules.bufferTicks=0;
            var c=new OffenceTrial(book,1);
            Follow(c);
            Assert.AreEqual(97,c.SuccessTick);
        }
    }
}
