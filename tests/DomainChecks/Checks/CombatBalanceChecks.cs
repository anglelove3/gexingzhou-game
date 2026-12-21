using GeXingzhou.Domain;
using System.Globalization;

namespace GeXingzhou.DomainChecks;

public static class CombatBalanceChecks
{
    public static void Register(List<(string, string, Action)> tests)
    {
        tests.Add(("CombatBalance", "ControlledSampleIsDeterministic", () =>
        {
            var c = CombatChecks.Catalog(); var p = CombatChallengeChecks.Complete(c);
            var a = CombatBalance.Sample(c, p, 1, 0, true);
            var b = CombatBalance.Sample(c, p, 1, 0, true);
            Check.Equal("standard", a.Difficulty);
            Check.Equal("survival", a.Mode);
            Check.Equal("Won", a.Result); Check.Equal(c.Waves.Count, a.CompletedWaves);
            Check.Equal(a.TotalSeconds, b.TotalSeconds); Check.Equal(a.Health, b.Health);
            Check.Equal(c.ConfigHash, a.ConfigHash);
            Check.Equal(a.Waves[0].HealthEnd, a.Waves[1].HealthStart);
        }));
        tests.Add(("CombatBalance", "ThreeDifficultyArmsAndTargets", () =>
        {
            var c = CombatChecks.Catalog();
            Check.Equal(243, CombatBalance.SurvivalAttempts);
            Check.Equal("story,standard,challenge", string.Join(",", CombatBalance.DifficultyTargets.Select(t => t.Id)));
            Check.Equal("0.8,0.55,0.35", string.Join(",", CombatBalance.DifficultyTargets.Select(t => t.TargetRate.ToString(CultureInfo.InvariantCulture))));
            Check.Equal("190-199,129-138,81-89", string.Join(",", CombatBalance.DifficultyTargets.Select(t => $"{t.MinWins}-{t.MaxWins}")));
            var standard = c.Difficulty("standard");
            Check.True(standard.DamageTaken == 1 && standard.EnemyHealth == 1 && standard.EnemyAttack == 1 && standard.WarningScale == 1 &&
                standard.IntervalScale == 1 && standard.GuardFramesScale == 1 && standard.PermitGapScale == 1 && standard.RetreatScale == 1,
                "标准档八项必须全为 1");
            Check.Equal(27, CombatBalance.Loadouts(c).Count);
        }));
        tests.Add(("CombatBalance", "SamplePassesDifficultyAndKeepsSeed", () =>
        {
            var c = CombatChecks.Catalog(); var p = CombatChallengeChecks.Complete(c);
            foreach (var difficulty in new[] { "story", "standard", "challenge" })
            {
                var replay = CombatBalance.Sample(c, p, 1, 0, false, difficulty);
                var repeat = CombatBalance.Sample(c, p, 1, 0, false, difficulty);
                Check.Equal(difficulty, replay.Difficulty);
                Check.Equal("replay", replay.Mode);
                Check.True(replay.Waves.Count >= 1 && replay.Waves.Count <= c.Waves.Count, "Replay sample wave count out of range");
                Check.Equal(replay.TotalSeconds, repeat.TotalSeconds);
                Check.Equal(replay.Health, repeat.Health);
                Check.Equal(c.ConfigHash, replay.ConfigHash);
            }
            var survival = CombatBalance.Sample(c, p, 1, 0, true, "story");
            Check.Equal("story", survival.Difficulty);
            Check.Equal("survival", survival.Mode);
            ThrowsWith(() => CombatBalance.Sample(c, p, 1, 0, true, "x"), "未知难度 x");
            ThrowsWith(() => CombatBalance.Sample(c, p, 1, 0, false, "x"), "未知难度 x");
        }));
        tests.Add(("CombatBalance", "PolicyClosesToActualWeaponReach", () =>
        {
            var c = CombatChecks.Catalog(); var p = CombatChallengeChecks.Complete(c).Equip("gloves", c);
            var match = new CombatMatch(c, p, "a1");
            match.Enemies[0].X = match.Player.X + c.EquippedMove("light1", match.Player.Stats).Reach + 2;
            match.Enemies[0].Y = match.Player.Y;
            var input = CombatAutomation.Decide(match);
            Check.True(!input.LightPressed && input.MoveX > 0);
        }));
    }

    private static void ThrowsWith(Action action, string message)
    {
        try { action(); }
        catch (ArgumentException ex) { Check.Equal(message, ex.Message); return; }
        throw new InvalidOperationException("Expected ArgumentException: " + message);
    }
}
