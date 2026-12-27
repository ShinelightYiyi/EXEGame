using Neon.Pulse;
using NUnit.Framework;
using UnityEngine;

namespace Neon.Tests
{
    public sealed class SkillFootprintTests
    {
        CombatBook book;
        Fight f;
        [SetUp] public void Setup()
        {
            book=ScriptableObject.CreateInstance<CombatBook>();
            SignalDefaults.Populate(book);
            f=new Fight(book,123,false,true);
            f.AddHero(0,6);
            f.AddEnemy(0,6);
        }
        [TearDown] public void Cleanup()=>Object.DestroyImmediate(book);

        SkillFootprint Read(string id,int phase=0,bool all=false)=>SkillFootprint.Read(f,f.A,book.Find(id),phase,all);
        [Test] public void SecondWaveMovesToTheAdjacentRowAndCombinedDoesNotCycle()
        {
            Assert.AreEqual(0x00f0,Read("ember").Mask);
            Assert.AreEqual(0x000f,Read("ember",1).Mask);
            Assert.AreEqual(0x00f0,Read("ember",2).Mask);
            var both=Read("ember",1,true);
            Assert.AreEqual(0x00ff,both.Mask);
            Assert.IsTrue(both.Combined);
            Assert.AreEqual(2,both.Count);
        }
        [Test] public void TargetSelectionFollowsTheSameResolverAsAnActualCast()
        {
            f.B.Cell=12;
            foreach(var skill in book.skills)
            {
                var foot=Read(skill.id,0,true);
                Assert.True(foot.Valid);
                if(foot.Friendly)continue;
                Assert.AreEqual(12,foot.Focus);
                Assert.AreEqual(0,f.Pending.Count);
                f.Preview(f.A,skill);
                int actual=0;
                foreach(var strike in f.Pending)
                    if(strike.Attack||strike.Beat.effect==Effect.Fracture)actual|=strike.Mask;
                Assert.AreEqual(actual,foot.Mask,skill.id);
                f.Pending.Clear();
            }
        }
        [Test] public void MarkDoesNotDuplicateDamageAndSummonUsesItsShots()
        {
            Assert.AreEqual(1,Read("tag").Count);
            Assert.AreEqual(1,Read("lance").Count);
            Assert.AreEqual(3,Read("drone").Count);
            Assert.AreEqual(AttackKind.Basic,Read("drone").Event.kind);
        }
        [Test] public void SupportPreviewDoesNotPayTheWallOrChangeBattleState()
        {
            var barrier=new Obstacle{Owner=f.B,From=new Cast{Skill=book.Find("rift"),Paid=2},Side=0,Cell=5,Until=44};
            Assert.AreEqual(1<<5,Read("wisp").Mask);
            f.Walls.Add(barrier);
            int n=f.Events.Count;
            for(int i=0;i<45;i++)
            {
                Assert.AreEqual(1<<6,Read("wisp").Mask);
                Assert.IsTrue(Read("guard").Friendly);
            }
            Assert.IsFalse(barrier.From.Charged);
            Assert.AreEqual(0,f.B.Fuel);
            Assert.AreEqual(0,f.Tick);
            Assert.AreEqual(123,f.Seed);
            Assert.AreEqual(6,f.A.Cell);
            Assert.AreEqual(n,f.Events.Count);
        }
    }
}
