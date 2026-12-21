namespace GeXingzhou.Domain;

public enum FieldConflictFightOutcome { Won, Lost, Abandoned }

public sealed record FieldConflictClosure(
    string Method,
    string ResultCode,
    string Closure,
    FieldConflictFightOutcome? FightOutcome,
    string LandResult,
    string FatherResponseKey,
    bool ResolvesMainEnding);

public static class FieldConflictPolicy
{
    public const string Fight = "fight";
    public const string Stop = "stop";
    public const string Talk = "talk";
    public const string Grandma = "grandma";
    public const string Contact = "contact";

    public const string FightWon = "fight_won";
    public const string FightLost = "fight_lost";
    public const string Stopped = "stopped";
    public const string Talked = "talked";
    public const string GrandmaCalled = "grandma_called";
    public const string ContactMade = "contact_made";

    public const string ClosureGrandmaStop = "grandma_stop";
    public const string ClosureAgreed = "agreed";
    public const string LandUnchanged = "unchanged";
    public const string FatherPrefix = "field.father.";

    public static IReadOnlyList<string> Methods { get; } = new[] { Fight, Stop, Talk, Grandma, Contact };
    public static IReadOnlyList<string> Closures { get; } = new[] { ClosureGrandmaStop, ClosureAgreed };

    public static FieldConflictClosure Resolve(string method, FieldConflictFightOutcome? fightOutcome = null)
    {
        var (result, closure) = Expected(method, fightOutcome);
        var resolved = new FieldConflictClosure(method, result, closure, method == Fight ? fightOutcome : null,
            LandUnchanged, FatherPrefix + result, false);
        Validate(resolved);
        return resolved;
    }

    public static void Validate(FieldConflictClosure closure)
    {
        if (closure == null) throw new ArgumentException("冲突收束不能为空。");
        var (result, expectedClosure) = Expected(closure.Method, closure.FightOutcome);
        if (closure.ResultCode != result || closure.Closure != expectedClosure ||
            closure.LandResult != LandUnchanged || closure.FatherResponseKey != FatherPrefix + result ||
            closure.ResolvesMainEnding)
            throw new ArgumentException("冲突收束不合法。");
    }

    private static (string ResultCode, string Closure) Expected(string method, FieldConflictFightOutcome? fightOutcome)
    {
        if (method == Fight)
        {
            return fightOutcome switch
            {
                FieldConflictFightOutcome.Won => (FightWon, ClosureGrandmaStop),
                FieldConflictFightOutcome.Lost => (FightLost, ClosureGrandmaStop),
                FieldConflictFightOutcome.Abandoned => (Stopped, ClosureGrandmaStop),
                _ => throw new ArgumentException("战斗结算结果不合法。")
            };
        }
        if (fightOutcome.HasValue) throw new ArgumentException("未进入战斗的路径不能携带战斗结果。");
        return method switch
        {
            Stop => (Stopped, ClosureAgreed),
            Talk => (Talked, ClosureAgreed),
            Grandma => (GrandmaCalled, ClosureGrandmaStop),
            Contact => (ContactMade, ClosureAgreed),
            _ => throw new ArgumentException("未知处理路径 " + method)
        };
    }
}
