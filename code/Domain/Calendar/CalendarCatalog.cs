using System.Collections.ObjectModel;
using System.Text.Json;

namespace GeXingzhou.Domain;

public enum CalendarDayMode { Free, Budget, Sequence }

public sealed record CalendarAction(
    string Id,
    string Name,
    int Cost,
    int ChipCost,
    IReadOnlyList<string> Requires,
    string? Block,
    bool Required,
    bool FriendCover,
    string? Followup,
    string? FollowupFor,
    bool Repeatable);

public sealed record CalendarDay(
    int Day,
    CalendarDayMode Mode,
    IReadOnlyList<string> Blocks,
    int ActionBudget,
    int HintChips,
    IReadOnlyList<string> FollowupPriority,
    IReadOnlyList<CalendarAction> Actions);

public sealed class CalendarCatalog
{
    private readonly Dictionary<string, CalendarDay> _dayOfAction;

    public IReadOnlyList<CalendarDay> Days { get; }
    public IReadOnlyDictionary<string, CalendarAction> Actions { get; }

    private CalendarCatalog(IReadOnlyList<CalendarDay> days, IReadOnlyDictionary<string, CalendarAction> actions, Dictionary<string, CalendarDay> dayOfAction)
    {
        Days = days;
        Actions = actions;
        _dayOfAction = dayOfAction;
    }

    public CalendarDay? DayOf(string actionId) =>
        _dayOfAction.TryGetValue(actionId, out var day) ? day : null;

    public static CalendarCatalog Parse(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object) throw Invalid("Calendar root must be an object");
            if (!root.TryGetProperty("days", out var daysElement) || daysElement.ValueKind != JsonValueKind.Array)
                throw Invalid("Calendar requires a days array");
            if (daysElement.GetArrayLength() == 0) throw Invalid("Calendar requires at least one day");
            var days = new List<CalendarDay>();
            var actions = new Dictionary<string, CalendarAction>(StringComparer.Ordinal);
            var dayOfAction = new Dictionary<string, CalendarDay>(StringComparer.Ordinal);
            var expectedDay = 0;
            foreach (var item in daysElement.EnumerateArray())
            {
                expectedDay++;
                var day = ParseDay(item, expectedDay, actions);
                days.Add(day);
                foreach (var action in day.Actions) dayOfAction[action.Id] = day;
            }
            return new CalendarCatalog(days.AsReadOnly(), new ReadOnlyDictionary<string, CalendarAction>(actions), dayOfAction);
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or KeyNotFoundException or OverflowException or FormatException)
        {
            throw new ArgumentException("Invalid calendar data", ex);
        }
    }

    private static CalendarDay ParseDay(JsonElement item, int expectedDay, Dictionary<string, CalendarAction> knownActions)
    {
        if (item.ValueKind != JsonValueKind.Object) throw Invalid("Day must be an object");
        var dayNumber = ReadRequiredInt(item, "day");
        if (dayNumber != expectedDay) throw Invalid("Day numbers must be consecutive starting at 1");
        var mode = ReadRequiredString(item, "mode") switch
        {
            "free" => CalendarDayMode.Free,
            "budget" => CalendarDayMode.Budget,
            "sequence" => CalendarDayMode.Sequence,
            var other => throw Invalid($"Unknown mode: {other}")
        };
        var blocks = ReadStrings(item, "blocks", required: true);
        if (blocks.Count == 0) throw Invalid("Day requires at least one block");
        EnsureUnique(blocks, "blocks");
        var budget = ReadInt(item, "action_budget", 0);
        if (budget < 0) throw Invalid("action_budget must be non-negative");
        var chips = ReadInt(item, "hint_chips", 0);
        if (chips < 0) throw Invalid("hint_chips must be non-negative");
        var priority = ReadStrings(item, "followup_priority", required: false);
        EnsureUnique(priority, "followup_priority");
        if (!item.TryGetProperty("actions", out var actionsElement) || actionsElement.ValueKind != JsonValueKind.Array)
            throw Invalid("Day requires an actions array");
        var dayIds = new HashSet<string>(StringComparer.Ordinal);
        var actions = new List<CalendarAction>();
        foreach (var actionElement in actionsElement.EnumerateArray())
        {
            var action = ParseAction(actionElement, blocks, knownActions, dayIds);
            actions.Add(action);
        }
        foreach (var action in actions)
        {
            foreach (var requirement in action.Requires)
            {
                if (requirement == action.Id) throw Invalid("Action cannot require itself");
                if (!dayIds.Contains(requirement)) throw Invalid($"Unknown requirement: {requirement}");
            }
        }
        RejectCycles(actions);
        switch (mode)
        {
            case CalendarDayMode.Free:
                ValidateFreeDay(actions, budget, chips, priority);
                break;
            case CalendarDayMode.Budget:
                ValidateBudgetDay(actions, blocks, budget, chips, priority);
                break;
            case CalendarDayMode.Sequence:
                ValidateSequenceDay(actions, blocks, budget, priority);
                break;
        }
        foreach (var action in actions) knownActions.Add(action.Id, action);
        return new CalendarDay(dayNumber, mode, blocks.AsReadOnly(), budget, chips, priority.AsReadOnly(), actions.AsReadOnly());
    }

    private static CalendarAction ParseAction(JsonElement item, IReadOnlyList<string> blocks, Dictionary<string, CalendarAction> knownActions, HashSet<string> dayIds)
    {
        if (item.ValueKind != JsonValueKind.Object) throw Invalid("Action must be an object");
        var id = ReadRequiredString(item, "id");
        if (knownActions.ContainsKey(id) || !dayIds.Add(id)) throw Invalid($"Duplicate action id: {id}");
        var name = ReadRequiredString(item, "name");
        var cost = ReadInt(item, "cost", 0);
        if (cost < 0) throw Invalid("Action cost must be non-negative");
        var chipCost = ReadInt(item, "chip_cost", 0);
        if (chipCost < 0) throw Invalid("Action chip_cost must be non-negative");
        var requires = ReadStrings(item, "requires", required: false);
        EnsureUnique(requires, "requires");
        if (requires.Contains(id)) throw Invalid("Action cannot require itself");
        var block = ReadOptionalString(item, "block");
        if (block != null && !blocks.Contains(block)) throw Invalid($"Unknown action block: {block}");
        var required = ReadBool(item, "required");
        var friendCover = ReadBool(item, "friend_cover");
        var followup = ReadOptionalString(item, "followup");
        var followupFor = ReadOptionalString(item, "followup_for");
        if (followup != null && followupFor != null) throw Invalid("Action cannot define both followup and followup_for");
        var repeatable = ReadBool(item, "repeatable");
        return new CalendarAction(id, name, cost, chipCost, requires.AsReadOnly(), block, required, friendCover, followup, followupFor, repeatable);
    }

    private static void RejectCycles(IReadOnlyList<CalendarAction> actions)
    {
        var byId = actions.ToDictionary(a => a.Id, StringComparer.Ordinal);
        var color = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var action in actions) Visit(action.Id);
        void Visit(string id)
        {
            if (color.TryGetValue(id, out var state))
            {
                if (state == 1) throw Invalid("requires contains a cycle");
                return;
            }
            color[id] = 1;
            foreach (var dependency in byId[id].Requires) Visit(dependency);
            color[id] = 2;
        }
    }

    private static void ValidateFreeDay(IReadOnlyList<CalendarAction> actions, int budget, int chips, IReadOnlyList<string> priority)
    {
        if (budget != 0 || chips != 0 || priority.Count != 0)
            throw Invalid("Free day cannot define budget, hint chips or followup priority");
        foreach (var action in actions)
        {
            if (action.Cost != 0 || action.ChipCost != 0 || action.Block != null || action.Required || action.FriendCover ||
                action.Followup != null || action.FollowupFor != null || action.Repeatable)
                throw Invalid("Free day actions cannot use costs, blocks or followup flags");
        }
    }

    private static void ValidateBudgetDay(IReadOnlyList<CalendarAction> actions, IReadOnlyList<string> blocks, int budget, int chips, IReadOnlyList<string> priority)
    {
        if (budget <= 0) throw Invalid("Budget day requires a positive action budget");
        if (blocks.Count < 2) throw Invalid("Budget day requires at least two blocks");
        if (chips != 0) throw Invalid("Budget day cannot define hint chips");
        var lastBlock = blocks[^1];
        var covers = actions.Where(a => a.FriendCover).Select(a => a.Id).ToList();
        if (priority.Count != covers.Count || !covers.All(priority.Contains))
            throw Invalid("followup_priority must list every friend_cover action once");
        var byId = actions.ToDictionary(a => a.Id, StringComparer.Ordinal);
        foreach (var action in actions)
        {
            if (action.ChipCost != 0 || action.Repeatable)
                throw Invalid("Budget day actions cannot use hint chips or repeat");
            if (action.Block != null && action.Block != lastBlock)
                throw Invalid("Budget day actions may only target the final block");
            if (action.Block == null)
            {
                if (action.Cost <= 0) throw Invalid("Budget day depth actions require a positive cost");
                if (action.Required) throw Invalid("Only final-block actions can be required");
            }
            else if (action.Cost != 0)
            {
                throw Invalid("Budget day final-block actions must be free");
            }
            if (action.FriendCover)
            {
                if (action.Block != null) throw Invalid("Friend cover only applies to depth actions");
                if (action.Followup == null || !byId.TryGetValue(action.Followup, out var followup) ||
                    followup.Block != lastBlock || followup.Cost != 0 || followup.Required || followup.FollowupFor != action.Id)
                    throw Invalid("Friend cover requires a free, non-required final-block followup pointing back");
            }
            else if (action.Followup != null)
            {
                throw Invalid("Only friend-cover actions can define followup");
            }
            if (action.FollowupFor != null)
            {
                if (!byId.TryGetValue(action.FollowupFor, out var cover) || !cover.FriendCover || cover.Followup != action.Id)
                    throw Invalid("followup_for must point to a friend-cover action");
                if (action.Block != lastBlock || action.Cost != 0)
                    throw Invalid("Followup actions must be final-block and free");
            }
        }
    }

    private static void ValidateSequenceDay(IReadOnlyList<CalendarAction> actions, IReadOnlyList<string> blocks, int budget, IReadOnlyList<string> priority)
    {
        if (budget != 0) throw Invalid("Sequence day cannot define an action budget");
        if (priority.Count != 0) throw Invalid("Sequence day cannot define followup priority");
        var requiredPerBlock = blocks.ToDictionary(b => b, _ => 0, StringComparer.Ordinal);
        foreach (var action in actions)
        {
            if (action.Cost != 0) throw Invalid("Sequence day actions are free");
            if (action.Block == null || !requiredPerBlock.ContainsKey(action.Block))
                throw Invalid("Sequence day actions require a valid block");
            if (action.FriendCover || action.Followup != null || action.FollowupFor != null)
                throw Invalid("Sequence day cannot use followup flags");
            if (action.Repeatable && action.ChipCost <= 0)
                throw Invalid("Repeatable sequence actions require a chip cost");
            if (action.ChipCost > 0 && !action.Repeatable)
                throw Invalid("Chip-cost sequence actions must be repeatable");
            if (action.Required) requiredPerBlock[action.Block]++;
        }
        foreach (var pair in requiredPerBlock)
            if (pair.Value != 1) throw Invalid("Each sequence block requires exactly one required action");
    }

    private static void EnsureUnique(IReadOnlyList<string> values, string name)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var value in values)
            if (!seen.Add(value)) throw Invalid($"{name} contains duplicates");
    }

    private static string ReadRequiredString(JsonElement item, string name)
    {
        if (!item.TryGetProperty(name, out var element) || element.ValueKind != JsonValueKind.String)
            throw Invalid($"{name} must be a string");
        var value = element.GetString();
        if (string.IsNullOrWhiteSpace(value)) throw Invalid($"{name} must not be empty");
        return value!;
    }

    private static string? ReadOptionalString(JsonElement item, string name)
    {
        if (!item.TryGetProperty(name, out var element) || element.ValueKind == JsonValueKind.Null) return null;
        if (element.ValueKind != JsonValueKind.String) throw Invalid($"{name} must be a string");
        var value = element.GetString();
        if (string.IsNullOrWhiteSpace(value)) throw Invalid($"{name} must not be empty");
        return value;
    }

    private static int ReadRequiredInt(JsonElement item, string name)
    {
        if (!item.TryGetProperty(name, out var element) || element.ValueKind != JsonValueKind.Number || !element.TryGetInt32(out var value))
            throw Invalid($"{name} must be an integer");
        return value;
    }

    private static int ReadInt(JsonElement item, string name, int fallback)
    {
        if (!item.TryGetProperty(name, out var element)) return fallback;
        if (element.ValueKind != JsonValueKind.Number || !element.TryGetInt32(out var value))
            throw Invalid($"{name} must be an integer");
        return value;
    }

    private static bool ReadBool(JsonElement item, string name)
    {
        if (!item.TryGetProperty(name, out var element)) return false;
        return element.ValueKind switch
        {
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            _ => throw Invalid($"{name} must be a boolean")
        };
    }

    private static List<string> ReadStrings(JsonElement item, string name, bool required)
    {
        if (!item.TryGetProperty(name, out var element))
        {
            if (required) throw Invalid($"{name} is required");
            return new List<string>();
        }
        if (element.ValueKind != JsonValueKind.Array) throw Invalid($"{name} must be an array");
        var result = new List<string>();
        foreach (var value in element.EnumerateArray())
        {
            if (value.ValueKind != JsonValueKind.String) throw Invalid($"{name} must contain strings");
            var text = value.GetString();
            if (string.IsNullOrWhiteSpace(text)) throw Invalid($"{name} must not contain empty strings");
            result.Add(text!);
        }
        return result;
    }

    private static ArgumentException Invalid(string message) => new(message);
}
