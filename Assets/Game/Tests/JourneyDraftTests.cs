using System.Linq;
using Neon.Pulse;
using NUnit.Framework;
using UnityEngine;

namespace Neon.Tests
{
    public sealed class JourneyDraftTests
    {
        CombatBook book;
        [SetUp] public void Setup()
        {
            book=ScriptableObject.CreateInstance<CombatBook>();
            SignalDefaults.Populate(book);
        }
        [TearDown] public void Cleanup()=>Object.DestroyImmediate(book);

        static void Play(Journey run)
        {
            var pilot=new Pilot(435+run.Sector,2);
            var f=run.Launch();
            for(int i=0;i<10000 && !f.Ended;i++)run.Play(pilot.Think(f,f.A));
            Assert.IsTrue(f.Ended);
        }

        Journey ThirdReward(int seed)
        {
            var run=new Journey(book,seed,2);
            for(int i=0;i<3;i++)
            {
                Play(run);
                Assert.AreEqual(Node.Spoils,run.Node);
                if(i==2)break;
                Assert.IsTrue(run.Take(-1));
                if(i==1)
                {
                    run.Repair();
                    Assert.IsTrue(run.Upgrade(0));
                    run.Leave();
                }
                run.Choose(true);
            }
            return run;
        }

        [Test] public void EachEarlySwapAndAddMatchesItsPreviewWithoutUsingTheReward()
        {
            var run=ThirdReward(20);
            var snapshot=run.ExportSave();
            var original=JsonUtility.ToJson(snapshot);
            Assert.AreEqual(6,run.Deck.Count);
            Assert.AreEqual(5,run.RewardHealing(false));
            Assert.AreEqual(8,run.RewardHealing(true));
            for(int i=0;i<run.Offers.Count;i++)
                for(int slot=-1;slot<run.Deck.Count;slot++)
                {
                    Assert.IsTrue(run.PreviewDraft(i,slot,out var profile));
                    Assert.AreEqual(slot==0,profile.LosesUpgrade);
                    Assert.IsTrue(Journey.TryRestore(book,snapshot,out var branch));
                    Assert.IsTrue(branch.Take(i,slot));
                    Assert.AreEqual(40,branch.Life);
                    Assert.AreEqual(slot<0?7:6,branch.Deck.Count);
                    Assert.AreEqual(run.Offers[i],branch.Deck[slot<0?6:slot]);
                    Assert.AreEqual(slot!=0,branch.Enhanced.Contains(run.Deck[0]));
                    Assert.AreEqual(profile.Count,branch.Deck.Count);
                    var cards=branch.Deck.Select(book.Find).ToArray();
                    Assert.AreEqual(profile.Cost,cards.Sum(c=>c.cost));
                    Assert.AreEqual(profile.Red,cards.Count(c=>c.Category==AttackKind.Red));
                    Assert.AreEqual(profile.White,cards.Count(c=>c.Category==AttackKind.White));
                    Assert.AreEqual(profile.Affordable,cards.Count(c=>c.cost<=book.rules.startPoints));
                    Assert.AreEqual(profile.HasFracture,cards.Any(c=>c.beats.Any(b=>b.effect==Effect.Fracture)));
                    Assert.IsTrue(Journey.TryRestore(book,branch.ExportSave(),out var resumed));
                    Assert.AreEqual(Node.Route,resumed.Node);
                    Assert.IsFalse(resumed.Take(i));
                }
            Assert.AreEqual(original,JsonUtility.ToJson(run.ExportSave()));
        }

        [Test] public void SkippingShowsOnlyTheLifeThatFitsAndBadIndicesDoNotConsumeLoot()
        {
            var run=new Journey(book,7);
            Play(run);
            Assert.AreEqual(118,run.Life);
            Assert.AreEqual(2,run.RewardHealing(true));
            Assert.AreEqual(0,run.RewardHealing(false));
            foreach(var pair in new[]{(-2,-1),(-1,0),(0,-2),(0,6),(3,0)})
            {
                Assert.IsFalse(run.PreviewDraft(pair.Item1,pair.Item2,out _));
                Assert.IsFalse(run.Take(pair.Item1,pair.Item2));
            }
            Assert.AreEqual(Node.Spoils,run.Node);
            Assert.AreEqual(118,run.Life);
            Assert.IsTrue(run.Take(-1));
            Assert.AreEqual(120,run.Life);
            Assert.AreEqual(6,run.Deck.Count);
            Assert.IsFalse(run.PreviewDraft(0,1,out _));
            Assert.AreEqual(-1,run.CheaperSlot(0));
        }

        [Test] public void FullDeckStillAllowsReplacementButCannotGrow()
        {
            book.deck.AddRange(new[]{"twin","ember","jolt"});
            var run=new Journey(book,7);
            Play(run);
            Assert.IsFalse(run.CanTake(0));
            Assert.IsFalse(run.Take(0));
            Assert.IsTrue(run.CanTake(0,8));
            Assert.IsTrue(run.Take(0,8));
            Assert.AreEqual(9,run.Deck.Count);
            Assert.AreEqual("jolt",book.deck[8]);
            Assert.IsTrue(Journey.TryRestore(book,run.ExportSave(),out _));
        }

        [Test] public void LowerCostHintDoesNotHideAnAlternativeWithTheSameTotalCost()
        {
            var run=ThirdReward(20);
            int offer=run.Offers.IndexOf("jolt");
            Assert.AreEqual(35,run.Life);
            Assert.AreEqual(3,run.CheaperSlot(offer));
            Assert.AreEqual(-1,run.CheaperSlot(run.Offers.IndexOf("wave")));
            Assert.IsTrue(run.PreviewDraft(offer,1,out var even));
            Assert.AreEqual(run.Composition.Cost,even.Cost);
            Assert.IsTrue(run.Take(offer,1));
            run.Choose(true);
            Play(run);
            Assert.AreEqual(Node.Complete,run.Node);
            Assert.AreEqual(2,run.Life);
        }

        [Test] public void SuggestionKeepsExistingColorsUpgradesAndAnAffordableCard()
        {
            var run=ThirdReward(61);
            int offer=run.Offers.IndexOf("jolt");
            Assert.AreEqual(3,run.CheaperSlot(offer));
            Assert.AreEqual(2,run.ChargeCeiling(book.Find("wave")));
            Assert.AreEqual(0,run.ChargeCeiling(book.ultimate));
            book.rules.chargeCap=1;
            Assert.AreEqual(1,run.ChargeCeiling(book.Find("wave")));
            book.rules.startPoints=0;
            Assert.AreEqual(-1,run.CheaperSlot(offer));
            book.rules.startPoints=1;
            run.Enhanced.Add("ember");
            Assert.AreEqual(-1,run.CheaperSlot(offer));
            run.Enhanced.Remove("ember");
            // The sole red card must be kept even though it costs more.
            run.Deck[2]="guard";
            run.Deck[5]="guard";
            run.Deck[3]="wave";
            Assert.AreEqual(1,run.Composition.Red);
            Assert.AreEqual(-1,run.CheaperSlot(offer));
        }
    }
}
