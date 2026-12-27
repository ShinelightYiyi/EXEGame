using Neon.Editor;
using Neon.Pulse;
using NUnit.Framework;
using UnityEngine;

namespace Neon.Tests
{
    public sealed class OpeningSafetyTests
    {
        CombatBook book;
        const int Cell=OpeningSets.CounterCell;

        [SetUp] public void SetUp()
        {
            book=ScriptableObject.CreateInstance<CombatBook>();
            SignalDefaults.Populate(book);
        }

        [TearDown] public void TearDown()=>Object.DestroyImmediate(book);

        [Test] public void DeletionListsEveryOpeningAndTeachingReference()
        {
            string Uses(string id)=>DesignerChecks.OpeningReferences(book,id);
            Assert.AreEqual("远征 03",Uses("rift"));
            Assert.AreEqual("标准赛备牌",Uses("jolt"));
            var arc=Uses("arc");
            StringAssert.Contains("远征 01",arc);
            StringAssert.Contains("远征 02",arc);
            StringAssert.Contains("标准赛主牌",arc);
            StringAssert.Contains("反击教学",arc);
            Assert.AreEqual("",Uses("drone"));
            book.openings.counter="drone";
            Assert.AreEqual("反击教学",Uses("drone"));
            Assert.True(DesignerChecks.Rename(book,book.Find("drone"),"sentinel"));
            Assert.AreEqual("",Uses("drone"));
            Assert.AreEqual("反击教学",Uses("sentinel"));
        }

        [Test] public void RejectDuplicatesWithinEachExpeditionButAllowSharedCardsAcrossModes()
        {
            var standard=book.openings.standard.ToArray();
            for(int i=0;i<3;i++)
            {
                var cards=book.openings.Adventure(book,i);
                string old=cards[1];
                cards[1]=cards[0];
                Assert.True(DesignerChecks.Validate(book).Exists(e=>e.Contains("远征 0"+(i+1))&&e.Contains("重复")));
                CollectionAssert.AreEqual(standard,book.openings.standard);
                CollectionAssert.IsEmpty(SignalDeck.Check(book,book.openings.standard,book.reserve));
                cards[1]=old;
                CollectionAssert.IsEmpty(DesignerChecks.Validate(book));
            }
        }

        [Test] public void CounterShapeMatchesTheTrainingBoardAtTheStartingCell()
        {
            var f=new Fight(book,practice:true);
            f.AddHero(0,Cell);
            f.AddEnemy(1,Cell);
            var skill=SignalDefaults.NewCard();
            var hit=skill.beats[0];
            hit.mask=1<<Cell;
            foreach(Aim aim in System.Enum.GetValues(typeof(Aim)))
            {
                hit.aim=aim;
                bool expected=aim!=Aim.Self && Board.Has(f.PreviewArea(f.A,hit),Cell);
                Assert.AreEqual(expected,OpeningSets.CanCounter(book,skill),aim.ToString());
            }
        }

        [Test] public void UnreachableCounterReportsAnErrorAndFallsBackWithoutChangingThePreset()
        {
            var arc=book.Find("arc");
            foreach(var beat in arc.beats){beat.aim=Aim.Mask;beat.mask=1;}
            Assert.IsTrue(DesignerChecks.Validate(book).Exists(e=>e.Contains("反击教学")));
            Assert.AreSame(book.Find("tag"),book.openings.Counter(book));
            Assert.AreEqual("arc",book.openings.counter);
            arc.beats[1].mask=1<<Cell;
            Assert.AreSame(arc,book.openings.Counter(book));
            CollectionAssert.IsEmpty(DesignerChecks.Validate(book));
        }

        [Test] public void RetreatMustBeLegalBeforeAValidFollowUpCanHit()
        {
            var lance=book.Find("lance");
            lance.beats[0].power=-3;
            Assert.IsFalse(OpeningSets.CanCounter(book,lance));
            lance.beats[0].power=-2;
            Assert.IsTrue(OpeningSets.CanCounter(book,lance));
            book.rules.startPoints=0;
            Assert.IsFalse(OpeningSets.CanCounter(book,lance));
        }

        [Test] public void CounterDeadlineIncludesRecoveryAndAdmitsTheLastPossibleDamageTick()
        {
            var arc=book.Find("arc");
            arc.beats.RemoveAt(1);
            var beat=arc.beats[0];
            beat.tick=OpeningSets.CounterWindowTicks-book.rules.perfectRecovery;
            Assert.IsTrue(OpeningSets.CanCounter(book,arc));
            var f=new Fight(book,practice:true);
            f.AddHero(0,Cell,new[]{arc.id,"guard"});
            f.AddEnemy(1,Cell);
            f.Preview(f.B,f.B.Enemy.special);
            int hit=f.Pending[0].At;
            while(f.Tick<hit-1)f.Step();
            f.Step(new Order(Act.Guard));
            Assert.AreEqual(1,f.A.Stats.Perfect);
            while(f.Tick<f.A.CastReady-1)f.Step();
            f.Step(new Order(Act.Left));
            while(f.Tick<hit+OpeningSets.CounterWindowTicks)f.Step();
            Assert.IsTrue(f.Events.Exists(e=>e.Kind==PulseEvent.Damage && e.Source==f.B.Id));
            beat.tick++;
            Assert.IsFalse(OpeningSets.CanCounter(book,arc));
            Assert.IsTrue(DesignerChecks.Validate(book).Exists(e=>e.Contains("反击教学")));
        }
    }
}
