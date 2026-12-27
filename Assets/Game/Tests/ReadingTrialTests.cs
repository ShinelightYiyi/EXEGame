using NUnit.Framework;
using Neon.Pulse;
using UnityEngine;

namespace Neon.Tests
{
    public sealed class ReadingTrialTests
    {
        CombatBook book;
        [SetUp] public void Create()
        {
            book=ScriptableObject.CreateInstance<CombatBook>();
            SignalDefaults.Populate(book);
        }
        [TearDown] public void Dispose()=>Object.DestroyImmediate(book);

        static Order Move(Fight f)=>new Order(Act.Step,0,Board.Y(f.A.Cell)==1?1:-1);
        static Order Correct(ReadingTrial trial)
        {
            var f=trial.Fight;
            var hit=trial.Active;
            if(hit==null)return default;
            int left=hit.At-f.Tick;
            if(hit.Blockable)return left==1?new Order(Act.Guard):default;
            return left==f.Rules.moveTicks+1?Move(f):default;
        }
        [TestCase(0)]
        [TestCase(735)]
        [TestCase(123456789)]
        public void PerfectAnswersAtTheLastPossibleTick(int seed)
        {
            var q=new ReadingTrial(book,seed);
            while(!q.Complete&&q.Fight.Tick<6000)q.Step(Correct(q));
            Assert.True(q.Complete);
            Assert.AreEqual(20,q.Correct);
            Assert.AreEqual(13,q.Perfect);
            Assert.AreEqual(20,q.BestChain);
            Assert.AreEqual(7,q.Total(ReadingMark.Moved));
            Assert.AreEqual(0,q.Fight.A.Stats.Lost);
            foreach(var a in q.Attempts)Assert.AreEqual(0,a.Offset);
        }
        [Test] public void SameSeedSameWindowsEvenIfPlayerFails()
        {
            int warning=book.enemies[0].special.beats[0].tick;
            var a=new ReadingTrial(book,11);
            var b=new ReadingTrial(book,11);
            while(!a.Complete&&a.Fight.Tick<6000)
            {
                a.Step(Correct(a));
                b.Step(new Order(Act.Finish),true);
            }
            Assert.True(a.Complete&&b.Complete);
            Assert.IsTrue(b.Slowed);
            Assert.AreEqual(20,b.Total(ReadingMark.Missed));
            Assert.AreEqual(0,b.Fight.A.Stats.Finishes);
            for(int i=0;i<ReadingTrial.Count;i++)
            {
                Assert.AreEqual(a.Attempts[i].Kind,b.Attempts[i].Kind);
                Assert.AreEqual(a.Attempts[i].At,b.Attempts[i].At);
            }
            Assert.AreEqual(warning,book.enemies[0].special.beats[0].tick);
        }
        [Test] public void WrongColourAndLateGuardAreNotSuccesses()
        {
            var q=new ReadingTrial(book,44);
            while(!q.Complete&&q.Fight.Tick<6000)
            {
                var hit=q.Active;
                bool press=hit!=null&&!hit.Blockable&&hit.At-q.Fight.Tick==4||
                    q.Done>0&&q.Fight.Tick==q.LastHit+3;
                q.Step(press?new Order(Act.Guard):default);
            }
            Assert.True(q.Complete);
            Assert.AreEqual(0,q.Correct);
            Assert.AreEqual(7,q.Total(ReadingMark.WrongGuard));
            Assert.AreEqual(13,q.Total(ReadingMark.Late));
            foreach(var a in q.Attempts)if(a.Kind!=AttackKind.White)Assert.AreEqual(4,a.Offset);
        }
        [Test] public void NormalBlockCountsAndEarlyGuardDoesNot()
        {
            var q=new ReadingTrial(book,278);
            bool early=true;
            while(!q.Complete&&q.Fight.Tick<6000)
            {
                var h=q.Active;
                var command=Correct(q);
                if(h!=null&&h.Blockable)
                {
                    bool press=h.At-q.Fight.Tick==(early?book.rules.guardTicks+8:book.rules.perfectTicks+2);
                    command=press?new Order(Act.Guard):default;
                }
                q.Step(command);
                if(q.Total(ReadingMark.Early)==1)early=false;
            }
            Assert.AreEqual(19,q.Correct);
            Assert.AreEqual(12,q.Total(ReadingMark.Block));
            Assert.AreEqual(1,q.Total(ReadingMark.Early));
        }
    }
}
