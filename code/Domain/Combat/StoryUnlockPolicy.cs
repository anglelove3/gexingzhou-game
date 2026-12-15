namespace GeXingzhou.Domain;

public static class StoryUnlockPolicy
{
    public static IReadOnlyList<string> Unlocked(WorldSnapshot snapshot)
    {
        var beaten = (snapshot.Bouts ?? Array.Empty<StoryBout>())
            .Where(b => StoryOpponents.IsDuel(b.Mode) && b.Result == CombatResult.Won)
            .Select(b => b.OpponentId).ToHashSet(StringComparer.Ordinal);
        var unlocked = new List<string> { StoryOpponents.Quick };
        if (beaten.Contains(StoryOpponents.Quick)) unlocked.Add(StoryOpponents.Guard);
        if (beaten.Contains(StoryOpponents.Guard)) { unlocked.Add(StoryOpponents.Roamer); unlocked.Add(StoryOpponents.Leader); }
        return unlocked;
    }
}
