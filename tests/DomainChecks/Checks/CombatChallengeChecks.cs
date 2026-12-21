using GeXingzhou.Domain;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace GeXingzhou.DomainChecks;

public static class CombatChallengeChecks
{
    public static CombatProgress Complete(CombatCatalog c)
    {
        var p = CombatProgress.New(c);
        foreach (var wave in c.Waves) p = p.Reward(wave.Id, c);
        return p.Equip("stick", c).Equip("padded", c).Equip("steady", c);
    }

    public static void Win(CombatMatch match)
    {
        for (int tick = 0; tick < 7200 && match.Result == CombatResult.Running; tick++) match.Step(CombatAutomation.Decide(match));
        Check.Equal(CombatResult.Won, match.Result);
    }

    private static void ThrowsWith(Action action, string message)
    {
        try { action(); }
        catch (ArgumentException ex) { Check.Equal(message, ex.Message); return; }
        throw new InvalidOperationException("Expected ArgumentException: " + message);
    }

    public static void Register(List<(string, string, Action)> tests)
    {
        tests.Add(("CombatChallenge", "UnlockSnapshotAndCarryHealth", () =>
        {
            var c = CombatChecks.Catalog();
            Check.Throws<InvalidOperationException>(() => CombatChallenge.Start(c, CombatProgress.New(c)));
            var p = Complete(c); var challenge = CombatChallenge.Start(c, p);
            var original = challenge.Record.Progress.Equipment["weapon"];
            p.Equipment["weapon"] = "wraps";
            challenge.Record.Progress.Equipment["weapon"] = "wraps";
            Check.Equal(original, challenge.Record.Progress.Equipment["weapon"]);
            var match = challenge.CreateMatch();
            var source = CombatFighter.FromEnemy("s", c.Enemies[0], match.Player.X + 30, match.Player.Y);
            match.Player.ReceiveHit(source, c.Move("light1"));
            Win(match); int health = match.Player.Health;
            challenge.FinishWave(match);
            Check.Equal(1, challenge.Record.CompletedWaves);
            Check.Throws<InvalidOperationException>(() => challenge.CreateMatch());
            challenge.Continue(); var next = challenge.CreateMatch();
            Check.Equal(health, next.Player.Health);
            Check.Equal((double)next.Player.Stats.Stamina, next.Player.Stamina);
            Check.Equal(0, next.Player.RiposteRemaining);
            Check.Equal(c.ConfigHash, challenge.Record.ConfigHash);
        }));
        tests.Add(("CombatChallenge", "AllWavesAndAbandon", () =>
        {
            var c = CombatChecks.Catalog(); var challenge = CombatChallenge.Start(c, Complete(c));
            for (int i = 0; i < c.Waves.Count; i++)
            {
                var match = challenge.CreateMatch(); Win(match); challenge.FinishWave(match);
                if (i < c.Waves.Count - 1) challenge.Continue();
            }
            Check.Equal(ChallengeOutcome.Won, challenge.Record.Outcome);
            Check.Equal(c.Waves.Count, challenge.Record.CompletedWaves);
            Check.Equal<string?>(null, challenge.Record.Validate());
            Check.Throws<InvalidOperationException>(() => challenge.Continue());
            var exited = CombatChallenge.Start(c, Complete(c)); exited.CreateMatch(); exited.End(); exited.End();
            Check.Equal(ChallengeOutcome.Abandoned, exited.Record.Outcome);
            Check.Equal(0, exited.Record.CompletedWaves);
            Check.Equal(1, exited.Record.Waves.Count);
        }));
        tests.Add(("CombatChallenge", "LossAndInterruptedHistory", () =>
        {
            var c = CombatChecks.Catalog(); var challenge = CombatChallenge.Start(c, Complete(c));
            var match = challenge.CreateMatch();
            var source = CombatFighter.FromEnemy("s", c.Enemies[0], match.Player.X + 30, match.Player.Y);
            match.Player.ReceiveHit(source, c.Move("heavy") with { Power = 1000 }); match.Step(default);
            challenge.FinishWave(match);
            Check.Equal(ChallengeOutcome.Lost, challenge.Record.Outcome);
            Check.Equal(0, challenge.Record.Waves[0].HealthEnd);
            Check.Equal<string?>(null, challenge.Record.Validate());
            var dir = Path.Combine("test-output", "challenge-" + Guid.NewGuid().ToString("N"));
            var repo = new CombatChallengeRepository(dir);
            var active = CombatChallenge.Start(c, Complete(c));
            Check.True(repo.Save(active.Record).Success);
            Check.Equal(ChallengeOutcome.Running, repo.LoadHistory().Records.Single().Outcome);
        }));
        tests.Add(("CombatChallenge", "AtomicSaveRetryAndStaleRejection", () =>
        {
            var c = CombatChecks.Catalog(); var challenge = CombatChallenge.Start(c, Complete(c));
            var dir = Path.Combine("test-output", "challenge-save-" + Guid.NewGuid().ToString("N"));
            var repo = new CombatChallengeRepository(dir); var initial = challenge.Record;
            Check.True(repo.Save(initial).Success); Check.True(repo.Save(initial).Success);
            var match = challenge.CreateMatch(); Win(match); challenge.FinishWave(match);
            using (var lease = new FileStream(Path.Combine(dir, "attempt-" + initial.AttemptId + ".lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None))
                Check.True(!repo.Save(challenge.Record).Success);
            Check.Equal(0, repo.LoadHistory().Records.Single().CompletedWaves);
            Check.True(repo.Save(challenge.Record).Success); Check.True(repo.Save(challenge.Record).Success);
            Check.True(!repo.Save(initial).Success);
            var loaded = repo.LoadHistory().Records.Single();
            Check.Equal(match.Statistics.EffectiveDamage, loaded.Waves[0].Statistics.EffectiveDamage);
            Check.True(loaded.Waves[0].Statistics.TotalFrames > 0);
            Check.Equal(1, Directory.GetFiles(dir, "attempt-*.json").Length);
            File.WriteAllText(Path.Combine(dir, "attempt-" + initial.AttemptId + ".json"), "{bad");
            Check.Equal(1, repo.LoadHistory().Issues.Count);
            Check.True(repo.RecoverBackup(initial.AttemptId).Success);
            Check.Equal(0, repo.LoadHistory().Records.Single().CompletedWaves);
        }));
        tests.Add(("CombatChallenge", "InvalidRecordAndIndependentRuns", () =>
        {
            var c = CombatChecks.Catalog(); var a = CombatChallenge.Start(c, Complete(c));
            var b = CombatChallenge.Start(c, Complete(c));
            var dir = Path.Combine("test-output", "challenge-runs-" + Guid.NewGuid().ToString("N"));
            var repo = new CombatChallengeRepository(dir);
            Check.True(repo.Save(a.Record).Success); Check.True(repo.Save(b.Record).Success);
            Check.Equal(2, repo.LoadHistory().Records.Count);
            Check.True(!repo.Save(a.Record with { ConfigHash = new string('0', 64) }).Success);
            Check.True(!repo.Save(a.Record with { AttemptId = "../bad" }).Success);
            var data = JsonSerializer.Serialize(a.Record);
            Check.Equal<string?>(null, JsonSerializer.Deserialize<CombatChallengeRecord>(data)!.Validate());
        }));
        tests.Add(("CombatChallenge", "MalformedHistoryKeepsOtherRecordsAvailable", () =>
        {
            var c = CombatChecks.Catalog(); var a = CombatChallenge.Start(c, Complete(c)); var b = CombatChallenge.Start(c, Complete(c));
            var dir = Path.Combine("test-output", "challenge-corrupt-" + Guid.NewGuid().ToString("N"));
            var repo = new CombatChallengeRepository(dir);
            Check.True(repo.Save(a.Record).Success); Check.True(repo.Save(b.Record).Success);
            foreach (var corruption in new[] { "null-item", "overflow" })
            {
                var config = System.Text.Json.Nodes.JsonNode.Parse(a.Record.ConfigJson)!;
                if (corruption == "null-item") config["items"]![0] = null;
                else config["waves"]![0]!["experience"] = int.MaxValue;
                var broken = a.Record with { ConfigJson = config.ToJsonString() };
                File.WriteAllText(Path.Combine(dir, "attempt-" + a.Record.AttemptId + ".json"), JsonSerializer.Serialize(broken));
                var history = repo.LoadHistory();
                Check.Equal(1, history.Records.Count); Check.Equal(1, history.Issues.Count);
                Check.Equal(b.Record.AttemptId, history.Records[0].AttemptId);
            }
        }));
        tests.Add(("CombatChallenge", "LegacySixWaveRecordStillValid", () =>
        {
            var legacy = CombatCatalog.ParseLegacy(File.ReadAllText("content/combat/compat/combat-0.1.json"));
            var record = CombatChallenge.Start(legacy, Complete(legacy)).Record;
            Check.Equal<string?>(null, record.Validate());
            Check.Equal<string?>(null, record.Copy().Validate());
        }));
        tests.Add(("CombatChallenge", "RejectsWavesBeyondCatalog", () =>
        {
            var c = CombatChecks.Catalog(); var challenge = CombatChallenge.Start(c, Complete(c));
            for (int i = 0; i < c.Waves.Count; i++)
            {
                var match = challenge.CreateMatch(); Win(match); challenge.FinishWave(match);
                if (i < c.Waves.Count - 1) challenge.Continue();
            }
            var record = challenge.Record;
            Check.Equal<string?>(null, record.Validate());
            Check.Equal("挑战波次记录异常。", (record with { Waves = record.Waves.Append(record.Waves[^1]).ToList() }).Validate());
        }));

        tests.Add(("CombatChallenge", "DifficultyRecordAndLockedMatch", () =>
        {
            var c = CombatChecks.Catalog();
            var challenge = CombatChallenge.Start(c, Complete(c), "story");
            Check.Equal("story", challenge.Record.DifficultyId);
            Check.Equal<string?>(null, challenge.Record.Validate());
            var match = challenge.CreateMatch();
            Check.Equal("story", match.Difficulty.Id);
            Check.Equal(.6d, match.Player.DamageTakenScale);
            var quick = match.Enemies.Single();
            Check.Equal("quick", quick.Enemy!.Id);
            Check.Equal(65, quick.Enemy.Health);
            Check.Equal(10, quick.Enemy.Attack);
            Check.Equal(65, quick.Health);
            Check.Equal(10, quick.Stats.Attack);
            Win(match);
            challenge.FinishWave(match);
            challenge.Continue();
            var next = challenge.CreateMatch();
            Check.Equal("story", next.Difficulty.Id);
            Check.Equal(.6d, next.Player.DamageTakenScale);
            var nextQuick = next.Enemies.Single();
            Check.Equal("quick", nextQuick.Enemy!.Id);
            Check.Equal(65, nextQuick.Enemy.Health);
            Check.Equal(10, nextQuick.Enemy.Attack);
            Check.Equal("standard", CombatChallenge.Start(c, Complete(c)).Record.DifficultyId);
            ThrowsWith(() => CombatChallenge.Start(c, Complete(c), "x"), "未知难度 x");
            Check.Equal("挑战快照校验失败。", (challenge.Record with { DifficultyId = "x" }).Validate());
        }));

        tests.Add(("CombatChallenge", "LegacyAndMissingDifficultyRecord", () =>
        {
            var c = CombatChecks.Catalog();
            var legacy = CombatCatalog.ParseLegacy(File.ReadAllText("content/combat/compat/combat-0.1.json"));
            var legacyRecord = CombatChallenge.Start(legacy, Complete(legacy)).Record;
            Check.Equal("standard", legacyRecord.DifficultyId);
            Check.Equal<string?>(null, legacyRecord.Validate());
            Check.Equal("挑战快照校验失败。", (legacyRecord with { DifficultyId = "story" }).Validate());
            Check.Equal("挑战快照校验失败。", (legacyRecord with { DifficultyId = "challenge" }).Validate());
            ThrowsWith(() => CombatChallenge.Start(legacy, Complete(legacy), "story"), "未知难度 story");
            ThrowsWith(() => CombatChallenge.Start(legacy, Complete(legacy), "x"), "未知难度 x");

            var modern = CombatChallenge.Start(c, Complete(c), "challenge").Record;
            var node = JsonNode.Parse(JsonSerializer.Serialize(modern))!;
            Check.True(node.AsObject().Remove("DifficultyId"), "DifficultyId must be serialized");
            var restored = JsonSerializer.Deserialize<CombatChallengeRecord>(node.ToJsonString())!;
            Check.Equal("standard", restored.DifficultyId);
            Check.Equal<string?>(null, restored.Validate());

            var legacyNode = JsonNode.Parse(JsonSerializer.Serialize(legacyRecord))!;
            Check.True(legacyNode.AsObject().Remove("DifficultyId"), "Legacy record must serialize DifficultyId");
            var legacyRestored = JsonSerializer.Deserialize<CombatChallengeRecord>(legacyNode.ToJsonString())!;
            Check.Equal("standard", legacyRestored.DifficultyId);
            Check.Equal<string?>(null, legacyRestored.Validate());
        }));
    }
}
