namespace GeXingzhou.Domain;

public sealed record CalendarState
{
    public int Day { get; init; } = 1;
    public int BlockIndex { get; init; }
    public int ActionBudgetRemaining { get; init; }
    public int HintChipsRemaining { get; init; }
    public bool AtHotel { get; init; }
    public string? ActiveFollowup { get; init; }
    public bool Finished { get; init; }
    public IReadOnlySet<string> Completed { get; init; } = new HashSet<string>();
    public IReadOnlySet<string> CoveredByFriend { get; init; } = new HashSet<string>();
    public IReadOnlySet<string> FollowupResolved { get; init; } = new HashSet<string>();
}

public sealed record CalendarPreview(bool Allowed, string? ErrorCode, int Cost, int ChipCost, string BlockBefore, string BlockAfter);
public sealed record CalendarHotelPreview(bool Allowed, string? ErrorCode, int RemainingBudget, IReadOnlyList<string> WillCover, string? Followup);
public sealed record CalendarTransition(bool Applied, CalendarState Next, string? ErrorCode = null);
