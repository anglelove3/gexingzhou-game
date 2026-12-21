using System.Text.Json;
using GeXingzhou.Domain;

namespace GeXingzhou.DomainChecks;

public static class FieldConflictFactoryChecks
{
    private static string Snapshot(CombatMatch match) => JsonSerializer.Serialize(new
    {
        match.TickCount,
        Result = match.Result.ToString(),
        Player = new object[] { match.Player.X, match.Player.Y, match.Player.Health, match.Player.Stamina, (int)match.Player.State },
        Enemies = match.Enemies.Select(e => new object[] { e.X, e.Y, e.Health, e.Stamina, (int)e.State }).ToArray(),
        match.Statistics
    });

    private static void ThrowsWith(Action action, string message)
    {
        try { action(); }
        catch (ArgumentException ex)
        {
            if (ex.Message == message) return;
            throw new Exception($"Expected \"{message}\" but got \"{ex.Message}\".");
        }
        throw new Exception($"Expected ArgumentException \"{message}\" but nothing was thrown.");
    }

    public static void Register(List<(string, string, Action)> tests)
    {
        tests.Add(("FieldConflict", "EncounterFactoryShapeAndBounds", () =>
        {
            var c = CombatChecks.Catalog();
            var progress = CombatProgress.New(c);
            Check.Throws<ArgumentException>(() => c.Wave("field_conflict"));
            Check.Throws<ArgumentException>(() => CombatMatch.CreateFieldConflict(c, progress with { Experience = 1 }));
            var match = CombatMatch.CreateFieldConflict(c, progress);
            Check.Equal("field_conflict", match.Wave.Id);
            Check.Equal("围挡前", match.Wave.Name);
            Check.Equal(0, match.Wave.Experience);
            Check.Equal(0, match.Wave.Items.Length);
            Check.Equal(2, match.Enemies.Count);
            Check.Equal("guard,grabber", string.Join(",", match.Enemies.Select(e => e.Enemy!.Id)));
            Check.Equal("围挡前的工头,拦路的工友", string.Join(",", match.Enemies.Select(e => e.Name)));
            Check.Equal("钟不动,铁抱（暂名）", string.Join(",", match.Enemies.Select(e => e.Enemy!.Name)));
            Check.Equal(c.Stats(progress), match.Player.Stats);
            Check.Equal(c.Stats(progress).Health, match.Player.Health);
            Check.Equal("standard", match.Difficulty.Id);
            var bounds = new CombatBounds(440, 458, 660, 552);
            var bounded = CombatMatch.CreateEncounter(c, progress, "field_conflict", bounds);
            Check.Equal(bounds.Left, bounded.Player.X);
            Check.True(bounded.Enemies.All(e => e.X == bounds.Right && e.Y >= bounds.Top && e.Y <= bounds.Bottom), "Encounter factory bounds clamp broke");
        }));

        tests.Add(("FieldConflict", "EncounterFactoryDifficultyAndValidation", () =>
        {
            var c = CombatChecks.Catalog();
            var progress = CombatProgress.New(c);
            foreach (var (difficulty, taken, guardHealth, guardAttack, grabberHealth, grabberAttack) in new (string, double, int, int, int, int)[]
            {
                ("story", .6d, 94, 14, 135, 17),
                ("standard", 1d, 104, 16, 150, 20),
                ("challenge", 1.55d, 146, 18, 210, 23)
            })
            {
                var match = CombatMatch.CreateEncounter(c, progress, "field_conflict", difficultyId: difficulty);
                Check.Equal(difficulty, match.Difficulty.Id);
                Check.Equal(taken, match.Difficulty.DamageTaken);
                Check.Equal(taken, match.Player.DamageTakenScale);
                var guard = match.Enemies.Single(e => e.Enemy!.Id == "guard");
                Check.Equal(guardHealth, guard.Enemy!.Health);
                Check.Equal(guardAttack, guard.Enemy.Attack);
                Check.Equal(guardHealth, guard.Health);
                Check.Equal(guardAttack, guard.Stats.Attack);
                var grabber = match.Enemies.Single(e => e.Enemy!.Id == "grabber");
                Check.Equal(grabberHealth, grabber.Enemy!.Health);
                Check.Equal(grabberAttack, grabber.Enemy.Attack);
                Check.Equal(grabberHealth, grabber.Health);
                Check.Equal(grabberAttack, grabber.Stats.Attack);
                var shortcut = CombatMatch.CreateFieldConflict(c, progress, difficultyId: difficulty);
                Check.Equal(difficulty, shortcut.Difficulty.Id);
                Check.Equal(guardHealth, shortcut.Enemies[0].Health);
                Check.Equal(grabberHealth, shortcut.Enemies[1].Health);
            }
            ThrowsWith(() => CombatMatch.CreateEncounter(c, progress, "x"), "未知遭遇 x");
            ThrowsWith(() => CombatMatch.CreateFieldConflict(c, progress, difficultyId: "x"), "未知难度 x");
            var invalid = progress with { RunId = "bad" };
            Check.Throws<ArgumentException>(() => CombatMatch.CreateEncounter(c, invalid, "field_conflict"));
            Check.Throws<ArgumentException>(() => CombatMatch.CreateFieldConflict(c, invalid));
        }));

        tests.Add(("FieldConflict", "EncounterFactoryLeavesProgressAndReproducible", () =>
        {
            var c = CombatChecks.Catalog();
            var progress = CombatChallengeChecks.Complete(c);
            var before = JsonSerializer.Serialize(progress);
            var match = CombatMatch.CreateFieldConflict(c, progress);
            foreach (var enemy in match.Enemies)
                enemy.ReceiveHit(match.Player, c.Move("heavy") with { Power = 1000 });
            match.Step(default);
            Check.Equal(CombatResult.Won, match.Result);
            Check.Equal(before, JsonSerializer.Serialize(progress));
            Check.Equal<string?>(null, progress.Validate(c));

            var bounds = new CombatBounds(440, 458, 660, 552);
            var left = CombatMatch.CreateFieldConflict(c, progress, bounds);
            var right = CombatMatch.CreateFieldConflict(c, progress, bounds);
            int ticks = 0;
            while (ticks < 7200 && left.Result == CombatResult.Running)
            {
                left.Step(CombatAutomation.Decide(left));
                right.Step(CombatAutomation.Decide(right));
                ticks++;
                Check.Equal(Snapshot(left), Snapshot(right));
            }
            Check.True(left.Result != CombatResult.Running, "遭遇战在 7200 帧内应出结果");
            Check.Equal(left.Result, right.Result);
            Check.Equal(Snapshot(left), Snapshot(right));
        }));
    }
}
