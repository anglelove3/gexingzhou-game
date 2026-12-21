using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace GeXingzhou.Domain;

public sealed record CombatTelemetryEquipment
{
    public string Weapon { get; init; } = "";
    public string Coat { get; init; } = "";
    public string Shoes { get; init; } = "";
}

public sealed record CombatTelemetryRecord
{
    private static readonly HashSet<string> Modes = new(StringComparer.Ordinal)
    {
        "story_spar", "street_duel", "street_pair", "evening_duel", "practice", "challenge", "wasteland_conflict"
    };
    private static readonly Regex VersionPattern = new("^[a-z0-9.-]{1,64}$");
    private static readonly Regex IdPattern = new("^[a-z0-9_-]{1,64}$");
    private static readonly Regex HashPattern = new("^[0-9a-f]{64}$");
    private static readonly Regex PlaythroughPattern = new("^[a-zA-Z0-9-]{1,64}$");
    private static readonly Regex AttemptPattern = new("^[0-9a-f]{32}$");

    public int SchemaVersion { get; init; } = 1;
    public string ContentVersion { get; init; } = "vs01-0.6";
    public string CombatVersion { get; init; } = "";
    public string BalanceVersion { get; init; } = "";
    public string ConfigHash { get; init; } = "";
    public string PlaythroughId { get; init; } = "";
    public long Sequence { get; init; }
    public string Mode { get; init; } = "";
    public string Difficulty { get; init; } = "";
    public string WaveId { get; init; } = "";
    public string[] OpponentIds { get; init; } = Array.Empty<string>();
    public int Level { get; init; }
    public CombatTelemetryEquipment Equipment { get; init; } = new();
    public string Result { get; init; } = "";
    public int PlayerHealthEnd { get; init; }
    public double ActiveSeconds { get; init; }
    public double TotalSeconds { get; init; }
    public CombatStatistics? Statistics { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? ChallengeAttemptId { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? WaveIndex { get; init; }

    public string? Validate()
    {
        if (SchemaVersion != 1 || ContentVersion != "vs01-0.6") return "遥测版本字段异常。";
        if (string.IsNullOrEmpty(CombatVersion) || string.IsNullOrEmpty(BalanceVersion) ||
            !VersionPattern.IsMatch(CombatVersion) || !VersionPattern.IsMatch(BalanceVersion)) return "遥测版本号异常。";
        if (string.IsNullOrEmpty(ConfigHash) || !HashPattern.IsMatch(ConfigHash)) return "遥测配置哈希异常。";
        if (string.IsNullOrEmpty(PlaythroughId) || !PlaythroughPattern.IsMatch(PlaythroughId)) return "遥测游玩标识异常。";
        if (Sequence <= 0) return "遥测序号异常。";
        if (string.IsNullOrEmpty(Mode) || !Modes.Contains(Mode)) return "遥测模式异常。";
        if (Difficulty is not ("story" or "standard" or "challenge")) return "遥测难度异常。";
        if (string.IsNullOrEmpty(WaveId) || !IdPattern.IsMatch(WaveId)) return "遥测波次异常。";
        if (OpponentIds == null || OpponentIds.Length is < 1 or > 8 ||
            OpponentIds.Any(id => string.IsNullOrEmpty(id) || !IdPattern.IsMatch(id))) return "遥测对手异常。";
        if (Level is < 1 or > 10) return "遥测等级异常。";
        if (Equipment == null ||
            Equipment.Weapon is not ("wraps" or "gloves" or "stick") ||
            Equipment.Coat is not ("jacket" or "canvas" or "padded") ||
            Equipment.Shoes is not ("trainers" or "light" or "steady")) return "遥测装备异常。";
        if (Result is not ("won" or "lost" or "abandoned")) return "遥测结果异常。";
        if (PlayerHealthEnd < 0 || PlayerHealthEnd > 10000) return "遥测生命异常。";
        if (!double.IsFinite(ActiveSeconds) || !double.IsFinite(TotalSeconds) || ActiveSeconds < 0 || TotalSeconds < 0 ||
            ActiveSeconds > TotalSeconds + 1e-9) return "遥测时长异常。";
        if (Statistics == null || !Statistics.IsValid()) return "遥测统计异常。";
        if (Mode == "challenge")
        {
            if (string.IsNullOrEmpty(ChallengeAttemptId) || !AttemptPattern.IsMatch(ChallengeAttemptId) ||
                WaveIndex is < 0 or > 99) return "遥测挑战字段异常。";
        }
        else if (ChallengeAttemptId != null || WaveIndex != null) return "遥测挑战字段异常。";
        return null;
    }
}

public sealed class LocalCombatTelemetry
{
    public bool Enabled { get; set; }
    public int SkippedLines { get; private set; }
    private readonly string directory, path, counterPath;
    private long sequence;
    private readonly HashSet<string> seen = new();
    private static readonly JsonSerializerOptions Options = new() { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower };

    public LocalCombatTelemetry(string directory, bool enabled = false)
    {
        this.directory = Path.GetFullPath(directory);
        path = Path.Combine(this.directory, "combat.jsonl");
        counterPath = Path.Combine(this.directory, "counter.txt");
        Enabled = enabled;
        try
        {
            if (File.Exists(counterPath) && long.TryParse(File.ReadAllText(counterPath), out var count) && count > 0) sequence = count;
            foreach (var value in ReadValid()) { sequence = Math.Max(sequence, value.Sequence); seen.Add(Key(value)); }
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    private static string Key(CombatTelemetryRecord e) => e.PlaythroughId + ":" + e.Sequence;

    private IEnumerable<CombatTelemetryRecord> ReadValid()
    {
        SkippedLines = 0;
        if (!File.Exists(path)) yield break;
        var unique = new HashSet<string>();
        long last = 0;
        foreach (var line in File.ReadLines(path))
        {
            CombatTelemetryRecord? value = null;
            try { value = JsonSerializer.Deserialize<CombatTelemetryRecord>(line, Options); }
            catch (JsonException) { }
            if (value == null || value.Validate() != null || value.Sequence <= last || !unique.Add(Key(value)))
            {
                SkippedLines++;
                continue;
            }
            last = value.Sequence;
            yield return value;
        }
    }

    public RecordResult TryAppend(CombatTelemetryRecord value)
    {
        if (!Enabled) return new(true, "记录已关闭。");
        if (value == null) return new(false, "不允许的遥测字段。");
        try
        {
            var next = value with { Sequence = checked(sequence + 1) };
            if (next.Validate() != null) return new(false, "不允许的遥测字段。");
            if (seen.Contains(Key(next))) return new(true, "重复遥测已忽略。");
            Directory.CreateDirectory(directory);
            File.AppendAllText(path, JsonSerializer.Serialize(next, Options) + Environment.NewLine);
            sequence = next.Sequence;
            seen.Add(Key(next));
            File.WriteAllText(counterPath, sequence.ToString(CultureInfo.InvariantCulture));
            return new(true, "已记录。");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or OverflowException)
        {
            return new(false, "遥测未写入，不影响战斗：" + ex.GetType().Name);
        }
    }

    public RecordResult Clear()
    {
        try
        {
            if (File.Exists(path))
            {
                File.WriteAllText(counterPath, sequence.ToString(CultureInfo.InvariantCulture));
                File.WriteAllText(path, "");
            }
            seen.Clear();
            SkippedLines = 0;
            return new(true, "战斗遥测已清空，存档未改变。");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new(false, ex.GetType().Name);
        }
    }

    public RecordResult Export(string destination)
    {
        try
        {
            if (Path.GetFullPath(destination) == path) return new(false, "不能覆盖原战斗遥测。");
            var values = ReadValid().ToArray();
            if (values.Length == 0) return new(false, "暂无战斗记录可导出。");
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(destination))!);
            File.WriteAllLines(destination, values.Select(v => JsonSerializer.Serialize(v, Options)));
            return new(true, "已导出允许的字段。");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return new(false, ex.GetType().Name);
        }
    }
}
