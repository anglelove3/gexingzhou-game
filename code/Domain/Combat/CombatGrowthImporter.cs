using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace GeXingzhou.Domain;

public enum GrowthImportOutcome { Skipped, Imported, None, Invalid, Retry }

public sealed record GrowthImportResult(GrowthImportOutcome Outcome, CombatProgress? Growth, bool MarkerCreated, string SourceSha256, string Message);

public static class CombatGrowthImporter
{
    private const string MarkerName = "growth-import.json";
    public const string ImportedNotice = "旧独立练习的成长已导入当前存档。";
    public const string InvalidNotice = "旧独立练习档读不出来，原档保留；成长从初始开始。";

    private sealed record Marker(
        [property: JsonPropertyName("schema_version")] int SchemaVersion,
        [property: JsonPropertyName("source")] string Source,
        [property: JsonPropertyName("source_sha256")] string SourceSha256,
        [property: JsonPropertyName("content_version")] string ContentVersion,
        [property: JsonPropertyName("result")] string Result,
        [property: JsonPropertyName("completed_count")] int CompletedCount,
        [property: JsonPropertyName("experience")] int Experience);

    private enum LegacyReadStatus { Missing, Valid, Invalid, IoError }
    private sealed record LegacyRead(LegacyReadStatus Status, CombatProgress? Progress, string Sha256);

    public static CombatProgress? Import(CombatProgress legacyProgress, CombatCatalog legacyCatalog, CombatCatalog newCatalog)
    {
        if (legacyProgress == null || legacyCatalog == null || newCatalog == null) return null;
        if (legacyCatalog.Version != "combat-0.1" || newCatalog.Version != "combat-0.2") return null;
        if (legacyProgress.Validate(legacyCatalog) != null) return null;
        var next = CombatProgress.New(newCatalog);
        foreach (var waveId in legacyProgress.Completed)
        {
            if (!next.CanEnter(waveId, newCatalog)) return null;
            next = next.Reward(waveId, newCatalog);
        }
        var equipment = new Dictionary<string, string>(next.Equipment, StringComparer.Ordinal);
        foreach (var slot in new[] { "weapon", "coat", "shoes" })
        {
            if (!legacyProgress.Equipment.TryGetValue(slot, out var itemId)) continue;
            if (!next.Owned.Contains(itemId)) continue;
            if (newCatalog.Item(itemId).Slot != slot) continue;
            equipment[slot] = itemId;
        }
        next = next with
        {
            RunId = legacyProgress.RunId.Length > 0 && Guid.TryParse(legacyProgress.RunId, out _) ? legacyProgress.RunId : next.RunId,
            Equipment = equipment,
            LastWave = next.LastWave
        };
        return next.Validate(newCatalog) == null ? next : null;
    }

    public static GrowthImportResult RunOnce(string legacyDirectory, string saveDirectory, CombatCatalog legacyCatalog, CombatCatalog newCatalog, bool writeMarker = true)
    {
        if (string.IsNullOrWhiteSpace(legacyDirectory) || string.IsNullOrWhiteSpace(saveDirectory) || legacyCatalog == null || newCatalog == null)
            return new(GrowthImportOutcome.Retry, null, false, "", "成长导入暂不可用，稍后重试。");
        var markerPath = Path.Combine(saveDirectory, MarkerName);
        if (File.Exists(markerPath))
        {
            try
            {
                using var document = JsonDocument.Parse(File.ReadAllText(markerPath));
                return new(GrowthImportOutcome.Skipped, null, false, "", "旧独立练习成长已处理过。");
            }
            catch (IOException) { return new(GrowthImportOutcome.Retry, null, false, "", "成长导入标记暂不可读，稍后重试。"); }
            catch (UnauthorizedAccessException) { return new(GrowthImportOutcome.Retry, null, false, "", "成长导入标记暂不可读，稍后重试。"); }
            catch (JsonException) { return new(GrowthImportOutcome.Skipped, null, false, "", "旧独立练习成长已处理过。"); }
        }
        var main = ReadLegacy(Path.Combine(legacyDirectory, "save.json"), legacyCatalog);
        if (main.Status == LegacyReadStatus.IoError)
            return new(GrowthImportOutcome.Retry, null, false, "", "旧独立练习档暂时读不出来，本次先用初始成长，下次保存重试。");
        LegacyRead? backup = null;
        if (main.Status != LegacyReadStatus.Valid)
        {
            backup = ReadLegacy(Path.Combine(legacyDirectory, "save.bak.json"), legacyCatalog);
            if (backup.Status == LegacyReadStatus.IoError)
                return new(GrowthImportOutcome.Retry, null, false, "", "旧独立练习档暂时读不出来，本次先用初始成长，下次保存重试。");
        }
        LegacyRead selected = main.Status == LegacyReadStatus.Valid ? main
            : backup!.Status == LegacyReadStatus.Valid || main.Status == LegacyReadStatus.Missing ? backup
            : main;
        string result; CombatProgress? growth = null; string sha; int completed = 0, experience = 0; string message;
        if (selected.Status == LegacyReadStatus.Valid)
        {
            growth = Import(selected.Progress!, legacyCatalog, newCatalog);
            if (growth == null)
            {
                result = "invalid"; sha = selected.Sha256; growth = null;
                message = InvalidNotice;
            }
            else
            {
                result = "imported"; sha = selected.Sha256; completed = growth.Completed.Count; experience = growth.Experience;
                message = ImportedNotice;
            }
        }
        else if (selected.Status == LegacyReadStatus.Missing)
        {
            result = "none"; sha = ""; message = "未发现旧独立练习档。";
        }
        else
        {
            result = "invalid"; sha = selected.Sha256;
            message = InvalidNotice;
        }
        var outcome = result switch { "imported" => GrowthImportOutcome.Imported, "none" => GrowthImportOutcome.None, _ => GrowthImportOutcome.Invalid };
        if (!writeMarker)
            return new(outcome, growth, false, sha, message);
        if (!TryWriteMarker(markerPath, new Marker(1, "combat-v1", sha, "combat-0.1", result, completed, experience)))
            return new(GrowthImportOutcome.Retry, null, false, "", "成长导入标记写入失败，本次先用初始成长，下次保存重试。");
        return new(outcome, growth, true, sha, message);
    }

    public static bool WriteMarker(string saveDirectory, GrowthImportResult result)
    {
        if (string.IsNullOrWhiteSpace(saveDirectory) || result == null) return false;
        var resultName = result.Outcome switch
        {
            GrowthImportOutcome.Imported => "imported",
            GrowthImportOutcome.None => "none",
            GrowthImportOutcome.Invalid => "invalid",
            _ => null
        };
        if (resultName == null) return false;
        var completed = result.Outcome == GrowthImportOutcome.Imported ? result.Growth?.Completed.Count ?? 0 : 0;
        var experience = result.Outcome == GrowthImportOutcome.Imported ? result.Growth?.Experience ?? 0 : 0;
        return TryWriteMarker(Path.Combine(saveDirectory, MarkerName),
            new Marker(1, "combat-v1", result.SourceSha256 ?? "", "combat-0.1", resultName, completed, experience));
    }

    public static bool RemoveMarker(string saveDirectory)
    {
        try
        {
            var path = Path.Combine(saveDirectory, MarkerName);
            if (!File.Exists(path)) return false;
            File.Delete(path); return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
    }

    private static LegacyRead ReadLegacy(string path, CombatCatalog legacyCatalog)
    {
        if (!File.Exists(path)) return new(LegacyReadStatus.Missing, null, "");
        string sha, text;
        try
        {
            var bytes = File.ReadAllBytes(path);
            sha = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
            text = Encoding.UTF8.GetString(bytes);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return new(LegacyReadStatus.IoError, null, ""); }
        try
        {
            var progress = JsonSerializer.Deserialize<CombatProgress>(text);
            if (progress == null || progress.Validate(legacyCatalog) != null) return new(LegacyReadStatus.Invalid, null, sha);
            return new(LegacyReadStatus.Valid, progress, sha);
        }
        catch (Exception ex) when (ex is JsonException or NotSupportedException or ArgumentException) { return new(LegacyReadStatus.Invalid, null, sha); }
    }

    private static bool TryWriteMarker(string path, Marker marker)
    {
        var temporary = Path.Combine(Path.GetDirectoryName(path)!, "growth-import-" + Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(temporary, JsonSerializer.Serialize(marker), new UTF8Encoding(false));
            File.Move(temporary, path);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            try { if (File.Exists(temporary)) File.Delete(temporary); } catch (Exception cleanup) when (cleanup is IOException or UnauthorizedAccessException) { }
            return false;
        }
    }
}
