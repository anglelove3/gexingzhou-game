using System.Text.Json;
namespace GeXingzhou.Domain;

public sealed class SaveV6Codec : ISaveCodec
{
    private readonly NavigationCatalog navigation;
    private readonly CombatCatalog combat;
    private static readonly HashSet<string> RootFields = new(StringComparer.Ordinal){
        "schema_version","content_version","scene_id","player_position","stage","game_day","time_block","candy_count",
        "completed_actions","discovered_ids","phone_state","invitation_state","choice_codes","memory_state","return_context",
        "memory_ordinal","memory_visit_ordinal","playthrough_id","scene_active_milliseconds","settings","bouts","evening","growth"};

    public SaveV6Codec(NavigationCatalog navigation, CombatCatalog combat)
    {
        this.navigation = navigation ?? throw new ArgumentNullException(nameof(navigation));
        this.combat = combat ?? throw new ArgumentNullException(nameof(combat));
    }

    public LoadResult Read(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json); var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("schema_version", out var schema) || !schema.TryGetInt32(out var version) ||
                !root.TryGetProperty("content_version", out var content) || content.ValueKind != JsonValueKind.String)
                return Corrupt("存档版本字段缺失或类型错误。");
            if (version != 6 || content.GetString()! != "vs01-0.6") return new(LoadStatus.UnsupportedVersion, null, "不支持的存档版本，原档已保留。");
            if (SaveV4Codec.HasDuplicateFields(root)) return Corrupt("存档含重复字段。");
            var names = new HashSet<string>(StringComparer.Ordinal);
            foreach (var field in root.EnumerateObject()) if (!RootFields.Contains(field.Name) || !names.Add(field.Name)) return Corrupt("存档含未知或重复字段。");
            if (root.TryGetProperty("discovered_ids", out var discovered))
            {
                if (discovered.ValueKind != JsonValueKind.Array) return Corrupt("发现记录类型错误。");
                var ids = new HashSet<string>(StringComparer.Ordinal);
                foreach (var id in discovered.EnumerateArray()) if (id.ValueKind != JsonValueKind.String || !ids.Add(id.GetString()!)) return Corrupt("发现记录包含重复或错误的ID。");
            }
            if (!root.TryGetProperty("bouts", out var bouts) || bouts.ValueKind != JsonValueKind.Array) return Corrupt("战绩记录缺失或类型错误。");
            if (root.TryGetProperty("evening", out var evening) && evening.ValueKind is not (JsonValueKind.Object or JsonValueKind.Null)) return Corrupt("当晚进度类型错误。");
            if (!root.TryGetProperty("growth", out var growth) || growth.ValueKind != JsonValueKind.Object) return Corrupt("战斗成长记录缺失或类型错误。");
        }
        catch (JsonException) { return Corrupt("存档无法解析，原档已保留。"); }
        catch (InvalidOperationException) { return Corrupt("存档字段类型错误。"); }
        var parsed = SaveJsonReader.Read(json, 6, "vs01-0.6", s => ValidateCore(s, true));
        if (parsed.Status != LoadStatus.Loaded) return parsed;
        var snapshot = parsed.Snapshot!; var moved = false;
        if (snapshot.SceneId != "memory_soup_table" && !NavigationGeometry.CanStand(navigation.Profiles[snapshot.SceneId], snapshot.PlayerPosition))
        { snapshot = snapshot with { PlayerPosition = navigation.Profiles[snapshot.SceneId].Anchors["safe"] }; moved = true; }
        if (snapshot.ReturnContext is { } context && !NavigationGeometry.CanStand(navigation.Profiles["soup_shop"], context.Position))
        { snapshot = snapshot with { ReturnContext = context with { Position = navigation.Profiles["soup_shop"].Anchors["safe"] } }; moved = true; }
        var error = ValidateCore(snapshot, false);
        if (error != null) return Corrupt(error);
        return new(LoadStatus.Loaded, snapshot, moved ? "家具占位已调整，角色回到同场景安全位置。" : "已读取存档。");
    }

    public string? Validate(WorldSnapshot snapshot) => ValidateCore(snapshot, false);

    private string? ValidateCore(WorldSnapshot snapshot, bool allowBlocked)
    {
        if (snapshot == null) return "空存档。";
        if (snapshot.SchemaVersion != 6 || snapshot.ContentVersion != "vs01-0.6") return "不支持的存档版本。";
        var error = SaveRepository.ValidateStory(snapshot, 6); if (error != null) return error;
        error = StoryBoutPolicy.Validate(snapshot); if (error != null) return error;
        error = EveningStatePolicy.Validate(snapshot, navigation); if (error != null) return error;
        if (snapshot.Growth == null) return "战斗成长记录缺失。";
        error = snapshot.Growth.Validate(combat); if (error != null) return error;
        if (snapshot.SceneId == "memory_soup_table")
        {
            if (!float.IsFinite(snapshot.PlayerPosition.X) || snapshot.PlayerPosition.X < 8 || snapshot.PlayerPosition.X > 632 || snapshot.PlayerPosition.Y != 280) return "回忆虚拟坐标异常。";
        }
        else if (!ValidPosition(snapshot.SceneId, snapshot.PlayerPosition, allowBlocked)) return "存档位置不在可行走地面。";
        if (snapshot.ReturnContext is { } context && !ValidPosition("soup_shop", context.Position, allowBlocked)) return "回忆返回位置不在可行走地面。";
        return null;
    }

    // 读取时允许越界于可行走地面但仍在场景范围内的有限坐标，随后统一夹回同场景 safe 锚点并再做严格校验。
    private bool ValidPosition(string scene, Position2 position, bool allowBlocked) => navigation.Profiles.TryGetValue(scene, out var profile) &&
        (NavigationGeometry.CanStand(profile, position) ||
         allowBlocked && profile.Mode == WorldMode.Depth2D && float.IsFinite(position.X) && float.IsFinite(position.Y) &&
         position.X >= 0 && position.X <= profile.Width && position.Y >= 0 && position.Y <= profile.Height);

    private static LoadResult Corrupt(string message) => new(LoadStatus.Corrupt, null, message);

    public static WorldSnapshot CreateNew(GameSettings settings, NavigationCatalog navigation, CombatProgress growth)
    {
        if (navigation == null || growth == null) throw new ArgumentNullException(nameof(growth));
        return new()
        {
            SchemaVersion = 6,
            ContentVersion = "vs01-0.6",
            Bouts = Array.Empty<StoryBout>(),
            Evening = null,
            Growth = growth.Copy(),
            Settings = settings.Normalize(),
            PlayerPosition = navigation.Profiles["community_gate"].Anchors["safe"]
        };
    }
}
