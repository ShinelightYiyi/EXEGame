using Neon.Pulse;
using NUnit.Framework;
using UnityEngine;

namespace Neon.Tests
{
    public sealed class SkillSafetyTests
    {
        CombatBook book;
        [SetUp] public void Setup()
        {
            book=ScriptableObject.CreateInstance<CombatBook>();
            SignalDefaults.Populate(book);
        }
        [TearDown] public void Cleanup()=>Object.DestroyImmediate(book);

        static void Advance(Fight f,int until)
        {
            while(f.Tick<until && !f.Ended)f.Step();
            Assert.AreEqual(until,f.Tick);
        }

        Fight Duel(string id,int cell=6)
        {
            var f=new Fight(book,9,true);
            f.AddHero(0,cell,new[]{id,"tag","arc"});
            f.AddHero(1,6);
            return f;
        }

        Fight Stranded()
        {
            var e=book.enemies[0];
            e.stepEvery=0;e.skillCost=1;
            var hit=e.special.beats[0];
            // Cell 12 is four steps from cell 6. A 36-tick warning permits only three.
            hit.aim=Aim.Mask;hit.mask=0xefff;hit.tick=36;
            var f=new Fight(book);
            f.AddHero(0,6);
            f.AddEnemy(0,6).Sp=1;
            return f;
        }

        [Test] public void ImpossibleSpecialRetriesThenUsesNormalUntilPlayerCanEscape()
        {
            var f=Stranded();
            var enemy=f.B;
            int first=enemy.AiAt;
            Advance(f,first);
            Assert.AreEqual(first+18,enemy.AiAt);
            Assert.IsEmpty(f.Pending);
            Advance(f,first+18);
            Assert.IsEmpty(f.Pending);
            Advance(f,first+36);
            Assert.AreSame(enemy.Enemy.normal,f.Pending[0].Cast.Skill);
            Assert.AreEqual(1,enemy.Sp);
            Assert.AreEqual(0,enemy.Specials);
            f.Step(new Order(Act.Step,0,1));
            Advance(f,enemy.AiAt);
            Assert.AreEqual(10,f.A.Cell);
            Assert.AreSame(enemy.Enemy.special,f.Pending[0].Cast.Skill);
            Assert.AreEqual(1,enemy.Specials);
            Assert.AreEqual(0,enemy.Sp);
        }

        [Test] public void FallbackWaitsForAnExitAndCannotInheritAnUnavoidableHighPowerHit()
        {
            var f=Stranded();
            var e=f.B.Enemy;
            e.footwork=EnemyFootwork.Fixed;
            e.ultEvery=1;e.ultimate=e.special;
            f.B.Stacks=1;
            var hit=e.normal.beats[0];
            hit.aim=Aim.All;hit.tick=6;hit.power=400;
            int first=f.B.AiAt;
            foreach(int cell in new[]{2,5,7,10})
                f.Walls.Add(new Obstacle{Side=0,Cell=cell,Until=first+48});
            Advance(f,first+36);
            Assert.IsEmpty(f.Pending);
            Advance(f,first+54);
            Assert.AreEqual(1,f.Pending.Count);
            var fallback=f.Pending[0];
            Assert.AreEqual(AttackKind.Basic,fallback.Kind);
            Assert.AreEqual(Board.Row(f.A.Cell),fallback.Mask);
            Assert.AreEqual(Act.Left,fallback.Cast.Action);
            Assert.AreEqual(1,f.B.Stacks);
            Assert.AreEqual(1,f.B.Sp);
            Assert.GreaterOrEqual(fallback.At-fallback.Warn,84);
            Assert.LessOrEqual(fallback.Beat.power,6);
            Assert.AreEqual(400,hit.power);
            Assert.AreEqual(Aim.All,hit.aim);
            Advance(f,fallback.At-1);
            f.Step(new Order(Act.Guard));
            Assert.AreEqual(1,f.A.Stats.Perfect);
            Assert.AreEqual(f.A.Max,f.A.Hp);
        }

        [Test] public void DesignerRejectsInvalidSupportDeploymentAndCustomMasksBeforeSave()
        {
            Assert.IsEmpty(Neon.Editor.DesignerChecks.Validate(book));
            book.Find("guard").beats[0].power=-15;
            book.Find("drone").beats[1].warn=0;
            var tag=book.Find("tag");
            tag.beats[0].aim=tag.beats[1].aim=Aim.Mask;
            tag.beats[0].mask=1<<6;tag.beats[1].mask=1<<7;
            var errors=Neon.Editor.DesignerChecks.Validate(book);
            Assert.IsTrue(errors.Exists(e=>e.Contains(book.Find("guard").title)));
            Assert.IsTrue(errors.Exists(e=>e.Contains(book.Find("drone").title)));
            Assert.IsTrue(errors.Exists(e=>e.Contains(tag.title)));
        }

        [Test] public void AutomaticAndManualRecoveryRequireAValidDeployment()
        {
            var s=book.Find("drone");
            Assert.IsTrue(s.ValidDeployment);
            Assert.AreEqual(36,s.EndTick);
            s.beats[1].warn=0;
            Assert.IsFalse(s.ValidDeployment);
            Assert.IsFalse(s.ValidRelease);
            Assert.AreEqual(210,s.EndTick);
            s.releaseTick=18;
            Assert.IsFalse(s.ValidRelease);
            Assert.AreEqual(210,s.EndTick);
            var f=Duel("drone");
            f.A.Sp=2;
            f.Step(new Order(Act.Left));
            Assert.AreEqual(211,f.A.Lock);
            Assert.AreEqual(193,f.Pending[3].At);
            s.releaseTick=0;s.beats[1].warn=39;
            s.beats.Insert(0,new Beat{kind=AttackKind.Red,tick=5,aim=Aim.Row});
            Assert.IsFalse(s.ValidDeployment);
            Assert.AreEqual(210,s.EndTick);
        }

        [Test] public void InvalidSupportCannotAmplifyIncomingDamageOrUseAnUpgradeToChangeSign()
        {
            var beat=book.Find("guard").beats[0];
            foreach(var effect in new[]{Effect.Shield,Effect.Heal,Effect.BoostShot})
                foreach(int amount in new[]{-15,0})
                {
                    beat.effect=effect;beat.power=amount;
                    Assert.IsFalse(beat.ValidSignalPower);
                    var f=Duel("guard");
                    f.A.Upgrades.Add("guard");
                    f.A.Hp-=20;
                    f.Step(new Order(Act.Left),new Order(Act.Shot));
                    Advance(f,34);
                    Assert.AreEqual(0,f.A.Shield);
                    Assert.AreEqual(0,f.A.ShotBonus);
                    Assert.AreEqual(book.rules.shotDamage,f.A.Stats.Lost);
                    Assert.AreEqual(f.A.Max-20-book.rules.shotDamage,f.A.Hp);
                }
        }

        [Test] public void SecondaryEffectsOnlyFollowDamageFromTheMatchingMask()
        {
            var s=book.Find("tag");
            var hit=s.beats[0];var mark=s.beats[1];
            hit.aim=mark.aim=Aim.Mask;
            hit.mask=1<<6;mark.mask=1<<7;
            Assert.IsFalse(mark.MatchesDamage(hit));
            s.beats.Insert(1,new Beat{kind=hit.kind,group=hit.group,tick=hit.tick,aim=Aim.Mask,mask=mark.mask});
            Assert.IsTrue(mark.MatchesDamage(s.beats[1]));
            var f=Duel("tag");
            f.Step(new Order(Act.Left));Advance(f,37);
            Assert.AreEqual(hit.power,f.B.Stats.Lost);
            Assert.AreEqual(0,f.B.Mark);
            mark.mask=hit.mask;
            f=Duel("tag");
            f.Step(new Order(Act.Left));Advance(f,37);
            Assert.AreEqual(mark.power,f.B.Mark);
        }

        [Test] public void TwoCellRetreatChecksBoundsAndEveryInterveningCellBeforePayment()
        {
            var move=book.Find("wisp").beats[0];
            move.power=-2;
            Assert.IsTrue(move.ValidSignalPower);
            var f=Duel("wisp",5);
            f.Step(new Order(Act.Left));
            Assert.AreEqual(1,f.A.Sp);
            Assert.AreEqual("wisp",f.A.Hand[0].id);
            Assert.IsEmpty(f.Pending);
            Assert.IsTrue(f.Events.Exists(e=>e.Kind==PulseEvent.Invalid && e.Value==-3));

            f=Duel("wisp");
            f.Walls.Add(new Obstacle{Owner=f.B,From=new Cast{Paid=2,Skill=book.Find("rift")},
                Side=0,Cell=5,Until=60});
            f.Step(new Order(Act.Left));
            Assert.AreEqual(1,f.A.Sp);
            Assert.AreEqual(2,f.B.Fuel);
            Assert.IsEmpty(f.Pending);

            f=Duel("wisp");
            f.Step(new Order(Act.Left));Advance(f,13);
            Assert.AreEqual(4,f.A.Cell);
            Assert.AreEqual(0,f.A.Sp);
            Assert.AreEqual(5,f.A.ShotBonus);
        }

        [Test] public void ACommittedRetreatCanBeCutOffButKeepsItsShotBoost()
        {
            var f=new Fight(book,1,true);
            f.AddHero(0,5,new[]{"rift","guard","arc","volta","tag","wisp"});
            f.AddHero(1,5,new[]{"wisp","guard","arc","volta","tag","rift"});
            f.Step(default,new Order(Act.Shot));
            f.Step(default,new Order(Act.Step,0,-1));
            Advance(f,29);
            f.Step(new Order(Act.Guard));
            Advance(f,38);
            f.Step(new Order(Act.Left));
            Advance(f,74);
            f.Step(default,new Order(Act.Left));
            Assert.AreEqual(0,f.B.Sp);
            Advance(f,87);
            Assert.AreEqual(1,f.B.Cell);
            Assert.AreEqual(5,f.B.ShotBonus);
            Assert.AreEqual(2,f.A.Fuel);
            Assert.AreEqual(1,f.B.Stats.Paid);
        }

        [Test] public void OneHitThresholdPaysBothLinkPointsAndDiscardsOnlyOverflow()
        {
            book.rules.hitsPerPoint=1;
            foreach(int initial in new[]{1,3})
            {
                var f=Duel("volta");
                f.A.Sp=initial;
                f.Step(new Order(Act.Shot));Advance(f,42);
                f.Step(new Order(Act.Blade));Advance(f,73);
                Assert.AreEqual(2,f.A.Stats.Hits);
                Assert.AreEqual(1,f.A.Stats.Links);
                Assert.AreEqual(initial==1?3:2,f.A.Stats.Earned);
                Assert.AreEqual(initial==1?4:5,f.A.Sp);
                Assert.AreEqual(0,f.A.Meter);
            }
        }
    }
}
