using Neon.Pulse;
using NUnit.Framework;
using UnityEngine;

namespace Neon.Tests
{
    public sealed class DraftTradeTests
    {
        CombatBook book;
        Journey run;

        [SetUp] public void Setup()
        {
            book=ScriptableObject.CreateInstance<CombatBook>();
            SignalDefaults.Populate(book);
            run=new Journey(book,7);
            var f=run.Launch();
            var pilot=new Pilot(435,2);
            for(int i=0;i<10000 && !f.Ended;i++)run.Play(pilot.Think(f,f.A));
            Assert.AreEqual(Node.Spoils,run.Node);
        }

        [TearDown] public void Cleanup()=>Object.DestroyImmediate(book);

        static void Check(DraftTrade result,string expected="")
        {
            Assert.AreEqual(expected,result.Label);
            Assert.AreEqual(expected.Length>0,result.HasLoss);
        }

        DraftTrade Swap(string oldId,string newId)
        {
            int slot=run.Deck.IndexOf(oldId);
            Assert.GreaterOrEqual(slot,0);
            run.Offers[0]=newId;
            return DraftTrade.Read(run,0,slot);
        }

        [Test] public void StandardDeckDistinguishesBothDirectionsAndWhiteBladesFromBlockableShots()
        {
            Check(Swap("lance","twin"),"失去唯一前进牌");
            Check(Swap("wisp","twin"),"失去唯一后撤牌");
            Check(Swap("guard","twin"),"失去唯一护盾牌");
            Check(Swap("volta","drone"),"失去唯一白刃牌");
            Check(Swap("volta","ember"));
            Check(Swap("arc","rift"));
            run.Deck[0]="rift";
            Check(Swap("rift","ember"),"失去唯一封格牌");
        }

        [Test] public void EquivalentEffectsOnNewOrRemainingCardsSuppressWarnings()
        {
            var incoming=book.Find("twin");
            incoming.beats.Add(new Beat{effect=Effect.Move,power=2});
            Check(Swap("lance","twin"));
            Check(Swap("wisp","twin"),"失去唯一后撤牌");
            incoming.beats.Add(new Beat{effect=Effect.Move,power=-1});
            Check(Swap("wisp","twin"));
            run.Deck.Add("twin");
            Check(Swap("lance","wave"));
            Check(Swap("wisp","wave"));
            run.Deck[3]="rift";
            book.Find("rift").beats[0].power=0; // Terrain can have zero magnitude.
            Check(Swap("rift","wave"),"失去唯一封格牌");
            incoming.beats.Add(book.Find("rift").beats[0]);
            incoming.beats.Add(book.Find("guard").beats[0]);
            Check(Swap("rift","wave"));
            Check(Swap("guard","wave"));
        }

        [Test] public void DamageKindComesFromEveryBeatRatherThanDescriptionOrCardCategory()
        {
            var twin=book.Find("twin");
            twin.title="后撤 · 护盾 · 白刃";
            twin.beats.Add(new Beat{effect=Effect.Move,power=0});
            twin.beats.Add(new Beat{effect=Effect.Mark,kind=AttackKind.White,power=1});
            Check(Swap("wisp","twin"),"失去唯一后撤牌");
            Check(Swap("guard","twin"),"失去唯一护盾牌");
            Check(Swap("volta","twin"),"失去唯一白刃牌");
            twin.beats.Add(book.Find("volta").beats[0]);
            Assert.AreEqual(AttackKind.Red,twin.Category);
            Check(Swap("volta","twin"));
        }

        [Test] public void OnlyWarnForTheLastAffordableCardAcrossTheWholeDeck()
        {
            run.Deck.Clear();
            run.Deck.AddRange(new[]{"arc","lance","rift","wave","tag","ember"});
            Check(Swap("tag","drone"),"失去唯一起手可付牌");
            Check(Swap("tag","guard"));
            book.rules.startPoints=0;
            Check(Swap("tag","drone"));
            book.Find("tag").cost=0;
            Check(Swap("tag","drone"),"失去唯一起手可付牌");
            book.rules.startPoints=2;
            Check(Swap("tag","drone"));
        }

        [Test] public void OneWarningPrioritizesHiddenMovementOverColorAndCost()
        {
            run.Deck.Clear();
            run.Deck.AddRange(new[]{"ember","lance","rift","drone","jolt"});
            book.Find("lance").cost=1;
            Check(Swap("lance","volta"),"失去唯一前进牌");
            book.Find("volta").beats.Add(book.Find("lance").beats[0]);
            Check(Swap("lance","volta"),"失去唯一红弧牌");
            book.Find("volta").cost=2;
            Check(Swap("lance","volta"),"失去唯一红弧牌");
        }

        [Test] public void InvalidOrNonReplacementSelectionsAreSilent()
        {
            Check(default);
            Check(DraftTrade.Read(null,0,0));
            Check(DraftTrade.Read(new Journey(book,9),0,0));
            Check(DraftTrade.Read(run,-1,-1));
            Check(DraftTrade.Read(run,0,-1));
            Check(DraftTrade.Read(run,-1,2));
            Check(DraftTrade.Read(run,run.Offers.Count,2));
            Check(DraftTrade.Read(run,0,run.Deck.Count));
            Check(Swap("lance","unknown"));
            run.Deck[0]="unknown";
            Check(Swap("lance","wave"));
        }

        [Test] public void ReadingAllOptionsRepeatedlyDoesNotConsumeLootOrChangeTheNextOpening()
        {
            Assert.IsTrue(Journey.TryRestore(book,run.ExportSave(),out var baseline));
            for(int repeat=0;repeat<3;repeat++)
                for(int offer=0;offer<run.Offers.Count;offer++)
                    for(int slot=0;slot<run.Deck.Count;slot++)
                        DraftTrade.Read(run,offer,slot);
            CollectionAssert.AreEqual(baseline.Deck,run.Deck);
            CollectionAssert.AreEqual(baseline.Offers,run.Offers);
            Assert.AreEqual(baseline.Life,run.Life);
            Assert.IsTrue(baseline.Take(0,0));
            Assert.IsTrue(run.Take(0,0));
            Check(DraftTrade.Read(run,0,0));
            baseline.Choose(false);
            run.Choose(false);
            CollectionAssert.AreEqual(baseline.ExportSave().ordered,run.ExportSave().ordered);
            Assert.AreEqual(baseline.Launch().Seed,run.Launch().Seed);
        }
    }
}
