using NUnit.Framework;
using UnityEngine;
using Neon.Pulse;

namespace Neon.Tests
{
    public sealed class EnemyStepsTests
    {
        CombatBook book;
        [SetUp] public void Setup()
        {
            book=ScriptableObject.CreateInstance<CombatBook>();
            SignalDefaults.Populate(book);
        }
        [TearDown] public void Cleanup()=>Object.DestroyImmediate(book);

        Fight Scene(int stage,int hero=6,int cell=6,bool danger=false)
        {
            var f=new Fight(book,47);
            f.AddHero(0,hero).Hp=10000;
            f.AddEnemy(stage,cell,danger);
            return f;
        }
        static void To(Fight f,int tick)
        {
            while(f.Tick<tick && !f.Ended)f.Step();
            Assert.AreEqual(tick,f.Tick);
        }
        static int WaitForPlan(Fight f,out int depart)
        {
            for(int i=0;i<500;i++)
            {
                f.Step();
                if(!f.TryEnemyStep(f.B,out int target,out int begin,out depart))continue;
                Assert.AreEqual(f.Tick,begin);
                Assert.AreEqual(f.B.Enemy.stepTell,depart-begin);
                return target;
            }
            depart=0;
            Assert.Fail("No movement plan");
            return -1;
        }

        [Test] public void PatrolAnnouncesStableLandingAndCanBePunishedBeforeDeparture()
        {
            var f=Scene(0);
            int target=WaitForPlan(f,out int depart);
            Assert.AreEqual(10,target);
            int hp=f.B.Hp;
            f.Step(new Order(Act.Shot));
            To(f,depart-1);
            Assert.AreEqual(hp-book.rules.shotDamage,f.B.Hp);
            Assert.IsTrue(f.TryEnemyStep(f.B,out int shown,out _,out int planned));
            Assert.AreEqual(target,shown);
            Assert.AreEqual(depart,planned);
            f.Step();
            Assert.IsFalse(f.TryEnemyStep(f.B,out _,out _,out _));
            Assert.AreEqual(6,f.B.Cell);
            Assert.AreEqual(target,f.B.Destination);
            To(f,depart+book.rules.moveTicks);
            Assert.AreEqual(target,f.B.Cell);
            Assert.GreaterOrEqual(f.B.AiAt,f.Tick+f.B.Enemy.stepRest);
        }

        [Test] public void GunnerFallsBackAndMantisCommitsToAVisibleLane()
        {
            var f=Scene(1);
            Assert.AreEqual(5,WaitForPlan(f,out _));
            f=Scene(2,14,2);
            int target=WaitForPlan(f,out int depart);
            Assert.AreEqual(10,target);
            f.Step(new Order(Act.Dash,0,-1));
            To(f,depart);
            Assert.IsTrue(f.B.Dashing);
            Assert.AreEqual(target,f.B.Destination);
            var pair=f.PreviewArea(f.A,book.Find("rift").beats[0]);
            Assert.AreNotEqual(0,pair);
            Assert.IsFalse(Board.Has(pair,f.B.Cell));
            Assert.IsFalse(Board.Has(pair,target));
            To(f,depart+book.rules.dashTicks);
            Assert.AreEqual(target,f.B.Cell);
        }

        [Test] public void NewTerrainCancelsAdvertisedDashAndPaysOnlyOnce()
        {
            var f=Scene(2,14,2);
            int target=WaitForPlan(f,out int depart);
            var paid=new Cast {Paid=2,Skill=book.Find("rift")};
            f.Walls.Add(new Obstacle{Cell=target,Owner=f.A,From=paid,Side=1,Until=depart+60});
            To(f,depart+book.rules.dashTicks);
            Assert.AreEqual(2,f.B.Cell);
            Assert.IsFalse(f.B.Moving);
            Assert.AreEqual(2,f.A.Fuel);
            Assert.AreEqual(1,f.A.Stats.Connected["rift"]);
        }

        [Test] public void TrialGroupNeverSharesOccupiedOrReservedCells()
        {
            var f=Scene(0,6,6);
            f.AddEnemy(0,14);
            f.AddEnemy(1,5);
            f.AddEnemy(2,1);
            int moves=0;
            for(int i=0;i<2200;i++)
            {
                f.Step();
                int occupied=0;
                foreach(var u in f.Units)
                {
                    if(u.Side==0)continue;
                    int mask=1<<u.Cell;
                    if(u.Moving)mask|=1<<u.Destination;
                    if(f.TryEnemyStep(u,out int goal,out _,out _))mask|=1<<goal;
                    if((occupied&mask)!=0)Assert.Fail("Enemy reservation overlap at "+f.Tick);
                    occupied|=mask;
                }
                foreach(var e in f.Events)if(e.Kind==PulseEvent.Step || e.Kind==PulseEvent.Dash)moves++;
            }
            Assert.Greater(moves,5);
        }

        [Test] public void PhaseChangesFutureSpecialsWithoutRetimingCurrentStrike()
        {
            var f=Scene(3);
            f.B.Sp=f.B.Enemy.skillCost;
            To(f,f.B.AiAt);
            Assert.IsFalse(f.SecondPhase(f.B));
            var first=f.Pending[0];
            Assert.AreSame(f.B.Enemy.special,first.Cast.Skill);
            int impact=first.At;
            f.B.Hp=f.B.Max/2;
            f.Step();
            Assert.IsTrue(f.SecondPhase(f.B));
            Assert.AreEqual(impact,first.At);
            Assert.AreEqual(AttackKind.Red,first.Kind);
            int specials=0;
            for(int i=0;i<1400 && specials<2;i++)
            {
                f.Step();
                foreach(var e in f.Events)
                {
                    if(e.Kind!=PulseEvent.Cast || e.Source!=f.B.Id)continue;
                    var skill=e.Hit.Cast.Skill;
                    if(skill==f.B.Enemy.normal || skill==f.B.Enemy.ultimate)continue;
                    Assert.AreSame(specials==0?f.B.Enemy.alternate:f.B.Enemy.special,skill);
                    if(specials==0)Assert.GreaterOrEqual(e.Hit.At-e.Hit.Locked,36);
                    specials++;
                }
            }
            Assert.AreEqual(2,specials);
        }

        [Test] public void ConflictingWarningsWaitForAMovementOnlyExit()
        {
            var f=Scene(1);
            var other=f.AddEnemy(0,14);
            other.AiAt=f.B.AiAt;
            f.B.Enemy.normal.beats[0].aim=Aim.PairRows;
            other.Enemy.normal.beats[0].aim=Aim.Mask;
            other.Enemy.normal.beats[0].mask=0x0f0f;
            To(f,f.B.AiAt);
            Assert.AreEqual(1,f.Pending.Count);
            Assert.AreSame(f.B,f.Pending[0].Owner);
            Assert.AreEqual(f.Tick+18,other.AiAt);
            Assert.AreEqual(0,other.Sp);
            To(f,f.Tick+90);
            Assert.Greater(other.Sp,0);
        }

        [Test] public void PerfectResponseIsStillAvailableOnOpeningBeat()
        {
            var f=Scene(3);
            int hp=f.A.Hp;
            To(f,f.B.AiAt);
            To(f,f.Pending[0].At-1);
            f.Step(new Order(Act.Guard));
            Assert.AreEqual(1,f.A.Stats.Perfect);
            Assert.AreEqual(2,f.A.Sp);
            Assert.AreEqual(hp,f.A.Hp);
        }

        [Test] public void ReplayingInputRestoresPendingMovementAndOccupiedTiles()
        {
            var run=new Journey(book,17);
            var f=run.Launch();
            for(int n=0;n<500;n++)
            {
                run.Play(default);
                if(!f.TryEnemyStep(f.B,out int target,out int begin,out int depart))continue;
                var copy=run.Rebuild(run.Tape.Count);
                Assert.IsTrue(copy.TryEnemyStep(copy.B,out int dest,out int start,out int travel));
                Assert.AreEqual(target,dest);
                Assert.AreEqual(begin,start);
                Assert.AreEqual(depart,travel);
                for(int tick=0;tick<210;tick++)
                {
                    f.Step();copy.Step();
                    Assert.AreEqual(f.A.Hp,copy.A.Hp);
                    Assert.AreEqual(f.B.Cell,copy.B.Cell);
                    Assert.AreEqual(f.B.AiAt,copy.B.AiAt);
                    Assert.AreEqual(f.B.Arrival,copy.B.Arrival);
                }
                return;
            }
            Assert.Fail("Opening movement did not start.");
        }

        [Test] public void TrainingAndLegacySettingsKeepStaticPositions()
        {
            var training=new Fight(book,1,false,true);
            training.AddHero(0,6);
            training.AddEnemy(3,6).Hp=1;
            To(training,1000);
            Assert.IsFalse(training.SecondPhase(training.B));
            Assert.IsFalse(training.TryEnemyStep(training.B,out _,out _,out _));
            Assert.AreEqual(0,training.Pending.Count);
            var f=Scene(3);
            var e=f.B.Enemy;
            e.footwork=EnemyFootwork.Fixed;
            e.stepEvery=e.stepTell=e.stepRest=e.phaseAt=e.phaseCooldown=0;
            f.B.Hp=1;
            To(f,900);
            Assert.AreEqual(6,f.B.Cell);
            Assert.AreEqual(-1000,f.B.MovedAt);
            Assert.IsFalse(f.SecondPhase(f.B));
        }
    }
}
