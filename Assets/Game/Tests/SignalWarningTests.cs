using Neon.Editor;
using Neon.Pulse;
using NUnit.Framework;
using UnityEngine;

namespace Neon.Tests
{
    public sealed class SignalWarningTests
    {
        CombatBook book;

        [SetUp] public void SetUp()
        {
            book=ScriptableObject.CreateInstance<CombatBook>();
            SignalDefaults.Populate(book);
        }

        [TearDown] public void TearDown()=>Object.DestroyImmediate(book);

        static Beat White(Aim aim,int tick=54,int mask=0)=>new Beat
        {
            kind=AttackKind.White,aim=aim,tick=tick,mask=mask,group=2,
            effect=Effect.Damage,power=10,cue=Cue.Thunder
        };

        static void WarnBefore(Beat hit,int ticks)=>hit.warn=hit.lockAt=hit.tick-ticks;
        bool Rejected(string name,string reason)=>DesignerChecks.Validate(book)
            .Exists(e=>e.Contains(name) && e.Contains(reason));

        [Test] public void StockDuelAndAdventureNeedNoOverrides()
        {
            CollectionAssert.IsEmpty(DesignerChecks.Validate(book));
        }

        [Test] public void MixedWhiteMaskAndDynamicRowsAreCheckedOnTheActualDuelBoard()
        {
            var card=book.Find("volta");
            card.beats[0].aim=Aim.PairRows;
            card.beats.Add(White(Aim.Mask,54,0x0f0f));
            var duel=new Fight(book,duel:true);
            duel.AddHero(0,5);
            duel.AddHero(1,5);
            duel.Step(new Order(Act.Left));
            Assert.AreEqual(2,duel.Pending.Count);
            Assert.AreEqual(0xffff,duel.Pending[0].Mask|duel.Pending[1].Mask);
            Assert.IsTrue(Rejected(card.title,"第 54 刻"));
            // A single surviving cell, a different impact tick, or a blockable
            // overlap all cease to be full-board simultaneous white damage.
            card.beats[1].mask=0x0f0e;
            CollectionAssert.IsEmpty(DesignerChecks.Validate(book));
            card.beats[1].mask=0x0f0f;
            card.beats[1].tick=55;
            CollectionAssert.IsEmpty(DesignerChecks.Validate(book));
            card.beats[1].tick=54;
            card.beats[1].kind=AttackKind.Red;
            CollectionAssert.IsEmpty(DesignerChecks.Validate(book));
        }

        [Test] public void DynamicMasksShareOneTargetAndOriginPerSample()
        {
            var special=book.enemies[0].special;
            special.beats[0].aim=Aim.PairRows;
            special.beats.Add(White(Aim.PairRows,special.beats[0].tick));
            // The two pairs cannot choose separate targets in this 1v1 scenario.
            CollectionAssert.IsEmpty(DesignerChecks.Validate(book));
            special.beats[1].aim=Aim.AdjacentRows;
            Assert.IsTrue(Rejected(book.enemies[0].title,"覆盖整个场地"));
        }

        [Test] public void StaticMasksAndWhiteLockBoundaryArePreserved()
        {
            var card=book.Find("volta");
            var hit=card.beats[0];
            WarnBefore(hit,36);
            hit.aim=Aim.Mask;hit.mask=0xff;
            CollectionAssert.IsEmpty(DesignerChecks.Validate(book));
            WarnBefore(hit,35);
            Assert.IsTrue(Rejected(card.title,"36 刻"));
            WarnBefore(hit,36);
            card.beats.Add(White(Aim.Mask,54,0xff00));
            Assert.IsTrue(Rejected(card.title,"覆盖整个场地"));
            card.beats.RemoveAt(1);
            hit.aim=Aim.All;
            Assert.IsTrue(Rejected(card.title,"覆盖整个场地"));
        }

        [Test] public void RedWarningsFollowTheConfiguredWindowAndExcludeAttachedMarks()
        {
            var tag=book.Find("tag");
            foreach(var beat in tag.beats)WarnBefore(beat,0);
            var errors=DesignerChecks.Validate(book);
            Assert.AreEqual(1,errors.Count);
            StringAssert.Contains(tag.title,errors[0]);
            StringAssert.Contains("完美格挡窗口",errors[0]);
            WarnBefore(tag.beats[0],book.rules.perfectTicks);
            CollectionAssert.IsEmpty(DesignerChecks.Validate(book));
            book.rules.perfectTicks++;
            Assert.IsTrue(Rejected(tag.title,"13 刻"));
            WarnBefore(tag.beats[0],book.rules.perfectTicks);
            CollectionAssert.IsEmpty(DesignerChecks.Validate(book));
        }

        [Test] public void BasicWarningAppliesToIndependentShotsAndEnemyAttacks()
        {
            var drone=book.Find("drone");
            var foe=book.enemies[0];
            var r=book.rules;
            r.perfectTicks=7;
            WarnBefore(drone.beats[2],6);
            WarnBefore(foe.normal.beats[0],6);
            Assert.IsTrue(Rejected(drone.title,"7 刻"));
            Assert.IsTrue(Rejected(foe.title,"7 刻"));
            WarnBefore(drone.beats[2],7);
            WarnBefore(foe.normal.beats[0],7);
            CollectionAssert.IsEmpty(DesignerChecks.Validate(book));
        }

        [Test] public void PlayerNormalsProvideTheSameMinimumWarning()
        {
            var r=book.rules;
            r.perfectTicks=9;
            r.shotTicks=8;
            Assert.IsTrue(Rejected("普攻","9 刻"));
            r.shotTicks=9;
            r.bladeTicks[2]=8;
            Assert.IsTrue(Rejected("普攻","9 刻"));
            r.bladeTicks[2]=9;
            CollectionAssert.IsEmpty(DesignerChecks.Validate(book));
        }
    }
}
