namespace GeXingzhou.Domain;

public sealed class StoryBoutMetrics
{
    private readonly CombatMatch match;
    private int hits;
    private bool chargedHit;

    public StoryBoutMetrics(CombatMatch match) => this.match = match;

    public int Hits => hits;
    public bool ChargedHit => chargedHit;

    public void ObserveStep()
    {
        foreach (var hit in match.Events)
        {
            if (hit.SourceId != match.Player.Id || hit.Damage <= 0 || hit.Kind is not ("hit" or "break" or "down")) continue;
            hits++;
            chargedHit |= hit.MoveId == "charged" && hit.TargetId == match.Enemies[0].Id;
        }
    }

    public static int CountAttacks(CombatStatistics statistics) =>
        statistics.LightAttacks + statistics.HeavyAttacks + statistics.AreaCasts +
        (statistics.GroundStomp?.Casts ?? 0) + (statistics.OpeningPalms?.Casts ?? 0);
}
