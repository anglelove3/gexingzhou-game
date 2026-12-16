using System.Text.Json;

namespace GeXingzhou.Domain;

public sealed record PhoneEntry(string Id, string Title, string Meta, string Body, string Discovery);
public sealed record PhoneApp(string Id, string Title, string Tagline, IReadOnlyList<PhoneEntry> Entries);

public sealed class PhoneCatalog
{
    public IReadOnlyList<PhoneApp> Apps { get; }

    private PhoneCatalog(IReadOnlyList<PhoneApp> apps)
    {
        Apps = apps;
    }

    public PhoneEntry? FindEntry(string entryId)
    {
        foreach (var app in Apps)
            foreach (var entry in app.Entries)
                if (entry.Id == entryId) return entry;
        return null;
    }

    public PhoneApp? FindApp(string appId)
    {
        foreach (var app in Apps)
            if (app.Id == appId) return app;
        return null;
    }

    public static PhoneCatalog Parse(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object) throw Invalid("Phone root must be an object");
            if (!root.TryGetProperty("apps", out var appsElement) || appsElement.ValueKind != JsonValueKind.Array)
                throw Invalid("Phone requires an apps array");
            if (appsElement.GetArrayLength() == 0) throw Invalid("Phone requires at least one app");
            var apps = new List<PhoneApp>();
            var appIds = new HashSet<string>(StringComparer.Ordinal);
            var entryIds = new HashSet<string>(StringComparer.Ordinal);
            var discoveries = new HashSet<string>(StringComparer.Ordinal);
            foreach (var item in appsElement.EnumerateArray())
                apps.Add(ParseApp(item, appIds, entryIds, discoveries));
            return new PhoneCatalog(apps.AsReadOnly());
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or KeyNotFoundException or OverflowException or FormatException)
        {
            throw new ArgumentException("Invalid phone data", ex);
        }
    }

    private static PhoneApp ParseApp(JsonElement item, HashSet<string> appIds, HashSet<string> entryIds, HashSet<string> discoveries)
    {
        if (item.ValueKind != JsonValueKind.Object) throw Invalid("App must be an object");
        var id = ReadRequiredString(item, "id");
        if (!appIds.Add(id)) throw Invalid($"Duplicate app id: {id}");
        var title = ReadRequiredString(item, "title");
        var tagline = ReadRequiredString(item, "tagline");
        if (!item.TryGetProperty("entries", out var entriesElement) || entriesElement.ValueKind != JsonValueKind.Array)
            throw Invalid("App requires an entries array");
        if (entriesElement.GetArrayLength() == 0) throw Invalid("App requires at least one entry");
        var entries = new List<PhoneEntry>();
        foreach (var entryElement in entriesElement.EnumerateArray())
            entries.Add(ParseEntry(entryElement, entryIds, discoveries));
        return new PhoneApp(id, title, tagline, entries.AsReadOnly());
    }

    private static PhoneEntry ParseEntry(JsonElement item, HashSet<string> entryIds, HashSet<string> discoveries)
    {
        if (item.ValueKind != JsonValueKind.Object) throw Invalid("Entry must be an object");
        var id = ReadRequiredString(item, "id");
        if (!entryIds.Add(id)) throw Invalid($"Duplicate entry id: {id}");
        var title = ReadRequiredString(item, "title");
        var meta = ReadRequiredString(item, "meta");
        var body = ReadRequiredString(item, "body");
        var discovery = ReadRequiredString(item, "discovery");
        if (!DiscoveryPolicy.IsPhoneKnown(discovery)) throw Invalid($"Unknown phone discovery: {discovery}");
        if (!discoveries.Add(discovery)) throw Invalid($"Duplicate discovery: {discovery}");
        return new PhoneEntry(id, title, meta, body, discovery);
    }

    private static string ReadRequiredString(JsonElement item, string name)
    {
        if (!item.TryGetProperty(name, out var element) || element.ValueKind != JsonValueKind.String)
            throw Invalid($"{name} must be a string");
        var value = element.GetString();
        if (string.IsNullOrWhiteSpace(value)) throw Invalid($"{name} must not be empty");
        return value!;
    }

    private static ArgumentException Invalid(string message) => new(message);
}
