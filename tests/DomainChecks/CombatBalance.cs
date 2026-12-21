using GeXingzhou.Domain;
using System.Globalization;
using System.Text;
using System.Text.Json;

namespace GeXingzhou.DomainChecks;

public sealed record BalanceWave(string Wave, string Result, int HealthStart, int HealthEnd, CombatStatistics Statistics);
public sealed record BalanceAttempt(string Difficulty, string Mode, string Equipment, string Strategy, int Layout, string ConfigHash,
    string Result, int CompletedWaves, int Health, List<BalanceWave> Waves)
{
    public double TotalSeconds => Waves.Sum(w => w.Statistics.TotalSeconds);
}

public static class CombatBalance
{
    private static readonly string[] Strategies = { "light", "adaptive", "counter" };
    public const int SurvivalAttempts = 243;
    public static readonly (string Id, double TargetRate, int MinWins, int MaxWins)[] DifficultyTargets =
    {
        ("story", .80, 190, 199), ("standard", .55, 129, 138), ("challenge", .35, 81, 89)
    };

    public static List<CombatProgress> Loadouts(CombatCatalog catalog)
    {
        var p = CombatProgress.New(catalog);
        foreach (var wave in catalog.Waves) p = p.Reward(wave.Id, catalog);
        var result = new List<CombatProgress>();
        foreach (var weapon in catalog.Items.Where(i => i.Slot == "weapon"))
        foreach (var coat in catalog.Items.Where(i => i.Slot == "coat"))
        foreach (var shoes in catalog.Items.Where(i => i.Slot == "shoes"))
            result.Add(p.Equip(weapon.Id, catalog).Equip(coat.Id, catalog).Equip(shoes.Id, catalog));
        return result;
    }

    public static BalanceAttempt Sample(CombatCatalog catalog, CombatProgress progress, int strategy, int layout, bool survival, string difficulty = "standard")
    {
        if (strategy is < 0 or > 2 || layout is < 0 or > 2) throw new ArgumentOutOfRangeException();
        var difficultyConfig = catalog.ResolveDifficulty(difficulty);
        var challenge = survival ? CombatChallenge.Start(catalog, progress, difficultyConfig.Id) : null;
        var waves = new List<BalanceWave>(); string result = "Won"; int complete = 0, health = catalog.Stats(progress).Health;
        foreach (var wave in catalog.Waves)
        {
            var seed = 1000 + strategy * 100 + layout * 10 + complete;
            var match = challenge?.CreateMatch(seed) ?? new CombatMatch(catalog, progress, wave.Id, randomSeed: seed, difficultyId: difficultyConfig.Id);
            int start = match.Player.Health;
            foreach (var enemy in match.Enemies)
            {
                if (layout == 1) enemy.X += 32;
                if (layout == 2) enemy.Y += 12;
                enemy.ClampPosition();
            }
            var policy = new Policy(strategy);
            for (int step = 0; step < 7200 && match.Result == CombatResult.Running; step++) match.Step(policy.Decide(match));
            result = match.Result == CombatResult.Running ? "Timeout" : match.Result.ToString();
            health = match.Player.Health;
            waves.Add(new(wave.Id, result, start, health, match.Statistics.Copy()));
            if (result != "Won") break;
            complete++;
            if (challenge != null)
            {
                challenge.FinishWave(match);
                if (complete < catalog.Waves.Count) challenge.Continue();
            }
        }
        var equipment = string.Join("/", new[] { "weapon", "coat", "shoes" }.Select(slot => progress.Equipment[slot]));
        return new(difficultyConfig.Id, survival ? "survival" : "replay", equipment, Strategies[strategy], layout, catalog.ConfigHash, result, complete, health, waves);
    }

    private sealed class Policy(int strategy)
    {
        private int previousBlocks, counterUntil;
        public CombatInput Decide(CombatMatch match)
        {
            if (strategy == 1) return CombatAutomation.Decide(match);
            var p = match.Player;
            var e = match.Enemies.Where(e => e.Health > 0).OrderBy(e => Math.Abs(e.X - p.X) + Math.Abs(e.Y - p.Y) * 2).FirstOrDefault();
            if (e == null) return default;
            double dx = e.X - p.X, dy = e.Y - p.Y;
            double x = Math.Abs(dx) > 42 ? Math.Sign(dx) : p.Facing != Math.Sign(dx) ? Math.Sign(dx) * .05 : 0;
            double y = Math.Abs(dy) > 7 ? Math.Clamp(dy / 18, -1, 1) : 0;
            if (p.CanAct && p.Stamina < 42)
                return new(MoveX: p.X < 140 ? 1 : p.X > 1140 ? -1 : -Math.Sign(dx), MoveY: match.TickCount % 300 < 150 ? 1 : -1);
            if (p.State == CombatState.Attack)
                return CombatAutomation.ComboInput(match, dx);
            if (!p.CanAct) return default;
            if (strategy == 2)
            {
                if (match.Statistics.Blocks > previousBlocks) { previousBlocks = match.Statistics.Blocks; counterUntil = match.TickCount + 90; }
                var incoming = match.Enemies.FirstOrDefault(f => f.Health > 0 && f.State == CombatState.Attack &&
                    f.AttackFrame < f.Attack!.Startup + f.LastActiveOffset && Math.Abs(f.X - p.X) <= 75 && Math.Abs(f.Y - p.Y) <= 26);
                if (incoming != null)
                    return new(MoveX: p.Facing != Math.Sign(incoming.X - p.X) ? Math.Sign(incoming.X - p.X) * .05 : 0,
                        GuardHeld: incoming.AttackFrame >= incoming.Attack!.Startup - 4);
                return new(MoveX: x, MoveY: y, LightPressed: match.TickCount <= counterUntil && Math.Abs(dx) <= CombatAutomation.AttackDistance(match) && Math.Abs(dy) <= 18);
            }
            return new(MoveX: x, MoveY: y, LightPressed: Math.Abs(dx) <= CombatAutomation.AttackDistance(match) && Math.Abs(dy) <= 18);
        }
    }

    public static int Run(string[] args)
    {
        int index = Array.IndexOf(args, "--output");
        if (index < 0 || index + 1 >= args.Length) throw new ArgumentException("Supply --output under test-output.");
        var output = Path.GetFullPath(args[index + 1]);
        var boundary = Path.GetFullPath("test-output") + Path.DirectorySeparatorChar;
        if (!output.StartsWith(boundary, StringComparison.OrdinalIgnoreCase) || Directory.Exists(output))
            throw new ArgumentException("Output requires a fresh test-output child directory.");
        Directory.CreateDirectory(output);
        var current = CombatChecks.Catalog();
        var loadouts = Loadouts(current);
        var results = new List<BalanceAttempt>();
        foreach (var arm in DifficultyTargets)
        {
            foreach (var p in loadouts)
            foreach (var survival in new[] { false, true })
            for (int strategy = 0; strategy < 3; strategy++)
            for (int layout = 0; layout < 3; layout++)
                results.Add(Sample(current, p, strategy, layout, survival, arm.Id));
            int wins = results.Count(r => r.Difficulty == arm.Id && r.Mode == "survival" && r.Result == "Won");
            Console.WriteLine($"BALANCE_ARM_PASS difficulty={arm.Id} attempts=486 survival_wins={wins}/{SurvivalAttempts} winrate={Percent(wins, SurvivalAttempts)}");
        }
        File.WriteAllText(Path.Combine(output, "samples.json"), JsonSerializer.Serialize(new
        {
            protocol = "combat-balance-2", strategyVersion = "policies-20261209-3", level = 10, maximumStepsPerWave = 7200,
            assemblyVersion = typeof(CombatBalance).Assembly.GetCustomAttributes(typeof(System.Reflection.AssemblyInformationalVersionAttribute), false)
                .Cast<System.Reflection.AssemblyInformationalVersionAttribute>().FirstOrDefault()?.InformationalVersion,
            strategySha256 = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes("tests/DomainChecks/CombatBalance.cs")
                .Concat(File.ReadAllBytes("scripts/Testing/CombatAutomation.cs")).ToArray())).ToLowerInvariant(),
            storyConfig = current.SourceJson, standardConfig = current.SourceJson, challengeConfig = current.SourceJson, samples = results
        }, new JsonSerializerOptions { WriteIndented = true }));
        var report = new StringBuilder("# 战斗三档难度矩阵测量（combat-balance-2）\n\n自动化控制条件为10级满级全解锁，27搭配 × 3策略（light/adaptive/counter）× 3站位（0/X+32/Y+12）× 2模式（replay单波/survival连战），每档486尝试，三档合计1458尝试，每档最多8波。单波上限7200步，命中停顿计入；同一配对三档使用同一随机种子。结果仅用于自动策略对照，不代替真人试玩。\n\n");
        report.AppendLine($"三档配置均来自当前战斗目录，SHA256 均为 `{current.ConfigHash}`（story / standard / challenge）。策略源码见 tests/DomainChecks/CombatBalance.cs 及 scripts/Testing/CombatAutomation.cs，版本 policies-20261209-3。明细及完整样本保存在本地 samples.json。\n");
        report.AppendLine("## survival 主表（每档243次）\n\n| 难度 | 目标胜率 | 目标区间 | 胜/败/超时 | 胜率 | 平均完成波 | 目标判定 |\n| --- | --- | --- | --- | --- | --- | --- |");
        foreach (var arm in DifficultyTargets)
        {
            var rows = results.Where(r => r.Difficulty == arm.Id && r.Mode == "survival").ToArray();
            int wins = rows.Count(r => r.Result == "Won");
            bool pass = wins >= arm.MinWins && wins <= arm.MaxWins;
            report.AppendLine($"| {arm.Id} | {Percent(arm.TargetRate)} | {arm.MinWins}-{arm.MaxWins} | {Wins(rows)} | {Percent(wins, rows.Length)} | {AverageCompleted(rows)} | {(pass ? "达标" : "未达标")} |");
        }
        report.AppendLine("\n## survival 按策略\n\n| 难度 | 策略 | 胜/败/超时 | 胜率 | 胜利平均总秒 | 平均完成波 |\n| --- | --- | --- | --- | --- | --- |");
        foreach (var arm in DifficultyTargets)
        foreach (var strategy in Strategies)
        {
            var rows = results.Where(r => r.Difficulty == arm.Id && r.Mode == "survival" && r.Strategy == strategy).ToArray();
            report.AppendLine($"| {arm.Id} | {strategy} | {Wins(rows)} | {Percent(rows.Count(r => r.Result == "Won"), rows.Length)} | {WinSeconds(rows)} | {AverageCompleted(rows)} |");
        }
        report.AppendLine("\n## survival 按武器\n\n| 难度 | 武器 | 胜/败/超时 | 胜率 | 胜利平均总秒 | 平均完成波 |\n| --- | --- | --- | --- | --- | --- |");
        foreach (var arm in DifficultyTargets)
        foreach (var weapon in new[] { "wraps", "gloves", "stick" })
        {
            var rows = results.Where(r => r.Difficulty == arm.Id && r.Mode == "survival" && r.Equipment.StartsWith(weapon + "/", StringComparison.Ordinal)).ToArray();
            report.AppendLine($"| {arm.Id} | {weapon} | {Wins(rows)} | {Percent(rows.Count(r => r.Result == "Won"), rows.Length)} | {WinSeconds(rows)} | {AverageCompleted(rows)} |");
        }
        report.AppendLine("\n## survival 27 搭配\n\n每行固定 3 策略 × 3 站位 = 9 次尝试。\n\n| 难度 | 武器/上衣/鞋 | 胜/败/超时 | 胜率 | 胜利平均总秒 | 平均完成波 | 平均结束生命 |\n| --- | --- | --- | --- | --- | --- | --- |");
        foreach (var arm in DifficultyTargets)
        foreach (var loadout in loadouts)
        {
            var equipment = string.Join("/", new[] { "weapon", "coat", "shoes" }.Select(slot => loadout.Equipment[slot]));
            var rows = results.Where(r => r.Difficulty == arm.Id && r.Mode == "survival" && r.Equipment == equipment).ToArray();
            report.AppendLine($"| {arm.Id} | {equipment} | {Wins(rows)} | {Percent(rows.Count(r => r.Result == "Won"), rows.Length)} | {WinSeconds(rows)} | {AverageCompleted(rows)} | {rows.Average(r => r.Health).ToString("0.0", CultureInfo.InvariantCulture)} |");
        }
        report.AppendLine("\n## replay 参考表\n\n每档 replay 为单波参考，不计入目标判定。\n\n| 难度 | 策略 | 胜/败/超时 | 胜率 | 胜利平均总秒 | 平均完成波 |\n| --- | --- | --- | --- | --- | --- |");
        foreach (var arm in DifficultyTargets)
        foreach (var strategy in Strategies)
        {
            var rows = results.Where(r => r.Difficulty == arm.Id && r.Mode == "replay" && r.Strategy == strategy).ToArray();
            report.AppendLine($"| {arm.Id} | {strategy} | {Wins(rows)} | {Percent(rows.Count(r => r.Result == "Won"), rows.Length)} | {WinSeconds(rows)} | {AverageCompleted(rows)} |");
        }
        File.WriteAllText(Path.Combine(output, "summary.md"), report.ToString(), new UTF8Encoding(false));
        bool allPass = DifficultyTargets.All(arm =>
        {
            int wins = results.Count(r => r.Difficulty == arm.Id && r.Mode == "survival" && r.Result == "Won");
            if (wins >= arm.MinWins && wins <= arm.MaxWins) return true;
            Console.WriteLine($"BALANCE_TARGET_MISS difficulty={arm.Id} wins={wins} target={arm.MinWins}-{arm.MaxWins}");
            return false;
        });
        if (!allPass) return 2;
        Console.WriteLine($"BALANCE_PASS attempts={results.Count} waves={results.Sum(r => r.Waves.Count)} output={output}");
        return 0;
    }

    private static string Percent(double rate) => (rate * 100).ToString("0.0", CultureInfo.InvariantCulture) + "%";
    private static string Percent(int wins, int total) => Percent((double)wins / total);
    private static string Wins(IReadOnlyCollection<BalanceAttempt> rows) =>
        $"{rows.Count(r => r.Result == "Won")}/{rows.Count(r => r.Result == "Lost")}/{rows.Count(r => r.Result == "Timeout")}";
    private static string AverageCompleted(IReadOnlyCollection<BalanceAttempt> rows) =>
        rows.Average(r => r.CompletedWaves).ToString("0.00", CultureInfo.InvariantCulture);
    private static string WinSeconds(IReadOnlyCollection<BalanceAttempt> rows)
    {
        var wins = rows.Where(r => r.Result == "Won").ToArray();
        return wins.Length > 0 ? wins.Average(r => r.TotalSeconds).ToString("0.0", CultureInfo.InvariantCulture) : "暂无";
    }
}
