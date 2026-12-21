namespace GeXingzhou.Domain;

public static class SaveV6Adapter
{
    public static LoadResult Upgrade(WorldSnapshot source, NavigationCatalog frozenV2, NavigationCatalog frozenV3,
        NavigationCatalog currentNavigation, CombatCatalog combat, CombatProgress? importedGrowth = null)
    {
        if (source == null) return new(LoadStatus.Corrupt, null, "空存档。");
        if (combat == null) return new(LoadStatus.Corrupt, null, "战斗配置不可用，原档已保留。");
        string? message = null;
        if (source.SchemaVersion <= 4)
        {
            var upgradedV5 = SaveV5Adapter.Upgrade(source, frozenV2, frozenV3, currentNavigation);
            if (upgradedV5.Status != LoadStatus.Loaded) return upgradedV5;
            source = upgradedV5.Snapshot!; message = upgradedV5.Message;
        }
        else if (source.SchemaVersion != 5 || source.ContentVersion != "vs01-0.5")
            return new(LoadStatus.UnsupportedVersion, null, "不支持的旧档版本，原档已保留。");
        var error = new SaveV5Codec(currentNavigation).Validate(source);
        if (error != null) return new(LoadStatus.Corrupt, null, error);
        var growth = (importedGrowth ?? CombatProgress.New(combat)).Copy();
        var candidate = source with
        {
            SchemaVersion = 6, ContentVersion = "vs01-0.6",
            Growth = growth,
            Bouts = (source.Bouts ?? Array.Empty<StoryBout>()).Select(b => b with { }).ToArray(),
            Evening = source.Evening is { } evening ? evening with
            {
                Opponents = evening.Opponents.ToArray(), Observed = evening.Observed.ToArray(), Fights = evening.Fights.ToArray()
            } : null,
            CompletedActions = new(source.CompletedActions), ChoiceCodes = new(source.ChoiceCodes),
            DiscoveredIds = new(source.DiscoveredIds), SceneActiveMilliseconds = new(source.SceneActiveMilliseconds),
            Settings = source.Settings with { }, InvitationState = source.InvitationState with { },
            ReturnContext = source.ReturnContext is { } context ? context with { } : null,
            MemoryState = source.MemoryState is { } memory ? memory with { PushedCoinIds = new(memory.PushedCoinIds) } : null
        };
        error = new SaveV6Codec(currentNavigation, combat).Validate(candidate);
        if (error != null) return new(LoadStatus.Corrupt, null, error);
        return new(LoadStatus.Loaded, candidate,
            message?.Contains("安全位置") == true ? "旧档已复制升级为v6副本；家具占位已调整，原档未修改。" : "旧档已复制升级为v6副本，原档未修改。");
    }
}
