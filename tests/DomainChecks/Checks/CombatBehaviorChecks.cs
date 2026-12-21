using GeXingzhou.Domain;
using System.Text.Json.Nodes;

namespace GeXingzhou.DomainChecks;

public static class CombatBehaviorChecks
{
    private static CombatProgress Through(CombatCatalog c, int waves)
    {
        var p = CombatProgress.New(c);
        for (int i = 0; i < waves; i++) p = p.Reward(c.Waves[i].Id, c);
        return p;
    }

    public static void Register(List<(string, string, Action)> tests)
    {
        tests.Add(("CombatBehavior", "FeintChainsIntoJabWithoutDamage", () =>
        {
            var c = CombatChecks.Catalog(); var p = Through(c, 6);
            var match = new CombatMatch(c, p, "d1"); var feinter = match.Enemies.Single();
            var warnings = new List<string>(); var hits = new List<CombatEvent>();
            feinter.X = match.Player.X + 30; feinter.Y = match.Player.Y; feinter.Cooldown = 0;
            match.Step(default);
            warnings.AddRange(match.Events.Where(e => e.Kind == "warning").Select(e => e.MoveId));
            Check.Equal("enemy_feint", feinter.Attack?.Id);
            Check.Equal(0d, feinter.Attack!.Power); Check.Equal(0, feinter.Attack.HitstopFrames);
            Check.Equal(33, feinter.Attack.Startup); Check.Equal(1, feinter.Attack.Active); Check.Equal(8, feinter.Attack.Recovery);
            Check.Equal(0, feinter.Cooldown); Check.Equal(1, feinter.AttackCount);
            Check.Equal(170, match.Player.Health);
            int feintFrames = 0;
            for (; feintFrames < 60 && feinter.Attack?.Id == "enemy_feint"; feintFrames++)
            {
                match.Step(default);
                warnings.AddRange(match.Events.Where(e => e.Kind == "warning").Select(e => e.MoveId));
                hits.AddRange(match.Events.Where(e => e.Kind == "hit"));
            }
            Check.Equal(42, feintFrames);
            Check.Equal("enemy_jab", feinter.Attack?.Id);
            Check.Equal(2, feinter.AttackCount); Check.Equal(33, feinter.Attack!.Startup); Check.Equal(1d, feinter.Attack.Power);
            Check.Equal(96, feinter.Cooldown);
            Check.Equal(CombatState.Attack, feinter.State);
            Check.Equal(170, match.Player.Health); Check.Equal(CombatState.Idle, match.Player.State);
            Check.Equal("enemy_feint,enemy_jab", string.Join(",", warnings));
            for (int i = 0; i < 60 && !hits.Any(h => h.MoveId == "enemy_jab"); i++)
            {
                match.Step(default);
                warnings.AddRange(match.Events.Where(e => e.Kind == "warning").Select(e => e.MoveId));
                hits.AddRange(match.Events.Where(e => e.Kind == "hit"));
            }
            var jab = hits.Single(h => h.MoveId == "enemy_jab");
            Check.Equal(12, jab.Damage); Check.Equal(158, match.Player.Health); Check.Equal(CombatState.Hurt, match.Player.State);
            Check.Equal(0, hits.Count(h => h.MoveId == "enemy_feint"));
            for (int i = 0; i < 120 && feinter.State != CombatState.Recovery; i++) match.Step(default);
            Check.Equal(CombatState.Recovery, feinter.State);
            for (int i = 0; i < 21; i++) match.Step(default);
            Check.Equal(CombatState.Recovery, feinter.State);
            match.Step(default);
            Check.Equal(CombatState.Idle, feinter.State);
            Check.Equal("enemy_feint,enemy_jab", string.Join(",", warnings));
        }));
        tests.Add(("CombatBehavior", "GrabPiercesGuardAndDealsFullDamage", () =>
        {
            var c = CombatChecks.Catalog(); var p = Through(c, 7);
            var match = new CombatMatch(c, p, "d2");
            var grabber = match.Enemies[0]; var feinter = match.Enemies[1];
            Check.Equal("grabber", grabber.Enemy!.Id); Check.Equal("feinter", feinter.Enemy!.Id);
            feinter.X = match.Player.X + 400; feinter.Cooldown = 900;
            grabber.X = match.Player.X + 30; grabber.Y = match.Player.Y; grabber.Cooldown = 0;
            match.Step(new CombatInput(GuardHeld: true));
            Check.Equal(CombatState.Guard, match.Player.State);
            Check.Equal("enemy_grab", grabber.Attack?.Id);
            Check.True(grabber.Attack!.GuardPiercing);
            Check.True(!new CombatMove().GuardPiercing && c.Moves.All(m => !m.GuardPiercing));
            var probe = new CombatMove { Id = "probe", Power = 1, Stun = .2, Push = 10 };
            var probeHit = match.Player.ReceiveHit(grabber, probe);
            int probeDamage = (int)Math.Floor(CombatCatalog.Damage(grabber.Enemy!.Attack, 1, match.Player.Stats.Defense) * .2);
            Check.True(probeHit.Blocked && probeHit.Damage == probeDamage);
            int healthAfterProbe = match.Player.Health; double staminaAfterProbe = match.Player.Stamina;
            Check.Equal(177, healthAfterProbe); Check.Equal(108d, staminaAfterProbe);
            int grabDamage = CombatCatalog.Damage(grabber.Enemy.Attack, 1.4, match.Player.Stats.Defense);
            Check.Equal(23, grabDamage);
            CombatEvent? hit = null;
            for (int frame = 0; frame < 80 && hit == null; frame++)
            {
                match.Step(new CombatInput(GuardHeld: true));
                hit = match.Events.FirstOrDefault(e => e.Kind == "hit");
            }
            Check.True(hit != null && hit.SourceId == grabber.Id && hit.MoveId == "enemy_grab" && hit.Damage == grabDamage);
            Check.Equal(healthAfterProbe - grabDamage, match.Player.Health);
            Check.Equal(CombatState.Hurt, match.Player.State);
        }));
        tests.Add(("CombatBehavior", "GuardsStartAndRecoverFromBehavior", () =>
        {
            var c = CombatChecks.Catalog(); var p = Through(c, 2);
            var guardType = c.Enemies.Single(e => e.Id == "guard");
            Check.Equal(72, guardType.GuardFrames); Check.Equal(72, guardType.Behavior!.GuardFrames);
            Check.True(guardType.Behavior!.Guards); Check.Equal(30, guardType.Behavior.RecoveryFrames);
            var match = new CombatMatch(c, p, "b1"); var guardFighter = match.Enemies.Single();
            Check.Equal(CombatState.Guard, guardFighter.State);
            for (int i = 0; i < 71; i++) match.Step(default);
            Check.Equal(CombatState.Guard, guardFighter.State);
            match.Step(default);
            Check.Equal(CombatState.Idle, guardFighter.State);
            guardFighter.X = match.Player.X + 30; guardFighter.Y = match.Player.Y; guardFighter.Cooldown = 0;
            int before = match.Player.Health;
            match.Step(default);
            Check.Equal("enemy_heavy", guardFighter.Attack?.Id);
            Check.Equal(42, guardFighter.Attack!.Startup); Check.Equal(114, guardFighter.Cooldown);
            int heavy = CombatCatalog.Damage(guardFighter.Enemy!.Attack, 1.3, match.Player.Stats.Defense);
            Check.Equal(18, heavy);
            for (int i = 0; i < 200 && guardFighter.State != CombatState.Recovery; i++) match.Step(default);
            Check.Equal(CombatState.Recovery, guardFighter.State);
            Check.Equal(before - heavy, match.Player.Health);
            for (int i = 0; i < 29; i++) match.Step(default);
            Check.Equal(CombatState.Recovery, guardFighter.State);
            match.Step(default);
            Check.Equal(CombatState.Guard, guardFighter.State);
        }));
        tests.Add(("CombatBehavior", "RoamAndLaneDetourDataDriven", () =>
        {
            var c = CombatChecks.Catalog(); var p = Through(c, 3);
            var match = new CombatMatch(c, p, "b2");
            match.Player.X = 500; match.Player.Y = 500;
            var roamer = match.Enemies[0]; var quick = match.Enemies[1];
            Check.Equal("roamer", roamer.Enemy!.Id); Check.Equal("quick", quick.Enemy!.Id);
            roamer.X = 553; roamer.Y = 500; roamer.Cooldown = 0;
            quick.X = 532; quick.Y = 500; quick.Cooldown = 0;
            match.Step(default);
            Check.Equal(CombatState.Idle, roamer.State); Check.Equal(CombatState.Attack, quick.State);
            for (int i = 0; i < 11; i++) match.Step(default);
            Check.Equal(553d, roamer.X); Check.Equal(500d, roamer.Y);
            Check.True(!match.IsSidestepping(roamer));
            match.Step(default);
            Check.Equal(553d, roamer.X); Check.True(roamer.Y > 500);
            Check.True(match.IsSidestepping(roamer) && !match.IsSidestepping(quick));
            var node = JsonNode.Parse(c.SourceJson)!;
            var roamerNode = node["enemies"]!.AsArray().Single(e => (string?)e!["id"] == "roamer")!;
            roamerNode["behavior"]!["roams"] = false; roamerNode["behavior"]!["laneDetour"] = false;
            var plain = CombatCatalog.Parse(node.ToJsonString());
            var plainProgress = CombatProgress.New(plain);
            for (int i = 0; i < 3; i++) plainProgress = plainProgress.Reward(plain.Waves[i].Id, plain);
            var plainMatch = new CombatMatch(plain, plainProgress, "b2");
            plainMatch.Player.X = 500; plainMatch.Player.Y = 500;
            var plainRoamer = plainMatch.Enemies[0]; var plainQuick = plainMatch.Enemies[1];
            plainRoamer.X = 553; plainRoamer.Y = 500; plainRoamer.Cooldown = 0;
            plainQuick.X = 532; plainQuick.Y = 500; plainQuick.Cooldown = 0;
            plainMatch.Step(default);
            Check.Equal(CombatState.Attack, plainRoamer.State); Check.Equal("enemy_jab", plainRoamer.Attack?.Id);
            Check.True(!plainMatch.IsSidestepping(plainRoamer));
            for (int i = 0; i < 12; i++) plainMatch.Step(default);
            Check.Equal(CombatState.Attack, plainRoamer.State); Check.True(!plainMatch.IsSidestepping(plainRoamer));
        }));
        tests.Add(("CombatBehavior", "CounterableControlsCounterWindow", () =>
        {
            var c = CombatChecks.Catalog();
            var quickMatch = new CombatMatch(c, Through(c, 1), "a1"); var quick = quickMatch.Enemies.Single();
            quick.X = quickMatch.Player.X + 30; quick.Y = quickMatch.Player.Y; quick.Cooldown = 0;
            for (int i = 0; i < 80 && quick.State != CombatState.Recovery; i++) quickMatch.Step(default);
            Check.Equal(CombatState.Recovery, quick.State);
            Check.True(quickMatch.Player.State == CombatState.Idle && quickMatch.CanCounterQuickOpponent(quick), "快手梁的收招应可反击");
            var feintMatch = new CombatMatch(c, Through(c, 6), "d1"); var feinter = feintMatch.Enemies.Single();
            feinter.X = feintMatch.Player.X + 30; feinter.Y = feintMatch.Player.Y; feinter.Cooldown = 0;
            for (int i = 0; i < 160 && !(feinter.State == CombatState.Recovery && feinter.Attack?.Id == "enemy_jab"); i++) feintMatch.Step(default);
            Check.True(feinter.State == CombatState.Recovery && feinter.Attack?.Id == "enemy_jab");
            Check.True(!feintMatch.CanCounterQuickOpponent(feinter), "虚手（暂名）的收招不应可反击");
            var guardMatch = new CombatMatch(c, Through(c, 2), "b1");
            Check.True(!guardMatch.CanCounterQuickOpponent(guardMatch.Enemies.Single()), "守势对手不应可反击");
        }));
        tests.Add(("CombatBehavior", "KnockdownThresholdDataDriven", () =>
        {
            var c = CombatChecks.Catalog();
            var player = new CombatFighter("player", "葛行舟", c.Stats(CombatProgress.New(c)), 400, 480);
            var leaderType = c.Enemies.Single(e => e.Id == "leader");
            Check.Equal(2, leaderType.Behavior!.KnockdownThreshold);
            var leader = CombatFighter.FromEnemy("e", leaderType, 440, 480);
            var first = leader.ReceiveHit(player, c.Move("heavy"));
            Check.True(!first.KnockedDown && leader.State == CombatState.Hurt);
            for (int i = 0; i < 12; i++) leader.Tick();
            Check.Equal(CombatState.Idle, leader.State);
            var second = leader.ReceiveHit(player, c.Move("heavy"));
            Check.True(second.KnockedDown && leader.State == CombatState.Down);
            var quickType = c.Enemies.Single(e => e.Id == "quick");
            Check.Equal(1, quickType.Behavior!.KnockdownThreshold);
            var quick = CombatFighter.FromEnemy("q", quickType, 440, 480);
            var quickHeavy = quick.ReceiveHit(player, c.Move("heavy"));
            Check.True(!quickHeavy.KnockedDown && quick.State == CombatState.Hurt);
            for (int i = 0; i < 40 && quick.State == CombatState.Hurt; i++) quick.Tick();
            Check.Equal(CombatState.Idle, quick.State);
            var quickCharged = quick.ReceiveHit(player, c.Move("charged"));
            Check.True(quickCharged.KnockedDown && quick.State == CombatState.Down);
            var guard = CombatFighter.FromEnemy("g", c.Enemies.Single(e => e.Id == "guard"), 440, 480);
            var sweep = guard.ReceiveHit(player, c.Move("sweep"));
            Check.True(sweep.KnockedDown && guard.State == CombatState.Down);
        }));
        tests.Add(("CombatBehavior", "StunCapDataDriven", () =>
        {
            var c = CombatChecks.Catalog();
            var player = new CombatFighter("player", "葛行舟", c.Stats(CombatProgress.New(c)), 400, 480);
            var leaderType = c.Enemies.Single(e => e.Id == "leader");
            var quickType = c.Enemies.Single(e => e.Id == "quick");
            Check.Equal(10, leaderType.Behavior!.StunCapFrames);
            Check.Equal(0, quickType.Behavior!.StunCapFrames);
            var leader = CombatFighter.FromEnemy("e", leaderType, 440, 480);
            leader.ReceiveHit(player, c.Move("light1"));
            Check.Equal(CombatState.Hurt, leader.State);
            for (int i = 0; i < 9; i++) leader.Tick();
            Check.Equal(CombatState.Hurt, leader.State);
            leader.Tick();
            Check.Equal(CombatState.Idle, leader.State);
            var quick = CombatFighter.FromEnemy("q", quickType, 440, 480);
            quick.ReceiveHit(player, c.Move("light1"));
            Check.Equal(CombatState.Hurt, quick.State);
            for (int i = 0; i < 11; i++) quick.Tick();
            Check.Equal(CombatState.Hurt, quick.State);
            quick.Tick();
            Check.Equal(CombatState.Idle, quick.State);
        }));
        tests.Add(("CombatBehavior", "RageIntervalAndEnemyNames", () =>
        {
            var c = CombatChecks.Catalog(); var p = Through(c, 5);
            var match = new CombatMatch(c, p, "c2");
            var leader = match.Enemies[0]; var quick = match.Enemies[1];
            quick.X = match.Player.X + 400; quick.Cooldown = 900;
            leader.X = match.Player.X + 30; leader.Y = match.Player.Y; leader.Cooldown = 0;
            match.Step(default);
            Check.Equal("enemy_jab", leader.Attack?.Id); Check.Equal(108, leader.Cooldown); Check.Equal(1, leader.AttackCount);
            var weak = new CombatFighter("w", "弱", match.Player.Stats with { Attack = 20 }, 400, 480);
            while (leader.Health > 192)
            {
                leader.ReceiveHit(weak, c.Move("light1") with { Power = 2 });
                for (int k = 0; k < 44; k++) leader.Tick();
            }
            for (int i = 0; i < 30 && leader.State != CombatState.Attack; i++) match.Step(default);
            Check.Equal(CombatState.Attack, leader.State);
            Check.Equal("enemy_double", leader.Attack?.Id);
            Check.Equal(18, leader.SecondHitOffset);
            Check.Equal(162, leader.Cooldown); Check.Equal(2, leader.AttackCount);
            var guardType = c.Enemies.Single(e => e.Id == "guard");
            Check.Equal("围挡前的工头", CombatFighter.FromEnemy("enemy0", guardType, 0, 0, "围挡前的工头").Name);
            Check.Equal("钟不动", CombatFighter.FromEnemy("enemy0", guardType, 0, 0).Name);
            var encounter = c.Encounter("field_conflict");
            Check.True(encounter.EnemyNames != null && encounter.EnemyNames["guard"] == "围挡前的工头" && encounter.EnemyNames["grabber"] == "拦路的工友");
            var late = CombatProgress.New(c);
            foreach (var id in new[] { "a1", "a2", "b1", "b2", "c1", "c2", "d1" }) late = late.Reward(id, c);
            var d2Match = new CombatMatch(c, late, "d2");
            Check.Equal("铁抱（暂名）,虚手（暂名）", string.Join(",", d2Match.Enemies.Select(e => e.Name)));
        }));
    }
}
