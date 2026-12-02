using GeXingzhou.Domain;

namespace GeXingzhou.DomainChecks;

public static class CombatPunchKickChecks
{
    private static CombatMatch Bout(bool gloves = false, string wave = "a1")
    {
        var catalog = CombatChecks.Catalog();
        var progress = catalog.Waves.Aggregate(CombatProgress.New(catalog), (p, w) => p.Reward(w.Id, catalog));
        var match = wave == "a1" && !gloves ? new CombatMatch(catalog, CombatProgress.New(catalog), wave) :
            new CombatMatch(catalog, gloves ? progress.Equip("gloves", catalog) : progress, wave);
        foreach (var enemy in match.Enemies) { enemy.Y = match.Player.Y; enemy.X = match.Player.X + 30; enemy.Cooldown = 900; enemy.SetGuard(false); }
        return match;
    }

    private static void Until(CombatMatch match, Func<bool> condition)
    {
        for (int i = 0; i < 80 && !condition(); i++) match.Step(default);
        Check.True(condition());
    }

    private static void TwoPunches(CombatMatch match)
    {
        match.Step(new(LightPressed: true));
        Until(match, () => match.HitStopped);
        match.Step(new(LightPressed: true));
        Until(match, () => match.Player.Attack?.Id == "light2");
    }

    public static void Register(List<(string, string, Action)> tests)
    {
        tests.Add(("PunchKick", "StandaloneAndLinkedKick", () =>
        {
            var solo = Bout();
            Check.True(solo.Catalog.SplitControls);
            solo.Step(new(KickPressed: true));
            Check.Equal("light3", solo.Player.Attack?.Id);
            Check.Equal(82d, solo.Player.Stamina);
            Until(solo, () => solo.HitStopped);
            Check.Equal(24d, solo.Events.Single(e => e.MoveId == "light3").Displacement);

            var linked = Bout(); TwoPunches(linked);
            Until(linked, () => linked.HitStopped);
            linked.Step(new(KickPressed: true));
            Until(linked, () => linked.Player.Attack?.Id == "light3");
            Check.Equal(58d, linked.Player.Stamina);
        }));
        tests.Add(("PunchKick", "FistSpamNeverKicksAndHeavyRemainsIndependent", () =>
        {
            var match = Bout(wave: "b1"); TwoPunches(match);
            Until(match, () => match.HitStopped);
            match.Step(new(LightPressed: true));
            Until(match, () => match.Player.CanAct);
            Check.Equal(2, match.Statistics.LightAttacks);
            match.Step(new(HeavyPressed: true, HeavyHeld: true));
            for (int i = 0; i < 27; i++) match.Step(new(HeavyHeld: true));
            match.Step(new(HeavyReleased: true));
            Check.Equal("charged", match.Player.Attack?.Id);
        }));
        tests.Add(("PunchKick", "SweepWindowAndGlovesThirdSegment", () =>
        {
            var sweep = Bout(); TwoPunches(sweep);
            Until(sweep, () => sweep.Player.AttackFrame == sweep.Player.Attack!.Startup - 4);
            sweep.Step(new(SweepPressed: true));
            Until(sweep, () => sweep.Player.Attack?.Id == "sweep");
            Check.Equal(52d, sweep.Player.Stamina);
            Until(sweep, () => sweep.Enemies[0].State == CombatState.Down);

            var gloves = Bout(gloves: true);
            gloves.Step(new(KickPressed: true));
            Until(gloves, () => gloves.HitStopped);
            Check.Equal(0, gloves.Statistics.StaminaReturns);
            var combo = Bout(gloves: true); TwoPunches(combo);
            Until(combo, () => combo.HitStopped);
            combo.Step(new(KickPressed: true));
            Until(combo, () => combo.Player.Attack?.Id == "light3");
            Until(combo, () => combo.HitStopped);
            Check.Equal(1, combo.Statistics.StaminaReturns);
        }));
        tests.Add(("PunchKick", "InvalidSweepDoesNotSpendOrBecomeCharge", () =>
        {
            foreach (var condition in new[] { "early", "block", "miss", "late", "suspend" })
            {
                var match = Bout(); TwoPunches(match);
                var enemy = match.Enemies[0];
                var second = match.Player.Attack!;
                if (condition == "block") { enemy.Recover(1); match.Step(default); enemy.Facing = -1; enemy.SetGuard(true); }
                if (condition == "miss") enemy.X += 150;
                var frame = condition == "late" ? second.Total - 1 : second.Startup - (condition == "early" ? 5 : 4);
                Until(match, () => match.Player.AttackFrame == frame);
                match.Step(new(SweepPressed: true));
                if (condition == "suspend") match.SuspendInput();
                Until(match, () => match.Player.CanAct);
                Check.Equal(2, match.Statistics.LightAttacks);
                Check.Equal(76d, match.Player.Stamina);
                Check.Equal(0, match.Statistics.HeavyAttacks);
            }
        }));
        tests.Add(("PunchKick", "EarlyAndConfirmedSweepReportLowStamina", () =>
        {
            foreach (var early in new[] { true, false })
            {
                var match = Bout();
                Check.True(match.Player.TryAttack(match.Catalog.Move("light1") with { Cost = 53 }));
                match.Player.Recover(1);
                match.Step(default);
                TwoPunches(match);
                Until(match, () => early ? match.Player.AttackFrame == match.Player.Attack!.Startup - 4 : match.HitStopped);
                match.Step(new(SweepPressed: true));
                Until(match, () => match.Events.Any(e => e.Kind == "tired"));
                Check.Equal(0, match.Statistics.HeavyAttacks);
            }
        }));
        tests.Add(("PunchKick", "PairedFootworkByPosition", () =>
        {
            foreach (var layout in new[] { "open", "wall", "depth14" })
            foreach (var sweep in new[] { false, true })
            {
                var match = Bout();
                var enemy = match.Enemies[0];
                if (layout == "wall") { match.Player.X = 1158; enemy.X = 1188; }
                if (layout == "depth14") enemy.Y += 14;
                TwoPunches(match);
                Until(match, () => match.HitStopped);
                match.Step(new(KickPressed: !sweep, SweepPressed: sweep));
                var attack = sweep ? "sweep" : "light3";
                Until(match, () => match.Events.Any(e => e.MoveId == attack && e.Kind is "hit" or "down"));
                var impact = match.Events.Single(e => e.MoveId == attack);
                var impactFrame = match.TickCount;
                var stamina = match.Player.Stamina;
                int playerReady = 0, enemyReady = 0;
                while (match.TickCount < impactFrame + 75 && (playerReady == 0 || enemyReady == 0))
                {
                    match.Step(default);
                    if (playerReady == 0 && match.Player.CanAct) playerReady = match.TickCount - impactFrame;
                    if (enemyReady == 0 && enemy.CanAct) enemyReady = match.TickCount - impactFrame;
                }
                Check.Equal(sweep ? 52d : 58d, stamina);
                Check.Equal(layout == "wall" ? 0d : sweep ? 10d : 24d, impact.Displacement);
                Check.True(playerReady > 0 && enemyReady > 0 && (!sweep || enemyReady > playerReady));
                Console.WriteLine($"PUNCH_KICK_PAIR {layout} {attack} damage={impact.Damage} push={impact.Displacement} stamina={stamina} ready={playerReady}/{enemyReady}");
            }
        }));
    }
}
