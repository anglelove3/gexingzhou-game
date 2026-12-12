namespace GeXingzhou.Domain;

public sealed record StoryBout
{
    public string Id { get; init; } = "";
    public string Mode { get; init; } = "";
    public string OpponentId { get; init; } = "";
    public string WaveId { get; init; } = "";
    public string WeaponId { get; init; } = "";
    public CombatResult Result { get; init; }
    public double Seconds { get; init; }
    public int Health { get; init; }
    public int Attacks { get; init; }
    public int Hits { get; init; }
    public bool CounterHit { get; init; }
    public bool ChargedHit { get; init; }
    public bool GrowthCredited { get; init; }
}
