using GeXingzhou.Domain;
using System.Security.Cryptography;
using System.Text.Json;

namespace GeXingzhou.DomainChecks;

public static class SaveV5Checks
{
    private static StoryBout Spar(int index, CombatResult result = CombatResult.Won) => new()
    {
        Id = "bout-" + index, Mode = "story_spar", OpponentId = StoryOpponents.Quick, WaveId = "a1", WeaponId = "wraps",
        Result = result, Seconds = 12.5, Health = 80, Attacks = 7, Hits = 5
    };

    private static WorldSnapshot SparV5(params StoryBout[] bouts) => StreetFixtures.V4() with
    {
        SchemaVersion = 5, ContentVersion = "vs01-0.5", Stage = SliceStage.CandyHeyDelivered, Bouts = bouts
    };

    private static LoadResult Upgrade(WorldSnapshot source) =>
        SaveV5Adapter.Upgrade(source, CommunityFixtures.FrozenV2(), StreetFixtures.FrozenV3(), StreetFixtures.Current());

    private sealed record Repos(string CurrentDir, string V4Dir, SaveRepository Current, SaveRepository V4, SaveRepository V3, SaveRepository V2, SaveRepository V1);

    private static Repos Repositories(string slot = "auto")
    {
        var root = SaveMigrationFixtures.DirectoryFor("v5-slots");
        var dirs = new[] { "v5", "v4", "v3", "v2", "v1" }.Select(v => Path.Combine(root, v)).ToArray();
        foreach (var dir in dirs) Directory.CreateDirectory(dir);
        return new(dirs[0], dirs[1], new(dirs[0], slot, new SaveV5Codec(StreetFixtures.Current())),
            new(dirs[1], slot, new SaveV4Codec(StreetFixtures.Current())),
            new(dirs[2], slot, new SaveV3Codec(StreetFixtures.FrozenV3())),
            new(dirs[3], slot, new SaveV2Codec(CommunityFixtures.FrozenV2())),
            new(dirs[4], slot));
    }

    private static string Hash(string path) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)));

    public static void Register(List<(string Group, string Name, Action Run)> tests)
    {
        tests.Add(("SaveV5", "CreateNewAndRoundTrip", () =>
        {
            var codec = new SaveV5Codec(StreetFixtures.Current());
            var fresh = SaveV5Codec.CreateNew(new GameSettings { SubtitleSize = 32 }, StreetFixtures.Current());
            Check.Equal(5, fresh.SchemaVersion); Check.Equal("vs01-0.5", fresh.ContentVersion);
            Check.Equal(0, fresh.Bouts!.Count); Check.True(fresh.Evening == null, "新档不应带当晚状态");
            Check.Equal(32, fresh.Settings.SubtitleSize);
            var loaded = codec.Read(SaveMigrationFixtures.Json(SparV5(Spar(1), Spar(2, CombatResult.Lost))));
            Check.Equal(LoadStatus.Loaded, loaded.Status);
            Check.Equal(2, loaded.Snapshot!.Bouts!.Count);
            Check.Equal(Spar(1), loaded.Snapshot.Bouts![0]);
            Check.Equal(Spar(2, CombatResult.Lost), loaded.Snapshot.Bouts![1]);
            Check.Equal(LoadStatus.Loaded, codec.Read(SaveMigrationFixtures.Json(SparV5())).Status);
        }));
        tests.Add(("SaveV5", "RejectsUnknownDuplicateAndMissingBouts", () =>
        {
            var codec = new SaveV5Codec(StreetFixtures.Current());
            var text = SaveMigrationFixtures.Json(SparV5(Spar(1)));
            Check.Equal(LoadStatus.Corrupt, codec.Read(text.Insert(1, "\"unknown\":true,")).Status);
            Check.Equal(LoadStatus.Corrupt, codec.Read(text.Insert(1, "\"scene_id\":\"community_gate\",")).Status);
            Check.Equal(LoadStatus.Corrupt, codec.Read(SaveMigrationFixtures.Json(SparV5() with { Bouts = null })).Status);
            Check.True(codec.Validate(SparV5() with { Bouts = null }) != null, "缺 bouts 应被校验拒绝");
        }));
        tests.Add(("SaveV5", "RejectsOtherVersions", () =>
        {
            var codec = new SaveV5Codec(StreetFixtures.Current());
            Check.Equal(LoadStatus.UnsupportedVersion, codec.Read(SaveMigrationFixtures.Json(StreetFixtures.V4())).Status);
            Check.Equal(LoadStatus.UnsupportedVersion, codec.Read(SaveMigrationFixtures.Json(SparV5() with { SchemaVersion = 6, ContentVersion = "vs01-0.6" })).Status);
            Check.Equal(LoadStatus.Corrupt, codec.Read("{\"schema_version\":5,\"content_version\":\"vs01-0.5\",\"future\":true}").Status);
        }));
        tests.Add(("SaveV5", "RejectsNestedDuplicateInBouts", () =>
        {
            var codec = new SaveV5Codec(StreetFixtures.Current());
            var json = SaveMigrationFixtures.Json(SparV5(Spar(1)));
            using var document = JsonDocument.Parse(json);
            var bout = document.RootElement.GetProperty("bouts").EnumerateArray().First();
            var first = bout.EnumerateObject().First(); var raw = bout.GetRawText();
            var repeated = raw.Insert(1, JsonSerializer.Serialize(first.Name) + ":" + first.Value.GetRawText() + ",");
            var corrupt = json.Replace(raw, repeated, StringComparison.Ordinal);
            Check.True(corrupt != json); Check.Equal(LoadStatus.Corrupt, codec.Read(corrupt).Status);
        }));
        tests.Add(("SaveV5", "V4UpgradeCopiesAndKeepsSource", () =>
        {
            var source = StreetFixtures.V4();
            var result = Upgrade(source);
            Check.Equal(LoadStatus.Loaded, result.Status);
            Check.Equal(5, result.Snapshot!.SchemaVersion); Check.Equal("vs01-0.5", result.Snapshot.ContentVersion);
            Check.Equal(0, result.Snapshot.Bouts!.Count); Check.True(result.Snapshot.Evening == null, "升级不应凭空造出当晚状态");
            Check.Equal(4, source.SchemaVersion);
            Check.True(result.Snapshot.DiscoveredIds.SetEquals(source.DiscoveredIds), "发现记录应原样带过来");
            Check.True(result.Snapshot.CompletedActions.SetEquals(source.CompletedActions), "已完成动作应原样带过来");
            if (source.DiscoveredIds.Count > 0)
            {
                result.Snapshot.DiscoveredIds.Clear(); result.Snapshot.CompletedActions.Clear();
                Check.True(source.DiscoveredIds.Count > 0, "升级副本不应与原档共享集合");
            }
            Check.True(result.Message.Contains("v5"), "升级文案应说明目标版本");
        }));
        tests.Add(("SaveV5", "LegacyChainReachesV5", () =>
        {
            var v2 = SaveV2Codec.CreateNew(new());
            var fromV2 = Upgrade(v2);
            Check.Equal(LoadStatus.Loaded, fromV2.Status); Check.Equal(5, fromV2.Snapshot!.SchemaVersion);
            Check.True(fromV2.Snapshot.DiscoveredIds.SetEquals(v2.DiscoveredIds), "v2 发现记录应原样带过来");
            var fromV3 = Upgrade(CommunityFixtures.V3() with { SceneId = "convenience_street", PlayerPosition = new Position2(800, 280) });
            Check.Equal(LoadStatus.Loaded, fromV3.Status); Check.Equal(5, fromV3.Snapshot!.SchemaVersion);
            Check.Equal(new Position2(800, 520), fromV3.Snapshot.PlayerPosition);
            foreach (var replay in new[] { false, true })
                foreach (var choice in new FoodChoice?[] { null, FoodChoice.Take, FoodChoice.Wait, FoodChoice.Share })
                {
                    var legacy = SaveMigrationFixtures.LegacyMemory(choice, replay);
                    var result = Upgrade(legacy);
                    Check.Equal(LoadStatus.Loaded, result.Status); Check.Equal(5, result.Snapshot!.SchemaVersion);
                    Check.True(result.Snapshot.MemoryState is not null, "旧档回忆状态应保留");
                    Check.True(result.Snapshot.DiscoveredIds.SetEquals(legacy.DiscoveredIds), "旧档发现记录应原样带过来");
                }
            Check.Equal(LoadStatus.UnsupportedVersion, Upgrade(SparV5() with { SchemaVersion = 6 }).Status);
        }));
        // 「家具占位 → 安全位置」的回退由既有 v4 适配器检查覆盖（StreetSave 组），P1 只验证 v3→v5 链路保留 y=520 站位适配。
        tests.Add(("SaveV5", "ProbeOrderAndBlocking", () =>
        {
            var r = Repositories();
            Check.Equal(VersionedResumeSource.Missing, SaveV5UpgradePolicy.Probe(r.Current, r.V4, r.V3, r.V2, r.V1).Source);
            Check.True(r.V4.Save(StreetFixtures.V4()).Success);
            Check.Equal(VersionedResumeSource.V4, SaveV5UpgradePolicy.Probe(r.Current, r.V4, r.V3, r.V2, r.V1).Source);
            Check.True(r.Current.Save(SparV5()).Success);
            Check.Equal(VersionedResumeSource.Current, SaveV5UpgradePolicy.Probe(r.Current, r.V4, r.V3, r.V2, r.V1).Source);
            File.WriteAllText(Path.Combine(r.CurrentDir, "save.json"), "broken");
            var blocked = SaveV5UpgradePolicy.Probe(r.Current, r.V4, r.V3, r.V2, r.V1);
            Check.Equal(VersionedResumeSource.Blocked, blocked.Source);
            Check.True(blocked.Result.Status is LoadStatus.Corrupt or LoadStatus.UnsupportedVersion);
        }));
        tests.Add(("SaveV5", "UpgradeLeavesOldFilesUntouched", () =>
        {
            var r = Repositories();
            Check.True(r.V4.Save(StreetFixtures.V4()).Success);
            Check.True(r.V4.Save(StreetFixtures.V4() with { PlayerPosition = new Position2(400, 460) }).Success);
            var files = Directory.GetFiles(r.CurrentDir).Concat(Directory.GetFiles(r.V4Dir)).ToArray();
            var before = files.Select(Hash).ToArray();
            var offer = SaveV5UpgradePolicy.Probe(r.Current, r.V4, r.V3, r.V2, r.V1);
            Check.Equal(VersionedResumeSource.V4, offer.Source);
            Check.True(r.Current.Save(Upgrade(offer.Result.Snapshot!).Snapshot!).Success);
            for (var i = 0; i < files.Length; i++) Check.Equal(before[i], Hash(files[i]));
            Check.Equal(5, r.Current.Load().Snapshot!.SchemaVersion);
        }));
        tests.Add(("SaveV5", "RepositoryRejectsBadBouts", () =>
        {
            var r = Repositories();
            Check.True(!r.Current.Save(SparV5(Spar(2))).Success, "编号不连续的战绩不应写盘");
            Check.Equal(LoadStatus.NotFound, r.Current.Load().Status);
            Check.True(r.Current.Save(SparV5(Spar(1))).Success);
            Check.Equal(1, r.Current.Load().Snapshot!.Bouts!.Count);
        }));
    }
}
