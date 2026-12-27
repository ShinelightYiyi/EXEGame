using Neon.Pulse;
using NUnit.Framework;
using UnityEngine;

namespace Neon.Tests
{
    // Keep these fixtures in sync with SignalVerifier.Drive: preset 0, first offer,
    // upgrade slot 0 once, leave without a repair, fresh level-2 pilot per sector.
    public sealed class RouteSeedsTests
    {
        CombatBook book;

        [SetUp] public void Setup()
        {
            book=ScriptableObject.CreateInstance<CombatBook>();
            SignalDefaults.Populate(book);
        }
        [TearDown] public void Cleanup()=>Object.DestroyImmediate(book);

        static void Play(Journey run,int ticks)
        {
            Assert.AreEqual(Node.Briefing,run.Node);
            var pilot=new Pilot(435+run.Sector,2);
            var f=run.Launch();
            if(run.Sector>=2)Assert.IsTrue(f.A.Upgrades.Contains(run.Deck[0]));
            for(int n=0;n<ticks && !f.Ended;n++)run.Play(pilot.Think(f,f.A));
            Assert.IsTrue(f.Ended,"Expected the encounter to finish by the recorded tick.");
            Assert.AreEqual(ticks,f.Tick);
            Assert.AreEqual(ticks,run.Tape.Count);
            Assert.AreEqual(run.Sector+1,run.Battles);
            Assert.AreEqual(f.A.Hp,run.Life);
        }

        static void Next(Journey run,bool danger,int offer=0,int replace=-1)
        {
            Assert.AreEqual(Node.Spoils,run.Node);
            int before=run.Life;
            int heal=run.Sector==2?(offer<0?8:5):(offer<0?10:0);
            Assert.AreEqual(heal,offer<0?run.SkipHeal:run.DraftHeal);
            int size=run.Deck.Count;
            string pick=offer<0?null:run.Offers[offer];
            Assert.IsTrue(run.Take(offer,replace));
            int life=System.Math.Min(run.Max,before+heal);
            Assert.AreEqual(life,run.Life);
            Assert.AreEqual(size+(offer>=0 && replace<0?1:0),run.Deck.Count);
            if(pick!=null)Assert.AreEqual(pick,run.Deck[replace<0?size:replace]);
            if(run.Sector==1)
            {
                Assert.AreEqual(Node.Shop,run.Node);
                Assert.IsTrue(run.Upgrade(0));
                run.Leave();
            }
            Assert.AreEqual(Node.Route,run.Node);
            run.Choose(danger);
            Assert.AreEqual(danger?life:System.Math.Min(run.Max,life+15),run.Life);
        }

        Journey ToBoss(int seed,bool danger,int second,int third,int finalOffer=0,int replace=-1)
        {
            var run=new Journey(book,seed,0);
            Play(run,401);
            Next(run,danger);
            Play(run,second);
            Next(run,danger);
            Play(run,third);
            if(danger)
            {
                var enemy=run.Fight.B;
                Assert.AreEqual(180,enemy.Max);
                Assert.AreEqual(1,enemy.Enemy.ultEvery);
                Assert.AreNotSame(book.enemies[2],enemy.Enemy);
                var replay=run.Rebuild();
                Assert.AreEqual(180,replay.B.Hp);
                Assert.AreEqual(1,replay.B.Enemy.ultEvery);
                Assert.AreNotSame(enemy.Enemy,replay.B.Enemy);
            }
            Next(run,danger,finalOffer,replace);
            Assert.AreEqual(3,run.Sector);
            return run;
        }

        [Test] public void NormalSeed7FinishesAllFourBattles()
        {
            var run=ToBoss(7,false,607,882);
            Assert.AreEqual(117,run.Life);
            Play(run,2754);
            Assert.AreEqual(Node.Complete,run.Node);
            Assert.AreEqual(90,run.Life);
            Assert.AreEqual(9,run.Deck.Count);
            Assert.AreEqual(82,run.Money);
            Assert.AreEqual(9,run.Totals.Perfect);
            Assert.AreEqual(720,run.Totals.Damage);
            Assert.AreEqual(401+607+882+2754,run.Ticks);
        }

        [Test] public void NormalSeed36ReplaysOnlyTheLastThreeSecondsOfDefeat()
        {
            var run=ToBoss(36,false,663,813);
            Play(run,2388);
            var original=run.Fight;
            Assert.AreEqual(Node.Lost,run.Node);
            Assert.AreEqual(0,run.Life);
            Assert.AreEqual(53,original.B.Hp);
            Assert.AreEqual(667,run.Totals.Damage);
            int start=run.Tape.Count-3*Fight.Hz;
            var playback=run.Rebuild(start);
            Assert.AreEqual(2028,playback.Tick);
            Assert.AreEqual(32,playback.A.Hp);
            Assert.AreEqual(77,playback.B.Hp);
            for(int n=start;n<run.Tape.Count;n++)
            {
                if(playback.Ended || !Order.Decode(run.Tape[n],out var command))
                    Assert.Fail("Unexpected replay termination or malformed input at "+n);
                else playback.Step(command);
            }
            Assert.AreEqual(1,playback.Winner);
            Assert.AreEqual(original.Tick,playback.Tick);
            Assert.AreEqual(original.A.Hp,playback.A.Hp);
            Assert.AreEqual(original.B.Hp,playback.B.Hp);
            Assert.AreEqual(original.A.Stats.Lost,playback.A.Stats.Lost);
            Assert.IsTrue(playback.Events.Exists(e=>e.Kind==PulseEvent.Damage && e.Source==0 &&
                e.Hit.Kind==AttackKind.White && e.Hit.Cast.Action==Act.Finish));
            Assert.IsTrue(playback.Events.Exists(e=>e.Kind==PulseEvent.Drop && e.Source==0));
            Assert.AreSame(original,run.Fight);
            Assert.AreEqual(Node.Lost,run.Node);
            Assert.AreEqual(4,run.Battles);
            Assert.AreEqual(2388,run.Tape.Count);
            Assert.AreEqual(401+663+813+2388,run.Ticks);
        }

        static void CheckEliteBoss(Unit boss)
        {
            Assert.AreEqual(449,boss.Max);
            Assert.AreEqual(449,boss.Enemy.hp);
            Assert.AreEqual(16,boss.Enemy.special.beats[0].power);
            Assert.AreEqual(22,boss.Enemy.ultimate.beats[0].power);
            Assert.AreEqual(18,boss.Enemy.ultimate.beats[1].power);
            Assert.AreEqual(60,boss.Enemy.ultimate.beats[0].tick);
            Assert.AreEqual(108,boss.Enemy.ultimate.beats[1].tick);
        }

        [Test] public void DangerSeed24WinsWithIsolatedEliteCopiesAndFiveHpDraft()
        {
            var run=ToBoss(24,true,1039,1415);
            Assert.AreEqual(101,run.Life);
            Play(run,3325);
            Assert.AreEqual(Node.Complete,run.Node);
            Assert.AreEqual(77,run.Life);
            Assert.AreEqual(21,run.Totals.Perfect);
            Assert.AreEqual(859,run.Totals.Damage);
            Assert.AreEqual(136,run.Money);
            CheckEliteBoss(run.Fight.B);
            var rebuilt=run.Rebuild();
            CheckEliteBoss(rebuilt.B);
            Assert.AreEqual(101,rebuilt.A.Hp);
            Assert.AreNotSame(run.Fight.B.Enemy.ultimate.beats[0],rebuilt.B.Enemy.ultimate.beats[0]);
            Assert.AreNotSame(book.enemies[3].special.beats[0],rebuilt.B.Enemy.special.beats[0]);
            var replay=run.Rebuild(run.Tape.Count);
            CheckEliteBoss(replay.B);
            Assert.AreEqual(0,replay.Winner);
            Assert.AreEqual(run.Life,replay.A.Hp);
            Assert.AreEqual(135,book.enemies[2].hp);
            Assert.AreEqual(2,book.enemies[2].ultEvery);
            var boss=book.enemies[3];
            Assert.AreEqual(415,boss.hp);
            Assert.AreEqual(18,boss.special.beats[0].power);
            Assert.AreEqual(26,boss.ultimate.beats[0].power);
            Assert.AreEqual(22,boss.ultimate.beats[1].power);
        }

        [Test] public void ThirdRewardSkipAndReplacementRebuildWithTheCorrectLife()
        {
            var skip=ToBoss(24,true,1039,1415,-1);
            var swap=ToBoss(24,true,1039,1415,0,3);
            Assert.AreEqual(8,skip.Deck.Count);
            Assert.AreEqual(8,swap.Deck.Count);
            Assert.AreEqual("tag",skip.Deck[3]);
            Assert.AreNotEqual("tag",swap.Deck[3]);
            Assert.AreEqual(104,skip.Launch().A.Hp);
            Assert.AreEqual(101,swap.Launch().A.Hp);
            Assert.AreEqual(104,skip.Rebuild().A.Hp);
            Assert.AreEqual(101,swap.Rebuild().A.Hp);
            Assert.IsFalse(swap.Take(-1));
            Assert.AreEqual(101,swap.Life);
        }
    }
}
