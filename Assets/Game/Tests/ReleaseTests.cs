using NUnit.Framework;
using UnityEngine;
using Neon.Pulse;

namespace Neon.Tests
{
    public sealed class ReleaseTests
    {
        CombatBook book;
        [SetUp] public void Setup()
        {
            book=ScriptableObject.CreateInstance<CombatBook>();
            SignalDefaults.Populate(book);
        }
        [TearDown] public void Cleanup()=>Object.DestroyImmediate(book);

        Fight CastRift()
        {
            var f=new Fight(book,71,true);
            f.AddHero(0,6,new[]{"rift","volta","guard"});
            f.AddHero(1,6);
            f.A.Sp=2;
            f.Step(new Order(Act.Left));
            Assert.AreEqual(0,f.A.Sp);
            Assert.AreEqual(1,f.A.Stats.Skills);
            Assert.AreEqual(1,f.Pending.Count);
            Assert.AreEqual(1+48,f.Pending[0].At);
            return f;
        }

        [Test] public void GuardStartsAtReleaseAndDeploymentLandsLater()
        {
            var f=CastRift();
            int start=f.Tick;
            Assert.AreEqual(start+36,f.A.Lock);
            while(f.Tick<start+34)f.Step();
            f.Step(new Order(Act.Guard));
            Assert.IsFalse(f.A.Guarding);
            f.Step(new Order(Act.Guard));
            Assert.IsTrue(f.A.Guarding);
            while(f.Tick<start+47)f.Step();
            Assert.AreEqual(0,f.Walls.Count);
            f.Step();
            Assert.AreEqual(2,f.Walls.Count);
            Assert.IsTrue(f.A.Guarding);
            foreach(var w in f.Walls)
            {
                Assert.AreEqual(1,w.Side);
                Assert.AreEqual(start+48+180,w.Until);
                Assert.AreEqual("rift",w.From.Skill.id);
            }
        }

        [Test] public void ChangingRowsAfterReleasePreservesTheOriginalWallMask()
        {
            var f=CastRift();
            int mask=f.Pending[0].Mask;
            while(f.Tick<36)f.Step();
            f.Step(new Order(Act.Step,0,1));
            Assert.IsTrue(f.A.Moving);
            while(f.Tick<49)f.Step();
            Assert.AreEqual(10,f.A.Cell);
            int actual=0;
            foreach(var w in f.Walls)actual|=1<<w.Cell;
            Assert.AreEqual(mask,actual);
        }

        [Test] public void ZeroRestoresLegacyLockWithoutChangingImpact()
        {
            var skill=book.Find("rift");
            skill.releaseTick=0;
            Assert.IsTrue(skill.ValidRelease);
            Assert.AreEqual(66,skill.EndTick);
            var f=CastRift();
            Assert.AreEqual(67,f.A.Lock);
            while(f.Tick<49)f.Step();
            Assert.AreEqual(2,f.Walls.Count);
            f.Step(new Order(Act.Guard));
            Assert.IsFalse(f.A.Guarding);
            while(f.Tick<66)f.Step();
            f.Step(new Order(Act.Guard));
            Assert.IsTrue(f.A.Guarding);
        }

        [Test] public void IncorrectOverridesCannotShortenAttackOrMixedActionLocks()
        {
            foreach(var card in book.skills)
            {
                if(card.id=="rift" || card.id=="drone")continue;
                int old=card.EndTick;
                card.releaseTick=1;
                Assert.IsFalse(card.ValidRelease,card.id);
                Assert.AreEqual(old,card.EndTick,card.id);
            }
            var rift=book.Find("rift");
            rift.beats.Add(new Beat {effect=Effect.Move,kind=AttackKind.Blue,tick=54,aim=Aim.Self,power=1});
            Assert.IsFalse(rift.CanReleaseEarly);
            Assert.AreEqual(72,rift.EndTick);
        }

        [Test] public void CommitDeploymentAndAutoRecoveryBoundIndependentRelease()
        {
            var rift=book.Find("rift");
            rift.commit=37;
            Assert.IsFalse(rift.ValidRelease);
            Assert.AreEqual(66,rift.EndTick);
            rift.releaseTick=37;
            Assert.AreEqual(37,rift.EndTick);
            rift.releaseTick=67;
            Assert.IsFalse(rift.ValidRelease);
            rift.releaseTick=-1;
            Assert.IsFalse(rift.ValidRelease);

            var drone=book.Find("drone");
            Assert.AreEqual(36,drone.EndTick);
            drone.releaseTick=17;
            Assert.IsFalse(drone.ValidRelease);
            Assert.AreEqual(36,drone.EndTick);
            drone.releaseTick=18;
            Assert.IsTrue(drone.ValidRelease);
            Assert.AreEqual(18,drone.EndTick);
            Assert.AreEqual(192,drone.beats[3].tick);
            drone.beats[1].kind=AttackKind.White;
            Assert.IsFalse(drone.ValidRelease);
        }
    }
}
