using NUnit.Framework;
using UnityEngine;
using Neon.Pulse;

namespace Neon.Tests
{
    public sealed class UpgradeTempoTests
    {
        static Skill Rain(int haste=30)
        {
            return new Skill
            {
                id="rain",cost=3,after=18,charge=ChargeRule.Hit,upgradeHaste=haste,
                beats=new()
                {
                    new Beat{kind=AttackKind.White,tick=66,aim=Aim.TargetRow,power=12,cue=Cue.Ember},
                    new Beat{kind=AttackKind.White,tick=102,aim=Aim.OtherRow,power=12,group=2,cue=Cue.Ember}
                }
            };
        }

        [Test] public void HasteRoundsUpToSixAndKeepsIndependentBeatObjects()
        {
            var source=Rain();
            var copy=UpgradeTempo.Apply(source);
            Assert.AreNotSame(source,copy);
            Assert.AreNotSame(source.beats,copy.beats);
            Assert.AreNotSame(source.beats[0],copy.beats[0]);
            Assert.AreNotSame(source.beats[1],copy.beats[1]);
            Assert.AreEqual(48,copy.beats[0].tick);
            Assert.AreEqual(72,copy.beats[1].tick);
            Assert.AreEqual(90,copy.EndTick);
            Assert.AreEqual(18,copy.after);
            Assert.AreEqual(2,copy.beats[1].group);
            Assert.AreEqual(Aim.OtherRow,copy.beats[1].aim);
            Assert.AreEqual(12,copy.beats[1].power);
            Assert.AreEqual(3,copy.cost);
            Assert.AreEqual(ChargeRule.Hit,copy.charge);
            Assert.AreSame(copy,UpgradeTempo.Apply(copy));
            copy.beats[0].power=1;
            copy.beats.Clear();
            Assert.AreEqual(12,source.beats[0].power);
            Assert.AreEqual(66,source.beats[0].tick);
            Assert.AreEqual(102,source.beats[1].tick);
            Assert.AreEqual(120,source.EndTick);
            Assert.AreEqual(30,source.upgradeHaste);
        }

        [Test] public void NullInvalidAndRoundedAwayRequestsLeaveTheOriginalUntouched()
        {
            Assert.IsNull(UpgradeTempo.Apply(null));
            foreach(int haste in new[]{int.MinValue,-1,0,1,41,int.MaxValue})
            {
                var card=Rain(haste);
                Assert.AreSame(card,UpgradeTempo.Apply(card));
            }
            var partial=Rain(1);
            partial.beats[0].tick=65;
            Assert.AreSame(partial,UpgradeTempo.Apply(partial));
            var broken=Rain();
            broken.beats[1]=null;
            Assert.AreSame(broken,UpgradeTempo.Apply(broken));
            broken.beats.Clear();
            Assert.AreSame(broken,UpgradeTempo.Apply(broken));
            broken.beats=null;
            Assert.AreSame(broken,UpgradeTempo.Apply(broken));
        }

        [Test] public void WhiteLeadAndCommitAreInclusiveAndAnyConflictCancelsTheWholeChange()
        {
            var card=Rain(40);
            card.beats[0].tick=60;
            card.commit=36;
            var copy=UpgradeTempo.Apply(card);
            Assert.AreEqual(36,copy.beats[0].tick);
            Assert.AreEqual(66,copy.beats[1].tick);
            Assert.AreEqual(36,copy.commit);
            card.commit=37;
            Assert.AreSame(card,UpgradeTempo.Apply(card));
            card.commit=0;
            card.beats[0].tick=48;
            Assert.AreSame(card,UpgradeTempo.Apply(card));
            Assert.AreEqual(102,card.beats[1].tick);
            card.beats[0].tick=60;
            card.beats[1].tick=int.MaxValue;
            Assert.AreSame(card,UpgradeTempo.Apply(card));
        }

        [Test] public void StaggeredTellsSpecialEffectsAndMergedShapesStayAuthored()
        {
            void Unchanged(System.Action<Skill> edit)
            {
                var card=Rain();
                edit(card);
                Assert.AreSame(card,UpgradeTempo.Apply(card));
                Assert.AreEqual(66,card.beats[0].tick);
            }
            Unchanged(s=>s.releaseTick=40);
            Unchanged(s=>s.after=-1);
            Unchanged(s=>s.beats[1].warn=s.beats[1].lockAt=18);
            Unchanged(s=>s.beats[1].lockAt=6);
            Unchanged(s=>s.beats[1].effect=Effect.Mark);
            Unchanged(s=>s.beats[1].kind=AttackKind.Red);
            Unchanged(s=>s.beats[1].aim=Aim.All);
            Unchanged(s=>s.beats[1].tick=60);
            Unchanged(s=>s.beats[1].tick=66);
            Unchanged(s=>s.beats[1].tick=68);
            var adjacent=Rain();
            adjacent.beats[1].tick=72;
            Assert.AreEqual(54,UpgradeTempo.Apply(adjacent).beats[1].tick);
        }

        [Test] public void UpgradedCastSurvivesReversalDiscardRetryAndReplayWithoutTouchingDuels()
        {
            var book=ScriptableObject.CreateInstance<CombatBook>();
            try
            {
                SignalDefaults.Populate(book);
                var original=book.Find("ember");
                original.upgradeHaste=30;
                book.deck[0]="ember";
                book.rules.startPoints=3;
                var run=new Journey(book,48);
                run.Enhanced.Add("ember");
                run.Reverse();
                var hero=run.Launch().A;
                var upgraded=hero.Hand[1];
                Assert.AreEqual(90,upgraded.EndTick);
                run.Play(new Order(Act.Right));
                Assert.AreSame(upgraded,hero.Bin[0]);
                void VerifyCast(Fight f)
                {
                    Assert.AreEqual(0,f.A.Sp);
                    Assert.AreEqual(91,f.A.Lock);
                    Assert.AreEqual(49,f.Pending[0].At);
                    Assert.AreEqual(73,f.Pending[1].At);
                    Assert.IsTrue(f.Pending[0].Cast.Upgraded);
                }
                VerifyCast(run.Fight);
                VerifyCast(run.Rebuild(1));
                Assert.AreEqual(90,run.Retry().A.Hand[1].EndTick);
                Assert.AreEqual(120,new Journey(book,48).Launch().A.Hand[0].EndTick);
                Assert.AreEqual(120,new Fight(book,48,true).AddHero(0,6).Hand[0].EndTick);
                Assert.AreEqual(66,original.beats[0].tick);
                Assert.AreEqual(102,original.beats[1].tick);

                book.deck[0]="volta";
                book.deck[2]="ember";
                var later=new Journey(book,48);
                later.Enhanced.Add("ember");
                var stack=later.Launch().A.Stack;
                var waiting=stack[0];
                Assert.AreEqual(90,waiting.EndTick);
                later.Play(new Order(Act.SwapLeft));
                for(int n=0;n<book.rules.swapTicks;n++)later.Play(default);
                Assert.AreSame(waiting,later.Fight.A.Hand[0]);
            }
            finally { Object.DestroyImmediate(book); }
        }
    }
}
