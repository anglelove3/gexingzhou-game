using GeXingzhou.Domain;
using System.Security.Cryptography;

namespace GeXingzhou.DomainChecks;

public static class SaveV6UpgradeChecks
{
    private static CombatCatalog Catalog() => CombatCatalog.Parse(File.ReadAllText("content/combat/combat.json"));
    private static WorldSnapshot SparV5() => StreetFixtures.V4() with { SchemaVersion = 5, ContentVersion = "vs01-0.5", Bouts = Array.Empty<StoryBout>() };
    private static LoadResult Upgrade(WorldSnapshot source, CombatProgress? growth = null) =>
        SaveV6Adapter.Upgrade(source, CommunityFixtures.FrozenV2(), StreetFixtures.FrozenV3(), StreetFixtures.Current(), Catalog(), growth);
    private sealed record Repos(string Base, string CurrentDir, string V5Dir, string V4Dir, SaveRepository Current, SaveRepository V5, SaveRepository V4, SaveRepository V3, SaveRepository V2, SaveRepository V1);
    private static Repos Repositories(string slot = "auto")
    {
        var root = SaveMigrationFixtures.DirectoryFor("v6-slots");
        var dirs = new[] { "v6", "v5", "v4", "v3", "v2", "v1" }.Select(v => Path.Combine(root, v)).ToArray();
        foreach (var dir in dirs) Directory.CreateDirectory(dir);
        return new(root, dirs[0], dirs[1], dirs[2],
            new(dirs[0], slot, new SaveV6Codec(StreetFixtures.Current(), Catalog())),
            new(dirs[1], slot, new SaveV5Codec(StreetFixtures.Current())),
            new(dirs[2], slot, new SaveV4Codec(StreetFixtures.Current())),
            new(dirs[3], slot, new SaveV3Codec(StreetFixtures.FrozenV3())),
            new(dirs[4], slot, new SaveV2Codec(CommunityFixtures.FrozenV2())),
            new(dirs[5], slot));
    }
    private static string Hash(string path) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)));
    private static EveningRunState Evening() => new("convenience_street", new Position2(240, 520), 6, 0, false, null, null,
        new[] { EveningOpponent.Quick }, Array.Empty<EveningOpponent>(), Array.Empty<EveningFightRecord>());
    private static VersionedResumeOffer Probe(Repos r, bool backup = false) =>
        SaveV6UpgradePolicy.Probe(r.Current, r.V5, r.V4, r.V3, r.V2, r.V1, backup);

    public static void Register(List<(string Group, string Name, Action Run)> tests)
    {
        tests.Add(("SaveV6Upgrade", "V5UpgradeDefaultsToNewGrowth", () =>
        {
            var source = SparV5();
            var result = Upgrade(source);
            Check.Equal(LoadStatus.Loaded, result.Status);
            Check.Equal(6, result.Snapshot!.SchemaVersion); Check.Equal("vs01-0.6", result.Snapshot.ContentVersion);
            Check.Equal("combat-0.2", result.Snapshot.Growth!.ContentVersion);
            Check.True(result.Snapshot.Growth!.Validate(Catalog()) == null, "默认初始成长应有效");
            Check.Equal(0, result.Snapshot.Growth!.Completed.Count);
            Check.Equal(0, result.Snapshot.Growth!.Experience);
            Check.Equal(5, source.SchemaVersion);
            Check.True(result.Message.Contains("v6"), "升级文案应说明目标版本");
            Check.True(!result.Snapshot.Bouts!.Any(), "升级副本不应共享旧集合");
        }));

        tests.Add(("SaveV6Upgrade", "V5UpgradeUsesImportedGrowthAndDeepCopies", () =>
        {
            var catalog = Catalog();
            var imported = CombatProgress.New(catalog).Reward("a1", catalog).Reward("a2", catalog);
            var result = Upgrade(SparV5(), imported);
            Check.Equal(LoadStatus.Loaded, result.Status);
            Check.Equal(110, result.Snapshot!.Growth!.Experience);
            Check.True(!ReferenceEquals(result.Snapshot.Growth, imported), "升级副本不应与导入成长共享对象");
            result.Snapshot.Growth!.Completed.Clear(); result.Snapshot.Growth.Owned.Clear();
            Check.Equal("a1", imported.Completed[0]); Check.True(imported.Owned.Contains("wraps"), "修改升级副本不应污染导入成长");
            var bad = CombatProgress.New(CombatCatalog.ParseAny(File.ReadAllText("content/combat/compat/combat-0.1.json")));
            Check.Equal(LoadStatus.Corrupt, Upgrade(SparV5(), bad).Status);
            Check.Equal(LoadStatus.Corrupt, SaveV6Adapter.Upgrade(SparV5(), CommunityFixtures.FrozenV2(), StreetFixtures.FrozenV3(), StreetFixtures.Current(), null!).Status);
        }));

        tests.Add(("SaveV6Upgrade", "V4AndLegacyChainsReachV6", () =>
        {
            var fromV4 = Upgrade(StreetFixtures.V4());
            Check.Equal(LoadStatus.Loaded, fromV4.Status); Check.Equal(6, fromV4.Snapshot!.SchemaVersion);
            Check.Equal("combat-0.2", fromV4.Snapshot.Growth!.ContentVersion);
            var fromV2 = Upgrade(SaveV2Codec.CreateNew(new()));
            Check.Equal(LoadStatus.Loaded, fromV2.Status); Check.Equal(6, fromV2.Snapshot!.SchemaVersion);
            Check.True(fromV2.Snapshot.DiscoveredIds.SetEquals(new SaveV2Codec(CommunityFixtures.FrozenV2()).Read(SaveMigrationFixtures.Json(SaveV2Codec.CreateNew(new()))).Snapshot!.DiscoveredIds), "v2 发现记录应带过来");
            var fromV3 = Upgrade(CommunityFixtures.V3() with { SceneId = "convenience_street", PlayerPosition = new Position2(800, 280) });
            Check.Equal(LoadStatus.Loaded, fromV3.Status); Check.Equal(new Position2(800, 520), fromV3.Snapshot!.PlayerPosition);
            var legacy = SaveMigrationFixtures.LegacyMemory(FoodChoice.Take, false);
            var fromV1 = Upgrade(legacy);
            Check.Equal(LoadStatus.Loaded, fromV1.Status); Check.Equal(6, fromV1.Snapshot!.SchemaVersion);
            Check.True(fromV1.Snapshot.MemoryState is not null && fromV1.Snapshot.DiscoveredIds.SetEquals(legacy.DiscoveredIds), "v1 回忆与发现记录应保留");
            Check.True(fromV1.Message.Contains("v6"), "链路升级应说明 v6");
            Check.Equal(LoadStatus.UnsupportedVersion, Upgrade(SparV5() with { SchemaVersion = 7, ContentVersion = "vs01-0.7" }).Status);
            Check.Equal(LoadStatus.Corrupt, Upgrade(SparV5() with { Evening = Evening() }).Status);
            Check.Equal(LoadStatus.Corrupt, SaveV6Adapter.Upgrade(null!, CommunityFixtures.FrozenV2(), StreetFixtures.FrozenV3(), StreetFixtures.Current(), Catalog()).Status);
        }));

        tests.Add(("SaveV6Upgrade", "ProbeOrderBackupAndBlocked", () =>
        {
            var empty = Repositories();
            Check.Equal(VersionedResumeSource.Missing, Probe(empty).Source); Check.Equal(LoadStatus.NotFound, Probe(empty).Result.Status);
            Check.True(empty.V5.Save(SaveV5Codec.CreateNew(new(), StreetFixtures.Current())).Success, "v5 seed");
            Check.Equal(VersionedResumeSource.V5, Probe(empty).Source);
            Check.True(empty.V5.Save(SaveV5Codec.CreateNew(new(), StreetFixtures.Current()) with { Stage = SliceStage.CandyHeyDelivered }).Success, "v5 overwrite");
            Check.True(empty.V4.Save(StreetFixtures.V4()).Success, "v4 seed");
            Check.Equal(VersionedResumeSource.V5, Probe(empty).Source);
            Check.True(empty.Current.Save(SaveV6Codec.CreateNew(new(), StreetFixtures.Current(), CombatProgress.New(Catalog()))).Success, "v6 seed");
            Check.Equal(VersionedResumeSource.Current, Probe(empty).Source);
            var blocked = Repositories();
            blocked.V5.Save(SaveV5Codec.CreateNew(new(), StreetFixtures.Current()));
            Directory.CreateDirectory(blocked.CurrentDir);
            File.WriteAllText(Path.Combine(blocked.CurrentDir, "save.json"), "{broken");
            Check.Equal(VersionedResumeSource.Blocked, Probe(blocked).Source);
            var backupOnly = Repositories();
            backupOnly.V5.Save(SaveV5Codec.CreateNew(new(), StreetFixtures.Current()));
            File.Move(Path.Combine(backupOnly.V5Dir, "save.json"), Path.Combine(backupOnly.V5Dir, "save.bak.json"));
            Check.Equal(VersionedResumeSource.Blocked, Probe(backupOnly).Source);
            Check.Equal(VersionedResumeSource.V5, Probe(backupOnly, true).Source);
            Check.Equal(LoadStatus.Loaded, Probe(backupOnly, true).Result.Status);
            var badV5 = Repositories();
            badV5.V5.Save(SaveV5Codec.CreateNew(new(), StreetFixtures.Current()));
            File.WriteAllText(Path.Combine(badV5.V5Dir, "save.json"), "{\"schema_version\":5,\"content_version\":\"vs01-0.5\",\"future\":true}");
            badV5.V4.Save(StreetFixtures.V4());
            Check.Equal(VersionedResumeSource.Blocked, Probe(badV5).Source);
        }));

        tests.Add(("SaveV6Upgrade", "UpgradeLeavesOldFilesUntouched", () =>
        {
            var r = Repositories();
            r.V5.Save(SaveV5Codec.CreateNew(new(), StreetFixtures.Current()));
            r.V4.Save(StreetFixtures.V4());
            var v5Path = Path.Combine(r.V5Dir, "save.json");
            var beforeV5 = Hash(v5Path); var beforeV4 = File.Exists(Path.Combine(r.V4Dir, "save.json")) ? Hash(Path.Combine(r.V4Dir, "save.json")) : "";
            var offered = Probe(r);
            Check.Equal(VersionedResumeSource.V5, offered.Source);
            var upgraded = Upgrade(offered.Result.Snapshot!);
            Check.Equal(LoadStatus.Loaded, upgraded.Status);
            Check.Equal(beforeV5, Hash(v5Path)); Check.Equal(beforeV4, File.Exists(Path.Combine(r.V4Dir, "save.json")) ? Hash(Path.Combine(r.V4Dir, "save.json")) : "");
            Check.Equal(LoadStatus.NotFound, r.Current.Load().Status);
        }));
    }
}
