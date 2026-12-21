using GeXingzhou.Domain;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace GeXingzhou.DomainChecks;

public static class CombatGrowthImportChecks
{
    private static CombatCatalog Current() => CombatCatalog.Parse(File.ReadAllText("content/combat/combat.json"));
    private static CombatCatalog Legacy() => CombatCatalog.ParseAny(File.ReadAllText("content/combat/compat/combat-0.1.json"));
    private static CombatProgress LegacyProgress(CombatCatalog legacy, int waves, Action<CombatProgress>? configure = null)
    {
        var p = CombatProgress.New(legacy);
        foreach (var wave in legacy.Waves.Take(waves)) p = p.Reward(wave.Id, legacy);
        configure?.Invoke(p);
        return p;
    }
    private static string NewDirectory(string name)
    {
        var root = Path.Combine(Path.GetFullPath("test-output"), "growth-import", name + "-" + Guid.NewGuid().ToString("N"));
        var legacyDir = Path.Combine(root, "combat-v1"); var saveDir = Path.Combine(root, "v6");
        Directory.CreateDirectory(legacyDir); Directory.CreateDirectory(saveDir);
        return root;
    }
    private static void WriteLegacy(string legacyDir, string name, CombatProgress progress) =>
        File.WriteAllText(Path.Combine(legacyDir, name), JsonSerializer.Serialize(progress, new JsonSerializerOptions { WriteIndented = true }));
    private static string Sha(string path) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))).ToLowerInvariant();
    private static JsonElement ReadMarker(string saveDir)
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(saveDir, "growth-import.json")));
        return doc.RootElement.Clone();
    }
    private static void CheckMarker(string saveDir, string sha, string result, int completed, int experience)
    {
        var marker = ReadMarker(saveDir);
        var names = marker.EnumerateObject().Select(p => p.Name).ToArray();
        Check.True(names.SequenceEqual(new[] { "schema_version", "source", "source_sha256", "content_version", "result", "completed_count", "experience" }),
            "标记键名或顺序不符: " + string.Join(",", names));
        Check.Equal(1, marker.GetProperty("schema_version").GetInt32());
        Check.Equal("combat-v1", marker.GetProperty("source").GetString()!);
        Check.Equal(sha, marker.GetProperty("source_sha256").GetString()!);
        Check.Equal("combat-0.1", marker.GetProperty("content_version").GetString()!);
        Check.Equal(result, marker.GetProperty("result").GetString()!);
        Check.Equal(completed, marker.GetProperty("completed_count").GetInt32());
        Check.Equal(experience, marker.GetProperty("experience").GetInt32());
    }

    public static void Register(List<(string Group, string Name, Action Run)> tests)
    {
        tests.Add(("CombatGrowthImport", "ImportsSixWavesAndMapsEquipment", () =>
        {
            var root = NewDirectory("six");
            var legacyDir = Path.Combine(root, "combat-v1"); var saveDir = Path.Combine(root, "v6");
            var legacyCatalog = Legacy(); var catalog = Current();
            var old = LegacyProgress(legacyCatalog, 6, p => { });
            old = old.Equip("stick", legacyCatalog).Equip("padded", legacyCatalog).Equip("steady", legacyCatalog);
            WriteLegacy(legacyDir, "save.json", old);
            var path = Path.Combine(legacyDir, "save.json"); var before = File.ReadAllBytes(path); var hash = Sha(path);
            var result = CombatGrowthImporter.RunOnce(legacyDir, saveDir, legacyCatalog, catalog);
            Check.Equal(GrowthImportOutcome.Imported, result.Outcome);
            Check.True(result.MarkerCreated, "首次导入应写标记");
            Check.Equal("旧独立练习的成长已导入当前存档。", result.Message);
            Check.Equal(hash, result.SourceSha256);
            var growth = result.Growth!;
            Check.True(growth.Validate(catalog) == null, "导入成长应有效");
            Check.Equal(6, growth.Completed.Count);
            Check.True(growth.Completed.SequenceEqual(new[] { "a1", "a2", "b1", "b2", "c1", "c2" }), "前六波应保留");
            Check.Equal(850, growth.Experience);
            Check.Equal(8, catalog.Level(growth.Experience));
            Check.True(!growth.CompletedRun, "旧六波转 v6 后尚未完成 d1/d2");
            Check.True(growth.CanEnter("d1", catalog) && !growth.CanEnter("d2", catalog), "只解锁 d1");
            Check.Equal("d1", growth.LastWave);
            Check.Equal(9, growth.Owned.Count);
            Check.Equal("stick", growth.Equipment["weapon"]); Check.Equal("padded", growth.Equipment["coat"]); Check.Equal("steady", growth.Equipment["shoes"]);
            Check.Equal(old.RunId, growth.RunId);
            Check.True(before.SequenceEqual(File.ReadAllBytes(path)), "导入不得修改旧档");
            CheckMarker(saveDir, hash, "imported", 6, 850);
            var second = CombatGrowthImporter.RunOnce(legacyDir, saveDir, legacyCatalog, catalog);
            Check.Equal(GrowthImportOutcome.Skipped, second.Outcome);
            Check.True(!second.MarkerCreated && second.Growth == null, "标记存在时应直接跳过");
            Check.Equal(hash, Sha(path));
        }));

        tests.Add(("CombatGrowthImport", "ImportsZeroWavesAndPreservesRunId", () =>
        {
            var root = NewDirectory("zero"); var legacyDir = Path.Combine(root, "combat-v1"); var saveDir = Path.Combine(root, "v6");
            var legacyCatalog = Legacy(); var catalog = Current();
            var old = LegacyProgress(legacyCatalog, 0);
            WriteLegacy(legacyDir, "save.bak.json", old);
            var result = CombatGrowthImporter.RunOnce(legacyDir, saveDir, legacyCatalog, catalog);
            Check.Equal(GrowthImportOutcome.Imported, result.Outcome);
            Check.Equal(0, result.Growth!.Completed.Count); Check.Equal(0, result.Growth.Experience);
            Check.Equal(old.RunId, result.Growth.RunId);
            Check.True(result.Growth.Validate(catalog) == null, "空成长应有效");
            CheckMarker(saveDir, Sha(Path.Combine(legacyDir, "save.bak.json")), "imported", 0, 0);
        }));

        tests.Add(("CombatGrowthImport", "BackupFallbackInvalidAndNone", () =>
        {
            {
                var root = NewDirectory("fallback"); var legacyDir = Path.Combine(root, "combat-v1"); var saveDir = Path.Combine(root, "v6");
                var legacyCatalog = Legacy(); var catalog = Current();
                WriteLegacy(legacyDir, "save.json", LegacyProgress(legacyCatalog, 1));
                File.WriteAllText(Path.Combine(legacyDir, "save.json"), "{broken");
                WriteLegacy(legacyDir, "save.bak.json", LegacyProgress(legacyCatalog, 2));
                var hash = Sha(Path.Combine(legacyDir, "save.bak.json"));
                var result = CombatGrowthImporter.RunOnce(legacyDir, saveDir, legacyCatalog, catalog);
                Check.Equal(GrowthImportOutcome.Imported, result.Outcome);
                Check.Equal(110, result.Growth!.Experience);
                CheckMarker(saveDir, hash, "imported", 2, 110);
                Check.Equal("{broken", File.ReadAllText(Path.Combine(legacyDir, "save.json")));
            }
            {
                var root = NewDirectory("none"); var legacyDir = Path.Combine(root, "combat-v1"); var saveDir = Path.Combine(root, "v6");
                var result = CombatGrowthImporter.RunOnce(legacyDir, saveDir, Legacy(), Current());
                Check.Equal(GrowthImportOutcome.None, result.Outcome);
                Check.True(result.Growth == null, "无旧档应返回初始成长由调用方创建");
                CheckMarker(saveDir, "", "none", 0, 0);
            }
            {
                var root = NewDirectory("invalid"); var legacyDir = Path.Combine(root, "combat-v1"); var saveDir = Path.Combine(root, "v6");
                var path = Path.Combine(legacyDir, "save.json");
                File.WriteAllText(path, "{\"schema_version\":99,\"bad\":true}");
                var hash = Sha(path);
                var result = CombatGrowthImporter.RunOnce(legacyDir, saveDir, Legacy(), Current());
                Check.Equal(GrowthImportOutcome.Invalid, result.Outcome);
                Check.Equal("旧独立练习档读不出来，原档保留；成长从初始开始。", result.Message);
                CheckMarker(saveDir, hash, "invalid", 0, 0);
                Check.Equal("{\"schema_version\":99,\"bad\":true}", File.ReadAllText(path));
            }
            {
                var root = NewDirectory("both-corrupt"); var legacyDir = Path.Combine(root, "combat-v1"); var saveDir = Path.Combine(root, "v6");
                File.WriteAllText(Path.Combine(legacyDir, "save.json"), "bad-main");
                File.WriteAllText(Path.Combine(legacyDir, "save.bak.json"), "bad-backup");
                var result = CombatGrowthImporter.RunOnce(legacyDir, saveDir, Legacy(), Current());
                Check.Equal(GrowthImportOutcome.Invalid, result.Outcome);
                CheckMarker(saveDir, Sha(Path.Combine(legacyDir, "save.json")), "invalid", 0, 0);
            }
        }));

        tests.Add(("CombatGrowthImport", "ImportRejectsInvalidLegacyOrMissingWave", () =>
        {
            var legacyCatalog = Legacy(); var catalog = Current();
            var valid = LegacyProgress(legacyCatalog, 6);
            Check.True(CombatGrowthImporter.Import(valid, legacyCatalog, catalog) != null, "有效旧档应可导入");
            var wrongVersion = valid with { ContentVersion = "combat-0.2" };
            Check.True(CombatGrowthImporter.Import(wrongVersion, legacyCatalog, catalog) == null, "版本不匹配应拒绝");
            var broken = valid with { Experience = 1 };
            Check.True(CombatGrowthImporter.Import(broken, legacyCatalog, catalog) == null, "旧校验失败应拒绝");
            Check.True(CombatGrowthImporter.Import(valid, catalog, catalog) == null, "非 0.1 旧目录应拒绝");
            var subsetCatalog = CombatCatalog.ParseAny(File.ReadAllText("content/combat/compat/combat-0.1.json"));
            Check.True(CombatGrowthImporter.Import(valid, subsetCatalog, subsetCatalog) == null, "目标目录版本不是 0.2 时不得半导入");
        }));

        tests.Add(("CombatGrowthImport", "RetryOnMarkerReadAndWriteFailure", () =>
        {
            var root = NewDirectory("retry"); var legacyDir = Path.Combine(root, "combat-v1"); var saveDir = Path.Combine(root, "v6");
            var legacyCatalog = Legacy(); var catalog = Current();
            WriteLegacy(legacyDir, "save.json", LegacyProgress(legacyCatalog, 1));
            var marker = Path.Combine(saveDir, "growth-import.json");
            File.WriteAllText(marker, "{\"schema_version\":1}");
            using (var lease = new FileStream(marker, FileMode.Open, FileAccess.Read, FileShare.None))
            {
                var result = CombatGrowthImporter.RunOnce(legacyDir, saveDir, legacyCatalog, catalog);
                Check.Equal(GrowthImportOutcome.Retry, result.Outcome);
                Check.True(!result.MarkerCreated && result.Growth == null, "标记读失败不应写标记或给成长");
            }
            Check.Equal(GrowthImportOutcome.Skipped, CombatGrowthImporter.RunOnce(legacyDir, saveDir, legacyCatalog, catalog).Outcome);
            Check.True(CombatGrowthImporter.RemoveMarker(saveDir), "RemoveMarker 应删除标记");
            Check.True(!CombatGrowthImporter.RemoveMarker(saveDir), "标记不存在时 RemoveMarker 返回 false");
            Directory.Delete(saveDir); File.WriteAllText(saveDir, "not a directory");
            var failedWrite = CombatGrowthImporter.RunOnce(legacyDir, saveDir, legacyCatalog, catalog);
            Check.Equal(GrowthImportOutcome.Retry, failedWrite.Outcome);
            Check.True(!failedWrite.MarkerCreated && failedWrite.Growth == null, "标记写失败不得阻断或写标记");
            File.Delete(saveDir); Directory.CreateDirectory(saveDir);
            var recovered = CombatGrowthImporter.RunOnce(legacyDir, saveDir, legacyCatalog, catalog);
            Check.Equal(GrowthImportOutcome.Imported, recovered.Outcome);
            Check.True(recovered.MarkerCreated && recovered.Growth != null, "写失败后下次应重试导入");
        }));

        tests.Add(("CombatGrowthImport", "DeferredMarkerCommitsOnWrite", () =>
        {
            var root = NewDirectory("deferred"); var legacyDir = Path.Combine(root, "combat-v1"); var saveDir = Path.Combine(root, "v6");
            var legacyCatalog = Legacy(); var catalog = Current();
            var old = LegacyProgress(legacyCatalog, 6, p => { });
            old = old.Equip("stick", legacyCatalog).Equip("padded", legacyCatalog).Equip("steady", legacyCatalog);
            WriteLegacy(legacyDir, "save.json", old);
            var path = Path.Combine(legacyDir, "save.json"); var hash = Sha(path);
            var markerPath = Path.Combine(saveDir, "growth-import.json");
            var deferred = CombatGrowthImporter.RunOnce(legacyDir, saveDir, legacyCatalog, catalog, writeMarker: false);
            Check.Equal(GrowthImportOutcome.Imported, deferred.Outcome);
            Check.True(!deferred.MarkerCreated, "延后写入时不得写标记");
            Check.Equal("旧独立练习的成长已导入当前存档。", deferred.Message);
            Check.Equal(hash, deferred.SourceSha256);
            var growth = deferred.Growth!;
            Check.True(growth.Validate(catalog) == null, "延后导入成长应有效");
            Check.Equal(6, growth.Completed.Count);
            Check.Equal(850, growth.Experience);
            Check.Equal(8, catalog.Level(growth.Experience));
            Check.Equal("d1", growth.LastWave);
            Check.True(!File.Exists(markerPath), "延后写入时标记文件不应存在");
            Check.True(CombatGrowthImporter.WriteMarker(saveDir, deferred), "提交时应写出标记");
            CheckMarker(saveDir, hash, "imported", 6, 850);
            var second = CombatGrowthImporter.RunOnce(legacyDir, saveDir, legacyCatalog, catalog);
            Check.Equal(GrowthImportOutcome.Skipped, second.Outcome);
            Check.True(!second.MarkerCreated && second.Growth == null, "标记提交后应直接跳过");
        }));
    }
}
