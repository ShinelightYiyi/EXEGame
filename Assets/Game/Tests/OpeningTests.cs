using System.Linq;
using Neon.Editor;
using Neon.Pulse;
using NUnit.Framework;
using UnityEngine;

namespace Neon.Tests
{
    public sealed class OpeningTests
    {
        CombatBook book;
        [SetUp] public void SetUp()
        {
            book=ScriptableObject.CreateInstance<CombatBook>();
            SignalDefaults.Populate(book);
        }
        [TearDown] public void TearDown()=>Object.DestroyImmediate(book);

        [TestCase(5)]
        [TestCase(7)]
        [TestCase(9)]
        public void EditingAdventureDoesNotChangeOpponentOrSharedSlots(int count)
        {
            while(book.deck.Count<count)book.deck.Add(book.skills.First(s=>!book.deck.Contains(s.id)).id);
            book.deck.RemoveRange(count,book.deck.Count-count);
            var state=new ScreenData{Book=book};
            state.ResetDeck();
            Assert.AreEqual(count,new Journey(book,1).Deck.Count);
            Assert.AreEqual(6,state.Main.Count);
            Assert.AreEqual(2,state.Spare.Count);
            CollectionAssert.IsEmpty(SignalDeck.Check(book,state.Main,state.Spare));
            CollectionAssert.IsEmpty(DesignerChecks.Validate(book));
            state.Main[0]="twin";
            Assert.AreEqual("volta",book.openings.standard[0]);
        }

        [Test] public void RenameUpdatesEveryPresetAndTeachingRule()
        {
            var s=book.Find("arc");
            Assert.True(DesignerChecks.Rename(book,s,"custom_slash"));
            Assert.AreSame(s,book.openings.Counter(book));
            Assert.AreEqual(s.id,book.openings.counter);
            Assert.Contains(s.id,book.deck);Assert.Contains(s.id,book.openings.standard);
            Assert.Contains(s.id,new Journey(book,71,1).Deck);
            Assert.False(DesignerChecks.Rename(book,s,"guard"));
            CollectionAssert.IsEmpty(DesignerChecks.Validate(book));
            Assert.True(DesignerChecks.Rename(book,book.Find("rift"),"floor"));
            Assert.Contains("floor",new Journey(book,71,2).Deck);
        }

        [Test] public void RuntimeNeverMutatesTemplateLists()
        {
            var settings=book.openings;
            settings.tempo[0]="guard";settings.tempo[5]="wisp";
            var j=new Journey(book,2,1);
            Assert.AreEqual("guard",j.Opening(0).id);
            j.Deck.RemoveAt(0);
            Assert.AreEqual(6,settings.tempo.Count);
            settings.tempo[0]="absent";
            Assert.True(DesignerChecks.Validate(book).Any(e=>e.Contains("absent")));
        }

        [Test] public void CustomInitialPointsDriveCardSelection()
        {
            book.rules.startPoints=0;book.Find("tag").cost=0;
            Assert.AreNotEqual("arc",book.openings.Counter(book)?.id);
            Assert.True(DesignerChecks.Validate(book).Any(x=>x.Contains("反击教学")));
            book.openings.counter="tag";
            for(int seed=0;seed<100;seed++)
            {
                var f=new Fight(book,seed);
                var hero=f.AddHero(0,6,book.deck,true);
                Assert.True(hero.Hand.Any(s=>s.cost==0));
            }
        }

        [Test] public void ShippedPresetsAndDesignerAgree()
        {
            var saved=Resources.Load<CombatBook>("Neon/SignalBook");
            CollectionAssert.IsEmpty(DesignerChecks.Validate(saved));
            CollectionAssert.AreEqual(saved.openings.standard,book.openings.standard);
            for(int i=0;i<3;i++)
            {
                CollectionAssert.AreEqual(saved.openings.Adventure(saved,i),book.openings.Adventure(book,i));
                Assert.AreEqual(saved.openings.names[i],book.openings.names[i]);
                Assert.AreEqual(saved.openings.tips[i],book.openings.tips[i]);
            }
        }
    }
}
