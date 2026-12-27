using NUnit.Framework;
using UnityEngine;
using Neon.Pulse;

namespace Neon.Tests
{
    public sealed class PilotTests
    {
        CombatBook book;

        [SetUp] public void Setup()
        {
            book=ScriptableObject.CreateInstance<CombatBook>();
            SignalDefaults.Populate(book);
        }
        [TearDown] public void Cleanup()=>Object.DestroyImmediate(book);

        Fight Pair(int secondCell=6)
        {
            var f=new Fight(book,123,true);
            f.AddHero(0,6);
            f.AddHero(1,secondCell);
            return f;
        }

        [Test] public void HiddenWarningsAndOpposingDeckDoNotChangeOrders()
        {
            var a=Pair();
            var b=Pair();
            var p=new Pilot(17,2);
            var q=new Pilot(17,2);
            b.B.Hand[0]=book.Find("wave");
            b.B.Stack.Reverse();
            b.Pending.Add(new Strike {
                Owner=b.B, Cast=new Cast {Origin=b.B.Cell}, Mask=65535, Warn=240, At=312, Locked=240,
                Beat=new Beat {kind=AttackKind.White,effect=Effect.Damage,aim=Aim.All,power=99}
            });
            for(int i=0;i<220;i++)
            {
                int count=a.Pending.Count, state=a.Seed, hp=a.A.Hp;
                var x=p.Think(a,a.A);
                Assert.AreEqual(x.Code,p.Think(a,a.A).Code);
                Assert.AreEqual(state,a.Seed);
                Assert.AreEqual(hp,a.A.Hp);
                Assert.AreEqual(count,a.Pending.Count);
                var y=q.Think(b,b.A);
                Assert.AreEqual(x.Code,y.Code);
                a.Step(x); b.Step(y);
            }
            Assert.Greater(a.A.Stats.Damage,0);
        }

        [Test] public void ReactionIsDelayedAndFallibleAgainstTheFirstShot()
        {
            for(int level=0;level<=2;level++)
            {
                int protectedCount=0, hits=0, ordinary=0;
                int minimum=level==0?18:level==1?16:14;
                for(int i=1;i<=64;i++)
                {
                    var f=Pair();
                    var p=new Pilot(i,level);
                    f.Step(default,new Order(Act.Shot));
                    while(f.Tick<34)
                    {
                        var order=p.Think(f,f.A);
                        if(f.Tick-1<minimum)Assert.AreEqual(Act.Idle,order.Key);
                        f.Step(order);
                    }
                    protectedCount+=f.A.Stats.Perfect;
                    ordinary+=f.A.Stats.Blocks;
                    if(f.A.Stats.Lost==book.rules.shotDamage)hits++;
                }
                Assert.Greater(protectedCount,0);
                Assert.Greater(ordinary,0);
                Assert.Greater(hits,0);
            }
        }

        [Test] public void WhiteUsesMovementWhileRedCanTriggerGuardOnRightSide()
        {
            int dodged=0, blocked=0;
            for(int seed=1;seed<=32;seed++)
            {
                var f=Pair();
                var p=new Pilot(seed);
                f.Step(new Order(Act.Left));
                while(f.Tick<55)
                {
                    var act=p.Think(f,f.B);
                    Assert.AreNotEqual(Act.Guard,act.Key);
                    f.Step(default,act);
                }
                if(f.B.Cell!=6&&f.B.Stats.Lost==0)dodged++;
                f=Pair();
                f.A.Hand[0]=book.Find("arc");
                f.A.Sp=2;
                f.Step(new Order(Act.Left));
                while(f.Tick<56)f.Step(default,p.Think(f,f.B));
                blocked+=f.B.Stats.Perfect+f.B.Stats.Blocks;
            }
            Assert.Greater(dodged,0);
            Assert.Greater(blocked,0);
        }

        [Test] public void ClaimsFrontAfterQuietAndUsesAReadyFinisher()
        {
            var f=Pair(10);
            var p=new Pilot(37,2);
            while(f.Tick<8*Fight.Hz)f.Step();
            Assert.Greater(f.TargetAt,0);
            int start=f.A.Sp;
            while(f.Tick<11*Fight.Hz&&!f.A.Claimed&&!f.Ended)f.Step(p.Think(f,f.A));
            Assert.IsTrue(f.A.Claimed);
            Assert.AreEqual(f.TargetCell,f.A.Cell);
            Assert.GreaterOrEqual(f.A.Stats.Earned,1);
            Assert.Greater(book.rules.maxPoints,start);
            f=Pair();
            f.B.Fuel=book.rules.ultMax;
            while(f.Tick<60)f.Step(default,p.Think(f,f.B));
            Assert.AreEqual(1,f.B.Stats.Finishes);
            Assert.AreEqual(0,f.B.Fuel);
        }

        [Test] public void CanSwapAnUnaffordableSlotAndPlayTheRightHand()
        {
            var f=Pair();
            var p=new Pilot(5,1);
            f.A.Hand[0]=book.Find("wave");
            f.A.Hand[1]=book.Find("arc");
            f.A.Stack[0]=book.Find("volta");
            f.A.QuickSwap=true;
            while(f.Tick<65)f.Step(p.Think(f,f.A));
            Assert.IsFalse(f.A.QuickSwap);
            Assert.IsTrue(f.A.Stats.Played.ContainsKey("volta"));
            f=Pair();
            f.A.Hand[0]=book.Find("wave");
            f.A.Hand[1]=book.Find("volta");
            while(f.Tick<65)f.Step(p.Think(f,f.A));
            Assert.IsTrue(f.A.Stats.Played.ContainsKey("volta"));
        }

        [Test] public void DuelReplayMatchesAndBothPilotsExerciseCombat()
        {
            int links=0, turns=0;
            for(int seed=1;seed<=4;seed++)
            {
                var f=Pair(10);
                var other=Pair(10);
                var a=new Pilot(seed);
                var b=new Pilot(seed+490);
                var x=new Pilot(seed);
                var y=new Pilot(seed+490);
                for(int i=0;i<86*Fight.Hz&&!f.Ended;i++)
                {
                    var left=a.Think(f,f.A);
                    var right=b.Think(f,f.B);
                    var r=y.Think(other,other.B);
                    var l=x.Think(other,other.A);
                    if(left.Code!=l.Code||right.Code!=r.Code)Assert.Fail("Replay mismatch at "+i);
                    if(left.Y!=0||right.Y!=0)turns++;
                    f.Step(left,right);
                    other.Step(l,r);
                    foreach(var e in f.Events)
                        if(e.Kind==PulseEvent.Invalid)Assert.Fail("Invalid order at "+i);
                }
                Assert.IsTrue(f.Ended);
                Assert.AreEqual(f.Winner,other.Winner);
                Assert.AreEqual(f.A.Hp,other.A.Hp);
                Assert.AreEqual(f.B.Hp,other.B.Hp);
                Assert.Greater(f.A.Stats.Skills,0);
                Assert.Greater(f.B.Stats.Skills,0);
                Assert.AreEqual(Act.Idle,a.Think(f,f.A).Key);
                links+=f.A.Stats.Links+f.B.Stats.Links;
            }
            Assert.Greater(links,0);
            Assert.Greater(turns,0);
        }

        [Test] public void PveUsesHeroOnlyAndLeavesMonsterSchedulingAlone()
        {
            var f=new Fight(book);
            var player=f.AddHero(0,6);
            var foe=f.AddEnemy(0,10);
            var p=new Pilot(71);
            Assert.AreEqual(Act.Idle,p.Think(f,foe).Key);
            for(int i=0;i<50*Fight.Hz&&!f.Ended;i++)f.Step(p.Think(f,player));
            Assert.AreEqual(0,f.Winner);
            Assert.Greater(player.Stats.Damage,0);
        }
    }
}
