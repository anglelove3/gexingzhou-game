using Godot;
using GeXingzhou.Domain;

public partial class SmokeHarness
{
    private async Task NeighborhoodEveningChecks()
    {
        var session = GetNode<GameSession>("/root/GameSession");
        session.SetOptions(session.Options with { TextSpeed = 0, ReducedMotion = true,
            SubtitleSize = OS.GetCmdlineUserArgs().Contains("--combat-font=32") ? 32 : session.Options.SubtitleSize }, false);
        session.NewGame();
        Require(session.Restore(JournalCompletedSnapshot(session.Options, SeededQuickWin()) with
        {
            SceneId = "convenience_street", PlayerPosition = new(550, 520)
        }).Success, "Could not initialize a completed story");
        Require(session.SaveCheckpoint().Success && session.SaveManual().Success, "Could not seed isolated story slots");
        var directory = session.SaveDirectory;
        var catalog = CombatCatalog.Parse(Godot.FileAccess.GetFileAsString("res://content/combat/combat.json"));
        Require(session.SaveCombatGrowth(CombatProgress.New(catalog).Reward("a1", catalog)).Success, "Could not seed shared combat growth");
        var growthBefore = session.CurrentCombatProgress();
        var before = System.IO.Directory.GetFiles(directory, "*.json")
            .ToDictionary(path => path, System.IO.File.ReadAllBytes);
        var main = GD.Load<PackedScene>("res://scenes/Main.tscn").Instantiate<MainView>();
        AddChild(main);
        await Frames(4);
        KeyPress(Key.Escape);
        await Frames(3);

        async Task Select(string prefix)
        {
            Require(main.Choices.IsOpen, "Missing choice for " + prefix);
            var options = main.Choices.GetNode<VBoxContainer>("Panel/Content/Options").GetChildren().OfType<Button>().ToArray();
            var index = Array.FindIndex(options, option => option.Text.StartsWith(prefix, StringComparison.Ordinal));
            Require(index >= 0, "Missing option " + prefix);
            for (int i = 0; i < index; i++) { KeyPress(Key.Down); await Frames(2); }
            KeyPress(Key.Enter);
            await Frames(3);
        }

        async Task WalkTo(float x, float y)
        {
            main.World.Player.Position = new(x, y);
            await Frames(19);
            KeyPress(Key.E);
            await Frames(3);
        }

        var choiceTitle = main.Choices.GetNode<Label>("Panel/Content/Title");
        var notice = main.GetNode<Label>("Notice");
        void RequireVisibleText(Label label, string expected)
        {
            Require(label.Text.Contains(expected, StringComparison.Ordinal) &&
                label.GetVisibleLineCount() == label.GetLineCount(), $"Missing or clipped text: {expected}");
        }

        void Hold(Key key, bool pressed) =>
            Input.ParseInputEvent(new InputEventKey { PhysicalKeycode = key, Keycode = key, Pressed = pressed });

        await WalkTo(550, 520);
        await Select("开始街区的一晚");
        var task = main.GetNode<Label>("HUD/TaskCard/TaskText");
        Require(task.Text.Contains("6/6"), "Evening did not start with six time slots");
        RequireVisibleText(task, "街口约战与借用 · 报刊亭观察 · 汤店休息");
        RequireVisibleText(notice, "若打两场，可用 2 格做准备");
        await Capture("evening-start");
        KeyPress(Key.F5);
        await Frames(3);
        Require(!main.Dialogue.IsOpen && task.Text.Contains("6/6"), "The evening save key must leave the evening in place");
        var manual = session.ManualSaves.Load();
        Require(manual.Status == LoadStatus.Loaded && manual.Snapshot!.Evening is { TimeRemaining: 6, Fights.Count: 0 },
            "F5 must write the running evening into the manual slot");

        await WalkTo(430, 455);
        await Select("观察钟不动");
        RequireVisibleText(choiceTitle, "一次临场提示");
        await Select("确认");
        Require(task.Text.Contains("5/6"), "Observation cost must be paid once");
        await WalkTo(550, 520);
        await Select("借用武器");
        await Select("练习短棍");
        RequireVisibleText(choiceTitle, "仅下一场");
        await Select("确认");
        Require(task.Text.Contains("4/6"), "Borrowing must spend one slot");
        await WalkTo(550, 520);
        await Select("约战");
        await Select("钟不动");
        KeyPress(Key.Escape);
        await Frames(3);
        Require(task.Text.Contains("4/6"), "Cancel at the bout preview must keep all time");
        await WalkTo(550, 520);
        await Select("约战");
        await Select("钟不动");
        Require(!notice.Visible, "An evening notice must not cover the active choice");
        RequireVisibleText(choiceTitle, "约战后剩余 2 格");
        await Capture("evening-fight-preview");
        await Select("开始约战");
        var guard = main.GetNodeOrNull<CombatDemo>("EveningDuel");
        Require(guard?.Match is { Wave.Id: "b1", Player.Stats.Weapon.Id: "stick" }, "Guard match must start with borrowed stick");
        Require(guard!.Match!.Player.Stamina == 104, "First match must start at full stamina");
        var guardOpponent = guard.Match.Enemies.Single();
        guardOpponent.X = guard.Match.Player.X + 28;
        guardOpponent.Y = guard.Match.Player.Y;
        KeyPress(Key.J);
        await Frames(15);
        Require(guard.GetNode<Label>("Hud/Wave").Text.Contains("蓄力"), "Observed guard must show the first guarded opening");
        await Capture("evening-guard-cue");
        KeyPress(Key.Escape);
        await Frames(3);
        Require(task.Text.Contains("2/6") && task.Text.Contains("疲劳 30"), "First attempt must charge time and fatigue once");
        RequireVisibleText(notice, "下场开局耐力 74/104");

        await WalkTo(430, 455);
        await Select("观察快手梁");
        Require(main.Choices.GetNode<Label>("Panel/Content/Title").Text.Contains("无法再约战"),
            "Spending a slot with a bout remaining must warn the player");
        KeyPress(Key.Escape);
        await Frames(3);
        Require(task.Text.Contains("2/6"), "Cancel must preserve the time reserved for the second bout");

        await WalkTo(550, 520);
        await Select("约战");
        await Select("快手梁");
        await Select("开始约战");
        var quick = main.GetNodeOrNull<CombatDemo>("EveningDuel");
        Require(quick?.Match is { Wave.Id: "a1", Player.Stats.Weapon.Id: "wraps" } && quick.Match.Player.Stamina is >= 74 and < 79,
            "Second match must open near 74 stamina with the default weapon");
        var quickBout = quick!.Match!;
        var quickTarget = quickBout.Enemies.Single();
        var quickHint = quick.GetNode<Label>("Hud/Wave");
        Hold(Key.D, true);
        for (int i = 0; i < 22 && quickTarget.X - quickBout.Player.X > 31; i++) await Frames();
        Hold(Key.D, false);
        Hold(Key.L, true);
        await WaitUntil(() => quickHint.Text.Contains("松开 L"), "evening counter cue");
        Hold(Key.L, false);
        await Frames(2);
        var beforeCounter = quickTarget.Health;
        KeyPress(Key.J);
        await Frames(18);
        Require(quickTarget.Health < beforeCounter, "The evening counter punch must hit");
        KeyPress(Key.Escape);
        await Frames(3);
        var end = main.Dialogue.GetNode<Label>("Panel/Content/Body/Text");
        Require(main.Dialogue.IsOpen && end.Text.Contains("提前收手") && end.Text.Contains("钟不动") && end.Text.Contains("快手梁"),
            "Both results must be present when time runs out");
        Require(end.Text.StartsWith("快手梁：「刚才那记还拳", StringComparison.Ordinal),
            "A valid closing counter must lead the summary even after choosing to stop");
        await Capture("evening-summary");
        await Finish(main);
        Require(main.World.Player.Position == new Vector2(550, 520), "Summary must return the player to the original street position");
        Require(!notice.Visible, "An evening notice must not reappear after the summary closes");

        await WalkTo(550, 520);
        await Select("开始街区的一晚");
        Require(task.Text.Contains("6/6") && task.Text.Contains("疲劳 0"), "Starting again must clear last evening");
        await WalkTo(430, 455);
        await Select("观察快手梁");
        await Select("确认");
        await WalkTo(550, 520);
        await Select("约战");
        await Select("快手梁");
        await Select("开始约战");
        var observedQuick = main.GetNode<CombatDemo>("EveningDuel");
        await WaitUntil(() => observedQuick.GetNode<Label>("Hud/Wave").Text.Contains("观察提示"), "evening quick cue");
        var quickMatch = observedQuick.Match!;
        quickMatch.Enemies[0].ReceiveHit(quickMatch.Player, observedQuick.Catalog.Move("light1") with { Power = 100 });
        await WaitUntil(() => main.GetNodeOrNull<CombatDemo>("EveningDuel") == null, "evening victory settlement");
        await WalkTo(1500, 520);
        await WaitUntil(() => main.World.SceneId == "soup_shop" && session.Flow == FlowState.Field, "evening soup entry");
        await WalkTo(400, 430);
        RequireVisibleText(choiceTitle, "74/104 → 94/104");
        await Capture("evening-rest-preview");
        KeyPress(Key.Escape);
        await Frames(3);
        Require(task.Text.Contains("3/6") && task.Text.Contains("疲劳 30"), "Canceling the rest preview changed time or fatigue");
        await WalkTo(400, 430);
        await Select("确认");
        Require(task.Text.Contains("2/6") && task.Text.Contains("疲劳 10"), "Soup rest must spend one slot and recover 20 fatigue");
        Require(session.Snapshot.SceneId == "convenience_street" && session.Snapshot.PlayerPosition == new Position2(550, 520),
            "Evening exploration must keep the main story snapshot");
        await WalkTo(48, 460);
        await WaitUntil(() => main.World.SceneId == "convenience_street" && session.Flow == FlowState.Field, "return from evening soup");
        Require(main.World.Player.Position.X > 1400, "Returning from the soup shop must land at the nearby end of the street");
        await WalkTo(550, 520);
        await Select("约战");
        await Select("钟不动");
        await Select("开始约战");
        var rested = main.GetNodeOrNull<CombatDemo>("EveningDuel");
        Require(rested?.Match is { Wave.Id: "b1" } && rested.Match.Player.Stamina is >= 94 and < 97,
            "Rest after quick first must open the guard bout near 94 with the default weapon");
        var restedMatch = rested!.Match!;
        var restedTarget = restedMatch.Enemies.Single();
        restedTarget.X = restedMatch.Player.X + 28;
        restedTarget.Y = restedMatch.Player.Y;
        restedTarget.Cooldown = 900;
        var beforeCharge = restedTarget.Health;
        Hold(Key.U, true);
        await Frames(32);
        Hold(Key.U, false);
        await WaitUntil(() => restedTarget.Health < beforeCharge, "charged hit on guard in the evening");
        restedMatch.Player.ReceiveHit(restedMatch.Enemies[0], rested.Catalog.Move("light1") with { Power = 100 });
        await WaitUntil(() => main.Dialogue.IsOpen, "evening loss settlement");
        Require(end.Text.Contains("汤店休息") && end.Text.Contains("开局耐力 94") && end.Text.Contains("胜利") && end.Text.Contains("落败"),
            "Rest benefits and both resolved results must be visible in the summary");
        Require(end.Text.StartsWith("钟不动：「那下蓄力", StringComparison.Ordinal),
            "A genuine charged hit must lead the summary without replacing the loss result");
        await Capture("evening-charged-summary");
        KeyPress(Key.Escape);
        await Frames(3);
        Require(!main.IsNeighborhoodEvening, "Esc must also close the evening summary");

        await WalkTo(550, 520);
        await Select("开始街区的一晚");
        KeyPress(Key.Escape);
        await Frames(3);
        await Select("结束当晚");
        await Select("结束并结算");
        Require(end.Text.StartsWith("葛行舟：", StringComparison.Ordinal) &&
            end.Text.Contains("快手梁 · 未约战") && end.Text.Contains("钟不动 · 未约战"),
            "An early summary must identify both unplayed matchups");
        await Finish(main);
        await WalkTo(550, 520);
        await Select("开始街区的一晚");
        await WalkTo(550, 520);
        await Select("约战");
        await Select("快手梁");
        await Select("开始约战");
        KeyPress(Key.Escape);
        await Frames(3);
        await WalkTo(430, 455);
        await Select("观察钟不动");
        await Select("确认");
        await WalkTo(550, 520);
        await Select("借用武器");
        await Select("轻拳套");
        await Select("确认");
        Require(task.Text.Contains("2/6") && task.Text.Contains("疲劳 30"), "The last rest fixture must leave two slots and one bout");
        await WalkTo(1500, 520);
        await WaitUntil(() => main.World.SceneId == "soup_shop" && session.Flow == FlowState.Field, "last-slot rest soup entry");
        await WalkTo(400, 430);
        Require(choiceTitle.Text.Contains("花掉这格时间后，今晚将无法再约战", StringComparison.Ordinal) &&
            choiceTitle.Text.Contains("歇一会儿 · 疲劳 30 → 10", StringComparison.Ordinal) &&
            !choiceTitle.Text.Contains("下场开局耐力", StringComparison.Ordinal),
            "Resting with two slots must explain that it removes the last bout without promising a stamina benefit");
        await Capture("evening-rest-no-next-bout");
        await Select("确认");
        Require(main.Dialogue.IsOpen && end.Text.Contains("用时 5/6") && end.Text.Contains("借用轻拳套") &&
            end.Text.Contains("快手梁 · 提前收手") && end.Text.Contains("钟不动 · 未约战"),
            "The last-slot rest must settle and report its spent time and unused bout");
        await Finish(main);
        var autoSave = System.IO.Directory.GetFiles(directory, "save.json").Single();
        var manualSave = System.IO.Directory.GetFiles(directory, "manual.json").Single();
        foreach (var entry in before)
            if (entry.Key != autoSave && entry.Key != manualSave && !entry.Key.EndsWith(".bak.json", StringComparison.Ordinal))
                Require(System.IO.File.Exists(entry.Key) && entry.Value.SequenceEqual(System.IO.File.ReadAllBytes(entry.Key)),
                    "Evening changed an existing story save: " + entry.Key);
        Require(session.CurrentCombatProgress() == growthBefore, "Evening changed shared combat growth");
        var bouts = session.Snapshot.Bouts!;
        Require(bouts.Count == 6 && bouts.Skip(1).All(b => b.Mode == "evening_duel"), "Evening must record five evening duels");
        Require(bouts.All(b => b.WaveId == StoryOpponents.WaveId(b.OpponentId) && b.WeaponId is "wraps" or "gloves" or "stick"),
            "Evening bout opponent or weapon wrong");
        Require(bouts.Count(b => b.Result == CombatResult.Won) == 2 && bouts.Count(b => b.Result == CombatResult.Lost) == 1 &&
            bouts.Count(b => b.Result == CombatResult.Running) == 3, "Evening bout results wrong");
        Require(bouts[1].WeaponId == "stick" && bouts[4].ChargedHit, "Borrowed stick and charged hit must be recorded");
        Require(session.Saves.Load().Snapshot!.Bouts!.Count == 6, "Evening bouts must be persisted");
        Require(session.Snapshot.Stage == SliceStage.SliceComplete, "Evening changed the main story stage");
        main.Free();
        await Frames(2);
    }
}
