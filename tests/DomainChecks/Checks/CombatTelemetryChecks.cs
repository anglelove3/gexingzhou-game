using System.Text.Json;
using GeXingzhou.Domain;

namespace GeXingzhou.DomainChecks;

public static class CombatTelemetryChecks
{
    private static string Temp() => Path.GetFullPath(Path.Combine("test-output", "telemetry-" + Guid.NewGuid().ToString("N")));

    private static CombatTelemetryRecord Record(CombatCatalog c, string mode = "practice")
    {
        var match = new CombatMatch(c, CombatProgress.New(c), "a1");
        match.Step(default);
        var stats = match.Statistics.Copy();
        return new CombatTelemetryRecord
        {
            Sequence = 1,
            CombatVersion = c.Version, BalanceVersion = c.BalanceVersion, ConfigHash = c.ConfigHash,
            PlaythroughId = "test-run", Mode = mode, Difficulty = "standard", WaveId = "a1",
            OpponentIds = new[] { "quick" }, Level = 1,
            Equipment = new CombatTelemetryEquipment { Weapon = "wraps", Coat = "jacket", Shoes = "trainers" },
            Result = "won", PlayerHealthEnd = match.Player.Health,
            ActiveSeconds = stats.ActiveSeconds, TotalSeconds = stats.TotalSeconds, Statistics = stats,
            ChallengeAttemptId = mode == "challenge" ? new string('a', 32) : null,
            WaveIndex = mode == "challenge" ? 0 : null
        };
    }

    public static void Register(List<(string Group, string Name, Action Run)> tests)
    {
        tests.Add(("CombatTelemetry", "ValidRecordAndFieldBounds", () =>
        {
            var c = CombatChecks.Catalog();
            var record = Record(c);
            Check.Equal<string?>(null, record.Validate());
            foreach (var mode in new[] { "story_spar", "street_duel", "street_pair", "evening_duel", "practice", "wasteland_conflict" })
                Check.Equal<string?>(null, (record with { Mode = mode }).Validate());
            var challenge = Record(c, "challenge");
            Check.Equal<string?>(null, challenge.Validate());
            Check.True((challenge with { ChallengeAttemptId = null }).Validate() != null, "Challenge must carry attempt id");
            Check.True((challenge with { ChallengeAttemptId = new string('A', 32) }).Validate() != null, "Attempt id must be lowercase hex");
            Check.True((challenge with { WaveIndex = -1 }).Validate() != null, "Wave index must be non-negative");
            Check.True((record with { ChallengeAttemptId = new string('a', 32) }).Validate() != null, "Non-challenge must not carry attempt id");
            Check.True((record with { WaveIndex = 0 }).Validate() != null, "Non-challenge must not carry wave index");

            var invalid = new[]
            {
                record with { SchemaVersion = 2 },
                record with { ContentVersion = "vs01-0.5" },
                record with { CombatVersion = "Bad Version" },
                record with { ConfigHash = "abc" },
                record with { PlaythroughId = "bad id" },
                record with { Sequence = 0 },
                record with { Mode = "unknown" },
                record with { Mode = "challenge" },
                record with { Difficulty = "hard" },
                record with { WaveId = "" },
                record with { OpponentIds = Array.Empty<string>() },
                record with { OpponentIds = new[] { "Quick" } },
                record with { Level = 0 },
                record with { Level = 11 },
                record with { Equipment = new CombatTelemetryEquipment { Weapon = "wraps", Coat = "jacket", Shoes = "boots" } },
                record with { Result = "draw" },
                record with { PlayerHealthEnd = -1 },
                record with { ActiveSeconds = -0.1 },
                record with { TotalSeconds = double.NaN },
                record with { ActiveSeconds = 2, TotalSeconds = 1 },
                record with { Statistics = null }
            };
            for (int i = 0; i < invalid.Length; i++)
                Check.True(invalid[i].Validate() != null, "Expected invalid telemetry #" + i);

            var badStats = JsonSerializer.Deserialize<CombatStatistics>("{\"ActiveFrames\":10,\"TotalFrames\":5}")!;
            Check.True((record with { Statistics = badStats }).Validate() != null, "Invalid statistics must be rejected");
        }));

        tests.Add(("CombatTelemetry", "DisabledCreatesNothing", () =>
        {
            var dir = Temp();
            var r = new LocalCombatTelemetry(dir);
            var result = r.TryAppend(Record(CombatChecks.Catalog()));
            Check.True(result.Success);
            Check.Equal("记录已关闭。", result.Message);
            Check.True(!Directory.Exists(dir));
        }));

        tests.Add(("CombatTelemetry", "AppendSnakeCaseAndSequenceRestore", () =>
        {
            var c = CombatChecks.Catalog();
            var sample = Record(c);
            var dir = Temp();
            var r = new LocalCombatTelemetry(dir, true);
            var first = r.TryAppend(sample);
            Check.True(first.Success);
            Check.Equal("已记录。", first.Message);
            Check.True(r.TryAppend(Record(c, "challenge")).Success);
            var source = Path.Combine(dir, "combat.jsonl");
            var lines = File.ReadAllLines(source);
            Check.Equal(2, lines.Length);
            using (var doc = JsonDocument.Parse(lines[0]))
            {
                var root = doc.RootElement;
                Check.Equal(1, root.GetProperty("schema_version").GetInt32());
                Check.Equal("vs01-0.6", root.GetProperty("content_version").GetString()!);
                Check.Equal(c.Version, root.GetProperty("combat_version").GetString()!);
                Check.Equal(c.BalanceVersion, root.GetProperty("balance_version").GetString()!);
                Check.Equal(c.ConfigHash, root.GetProperty("config_hash").GetString()!);
                Check.Equal("test-run", root.GetProperty("playthrough_id").GetString()!);
                Check.Equal(1L, root.GetProperty("sequence").GetInt64());
                Check.Equal("practice", root.GetProperty("mode").GetString()!);
                Check.Equal("standard", root.GetProperty("difficulty").GetString()!);
                Check.Equal("a1", root.GetProperty("wave_id").GetString()!);
                Check.Equal("quick", root.GetProperty("opponent_ids")[0].GetString()!);
                Check.Equal(1, root.GetProperty("level").GetInt32());
                var equipment = root.GetProperty("equipment");
                Check.Equal("wraps", equipment.GetProperty("weapon").GetString()!);
                Check.Equal("jacket", equipment.GetProperty("coat").GetString()!);
                Check.Equal("trainers", equipment.GetProperty("shoes").GetString()!);
                Check.Equal("won", root.GetProperty("result").GetString()!);
                Check.Equal(sample.PlayerHealthEnd, root.GetProperty("player_health_end").GetInt32());
                Check.True(Math.Abs(root.GetProperty("active_seconds").GetDouble() - sample.ActiveSeconds) < 1e-9, "active_seconds mismatch");
                Check.True(Math.Abs(root.GetProperty("total_seconds").GetDouble() - sample.TotalSeconds) < 1e-9, "total_seconds mismatch");
                var stats = root.GetProperty("statistics");
                Check.True(stats.TryGetProperty("active_frames", out _) && stats.TryGetProperty("total_frames", out _) &&
                    stats.TryGetProperty("light_attacks", out _) && stats.TryGetProperty("area_casts", out _) &&
                    !stats.TryGetProperty("area_double_hits", out _), "Statistics must use snake_case and omit null area fields");
                Check.True(!root.TryGetProperty("challenge_attempt_id", out _) && !root.TryGetProperty("wave_index", out _),
                    "Non-challenge telemetry must omit challenge fields");
            }
            using (var second = JsonDocument.Parse(lines[1]))
            {
                Check.Equal("challenge", second.RootElement.GetProperty("mode").GetString()!);
                Check.Equal(new string('a', 32), second.RootElement.GetProperty("challenge_attempt_id").GetString()!);
                Check.Equal(0, second.RootElement.GetProperty("wave_index").GetInt32());
            }
            Check.Equal("2", File.ReadAllText(Path.Combine(dir, "counter.txt")));
            var reopened = new LocalCombatTelemetry(dir, true);
            Check.True(reopened.TryAppend(Record(c)).Success);
            Check.Equal(3L, JsonDocument.Parse(File.ReadAllLines(source)[2]).RootElement.GetProperty("sequence").GetInt64());
            Check.Equal("3", File.ReadAllText(Path.Combine(dir, "counter.txt")));
        }));

        tests.Add(("CombatTelemetry", "BadLineExportAndClearOnlyTelemetry", () =>
        {
            var c = CombatChecks.Catalog();
            var dir = Temp();
            Directory.CreateDirectory(dir);
            var r = new LocalCombatTelemetry(dir, true);
            Check.True(r.TryAppend(Record(c)).Success);
            var source = Path.Combine(dir, "combat.jsonl");
            File.AppendAllText(source, "bad\n");
            File.AppendAllText(source, File.ReadAllLines(source)[0] + "\n");
            File.WriteAllText(Path.Combine(dir, "save.json"), "keep");
            var reopened = new LocalCombatTelemetry(dir, true);
            Check.Equal(2, reopened.SkippedLines);
            var export = Path.Combine(dir, "export.jsonl");
            var exported = reopened.Export(export);
            Check.True(exported.Success);
            Check.Equal("已导出允许的字段。", exported.Message);
            Check.Equal(1, File.ReadAllLines(export).Length);
            Check.Equal(2, reopened.SkippedLines);
            var overwrite = reopened.Export(source);
            Check.True(!overwrite.Success);
            Check.Equal("不能覆盖原战斗遥测。", overwrite.Message);
            var clear = reopened.Clear();
            Check.True(clear.Success);
            Check.Equal("战斗遥测已清空，存档未改变。", clear.Message);
            Check.Equal("keep", File.ReadAllText(Path.Combine(dir, "save.json")));
            Check.Equal(0, File.ReadAllLines(source).Length);
            Check.Equal("1", File.ReadAllText(Path.Combine(dir, "counter.txt")));
            var missing = Path.Combine(dir, "missing.jsonl");
            var none = reopened.Export(missing);
            Check.True(!none.Success);
            Check.Equal("暂无战斗记录可导出。", none.Message);
            Check.True(!File.Exists(missing));
        }));

        tests.Add(("CombatTelemetry", "InvalidAppendAndWriteFailure", () =>
        {
            var c = CombatChecks.Catalog();
            var dir = Temp();
            Directory.CreateDirectory(dir);
            var r = new LocalCombatTelemetry(dir, true);
            var invalid = r.TryAppend(Record(c) with { Mode = "unknown" });
            Check.True(!invalid.Success);
            Check.Equal("不允许的遥测字段。", invalid.Message);
            Check.True(!File.Exists(Path.Combine(dir, "combat.jsonl")));
            var blocked = Path.Combine(dir, "blocked");
            File.WriteAllText(blocked, "keep");
            var failed = new LocalCombatTelemetry(blocked, true).TryAppend(Record(c));
            Check.True(!failed.Success);
            Check.True(failed.Message.StartsWith("遥测未写入，不影响战斗：", StringComparison.Ordinal), "Write failure message wrong: " + failed.Message);
            Check.Equal("keep", File.ReadAllText(blocked));
        }));
    }
}
