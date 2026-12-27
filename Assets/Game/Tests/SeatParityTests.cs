using Neon.Pulse;
using NUnit.Framework;
using UnityEngine;

namespace Neon.Tests
{
    // Mirror the inputs, never the arena or time. Each player sees the same
    // local grid and legal loadout regardless of who joined the room.
    public sealed class SeatParityTests
    {
        CombatBook book;
        static readonly Order Gun=new(Act.Shot),Up=new(Act.Step,0,-1);

        [SetUp] public void Setup()
        {
            book=ScriptableObject.CreateInstance<CombatBook>();
            SignalDefaults.Populate(book);
        }
        [TearDown] public void Cleanup()=>Object.DestroyImmediate(book);

        Fight Match()
        {
            string[] deck={"rift","volta","tag","wave","arc","guard"};
            Assert.IsEmpty(SignalDeck.Check(book,deck,book.reserve));
            var f=new Fight(book,1,true);
            f.AddHero(0,5,deck);
            f.AddHero(1,5,deck);
            return f;
        }
        static void Send(Fight f,int seat,Order mine,Order theirs=default)
        {
            if(seat==0)f.Step(mine,theirs);
            else f.Step(theirs,mine);
        }
        static void Until(Fight f,int tick)
        {
            while(f.Tick<tick&&!f.Ended)f.Step();
            Assert.AreEqual(tick,f.Tick);
        }

        [TestCase(0)][TestCase(1)]
        public void AShotLandingOnTheDodgeTickCannotConsumeThatDodge(int seat)
        {
            var f=Match();
            var u=f.Units[seat];
            f.Step(Gun,Gun);
            Until(f,21);Send(f,seat,Up);
            Until(f,34);
            Assert.AreEqual(1,u.Stats.Hits);
            Assert.AreEqual(1,u.Stats.Evades);
            Assert.AreEqual(1,u.Meter);
            Assert.AreEqual(34+f.Rules.dodgeBonus,u.BonusUntil);
            Send(f,seat,new Order(Act.Step,0,1));
            Until(f,47);Send(f,seat,Gun);
            Until(f,81);
            Assert.AreEqual(2,u.Stats.Hits);
            Assert.AreEqual(1,u.Stats.Earned);
            Assert.AreEqual(0,u.BonusUntil);
        }

        [TestCase(0,130,3,1)][TestCase(1,130,3,1)]
        [TestCase(0,129,17,2)][TestCase(1,129,17,2)]
        public void RiftSeesEarlierReservationsAndNeverBlocksTheLanding(int seat,int moveAt,int mask,int count)
        {
            var f=Match();
            for(int i=1;i<=130;i++)
            {
                Order a=i is 1 or 43 or 85?Gun:i==130?new Order(Act.Left):default;
                Send(f,seat,a,i==moveAt?Up:default);
            }
            Assert.AreEqual(1,f.Pending.Count);
            Assert.AreEqual(mask,f.Pending[0].Mask);
            Until(f,178);
            Assert.AreEqual(1,f.Units[1-seat].Cell);
            Assert.AreEqual(count,f.Walls.Count);
            foreach(var wall in f.Walls)
            {
                Assert.AreEqual(1-seat,wall.Side);
                Assert.AreNotEqual(1,wall.Cell);
            }
        }
    }
}
