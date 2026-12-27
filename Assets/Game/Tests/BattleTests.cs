using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace Neon.Tests
{
    // All fixtures are transient. No changes to the authored CombatBook or player preferences.
    public sealed class BattleTests
    {
        CombatBook book;
        const float Dt = 1f / 120;

        [SetUp]
        public void SetUp()
        {
            book = ScriptableObject.CreateInstance<CombatBook>();
            BookDefaults.Populate(book);
        }

        [TearDown]
        public void TearDown() => UnityEngine.Object.DestroyImmediate(book);

        static void Advance(Battle battle, int frames)
        {
            for (int i = 0; i < frames; i++) battle.Tick(Dt);
        }

        [Test]
        public void Board_OrthogonalStepsStayOnBoard_AndMasksDoNotWrap()
        {
            Assert.That(Board.Has(-1, -1), Is.False);
            Assert.That(Board.Has(-1, 16), Is.False);
            for (int i = 0; i < 16; i++)
            {
                int x = i % 4, y = i / 4;
                Assert.That(Board.At(x, y), Is.EqualTo(i));
                Assert.That(Board.Step(i, 1, 0), Is.EqualTo(x == 3 ? i : i + 1));
                Assert.That(Board.Step(i, -1, 0), Is.EqualTo(x == 0 ? i : i - 1));
                Assert.That(Board.Step(i, 0, 1), Is.EqualTo(y == 3 ? i : i + 4));
                Assert.That(Board.Step(i, 0, -1), Is.EqualTo(y == 0 ? i : i - 4));
                int cross = Board.Cross(i);
                for (int j = 0; j < 16; j++)
                {
                    int d = Math.Abs(x - j % 4) + Math.Abs(y - j / 4);
                    Assert.That(Board.Dist(i, j), Is.EqualTo(d));
                    Assert.That(Board.Has(cross, j), Is.EqualTo(d <= 1));
                    Assert.That(Board.Has(Board.Row(i), j), Is.EqualTo(y == j / 4));
                    Assert.That(Board.Has(Board.Col(i), j), Is.EqualTo(x == j % 4));
                }
            }
        }

        [Test]
        public void Deck_RequiresTwoValidCards_AndTreatsDuplicateEntriesAsSeparateCopies()
        {
            book.deck = new List<string> { "missing", "arc" };
            Assert.Throws<ArgumentException>(() => new Run(book));
            book.deck.Add("arc");
            var run = new Run(book);
            Assert.That(run.Deck.Count, Is.EqualTo(2));
            var first = run.Deck[0];
            var second = run.Deck[1];
            Assert.That(first, Is.Not.SameAs(second));
            Assert.That(first.Data, Is.SameAs(second.Data));
            first.Upgraded = true;
            Assert.That(first.Scale(33), Is.EqualTo(50));
            Assert.That(second.Scale(33), Is.EqualTo(33));
            Assert.That(book.Find("arc").beats[0].power, Is.EqualTo(33));
        }

        [Test]
        public void Movement_SingleStepBlockedByHazards_DashCanCross_AndStopsAtWall()
        {
            var b = new Run(book, 17, true).Battle;
            Assert.That(b.Player, Is.EqualTo(9));
            b.Input(ActionKey.Move, 1, 1);
            b.Input(ActionKey.Move, 2);
            Assert.That(b.Player, Is.EqualTo(9));
            b.HostileFloor[10] = 1;
            b.Input(ActionKey.Move, 1);
            Assert.That(b.Player, Is.EqualTo(9));
            b.Input(ActionKey.Dash, 1);
            Assert.That(b.Player, Is.EqualTo(11));
            Assert.That(b.DashLeft, Is.GreaterThan(0));
            Assert.That(b.Invincible, Is.GreaterThan(0));
            Advance(b, 30);
            b.Input(ActionKey.Dash, -1);
            Advance(b, 30);
            Assert.That(b.Player, Is.EqualTo(11), "Cooldown must outlast buffered dash");
            b.Input(ActionKey.Move, 1);
            Assert.That(b.Player, Is.EqualTo(11));
            Advance(b, 75);
            Assert.That(b.DashLeft, Is.Zero);
            b.Input(ActionKey.Dash, 1);
            Assert.That(b.Player, Is.EqualTo(11));
            Assert.That(b.Invincible, Is.GreaterThan(0), "Dashing at a wall still dodges");
        }

        [Test]
        public void RepeatMove_HeldDirectionDoesNotReplaceBufferedCast()
        {
            var b = new Run(book, 1, true).Battle;
            b.Input(ActionKey.Move, 0, -1);
            int afterPress = b.Player;
            b.Input(ActionKey.Blade);
            Advance(b, 12); // At 100 ms the slash still owns the action lock.
            b.Input(ActionKey.CastA);
            Advance(b, 6); // First 150 ms key repeat just precedes the 155 ms cancel window.
            Assert.That(b.Run.Casts, Is.Zero);
            Assert.That(b.RepeatMove(0, -1), Is.False);
            Advance(b, 6);
            Assert.That(b.Casting, Is.SameAs(book.Find("arc")));
            Advance(b, 60);
            Assert.That(b.Run.Casts, Is.EqualTo(1));
            Assert.That(b.Player, Is.EqualTo(afterPress), "A blocked repeat must not queue a delayed step");
            Assert.That(b.RepeatMove(0, -1), Is.True);
            Assert.That(b.Player, Is.EqualTo(afterPress - 4));
        }

        [Test]
        public void RepeatMove_WhenStepIsLegal_ExplicitBufferedDashStillHasPriority()
        {
            var b = new Run(book, 1, true).Battle;
            b.DashLeft = .08f;
            b.Input(ActionKey.Dash, 1);
            Assert.That(b.RepeatMove(0, -1), Is.False);
            Advance(b, 15);
            Assert.That(b.Player, Is.EqualTo(11));
            Assert.That(b.Pose, Is.EqualTo(Motion.Dash));
            Assert.That(b.Events.Exists(e => e.Kind == Signal.Step), Is.False);
        }

        Battle LethalFirstHit(Skill skill)
        {
            // Use a real fight. Training dummies immediately respawn on lethal damage.
            var b = new Run(book, 17).Battle;
            b.Foes[0].Hp = 1;
            b.Foes[1].Cell = Board.At(3, Board.Y(b.Player));
            b.Hand[0] = new Card(skill);
            b.Input(ActionKey.CastA);
            return b;
        }

        [Test]
        public void Timeline_KillingHitDoesNotRedirectSimultaneousMarkOrStun()
        {
            foreach (string id in new[] { "tag", "jolt" })
            {
                var b = LethalFirstHit(book.Find(id));
                var front = b.Foes[0];
                var rear = b.Foes[1];
                Advance(b, 30);
                Assert.That(front.Alive, Is.False, id);
                Assert.That(rear.Hp, Is.EqualTo(rear.MaxHp), id);
                Assert.That(rear.Mark, Is.Zero, id);
                Assert.That(rear.Stun, Is.Zero, id);
                var events = b.Events.FindAll(e => e.Kind == Signal.Skill);
                Assert.That(events.Count, Is.EqualTo(2), id);
                Assert.That(events[0].Area, Is.EqualTo(1 << front.Cell), id);
                Assert.That(events[1].Area, Is.EqualTo(events[0].Area), id);
            }
        }

        [Test]
        public void Timeline_SameTimeDamageStaysLocked_NextTimestampRetargetsWithinOneTick()
        {
            book.feel.hitStop = 0;
            foreach (Aim aim in new[] { Aim.First, Aim.Nearest })
            {
                // Both timestamps fall in the seventh 120 Hz step. Only the last hit can retarget.
                var skill = new Skill
                {
                    cost = 0,
                    beats = new List<Beat>
                    {
                        new Beat { time = .051f, aim = aim, effect = Effect.Damage, power = 5 },
                        new Beat { time = .051f, aim = aim, effect = Effect.Damage, power = 50 },
                        new Beat { time = .053f, aim = aim, effect = Effect.Damage, power = 7 }
                    }
                };
                var b = LethalFirstHit(skill);
                Advance(b, 6);
                Assert.That(b.Run.TotalDamage, Is.Zero);
                Advance(b, 1);
                var events = b.Events.FindAll(e => e.Kind == Signal.Skill);
                Assert.That(events.Count, Is.EqualTo(3));
                Assert.That(events[0].Area, Is.EqualTo(1 << b.Foes[0].Cell));
                Assert.That(events[1].Area, Is.EqualTo(events[0].Area));
                Assert.That(events[2].Area, Is.EqualTo(1 << b.Foes[1].Cell));
                Assert.That(b.Foes[1].Hp, Is.EqualTo(b.Foes[1].MaxHp - 7));
                Assert.That(b.Run.TotalDamage, Is.EqualTo(8));
            }
        }

        [Test]
        public void Slash_WindupLocksMovement_ThenQueuedStepCancelsRecovery()
        {
            book.feel.hitStop = 0;
            var run = new Run(book, 9, true);
            var b = run.Battle;
            int origin = b.Player;
            b.Input(ActionKey.Blade);
            Advance(b, 6); // 50 ms, before 78 ms windup
            b.Input(ActionKey.Move, 1);
            Assert.That(b.Player, Is.EqualTo(origin));
            Assert.That(run.Slashes, Is.Zero);
            Advance(b, 7); // hit registered, cancel window not yet open
            Assert.That(run.Slashes, Is.EqualTo(1));
            Assert.That(b.Player, Is.EqualTo(origin));
            Assert.That(b.Pose, Is.EqualTo(Motion.Slash1));
            Advance(b, 9); // 183 ms, between cancel and recovery
            Assert.That(b.Player, Is.EqualTo(origin + 1));
            Assert.That(b.Pose, Is.EqualTo(Motion.Step));
            Advance(b, 50);
            Assert.That(run.Slashes, Is.EqualTo(1));
        }

        [Test]
        public void Slash_ThirdFrontStrikeHitsAdjacentRows_ThenComboExpires()
        {
            book.feel.hitStop = 0;
            var b = new Run(book, 2, true).Battle;
            b.Input(ActionKey.Move, 1);
            Advance(b, 20);
            for (int i = 1; i <= 3; i++)
            {
                b.Input(ActionKey.Blade);
                Advance(b, 25);
                Assert.That(b.Combo, Is.EqualTo(i));
            }
            var strikes = b.Events.FindAll(e => e.Kind == Signal.Blade);
            Assert.That(strikes.Count, Is.EqualTo(3));
            Assert.That(strikes[0].Area, Is.EqualTo(0x0F00));
            Assert.That(strikes[1].Area, Is.EqualTo(0x0F00));
            Assert.That(strikes[2].Area, Is.EqualTo(0xFFF0));
            Advance(b, 90);
            Assert.That(b.Combo, Is.Zero);
            b.Input(ActionKey.Blade);
            Assert.That(b.Combo, Is.EqualTo(1));
        }

        [Test]
        public void Tick_InvalidDurationIsIgnored_LargeFrameMatchesSmallSteps()
        {
            var a = new Run(book, 7, true).Battle;
            var b = new Run(book, 7, true).Battle;
            a.Tick(0);
            a.Tick(float.NaN);
            a.Tick(float.PositiveInfinity);
            a.Tick(-1);
            Assert.That(a.Clock, Is.Zero);
            a.Input(ActionKey.CastA);
            b.Input(ActionKey.CastA);
            a.Tick(.3f);
            Advance(b, 36);
            Assert.That(a.Run.TotalDamage, Is.GreaterThan(0));
            Assert.That(a.Run.TotalDamage, Is.EqualTo(b.Run.TotalDamage));
            Assert.That(a.Clock, Is.EqualTo(b.Clock).Within(.0001f));
            Assert.That(a.Energy, Is.EqualTo(b.Energy).Within(.0001f));
        }

        // Keep transaction tests isolated from combat balance. Use a temporary all-target
        // card through the ordinary input path to reach the reward screen.
        Run ToLoot()
        {
            var wipe = new Skill
            {
                id = "test_wipe", cost = 0,
                beats = new List<Beat> { new Beat { aim = Aim.All, effect = Effect.Damage, power = 5000 } }
            };
            book.skills.Add(wipe);
            book.deck = new List<string> { wipe.id, wipe.id, wipe.id };
            var run = new Run(book, 101);
            ClearForTransaction(run);
            return run;
        }

        static void ClearForTransaction(Run run)
        {
            var b = run.Battle;
            b.Input(b.Hand[0].Data.id == "test_wipe" ? ActionKey.CastA : ActionKey.CastB);
            Advance(b, 150);
            Assert.That(run.Stage, Is.EqualTo(Stage.Loot));
        }

        Run ToWorkshop(bool elite)
        {
            var run = ToLoot();
            run.Take(-1);
            run.Choose(elite);
            ClearForTransaction(run);
            run.Take(-1);
            Assert.That(run.Stage, Is.EqualTo(Stage.Workshop));
            return run;
        }

        [Test]
        public void Rewards_OfferThreeOptions_AddOneCopy_AndEliteDropsAdvertisedRelic()
        {
            var run = ToLoot();
            Assert.That(run.Credits, Is.EqualTo(30));
            Assert.That(run.Offers.Count, Is.EqualTo(3));
            Assert.That(new HashSet<Skill>(run.Offers).Count, Is.EqualTo(3));
            run.Take(3);
            Assert.That(run.Stage, Is.EqualTo(Stage.Loot));
            var picked = run.Offers[1];
            run.Take(1);
            Assert.That(run.Stage, Is.EqualTo(Stage.Fork));
            Assert.That(run.Deck.Count, Is.EqualTo(4));
            Assert.That(run.Deck[3].Data, Is.SameAs(picked));
            Assert.That(book.deck.Count, Is.EqualTo(3));
            var prize = run.Prize;
            run.Choose(true);
            ClearForTransaction(run);
            Assert.That(run.Credits, Is.EqualTo(78));
            Assert.That(run.Has(prize), Is.True);
            run.Hp = 1;
            run.Take(-1);
            Assert.That(run.Hp, Is.EqualTo(17));
            run.LeaveShop();
            Assert.That(run.Prize, Is.Not.EqualTo(prize));
            run.Choose(false);
            Assert.That(run.Hp, Is.EqualTo(39));
        }

        [Test]
        public void Shop_UpgradeAndRemoveAreLocal_InsufficientFundsNeverCharge()
        {
            var run = ToWorkshop(true);
            Assert.That(run.Credits, Is.EqualTo(78));
            int original = run.Deck[0].Data.beats[0].power;
            Assert.That(run.Buy(Service.Upgrade, -1), Is.False);
            Assert.That(run.Buy(Service.Upgrade, 0), Is.True);
            Assert.That(run.Buy(Service.Upgrade, 0), Is.False);
            Assert.That(run.Credits, Is.EqualTo(40));
            Assert.That(run.Deck[0].Scale(original), Is.EqualTo(7500));
            Assert.That(run.Deck[1].Scale(original), Is.EqualTo(5000));
            Assert.That(run.Buy(Service.Remove, 1), Is.True);
            Assert.That(run.Deck.Count, Is.EqualTo(2));
            Assert.That(run.Credits, Is.EqualTo(16));
            Assert.That(run.Buy(Service.Upgrade, 1), Is.False);
            Assert.That(run.Credits, Is.EqualTo(16));
            var fresh = new Run(book, 101);
            Assert.That(fresh.Deck.Count, Is.EqualTo(3));
            Assert.That(fresh.Deck[0].Upgraded, Is.False);
            Assert.That(book.Find("test_wipe").beats[0].power, Is.EqualTo(original));
        }

        [Test]
        public void Shop_RepairClampsAtMaximum_AndRemovalNeverLeavesOneCard()
        {
            var run = ToWorkshop(false);
            Assert.That(run.Credits, Is.EqualTo(60));
            Assert.That(run.Buy(Service.Repair), Is.False);
            Assert.That(run.Buy(Service.Remove, 2), Is.True);
            Assert.That(run.Buy(Service.Remove, 1), Is.False);
            run.Hp -= 10;
            Assert.That(run.Buy(Service.Repair), Is.True);
            Assert.That(run.Hp, Is.EqualTo(run.MaxHp));
            Assert.That(run.Credits, Is.EqualTo(14));
            run.LeaveShop();
            Assert.That(run.Buy(Service.Remove, 0), Is.False);
        }

        [Test]
        public void Shop_OverclockAddsCapacitorWithoutEditingEnergyRegen()
        {
            float regen = book.feel.energyRegen;
            var run = ToWorkshop(false);
            Assert.That(run.Buy(Service.Overclock), Is.True);
            Assert.That(run.Credits, Is.EqualTo(5));
            Assert.That(run.Has(Relic.Capacitor), Is.True);
            Assert.That(book.feel.energyRegen, Is.EqualTo(regen));
            run.LeaveShop();
            Assert.That(run.Prize, Is.Not.EqualTo(Relic.Capacitor));
            run.Choose(false);
            run.Battle.Energy = 0;
            Advance(run.Battle, 60);
            Assert.That(run.Battle.Energy, Is.EqualTo(.5f * 1.4f * regen).Within(.001f));
        }

        [Test]
        public void Defeat_IsTerminalWhenNoInputIsGiven()
        {
            var run = new Run(book, 31);
            var b = run.Battle;
            for (int i = 0; i < 120 * 90 && run.Stage == Stage.Battle; i++) b.Tick(Dt);
            Assert.That(run.Stage, Is.EqualTo(Stage.Defeat));
            Assert.That(run.Hp, Is.LessThanOrEqualTo(0));
            int player = b.Player, casts = run.Casts;
            float elapsed = run.Elapsed;
            b.Input(ActionKey.CastA);
            b.Input(ActionKey.Move, 1);
            b.Tick(1);
            Assert.That(b.Player, Is.EqualTo(player));
            Assert.That(run.Casts, Is.EqualTo(casts));
            Assert.That(run.Elapsed, Is.EqualTo(elapsed));
        }

        // The pilot reads the board and sends commands. It never changes HP, deck,
        // cooldowns or enemy state. Keep the budget finite even if a fight stalls.
        static void Pilot(Battle b, bool dodge, bool useCards)
        {
            int p = b.Player;
            Enemy nearest = null;
            float warning = float.MaxValue;
            foreach (var enemy in b.Foes)
            {
                if (!enemy.Alive) continue;
                if (Board.Has(enemy.Mask, p)) warning = Math.Min(warning, enemy.Left);
                if (nearest == null || Board.Dist(p, enemy.Cell) < Board.Dist(p, nearest.Cell))
                    nearest = enemy;
            }
            if (nearest == null || b.Cleared || b.Freeze > 0) return;
            if (dodge && warning < .38f && b.DashLeft <= 0)
            {
                if (warning <= .14f) b.Input(ActionKey.Dash, 1);
                return;
            }
            int dy = Math.Sign(Board.Y(nearest.Cell) - Board.Y(p));
            if (dy != 0 && b.Slide <= 0) b.Input(ActionKey.Move, 0, dy);
            else if (!b.Front && b.Slide <= 0) b.Input(ActionKey.Move, 1);
            else
            {
                for (int i = 0; useCards && i < 2; i++)
                {
                    var card = b.Hand[i];
                    if (card == null || b.Cost(card) > b.Energy) continue;
                    b.Input(i == 0 ? ActionKey.CastA : ActionKey.CastB);
                    return;
                }
                b.Input(ActionKey.Blade);
            }
        }

        Run Simulate(int seed, int interval, bool dodge, bool useCards)
        {
            var run = new Run(book, seed);
            int fights = 0;
            while (run.Stage == Stage.Battle && fights < 4)
            {
                var b = run.Battle;
                if (run.Index == 3)
                {
                    Assert.That(b.Foes.Count, Is.EqualTo(1));
                    Assert.That(b.Foes[0].Kind, Is.EqualTo(3));
                }
                for (int frame = 0; frame < 120 * 120 && run.Stage == Stage.Battle; frame++)
                {
                    if (frame % interval == 0) Pilot(b, dodge, useCards);
                    b.Tick(Dt);
                }
                fights++;
                Assert.That(run.Stage, Is.Not.EqualTo(Stage.Battle), "Timed out in " + run.Zone);
                if (run.Stage != Stage.Loot) break;
                run.Take(-1);
                if (run.Stage == Stage.Workshop)
                {
                    Assert.That(run.Buy(Service.Upgrade, 0), Is.True);
                    run.LeaveShop();
                }
                if (run.Index < 3)
                {
                    Assert.That(run.Stage, Is.EqualTo(Stage.Fork));
                    run.Choose(false);
                }
                Assert.That(run.Stage, Is.EqualTo(Stage.Battle));
            }
            return run;
        }

        [Test]
        public void DefaultRun_ThroughBothForksAndShop_DefeatsEnragedBossWithInputsOnly()
        {
            var run = Simulate(42, 6, true, true);
            Assert.That(run.Stage, Is.EqualTo(Stage.Victory));
            Assert.That(run.Index, Is.EqualTo(3));
            Assert.That(run.Battle.Events.Exists(e => e.Kind == Signal.Rage), Is.True);
            Assert.That(run.Kills, Is.EqualTo(8));
            Assert.That(run.Casts, Is.GreaterThan(0));
            Assert.That(run.Slashes, Is.GreaterThan(0));
            Assert.That(run.Perfects, Is.GreaterThan(0));
        }

        [Test, Explicit("Optional 144-run balance report. No win-rate threshold.")]
        public void BalanceReport()
        {
            const int count = 24;
            for (int mode = 0; mode < 3; mode++)
            foreach (int interval in new[] { 18, 36 })
            {
                bool dodge = mode != 0, cards = mode != 1;
                int wins = 0, bosses = 0;
                float hp = 0, seconds = 0, perfect = 0, slash = 0, casts = 0;
                for (int seed = 1; seed <= count; seed++)
                {
                    var run = Simulate(seed, interval, dodge, cards);
                    if (run.Index == 3) bosses++;
                    if (run.Stage == Stage.Victory) wins++;
                    hp += run.Hp;
                    seconds += run.Elapsed;
                    perfect += run.Perfects;
                    slash += run.Slashes;
                    casts += run.Casts;
                }
                Console.WriteLine($"dodge={dodge} cards={cards} ms={interval * 1000 / 120} " +
                    $"boss={bosses}/{count} wins={wins}/{count} hp={hp/count:F1} " +
                    $"sec={seconds/count:F1} perfect={perfect/count:F1} slash={slash/count:F1} cast={casts/count:F1}");
            }
        }


        [Test]
        public void Preview_ArcFiresExactlyOnItsTwoBeats_WithoutUsingHandOrEnergy()
        {
            book.feel.hitStop = 0; // Measure action time separately from visual hit-stop.
            var run = new Run(book, 11, true);
            var b = run.Battle;
            var first = b.Hand[0];
            var second = b.Hand[1];
            float energy = b.Energy;
            b.Preview(book.Find("arc"));
            Advance(b, 10);
            Assert.That(run.TotalDamage, Is.Zero, "Before 90 ms");
            Advance(b, 2);
            Assert.That(run.TotalDamage, Is.EqualTo(33));
            Advance(b, 12);
            Assert.That(run.TotalDamage, Is.EqualTo(33), "Before 210 ms");
            Advance(b, 3);
            Assert.That(run.TotalDamage, Is.EqualTo(69));
            Advance(b, 50);
            Assert.That(run.TotalDamage, Is.EqualTo(69));
            Assert.That(b.Energy, Is.EqualTo(energy));
            Assert.That(b.Hand[0], Is.SameAs(first));
            Assert.That(b.Hand[1], Is.SameAs(second));
            Assert.That(b.Spent, Is.Zero);
        }

        [Test]
        public void Rift_DamagesAndFracturesOnlyCentralColumns_ThenExpires()
        {
            book.feel.hitStop = 0;
            var b = new Run(book, 5, true).Battle;
            b.Foes.Clear();
            for (int i = 0; i < 16; i++) b.Foes.Add(new Enemy(0, i, 500, 99));
            b.Preview(book.Find("rift"));
            Advance(b, 23); // damage at 180 ms, terrain at 200 ms
            for (int i = 0; i < 16; i++)
            {
                bool middle = i % 4 == 1 || i % 4 == 2;
                Assert.That(b.Foes[i].Hp, Is.EqualTo(middle ? 400 : 500));
                Assert.That(b.Broken[i], Is.Zero);
            }
            Advance(b, 4);
            for (int i = 0; i < 16; i++)
                Assert.That(b.Broken[i] > 0, Is.EqualTo(i % 4 == 1 || i % 4 == 2));
            Advance(b, 610);
            Assert.That(Array.TrueForAll(b.Broken, f => f == 0), Is.True);
        }

        [Test]
        public void Cast_AffordabilityAndRefillAreAtomic_ManualShuffleDoesNotBlockMovement()
        {
            var run = new Run(book);
            var b = run.Battle;
            Assert.That(b.Hand[0].Data.id, Is.EqualTo("arc"));
            var held = b.Hand[0];
            var other = b.Hand[1];
            var next = b.Queue[0];
            b.Energy = 0;
            b.Input(ActionKey.CastA);
            Assert.That(b.Hand[0], Is.SameAs(held));
            Assert.That(run.Casts, Is.Zero);
            b.Energy = b.EnergyLimit;
            b.Input(ActionKey.CastA);
            Assert.That(run.Casts, Is.EqualTo(1));
            Assert.That(b.Energy, Is.EqualTo(b.EnergyLimit - held.Data.cost));
            Assert.That(b.Hand[0], Is.SameAs(next));
            Assert.That(b.Hand[1], Is.SameAs(other));
            Advance(b, 50);
            b.Input(ActionKey.Shuffle);
            Assert.That(b.ShuffleLeft, Is.GreaterThan(0));
            b.Input(ActionKey.CastB);
            Assert.That(run.Casts, Is.EqualTo(1));
            int before = b.Player;
            b.Input(ActionKey.Move, 1);
            Assert.That(b.Player, Is.EqualTo(before + 1));
            Advance(b, 160);
            Assert.That(b.ShuffleLeft, Is.Zero);
            Assert.That(b.Spent, Is.Zero);
            var dealt = new List<Card>(b.Queue) { b.Hand[0], b.Hand[1] };
            CollectionAssert.AreEquivalent(run.Deck, dealt);
        }

        [Test]
        public void EmptyHand_AutoShufflesOnce_AndLastCardStillResolves()
        {
            book.deck = new List<string> { "guard", "guard" };
            int guard = book.Find("guard").beats[0].power;
            var b = new Run(book).Battle;
            b.Input(ActionKey.CastA);
            Advance(b, 48);
            Assert.That(b.Shield, Is.EqualTo(guard));
            Assert.That(b.ShuffleLeft, Is.Zero);
            b.Input(ActionKey.CastB);
            Assert.That(b.ShuffleLeft, Is.GreaterThan(0));
            Advance(b, 12);
            Assert.That(b.Shield, Is.EqualTo(2 * guard));
            Advance(b, 160);
            Assert.That(b.Events.FindAll(e => e.Kind == Signal.Shuffle).Count, Is.EqualTo(1));
            Assert.That(b.Events.FindAll(e => e.Kind == Signal.Ready).Count, Is.EqualTo(1));
            Assert.That(b.Hand[0], Is.Not.Null);
            Assert.That(b.Hand[1], Is.Not.Null);
        }

        [Test]
        public void Training_DummyResetsAfterOverkill_WithoutAdvancingTheExpedition()
        {
            var run = new Run(book, 77, true);
            var b = run.Battle;
            var dummy = b.Foes[0];
            dummy.Hp = 1;
            b.Input(ActionKey.Fire);
            Assert.That(dummy.Hp, Is.EqualTo(dummy.MaxHp));
            Assert.That(run.TotalDamage, Is.EqualTo(1));
            Advance(b, 600);
            Assert.That(run.Stage, Is.EqualTo(Stage.Battle));
            Assert.That(run.Kills, Is.Zero);
            Assert.That(run.Hp, Is.EqualTo(run.MaxHp));
            Assert.That(run.Credits, Is.Zero);
            Assert.That(b.Cleared, Is.False);
        }


        [Test]
        public void PerfectDash_RequiresLateInput_AndRefundsEnergyAndCooldown()
        {
            book.feel.energyRegen = 0;
            foreach (bool late in new[] { false, true })
            {
                var run = new Run(book, 28);
                var b = run.Battle;
                var scout = b.Foes[0];
                float window = book.feel.perfect + (late ? -.04f : .11f);
                for (int i = 0; i < 480 && (scout.Mask == 0 || scout.Left > window); i++) b.Tick(Dt);
                Assert.That(Board.Has(scout.Mask, b.Player), Is.True);
                Assert.That(scout.Left <= book.feel.perfect, Is.EqualTo(late));
                b.Energy = 1;
                b.Input(ActionKey.Dash, 0, -1);
                Assert.That(Board.Has(scout.Mask, b.Player), Is.False);
                Advance(b, 45);
                Assert.That(run.Hp, Is.EqualTo(run.MaxHp));
                Assert.That(run.Perfects, Is.EqualTo(late ? 1 : 0));
                Assert.That(b.Flow, Is.EqualTo(run.Perfects));
                Assert.That(b.Energy, Is.EqualTo(late ? 2 : 1));
                Assert.That(b.DashLeft == 0, Is.EqualTo(late));
                Assert.That(b.Events.Exists(e => e.Kind == Signal.Parry), Is.EqualTo(late));
            }
        }

        [Test]
        public void TwoPerfectDashes_NextSkillIsFreeAndBoostedOnlyOnce()
        {
            book.feel.energyRegen = 0;
            var b = new Run(book).Battle;
            b.Foes.RemoveAt(1);
            for (int count = 1; count <= 2; count++)
            {
                var scout = b.Foes[0];
                for (int i = 0; i < 720 && (scout.Mask == 0 || scout.Left > .1f); i++) b.Tick(Dt);
                b.Input(ActionKey.Dash, 1);
                Advance(b, 35);
                Assert.That(b.Flow, Is.EqualTo(count));
            }
            Assert.That(b.Ready, Is.True);
            b.Energy = 0;
            Assert.That(b.Cost(b.Hand[1]), Is.Zero);
            b.Input(ActionKey.CastB);
            Advance(b, 45);
            Assert.That(b.Shield, Is.EqualTo((int)Math.Round(book.Find("guard").beats[0].power * 1.5f)));
            Assert.That(b.Flow, Is.Zero);
            Assert.That(b.Cost(b.Hand[0]), Is.EqualTo(b.Hand[0].Data.cost));
            b.Input(ActionKey.CastA);
            Assert.That(b.Run.Casts, Is.EqualTo(1));
        }

        [Test]
        public void SkillCancel_DropsFutureBeatsWithoutUndoingExecutedBeats()
        {
            var skill = new Skill
            {
                cancelAt = .12f, recovery = .4f,
                beats = new List<Beat>
                {
                    new Beat { time = .3f, effect = Effect.Shield, power = 40 },
                    new Beat { time = .05f, effect = Effect.Shield, power = 10 }
                }
            };
            var b = new Run(book, 6, true).Battle;
            b.Preview(skill);
            Advance(b, 10);
            Assert.That(b.Shield, Is.EqualTo(10));
            b.Input(ActionKey.Move, 1);
            Advance(b, 48);
            Assert.That(b.Casting, Is.Null);
            Assert.That(b.Player, Is.EqualTo(10));
            Assert.That(b.Shield, Is.EqualTo(10));
            b.Preview(skill);
            Advance(b, 48);
            Assert.That(b.Shield, Is.EqualTo(60));
        }

    }
}

