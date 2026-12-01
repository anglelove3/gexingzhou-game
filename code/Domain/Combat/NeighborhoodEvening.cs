namespace GeXingzhou.Domain;

public enum EveningOpponent { Quick, Guard }
public enum EveningWeapon { Wraps, Gloves, Stick }

public sealed record EveningFight(EveningOpponent Opponent, EveningWeapon Weapon, int Fatigue, bool Observed)
{
    public string WaveId => Opponent == EveningOpponent.Quick ? "a1" : "b1";
    public string WeaponId => Weapon switch { EveningWeapon.Gloves => "gloves", EveningWeapon.Stick => "stick", _ => "wraps" };
    public double OpeningStamina(CombatStats stats) => Math.Max(1, stats.Stamina - Fatigue);
}

// A running match at settlement means the player chose to leave.
public sealed record EveningFightRecord(EveningFight Fight, CombatResult Result, double Seconds, int Health,
    double OpeningStamina, double? FirstContactStamina, double FirstFiveSecondsMinimum, int EmptyStamina,
    int Attacks = 0, int Hits = 0);

public sealed class NeighborhoodEvening
{
    public const int TimeBudget = 6;
    public const int DuelCost = 2;
    public const int PreparationCost = 1;
    public const int RestRecovery = 20;
    private const int FightFatigue = 30;
    private static readonly EveningOpponent[] Opponents = Enum.GetValues<EveningOpponent>();
    private readonly List<EveningFightRecord> fights = new();
    private readonly HashSet<EveningOpponent> observed = new();
    private EveningFight? activeFight;
    public int TimeRemaining { get; private set; } = TimeBudget;
    public int Fatigue { get; private set; }
    public bool Rested { get; private set; }
    public EveningWeapon? Borrowed { get; private set; }
    public EveningWeapon? NextWeapon { get; private set; }
    public IReadOnlyList<EveningFightRecord> Fights => fights;
    public IReadOnlyCollection<EveningOpponent> Observed => observed;
    public bool CanRest => CanPrepare && Fatigue > 0 && !Rested;
    public bool CanBorrow => CanPrepare && !Borrowed.HasValue;
    public bool CanObserve(EveningOpponent opponent) => CanPrepare && Unfought(opponent) && !observed.Contains(opponent);
    public bool IsComplete => activeFight == null && (fights.Count == Opponents.Length ||
        (!Opponents.Any(o => Preview(o) != null) && !CanRest && !CanBorrow && !Opponents.Any(CanObserve)));
    private bool CanPrepare => activeFight == null && TimeRemaining >= PreparationCost && fights.Count < Opponents.Length;

    private bool Unfought(EveningOpponent opponent) => Opponents.Contains(opponent) && fights.All(f => f.Fight.Opponent != opponent);

    public EveningFight? Preview(EveningOpponent opponent) => activeFight == null && TimeRemaining >= DuelCost && Unfought(opponent)
        ? new(opponent, NextWeapon ?? EveningWeapon.Wraps, Fatigue, observed.Contains(opponent)) : null;

    public bool Rest()
    {
        if (!CanRest) return false;
        TimeRemaining -= PreparationCost;
        Fatigue = Math.Max(0, Fatigue - RestRecovery);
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
}

public sealed class EveningFightMetrics
{
    private readonly CombatMatch match;
    private readonly double openingStamina;
    private double? firstContact;
    private double firstFiveMinimum;
    private int hits;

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
        hits += match.Events.Count(e => e.SourceId == match.Player.Id && e.Damage > 0 && e.Kind is "hit" or "break" or "down");
    }

    public EveningFightRecord Result(EveningFight fight) => new(fight, match.Result, match.Statistics.ActiveSeconds,
        match.Player.Health, openingStamina, firstContact, firstFiveMinimum, match.Statistics.EmptyStamina,
        match.Statistics.LightAttacks + match.Statistics.HeavyAttacks, hits);
}
