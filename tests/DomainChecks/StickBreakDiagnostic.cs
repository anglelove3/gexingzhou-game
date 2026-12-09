using GeXingzhou.Domain;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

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

    private sealed record ReachRow(string Policy, string Axis, double Value, string Equipment, int Layout, int Seed,
        string Result, int Ticks, int OpeningEntryTick, int OpeningFrames, double GapAtEntry, double MinGap, int NearFrames,
        int PressFrame, int OpeningBreakAttacks, int OpeningBreakHits, int TotalBreakAttacks, int TotalBreakHits);

    public static int RunReach(string[] args)
    {
        int index = Array.IndexOf(args, "--output");
        if (index < 0 || index + 1 >= args.Length) throw new ArgumentException("Supply --output under test-output.");
        var output = Path.GetFullPath(args[index + 1]);
        var boundary = Path.GetFullPath("test-output") + Path.DirectorySeparatorChar;
        if (!output.StartsWith(boundary, StringComparison.OrdinalIgnoreCase) || Directory.Exists(output))
            throw new ArgumentException("Output requires a fresh test-output child directory.");
        Directory.CreateDirectory(output);

        var baseCatalog = CombatChecks.Catalog();
        int baseFrames = baseCatalog.Enemies.First(e => e.Id == "guard").GuardFrames;
        int gapFrom = Int(args, "--gap-from", 430), gapTo = Int(args, "--gap-to", 100), gapStep = Int(args, "--gap-step", 10);
        int framesFrom = Int(args, "--frames-from", baseFrames), framesTo = Int(args, "--frames-to", 240),
            framesStep = Int(args, "--frames-step", 4);
        var rows = new List<ReachRow>();
        var policies = new[] { "inrange", "precharge" };

        foreach (var policy in policies)
        {
            for (int gap = gapFrom; gap >= gapTo; gap -= gapStep)
                foreach (var progress in StickLoadouts(baseCatalog))
                for (int layout = 0; layout < 3; layout++)
                    rows.Add(ReachRun(baseCatalog, progress, layout, 1100 + layout * 10, policy, "gap", gap, gap));

            for (int frames = framesFrom; frames <= framesTo; frames += framesStep)
            {
                var catalog = frames == baseFrames ? baseCatalog : CatalogWithGuardFrames(frames);
                foreach (var progress in StickLoadouts(catalog))
                for (int layout = 0; layout < 3; layout++)
                    rows.Add(ReachRun(catalog, progress, layout, 1100 + layout * 10, policy, "frames", frames, null));
            }
        }

        var equipment = rows.Select(r => r.Equipment).Distinct().OrderBy(e => e, StringComparer.Ordinal).ToList();
        var report = new StringBuilder("# b1 破势可达性扫描\n\n");
        report.AppendLine($"发行配置 SHA256 `{baseCatalog.ConfigHash}`；波次 b1；武器固定练习短棍，9 种衣鞋组合 × 3 站位；种子 1100 + 站位×10；单局上限 2400 步。");
        report.AppendLine($"当前出生水平差 430（站位 1 为 462）、守势窗口 {baseFrames} 帧。出生差与守势帧都是测量用覆盖，不写入 content/combat/combat.json；覆盖后的目录哈希与发行配置不同。");
        report.AppendLine("两种按键时机：**就近按下**是 adaptive 策略，走到蓄力出手距离且守势生效才按 U；**预先蓄力**是守势一开始就按 U 并边走边蓄力，蓄力到自身第 28 帧松开。后者更接近知道机制的真人。\n");
        report.AppendLine("## 1. 各装备的最小改动量\n");
        report.AppendLine("“开局守势”指第 1 帧开始的那次守势窗口；“任意守势”包含守势手恢复后再次进入的窗口。三个站位都出现破势命中才算可达。\n");
        report.AppendLine("| 装备 | 就近按下：最大出生差 | 预先蓄力：最大出生差 | 就近按下：最小守势帧 | 预先蓄力：最小守势帧 |\n| --- | --- | --- | --- | --- |");
        foreach (var item in equipment)
            report.AppendLine($"| {item} | {Show(GapThreshold(rows, item, "inrange", true))} | {Show(GapThreshold(rows, item, "precharge", true))} | {Show(FramesThreshold(rows, item, "inrange", true))} | {Show(FramesThreshold(rows, item, "precharge", true))} |");
        report.AppendLine("\n## 2. 出生差梯度（守势窗口保持发行值）\n");
        report.AppendLine("| 出生水平差 | 就近按下：开局破势 | 就近按下：任意破势 | 预先蓄力：开局破势 | 预先蓄力：任意破势 |\n| --- | --- | --- | --- | --- |");
        foreach (var value in rows.Where(r => r.Axis == "gap").Select(r => r.Value).Distinct().OrderByDescending(v => v))
        {
            var inrange = rows.Where(r => r.Axis == "gap" && r.Policy == "inrange" && r.Value == value).ToList();
            var precharge = rows.Where(r => r.Axis == "gap" && r.Policy == "precharge" && r.Value == value).ToList();
            report.AppendLine($"| {value:0} | {inrange.Count(r => r.OpeningBreakHits > 0)}/{inrange.Count} | {inrange.Count(r => r.TotalBreakHits > 0)}/{inrange.Count} | {precharge.Count(r => r.OpeningBreakHits > 0)}/{precharge.Count} | {precharge.Count(r => r.TotalBreakHits > 0)}/{precharge.Count} |");
        }
        report.AppendLine("\n## 3. 守势帧梯度（出生差保持发行值）\n");
        report.AppendLine("| 守势帧 | 就近按下：开局破势 | 就近按下：任意破势 | 预先蓄力：开局破势 | 预先蓄力：任意破势 |\n| --- | --- | --- | --- | --- |");
        foreach (var value in rows.Where(r => r.Axis == "frames").Select(r => r.Value).Distinct().OrderBy(v => v))
        {
            var inrange = rows.Where(r => r.Axis == "frames" && r.Policy == "inrange" && r.Value == value).ToList();
            var precharge = rows.Where(r => r.Axis == "frames" && r.Policy == "precharge" && r.Value == value).ToList();
            report.AppendLine($"| {value:0} | {inrange.Count(r => r.OpeningBreakHits > 0)}/{inrange.Count} | {inrange.Count(r => r.TotalBreakHits > 0)}/{inrange.Count} | {precharge.Count(r => r.OpeningBreakHits > 0)}/{precharge.Count} | {precharge.Count(r => r.TotalBreakHits > 0)}/{precharge.Count} |");
        }
        report.AppendLine("\n逐行明细见 reach.json。站位沿用矩阵定义（1 为敌人右移 32，2 为敌人下移 12），覆盖出生差后再套用站位偏移。");
        File.WriteAllText(Path.Combine(output, "reach.md"), report.ToString(), new UTF8Encoding(false));
        File.WriteAllText(Path.Combine(output, "reach.json"), JsonSerializer.Serialize(new
        {
            protocol = "stick-break-b1-reach-2",
            catalogConfigHash = baseCatalog.ConfigHash,
            wave = "b1",
            guardFrames = baseFrames,
            spawnGap = 430,
            rows
        }, new JsonSerializerOptions { WriteIndented = true }));

        Console.WriteLine($"B1_REACH_PASS rows={rows.Count} loadouts={equipment.Count} output={output}");
        return 0;
    }

    private static string Show(double? value) => value is double v ? v.ToString("0", CultureInfo.InvariantCulture) : "—";

    private static int Int(string[] args, string name, int fallback) =>
        int.TryParse(Value(args, name), out var parsed) ? parsed : fallback;

    private static double? GapThreshold(List<ReachRow> rows, string equipment, string policy, bool opening)
    {
        foreach (var value in rows.Where(r => r.Axis == "gap" && r.Equipment == equipment && r.Policy == policy)
                     .Select(r => r.Value).Distinct().OrderByDescending(v => v))
        {
            var group = rows.Where(r => r.Axis == "gap" && r.Equipment == equipment && r.Policy == policy && r.Value == value).ToList();
            if (group.Count == 3 && group.All(r => (opening ? r.OpeningBreakHits : r.TotalBreakHits) > 0)) return value;
        }
        return null;
    }

    private static double? FramesThreshold(List<ReachRow> rows, string equipment, string policy, bool opening)
    {
        foreach (var value in rows.Where(r => r.Axis == "frames" && r.Equipment == equipment && r.Policy == policy)
                     .Select(r => r.Value).Distinct().OrderBy(v => v))
        {
            var group = rows.Where(r => r.Axis == "frames" && r.Equipment == equipment && r.Policy == policy && r.Value == value).ToList();
            if (group.Count == 3 && group.All(r => (opening ? r.OpeningBreakHits : r.TotalBreakHits) > 0)) return value;
        }
        return null;
    }

    private static List<CombatProgress> StickLoadouts(CombatCatalog catalog) =>
        CombatBalance.Loadouts(catalog).Where(p => p.Equipment["weapon"] == "stick").ToList();

    private static CombatCatalog CatalogWithGuardFrames(int frames)
    {
        var node = JsonNode.Parse(File.ReadAllText("content/combat/combat.json"))!.AsObject();
        var guard = node["enemies"]!.AsArray().First(e => e!["id"]!.GetValue<string>() == "guard")!.AsObject();
        guard["guardFrames"] = frames;
        return CombatCatalog.Parse(node.ToJsonString());
    }

    private static ReachRow ReachRun(CombatCatalog catalog, CombatProgress progress, int layout, int seed,
        string policy, string axis, double value, double? spawnGap)
    {
        var match = new CombatMatch(catalog, progress, "b1", randomSeed: seed);
        var guard = match.Enemies.First(e => e.Enemy!.Id == "guard");
        if (spawnGap is double gap) guard.X = match.Player.X + gap;
        foreach (var e in match.Enemies)
        {
            if (layout == 1) e.X += 32;
            if (layout == 2) e.Y += 12;
            e.ClampPosition();
        }
        double chargedDistance = CombatAutomation.AttackDistance(match, "charged");
        bool precharge = policy == "precharge", pressedThisWindow = false;
        bool active = false, closed = false;
        int entryTick = 0, frames = 0, nearFrames = 0, pressFrame = -1, attemptsAtEntry = 0, hitsAtEntry = 0;
        int openingAttacks = 0, openingHits = 0;
        double gapAtEntry = 0, minGap = 0;
        for (int step = 0; step < 2400 && match.Result == CombatResult.Running; step++)
        {
            if (guard.State != CombatState.Guard) pressedThisWindow = false;
            var input = precharge
                ? PrechargeDecide(match, guard.State == CombatState.Guard && !pressedThisWindow)
                : CombatAutomation.Decide(match);
            if (input.HeavyPressed) pressedThisWindow = true;
            var p = match.Player;
            double gapX = Math.Abs(p.X - guard.X), gapY = Math.Abs(p.Y - guard.Y);
            if (!active && !closed && guard.State == CombatState.Guard)
            {
                active = true; entryTick = match.TickCount; frames = 0; nearFrames = 0; pressFrame = -1;
                attemptsAtEntry = match.Statistics.BreakAttacks; hitsAtEntry = match.Statistics.BreakHits;
                gapAtEntry = gapX; minGap = gapX;
            }
            if (active)
            {
                frames++;
                if (gapX <= chargedDistance && gapY <= 18) nearFrames++;
                minGap = Math.Min(minGap, gapX);
                if (input.HeavyPressed && pressFrame < 0) pressFrame = frames;
            }
            match.Step(input);
            if (active && guard.State != CombatState.Guard)
            {
                openingAttacks = match.Statistics.BreakAttacks - attemptsAtEntry;
                openingHits = match.Statistics.BreakHits - hitsAtEntry;
                active = false; closed = true;
            }
        }
        if (active)
        {
            openingAttacks = match.Statistics.BreakAttacks - attemptsAtEntry;
            openingHits = match.Statistics.BreakHits - hitsAtEntry;
        }
        return new ReachRow(policy, axis, value, string.Join("/", new[] { "weapon", "coat", "shoes" }.Select(slot => progress.Equipment[slot])),
            layout, seed, match.Result.ToString(), match.TickCount, entryTick, frames, gapAtEntry, minGap, nearFrames,
            pressFrame, openingAttacks, openingHits, match.Statistics.BreakAttacks, match.Statistics.BreakHits);
    }

    private static CombatInput PrechargeDecide(CombatMatch match, bool pressNow)
    {
        var p = match.Player;
        var e = match.Enemies.Where(f => f.Health > 0)
            .OrderBy(f => Math.Abs(f.X - p.X) + Math.Abs(f.Y - p.Y) * 2).FirstOrDefault();
        if (e == null) return default;
        double dx = e.X - p.X, dy = e.Y - p.Y;
        double x = Math.Abs(dx) > 42 ? Math.Sign(dx) : p.Facing != Math.Sign(dx) ? Math.Sign(dx) * .05 : 0;
        double y = Math.Abs(dy) > 7 ? Math.Clamp(dy / 18, -1, 1) : 0;
        if (p.State == CombatState.Charging)
            return new CombatInput(MoveX: x, MoveY: y, HeavyHeld: p.StateFrame < 28, HeavyReleased: p.StateFrame >= 28);
        if (!p.CanAct) return default;
        if (pressNow) return new CombatInput(MoveX: x, MoveY: y, HeavyPressed: true, HeavyHeld: true);
        return new CombatInput(MoveX: x, MoveY: y);
    }
}
