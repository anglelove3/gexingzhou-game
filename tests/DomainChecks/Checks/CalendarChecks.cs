using GeXingzhou.Domain;

namespace GeXingzhou.DomainChecks;

public static class CalendarChecks
{
    private static CalendarCatalog Project() => CalendarCatalog.Parse(File.ReadAllText("content/calendar/calendar.json"));
    private static string Day(string body) => "{\"days\":[" + body + "]}";
    private static string Budget(string actions, string dayFields = "\"action_budget\":3,") =>
        "{\"days\":[{\"day\":1,\"mode\":\"budget\",\"blocks\":[\"morning\",\"night\"]," + dayFields + "\"actions\":[" + actions + "]}]}";
    private static string Sequence(string actions, string dayFields = "") =>
        "{\"days\":[{\"day\":1,\"mode\":\"sequence\",\"blocks\":[\"morning\",\"pickup\"]," + dayFields + "\"actions\":[" + actions + "]}]}";
    private static CalendarState Ok(CalendarTransition t)
    {
        Check.True(t.Applied, "Expected applied: " + (t.ErrorCode ?? ""));
        return t.Next;
    }
    private static void Rejected(CalendarTransition t, string code)
    {
        Check.True(!t.Applied, "Expected rejected: " + code);
        Check.Equal(code, t.ErrorCode ?? "");
    }
    private static CalendarState Day2Start(CalendarCatalog c) => Ok(CalendarReducer.AdvanceDay(CalendarReducer.StartNew(c), c));
    private static CalendarState Day3Start(CalendarCatalog c)
    {
        var s = Day2Start(c);
        s = Ok(CalendarReducer.Complete(s, c, "errand.suit"));
        s = Ok(CalendarReducer.Complete(s, c, "errand.candy"));
        s = Ok(CalendarReducer.Complete(s, c, "errand.audio"));
        s = Ok(CalendarReducer.EnterHotel(s, c));
        s = Ok(CalendarReducer.Complete(s, c, "night.rehearsal"));
        return Ok(CalendarReducer.AdvanceDay(s, c));
    }

    public static void Register(List<(string, string, Action)> tests)
    {
        tests.Add(("Calendar", "LoadsProjectCalendar", () =>
        {
            var c = Project();
            Check.Equal(3, c.Days.Count);
            Check.Equal(1, c.Days[0].Day);
            Check.Equal(CalendarDayMode.Free, c.Days[0].Mode);
            Check.Equal(1, c.Days[0].Blocks.Count);
            Check.Equal("arrival", c.Days[0].Blocks[0]);
            Check.Equal(0, c.Days[0].Actions.Count);
            Check.Equal(2, c.Days[1].Day);
            Check.Equal(CalendarDayMode.Budget, c.Days[1].Mode);
            Check.Equal(4, c.Days[1].Blocks.Count);
            Check.Equal("morning", c.Days[1].Blocks[0]);
            Check.Equal("night", c.Days[1].Blocks[3]);
            Check.Equal(3, c.Days[1].ActionBudget);
            Check.Equal(0, c.Days[1].HintChips);
            Check.Equal(10, c.Days[1].Actions.Count);
            Check.Equal(3, c.Days[1].FollowupPriority.Count);
            Check.Equal("errand.audio", c.Days[1].FollowupPriority[0]);
            Check.Equal("errand.suit", c.Days[1].FollowupPriority[1]);
            Check.Equal("errand.candy", c.Days[1].FollowupPriority[2]);
            Check.Equal(3, c.Days[2].Day);
            Check.Equal(CalendarDayMode.Sequence, c.Days[2].Mode);
            Check.Equal(3, c.Days[2].Blocks.Count);
            Check.Equal(3, c.Days[2].HintChips);
            Check.Equal(4, c.Days[2].Actions.Count);
            Check.True(c.Actions.Count == 14, "Expected 14 actions");
            Check.Equal(2, c.DayOf("errand.suit")!.Day);
            Check.Equal(3, c.DayOf("day3.pickup.hint")!.Day);
            Check.True(c.DayOf("missing") == null, "Unknown action has no day");
            Check.True(c.Actions["errand.candy"].FriendCover, "Candy can be covered by a friend");
            Check.Equal("followup.candy", c.Actions["errand.candy"].Followup ?? "");
            Check.True(c.Actions["night.rehearsal"].Required, "Rehearsal is required");
            Check.Equal("family.deliver_meal", c.Actions["family.stay_conflict"].Requires[0]);
            Check.Equal("pickup", c.Actions["day3.pickup.shoes"].Block ?? "");
            Check.True(c.Actions["day3.pickup.hint"].Repeatable && c.Actions["day3.pickup.hint"].ChipCost == 1, "Hint costs one chip and repeats");
        }));
        tests.Add(("Calendar", "RejectsMalformedSyntax", () =>
        {
            foreach (var json in new[] {
                "{}", "[]", "{\"days\":[]}", "{\"days\":{}}", "{\"days\":[1]}",
                "{\"days\":[{\"day\":1,\"mode\":\"free\",\"blocks\":[\"arrival\"]}]}",
                "{\"days\":[{\"day\":1,\"mode\":\"free\",\"blocks\":[\"arrival\"],\"actions\":{}}]}",
                "{\"days\":[{\"day\":1,\"mode\":\"free\",\"blocks\":[\"arrival\"],\"actions\":[1]}]}",
                "{\"days\":[{\"day\":1,\"mode\":\"free\",\"blocks\":[\"arrival\"],\"actions\":[{\"id\":\"a\"}]}]}",
                "{\"days\":[{\"day\":1,\"mode\":\"free\",\"blocks\":\"arrival\",\"actions\":[]}]}",
                "{\"days\":[{\"day\":1,\"mode\":\"free\",\"blocks\":[\"arrival\"],\"actions\":[{\"id\":\"a\",\"name\":\"A\",\"cost\":\"1\"}]}]}",
                "{\"days\":[{\"day\":1,\"mode\":\"free\",\"blocks\":[\"arrival\"],\"actions\":[{\"id\":\"a\",\"name\":\"A\",\"required\":1}]}]}",
                "{\"days\":[{\"day\":1,\"mode\":\"free\",\"blocks\":[\"arrival\"],\"actions\":[{\"id\":\"a\",\"name\":\"A\",\"requires\":\"a\"}]}]}",
                "not json"
            }) Check.Throws<ArgumentException>(() => CalendarCatalog.Parse(json));
        }));
        tests.Add(("Calendar", "RejectsInvalidDaysAndActions", () =>
        {
            foreach (var json in new[] {
                Day("{\"day\":2,\"mode\":\"free\",\"blocks\":[\"arrival\"],\"actions\":[]}"),
                Day("{\"day\":1,\"mode\":\"free\",\"blocks\":[\"arrival\"],\"actions\":[]},{\"day\":3,\"mode\":\"free\",\"blocks\":[\"arrival\"],\"actions\":[]}"),
                Day("{\"day\":1,\"mode\":\"free\",\"blocks\":[\"arrival\"],\"actions\":[]},{\"day\":1,\"mode\":\"free\",\"blocks\":[\"arrival\"],\"actions\":[]}"),
                Day("{\"day\":1,\"mode\":\"fast\",\"blocks\":[\"arrival\"],\"actions\":[]}"),
                Day("{\"day\":1,\"mode\":\"free\",\"blocks\":[],\"actions\":[]}"),
                Day("{\"day\":1,\"mode\":\"free\",\"blocks\":[\"arrival\",\"arrival\"],\"actions\":[]}"),
                Day("{\"day\":1,\"mode\":\"free\",\"blocks\":[\"arrival\"],\"actions\":[{\"name\":\"A\"}]}"),
                Day("{\"day\":1,\"mode\":\"free\",\"blocks\":[\"arrival\"],\"actions\":[{\"id\":\"a\",\"name\":\" \"}]}"),
                Day("{\"day\":1,\"mode\":\"free\",\"blocks\":[\"arrival\"],\"actions\":[{\"id\":\"a\",\"name\":\"A\"},{\"id\":\"a\",\"name\":\"B\"}]}"),
                Day("{\"day\":1,\"mode\":\"free\",\"blocks\":[\"arrival\"],\"actions\":[{\"id\":\"a\",\"name\":\"A\"}]},{\"day\":2,\"mode\":\"budget\",\"blocks\":[\"morning\",\"night\"],\"action_budget\":3,\"actions\":[{\"id\":\"a\",\"name\":\"A\",\"cost\":1}]}"),
                Day("{\"day\":1,\"mode\":\"free\",\"blocks\":[\"arrival\"],\"actions\":[{\"id\":\"a\",\"name\":\"A\",\"cost\":-1}]}"),
                Day("{\"day\":1,\"mode\":\"free\",\"blocks\":[\"arrival\"],\"actions\":[{\"id\":\"a\",\"name\":\"A\",\"chip_cost\":-1}]}"),
                Day("{\"day\":1,\"mode\":\"sequence\",\"blocks\":[\"morning\"],\"actions\":[{\"id\":\"a\",\"name\":\"A\",\"block\":\"evening\",\"required\":true}]}"),
                Day("{\"day\":1,\"mode\":\"budget\",\"blocks\":[\"morning\",\"night\"],\"action_budget\":3,\"actions\":[{\"id\":\"a\",\"name\":\"A\",\"cost\":1,\"requires\":[\"b\"]}]}"),
                Day("{\"day\":1,\"mode\":\"budget\",\"blocks\":[\"morning\",\"night\"],\"action_budget\":3,\"actions\":[{\"id\":\"a\",\"name\":\"A\",\"cost\":1,\"requires\":[\"a\"]}]}"),
                Day("{\"day\":1,\"mode\":\"budget\",\"blocks\":[\"morning\",\"night\"],\"action_budget\":3,\"actions\":[{\"id\":\"a\",\"name\":\"A\",\"cost\":1,\"requires\":[\"b\",\"b\"]},{\"id\":\"b\",\"name\":\"B\",\"cost\":1}]}"),
                Day("{\"day\":1,\"mode\":\"budget\",\"blocks\":[\"morning\",\"night\"],\"action_budget\":3,\"actions\":[{\"id\":\"a\",\"name\":\"A\",\"cost\":1,\"requires\":[\"b\"]},{\"id\":\"b\",\"name\":\"B\",\"cost\":1,\"requires\":[\"a\"]}]}"),
                Day("{\"day\":1,\"mode\":\"budget\",\"blocks\":[\"morning\",\"night\"],\"action_budget\":-1,\"actions\":[]}"),
                Day("{\"day\":1,\"mode\":\"sequence\",\"blocks\":[\"morning\"],\"hint_chips\":-1,\"actions\":[{\"id\":\"a\",\"name\":\"A\",\"block\":\"morning\",\"required\":true}]}")
            }) Check.Throws<ArgumentException>(() => CalendarCatalog.Parse(json));
        }));
        tests.Add(("Calendar", "RejectsInvalidFreeDay", () =>
        {
            foreach (var json in new[] {
                Day("{\"day\":1,\"mode\":\"free\",\"blocks\":[\"arrival\"],\"actions\":[{\"id\":\"a\",\"name\":\"A\",\"cost\":1}]}"),
                Day("{\"day\":1,\"mode\":\"free\",\"blocks\":[\"arrival\"],\"actions\":[{\"id\":\"a\",\"name\":\"A\",\"chip_cost\":1}]}"),
                Day("{\"day\":1,\"mode\":\"free\",\"blocks\":[\"arrival\"],\"actions\":[{\"id\":\"a\",\"name\":\"A\",\"block\":\"arrival\"}]}"),
                Day("{\"day\":1,\"mode\":\"free\",\"blocks\":[\"arrival\"],\"actions\":[{\"id\":\"a\",\"name\":\"A\",\"required\":true}]}"),
                Day("{\"day\":1,\"mode\":\"free\",\"blocks\":[\"arrival\"],\"actions\":[{\"id\":\"a\",\"name\":\"A\",\"friend_cover\":true}]}"),
                Day("{\"day\":1,\"mode\":\"free\",\"blocks\":[\"arrival\"],\"actions\":[{\"id\":\"a\",\"name\":\"A\",\"repeatable\":true}]}"),
                Day("{\"day\":1,\"mode\":\"free\",\"blocks\":[\"arrival\"],\"action_budget\":3,\"actions\":[]}"),
                Day("{\"day\":1,\"mode\":\"free\",\"blocks\":[\"arrival\"],\"hint_chips\":1,\"actions\":[]}"),
                Day("{\"day\":1,\"mode\":\"free\",\"blocks\":[\"arrival\"],\"followup_priority\":[\"a\"],\"actions\":[{\"id\":\"a\",\"name\":\"A\"}]}")
            }) Check.Throws<ArgumentException>(() => CalendarCatalog.Parse(json));
            var ok = CalendarCatalog.Parse(Day("{\"day\":1,\"mode\":\"free\",\"blocks\":[\"arrival\"],\"actions\":[{\"id\":\"a\",\"name\":\"A\"}]}"));
            Check.Equal(1, ok.Days[0].Actions.Count);
        }));
        tests.Add(("Calendar", "RejectsInvalidBudgetDay", () =>
        {
            var cover = "{\"id\":\"a\",\"name\":\"A\",\"cost\":1,\"friend_cover\":true,\"followup\":\"f\"},{\"id\":\"f\",\"name\":\"F\",\"cost\":0,\"block\":\"night\",\"followup_for\":\"a\"}";
            Check.Equal(1, CalendarCatalog.Parse(Budget(cover, "\"action_budget\":3,\"followup_priority\":[\"a\"],")).Days[0].FollowupPriority.Count);
            foreach (var json in new[] {
                Budget("", ""),
                "{\"days\":[{\"day\":1,\"mode\":\"budget\",\"blocks\":[\"night\"],\"action_budget\":3,\"actions\":[]}]}",
                Budget("", "\"action_budget\":3,\"hint_chips\":1,"),
                Budget("{\"id\":\"a\",\"name\":\"A\",\"cost\":0}"),
                Budget("{\"id\":\"a\",\"name\":\"A\",\"cost\":1,\"block\":\"night\"}"),
                "{\"days\":[{\"day\":1,\"mode\":\"budget\",\"blocks\":[\"morning\",\"evening\",\"night\"],\"action_budget\":3,\"actions\":[{\"id\":\"a\",\"name\":\"A\",\"cost\":1,\"block\":\"evening\"}]}]}",
                Budget("{\"id\":\"a\",\"name\":\"A\",\"cost\":1,\"required\":true}"),
                Budget("{\"id\":\"a\",\"name\":\"A\",\"cost\":1,\"repeatable\":true}"),
                Budget("{\"id\":\"a\",\"name\":\"A\",\"cost\":1,\"chip_cost\":1}"),
                Budget("{\"id\":\"a\",\"name\":\"A\",\"cost\":1,\"followup\":\"f\"}"),
                Budget("{\"id\":\"a\",\"name\":\"A\",\"cost\":1,\"friend_cover\":true,\"followup\":\"f\"}", "\"action_budget\":3,\"followup_priority\":[\"a\"],"),
                Budget("{\"id\":\"a\",\"name\":\"A\",\"cost\":1,\"friend_cover\":true,\"followup\":\"f\"},{\"id\":\"f\",\"name\":\"F\",\"cost\":0,\"block\":\"night\",\"followup_for\":\"a\",\"required\":true}", "\"action_budget\":3,\"followup_priority\":[\"a\"],"),
                Budget(cover, "\"action_budget\":3,\"followup_priority\":[\"a\",\"a\"],"),
                Budget(cover, "\"action_budget\":3,\"followup_priority\":[\"a\",\"x\"],"),
                Budget(cover, "\"action_budget\":3,")
            }) Check.Throws<ArgumentException>(() => CalendarCatalog.Parse(json));
        }));
        tests.Add(("Calendar", "RejectsInvalidSequenceDay", () =>
        {
            var ok = "{\"id\":\"m\",\"name\":\"M\",\"cost\":0,\"block\":\"morning\",\"required\":true},{\"id\":\"p\",\"name\":\"P\",\"cost\":0,\"block\":\"pickup\",\"required\":true},{\"id\":\"h\",\"name\":\"H\",\"cost\":0,\"block\":\"pickup\",\"chip_cost\":1,\"repeatable\":true}";
            Check.Equal(3, CalendarCatalog.Parse(Sequence(ok)).Days[0].Actions.Count);
            foreach (var json in new[] {
                Sequence("{\"id\":\"m\",\"name\":\"M\",\"cost\":0,\"required\":true},{\"id\":\"p\",\"name\":\"P\",\"cost\":0,\"block\":\"pickup\",\"required\":true}"),
                Sequence("{\"id\":\"m\",\"name\":\"M\",\"cost\":0,\"block\":\"evening\",\"required\":true},{\"id\":\"p\",\"name\":\"P\",\"cost\":0,\"block\":\"pickup\",\"required\":true}"),
                Sequence("{\"id\":\"m\",\"name\":\"M\",\"cost\":0,\"block\":\"morning\"},{\"id\":\"p\",\"name\":\"P\",\"cost\":0,\"block\":\"pickup\",\"required\":true}"),
                Sequence("{\"id\":\"m\",\"name\":\"M\",\"cost\":0,\"block\":\"morning\",\"required\":true},{\"id\":\"p\",\"name\":\"P\",\"cost\":0,\"block\":\"morning\",\"required\":true}"),
                Sequence("{\"id\":\"m\",\"name\":\"M\",\"cost\":1,\"block\":\"morning\",\"required\":true},{\"id\":\"p\",\"name\":\"P\",\"cost\":0,\"block\":\"pickup\",\"required\":true}"),
                Sequence("{\"id\":\"m\",\"name\":\"M\",\"cost\":0,\"block\":\"morning\",\"required\":true},{\"id\":\"p\",\"name\":\"P\",\"cost\":0,\"block\":\"pickup\",\"chip_cost\":0,\"repeatable\":true}"),
                Sequence("{\"id\":\"m\",\"name\":\"M\",\"cost\":0,\"block\":\"morning\",\"required\":true,\"friend_cover\":true},{\"id\":\"p\",\"name\":\"P\",\"cost\":0,\"block\":\"pickup\",\"required\":true}"),
                Sequence("{\"id\":\"m\",\"name\":\"M\",\"cost\":0,\"block\":\"morning\",\"required\":true},{\"id\":\"p\",\"name\":\"P\",\"cost\":0,\"block\":\"pickup\",\"required\":true}", "\"action_budget\":1,"),
                Sequence("{\"id\":\"m\",\"name\":\"M\",\"cost\":0,\"block\":\"morning\",\"required\":true},{\"id\":\"p\",\"name\":\"P\",\"cost\":0,\"block\":\"pickup\",\"required\":true}", "\"followup_priority\":[\"p\"],")
            }) Check.Throws<ArgumentException>(() => CalendarCatalog.Parse(json));
        }));
        tests.Add(("Calendar", "FreeDayHasNoBudget", () =>
        {
            var c = Project();
            var s = CalendarReducer.StartNew(c);
            Check.Equal(1, s.Day);
            Check.Equal(0, s.BlockIndex);
            Check.Equal(0, s.ActionBudgetRemaining);
            Check.Equal(0, s.HintChipsRemaining);
            Check.True(!s.AtHotel && s.ActiveFollowup == null && !s.Finished, "Fresh calendar defaults");
            var moved = Ok(CalendarReducer.AdvanceDay(s, c));
            Check.Equal(2, moved.Day);
            Check.Equal(0, moved.BlockIndex);
            Check.Equal(3, moved.ActionBudgetRemaining);
            Check.Equal(0, moved.HintChipsRemaining);
            var free = CalendarCatalog.Parse(Day("{\"day\":1,\"mode\":\"free\",\"blocks\":[\"arrival\"],\"actions\":[{\"id\":\"a\",\"name\":\"A\"},{\"id\":\"b\",\"name\":\"B\",\"requires\":[\"a\"]}]}"));
            var fs = CalendarReducer.StartNew(free);
            Rejected(CalendarReducer.Complete(fs, free, "b"), "requires_missing");
            var preview = CalendarReducer.Preview(fs, free, "a");
            Check.True(preview.Allowed && preview.ErrorCode == null && preview.Cost == 0 && preview.ChipCost == 0 && preview.BlockBefore == "arrival" && preview.BlockAfter == "arrival", "Free action preview");
            var afterA = Ok(CalendarReducer.Complete(fs, free, "a"));
            Check.True(afterA.Completed.Contains("a") && afterA.ActionBudgetRemaining == 0, "Free action recorded without budget");
            Rejected(CalendarReducer.Complete(afterA, free, "a"), "duplicate");
            Ok(CalendarReducer.Complete(afterA, free, "b"));
            var done = Ok(CalendarReducer.AdvanceDay(fs, free));
            Check.True(done.Finished, "Single free day is the whole calendar");
        }));
        tests.Add(("Calendar", "DepthActionDeductsOnceOnCompletion", () =>
        {
            var c = Project();
            var s = Day2Start(c);
            Rejected(CalendarReducer.Complete(s, c, "nope"), "unknown_action");
            Rejected(CalendarReducer.Complete(s, c, "day3.pickup.shoes"), "wrong_day");
            Rejected(CalendarReducer.Complete(s, c, "night.rehearsal"), "not_at_hotel");
            var preview = CalendarReducer.Preview(s, c, "errand.suit");
            Check.True(preview.Allowed && preview.ErrorCode == null, "Depth preview allowed");
            Check.Equal(1, preview.Cost);
            Check.Equal("morning", preview.BlockBefore);
            Check.Equal("afternoon", preview.BlockAfter);
            Check.Equal(3, s.ActionBudgetRemaining);
            var after = Ok(CalendarReducer.Complete(s, c, "errand.suit"));
            Check.Equal(2, after.ActionBudgetRemaining);
            Check.Equal(1, after.BlockIndex);
            Check.True(after.Completed.Contains("errand.suit"), "Action recorded");
            Rejected(CalendarReducer.Complete(after, c, "errand.suit"), "duplicate");
            var retried = Ok(CalendarReducer.Complete(s, c, "errand.suit"));
            Check.True(retried.ActionBudgetRemaining == 2 && retried.Completed.Count == 1 && retried.BlockIndex == 1, "Checkpoint retry must not double deduct");
            var failed = CalendarReducer.Complete(s, c, "night.rehearsal");
            Check.True(!failed.Applied && ReferenceEquals(failed.Next, s), "Failed completion returns the original state");
            var nextPreview = CalendarReducer.Preview(after, c, "errand.candy");
            Check.Equal("afternoon", nextPreview.BlockBefore);
            Check.Equal("evening", nextPreview.BlockAfter);
        }));
        tests.Add(("Calendar", "FamilyChainUsesThreePointsWithoutFourthDemand", () =>
        {
            var c = Project();
            var s = Day2Start(c);
            Rejected(CalendarReducer.Complete(s, c, "family.stay_conflict"), "requires_missing");
            Rejected(CalendarReducer.Complete(s, c, "family.farm_and_visit"), "requires_missing");
            var one = Ok(CalendarReducer.Complete(s, c, "family.deliver_meal"));
            Rejected(CalendarReducer.Complete(one, c, "family.farm_and_visit"), "requires_missing");
            var two = Ok(CalendarReducer.Complete(one, c, "family.stay_conflict"));
            var three = Ok(CalendarReducer.Complete(two, c, "family.farm_and_visit"));
            Check.Equal(0, three.ActionBudgetRemaining);
            Check.Equal(3, three.BlockIndex);
            Check.Equal("night", c.Days[1].Blocks[three.BlockIndex]);
            Rejected(CalendarReducer.Complete(three, c, "errand.suit"), "no_budget");
        }));
        tests.Add(("Calendar", "EarlyHotelPreviewCoversRemainingErrands", () =>
        {
            var c = Project();
            var s = Ok(CalendarReducer.Complete(Day2Start(c), c, "errand.suit"));
            Check.Equal(2, s.ActionBudgetRemaining);
            var preview = CalendarReducer.PreviewEnterHotel(s, c);
            Check.True(preview.Allowed && preview.ErrorCode == null, "Hotel preview allowed");
            Check.Equal(2, preview.RemainingBudget);
            Check.Equal(2, preview.WillCover.Count);
            Check.Equal("errand.candy", preview.WillCover[0]);
            Check.Equal("errand.audio", preview.WillCover[1]);
            Check.Equal("followup.audio", preview.Followup ?? "");
            Check.True(!s.AtHotel, "Preview must not enter the hotel");
            var hotel = Ok(CalendarReducer.EnterHotel(s, c));
            Check.True(hotel.AtHotel, "Hotel entered");
            Check.Equal(3, hotel.BlockIndex);
            Check.Equal(2, hotel.ActionBudgetRemaining);
            Check.True(hotel.CoveredByFriend.Count == 2 && hotel.CoveredByFriend.Contains("errand.candy") && hotel.CoveredByFriend.Contains("errand.audio"), "Friend covers the missing errands");
            Check.True(!hotel.Completed.Contains("errand.candy") && !hotel.Completed.Contains("errand.audio"), "Friend coverage is never recorded as player completion");
            Check.Equal("followup.audio", hotel.ActiveFollowup ?? "");
            Rejected(CalendarReducer.Complete(hotel, c, "errand.audio"), "at_hotel");
            Rejected(CalendarReducer.EnterHotel(hotel, c), "already_at_hotel");
            var again = CalendarReducer.PreviewEnterHotel(hotel, c);
            Check.True(!again.Allowed && again.ErrorCode == "already_at_hotel", "Second hotel preview rejected");
        }));
        tests.Add(("Calendar", "ZeroBudgetHotelCoversAllErrands", () =>
        {
            var c = Project();
            var s = Day2Start(c);
            s = Ok(CalendarReducer.Complete(s, c, "family.deliver_meal"));
            s = Ok(CalendarReducer.Complete(s, c, "family.stay_conflict"));
            s = Ok(CalendarReducer.Complete(s, c, "family.farm_and_visit"));
            Check.Equal(0, s.ActionBudgetRemaining);
            var preview = CalendarReducer.PreviewEnterHotel(s, c);
            Check.True(preview.Allowed, "Zero budget still allows the hotel");
            Check.Equal(0, preview.RemainingBudget);
            Check.Equal(3, preview.WillCover.Count);
            Check.Equal("followup.audio", preview.Followup ?? "");
            var hotel = Ok(CalendarReducer.EnterHotel(s, c));
            Check.Equal(3, hotel.CoveredByFriend.Count);
            Check.Equal("followup.audio", hotel.ActiveFollowup ?? "");
            Rejected(CalendarReducer.Complete(hotel, c, "errand.suit"), "no_budget");
            Rejected(CalendarReducer.Complete(hotel, c, "followup.suit"), "no_followup");
        }));
        tests.Add(("Calendar", "FollowupPriorityAndSingleAssignment", () =>
        {
            var c = Project();
            var a = Ok(CalendarReducer.Complete(Day2Start(c), c, "errand.suit"));
            a = Ok(CalendarReducer.Complete(a, c, "errand.audio"));
            var hotel = Ok(CalendarReducer.EnterHotel(a, c));
            Check.Equal(1, hotel.ActionBudgetRemaining);
            Check.True(hotel.CoveredByFriend.Count == 1 && hotel.CoveredByFriend.Contains("errand.candy"), "Only candy is covered");
            Check.Equal("followup.candy", hotel.ActiveFollowup ?? "");
            var resolved = Ok(CalendarReducer.Complete(hotel, c, "followup.candy"));
            Check.Equal(1, resolved.ActionBudgetRemaining);
            Check.True(resolved.Completed.Contains("followup.candy"), "Followup action is recorded");
            Check.True(resolved.FollowupResolved.Contains("errand.candy"), "Errand marked followup-resolved");
            Check.True(resolved.CoveredByFriend.Contains("errand.candy"), "Coverage stays on record");
            Check.True(!resolved.Completed.Contains("errand.candy"), "Errand is not falsely marked player-completed");
            Check.True(resolved.ActiveFollowup == null, "Only one followup is assigned");
            Rejected(CalendarReducer.Complete(resolved, c, "followup.candy"), "duplicate");
            Rejected(CalendarReducer.Complete(resolved, c, "followup.audio"), "no_followup");
            var onlySuit = Ok(CalendarReducer.Complete(Day2Start(c), c, "errand.suit"));
            Check.Equal("followup.audio", CalendarReducer.PreviewEnterHotel(onlySuit, c).Followup ?? "");
            var all = Day2Start(c);
            foreach (var id in new[] { "errand.suit", "errand.candy", "errand.audio" }) all = Ok(CalendarReducer.Complete(all, c, id));
            var previewAll = CalendarReducer.PreviewEnterHotel(all, c);
            Check.True(previewAll.WillCover.Count == 0 && previewAll.Followup == null, "No errand left to cover or follow up");
            var hotelAll = Ok(CalendarReducer.EnterHotel(all, c));
            Check.True(hotelAll.CoveredByFriend.Count == 0 && hotelAll.ActiveFollowup == null, "Hotel with all errands done");
            Rejected(CalendarReducer.Complete(hotelAll, c, "followup.audio"), "no_followup");
            Rejected(CalendarReducer.Complete(hotelAll, c, "followup.candy"), "no_followup");
        }));
        tests.Add(("Calendar", "RehearsalAndFollowupAdvance", () =>
        {
            var c = Project();
            var fresh = Day2Start(c);
            Rejected(CalendarReducer.AdvanceDay(fresh, c), "not_at_hotel");
            var s = Ok(CalendarReducer.Complete(fresh, c, "errand.suit"));
            var hotel = Ok(CalendarReducer.EnterHotel(s, c));
            Check.Equal(2, hotel.ActionBudgetRemaining);
            Rejected(CalendarReducer.AdvanceDay(hotel, c), "day_not_ready");
            var rehearsal = Ok(CalendarReducer.Complete(hotel, c, "night.rehearsal"));
            Check.Equal(2, rehearsal.ActionBudgetRemaining);
            Check.True(rehearsal.Completed.Contains("night.rehearsal"), "Rehearsal recorded");
            var day3 = Ok(CalendarReducer.AdvanceDay(rehearsal, c));
            Check.Equal(3, day3.Day);
            Check.Equal(0, day3.BlockIndex);
            Check.Equal(3, day3.HintChipsRemaining);
            Check.Equal(0, day3.ActionBudgetRemaining);
            Check.True(!day3.AtHotel && day3.ActiveFollowup == null && !day3.Finished, "Day3 starts fresh at morning");
            Check.True(day3.CoveredByFriend.Count == 2 && day3.CoveredByFriend.Contains("errand.candy") && day3.CoveredByFriend.Contains("errand.audio"), "Coverage carries over");
            Check.True(day3.FollowupResolved.Count == 0, "Unresolved followup stays unresolved");
            Rejected(CalendarReducer.AdvanceDay(day3, c), "day_not_ready");
        }));
        tests.Add(("Calendar", "SequencePhasesAreFixedOrder", () =>
        {
            var c = Project();
            var s = Day3Start(c);
            Check.Equal(3, s.Day);
            Check.Equal(3, s.HintChipsRemaining);
            Rejected(CalendarReducer.Complete(s, c, "day3.pickup.shoes"), "wrong_block");
            Rejected(CalendarReducer.Complete(s, c, "day3.banquet.guitar"), "wrong_block");
            Rejected(CalendarReducer.Complete(s, c, "errand.suit"), "wrong_day");
            var hotelPreview = CalendarReducer.PreviewEnterHotel(s, c);
            Check.True(!hotelPreview.Allowed && hotelPreview.ErrorCode == "wrong_day", "Hotel entry is a budget-day concept");
            var preview = CalendarReducer.Preview(s, c, "day3.morning.prepare");
            Check.True(preview.Allowed && preview.Cost == 0 && preview.BlockBefore == "morning" && preview.BlockAfter == "pickup", "Morning phase preview");
            var pickup = Ok(CalendarReducer.Complete(s, c, "day3.morning.prepare"));
            Check.Equal(1, pickup.BlockIndex);
            Rejected(CalendarReducer.Complete(pickup, c, "day3.morning.prepare"), "duplicate");
            var banquet = Ok(CalendarReducer.Complete(pickup, c, "day3.pickup.shoes"));
            Check.Equal(2, banquet.BlockIndex);
            Rejected(CalendarReducer.Complete(banquet, c, "day3.pickup.shoes"), "duplicate");
            var finishedDay = Ok(CalendarReducer.Complete(banquet, c, "day3.banquet.guitar"));
            Check.Equal(3, finishedDay.BlockIndex);
            Rejected(CalendarReducer.Complete(finishedDay, c, "day3.pickup.hint"), "wrong_block");
            var finished = Ok(CalendarReducer.AdvanceDay(finishedDay, c));
            Check.True(finished.Finished, "Calendar finished after day3");
            Rejected(CalendarReducer.Complete(finished, c, "day3.banquet.guitar"), "finished");
            Rejected(CalendarReducer.AdvanceDay(finished, c), "finished");
            Rejected(CalendarReducer.Complete(finished, c, "anything"), "finished");
        }));
        tests.Add(("Calendar", "HintChipsSpendWithoutBlockingFreePath", () =>
        {
            var c = Project();
            var morning = Day3Start(c);
            Rejected(CalendarReducer.Complete(morning, c, "day3.pickup.hint"), "wrong_block");
            var pickup = Ok(CalendarReducer.Complete(morning, c, "day3.morning.prepare"));
            Check.Equal(3, pickup.HintChipsRemaining);
            var hintPreview = CalendarReducer.Preview(pickup, c, "day3.pickup.hint");
            Check.True(hintPreview.Allowed && hintPreview.Cost == 0 && hintPreview.ChipCost == 1 && hintPreview.BlockBefore == "pickup" && hintPreview.BlockAfter == "pickup", "Hint preview spends a chip without advancing");
            var h1 = Ok(CalendarReducer.Complete(pickup, c, "day3.pickup.hint"));
            Check.Equal(2, h1.HintChipsRemaining);
            Check.True(!h1.Completed.Contains("day3.pickup.hint"), "Repeatable hint is not recorded as completed");
            Check.Equal(0, h1.ActionBudgetRemaining);
            var h2 = Ok(CalendarReducer.Complete(h1, c, "day3.pickup.hint"));
            Check.Equal(1, h2.HintChipsRemaining);
            var h3 = Ok(CalendarReducer.Complete(h2, c, "day3.pickup.hint"));
            Check.Equal(0, h3.HintChipsRemaining);
            Rejected(CalendarReducer.Complete(h3, c, "day3.pickup.hint"), "no_chips");
            var rejectedPreview = CalendarReducer.Preview(h3, c, "day3.pickup.hint");
            Check.True(!rejectedPreview.Allowed && rejectedPreview.ErrorCode == "no_chips", "Hint preview rejected at zero chips");
            var banquet = Ok(CalendarReducer.Complete(h3, c, "day3.pickup.shoes"));
            Check.Equal(2, banquet.BlockIndex);
            Check.Equal(0, banquet.HintChipsRemaining);
        }));
    }
}
