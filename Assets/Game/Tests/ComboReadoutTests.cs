using NUnit.Framework;
using UnityEngine;
using Neon.Pulse;

namespace Neon.Tests
{
    public sealed class ComboReadoutTests
    {
        CombatBook book;
        [SetUp] public void Setup()
        {
            book=ScriptableObject.CreateInstance<CombatBook>();
            SignalDefaults.Populate(book);
        }
        [TearDown] public void Cleanup()=>Object.DestroyImmediate(book);

        static readonly Order Gun=new(Act.Shot),Blade=new(Act.Blade),Left=new(Act.Left);
        Fight Pair(int a=6,int b=6,string card="guard")
        {
            var f=new Fight(book,1,true);
            f.AddHero(0,a,new[]{"guard"});
            f.AddHero(1,b,new[]{card});
            return f;
        }
        static ComboReadout Read(Fight f,int delay=1)=>new(f,f.A,delay);
        static void To(Fight f,int tick)
        {
            while(f.Tick<tick && !f.Ended)f.Step();
            Assert.AreEqual(tick,f.Tick);
        }

        [Test] public void ChainsUseActualStartsAndQueuedOrdersPrecedeNewDelayedInput()
        {
            var f=Pair();
            f.Step(Blade);
            Assert.AreEqual(1,Read(f).Stage);
            Assert.AreEqual(1f,Read(f).Chain);
            To(f,27);
            Assert.IsFalse(Read(f).CanChain);
            Assert.IsTrue(Read(f,2).CanChain);
            f.Step();
            Assert.IsTrue(Read(f).CanChain);
            f.Step(Blade);
            Assert.IsTrue(Read(f).Queued);
            Assert.IsTrue(Read(f,20).Queued);
            Assert.IsFalse(Read(f).CanChain);
            To(f,41);
            Assert.AreEqual(2,Read(f).Stage);
            To(f,77);
            f.Step(Blade);
            Assert.AreEqual(3,Read(f).Stage);
            Assert.AreEqual(0f,Read(f).Chain);
            Assert.IsFalse(Read(f).CanChain);
            To(f,139);
            Assert.AreEqual(0,Read(f).Stage);
        }

        [Test] public void StaleQueueAndLatestLegalStartAreNotConfused()
        {
            var f=Pair();
            f.Step(Blade);To(f,27);f.Step(Blade);
            Assert.IsFalse(Read(f).Queued || Read(f).CanChain);
            To(f,40);
            Assert.IsTrue(Read(f).CanChain);
            To(f,90);
            Assert.IsTrue(Read(f).CanChain);
            Assert.IsFalse(Read(f,2).CanChain);
            f.Step();
            Assert.AreEqual(0,Read(f).Stage);
            Assert.AreEqual(0f,Read(f).Chain);
        }

        [Test] public void GunToBladeUsesTheLastInclusiveContactAndRealBuffer()
        {
            book.rules.switchWindow=39;
            var f=Pair();
            f.Step(Gun);To(f,33);
            Assert.AreEqual(Act.Idle,Read(f).SwitchTo);
            f.Step();
            Assert.AreEqual(Act.Blade,Read(f).SwitchTo);
            Assert.AreEqual(Act.Blade,Read(f,9).SwitchTo);
            Assert.AreEqual(Act.Idle,Read(f,10).SwitchTo);
            f.Step(Blade);
            Assert.AreEqual(Act.Idle,Read(f).SwitchTo);
            To(f,73);
            Assert.AreEqual(1,f.A.Stats.Links);
            book.rules.switchWindow=38;
            f=Pair();f.Step(Gun);To(f,34);
            Assert.AreEqual(Act.Idle,Read(f).SwitchTo);
        }

        [Test] public void ShotCannotBufferAndCooldownIsCheckedWhenItHits()
        {
            book.rules.switchCooldown=43;
            var f=Pair();
            f.Step(Gun);To(f,34);f.Step(Blade);To(f,81);
            Assert.AreEqual(116,f.A.LinkReady);
            Assert.AreEqual(Act.Idle,Read(f).SwitchTo);
            Assert.AreEqual(Act.Shot,Read(f,2).SwitchTo);
            f.Step();
            Assert.AreEqual(Act.Shot,Read(f).SwitchTo);
            f.Step(Gun);To(f,116);
            Assert.AreEqual(2,f.A.Stats.Links);
            book.rules.switchCooldown=44;
            f=Pair();f.Step(Gun);To(f,34);f.Step(Blade);To(f,82);
            Assert.AreEqual(Act.Idle,Read(f).SwitchTo);
        }

        [Test] public void BladeRangeUsesReservedLandingAndThePreviouslyHitActor()
        {
            var f=Pair(5,5);
            f.Step(Gun);To(f,34);
            Assert.AreEqual(Act.Idle,Read(f).SwitchTo);
            f.Step(new Order(Act.Step,1));
            Assert.IsTrue(f.A.Moving);
            Assert.AreEqual(Act.Blade,Read(f).SwitchTo);
            f.Step(Blade);To(f,77);
            Assert.AreEqual(1,f.A.Stats.Links);

            f=Pair();
            f.Step(Gun);To(f,34);
            f.AddHero(1,7,System.Array.Empty<string>()); // A different target on the same row.
            f.Step(default,new Order(Act.Step,0,1));
            Assert.AreEqual(Act.Idle,Read(f).SwitchTo);
            To(f,46);
            f.Step(default,new Order(Act.Step,0,-1));
            Assert.AreEqual(Act.Blade,Read(f).SwitchTo);
        }

        [Test] public void ShieldGuardOldAttackAndFullMeterSuppressSpeculativeHints()
        {
            var f=Pair();
            f.Step(Gun);To(f,34);f.Step(default,Left);
            Assert.AreEqual(Act.Idle,Read(f).SwitchTo);
            To(f,43);
            Assert.Greater(f.B.Shield,0);
            Assert.AreEqual(Act.Idle,Read(f).SwitchTo);
            f=Pair();f.Step(Gun);To(f,34);f.Step(default,new Order(Act.Guard));
            Assert.AreEqual(Act.Idle,Read(f).SwitchTo);
            f=Pair();f.Step(Gun);To(f,42);f.Step(Gun);To(f,72);
            Assert.AreEqual(Act.Idle,Read(f).SwitchTo);
            To(f,76);
            Assert.AreEqual(Act.Blade,Read(f).SwitchTo);
            f.A.StunUntil=90;
            Assert.AreEqual(Act.Idle,Read(f).SwitchTo);
            book.rules.startPoints=book.rules.maxPoints;
            f=Pair();f.Step(Gun);To(f,34);
            Assert.AreEqual(Act.Idle,Read(f).SwitchTo);
            f=Pair();f.Step(Blade);To(f,34);
            Assert.IsTrue(Read(f).CanChain);
        }

        [Test] public void RealDodgeAndLinkShareOneBonusAndLastConsumableTick()
        {
            book.rules.dodgeBonus=31;
            var f=Pair(card:"volta");
            f.Step(Gun,Left);To(f,35);f.Step(new Order(Act.Step,1));To(f,55);
            Assert.AreEqual(1,f.A.Stats.Evades);
            Assert.AreEqual(86,f.A.BonusUntil);
            Assert.IsTrue(Read(f).DodgeReady);
            Assert.AreEqual(Act.Idle,Read(f).SwitchTo);
            Assert.IsFalse(Read(f,2).DodgeReady);
            Assert.AreEqual(Act.Blade,Read(f,2).SwitchTo);
            f.Step(Blade);To(f,86);
            Assert.AreEqual(1,f.A.Stats.Links);
            Assert.AreEqual(1,f.A.Stats.Earned);
            Assert.AreEqual(0,f.A.Meter);
            Assert.IsFalse(Read(f).DodgeReady);
        }

        [Test] public void OpponentArrivalOnImpactEscapesButOneTickLaterStillLinks()
        {
            foreach(int travel in new[]{38,39})
            {
                book.rules.moveTicks=travel;
                var f=Pair();
                f.Step(Gun);To(f,34);
                f.Step(default,new Order(Act.Step,0,1));
                Assert.AreEqual(travel==38?Act.Idle:Act.Blade,Read(f).SwitchTo);
                f.Step(Blade);To(f,73);
                Assert.AreEqual(travel==38?0:1,f.A.Stats.Links);
            }
        }

        [Test] public void IncomingHitBreaksTheLinkAndAScheduledSkillOwnsTheNextInput()
        {
            var f=Pair();
            f.Step(Gun);To(f,34);
            f.Step(default,Gun);
            Assert.AreEqual(Act.Idle,Read(f).SwitchTo);
            To(f,68);
            Assert.AreEqual(0,f.A.LastTargets);
            Assert.AreEqual(Act.Idle,Read(f).SwitchTo);
            f=Pair();
            f.Step(Blade);To(f,31);
            Assert.IsTrue(Read(f).CanChain);
            f.Step(Left);
            Assert.AreEqual(Act.Left,f.A.Buffer.Key);
            Assert.IsFalse(Read(f,10).CanChain || Read(f).Queued);
            Assert.AreEqual(Act.Idle,Read(f,10).SwitchTo);
        }

        [Test] public void ReadingBothSeatsCannotAlterCombatAndDeadTargetsDoNotCount()
        {
            var f=Pair();
            f.Step(default,Gun);To(f,34);
            int notices=f.Events.Count,seed=f.Seed;
            for(int i=0;i<30;i++)Assert.AreEqual(Act.Blade,new ComboReadout(f,f.B).SwitchTo);
            Assert.AreEqual(34,f.Tick);
            Assert.AreEqual(seed,f.Seed);
            Assert.AreEqual(notices,f.Events.Count);
            Assert.AreEqual(Act.Idle,f.B.Buffer.Key);
            f.A.Hp=0;
            Assert.AreEqual(Act.Idle,new ComboReadout(f,f.B).SwitchTo);
            Assert.AreEqual(0,Read(f).Stage);
            Assert.AreEqual(Act.Idle,new ComboReadout(null,null).SwitchTo);
        }
    }
}
