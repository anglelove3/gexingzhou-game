using GeXingzhou.Domain;

namespace GeXingzhou.DomainChecks;

internal static class CombatDifficultyChecks
{
    public static void Register(List<(string Group, string Name, Action Run)> tests)
    {
        tests.Add(("CombatDifficulty", "StandardFallbackAndLookup", () =>
        {
            var c = CombatChecks.Catalog();
            var standard = c.Difficulty("standard");
            Check.Equal("standard", standard.Id);
            Check.Equal("标准", standard.Name);
            Check.Equal(1d, standard.DamageTaken);
            Check.Equal(1d, standard.EnemyHealth);
            Check.Equal(1d, standard.EnemyAttack);
            Check.Equal(1d, standard.WarningScale);
            Check.Equal(1d, standard.IntervalScale);
            Check.Equal(1d, standard.GuardFramesScale);
            Check.Equal(1d, standard.PermitGapScale);
            Check.Equal(1d, standard.RetreatScale);
            Check.Equal(CombatCatalog.Standard, standard);
            foreach (var value in new string?[] { null, "", "   ", "standard" })
                Check.Equal(CombatCatalog.Standard, c.ResolveDifficulty(value));
            foreach (var (id, name) in new (string, string)[] { ("story", "故事"), ("standard", "标准"), ("challenge", "挑战") })
            {
                var difficulty = c.ResolveDifficulty(id);
                Check.Equal(id, difficulty.Id);
                Check.Equal(name, difficulty.Name);
                Check.Equal(c.Difficulty(id), difficulty);
            }
            ThrowsWith(() => c.ResolveDifficulty("x"), "未知难度 x");

            var legacy = CombatCatalog.ParseLegacy(File.ReadAllText("content/combat/compat/combat-0.1.json"));
            Check.Equal(0, legacy.Difficulties.Count);
            foreach (var value in new string?[] { null, "", "   ", "standard" })
                Check.Equal(CombatCatalog.Standard, legacy.ResolveDifficulty(value));
            ThrowsWith(() => legacy.ResolveDifficulty("story"), "未知难度 story");
            ThrowsWith(() => legacy.ResolveDifficulty("challenge"), "未知难度 challenge");
            ThrowsWith(() => legacy.ResolveDifficulty("x"), "未知难度 x");
            ThrowsWith(() => legacy.Difficulty("standard"), "未知难度 standard");
        }));

        tests.Add(("CombatDifficulty", "EnemyStatsScaleWithoutCatalogMutation", () =>
        {
            var c = CombatChecks.Catalog();
            var initial = Snapshot(c);
            foreach (var (difficulty, prior, wave, enemyId, health, attack) in new (string, int, string, string, int, int)[]
            {
                ("story", 0, "a1", "quick", 65, 10), ("story", 2, "b1", "guard", 94, 14),
                ("story", 3, "b2", "roamer", 74, 12), ("story", 5, "c2", "leader", 432, 20),
                ("story", 6, "d1", "feinter", 86, 13), ("story", 7, "d2", "grabber", 135, 17),
                ("standard", 0, "a1", "quick", 72, 12), ("standard", 2, "b1", "guard", 104, 16),
                ("standard", 3, "b2", "roamer", 82, 14), ("standard", 5, "c2", "leader", 480, 24),
                ("standard", 6, "d1", "feinter", 96, 15), ("standard", 7, "d2", "grabber", 150, 20),
                ("challenge", 0, "a1", "quick", 101, 14), ("challenge", 2, "b1", "guard", 146, 18),
                ("challenge", 3, "b2", "roamer", 115, 16), ("challenge", 5, "c2", "leader", 672, 28),
                ("challenge", 6, "d1", "feinter", 134, 17), ("challenge", 7, "d2", "grabber", 210, 23)
            })
            {
                var match = new CombatMatch(c, Through(c, prior), wave, difficultyId: difficulty);
                Check.Equal(difficulty, match.Difficulty.Id);
                var source = c.Enemies.Single(e => e.Id == enemyId);
                var fighter = match.Enemies.Single(e => e.Enemy!.Id == enemyId);
                Check.True(!ReferenceEquals(source, fighter.Enemy), "Scaled enemy must not reuse the catalog object");
                Check.Equal(source.Id, fighter.Enemy!.Id);
                Check.Equal(source.Name, fighter.Enemy.Name);
                Check.Equal(source.Defense, fighter.Enemy.Defense);
                Check.Equal(source.Speed, fighter.Enemy.Speed);
                Check.Equal(source.Warning, fighter.Enemy.Warning);
                Check.Equal(source.Interval, fighter.Enemy.Interval);
                Check.Equal(source.Behavior!.Attacks.Length, fighter.Enemy.Behavior!.Attacks.Length);
                Check.Equal(health, fighter.Enemy.Health);
                Check.Equal(attack, fighter.Enemy.Attack);
                Check.Equal(health, fighter.Health);
                Check.Equal(attack, fighter.Stats.Attack);
            }
            Check.Equal(initial, Snapshot(c));
            Check.Equal(72, c.Enemies.Single(e => e.Id == "quick").Health);
        }));

        tests.Add(("CombatDifficulty", "PlayerDamageTakenScalesBeforeBlock", () =>
        {
            var stats = new CombatStats(100, 10, 16, 100, 0, 60, .34, new CombatItem());
            var sourceStats = stats with { Attack = 14 };
            var move = new CombatMove { Id = "jab", Power = 1, Stun = .2 };
            CombatFighter Source() => new("s", "攻", sourceStats, 430, 480);
            Check.Equal(12, CombatCatalog.Damage(14, 1, 16));
            foreach (var (scale, fullDamage, guardChip, guardStamina) in new (double, int, int, double)[]
            {
                (.6d, 7, 1, 89d), (1d, 12, 2, 82d), (1.55d, 19, 3, 71d)
            })
            {
                var guarded = new CombatFighter("p", "受", stats, 400, 480, damageTakenScale: scale);
                guarded.SetGuard(true);
                var blockHit = guarded.ReceiveHit(Source(), move);
                Check.True(blockHit.Applied && blockHit.Blocked && !blockHit.GuardBroken, "Guarded player hit must scan as a block");
                Check.Equal(guardChip, blockHit.Damage);
                Check.Equal(100 - guardChip, guarded.Health);
                Check.Equal(guardStamina, guarded.Stamina);

                var open = new CombatFighter("p", "受", stats, 400, 480, damageTakenScale: scale);
                var fullHit = open.ReceiveHit(Source(), move);
                Check.True(fullHit.Applied && !fullHit.Blocked && !fullHit.GuardBroken, "Unguarded player hit must apply in full");
                Check.Equal(fullDamage, fullHit.Damage);
                Check.Equal(100 - fullDamage, open.Health);
                Check.Equal(100d, open.Stamina);
            }

            var brokenTarget = new CombatFighter("p", "受", stats, 400, 480, initialStamina: 20, damageTakenScale: 1.55d);
            brokenTarget.SetGuard(true);
            var brokenHit = brokenTarget.ReceiveHit(Source(), move);
            Check.True(brokenHit.Applied && !brokenHit.Blocked && brokenHit.GuardBroken, "Guard break must apply scaled damage");
            Check.Equal(19, brokenHit.Damage);
            Check.Equal(81, brokenTarget.Health);
            Check.Equal(0d, brokenTarget.Stamina);
            Check.Equal(CombatState.Hurt, brokenTarget.State);

            var hardStats = stats with { Defense = 100 };
            var weak = new CombatFighter("w", "弱", sourceStats with { Attack = 1 }, 430, 480);
            Check.Equal(1, CombatCatalog.Damage(1, 1, 100));
            var armored = new CombatFighter("a", "甲", hardStats, 400, 480, damageTakenScale: .4d);
            var armoredHit = armored.ReceiveHit(weak, move with { Power = 1 });
            Check.Equal(1, armoredHit.Damage);
            Check.Equal(99, armored.Health);

            var dummy = new CombatEnemy { Id = "dummy", Name = "木桩", Health = 100, Attack = 10, Defense = 16, Speed = 60 };
            var openEnemy = new CombatFighter("e", "木桩", stats, 430, 480, enemy: dummy, damageTakenScale: 1.3d);
            var enemyHit = openEnemy.ReceiveHit(Source(), move);
            Check.Equal(12, enemyHit.Damage);
            Check.Equal(88, openEnemy.Health);
            var guardedEnemy = new CombatFighter("e", "木桩", stats, 430, 480, enemy: dummy, damageTakenScale: 1.3d);
            guardedEnemy.SetGuard(true);
            var enemyBlocked = guardedEnemy.ReceiveHit(Source(), move);
            Check.True(enemyBlocked.Blocked, "Guarded enemy must still block");
            Check.Equal(2, enemyBlocked.Damage);
            Check.Equal(98, guardedEnemy.Health);

            Check.Throws<ArgumentOutOfRangeException>(() => new CombatFighter("p", "受", stats, 400, 480, damageTakenScale: 0));
            Check.Throws<ArgumentOutOfRangeException>(() => new CombatFighter("p", "受", stats, 400, 480, damageTakenScale: double.NaN));
        }));

        tests.Add(("CombatDifficulty", "WarningAndIntervalScale", () =>
        {
            var c = CombatChecks.Catalog();
            foreach (var (difficulty, quickStartup, quickCooldown, roamerStartup, roamerCooldown,
                leaderJabStartup, leaderJabCooldown, leaderDoubleStartup, leaderHeavyStartup,
                feintStartup, feintJabStartup, feintJabCooldown, grabStartup, grabCooldown) in new (string, int, int, int, int, int, int, int, int, int, int, int, int, int)[]
            {
                ("story", 35, 101, 47, 124, 55, 135, 55, 46, 43, 43, 120, 66, 150),
                ("standard", 27, 81, 36, 99, 42, 108, 42, 36, 33, 33, 96, 51, 120),
                ("challenge", 23, 69, 31, 84, 36, 92, 36, 30, 28, 28, 82, 43, 102)
            })
            {
                var quickMatch = new CombatMatch(c, Through(c, 0), "a1", difficultyId: difficulty);
                var quick = quickMatch.Enemies.Single();
                quick.X = quickMatch.Player.X + 30;
                quick.Y = quickMatch.Player.Y;
                quick.Cooldown = 0;
                quickMatch.Step(default);
                Check.Equal("enemy_jab", quick.Attack?.Id);
                Check.Equal(quickStartup, quick.Attack!.Startup);
                Check.Equal(quickCooldown, quick.Cooldown);

                var roamMatch = new CombatMatch(c, Through(c, 3), "b2", difficultyId: difficulty);
                var roamQuick = roamMatch.Enemies.Single(e => e.Enemy!.Id == "quick");
                var roamer = roamMatch.Enemies.Single(e => e.Enemy!.Id == "roamer");
                roamQuick.X = roamMatch.Player.X + 400;
                roamQuick.Y = roamMatch.Player.Y;
                roamQuick.Cooldown = 900;
                roamer.X = roamMatch.Player.X + 30;
                roamer.Y = roamMatch.Player.Y;
                roamer.Cooldown = 0;
                roamMatch.Step(default);
                Check.Equal("enemy_jab", roamer.Attack?.Id);
                Check.Equal(roamerStartup, roamer.Attack!.Startup);
                Check.Equal(roamerCooldown, roamer.Cooldown);

                for (int index = 0; index < 3; index++)
                {
                    var leaderMatch = new CombatMatch(c, Through(c, 5), "c2", difficultyId: difficulty);
                    var farQuick = leaderMatch.Enemies.Single(e => e.Enemy!.Id == "quick");
                    var leader = leaderMatch.Enemies.Single(e => e.Enemy!.Id == "leader");
                    farQuick.X = leaderMatch.Player.X + 400;
                    farQuick.Y = leaderMatch.Player.Y;
                    farQuick.Cooldown = 900;
                    leader.X = leaderMatch.Player.X + 30;
                    leader.Y = leaderMatch.Player.Y;
                    leader.Facing = -1;
                    leader.Cooldown = 0;
                    leader.AttackCount = index;
                    leaderMatch.Step(default);
                    Check.Equal(index == 0 ? "enemy_jab" : index == 1 ? "enemy_double" : "enemy_heavy", leader.Attack?.Id);
                    Check.Equal(index == 0 ? leaderJabStartup : index == 1 ? leaderDoubleStartup : leaderHeavyStartup, leader.Attack!.Startup);
                    Check.Equal(leaderJabCooldown, leader.Cooldown);
                    if (index == 1)
                    {
                        Check.Equal(18, leader.SecondHitOffset);
                        Check.Equal(leaderDoubleStartup, leader.Attack.Startup);
                    }
                    if (index == 2)
                    {
                        Check.Equal(1.5d, leader.Attack!.Power);
                        Check.Equal(leaderHeavyStartup, leader.Attack.Startup);
                    }
                }

                var feintMatch = new CombatMatch(c, Through(c, 6), "d1", difficultyId: difficulty);
                var feinter = feintMatch.Enemies.Single();
                feinter.X = feintMatch.Player.X + 30;
                feinter.Y = feintMatch.Player.Y;
                feinter.Cooldown = 0;
                feintMatch.Step(default);
                Check.Equal("enemy_feint", feinter.Attack?.Id);
                Check.Equal(feintStartup, feinter.Attack!.Startup);
                Check.Equal(0, feinter.Cooldown);
                int feintSteps = 0;
                while (feinter.Attack?.Id == "enemy_feint" && feintSteps < 80)
                {
                    feintMatch.Step(default);
                    feintSteps++;
                }
                Check.True(feintSteps < 80, "Feint did not chain into the follow-up jab");
                Check.Equal(2, feinter.AttackCount);
                Check.Equal("enemy_jab", feinter.Attack?.Id);
                Check.Equal(feintJabStartup, feinter.Attack!.Startup);
                Check.Equal(feintJabCooldown, feinter.Cooldown);

                var grabMatch = new CombatMatch(c, Through(c, 7), "d2", difficultyId: difficulty);
                var grabFar = grabMatch.Enemies.Single(e => e.Enemy!.Id == "feinter");
                var grabber = grabMatch.Enemies.Single(e => e.Enemy!.Id == "grabber");
                grabFar.X = grabMatch.Player.X + 400;
                grabFar.Y = grabMatch.Player.Y;
                grabFar.Cooldown = 900;
                grabber.X = grabMatch.Player.X + 30;
                grabber.Y = grabMatch.Player.Y;
                grabber.Facing = -1;
                grabber.Cooldown = 0;
                grabMatch.Step(default);
                Check.Equal("enemy_grab", grabber.Attack?.Id);
                Check.Equal(grabStartup, grabber.Attack!.Startup);
                Check.Equal(grabCooldown, grabber.Cooldown);
            }
        }));

        tests.Add(("CombatDifficulty", "GuardFramesAndPermitGapScale", () =>
        {
            var c = CombatChecks.Catalog();
            foreach (var (difficulty, guardFrames, heavyStartup, heavyCooldown, gap, quickStartup, quickCooldown) in new (string, int, int, int, int, int, int)[]
            {
                ("story", 83, 55, 142, 18, 35, 101),
                ("standard", 72, 42, 114, 15, 27, 81),
                ("challenge", 65, 36, 97, 12, 23, 69)
            })
            {
                var guardMatch = new CombatMatch(c, Through(c, 2), "b1", difficultyId: difficulty);
                var guardOnly = guardMatch.Enemies.Single();
                Check.True(guardOnly.State == CombatState.Guard, "Guard wave must start guarding");
                int guardSteps = 0;
                while (guardOnly.State == CombatState.Guard && guardSteps < 200)
                {
                    guardMatch.Step(default);
                    guardSteps++;
                }
                Check.Equal(guardFrames, guardSteps);
                Check.Equal(CombatState.Idle, guardOnly.State);
                Check.Equal<string?>(null, guardOnly.Attack?.Id);
                guardOnly.X = guardMatch.Player.X - 30;
                guardOnly.Y = guardMatch.Player.Y;
                guardOnly.Facing = 1;
                guardOnly.Cooldown = 0;
                guardMatch.Step(default);
                Check.Equal("enemy_heavy", guardOnly.Attack?.Id);
                Check.Equal(heavyStartup, guardOnly.Attack!.Startup);
                Check.Equal(heavyCooldown, guardOnly.Cooldown);

                var permitMatch = new CombatMatch(c, Through(c, 4), "c1", difficultyId: difficulty);
                var permitGuard = permitMatch.Enemies.Single(e => e.Enemy!.Id == "guard");
                var permitRoamer = permitMatch.Enemies.Single(e => e.Enemy!.Id == "roamer");
                var permitQuick = permitMatch.Enemies.Single(e => e.Enemy!.Id == "quick");
                permitGuard.X = permitMatch.Player.X - 30;
                permitGuard.Y = permitMatch.Player.Y;
                permitGuard.Facing = 1;
                permitGuard.Cooldown = 0;
                permitRoamer.X = 1060;
                permitRoamer.Y = permitMatch.Player.Y;
                permitRoamer.Cooldown = 900;
                permitQuick.X = 1060;
                permitQuick.Y = permitMatch.Player.Y + 80;
                permitQuick.Cooldown = 900;
                int startTick = guardFrames - 10;
                int stopTick = startTick + quickStartup + 4 + gap;
                bool quickStarted = false, playerPushed = false;
                for (int raw = 0; raw < 1000 && permitMatch.TickCount < stopTick; raw++)
                {
                    if (permitMatch.TickCount == startTick - 1)
                    {
                        permitQuick.X = permitMatch.Player.X + 30;
                        permitQuick.Y = permitMatch.Player.Y;
                        permitQuick.Cooldown = 0;
                    }
                    int before = permitMatch.TickCount;
                    permitMatch.Step(default);
                    if (permitMatch.TickCount == before) continue;
                    int now = permitMatch.TickCount;
                    if (now < guardFrames)
                    {
                        Check.True(permitGuard.State == CombatState.Guard && permitGuard.Attack == null, "Guard left its guard early");
                    }
                    if (now == startTick)
                    {
                        quickStarted = true;
                        Check.Equal("enemy_jab", permitQuick.Attack?.Id);
                        Check.Equal(quickStartup, permitQuick.Attack!.Startup);
                        Check.Equal(quickCooldown, permitQuick.Cooldown);
                    }
                    if (now == startTick + quickStartup)
                    {
                        playerPushed = true;
                        Check.Equal(350d, permitMatch.Player.X);
                    }
                    if (now == guardFrames)
                    {
                        Check.Equal(CombatState.Idle, permitGuard.State);
                        Check.Equal<string?>(null, permitGuard.Attack?.Id);
                    }
                    if (now > guardFrames && now < stopTick)
                    {
                        Check.True(permitGuard.State == CombatState.Idle && permitGuard.Attack == null, "Guard must yield while the quick fighter owns the permit");
                    }
                }
                Check.True(quickStarted, "Quick fighter did not open the permit window");
                Check.True(playerPushed, "Quick fighter hit did not push the player");
                Check.Equal(stopTick, permitMatch.TickCount);
                Check.Equal("enemy_heavy", permitGuard.Attack?.Id);
                Check.Equal(heavyStartup, permitGuard.Attack!.Startup);
                Check.Equal(heavyCooldown, permitGuard.Cooldown);

                var chainMatch = new CombatMatch(c, Through(c, 7), "d2", difficultyId: difficulty);
                var chainGrabber = chainMatch.Enemies.Single(e => e.Enemy!.Id == "grabber");
                var chainFeinter = chainMatch.Enemies.Single(e => e.Enemy!.Id == "feinter");
                chainGrabber.X = 1100;
                chainGrabber.Y = 500;
                chainGrabber.Cooldown = 900;
                chainFeinter.X = chainMatch.Player.X + 30;
                chainFeinter.Y = chainMatch.Player.Y;
                chainFeinter.Cooldown = 0;
                chainMatch.Step(default);
                Check.Equal("enemy_feint", chainFeinter.Attack?.Id);
                chainGrabber.X = chainMatch.Player.X + 30;
                chainGrabber.Y = chainMatch.Player.Y;
                chainGrabber.Facing = -1;
                chainGrabber.Cooldown = 0;
                int grabTicks = 0;
                for (; grabTicks < 60 && chainGrabber.State != CombatState.Attack; grabTicks++) chainMatch.Step(default);
                Check.Equal(1 + gap, chainMatch.TickCount);
                Check.Equal(gap, grabTicks);
                Check.Equal("enemy_grab", chainGrabber.Attack?.Id);
            }
        }));

        tests.Add(("CombatDifficulty", "RageUsesScaledHealthAndInterval", () =>
        {
            var c = CombatChecks.Catalog();
            foreach (var (difficulty, normalCooldown, targetHealth, enragedCooldown, heavyStartup) in new (string, int, int, int, int)[]
            {
                ("story", 135, 168, 202, 46),
                ("standard", 108, 192, 162, 36),
                ("challenge", 92, 264, 138, 30)
            })
            {
                var match = new CombatMatch(c, Through(c, 5), "c2", difficultyId: difficulty);
                var quick = match.Enemies.Single(e => e.Enemy!.Id == "quick");
                var leader = match.Enemies.Single(e => e.Enemy!.Id == "leader");
                quick.X = match.Player.X + 400;
                quick.Y = match.Player.Y;
                quick.Cooldown = 900;
                leader.X = match.Player.X + 30;
                leader.Y = match.Player.Y;
                leader.Facing = -1;
                leader.Cooldown = 0;
                match.Step(default);
                Check.Equal("enemy_jab", leader.Attack?.Id);
                Check.Equal(normalCooldown, leader.Cooldown);
                Check.Equal(1, leader.AttackCount);

                int leaderMax = leader.Enemy!.Health;
                double threshold = .4d * leaderMax;
                var weak = new CombatFighter("w", "弱", match.Player.Stats with { Attack = 15 }, 400, 480);
                var move = c.Move("light1") with { Power = 1 };
                while (leader.Health > targetHealth)
                {
                    var hit = leader.ReceiveHit(weak, move);
                    Check.Equal(12, hit.Damage);
                    for (int i = 0; i < 44; i++) leader.Tick();
                }
                Check.Equal(targetHealth, leader.Health);
                Check.True(leader.Health <= threshold && leader.Health + 12 > threshold, "Fixture must land just at or below the rage threshold");
                leader.X = match.Player.X + 30;
                leader.Y = match.Player.Y;
                leader.Facing = -1;
                leader.Cooldown = 0;
                int steps = 0;
                for (; steps < 60 && !(leader.State == CombatState.Attack && leader.Attack?.Id == "enemy_double"); steps++) match.Step(default);
                Check.True(steps < 60, "Enraged leader did not start the follow-up attack");
                Check.Equal("enemy_double", leader.Attack?.Id);
                Check.Equal(18, leader.SecondHitOffset);
                Check.Equal(enragedCooldown, leader.Cooldown);
                Check.Equal(2, leader.AttackCount);

                var heavyMatch = new CombatMatch(c, Through(c, 5), "c2", difficultyId: difficulty);
                var heavyQuick = heavyMatch.Enemies.Single(e => e.Enemy!.Id == "quick");
                var heavyLeader = heavyMatch.Enemies.Single(e => e.Enemy!.Id == "leader");
                heavyQuick.X = heavyMatch.Player.X + 400;
                heavyQuick.Y = heavyMatch.Player.Y;
                heavyQuick.Cooldown = 900;
                heavyLeader.X = heavyMatch.Player.X + 30;
                heavyLeader.Y = heavyMatch.Player.Y;
                heavyLeader.Facing = -1;
                heavyLeader.Cooldown = 0;
                heavyLeader.AttackCount = 2;
                heavyMatch.Step(default);
                Check.Equal("enemy_heavy", heavyLeader.Attack?.Id);
                Check.Equal(heavyStartup, heavyLeader.Attack!.Startup);
                Check.Equal(1.5d, heavyLeader.Attack.Power);
                Check.Equal(normalCooldown, heavyLeader.Cooldown);
            }
        }));

        tests.Add(("CombatDifficulty", "RetreatScaleAppliesToCounterRecoveryRoamYieldAndLane", () =>
        {
            var c = CombatChecks.Catalog();
            foreach (var (difficulty, scale) in new (string, double)[] { ("story", 1.1d), ("standard", 1d), ("challenge", .9d) })
            {
                var counterMatch = new CombatMatch(c, Through(c, 0), "a1", difficultyId: difficulty);
                var counterQuick = counterMatch.Enemies.Single();
                counterQuick.Y = counterMatch.Player.Y;
                counterQuick.Facing = -1;
                counterQuick.X = counterMatch.Player.X + 45.5;
                counterQuick.Recover(22);
                Check.Equal(difficulty != "story", counterMatch.CanCounterQuickOpponent(counterQuick));
                counterQuick.X = counterMatch.Player.X + 46.5;
                counterQuick.Recover(22);
                Check.Equal(difficulty == "challenge", counterMatch.CanCounterQuickOpponent(counterQuick));

                var recoveryMatch = new CombatMatch(c, Through(c, 0), "a1", difficultyId: difficulty);
                var recoveryQuick = recoveryMatch.Enemies.Single();
                recoveryQuick.X = 500;
                recoveryQuick.Y = recoveryMatch.Player.Y;
                recoveryQuick.Facing = -1;
                recoveryQuick.Recover(22);
                recoveryMatch.Step(default);
                Check.True(Math.Abs(recoveryQuick.X - (500 + 165 * (.55d * scale) / 60)) < 1e-9, "Recovery retreat distance did not scale");

                var roamMatch = new CombatMatch(c, Through(c, 3), "b2", difficultyId: difficulty);
                var roamPlayer = roamMatch.Player;
                roamPlayer.X = 500;
                roamPlayer.Y = 500;
                var roamRoamer = roamMatch.Enemies.Single(e => e.Enemy!.Id == "roamer");
                var roamQuick = roamMatch.Enemies.Single(e => e.Enemy!.Id == "quick");
                roamRoamer.X = 700;
                roamRoamer.Y = 500;
                roamRoamer.RoamSide = 1;
                roamRoamer.Cooldown = 900;
                roamQuick.X = 1100;
                roamQuick.Y = 500;
                roamQuick.Cooldown = 900;
                roamMatch.Step(default);
                double roamAim = 48 * scale;
                double roamLength = Math.Sqrt(200 * 200 + roamAim * roamAim);
                Check.True(Math.Abs(roamRoamer.X - (700 + (-200 / roamLength) * 190 / 60)) < 1e-9, "Roam forward step did not scale");
                Check.True(Math.Abs(roamRoamer.Y - (500 + (roamAim / roamLength) * 190 / 60)) < 1e-9, "Roam aim offset did not scale");

                var yieldMatch = new CombatMatch(c, Through(c, 3), "b2", difficultyId: difficulty);
                var yieldPlayer = yieldMatch.Player;
                yieldPlayer.X = 500;
                yieldPlayer.Y = 500;
                var yieldRoamer = yieldMatch.Enemies.Single(e => e.Enemy!.Id == "roamer");
                var yieldQuick = yieldMatch.Enemies.Single(e => e.Enemy!.Id == "quick");
                yieldRoamer.X = 530;
                yieldRoamer.Y = 500;
                yieldRoamer.RoamSide = 1;
                yieldRoamer.Cooldown = 0;
                yieldQuick.X = 1000;
                yieldQuick.Y = 500;
                yieldQuick.Cooldown = 900;
                yieldMatch.Step(default);
                Check.Equal("enemy_jab", yieldRoamer.Attack?.Id);
                yieldQuick.X = 500 + 64 * scale;
                yieldQuick.Y = 500 + 44 * scale;
                yieldQuick.Cooldown = 900;
                yieldMatch.Step(default);
                Check.Equal(500 + 64 * scale, yieldQuick.X);
                Check.Equal(500 + 44 * scale, yieldQuick.Y);
                Check.Equal(CombatState.Idle, yieldQuick.State);
                Check.Equal("enemy_jab", yieldRoamer.Attack?.Id);

                var laneMatch = new CombatMatch(c, Through(c, 3), "b2", difficultyId: difficulty);
                var lanePlayer = laneMatch.Player;
                lanePlayer.X = 500;
                lanePlayer.Y = 500;
                var laneRoamer = laneMatch.Enemies.Single(e => e.Enemy!.Id == "roamer");
                var laneQuick = laneMatch.Enemies.Single(e => e.Enemy!.Id == "quick");
                laneRoamer.X = 553;
                laneRoamer.Y = 500;
                laneRoamer.RoamSide = 1;
                laneRoamer.Cooldown = 0;
                laneQuick.X = 532;
                laneQuick.Y = 500;
                laneQuick.Cooldown = 0;
                laneMatch.Step(default);
                Check.Equal(CombatState.Idle, laneRoamer.State);
                Check.Equal<string?>(null, laneRoamer.Attack?.Id);
                Check.Equal("enemy_jab", laneQuick.Attack?.Id);
                int readySteps = 0;
                while (!laneMatch.IsSidestepping(laneRoamer) && readySteps < 60)
                {
                    laneMatch.Step(default);
                    readySteps++;
                }
                Check.True(laneMatch.IsSidestepping(laneRoamer), "Roamer did not start sidestepping around the block");
                int detourSteps = 0;
                while (laneMatch.IsSidestepping(laneRoamer) && detourSteps < 400)
                {
                    laneMatch.Step(default);
                    detourSteps++;
                }
                Check.True(!laneMatch.IsSidestepping(laneRoamer) && detourSteps < 400, "Lane detour did not finish");
                Check.Equal(553d, laneRoamer.X);
                Check.True(Math.Abs(laneRoamer.Y - (500 + 44 * scale)) < 1e-6, "Lane detour depth did not scale");
                Check.Equal(CombatState.Idle, laneRoamer.State);
            }
        }));

        tests.Add(("CombatDifficulty", "MatchAndFactoriesPassDifficulty", () =>
        {
            var c = CombatChecks.Catalog();
            var maxed = Through(c, c.Waves.Count).Equip("stick", c);
            var stats = c.Stats(maxed);
            var bounds = new CombatBounds(440, 458, 660, 552);
            foreach (var (difficulty, taken, quickHealth, quickAttack, roamerHealth, roamerAttack) in new (string, double, int, int, int, int)[]
            {
                ("story", .6d, 65, 10, 74, 12),
                ("standard", 1d, 72, 12, 82, 14),
                ("challenge", 1.55d, 101, 14, 115, 16)
            })
            {
                var direct = new CombatMatch(c, maxed, "a1", difficultyId: difficulty);
                Check.Equal(difficulty, direct.Difficulty.Id);
                Check.Equal(taken, direct.Difficulty.DamageTaken);
                Check.Equal(taken, direct.Player.DamageTakenScale);
                Check.Equal(stats, direct.Player.Stats);
                var directQuick = direct.Enemies.Single();
                Check.Equal("quick", directQuick.Enemy!.Id);
                Check.Equal(quickHealth, directQuick.Enemy.Health);
                Check.Equal(quickAttack, directQuick.Enemy.Attack);
                Check.Equal(quickHealth, directQuick.Health);
                Check.Equal(quickAttack, directQuick.Stats.Attack);

                var story = CombatMatch.CreateStory(c, maxed, "b2", bounds, difficulty);
                Check.Equal(difficulty, story.Difficulty.Id);
                Check.Equal(taken, story.Difficulty.DamageTaken);
                Check.Equal(stats, story.Player.Stats);
                Check.Equal(bounds.Left, story.Player.X);
                Check.True(story.Enemies.All(e => e.X == bounds.Right && e.Y >= bounds.Top && e.Y <= bounds.Bottom), "Story factory bounds clamp broke");
                var storyQuick = story.Enemies.Single(e => e.Enemy!.Id == "quick");
                var storyRoamer = story.Enemies.Single(e => e.Enemy!.Id == "roamer");
                Check.Equal(quickHealth, storyQuick.Enemy!.Health);
                Check.Equal(quickAttack, storyQuick.Enemy.Attack);
                Check.Equal(quickHealth, storyQuick.Health);
                Check.Equal(quickAttack, storyQuick.Stats.Attack);
                Check.Equal(roamerHealth, storyRoamer.Enemy!.Health);
                Check.Equal(roamerAttack, storyRoamer.Enemy.Attack);

                var fight = new EveningFight(EveningOpponent.Quick, EveningWeapon.Stick, 20, false);
                var eveningStats = c.EveningStats(fight, maxed);
                var evening = CombatMatch.CreateEvening(c, fight, maxed, bounds, difficulty);
                Check.Equal(difficulty, evening.Difficulty.Id);
                Check.Equal(taken, evening.Difficulty.DamageTaken);
                Check.Equal(eveningStats, evening.Player.Stats);
                Check.Equal((double)(eveningStats.Stamina - 20), evening.Player.Stamina);
                var eveningQuick = evening.Enemies.Single();
                Check.Equal("quick", eveningQuick.Enemy!.Id);
                Check.Equal(quickHealth, eveningQuick.Enemy.Health);
                Check.Equal(quickAttack, eveningQuick.Enemy.Attack);
                Check.Equal(bounds.Left, evening.Player.X);
                Check.Equal(bounds.Right, eveningQuick.X);

                var pair = CombatMatch.CreateStreetPair(c, bounds, maxed, randomSeed: 5, difficultyId: difficulty);
                Check.Equal(difficulty, pair.Difficulty.Id);
                Check.Equal(taken, pair.Difficulty.DamageTaken);
                Check.Equal(stats, pair.Player.Stats);
                Check.True(pair.Wave.AdditionalAreaSkills, "Street pair lost its additional area skills flag");
                var pairQuick = pair.Enemies.Single(e => e.Enemy!.Id == "quick");
                var pairRoamer = pair.Enemies.Single(e => e.Enemy!.Id == "roamer");
                Check.Equal(quickHealth, pairQuick.Enemy!.Health);
                Check.Equal(quickAttack, pairQuick.Enemy.Attack);
                Check.Equal(roamerHealth, pairRoamer.Enemy!.Health);
                Check.Equal(roamerAttack, pairRoamer.Enemy.Attack);
                Check.Equal(504d, pair.Player.X);
                Check.Equal(596d, pairQuick.X);
                Check.Equal(626d, pairRoamer.X);
            }
            var defaults = new CombatMatch(c, CombatProgress.New(c), "a1");
            Check.Equal("standard", defaults.Difficulty.Id);
            Check.Equal(1d, defaults.Difficulty.DamageTaken);
            Check.Equal(1d, defaults.Player.DamageTakenScale);
            Check.Equal(72, defaults.Enemies.Single().Enemy!.Health);
            ThrowsWith(() => CombatMatch.CreateStory(c, maxed, "a1", difficultyId: "x"), "未知难度 x");
        }));
    }

    private static void ThrowsWith(Action action, string message)
    {
        try { action(); }
        catch (ArgumentException ex) { Check.Equal(message, ex.Message); return; }
        throw new InvalidOperationException("Expected ArgumentException: " + message);
    }

    private static CombatProgress Through(CombatCatalog c, int waves)
    {
        var p = CombatProgress.New(c);
        foreach (var wave in c.Waves.Take(waves)) p = p.Reward(wave.Id, c);
        return p;
    }

    private static string Snapshot(CombatCatalog c) => string.Join("|", c.Enemies.Select(e =>
        $"{e.Id}:{e.Health}:{e.Attack}:{e.Defense}:{e.Speed}:{e.Warning}:{e.Interval}:{e.GuardFrames}:{e.Behavior?.Attacks.Length}"));
}
