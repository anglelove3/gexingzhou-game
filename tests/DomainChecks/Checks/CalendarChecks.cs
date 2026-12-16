using GeXingzhou.Domain;

namespace GeXingzhou.DomainChecks;

public static class CalendarChecks
{
    private static string Day(string body) => "{\"days\":[" + body + "]}";
    private static string Budget(string actions, string dayFields = "\"action_budget\":3,") =>
        "{\"days\":[{\"day\":1,\"mode\":\"budget\",\"blocks\":[\"morning\",\"night\"]," + dayFields + "\"actions\":[" + actions + "]}]}";
    private static string Sequence(string actions, string dayFields = "") =>
        "{\"days\":[{\"day\":1,\"mode\":\"sequence\",\"blocks\":[\"morning\",\"pickup\"]," + dayFields + "\"actions\":[" + actions + "]}]}";

    public static void Register(List<(string, string, Action)> tests)
    {
        tests.Add(("Calendar", "LoadsProjectCalendar", () =>
        {
            var c = CalendarCatalog.Parse(File.ReadAllText("content/calendar/calendar.json"));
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
    }
}
