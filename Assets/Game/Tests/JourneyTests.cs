using System.Linq;
using Neon.Pulse;
using NUnit.Framework;
using UnityEngine;

namespace Neon.Tests
{
    public sealed class JourneyTests
    {
        CombatBook book;
        [SetUp] public void Setup()
        {
            book=ScriptableObject.CreateInstance<CombatBook>();
            SignalDefaults.Populate(book);
        }
        [TearDown] public void Cleanup()=>Object.DestroyImmediate(book);

        static void Clear(Journey j)
        {
            Assert.AreEqual(Node.Briefing,j.Node);
            var f=j.Launch();
            for(int i=0;i<8000&&!f.Ended;i++)
            {
                var target=f.Units.First(v=>v.Side==1&&v.Alive);
                int direction=Board.Y(target.Cell)-Board.Y(f.A.Cell);
                j.Play(f.A.Moving?default:direction==0?new Order(Act.Shot):new Order(Act.Step,0,direction));
            }
            Assert.AreEqual(0,f.Winner,$"stage {j.Sector} hero {f.A.Cell} HP {f.A.Hp} ticks {f.Tick}, opponents "+string.Join("/",f.Units.Skip(1).Select(x=>x.Cell+" @ "+x.Hp)));
            var replay=j.Rebuild(j.Tape.Count);
            Assert.AreEqual(f.Winner,replay.Winner);
            Assert.AreEqual(f.A.Hp,replay.A.Hp);
            Assert.AreEqual(f.A.Sp,replay.A.Sp);
            Assert.AreEqual(f.Tick,replay.Tick);
        }

        [TestCase(true, true, 780)]
        [TestCase(false, true, 780)]
        [TestCase(false, false, 780)]
        [TestCase(true, false, 772)]
        [TestCase(false, true, 792)]
        public void RepairForecastMatchesEntranceWithoutSpending(bool danger,bool pay,int hp)
        {
            book.feel.health=800;
            var j=new Journey(book,456);
            Clear(j);j.Take(-1);j.Choose(false);
            Clear(j);j.Take(-1);
            j.Life=hp;
            int original=j.Money;
            var preview=new RoutePreview(j,danger);
            Assert.AreEqual(original,j.Money);
            Assert.AreEqual(hp,j.Life);
            if(!danger&&hp>=j.Max-j.Settings.normalHeal)Assert.AreEqual(0,preview.Gain);
            if(pay)Assert.True(j.Repair());
            j.Leave();j.Choose(danger);
            Assert.AreEqual(pay?preview.WithRepair:preview.WithoutRepair,j.Launch().A.Hp);
        }

        [TestCase(true)]
        [TestCase(false)]
        public void FourEncountersPreserveUnlocksAndExactReplays(bool risk)
        {
            book.feel.health=800;
            var j=new Journey(book,456);
            Assert.AreEqual("volta",j.Opening(0).id);
            j.Reverse();Assert.AreEqual("guard",j.Opening(0).id);
            for(int i=0;i<3;i++)
            {
                Clear(j);
                Assert.AreEqual(Node.Spoils,j.Node);
                Assert.AreEqual(3,j.Offers.Count);Assert.AreEqual(3,j.Offers.Distinct().Count());
                Assert.IsFalse(j.Offers.Any(j.Deck.Contains));
                Assert.IsTrue(j.Take(i));Assert.IsFalse(j.Take(i));
                if(i==1)
                {
                    Assert.AreEqual(Node.Shop,j.Node);
                    Assert.IsTrue(j.Upgrade(0));Assert.IsFalse(j.Upgrade(0));
                    j.Leave();
                }
                Assert.AreEqual(Node.Route,j.Node);j.Choose(risk);
                Assert.IsTrue(j.Opening(0).cost<=1||j.Opening(1).cost<=1);
            }
            Assert.AreEqual(risk?7:0,j.Charms);
            Clear(j);Assert.AreEqual(Node.Complete,j.Node);Assert.AreEqual(9,j.Deck.Count);
            Assert.AreEqual(6,book.deck.Count);Assert.AreEqual(4,j.Battles);
        }
        [Test] public void DeathRecapKeepsInitialSeedAndPlayerChoices()
        {
            var j=new Journey(book,6789);
            var f=j.Launch();
            while(!f.Ended&&f.Tick<9000)j.Play(default);
            Assert.AreEqual(Node.Lost,j.Node);
            var end=j.Rebuild(f.Tick);
            Assert.AreEqual(1,end.Winner);
            Assert.AreEqual(f.A.Stats.Lost,end.A.Stats.Lost);
            Assert.AreEqual(120,j.Rebuild().A.Hp);
        }
        [Test] public void ChoicesAndPricesAreAtomic()
        {
            var j=new Journey(book,222);
            Clear(j);
            int money=j.Money;
            Assert.IsFalse(j.Take(100));Assert.IsFalse(j.Upgrade(0));
            Assert.AreEqual(money,j.Money);
            j.Take(-1);j.Choose(false);
            Clear(j);j.Take(-1);
            Assert.IsTrue(j.Remove(1));
            Assert.AreEqual(36,j.Money);Assert.IsFalse(j.Remove(0));
            Assert.IsFalse(j.Upgrade(0));Assert.AreEqual(5,j.Deck.Count);
        }
    }
}
