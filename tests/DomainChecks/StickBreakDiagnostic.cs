using GeXingzhou.Domain;
using System.Globalization;
using System.Text;
using System.Text.Json;

namespace GeXingzhou.DomainChecks;

public static class StickBreakDiagnostic
{
    private sealed record TraceRun(string Wave, int Layout, string Result, int CompletedTicks, List<Episode> Episodes);

    private sealed record Episode(int Index, int EntryTick, int Frames, double GapXAtEntry, double GapYAtEntry,
        double StaminaAtEntry, string PlayerStateAtEntry, int? PressFrame, int BreakAttacks, int BreakHits,
        int CloseFrames, double MinGapX, double MinGapY, string Branches);

    private sealed record WindowRow(int Delay, bool Pressed, int BreakAttacks, int BreakHits, int? FramesToHit,
        string EnemyStateAtHit, int EnemyGuardFrameAtHit, int EffectiveDamage, int EnemyHealthAfter);

    public static int Run(string[] args)
    {
        int index = Array.IndexOf(args, "--output");
        if (index < 0 || index + 1 >= args.Length) throw new ArgumentException("Supply --output under test-output.");
        var output = Path.GetFullPath(args[index + 1]);
        var boundary = Path.GetFullPath("test-output") + Path.DirectorySeparatorChar;
        if (!output.StartsWith(boundary, StringComparison.OrdinalIgnoreCase) || Directory.Exists(output))
            throw new ArgumentException("Output requires a fresh test-output child directory.");
        Directory.CreateDirectory(output);

        var catalog = CombatChecks.Catalog();
        var equipment = Value(args, "--equipment") ?? "stick/jacket/trainers";
        var slots = equipment.Split('/');
        if (slots.Length != 3) throw new ArgumentException("--equipment expects weapon/coat/shoes.");
        var progress = CombatBalance.Loadouts(catalog).First(p =>
            p.Equipment["weapon"] == slots[0] && p.Equipment["coat"] == slots[1] && p.Equipment["shoes"] == slots[2]);
        var charged = catalog.EquippedMove("charged", catalog.Stats(progress));
        var guard = catalog.Enemies.First(e => e.Id == "guard");

        var window = new List<WindowRow>();
        for (int delay = 0; delay <= 72; delay++) window.Add(Probe(catalog, progress, delay, 28));
        var earliest = new List<WindowRow>();
        for (int delay = 0; delay <= 72; delay++) earliest.Add(Probe(catalog, progress, delay, 27));
        var runs = new List<TraceRun>();
        var customWave = Value(args, "--wave");
        var plan = customWave is null
            ? new[] { ("b1", 0), ("b1", 1), ("b1", 2), ("c1", 0) }
            : new[] { (customWave, int.Parse(Value(args, "--layout") ?? "0")) };
        foreach (var (waveId, layout) in plan)
        {
            var seed = int.TryParse(Value(args, "--seed"), out var custom) ? custom : 1000 + layout * 10;
            var (episodes, lines, result, ticks) = TraceGuardWave(catalog, progress, waveId, layout, 2400, seed);
            runs.Add(new TraceRun(waveId, layout, result, ticks, episodes));
            File.WriteAllLines(Path.Combine(output, $"trace-{waveId}-layout{layout}.txt"), lines, new UTF8Encoding(false));
        }
        File.WriteAllText(Path.Combine(output, "window.json"), JsonSerializer.Serialize(new
        {
            protocol = "stick-break-window-1",
            catalogConfigHash = catalog.ConfigHash,
            wave = "b1",
            equipment = string.Join("/", new[] { "weapon", "coat", "shoes" }.Select(slot => progress.Equipment[slot])),
            chargedMove = new { charged.Startup, charged.Active, charged.Recovery, charged.Cost, charged.Reach, charged.Power },
            guardFrames = guard.GuardFrames,
            rows = window,
            earliestReleaseRows = earliest
        }, new JsonSerializerOptions { WriteIndented = true }));

        int lastSuccess = window.Where(r => r.BreakHits > 0).Select(r => r.Delay).DefaultIfEmpty(-1).Max();
        int lastSuccessEarliest = earliest.Where(r => r.BreakHits > 0).Select(r => r.Delay).DefaultIfEmpty(-1).Max();
        var report = new StringBuilder("# 短棍破势逐帧诊断\n\n");
        report.AppendLine($"配置 SHA256 `{catalog.ConfigHash}`；波次 b1；装备 {string.Join("/", new[] { "weapon", "coat", "shoes" }.Select(slot => progress.Equipment[slot]))}；5 级全奖励。");
        report.AppendLine($"短棍蓄力招式：起手 {charged.Startup} 帧、生效 {charged.Active} 帧、收势 {charged.Recovery} 帧、耐力 {charged.Cost}、距离 {charged.Reach:0.0}、倍率 {charged.Power:0.00}。守势手守势窗口 {guard.GuardFrames} 帧。\n");
        report.AppendLine("## 1. 守势窗口反应曲线（受控条件）\n");
        report.AppendLine("玩家在守势开始时已站在敌人正面 60 单位、纵深对齐、耐力充足；守势第 N 帧开始按住 U，蓄力到自身第 28 帧松开。\n");
        report.AppendLine("| 守势后延迟帧 | 是否按下 | 蓄力出手 | 破势命中 | 按下到命中帧 | 命中时敌人状态 | 命中时守势帧 | 有效伤害 | 敌人剩余生命 |\n| --- | --- | --- | --- | --- | --- | --- | --- | --- |");
        foreach (var row in window)
            report.AppendLine($"| {row.Delay} | {(row.Pressed ? "是" : "否")} | {row.BreakAttacks} | {row.BreakHits} | {(row.FramesToHit?.ToString() ?? "—")} | {row.EnemyStateAtHit} | {row.EnemyGuardFrameAtHit} | {row.EffectiveDamage} | {row.EnemyHealthAfter} |");
        report.AppendLine($"\n最大可破势延迟：策略释放规则（蓄力第 28 帧松开）为 {lastSuccess} 帧（{(lastSuccess < 0 ? 0 : lastSuccess / 60d):0.00} 秒）；最早释放（蓄力第 27 帧松开）为 {lastSuccessEarliest} 帧（{(lastSuccessEarliest < 0 ? 0 : lastSuccessEarliest / 60d):0.00} 秒）。逐行明细见 window.json。\n");
        report.AppendLine("\n## 2. 自然对局守势片段（adaptive 策略）\n");
        report.AppendLine("进入时距离与耐力取守势进入那一帧；蓄力按下帧为守势开始后的帧数；近身帧为同时满足水平距离与纵深差可出手条件的帧数。站位沿用矩阵定义（1 为敌人右移 32，2 为敌人下移 12）。\n");
        foreach (var run in runs)
        {
            report.AppendLine($"### {run.Wave} · 站位 {run.Layout} · 结果 {run.Result} · {run.CompletedTicks} 帧\n");
            report.AppendLine("| # | 进入帧 | 持续帧 | 进入水平差 | 进入纵深差 | 进入耐力 | 进入时玩家状态 | 近身帧 | 最小水平差 | 最小纵深差 | 蓄力按下帧 | 蓄力出手 | 破势命中 | 守势期间分支 |\n| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |");
            foreach (var e in run.Episodes)
                report.AppendLine($"| {e.Index} | {e.EntryTick} | {e.Frames} | {e.GapXAtEntry:0.0} | {e.GapYAtEntry:0.0} | {e.StaminaAtEntry:0.0} | {e.PlayerStateAtEntry} | {e.CloseFrames} | {e.MinGapX:0.0} | {e.MinGapY:0.0} | {(e.PressFrame?.ToString() ?? "—")} | {e.BreakAttacks} | {e.BreakHits} | {e.Branches} |");
            report.AppendLine($"\n守势片段 {run.Episodes.Count} 个，蓄力出手 {run.Episodes.Sum(e => e.BreakAttacks)} 次，破势命中 {run.Episodes.Sum(e => e.BreakHits)} 次，近身帧合计 {run.Episodes.Sum(e => e.CloseFrames)}。逐帧记录见 trace-{run.Wave}-layout{run.Layout}.txt。\n");
        }
        File.WriteAllText(Path.Combine(output, "diagnostic.md"), report.ToString(), new UTF8Encoding(false));

        Console.WriteLine($"STICK_BREAK_PASS runs={runs.Count} episodes={runs.Sum(r => r.Episodes.Count)} lastSuccessDelay={lastSuccess} earliestReleaseDelay={lastSuccessEarliest} output={output}");
        return 0;
    }

    private static string? Value(string[] args, string name)
    {
        int index = Array.IndexOf(args, name);
        return index >= 0 && index + 1 < args.Length ? args[index + 1] : null;
    }

    private static WindowRow Probe(CombatCatalog catalog, CombatProgress progress, int delay, int releaseFrame)
    {
        var match = new CombatMatch(catalog, progress, "b1", randomSeed: 1000);
        var enemy = match.Enemies[0];
        var player = match.Player;
        player.X = enemy.X - 60; player.Y = enemy.Y; player.Facing = 1;
        bool pressed = false;
        int pressActive = -1, hitActive = -1, guardFrameAtHit = -1;
        string stateAtHit = "—";
        for (int step = 0; step < 220 && match.Result == CombatResult.Running; step++)
        {
            CombatInput input = default;
            if (!pressed && enemy.State == CombatState.Guard && enemy.StateFrame >= delay)
            {
                input = new CombatInput(HeavyPressed: true, HeavyHeld: true);
                pressed = true; pressActive = match.Statistics.ActiveFrames;
            }
            else if (player.State == CombatState.Charging)
                input = new CombatInput(HeavyHeld: player.StateFrame < releaseFrame, HeavyReleased: player.StateFrame >= releaseFrame);
            match.Step(input);
            if (hitActive < 0 && match.Statistics.BreakHits > 0)
            {
                hitActive = match.Statistics.ActiveFrames; guardFrameAtHit = enemy.StateFrame;
                stateAtHit = enemy.State.ToString();
            }
        }
        return new WindowRow(delay, pressed, match.Statistics.BreakAttacks, match.Statistics.BreakHits,
            hitActive < 0 || pressActive < 0 ? null : hitActive - pressActive, stateAtHit, guardFrameAtHit,
            match.Statistics.EffectiveDamage, enemy.Health);
    }

    private static (List<Episode>, List<string>, string, int) TraceGuardWave(CombatCatalog catalog, CombatProgress progress,
        string waveId, int layout, int maxSteps, int seed)
    {
        var match = new CombatMatch(catalog, progress, waveId, randomSeed: seed);
        foreach (var e in match.Enemies)
        {
            if (layout == 1) e.X += 32;
            if (layout == 2) e.Y += 12;
            e.ClampPosition();
        }
        var enemy = match.Enemies.First(e => e.Enemy!.Id == "guard");
        var lines = new List<string> { "tick\tenemyState\tenemyFrame\tenemyHealth\tplayerState\tstamina\tgapX\tgapY\tnear\tbranch\tinput" };
        var episodes = new List<Episode>();
        bool active = false;
        int index = 0, entryTick = 0, frames = 0, pressFrame = -1, closeFrames = 0, attemptsAtEntry = 0, hitsAtEntry = 0;
        double gapXAtEntry = 0, gapYAtEntry = 0, staminaAtEntry = 0, minGapX = double.MaxValue, minGapY = double.MaxValue;
        string stateAtEntry = "";
        var branches = new Dictionary<string, int>(StringComparer.Ordinal);
        for (int step = 0; step < maxSteps && match.Result == CombatResult.Running; step++)
        {
            var input = CombatAutomation.Decide(match);
            var p = match.Player;
            double gapX = p.X - enemy.X, gapY = p.Y - enemy.Y;
            bool near = Math.Abs(gapX) <= CombatAutomation.AttackDistance(match, "charged") && Math.Abs(gapY) <= 18;
            string branch = Classify(match, input);
            lines.Add($"{match.TickCount}\t{enemy.State}\t{enemy.StateFrame}\t{enemy.Health}\t{p.State}\t{p.Stamina:0.0}\t{gapX:0.0}\t{gapY:0.0}\t{(near ? 1 : 0)}\t{branch}\t{Describe(input)}");
            match.Step(input);

            if (!active && enemy.State == CombatState.Guard)
            {
                active = true; index++; entryTick = match.TickCount; frames = 0; pressFrame = -1; closeFrames = 0;
                attemptsAtEntry = match.Statistics.BreakAttacks; hitsAtEntry = match.Statistics.BreakHits;
                gapXAtEntry = p.X - enemy.X; gapYAtEntry = p.Y - enemy.Y; staminaAtEntry = p.Stamina;
                stateAtEntry = p.State.ToString(); minGapX = double.MaxValue; minGapY = double.MaxValue;
                branches.Clear();
            }
            if (!active) continue;
            frames++;
            if (near) closeFrames++;
            minGapX = Math.Min(minGapX, Math.Abs(p.X - enemy.X)); minGapY = Math.Min(minGapY, Math.Abs(p.Y - enemy.Y));
            branches[branch] = branches.GetValueOrDefault(branch) + 1;
            if (input.HeavyPressed && pressFrame < 0) pressFrame = frames;
            if (enemy.State != CombatState.Guard)
            {
                episodes.Add(new Episode(index, entryTick, frames, gapXAtEntry, gapYAtEntry, staminaAtEntry, stateAtEntry,
                    pressFrame < 0 ? null : pressFrame, match.Statistics.BreakAttacks - attemptsAtEntry,
                    match.Statistics.BreakHits - hitsAtEntry, closeFrames, minGapX, minGapY,
                    string.Join(" ", branches.OrderByDescending(b => b.Value).Select(b => $"{b.Key}×{b.Value}"))));
                active = false;
            }
        }
        return (episodes, lines, match.Result.ToString(), match.TickCount);
    }

    private static string Classify(CombatMatch match, CombatInput input)
    {
        var p = match.Player;
        if (p.State == CombatState.Charging) return "charging";
        if (p.State == CombatState.Attack) return "combo";
        if (input.GuardHeld) return "guard";
        if (input.HeavyPressed) return "press-heavy";
        if (input.LightPressed) return "press-light";
        if (p.CanAct && p.Stamina < 42) return "retreat";
        return "move";
    }

    private static string Describe(CombatInput input) =>
        string.Join(",", new[] { input.LightPressed ? "L" : "", input.HeavyPressed ? "H+" : "",
            input.HeavyHeld ? "Hhold" : "", input.HeavyReleased ? "H-" : "", input.GuardHeld ? "G" : "",
            input.KickPressed ? "K" : "" }.Where(s => s.Length > 0));
}
