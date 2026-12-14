namespace GeXingzhou.Domain;

public static class EveningStatePolicy
{
    public static string? Validate(WorldSnapshot snapshot, NavigationCatalog navigation)
    {
        if (snapshot.Evening is not { } state) return null;
        if (state.SceneId != "convenience_street" || snapshot.SceneId != "convenience_street" || snapshot.Stage != SliceStage.SliceComplete) return "当晚进度与场景或任务阶段不一致。";
        if (!navigation.Profiles.TryGetValue("convenience_street", out var profile) || !NavigationGeometry.CanStand(profile, state.Origin)) return "当晚起点不在可行走地面。";
        if (state.TimeRemaining is < 0 or > 6 || state.Fatigue is < 0 or > 60 || state.Fights == null || state.Fights.Count > NeighborhoodEvening.MaxFights) return "当晚时间或疲劳异常。";
        if (state.Opponents == null || state.Opponents.Count == 0 || state.Observed == null) return "当晚进度内容不完整。";
        if (state.Opponents.Distinct().Count() != state.Opponents.Count || state.Opponents.Any(o => !Enum.IsDefined(o))) return "当晚对手池异常。";
        if (state.Observed.Any(o => !state.Opponents.Contains(o))) return "当晚观察记录超出对手池。";
        if (state.Borrowed is not (null or EveningWeapon.Gloves or EveningWeapon.Stick) || state.NextWeapon is not (null or EveningWeapon.Gloves or EveningWeapon.Stick)) return "当晚借用武器异常。";
        foreach (var record in state.Fights)
        {
            if (record == null || record.Fight == null || !Enum.IsDefined(record.Fight.Opponent) || !Enum.IsDefined(record.Fight.Weapon) || record.Fight.Fatigue is < 0 or > 60) return "当晚约战记录异常。";
            if (!Enum.IsDefined(record.Result) || !double.IsFinite(record.Seconds) || record.Seconds < 0 || record.Health < 0 || record.EmptyStamina < 0 || record.Attacks < 0 || record.Hits < 0) return "当晚约战数值异常。";
            if (!double.IsFinite(record.OpeningStamina) || !double.IsFinite(record.FirstFiveSecondsMinimum) || record.FirstContactStamina is { } contact && !double.IsFinite(contact)) return "当晚耐力记录异常。";
        }
        return null;
    }
}
