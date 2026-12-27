using Neon.Pulse;
using NUnit.Framework;
using UnityEngine;

namespace Neon.Tests
{
    public sealed class JourneyContractTests
    {
        CombatBook book;
        [SetUp] public void Setup()
        {
            book=ScriptableObject.CreateInstance<CombatBook>();
            SignalDefaults.Populate(book);
        }
        [TearDown] public void Cleanup()=>Object.DestroyImmediate(book);

        Journey Reopen(Journey run)
        {
            var state=run.ExportSave();
            Assert.IsNotNull(state);
            string json=JsonUtility.ToJson(state);
            var data=JsonUtility.FromJson<JourneySave>(json);
            bool ok=Journey.TryRestore(book,data,out var copy,out string reason);
            Assert.IsTrue(ok,reason);
            Assert.AreEqual(json,JsonUtility.ToJson(copy.ExportSave()));
            Assert.AreEqual(run.Contract,copy.Contract);
            Assert.AreEqual(run.EquippedCharms,copy.EquippedCharms);
            Assert.IsNull(copy.Fight);
            return copy;
        }

        static void Play(Journey run)
        {
            var f=run.Node==Node.Clash?run.Fight:run.Launch();
            var pilot=new Pilot(435+37*run.Seed+run.Sector,2);
            while(!f.Ended && f.Tick<10000)
            {
                var order=pilot.Think(f,f.A);
                if(run.Contract==JourneyContract.Bank && order.Key==Act.Finish)order=new Order(Act.Shot);
                run.Play(order);
            }
            Assert.IsTrue(f.Ended);
        }

        Journey Fork(int seed)
        {
            var run=new Journey(book,seed);
            Play(run);
            Assert.IsTrue(run.Take(-1));
            Assert.AreEqual(Node.Route,run.Node);
            return run;
        }

        Journey BankStart(int seed)
        {
            var run=Fork(seed);
            Assert.IsTrue(run.ChooseContract());
            Play(run);
            Assert.IsTrue(run.Take(-1));
            Assert.IsTrue(run.Upgrade(0));
            run.Repair();
            run.Leave();
            Assert.AreEqual(JourneyContract.Bank,run.OfferedContract);
            Assert.IsTrue(run.ChooseContract());
            return run;
        }

        [Test] public void NoReservePledgeWhenEveryChargeSourceIsDisabled()
        {
            foreach(var card in book.skills)card.charge=ChargeRule.None;
            var run=Fork(1);
            run.Choose(true);
            Play(run);
            Assert.IsTrue(run.Take(-1));
            run.Leave();
            Assert.AreEqual(Node.Route,run.Node);
            Assert.AreEqual(JourneyContract.None,run.OfferedContract);
            Assert.IsFalse(run.ChooseContract());
            run.Fuel=book.rules.ultMax;
            Assert.AreEqual(JourneyContract.Bank,run.OfferedContract);
        }

        [Test] public void SecondBattlePledgeDebitsOnlyThisOpeningAndPaysAfterVictory()
        {
            var run=Fork(6);
            Assert.AreEqual(JourneyContract.Parry,run.OfferedContract);
            Assert.AreEqual(Charm.Echo,Journey.ContractPrize(run.OfferedContract));
            Assert.IsTrue(run.ChooseContract());
            Assert.IsFalse(run.ChooseContract());
            run=Reopen(run);
            Assert.IsFalse(run.Danger);
            Assert.AreEqual(0,run.OpeningPoints);
            Assert.AreEqual(0,run.ContractProgress);
            var f=run.Launch();
            Assert.AreEqual(0,f.A.Sp);
            var pilot=new Pilot(658,2);
            while(!f.Ended && f.Tick<10000)
            {
                run.Play(pilot.Think(f,f.A));
                if(!f.Ended)Assert.IsFalse(run.ContractWon);
            }
            Assert.AreEqual(Node.Spoils,run.Node);
            Assert.AreEqual(815,f.Tick);
            Assert.IsTrue(run.ContractWon);
            Assert.AreEqual(2,run.ContractProgress);
            Assert.AreEqual(0,run.Charms);
            Assert.AreEqual((int)Charm.Echo,run.EquippedCharms);
            Assert.AreEqual(60,run.Money);
            Assert.AreEqual(0,run.Rebuild().A.Sp);
            var replay=run.Rebuild(run.Tape.Count);
            Assert.AreEqual(0,replay.A.Charms);
            Assert.AreEqual(f.A.Hp,replay.A.Hp);
            Assert.AreEqual(f.A.Stats.Perfect,replay.A.Stats.Perfect);
            run=Reopen(run);
            Assert.IsTrue(run.ContractWon);
            Assert.IsTrue(run.Take(-1));
            Assert.IsTrue(Reopen(run).ContractWon);
            run.Leave();
            Assert.AreEqual(JourneyContract.Parry,run.Contract);
            Assert.AreEqual(JourneyContract.Bank,run.OfferedContract);
            run.Choose(true);
            Assert.AreEqual(JourneyContract.None,run.Contract);
            Assert.AreEqual(1,run.OpeningPoints);
            Assert.AreEqual((int)Charm.Adapter,run.Charms);
            Assert.AreEqual(3,Reopen(run).Launch().A.Charms);
        }

        [Test] public void BankingNeverDisablesFinishAndRetryOrCheckpointResetsTheAttempt()
        {
            var run=BankStart(6);
            Assert.AreEqual(run.ContractGoal,run.ContractProgress);
            Assert.IsFalse(run.ContractWon);
            var before=JsonUtility.ToJson(run.ExportSave());
            run.Launch();
            run.Play(new Order(Act.Finish));
            Assert.AreEqual(1,run.Fight.A.Stats.Finishes);
            Assert.IsTrue(run.ContractFailed);
            Assert.AreEqual(0,run.ContractProgress);
            Assert.AreEqual(before,JsonUtility.ToJson(run.ExportSave()));
            var restored=Reopen(run);
            Assert.AreEqual(Node.Briefing,restored.Node);
            Assert.IsFalse(restored.ContractFailed);
            Assert.AreEqual(6,restored.Launch().A.Fuel);
            var again=run.Retry();
            Assert.AreEqual(0,again.Tick);
            Assert.AreEqual(6,again.A.Fuel);
            Assert.AreEqual(1,again.A.Charms);
            Assert.IsFalse(run.ContractFailed);
            Play(run);
            Assert.IsTrue(run.ContractWon);
            Assert.AreEqual(3,run.EquippedCharms);
            Assert.AreEqual(1,run.Rebuild(run.Tape.Count).A.Charms);
            run=Reopen(run);
            Assert.IsTrue(run.ContractWon);
            Assert.IsTrue(run.Take(-1));
            Assert.AreEqual(JourneyContract.None,run.OfferedContract);
            Assert.IsFalse(run.ChooseContract());
            run.Choose(false);
            run=Reopen(run);
            Assert.AreEqual(0,run.Charms);
            Assert.AreEqual(JourneyContract.None,run.Contract);
            Assert.AreEqual(3,run.Launch().A.Charms);
            Play(run);
            Assert.AreEqual(Node.Complete,run.Node);
            Assert.AreEqual(88,run.Life);
        }

        [Test] public void FailureNeverBlocksLootAndEarlierFinishDoesNotDisqualifyBanking()
        {
            var failed=Fork(12);
            failed.ChooseContract();
            Play(failed);
            Assert.AreEqual(1,failed.ContractProgress);
            Assert.IsTrue(Reopen(failed).ContractFailed);
            Assert.AreEqual(0,failed.EquippedCharms);
            Assert.IsTrue(failed.Take(0));
            var spent=BankStart(6);
            spent.Launch();
            spent.Play(new Order(Act.Finish));
            Play(spent);
            Assert.IsTrue(Reopen(spent).ContractFailed);
            Assert.AreEqual(1,spent.EquippedCharms);
            Assert.IsTrue(spent.Take(-1));
            var reserve=BankStart(4);
            Assert.Greater(reserve.Totals.Finishes,0);
            Assert.AreEqual(0,reserve.ContractProgress);
            reserve.Launch();
            reserve.Play(new Order(Act.Finish)); // no fuel, rejected input only
            Assert.IsFalse(reserve.ContractFailed);
            reserve.Retry();
            Play(reserve);
            Assert.IsTrue(Reopen(reserve).ContractWon);
        }

        [Test] public void ReachingTheParryTargetDoesNotPayOnDefeatOrLeakIntoACheckpoint()
        {
            var run=Fork(6);
            run.ChooseContract();
            var f=run.Launch();
            while(!f.Ended && f.Tick<12000)
            {
                bool defend=f.A.Stats.Perfect<2 && f.Pending.Exists(h=>h.Blockable && h.At==f.Tick+1 && h.Hits(f.A));
                run.Play(defend?new Order(Act.Guard):default);
                if(defend && run.ContractProgress==2)
                {
                    var restored=Reopen(run);
                    Assert.AreEqual(0,restored.ContractProgress);
                    Assert.AreEqual(0,restored.Launch().A.Sp);
                }
            }
            Assert.AreEqual(Node.Lost,run.Node);
            Assert.AreEqual(2,run.ContractProgress);
            Assert.IsTrue(run.ContractFailed);
            Assert.IsFalse(run.ContractWon);
            Assert.AreEqual(0,run.EquippedCharms);
            Assert.IsNull(run.ExportSave());
        }

        [Test] public void NoStartingPointsMeansNoParryOfferAndNormalChoicesAreUnaffected()
        {
            book.rules.startPoints=0;
            var run=Fork(7);
            Assert.AreEqual(JourneyContract.None,run.OfferedContract);
            var before=JsonUtility.ToJson(run.ExportSave());
            Assert.IsFalse(run.ChooseContract());
            Assert.AreEqual(before,JsonUtility.ToJson(run.ExportSave()));
            run.Choose(true);
            Assert.IsTrue(run.Danger);
            Assert.AreEqual(0,run.OpeningPoints);
            Assert.AreEqual((int)Charm.Echo,run.Launch().A.Charms);
            Assert.AreEqual(3,run.Fight.Units.Count);
        }

        [Test] public void PointAccountingDebitsOnlyCompletedParryBattles()
        {
            var run=Fork(6);
            run.ChooseContract();
            var opening=run.ExportSave();
            opening.earned=opening.paid+4;
            Assert.IsTrue(Journey.TryRestore(book,opening,out _));
            opening.earned++;
            Assert.IsFalse(Journey.TryRestore(book,opening,out _));
            Play(run);
            var settled=run.ExportSave();
            settled.earned=settled.paid+9; // 5 - 1 in battle one, 5 - 0 in battle two
            Assert.IsTrue(Journey.TryRestore(book,settled,out _));
            settled.earned++;
            Assert.IsFalse(Journey.TryRestore(book,settled,out _));
            settled.earned=settled.paid-1;
            Assert.IsTrue(Journey.TryRestore(book,settled,out _));
            settled.earned--;
            Assert.IsFalse(Journey.TryRestore(book,settled,out _));
        }

        [Test] public void LegacyJsonOmitsAllContractFieldsAndKeepsTheNextDeal()
        {
            var run=Fork(7);
            run.Choose(false);
            string json=JsonUtility.ToJson(run.ExportSave());
            foreach(string key in new[]{"contractMask","contractRewards","parryBefore","parryCount","bankBefore"})
            {
                json=json.Replace(",\""+key+"\":0","");
                StringAssert.DoesNotContain("\""+key+"\"",json);
            }
            var old=JsonUtility.FromJson<JourneySave>(json);
            Assert.IsTrue(Journey.TryRestore(book,old,out var restored));
            Assert.AreEqual(JourneyContract.None,restored.Contract);
            Assert.AreEqual(0,restored.EquippedCharms);
            Assert.AreEqual(1,restored.OpeningPoints);
            Play(run);Play(restored);
            CollectionAssert.AreEqual(run.Tape,restored.Tape);
            CollectionAssert.AreEqual(run.Offers,restored.Offers);
            Assert.AreEqual(run.Money,restored.Money);
        }

        [Test] public void ForgedRewardsAndPrematureOrDangerousContractsAreRejected()
        {
            var run=Fork(6);
            void Reject(System.Action<JourneySave> change)
            {
                var state=run.ExportSave();
                change(state);
                Assert.IsFalse(Journey.TryRestore(book,state,out var restored));
                Assert.IsNull(restored);
            }
            Reject(s=>s.contractMask=1);
            run.Choose(true);
            Reject(s=>s.contractMask=1);
            run=BankStart(6);
            Reject(s=>s.contractMask|=4);
            Reject(s=>s.contractRewards|=2);
            Reject(s=>s.parryCount=int.MaxValue);
            Reject(s=>s.bankBefore++);
            Play(run);
            Reject(s=>s.contractMask=1);
            Reject(s=>s.fuel--);
            Reject(s=>s.contractRewards=0);
        }
    }
}
