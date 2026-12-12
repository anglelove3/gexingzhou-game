namespace GeXingzhou.Domain;

public sealed record EveningRunState(string SceneId, Position2 Origin, int TimeRemaining, int Fatigue, bool Rested,
    EveningWeapon? Borrowed, EveningWeapon? NextWeapon, IReadOnlyList<EveningOpponent> Opponents,
    IReadOnlyList<EveningOpponent> Observed, IReadOnlyList<EveningFightRecord> Fights);
