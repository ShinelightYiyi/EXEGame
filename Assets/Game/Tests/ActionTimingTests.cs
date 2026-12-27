using Neon.Pulse;
using NUnit.Framework;
using UnityEngine;

namespace Neon.Tests
{
    public sealed class ActionTimingTests
    {
        CombatBook book;
        Fight f;
        static readonly Order Blade=new(Act.Blade);
        [SetUp] public void Create()
        {
            book=ScriptableObject.CreateInstance<CombatBook>();
            SignalDefaults.Populate(book);
            f=new Fight(book,1,false,true);
            f.AddHero(0,6);f.AddEnemy(0,6);
        }
        [TearDown] public void Dispose()=>Object.DestroyImmediate(book);
        void Until(int tick){while(f.Tick<tick)f.Step();}
        ActionTiming Time(Act a,int delay=1)=>new(f,f.A,new Order(a),delay);

        [Test] public void WindowAppearsOneTickBeforeTheEarliestSubmission()
        {
            f.Step(Blade);
            Until(27);
            Assert.AreEqual(InputPhase.Locked,Time(Act.Blade).Phase);
            Assert.AreEqual(InputPhase.Window,Time(Act.Left).Phase);
            f.Step();
            Assert.AreEqual(InputPhase.Window,Time(Act.Blade).Phase);
            Assert.AreEqual(12,Time(Act.Blade).Left);
            Until(34);
            Assert.True(Time(Act.Blade).Centre);
            f.Step(Blade);
            Assert.AreEqual(InputPhase.Buffered,Time(Act.Blade).Phase);
            Assert.AreEqual(InputPhase.Window,Time(Act.Right).Phase);
            Until(41);
            Assert.AreEqual(1,f.A.Variant);
            Assert.AreEqual(41,f.A.ActionStart);
            Assert.AreEqual(InputPhase.Locked,Time(Act.Blade).Phase);
        }
        [Test] public void StaleRepeatNeverShowsAsBuffered()
        {
            f.Step(Blade);Until(27);f.Step(Blade);
            Assert.AreEqual(InputPhase.Stale,Time(Act.Blade).Phase);
            Until(34);f.Step(Blade);
            Assert.AreEqual(InputPhase.Stale,Time(Act.Blade).Phase);
            Until(40);
            Assert.AreEqual(InputPhase.Ready,Time(Act.Blade).Phase);
            f.Step();
            Assert.AreEqual(Act.Idle,f.A.Action);
        }
        [Test] public void GuardEdgesArrivalAndWhiffUseActualAcceptance()
        {
            f.Step(new Order(Act.Guard));
            Assert.AreEqual(43,Time(Act.Guard).ReadyAt);
            Until(30);
            Assert.AreEqual(InputPhase.Window,Time(Act.Blade).Phase);
            Assert.AreEqual(InputPhase.Locked,Time(Act.Guard).Phase);
            Until(42);
            Assert.AreEqual(InputPhase.Ready,Time(Act.Guard).Phase);
            f.Step(new Order(Act.Step,0,-1));
            Assert.AreEqual(f.A.Arrival,Time(Act.Guard).ReadyAt);
            Assert.AreEqual(InputPhase.Window,Time(Act.Blade).Phase);
        }
        [Test] public void GunHasImmediateMovementButSeparateSkillAndGuardWindows()
        {
            f.Step(new Order(Act.Shot));
            Assert.AreEqual(InputPhase.Ready,Time(Act.Step).Phase);
            Assert.AreEqual(40,Time(Act.Right).ReadyAt);
            Assert.AreEqual(43,Time(Act.Blade).ReadyAt);
            Assert.AreEqual(44,Time(Act.Guard).ReadyAt);
            Until(40);
            Assert.AreEqual(InputPhase.Locked,Time(Act.Shot).Phase);
            Assert.AreEqual(InputPhase.Ready,Time(Act.Guard,4).Phase);
        }
        [Test] public void CustomBufferAndPureInspection()
        {
            f.Rules.bufferTicks=4;
            f.Step(Blade);Until(36);
            int count=f.Events.Count,seed=f.Seed;
            for(int i=0;i<100;i++)
                Assert.AreEqual(InputPhase.Window,Time(Act.Blade).Phase);
            Assert.AreEqual(36,f.Tick);Assert.AreEqual(seed,f.Seed);
            Assert.AreEqual(count,f.Events.Count);
            Assert.AreEqual(Act.Idle,f.A.Buffer.Key);
            Assert.True(Time(Act.Blade,3).Centre);
        }
    }
}
