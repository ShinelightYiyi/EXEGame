using System;
using Neon.Pulse;
using NUnit.Framework;
using UnityEngine;

namespace Neon.Tests
{
    public sealed class ReplayMomentsTests
    {
        CombatBook book;

        [SetUp]
        public void Setup()
        {
            book = ScriptableObject.CreateInstance<CombatBook>();
            SignalDefaults.Populate(book);
        }

        [TearDown]
        public void Cleanup() => UnityEngine.Object.DestroyImmediate(book);

        Fight Pair(bool training = false)
        {
            var f = new Fight(book, 17, !training, training);
            f.AddHero(0, 5);
            f.AddHero(1, 5);
            return f;
        }

        static void Step(Fight f, ReplayMoments index, Act a = Act.Idle, Act b = Act.Idle)
        {
            var left = new Order(a);
            var right = new Order(b);
            f.Step(left, right);
            index.Record(f, left, right);
        }

        [TestCase(26, PulseEvent.Damage, ReplayGuard.Expired, 6)]
        [TestCase(24, PulseEvent.Damage, ReplayGuard.Expired, 6)]
        [TestCase(23, PulseEvent.Damage, ReplayGuard.Reduced, 2)]
        [TestCase(12, PulseEvent.Damage, ReplayGuard.Reduced, 2)]
        [TestCase(11, PulseEvent.Perfect, ReplayGuard.Perfect, 11)]
        [TestCase(0, PulseEvent.Perfect, ReplayGuard.Perfect, 0)]
        public void ActualGuardWindows(int lead, PulseEvent kind, ReplayGuard guard, int value)
        {
            var f = Pair();
            var moments = new ReplayMoments(1);
            for (int t = 1; t <= 34; t++)
                Step(f, moments, t == 1 ? Act.Shot : Act.Idle, t == 34 - lead ? Act.Guard : Act.Idle);
            Assert.AreEqual(1, moments.Count);
            Assert.IsTrue(moments.TryAt(34, out var hit));
            Assert.AreEqual(kind, hit.Kind);
            Assert.AreEqual(guard, hit.Guard);
            Assert.AreEqual(value, hit.Value);
            Assert.AreEqual(1, hit.UnitId);
            Assert.IsTrue(hit.IsLocal);
            Assert.IsNotEmpty(hit.Hint);
        }

        [Test]
        public void OnlyAuthoritativeOrdersExplainRefusal()
        {
            var f = Pair();
            var actual = new ReplayMoments(1);
            var observed = new ReplayMoments(1);
            for (int t = 1; t <= 34; t++)
            {
                Step(f, actual, t == 1 ? Act.Shot : Act.Idle,
                    t == 10 ? Act.Shot : t == 32 ? Act.Guard : Act.Idle);
                observed.Record(f);
            }
            Assert.AreEqual(ReplayGuard.Recovering, actual[0].Guard);
            StringAssert.Contains("2 刻前", actual[0].Hint);
            StringAssert.Contains("动作未结束", actual[0].Hint);
            Assert.AreEqual("命中时格挡未就绪", observed[0].Hint);
            Assert.AreEqual(0, f.B.Stats.Perfect);
        }

        [TestCase(false, ReplayGuard.Moving)]
        [TestCase(true, ReplayGuard.Stunned)]
        public void DistinctDefenseRestrictions(bool stun, ReplayGuard expected)
        {
            var f = Pair();
            var moments = new ReplayMoments(1);
            for (int t = 1; t <= 34; t++)
            {
                if (stun && t == 29) f.B.StunUntil = 38;
                var a = new Order(t == 1 ? Act.Shot : Act.Idle);
                var b = !stun && t == 29 ? new Order(Act.Step, 1) :
                    t == 34 ? new Order(Act.Guard) : default;
                f.Step(a, b);
                moments.Record(f, a, b);
            }
            Assert.AreEqual(expected, moments[0].Guard);
            StringAssert.Contains("未生效", moments[0].Hint);
        }

        [Test]
        public void FullAbsorptionIsNotAnInjury()
        {
            var f = Pair();
            var moments = new ReplayMoments(1);
            Step(f, moments, Act.Shot, Act.Right);
            while (f.Tick < 34) Step(f, moments);
            Assert.AreEqual(f.B.Max, f.B.Hp);
            Assert.IsTrue(f.Events.Exists(e => e.Kind == PulseEvent.Damage && e.Value < 0));
            Assert.AreEqual(0, moments.Count);
        }

        [Test]
        public void SimultaneousWhiteAndRedKeepTheirOwnOutcome()
        {
            book.Find("volta").beats.Insert(0, new Beat { kind = AttackKind.Red, tick = 54,
                aim = Aim.Row, effect = Effect.Damage, power = 7, group = 2 });
            var f = Pair();
            var moments = new ReplayMoments(1);
            for (int t = 1; t <= 55; t++)
                Step(f, moments, t == 1 ? Act.Left : Act.Idle, t == 55 ? Act.Guard : Act.Idle);
            Assert.AreEqual(2, moments.Count);
            Assert.AreEqual(ReplayGuard.Perfect, moments[0].Guard);
            Assert.AreEqual(ReplayGuard.White, moments[1].Guard);
            Assert.AreEqual(10, moments[1].Value);
            Assert.IsTrue(moments.TryAt(55, out var selected));
            Assert.AreEqual(PulseEvent.Perfect, selected.Kind);
            Assert.AreEqual(-1, moments.NextTick(55));
            Assert.AreEqual(-1, moments.PreviousTick(55));
        }

        [Test]
        public void AConsumedGuardDoesNotExpireTwice()
        {
            var skill = book.Find("volta");
            skill.beats.Clear();
            for (int i = 0; i < 2; i++)
                skill.beats.Add(new Beat { kind = AttackKind.Red, tick = 10 + 29 * i, aim = Aim.Row,
                    effect = Effect.Damage, power = 7, group = i + 1 });
            var f = Pair();
            var moments = new ReplayMoments(1);
            for (int t = 1; t <= 40; t++)
                Step(f, moments, t == 1 ? Act.Left : Act.Idle, t == 11 ? Act.Guard : Act.Idle);
            Assert.AreEqual(ReplayGuard.Perfect, moments[0].Guard);
            Assert.AreEqual(ReplayGuard.Unprotected, moments[1].Guard);
        }

        [Test]
        public void BothSidesSeeTheirOwnKnockoutInATrade()
        {
            var f = Pair();
            f.A.Hp = f.B.Hp = 1;
            var left = new ReplayMoments(0);
            var right = new ReplayMoments(1);
            for (int t = 1; t <= 34; t++)
            {
                var action = t == 1 ? Act.Shot : Act.Idle;
                Step(f, left, action, action);
                right.Record(f);
            }
            Assert.AreEqual(2, f.Winner);
            Assert.AreEqual(4, left.Count);
            Assert.IsTrue(left.TryAt(34, out var a));
            Assert.IsTrue(right.TryAt(34, out var b));
            Assert.IsTrue(a.IsLocal && b.IsLocal);
            Assert.AreEqual(PulseEvent.Drop, a.Kind);
            Assert.AreEqual(PulseEvent.Drop, b.Kind);
            Assert.AreEqual(0, a.Side);
            Assert.AreEqual(1, b.Side);
        }

        [Test]
        public void ReplayingAndSeekingDoNotReplaceTheOriginalTimeline()
        {
            var moments = new ReplayMoments(1);
            var f = Pair();
            f.A.Fuel = f.Rules.ultMax;
            f.B.Hp = 40;
            Step(f, moments, Act.Finish);
            while (!f.Ended && f.Tick < 110) Step(f, moments);
            Assert.AreEqual(109, f.Tick);
            Assert.AreEqual(4, moments.Count);
            Assert.IsFalse(moments.TryAtOrBefore(0, out _));
            Assert.IsTrue(moments.TryAt(1, out var ult));
            Assert.AreEqual(PulseEvent.Cast, ult.Kind);
            Assert.IsFalse(ult.IsLocal);
            Assert.AreEqual(61, moments.NextTick(1));
            Assert.AreEqual(61, moments.PreviousTick(109));
            Assert.AreEqual(109, moments.NextTick(61));
            Assert.IsFalse(moments.TryAt(108, out _));
            Assert.IsTrue(moments.TryAtOrBefore(108, out var red));
            Assert.AreEqual(AttackKind.Red, red.Attack);
            Assert.IsTrue(moments.TryAtOrBefore(int.MaxValue, out var end));
            Assert.AreEqual(PulseEvent.Drop, end.Kind);
            Assert.AreEqual(ReplayGuard.White, end.Guard);
            StringAssert.Contains("白刃", end.Hint);
            moments.Record(f);
            for (int pass = 0; pass < 2; pass++)
            {
                var other = Pair();
                for (int t = 1; t <= 109; t++) Step(other, moments, t == 1 ? Act.Shot : Act.Idle);
            }
            Assert.AreEqual(4, moments.Count);
            Assert.AreEqual(109, moments.LastRecordedTick);
            Assert.AreEqual(end.Label, moments[3].Label);
            Assert.AreEqual(end.Hint, moments[3].Hint);
        }

        [Test]
        public void EnemyIdentifiersAreNotPlayerSides()
        {
            var f = new Fight(book, 17);
            f.AddHero(0, 5);
            f.AddEnemy(0, 5);
            f.AddEnemy(1, 6);
            var moments = new ReplayMoments();
            Step(f, moments, Act.Shot);
            while (f.Tick < 34) Step(f, moments);
            Assert.AreEqual(2, moments.Count);
            Assert.AreEqual(1, moments[0].UnitId);
            Assert.AreEqual(2, moments[1].UnitId);
            Assert.AreEqual(1, moments[1].Side);
            Assert.IsFalse(moments[0].IsLocal || moments[1].IsLocal);
            Assert.AreEqual(ReplayGuard.None, moments[1].Guard);
        }

        [Test]
        public void PracticeIsBoundedAndResetForAnotherPerspective()
        {
            var f = Pair(true);
            var moments = new ReplayMoments(1, 2);
            for (int t = 1; t <= 118; t++) Step(f, moments, (t - 1) % 42 == 0 ? Act.Shot : Act.Idle);
            Assert.AreEqual(f.B.Max, f.B.Hp);
            Assert.AreEqual(2, moments.Count);
            Assert.IsTrue(moments.Truncated);
            Assert.AreEqual(76, moments.NextTick(-1));
            Assert.AreEqual(118, moments.PreviousTick(int.MaxValue));
            StringAssert.Contains("模拟", moments[0].Label);
            Assert.Throws<ArgumentOutOfRangeException>(() => { _ = moments[2]; });
            moments.Reset();
            Assert.IsFalse(moments.Truncated);
            Assert.AreEqual(0, moments.Count);
            Assert.AreEqual(-1, moments.NextTick(-1));
            Assert.Throws<ArgumentOutOfRangeException>(() => new ReplayMoments(2));
            Assert.Throws<ArgumentOutOfRangeException>(() => new ReplayMoments(0, 0));
            Assert.Throws<ArgumentOutOfRangeException>(() => new ReplayMoments(0, ReplayMoments.MaxCapacity + 1));
        }
    }
}
