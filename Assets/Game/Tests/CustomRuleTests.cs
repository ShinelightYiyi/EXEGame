using NUnit.Framework;
using UnityEngine;
using Neon.Pulse;

namespace Neon.Tests
{
    public sealed class CustomRuleTests
    {
        CombatBook book;
        [SetUp] public void Setup()
        {
            book=ScriptableObject.CreateInstance<CombatBook>();
            SignalDefaults.Populate(book);
        }
        [TearDown] public void Cleanup()=>Object.DestroyImmediate(book);

        [Test] public void UnusedEnemySlotsMayBeNullOrExplicitlyEmpty()
        {
            var enemy=book.enemies[0];
            Assert.AreEqual(0,enemy.ultEvery);
            var run=new Journey(book,24);
            enemy.alternate=null;
            enemy.ultimate=null;
            var save=run.ExportSave();
            Assert.NotNull(save);
            Assert.IsTrue(Journey.TryRestore(book,save,out var restored));
            Assert.NotNull(restored.ExportSave());
            var fight=restored.Launch();
            while(fight.Tick<enemy.delayTicks && !fight.Ended)restored.Play(default);
            Assert.Greater(fight.NextId,0);
            Assert.NotNull(restored.ExportSave());
            enemy.alternate=new Skill{beats=new()};
            enemy.ultimate=new Skill{beats=new()};
            Assert.IsTrue(Journey.TryRestore(book,save,out _));
            Assert.NotNull(run.ExportSave());
        }

        [Test] public void OptionalDoesNotExcuseMalformedSkillsOrMissingRequiredAttacks()
        {
            var run=new Journey(book,24);
            var save=run.ExportSave();
            Assert.NotNull(save);
            void Invalid()
            {
                Assert.IsNull(run.ExportSave());
                Assert.IsFalse(Journey.TryRestore(book,save,out _));
            }
            var enemy=book.enemies[0];
            enemy.alternate=new Skill{beats=null};
            Invalid();
            enemy.alternate=new Skill{beats=new(){new Beat(),null}};
            Invalid();
            enemy.alternate=null;
            enemy.ultimate=new Skill{beats=new(){null}};
            Invalid();
            enemy.ultimate=null;
            enemy.ultEvery=1;
            Invalid();
            enemy.ultimate=new Skill{beats=new()};
            Invalid();
            enemy.ultEvery=0;
            enemy.special=null;
            Invalid();
        }

        static void WinAfterTakingDamage(Journey run)
        {
            var f=run.Launch();
            var pilot=new Pilot(435+run.Sector,2);
            while(!f.Ended && f.Tick<10000)
                run.Play(f.A.Stats.Lost==0?default:pilot.Think(f,f.A));
            Assert.AreEqual(Node.Spoils,run.Node);
            Assert.Less(run.Life,run.Max);
            Assert.IsTrue(run.Take(-1));
        }

        [Test] public void HugeHealingMatchesPreviewCapsHealthAndRoundTripsAtBothNodes()
        {
            book.journey.skipHeal=0;
            book.journey.normalHeal=int.MaxValue;
            book.journey.repairHp=int.MaxValue;
            var run=new Journey(book,24);
            WinAfterTakingDamage(run);
            var route=new RoutePreview(run,false);
            Assert.AreEqual(run.Max,route.WithoutRepair);
            run.Choose(false);
            Assert.AreEqual(route.WithoutRepair,run.Life);
            Assert.IsTrue(Journey.TryRestore(book,run.ExportSave(),out run));
            WinAfterTakingDamage(run);
            var repair=new RoutePreview(run,true);
            int before=run.Money;
            Assert.AreEqual(run.Max,repair.WithRepair);
            Assert.IsTrue(run.Repair());
            Assert.AreEqual(repair.WithRepair,run.Life);
            Assert.AreEqual(before-book.journey.repairCost,run.Money);
            Assert.IsFalse(run.Repair());
            Assert.IsTrue(Journey.TryRestore(book,run.ExportSave(),out var rebuilt));
            Assert.AreEqual(run.Max,rebuilt.Life);
            rebuilt.Leave();
            rebuilt.Choose(false);
            Assert.AreEqual(run.Max,rebuilt.Life);
        }

        string Advisory()=>string.Join("\n",TrainingChecks.TrainingWarnings(book));
        static void Play(OffenceTrial t,int tick,Act action=Act.Idle)
        {
            while(!t.Complete && t.Fight.Tick<tick-1)t.Step();
            t.Step(new Order(action));
        }

        [Test] public void LinkComparesImpactsAndComboComparesStartsIncludingTheLastTick()
        {
            Assert.IsEmpty(TrainingChecks.TrainingWarnings(book));
            var r=book.rules;
            r.switchWindow=39;
            r.comboWindow=40;
            r.finisherExtra=500;
            Assert.IsEmpty(TrainingChecks.TrainingWarnings(book));
            var link=new OffenceTrial(book,0);
            Play(link,1,Act.Shot);Play(link,43,Act.Blade);Play(link,73);
            Assert.IsTrue(link.Success);
            var combo=new OffenceTrial(book,1);
            Play(combo,1,Act.Blade);Play(combo,41,Act.Blade);Play(combo,78,Act.Blade);Play(combo,117);
            Assert.IsTrue(combo.Success);
            r.switchWindow=38;
            r.comboWindow=39;
            r.bufferTicks=200;
            StringAssert.Contains("相差 39 刻",Advisory());
            StringAssert.Contains("至少 40 刻",Advisory());
            var shortLink=new OffenceTrial(book,0);
            Play(shortLink,1,Act.Shot);Play(shortLink,2,Act.Blade);Play(shortLink,73);
            Assert.AreEqual(0,shortLink.Links);
            var shortCombo=new OffenceTrial(book,1);
            Play(shortCombo,1,Act.Blade);Play(shortCombo,2,Act.Blade);Play(shortCombo,41);
            Assert.AreEqual(0,shortCombo.Fight.A.Variant);
            r.bladeTicks[1]=47;
            StringAssert.Contains("至少 57 刻才能接第 3 刀",Advisory());
        }

        [Test] public void DelayingTheKnifeCanStillLinkWhenTheShotArrivesLater()
        {
            book.rules.shotTicks=90;
            StringAssert.Contains("早命中 18 刻",Advisory());
            var t=new OffenceTrial(book,0);
            Play(t,1,Act.Shot);Play(t,61,Act.Blade);Play(t,91);
            Assert.IsTrue(t.Success);
        }

        [Test] public void CastOnTheEarningTickFailsButTheFollowingTickIsLegal()
        {
            book.rules.skillCancel=0;
            StringAssert.Contains("先检查费用",Advisory());
            var t=new OffenceTrial(book,2);
            Play(t,1,Act.Shot);Play(t,43,Act.Blade);Play(t,73,Act.Left);
            Assert.AreEqual(1,t.Fight.A.Sp);
            Assert.AreEqual(0,t.Fight.A.Stats.Paid);
            Play(t,74,Act.Left);
            Assert.AreEqual(1,t.Fight.A.Stats.Paid);
            Play(t,128);
            Assert.IsTrue(t.Success);
            book.rules.hitsPerPoint=5;
            StringAssert.Contains("继续普攻",Advisory());
            book.rules.maxPoints=0;
            StringAssert.Contains("无法支付",Advisory());
        }
    }
}
