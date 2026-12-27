using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using Neon.Pulse;

namespace Neon.Tests
{
    public sealed class PulseTests
    {
        CombatBook book;
        static Order Do(Act a)=>new Order(a);
        [SetUp] public void Setup()
        {
            book=ScriptableObject.CreateInstance<CombatBook>();
            SignalDefaults.Populate(book);
        }
        [TearDown] public void Cleanup()=>Object.DestroyImmediate(book);
        Fight Pair(string first="volta",string second="guard",int cell=6)
        {
            var f=new Fight(book,123,true);
            f.AddHero(0,6,new[]{first,second,"arc","tag","wisp","lance"});
            f.AddHero(1,cell);
            return f;
        }
        static void To(Fight f,int tick)
        {
            while(f.Tick<tick&&!f.Ended)f.Step();
            Assert.That(f.Tick,Is.EqualTo(tick));
        }

        [Test] public void HoldingTimeMeasuresPlayedCardsOnly()
        {
            var f=Pair();
            To(f,42);
            f.Step(Do(Act.SwapLeft));
            Assert.That(f.A.Stats.Held,Is.Empty);
            To(f,61);
            f.Step(Do(Act.Right));
            Assert.AreEqual(1,f.A.Stats.Played["guard"]);
            Assert.AreEqual(62,f.A.Stats.Held["guard"]);
        }
        [TestCase(-24,114,1)]
        [TestCase(-23,118,1)]
        [TestCase(-12,118,1)]
        [TestCase(-11,120,2)]
        [TestCase(0,120,2)]
        [TestCase(1,114,1)]
        public void GuardBoundary(int offset,int health,int points)
        {
            var f=Pair();
            f.Step(Do(Act.Shot));
            To(f,33+offset); f.Step(default,Do(Act.Guard)); To(f,40);
            Assert.AreEqual(health,f.B.Hp);
            Assert.AreEqual(points,f.B.Sp);
            Assert.AreEqual(offset<-23||offset>0?1:0,f.A.Meter);
        }
        [TestCase(4,120)]
        [TestCase(5,120)]
        [TestCase(6,111)]
        [TestCase(7,111)]
        public void BackLineBladeKeepsItsAdvertisedRange(int target,int hp)
        {
            var f=Pair(cell:target);f.A.Cell=5;f.Step(Do(Act.Blade));
            Assert.AreEqual(0xc0,f.Pending[0].Mask);
            To(f,31);Assert.AreEqual(hp,f.B.Hp);
        }
        [Test] public void WhitePiercesGuardAndCannotRefund()
        {
            var f=Pair();
            f.Step(Do(Act.Left));
            To(f,54);f.Step(default,Do(Act.Guard));
            Assert.AreEqual(110,f.B.Hp);
            Assert.AreEqual(1,f.B.Sp);
            Assert.AreEqual(1,f.A.Fuel);
            Assert.AreEqual(0,f.A.Sp);
        }
        [Test] public void GuardingFirstOfTwoCancelsOnlySameGroup()
        {
            var f=Pair("arc"); f.A.Sp=2;
            f.Step(Do(Act.Left));To(f,42); f.Step(default,Do(Act.Guard));To(f,56);
            Assert.AreEqual(120,f.B.Hp);
            Assert.AreEqual(2,f.B.Sp);
            Assert.AreEqual(0,f.A.Fuel);
            f=Pair();f.A.Fuel=6;
            f.Step(Do(Act.Finish));To(f,60);f.Step(default,Do(Act.Guard));To(f,109);
            Assert.AreEqual(98,f.B.Hp);
            Assert.AreEqual(2,f.B.Sp);
            Assert.AreEqual(0,f.A.Fuel);
        }
        [Test] public void AllSameTickBlockablesButNotWhite()
        {
            var skill=book.Find("volta");
            foreach(var type in new[]{AttackKind.Red,AttackKind.Basic})skill.beats.Add(
                new Beat{effect=Effect.Damage,aim=Aim.Row,tick=54,kind=type,power=40});
            var f=Pair(); f.Step(Do(Act.Left));
            To(f,54);f.Step(default,Do(Act.Guard));
            Assert.AreEqual(110,f.B.Hp);
            Assert.AreEqual(2,f.B.Sp);
            Assert.AreEqual(1,f.B.Stats.Perfect);
        }
        [Test] public void MultiHitOnlyChargesOnceAndBothSidesCanDie()
        {
            var f=Pair("arc");f.A.Sp=2;f.Step(Do(Act.Left));To(f,56);
            Assert.AreEqual(94,f.B.Hp);Assert.AreEqual(2,f.A.Fuel);
            f=Pair();f.A.Hp=f.B.Hp=6;f.Step(Do(Act.Shot),Do(Act.Shot));To(f,34);
            Assert.AreEqual(2,f.Winner);Assert.AreEqual(0,f.B.Hp);
            Assert.AreEqual(0,f.A.Hp);
        }
        [Test] public void BladeShotLinkPaysButNotAgainstGuard()
        {
            var f=Pair();f.Step(Do(Act.Blade));To(f,40);f.Step(Do(Act.Shot));To(f,74);
            Assert.AreEqual(2,f.A.Sp);Assert.AreEqual(0,f.A.Meter);
            Assert.AreEqual(1,f.A.Stats.Links);
            f=Pair();f.Step(Do(Act.Blade));To(f,30);f.Step(default,Do(Act.Guard));
            To(f,40);f.Step(Do(Act.Shot));To(f,74);
            Assert.AreEqual(1,f.A.Sp);Assert.AreEqual(1,f.A.Meter);
        }
        [Test] public void ArrivalIsDiscreteAndDashHasNoImmunity()
        {
            var f=Pair();f.Step(Do(Act.Shot));To(f,21);f.Step(default,new Order(Act.Step,0,1));To(f,34);
            Assert.AreEqual(120,f.B.Hp);Assert.AreEqual(1,f.B.Stats.Evades);
            f.Step(default,Do(Act.Shot));To(f,68);
            Assert.AreEqual(0,f.B.Meter);
            f=Pair();f.Step(Do(Act.Shot));To(f,22);f.Step(default,new Order(Act.Dash,0,1));To(f,34);
            Assert.AreEqual(114,f.B.Hp);
        }
        [Test] public void GuardEdgeDuringRecoveryNeverBuffered()
        {
            var f=Pair(); f.Step(Do(Act.Guard));
            To(f,40); f.Step(Do(Act.Guard));To(f,44);
            Assert.IsFalse(f.A.Guarding);
            Assert.AreEqual(1,f.A.LastGuard);
        }
        [Test] public void ShieldsTraceOwnerAndOnlyEarnOnAbsorption()
        {
            var f=Pair("guard");
            f.Step(Do(Act.Left),Do(Act.Shot));To(f,10);
            Assert.AreEqual(12,f.A.Shield);Assert.AreEqual(0,f.A.Fuel);
            To(f,34);Assert.AreEqual(6,f.A.Shield);Assert.AreEqual(1,f.A.Fuel);
            To(f,42);f.Step(default,Do(Act.Shot));To(f,76);
            Assert.AreEqual(0,f.A.Shield);Assert.AreEqual(1,f.A.Fuel);
        }
        [Test] public void NoIdleRegenAndCycleKeepsOtherHand()
        {
            var f=Pair(); To(f,400);Assert.AreEqual(1,f.A.Sp);
            f.Step(Do(Act.SwapLeft));To(f,425);
            Assert.AreEqual("arc",f.A.Hand[0].id);Assert.AreEqual("guard",f.A.Hand[1].id);
            Assert.AreEqual(1,f.A.Sp);
            for(int i=0;i<4;i++)
            {
                f.A.Sp=5; f.Step(Do(Act.Left));To(f,f.Tick+100);
            }
            Assert.AreEqual("volta",f.A.Hand[0].id);
            Assert.AreEqual("guard",f.A.Hand[1].id);
        }
        [Test] public void WispAtBoundaryAndDroneDoNotPrintPoints()
        {
            var f=Pair("wisp"); f.A.Cell=4;
            f.Step(Do(Act.Left));Assert.AreEqual(1,f.A.Sp);Assert.NotNull(f.A.Hand[0]);
            f=Pair("drone");f.A.Sp=2;
            f.Step(Do(Act.Left));
            for(int i=73;i<=193;i+=60){To(f,i-1);f.Step(default,Do(Act.Guard));}
            Assert.AreEqual(2,f.B.Sp);Assert.AreEqual(3,f.B.Stats.Perfect);
            Assert.AreEqual(0,f.A.Meter);
            Assert.AreEqual(120,f.B.Hp);
        }
        [Test] public void NeutralClaimAndOvertime()
        {
            var f=Pair(); To(f,960);
            Assert.AreEqual(1080,f.TargetAt);
            f.A.Cell=f.B.Cell=f.TargetCell;
            To(f,1175);Assert.AreEqual(2,f.A.Sp);Assert.AreEqual(2,f.B.Sp);
            To(f,9000);Assert.IsTrue(f.Overtime);
            f.Step(Do(Act.Right),Do(Act.Shot));To(f,9034);
            Assert.AreEqual(1,f.Winner);Assert.AreEqual(0,f.A.Shield);
        }
        [Test] public void DeckValidationRejectsSharedReserveAndImpossibleOpeners()
        {
            var d=new List<string>(book.deck);Assert.IsEmpty(SignalDeck.Check(book,d,book.reserve));
            (d[0],d[2])=(d[2],d[0]);(d[1],d[5])=(d[5],d[1]);
            Assert.IsNotEmpty(SignalDeck.Check(book,d));
            Assert.IsNotEmpty(SignalDeck.Check(book,book.deck,new[]{"arc","twin"}));
        }
        [Test] public void OrderRoundTripsOnlyCanonicalBytes()
        {
            for(int key=0;key<=(int)Act.Finish;key++)
            for(int x=-1;x<=1;x++)for(int y=-1;y<=1;y++)
            {
                var a=new Order((Act)key,x,y);
                Assert.IsTrue(Order.Decode(a.Code,out var b));Assert.AreEqual(a.Code,b.Code);
            }
            Assert.IsFalse(Order.Decode(255,out _));
        }
    }
}
