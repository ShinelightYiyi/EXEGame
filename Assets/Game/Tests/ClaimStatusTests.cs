using NUnit.Framework;
using UnityEngine;
using Neon.Pulse;

namespace Neon.Tests
{
    public sealed class ClaimStatusTests
    {
        CombatBook book;
        [SetUp] public void Setup()
        {
            book=ScriptableObject.CreateInstance<CombatBook>();
            SignalDefaults.Populate(book);
        }
        [TearDown] public void Cleanup()=>Object.DestroyImmediate(book);

        // The first target for seed 1 is cell 7 on both players' local boards.
        Fight Pair(int left=7,int right=6)
        {
            var f=new Fight(book,1,true);
            f.AddHero(0,left,new[]{"guard"});
            f.AddHero(1,right,new[]{"guard"});
            return f;
        }
        static void To(Fight f,int tick)
        {
            while(f.Tick<tick && !f.Ended)f.Step();
            Assert.AreEqual(tick,f.Tick);
        }

        [Test] public void PreviewIncludesAllFutureScoringTicksAndOpeningAlreadyCounts()
        {
            var f=Pair();
            To(f,959);
            Assert.IsFalse(new ClaimStatus(f,f.A).Active);
            f.Step();
            var notice=new ClaimStatus(f,f.A);
            Assert.IsTrue(notice.Active && notice.Preview && notice.OnCell);
            Assert.IsFalse(notice.Holding);
            Assert.AreEqual(7,notice.Cell);
            Assert.AreEqual(2,notice.Row);
            Assert.AreEqual(120,notice.StartsIn);
            Assert.AreEqual(599,notice.Remaining);
            Assert.AreEqual(480,notice.Available);
            Assert.AreEqual(96,notice.Need);
            Assert.AreEqual(1f,notice.Window);
            Assert.AreEqual(0f,notice.Progress);
            To(f,1020);
            Assert.AreEqual(.5f,new ClaimStatus(f,f.A).Window);
            To(f,1079);
            Assert.AreEqual(480,new ClaimStatus(f,f.A).Available);
            f.Step();
            var opening=new ClaimStatus(f,f.A);
            Assert.IsFalse(opening.Preview);
            Assert.IsTrue(opening.Holding);
            Assert.AreEqual(0,opening.StartsIn);
            Assert.AreEqual(479,opening.Remaining);
            Assert.AreEqual(479,opening.Available);
            Assert.AreEqual(95,opening.Need);
            Assert.AreEqual(1f/96,opening.Progress,.000001f);
            Assert.AreEqual(479f/480,opening.Window,.000001f);
            Assert.AreEqual(96,new ClaimStatus(f,f.B).Need);
            To(f,1174);
            Assert.AreEqual(1,new ClaimStatus(f,f.A).Need);
            f.Step();
            var settled=new ClaimStatus(f,f.A);
            Assert.IsTrue(settled.Claimed);
            Assert.IsFalse(settled.Holding || settled.TooLate);
            Assert.AreEqual(1f,settled.Progress);
            Assert.AreEqual(0,settled.Need);
            Assert.AreEqual(2,f.A.Sp);
            To(f,1560);
            Assert.IsTrue(f.A.Claimed);
            Assert.IsFalse(new ClaimStatus(f,f.A).Active);
            Assert.IsFalse(new ClaimStatus(f,f.A).Claimed);
            Assert.IsTrue(notice.Preview); // The old snapshot never follows the fight.
        }

        [Test] public void FullCapacityStillSettlesAndLaterSpendingDoesNotReopenIt()
        {
            book.rules.startPoints=book.rules.maxPoints;
            var f=Pair(7,7);
            To(f,1175);
            Assert.AreEqual(2,f.Events.FindAll(e=>e.Kind==PulseEvent.Claim).Count);
            Assert.IsFalse(f.Events.Exists(e=>e.Kind==PulseEvent.Point));
            var right=new ClaimStatus(f,f.B);
            Assert.IsTrue(right.Full && right.Claimed);
            Assert.AreEqual(2,right.Row);
            f.Step(default,new Order(Act.Left));
            var spent=new ClaimStatus(f,f.B);
            Assert.IsTrue(spent.Claimed);
            Assert.IsFalse(spent.Full);
            Assert.IsTrue(new ClaimStatus(f,f.A).Full);
            To(f,1559);
            Assert.AreEqual(0,f.B.Stats.Earned);
            Assert.IsFalse(new ClaimStatus(f,f.B).TooLate);
        }

        [Test] public void ShieldAbsorptionInterruptsForOneTickButPerfectGuardKeepsProgress()
        {
            var f=Pair();
            To(f,1080);
            f.Step(new Order(Act.Left),new Order(Act.Shot));
            To(f,1114);
            var hit=new ClaimStatus(f,f.A);
            Assert.AreEqual(0,f.A.Stats.Lost);
            Assert.AreEqual(1114,f.A.HitAt);
            Assert.IsTrue(hit.Interrupted);
            Assert.IsFalse(hit.Holding);
            Assert.AreEqual(96,hit.Need);
            f.Step();
            Assert.IsFalse(new ClaimStatus(f,f.A).Interrupted);
            Assert.AreEqual(95,new ClaimStatus(f,f.A).Need);

            f=Pair();
            To(f,1080);
            f.Step(default,new Order(Act.Shot));
            To(f,1113);
            f.Step(new Order(Act.Guard));
            Assert.AreEqual(1,f.A.Stats.Perfect);
            Assert.IsFalse(new ClaimStatus(f,f.A).Interrupted);
            Assert.AreEqual(61,new ClaimStatus(f,f.A).Need);
        }

        [Test] public void AStepCountsAtItsOriginUntilArrivalThenResetsWithoutAHit()
        {
            var f=Pair();
            To(f,1089);
            f.Step(new Order(Act.Step,-1));
            To(f,1101);
            Assert.IsTrue(f.A.Moving);
            Assert.IsTrue(new ClaimStatus(f,f.A).Holding);
            f.Step();
            var away=new ClaimStatus(f,f.A);
            Assert.IsFalse(away.OnCell || away.Interrupted || away.Holding);
            Assert.AreEqual(96,away.Need);
        }

        [Test] public void ArrivalOnTheLastViableTickWorksButOneTickLaterCannotFinish()
        {
            var f=Pair(6,6);
            To(f,1451);
            f.Step(new Order(Act.Step,1));
            f.Step(default,new Order(Act.Step,1));
            To(f,1463);
            var before=new ClaimStatus(f,f.A);
            Assert.AreEqual(96,before.Available);
            Assert.IsFalse(before.TooLate);
            f.Step();
            var left=new ClaimStatus(f,f.A);
            Assert.IsTrue(left.Holding);
            Assert.AreEqual(95,left.Available);
            Assert.AreEqual(95,left.Need);
            Assert.IsFalse(left.TooLate);
            Assert.IsTrue(new ClaimStatus(f,f.B).TooLate);
            To(f,1559);
            Assert.IsTrue(new ClaimStatus(f,f.A).Claimed);
            var late=new ClaimStatus(f,f.B);
            Assert.IsTrue(late.TooLate);
            Assert.AreEqual(0,late.Remaining);
            Assert.AreEqual(1,late.Need);
            f.Step();
            Assert.IsFalse(new ClaimStatus(f,f.B).Active);
        }

        [Test] public void RoundCutoffCanMakeTheLastTargetImpossibleEvenDuringPreview()
        {
            var f=Pair();
            To(f,26);
            f.Step(default,new Order(Act.Shot)); // A real hit at 60 delays the first target.
            To(f,8820);
            Assert.AreEqual(8940,f.TargetAt);
            var late=new ClaimStatus(f,f.A);
            Assert.IsTrue(late.Preview && late.TooLate);
            Assert.AreEqual(60,late.Available);
            To(f,9000);
            Assert.IsTrue(f.Overtime);
            Assert.IsFalse(new ClaimStatus(f,f.A).Active);
        }

        [Test] public void AStaleTargetAfterKnockoutNeverSurfacesToEitherSeat()
        {
            book.feel.health=6;
            var f=Pair();
            To(f,1080);
            f.Step(default,new Order(Act.Shot));
            To(f,1114);
            Assert.IsTrue(f.Ended);
            Assert.GreaterOrEqual(f.TargetAt,0);
            Assert.IsFalse(new ClaimStatus(f,f.B).Active);
            Assert.IsFalse(new ClaimStatus(f,f.A).Active);
            Assert.IsFalse(new ClaimStatus(null,null).Active);
        }
    }
}
