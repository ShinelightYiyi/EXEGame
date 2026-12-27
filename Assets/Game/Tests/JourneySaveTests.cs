using System;
using System.Linq;
using Neon.Pulse;
using NUnit.Framework;
using UnityEngine;

namespace Neon.Tests
{
    public sealed class JourneySaveTests
    {
        CombatBook book;

        [SetUp] public void Setup()
        {
            book=ScriptableObject.CreateInstance<CombatBook>();
            SignalDefaults.Populate(book);
        }
        [TearDown] public void Cleanup()=>UnityEngine.Object.DestroyImmediate(book);

        Journey Reload(Journey run)
        {
            var save=run.ExportSave();
            Assert.IsNotNull(save,run.Sector+" / "+run.Node);
            var json=JsonUtility.ToJson(save);
            var data=JsonUtility.FromJson<JourneySave>(json);
            bool restored=Journey.TryRestore(book,data,out var copy,out string error);
            Assert.IsTrue(restored,error);
            Assert.AreSame(book,copy.Book);
            Assert.AreEqual(run.Node==Node.Clash?Node.Briefing:run.Node,copy.Node);
            Assert.IsNull(copy.Fight);
            Assert.IsEmpty(copy.Tape);
            CollectionAssert.AreEqual(run.Route,copy.Route);
            Assert.AreEqual(json,JsonUtility.ToJson(copy.ExportSave()));
            return copy;
        }

        static void FightToEnd(Journey run)
        {
            var pilot=new Pilot(435+run.Sector,2);
            var fight=run.Launch();
            while(!fight.Ended && fight.Tick<10000)run.Play(pilot.Think(fight,fight.A));
            Assert.IsTrue(fight.Ended);
        }

        Journey Workshop()
        {
            var run=new Journey(book,24);
            FightToEnd(run);
            Assert.IsTrue(run.Take(0));
            run.Choose(true);
            FightToEnd(run);
            Assert.IsTrue(run.Take(0));
            Assert.AreEqual(Node.Shop,run.Node);
            return run;
        }

        [Test] public void ReversedPresetIsNotShuffledOrSwappedTwice()
        {
            var run=new Journey(book,int.MinValue,2);
            run.Reverse();
            var saved=run.ExportSave();
            var copy=Reload(run);
            Assert.AreEqual(2,copy.Preset);
            Assert.AreEqual(int.MinValue,copy.Seed);
            Assert.AreEqual("rift",copy.Opening(0).id);
            Assert.AreEqual("volta",copy.Opening(1).id);
            var a=run.Launch();var b=copy.Launch();
            Assert.AreEqual(a.Seed,b.Seed);
            CollectionAssert.AreEqual(a.A.Hand,b.A.Hand);
            CollectionAssert.AreEqual(a.A.Stack,b.A.Stack);
            Assert.AreEqual("rift",b.A.Hand[0].id);
            saved.deck[0]=saved.starts[0].deck[0]=saved.ordered[0]="removed";
            Assert.AreEqual("volta",run.Deck[0]);
            Assert.AreEqual("volta",copy.Deck[0]);
            Assert.AreEqual("volta",book.deck[0]);
        }

        [Test] public void LeavingDuringCombatReturnsToTheSameEliteOpening()
        {
            var run=Workshop();
            Assert.IsTrue(run.Upgrade(0));
            run.Leave();run.Choose(true);run.Reverse();
            var before=JsonUtility.ToJson(run.ExportSave());
            var f=run.Launch();
            for(int i=0;i<220;i++)run.Play(default);
            Assert.Less(f.A.Hp,run.Life);
            Assert.AreEqual(before,JsonUtility.ToJson(run.ExportSave()));
            var copy=Reload(run);
            var fresh=copy.Launch();
            Assert.AreEqual(0,fresh.Tick);
            Assert.AreEqual(run.Life,fresh.A.Hp);
            Assert.AreEqual(run.Fuel,fresh.A.Fuel);
            Assert.AreEqual(3,fresh.A.Charms);
            CollectionAssert.AreEquivalent(run.Enhanced,fresh.A.Upgrades);
            Assert.AreEqual(180,fresh.B.Hp);
            Assert.AreEqual(135,book.enemies[2].hp);
            for(int i=0;i<220;i++)copy.Play(default);
            Assert.AreEqual(f.A.Hp,fresh.A.Hp);
            Assert.AreEqual(f.B.Cell,fresh.B.Cell);
            Assert.AreEqual(f.Seed,fresh.Seed);
            Assert.AreEqual(2,copy.Battles);
            Assert.AreEqual(1440,copy.Ticks);
        }

        [Test] public void ReenterEveryNodeWithoutExtraLootOrRngDraws()
        {
            var run=new Journey(book,24);
            int[] ticks={401,1039,1415,3325};
            for(int i=0;i<4;i++)
            {
                run=Reload(run);
                FightToEnd(run);
                Assert.AreEqual(ticks[i],run.Fight.Tick);
                if(i==3)break;
                run=Reload(run);
                Assert.AreEqual(Node.Spoils,run.Node);
                Assert.IsTrue(run.Take(0));
                if(i==1)
                {
                    run=Reload(run);
                    Assert.AreEqual(Node.Shop,run.Node);
                    Assert.IsTrue(run.Upgrade(0));
                    run=Reload(run);
                    Assert.IsFalse(run.Upgrade(0));
                    run.Leave();
                }
                run=Reload(run);
                Assert.AreEqual(Node.Route,run.Node);
                Assert.IsFalse(run.Take(0));
                run.Choose(true);
            }
            Assert.AreEqual(Node.Complete,run.Node);
            Assert.AreEqual(77,run.Life);
            Assert.AreEqual(136,run.Money);
            Assert.AreEqual(859,run.Totals.Damage);
            Assert.AreEqual(21,run.Totals.Perfect);
            Assert.IsNull(run.ExportSave());
        }

        [Test] public void WorkshopRepairRemovalAndDiscardedCardStatisticsSurvive()
        {
            var run=Workshop();
            string removed=run.Totals.Played.Keys.First(id=>run.Deck.Contains(id));
            Assert.IsTrue(run.Repair());
            Assert.IsTrue(run.Remove(run.Deck.IndexOf(removed)));
            var state=run.ExportSave();
            Assert.IsTrue(Journey.TryRestore(book,state,out var copy));
            state.deck[0]="removed";
            state.cards[0].played=1000;
            Assert.AreEqual(32,copy.Money);
            Assert.AreEqual(copy.Max,copy.Life);
            Assert.IsFalse(copy.Repair());
            Assert.IsFalse(copy.Deck.Contains(removed));
            CollectionAssert.AreEqual(run.Deck,copy.Deck);
            CollectionAssert.AreEquivalent(run.Totals.Played,copy.Totals.Played);
            CollectionAssert.AreEquivalent(run.Totals.Held,copy.Totals.Held);
            CollectionAssert.AreEquivalent(run.Totals.Connected,copy.Totals.Connected);
            copy.Leave();
            copy=Reload(copy);
            copy.Choose(false);
            Assert.IsFalse(Reload(copy).Danger);
        }

        [Test] public void ReplacingAnUpgradeAtTheLastDraftDoesNotRefundIt()
        {
            var run=Workshop();
            Assert.IsTrue(run.Upgrade(0));
            run.Leave();run.Choose(true);
            FightToEnd(run);
            Assert.IsTrue(run.Take(0,0));
            run=Reload(run);
            Assert.IsEmpty(run.Enhanced);
            Assert.AreEqual(88,run.Money);
            Assert.AreEqual(101,run.Life);
            run.Choose(true);
            var boss=Reload(run).Launch();
            Assert.AreEqual(449,boss.B.Hp);
            Assert.IsEmpty(boss.A.Upgrades);
        }

        [Test] public void SkipsAndDefeatCannotBecomeExtraRewardsOrASuspendedRun()
        {
            var run=new Journey(book,7);
            FightToEnd(run);
            Assert.IsTrue(run.Take(-1));
            run=Reload(run);
            Assert.AreEqual(6,run.Deck.Count);
            Assert.AreEqual(run.Max,run.Life);
            Assert.IsFalse(run.Take(-1));
            run.Choose(false);
            run=Reload(run);
            var fight=run.Launch();
            for(int i=0;i<12000 && !fight.Ended;i++)run.Play(default);
            Assert.AreEqual(Node.Lost,run.Node);
            Assert.IsNull(run.ExportSave());
        }

        void Reject(JourneySave s)
        {
            Assert.IsFalse(Journey.TryRestore(book,s,out var run,out var error));
            Assert.IsNull(run);
            Assert.IsNotEmpty(error);
        }

        [Test] public void CorruptCheckpointsFailBeforePublishingAPartialJourney()
        {
            Reject(null);
            var run=new Journey(book,7);
            FightToEnd(run);
            void Bad(Action<JourneySave> edit)
            {
                var s=run.ExportSave();
                Assert.IsNotNull(s);
                edit(s);Reject(s);
            }
            Bad(s=>s.node=Node.Complete);Bad(s=>s.node=Node.Lost);Bad(s=>s.node=Node.Clash);
            Bad(s=>s.node=Node.Shop);Bad(s=>s.node=(Node)99);
            Bad(s=>s.life=0);Bad(s=>s.life=1);Bad(s=>s.fuel=book.rules.ultMax+1);Bad(s=>s.money=int.MaxValue);
            Bad(s=>s.charms=1);Bad(s=>s.danger=true);Bad(s=>s.sector=int.MaxValue);
            Bad(s=>s.preset=-1);Bad(s=>s.battles=0);Bad(s=>s.ticks=-1);
            Bad(s=>s.starts=null);Bad(s=>s.starts[0]=null);Bad(s=>s.deck=null);
            Bad(s=>s.ordered[0]=s.ordered[1]);Bad(s=>s.battleSeed++);
            Bad(s=>s.deck[0]="obsolete");Bad(s=>s.enhanced=new[]{"volta"});
            Bad(s=>s.offers[0]=s.deck[0]);Bad(s=>s.offers[0]=s.offers[1]);
            Bad(s=>s.cards[0]=null);Bad(s=>s.cards[0].connected=int.MaxValue);
            Bad(s=>s.cards[0].id="obsolete");Bad(s=>s.paid++);Bad(s=>s.damage=-1);Bad(s=>s.earned=int.MaxValue);
            var old=run.ExportSave();
            book.skills.Remove(book.Find(old.offers[0]));
            Reject(old);
        }
    }
}
