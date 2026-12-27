using Neon.Pulse;
using NUnit.Framework;
using UnityEngine;

namespace Neon.Tests
{
    // Pure event-stream fixtures. The two-process LinkProbe tests the actual
    // result -> recovery index -> replay and seek integration with these semantics.
    public sealed class ReplayRecoveryTests
    {
        CombatBook book;
        [SetUp] public void Setup()
        {
            book = ScriptableObject.CreateInstance<CombatBook>();
            SignalDefaults.Populate(book);
        }
        [TearDown] public void Cleanup() => Object.DestroyImmediate(book);

        Fight Round()
        {
            var f = new Fight(book, 71, true);
            f.AddHero(0, 9); f.AddHero(1, 9);
            return f;
        }

        static void Advance(Fight f, int guard)
        {
            int tick = f.Tick + 1;
            var a = tick == 1 ? Act.Shot : tick == 96 ? Act.Left : Act.Idle;
            var b = tick == guard ? Act.Guard : tick == 52 ? Act.Shot : Act.Idle;
            f.Step(new Order(a), new Order(b));
        }

        [TestCase(0)]
        [TestCase(1)]
        public void MissingMiddleDespiteMatchingFinalTick(int side)
        {
            var live = Round();
            var expected = new ReplayMoments(side);
            var partial = new ReplayMoments(side);
            while (live.Tick < 165)
            {
                Advance(live, 27);
                expected.Record(live);
                if (live.Tick < 24 || live.Tick > 90) partial.Record(live);
            }
            Assert.AreEqual(expected.LastRecordedTick, partial.LastRecordedTick);
            Assert.IsFalse(partial.TryAt(34, out _));
            Assert.IsFalse(partial.TryAt(85, out _));
            Assert.IsTrue(partial.TryAt(150, out _));

            var copy = Round();
            int hp = live.B.Hp;
            partial.Reset(side);
            while (copy.Tick < live.Tick) { Advance(copy, 27); partial.Record(copy); }
            Assert.AreEqual(expected.Count, partial.Count);
            Assert.AreEqual(34, partial.PreviousTick(85));
            Assert.AreEqual(150, partial.NextTick(85));
            Assert.IsTrue(partial.TryAt(34, out var guard));
            Assert.AreEqual(ReplayGuard.Perfect, guard.Guard);
            Assert.AreEqual(7, guard.Value);
            Assert.AreEqual(side == 1, guard.IsLocal);
            Assert.IsTrue(partial.TryAt(85, out var hurt));
            Assert.AreEqual(side == 0, hurt.IsLocal);
            Assert.AreEqual(6, hurt.Value);
            for (int i = 0; i < partial.Count; i++) Assert.AreEqual(expected[i], partial[i]);
            Assert.AreEqual(hp, live.B.Hp);
            Assert.AreEqual(165, live.Tick);
        }

        [Test]
        public void AGapCanChangeTheGuardHintWithoutChangingMarkerCount()
        {
            var live = Round();
            var partial = new ReplayMoments(1);
            while (live.Tick < 34)
            {
                Advance(live, 8);
                if (live.Tick < 30 || live.Tick > 33) partial.Record(live);
            }
            Assert.AreEqual(1, partial.Count);
            Assert.AreNotEqual(ReplayGuard.Expired, partial[0].Guard);
            var copy = Round();
            partial.Reset(1);
            while (copy.Tick < live.Tick) { Advance(copy, 8); partial.Record(copy); }
            Assert.AreEqual(1, partial.Count);
            Assert.AreEqual(ReplayGuard.Expired, partial[0].Guard);
            StringAssert.Contains("2 刻", partial[0].Hint);
        }
    }
}
