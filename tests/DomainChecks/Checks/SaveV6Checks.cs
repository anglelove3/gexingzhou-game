using GeXingzhou.Domain;
using System.Security.Cryptography;
using System.Text.Json;

namespace GeXingzhou.DomainChecks;

public static class SaveV6Checks
{
    private static CombatCatalog Catalog() => CombatCatalog.Parse(File.ReadAllText("content/combat/combat.json"));
    private static StoryBout Spar(int index) => new()
    {
        Id = "bout-" + index, Mode = "story_spar", OpponentId = StoryOpponents.Quick, WaveId = "a1", WeaponId = "wraps",
        Result = CombatResult.Won, Seconds = 12.5, Health = 80, Attacks = 7, Hits = 5
    };
    private static WorldSnapshot SparV6(CombatCatalog catalog, params StoryBout[] bouts) => StreetFixtures.V4() with
    {
        SchemaVersion = 6, ContentVersion = "vs01-0.6", Stage = SliceStage.CandyHeyDelivered,
        Bouts = bouts, Growth = CombatProgress.New(catalog)
    };
    private static WorldSnapshot MemoryV6(CombatCatalog catalog, Position2 position, Position2 returnPosition) =>
        SaveMigrationFixtures.LegacyMemory(null, false) with
        {
            SchemaVersion = 6, ContentVersion = "vs01-0.6", PlayerPosition = position,
            ReturnContext = new("soup_shop", returnPosition, "soup.return", true),
            Bouts = Array.Empty<StoryBout>(), Growth = CombatProgress.New(catalog)
        };

    public static void Register(List<(string Group, string Name, Action Run)> tests)
    {
        tests.Add(("SaveV6", "CreateNewAndRoundTrip", () =>
        {
            var catalog = Catalog();
            var codec = new SaveV6Codec(StreetFixtures.Current(), catalog);
            var growth = CombatProgress.New(catalog).Reward("a1", catalog);
            var fresh = SaveV6Codec.CreateNew(new GameSettings { SubtitleSize = 32 }, StreetFixtures.Current(), growth);
            Check.Equal(6, fresh.SchemaVersion); Check.Equal("vs01-0.6", fresh.ContentVersion);
            Check.Equal(0, fresh.Bouts!.Count); Check.True(fresh.Evening == null, "v6 新档不应带当晚状态");
            Check.Equal("combat-0.2", fresh.Growth!.ContentVersion);
            Check.Equal(50, fresh.Growth.Experience);
            Check.Equal(32, fresh.Settings.SubtitleSize);
            Check.True(!ReferenceEquals(fresh.Growth, growth), "CreateNew 应复制成长");
            var loaded = codec.Read(SaveMigrationFixtures.Json(SparV6(catalog, Spar(1), Spar(2))));
            Check.Equal(LoadStatus.Loaded, loaded.Status);
            Check.Equal(2, loaded.Snapshot!.Bouts!.Count);
            Check.True(loaded.Snapshot.Growth!.Validate(catalog) == null, "v6 读回成长应有效");
            Check.Equal("已读取存档。", loaded.Message);
        }));

        tests.Add(("SaveV6", "CopyAndMutationIsolation", () =>
        {
            var catalog = Catalog();
            var original = CombatProgress.New(catalog).Reward("a1", catalog);
            var copy = original.Copy();
            copy.Owned.Add("gloves"); copy.Equipment["weapon"] = "gloves"; copy.Completed.Add("a2");
            Check.True(!original.Owned.Contains("gloves") && original.Equipment["weapon"] == "wraps" && original.Completed.SequenceEqual(new[] { "a1" }),
                "CombatProgress.Copy 必须深拷贝集合与装备");
        }));

        tests.Add(("SaveV6", "RejectsUnknownDuplicateAndGrowthShape", () =>
        {
            var catalog = Catalog();
            var codec = new SaveV6Codec(StreetFixtures.Current(), catalog);
            var text = SaveMigrationFixtures.Json(SparV6(catalog, Spar(1)));
            Check.Equal(LoadStatus.Corrupt, codec.Read(text.Insert(1, "\"unknown\":true,")).Status);
            Check.Equal(LoadStatus.Corrupt, codec.Read(text.Insert(1, "\"scene_id\":\"community_gate\",")).Status);
            var noGrowth = SaveMigrationFixtures.Json(SparV6(catalog) with { Growth = null });
            Check.Equal(LoadStatus.Corrupt, codec.Read(noGrowth).Status);
            var badShape = text.Replace("\"growth\":{", "\"growth\":\"bad\",\"removed\":{", StringComparison.Ordinal);
            Check.True(badShape != text);
            Check.Equal(LoadStatus.Corrupt, codec.Read(badShape).Status);
            Check.Equal(LoadStatus.Corrupt, codec.Read(SaveMigrationFixtures.Json(SparV6(catalog) with { Bouts = null })).Status);
            Check.True(codec.Validate(SparV6(catalog) with { Growth = null }) != null, "缺 growth 应被校验拒绝");
        }));

        tests.Add(("SaveV6", "RejectsInvalidGrowthAndOtherVersions", () =>
        {
            var catalog = Catalog();
            var codec = new SaveV6Codec(StreetFixtures.Current(), catalog);
            var legacyGrowth = CombatCatalog.ParseAny(File.ReadAllText("content/combat/compat/combat-0.1.json"));
            var oldContent = CombatProgress.New(legacyGrowth);
            Check.Equal(LoadStatus.Corrupt, codec.Read(SaveMigrationFixtures.Json(SparV6(catalog) with { Growth = oldContent })).Status);
            Check.Equal(LoadStatus.Corrupt, codec.Read(SaveMigrationFixtures.Json(SparV6(catalog) with { Growth = CombatProgress.New(catalog) with { Experience = 99 } })).Status);
            Check.Equal(LoadStatus.Corrupt, codec.Read(SaveMigrationFixtures.Json(SparV6(catalog) with { Growth = CombatProgress.New(catalog) with { RunId = "bad-id" } })).Status);
            Check.Equal(LoadStatus.UnsupportedVersion, codec.Read(SaveMigrationFixtures.Json(StreetFixtures.V4())).Status);
            var v5 = SparV6(catalog) with { SchemaVersion = 5, ContentVersion = "vs01-0.5" };
            Check.Equal(LoadStatus.UnsupportedVersion, codec.Read(SaveMigrationFixtures.Json(v5)).Status);
            var future = SparV6(catalog) with { SchemaVersion = 7, ContentVersion = "vs01-0.7" };
            Check.Equal(LoadStatus.UnsupportedVersion, codec.Read(SaveMigrationFixtures.Json(future)).Status);
            Check.Equal(LoadStatus.Corrupt, codec.Read("{\"schema_version\":6,\"content_version\":\"vs01-0.6\",\"future\":true}").Status);
        }));

        tests.Add(("SaveV6", "PositionClampAndMemoryCoordinates", () =>
        {
            var catalog = Catalog();
            var codec = new SaveV6Codec(StreetFixtures.Current(), catalog);
            var blocked = SparV6(catalog) with { SceneId = "convenience_street", PlayerPosition = new Position2(800, 370) };
            var moved = codec.Read(SaveMigrationFixtures.Json(blocked));
            Check.Equal(LoadStatus.Loaded, moved.Status);
            Check.Equal(StreetFixtures.Current().Profiles["convenience_street"].Anchors["safe"], moved.Snapshot!.PlayerPosition);
            Check.True(moved.Message.Contains("安全位置"), "位置回退应提示安全位置");
            var memoryOk = MemoryV6(catalog, new Position2(320, 280), new Position2(400, 430));
            Check.Equal<string?>(null, codec.Validate(memoryOk));
            var memoryLoaded = codec.Read(SaveMigrationFixtures.Json(memoryOk));
            Check.Equal(LoadStatus.Loaded, memoryLoaded.Status);
            Check.Equal(new Position2(320, 280), memoryLoaded.Snapshot!.PlayerPosition);
            Check.Equal(new Position2(400, 430), memoryLoaded.Snapshot.ReturnContext!.Position);
            Check.Equal("已读取存档。", memoryLoaded.Message);
            var memoryBad = MemoryV6(catalog, new Position2(900, 280), new Position2(400, 430));
            Check.Equal("回忆虚拟坐标异常。", codec.Validate(memoryBad));
            var broken = codec.Read(SaveMigrationFixtures.Json(memoryBad));
            Check.Equal(LoadStatus.Corrupt, broken.Status);
            Check.Equal("回忆虚拟坐标异常。", broken.Message);
            var returnBlocked = MemoryV6(catalog, new Position2(320, 280), new Position2(470, 430));
            Check.True(codec.Validate(returnBlocked) != null, "回忆返回位置不在可行走地面应被严格校验拒绝");
            var returned = codec.Read(SaveMigrationFixtures.Json(returnBlocked));
            Check.Equal(LoadStatus.Loaded, returned.Status);
            Check.Equal(new Position2(320, 280), returned.Snapshot!.PlayerPosition);
            Check.Equal(StreetFixtures.Current().Profiles["soup_shop"].Anchors["safe"], returned.Snapshot.ReturnContext!.Position);
            Check.True(returned.Message.Contains("安全位置"), "回忆返回位置回退应提示安全位置");
        }));
    }
}
