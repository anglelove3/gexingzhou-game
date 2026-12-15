namespace GeXingzhou.Domain;

public enum EveningOpponent { Quick, Guard, Roamer, Leader }
public enum EveningWeapon { Wraps, Gloves, Stick }

public sealed record EveningFight(EveningOpponent Opponent, EveningWeapon Weapon, int Fatigue, bool Observed)
{
    public string WaveId => StoryOpponents.WaveId(StoryOpponents.OpponentId(Opponent));
    public string WeaponId => Weapon switch { EveningWeapon.Gloves => "gloves", EveningWeapon.Stick => "stick", _ => "wraps" };
    public double OpeningStamina(CombatStats stats) => Math.Max(1, stats.Stamina - Fatigue);
}

// A running match at settlement means the player chose to leave.
public sealed record EveningFightRecord(EveningFight Fight, CombatResult Result, double Seconds, int Health,
    double OpeningStamina, double? FirstContactStamina, double FirstFiveSecondsMinimum, int EmptyStamina,
    int Attacks = 0, int Hits = 0, bool CounterHit = false, bool ChargedHit = false);

public sealed class NeighborhoodEvening
{
    public const int TimeBudget = 6;
    public const int DuelCost = 2;
    public const int PreparationCost = 1;
    public const int RestRecovery = 20;
    public const int MaxFights = 3;
    private const int FightFatigue = 30;
    private readonly List<EveningFightRecord> fights = new();
    private readonly HashSet<EveningOpponent> observed = new();
    private EveningFight? activeFight;
    public IReadOnlyList<EveningOpponent> Opponents { get; }
    public int TimeRemaining { get; private set; } = TimeBudget;
    public int Fatigue { get; private set; }
    public bool Rested { get; private set; }
    public EveningWeapon? Borrowed { get; private set; }
    public EveningWeapon? NextWeapon { get; private set; }
    public IReadOnlyList<EveningFightRecord> Fights => fights;
    public IReadOnlyCollection<EveningOpponent> Observed => observed;
    public int FatigueAfterRest => Math.Max(0, Fatigue - RestRecovery);
    public bool CanRest => CanPrepare && Fatigue > 0 && !Rested;
    public bool CanBorrow => CanPrepare && !Borrowed.HasValue;
    public bool CanObserve(EveningOpponent opponent) => CanPrepare && Unfought(opponent) && !observed.Contains(opponent);
    public bool IsComplete => activeFight == null && (fights.Count == MaxFights ||
        (!Opponents.Any(o => Preview(o) != null) && !CanRest && !CanBorrow && !Opponents.Any(CanObserve)));
    private bool CanPrepare => activeFight == null && TimeRemaining >= PreparationCost && fights.Count < MaxFights;

    public NeighborhoodEvening(IEnumerable<EveningOpponent> opponents) => Opponents = opponents.Distinct().ToArray();

    private bool Unfought(EveningOpponent opponent) => Opponents.Contains(opponent) && fights.All(f => f.Fight.Opponent != opponent);

    public EveningFight? Preview(EveningOpponent opponent) => activeFight == null && TimeRemaining >= DuelCost && Unfought(opponent)
        ? new(opponent, NextWeapon ?? EveningWeapon.Wraps, Fatigue, observed.Contains(opponent)) : null;

    public bool Rest()
    {
        if (!CanRest) return false;
        TimeRemaining -= PreparationCost;
        Fatigue = FatigueAfterRest;
        Rested = true;
        return true;
    }

    public bool Observe(EveningOpponent opponent)
    {
        if (!CanObserve(opponent)) return false;
        TimeRemaining -= PreparationCost;
        observed.Add(opponent);
        return true;
    }

    public bool Borrow(EveningWeapon weapon)
    {
        if (!CanBorrow || weapon is not (EveningWeapon.Gloves or EveningWeapon.Stick)) return false;
        TimeRemaining -= PreparationCost;
        Borrowed = NextWeapon = weapon;
        return true;
    }

    public bool Begin(EveningFight fight)
    {
        if (Preview(fight.Opponent) != fight) return false;
        TimeRemaining -= DuelCost;
        NextWeapon = null;
        activeFight = fight;
        return true;
    }

    public bool Settle(EveningFightRecord result)
    {
        if (activeFight != result.Fight) return false;
        activeFight = null;
        Fatigue = Math.Min(60, Fatigue + FightFatigue);
        fights.Add(result);
        return true;
    }

    // Only called between fights: Fights holds settled records, so a restored run never has an active fight.
    public EveningRunState ToState(string sceneId, Position2 origin) => new(sceneId, origin, TimeRemaining, Fatigue, Rested, Borrowed, NextWeapon,
        Opponents, observed.OrderBy(o => o).ToArray(), fights.ToArray());

    public static NeighborhoodEvening FromState(EveningRunState state)
    {
        var run = new NeighborhoodEvening(state.Opponents);
        run.TimeRemaining = state.TimeRemaining;
        run.Fatigue = state.Fatigue;
        run.Rested = state.Rested;
        run.Borrowed = state.Borrowed;
        run.NextWeapon = state.NextWeapon;
        foreach (var opponent in state.Observed) run.observed.Add(opponent);
        run.fights.AddRange(state.Fights);
        return run;
    }
}

public sealed class EveningFightMetrics
{
    private readonly CombatMatch match;
    private readonly double openingStamina;
    private double? firstContact;
    private double firstFiveMinimum;
    private int hits;
    private bool chargedHit;

    public EveningFightMetrics(CombatMatch match)
    {
        this.match = match;
        openingStamina = firstFiveMinimum = match.Player.Stamina;
    }

    public void ObserveStep()
    {
        if (match.TickCount <= 300) firstFiveMinimum = Math.Min(firstFiveMinimum, match.Player.Stamina);
        if (!firstContact.HasValue && match.Events.Any(e => e.Kind is "hit" or "block" or "break" or "down"))
            firstContact = match.Player.Stamina;
        foreach (var hit in match.Events)
        {
            if (hit.SourceId != match.Player.Id || hit.Damage <= 0 || hit.Kind is not ("hit" or "break" or "down")) continue;
            hits++;
            chargedHit |= hit.MoveId == "charged" && hit.TargetId == match.Enemies[0].Id;
        }
    }

    public EveningFightRecord Result(EveningFight fight, bool counterHit = false) => new(fight, match.Result, match.Statistics.ActiveSeconds,
        match.Player.Health, openingStamina, firstContact, firstFiveMinimum, match.Statistics.EmptyStamina,
        match.Statistics.LightAttacks + match.Statistics.HeavyAttacks, hits, counterHit, chargedHit);
}
