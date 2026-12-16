namespace GeXingzhou.Domain;

public static class CalendarReducer
{
    public static CalendarState StartNew(CalendarCatalog catalog)
    {
        var first = catalog.Days[0];
        return new CalendarState
        {
            Day = first.Day,
            ActionBudgetRemaining = first.Mode == CalendarDayMode.Budget ? first.ActionBudget : 0,
            HintChipsRemaining = first.Mode == CalendarDayMode.Sequence ? first.HintChips : 0
        };
    }

    public static CalendarPreview Preview(CalendarState state, CalendarCatalog catalog, string actionId)
    {
        var day = catalog.Days[state.Day - 1];
        var current = CurrentBlock(day, state);
        var error = Evaluate(state, catalog, day, actionId, out var action);
        if (error != null || action == null)
            return new CalendarPreview(false, error ?? "unknown_action", action?.Cost ?? 0, action?.ChipCost ?? 0, current, current);
        var after = current;
        if (day.Mode == CalendarDayMode.Budget && action.Block == null) after = day.Blocks[state.BlockIndex + 1];
        else if (day.Mode == CalendarDayMode.Sequence && action.Required) after = state.BlockIndex + 1 < day.Blocks.Count ? day.Blocks[state.BlockIndex + 1] : "";
        return new CalendarPreview(true, null, action.Cost, action.ChipCost, current, after);
    }

    public static CalendarTransition Complete(CalendarState state, CalendarCatalog catalog, string actionId)
    {
        var day = catalog.Days[state.Day - 1];
        var error = Evaluate(state, catalog, day, actionId, out var action);
        if (error != null || action == null) return new CalendarTransition(false, state, error ?? "unknown_action");
        var completed = new HashSet<string>(state.Completed, StringComparer.Ordinal);
        var covered = new HashSet<string>(state.CoveredByFriend, StringComparer.Ordinal);
        var resolved = new HashSet<string>(state.FollowupResolved, StringComparer.Ordinal);
        var next = state with { Completed = completed, CoveredByFriend = covered, FollowupResolved = resolved };
        switch (day.Mode)
        {
            case CalendarDayMode.Free:
                completed.Add(action.Id);
                break;
            case CalendarDayMode.Budget:
                completed.Add(action.Id);
                if (action.Block == null)
                {
                    next = next with { ActionBudgetRemaining = state.ActionBudgetRemaining - action.Cost, BlockIndex = state.BlockIndex + 1 };
                }
                else if (action.FollowupFor != null)
                {
                    resolved.Add(action.FollowupFor);
                    next = next with { ActiveFollowup = null };
                }
                break;
            default:
                if (!action.Repeatable) completed.Add(action.Id);
                if (action.ChipCost > 0) next = next with { HintChipsRemaining = state.HintChipsRemaining - action.ChipCost };
                if (action.Required) next = next with { BlockIndex = state.BlockIndex + 1 };
                break;
        }
        return new CalendarTransition(true, next);
    }

    public static CalendarHotelPreview PreviewEnterHotel(CalendarState state, CalendarCatalog catalog)
    {
        var day = catalog.Days[state.Day - 1];
        var error = EvaluateHotel(state, day);
        if (error != null) return new CalendarHotelPreview(false, error, state.ActionBudgetRemaining, Array.Empty<string>(), null);
        var (willCover, followup) = HotelPlan(state, day);
        return new CalendarHotelPreview(true, null, state.ActionBudgetRemaining, willCover, followup);
    }

    public static CalendarTransition EnterHotel(CalendarState state, CalendarCatalog catalog)
    {
        var day = catalog.Days[state.Day - 1];
        var error = EvaluateHotel(state, day);
        if (error != null) return new CalendarTransition(false, state, error);
        var (willCover, followup) = HotelPlan(state, day);
        var covered = new HashSet<string>(state.CoveredByFriend, StringComparer.Ordinal);
        foreach (var id in willCover) covered.Add(id);
        var next = state with
        {
            AtHotel = true,
            BlockIndex = day.Blocks.Count - 1,
            CoveredByFriend = covered,
            ActiveFollowup = followup
        };
        return new CalendarTransition(true, next);
    }

    public static CalendarTransition AdvanceDay(CalendarState state, CalendarCatalog catalog)
    {
        if (state.Finished) return new CalendarTransition(false, state, "finished");
        var day = catalog.Days[state.Day - 1];
        if (day.Mode == CalendarDayMode.Budget)
        {
            if (!state.AtHotel) return new CalendarTransition(false, state, "not_at_hotel");
            if (day.Actions.Any(a => a.Required && !state.Completed.Contains(a.Id))) return new CalendarTransition(false, state, "day_not_ready");
        }
        else if (day.Mode == CalendarDayMode.Sequence && state.BlockIndex < day.Blocks.Count)
        {
            return new CalendarTransition(false, state, "day_not_ready");
        }
        if (state.Day == catalog.Days[^1].Day) return new CalendarTransition(true, state with { Finished = true });
        var nextDay = catalog.Days[state.Day];
        var next = state with
        {
            Day = nextDay.Day,
            BlockIndex = 0,
            ActionBudgetRemaining = nextDay.Mode == CalendarDayMode.Budget ? nextDay.ActionBudget : 0,
            HintChipsRemaining = nextDay.Mode == CalendarDayMode.Sequence ? nextDay.HintChips : 0,
            AtHotel = false,
            ActiveFollowup = null,
            Finished = false
        };
        return new CalendarTransition(true, next);
    }

    private static string? Evaluate(CalendarState state, CalendarCatalog catalog, CalendarDay day, string actionId, out CalendarAction? action)
    {
        action = null;
        if (state.Finished) return "finished";
        if (!catalog.Actions.TryGetValue(actionId, out var found)) return "unknown_action";
        action = found;
        if (catalog.DayOf(actionId)?.Day != state.Day) return "wrong_day";
        if (!action.Repeatable && state.Completed.Contains(actionId)) return "duplicate";
        if (action.Requires.Any(id => !state.Completed.Contains(id))) return "requires_missing";
        switch (day.Mode)
        {
            case CalendarDayMode.Free:
                return null;
            case CalendarDayMode.Budget:
                if (action.Block == null)
                {
                    if (state.ActionBudgetRemaining < action.Cost) return "no_budget";
                    if (state.AtHotel) return "at_hotel";
                    if (state.BlockIndex >= day.Blocks.Count - 1) return "wrong_block";
                    return null;
                }
                if (!state.AtHotel) return "not_at_hotel";
                if (action.FollowupFor != null && state.ActiveFollowup != action.Id) return "no_followup";
                return null;
            default:
                if (state.BlockIndex >= day.Blocks.Count || action.Block != day.Blocks[state.BlockIndex]) return "wrong_block";
                if (action.ChipCost > 0 && state.HintChipsRemaining < action.ChipCost) return "no_chips";
                return null;
        }
    }

    private static string? EvaluateHotel(CalendarState state, CalendarDay day)
    {
        if (state.Finished) return "finished";
        if (day.Mode != CalendarDayMode.Budget) return "wrong_day";
        if (state.AtHotel) return "already_at_hotel";
        return null;
    }

    private static (List<string> WillCover, string? Followup) HotelPlan(CalendarState state, CalendarDay day)
    {
        var willCover = day.Actions.Where(a => a.FriendCover && !state.Completed.Contains(a.Id)).Select(a => a.Id).ToList();
        var covers = day.Actions.Where(a => a.FriendCover).ToDictionary(a => a.Id, StringComparer.Ordinal);
        string? followup = null;
        foreach (var errandId in day.FollowupPriority)
        {
            if (state.Completed.Contains(errandId)) continue;
            followup = covers[errandId].Followup;
            break;
        }
        return (willCover, followup);
    }

    private static string CurrentBlock(CalendarDay day, CalendarState state) =>
        state.BlockIndex >= 0 && state.BlockIndex < day.Blocks.Count ? day.Blocks[state.BlockIndex] : "";
}
