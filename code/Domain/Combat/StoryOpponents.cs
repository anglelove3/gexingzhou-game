namespace GeXingzhou.Domain;

public static class StoryOpponents
{
    public const string Quick = "quick", Guard = "guard", Roamer = "roamer", Leader = "leader";
    public static readonly IReadOnlyList<string> All = new[] { Quick, Guard, Roamer, Leader };
    public static string Name(string id) => id switch { Quick => "快手梁", Guard => "钟不动", Roamer => "泥鳅", Leader => "周哥", _ => id };
    public static string WaveId(string id) => id switch { Quick => "a1", Guard => "b1", Roamer => "b2", Leader => "c2", _ => throw new ArgumentException("未知对手 " + id) };
    public static string NodeId(string id) => id switch { Quick => "street-duel", Guard => "street-duel-guard", Roamer => "street-duel-roamer", Leader => "street-duel-leader", _ => throw new ArgumentException("未知对手 " + id) };
    public static string FromNodeId(string nodeId) => nodeId switch { "street-duel" => Quick, "street-duel-guard" => Guard, "street-duel-roamer" => Roamer, "street-duel-leader" => Leader, _ => "" };
    public static bool IsDuel(string mode) => mode is "street_duel" or "evening_duel";
    public static string OpponentId(EveningOpponent opponent) => opponent switch
    {
        EveningOpponent.Quick => Quick,
        EveningOpponent.Guard => Guard,
        EveningOpponent.Roamer => Roamer,
        EveningOpponent.Leader => Leader,
        _ => throw new ArgumentException("未知当晚对手 " + opponent)
    };
    public static EveningOpponent ToEveningOpponent(string id) => id switch
    {
        Quick => EveningOpponent.Quick,
        Guard => EveningOpponent.Guard,
        Roamer => EveningOpponent.Roamer,
        Leader => EveningOpponent.Leader,
        _ => throw new ArgumentException("未知当晚对手 " + id)
    };
}
