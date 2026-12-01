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
        Require(session.Restore(JournalCompletedSnapshot(session.Options) with
        {
            SceneId = "convenience_street", PlayerPosition = new(550, 520)
        }).Success, "Could not initialize a completed story");
        Require(session.SaveCheckpoint().Success && session.SaveManual().Success, "Could not seed isolated story slots");
        var directory = session.SaveDirectory;
        var combatDirectory = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(directory)!, "combat-v1");
        var catalog = CombatCatalog.Parse(Godot.FileAccess.GetFileAsString("res://content/combat/combat.json"));
        Require(new CombatRepository(combatDirectory, catalog).Save(CombatProgress.New(catalog).Reward("a1", catalog)).Success,
            "Could not seed independent combat progress");
        var before = System.IO.Directory.GetFiles(directory, "*.json").Concat(System.IO.Directory.GetFiles(combatDirectory, "*.json"))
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

        await WalkTo(550, 520);
        await Select("开始街区的一晚");
        var task = main.GetNode<Label>("HUD/TaskCard/TaskText");
        Require(task.Text.Contains("6/6"), "Evening did not start with six time slots");
        await Capture("evening-start");
        KeyPress(Key.F5);
        KeyPress(Key.F9);
        await Frames(3);
        Require(!main.Dialogue.IsOpen && task.Text.Contains("6/6"), "Story save/load keys must leave the evening in place");

        await WalkTo(430, 455);
        await Select("观察守势手");
        await Select("确认");
        Require(task.Text.Contains("5/6"), "Observation cost must be paid once");
        await WalkTo(550, 520);
        await Select("借用武器");
        await Select("练习短棍");
        await Select("确认");
        Require(task.Text.Contains("4/6"), "Borrowing must spend one slot");
        await WalkTo(550, 520);
        await Select("约战");
        await Select("守势手");
        KeyPress(Key.Escape);
        await Frames(3);
        Require(task.Text.Contains("4/6"), "Cancel at the bout preview must keep all time");
        await WalkTo(550, 520);
        await Select("约战");
        await Select("守势手");
        Require(!main.GetNode<Label>("Notice").Visible, "An evening notice must not cover the active choice");
        await Capture("evening-fight-preview");
        await Select("开始约战");
        var guard = main.GetNodeOrNull<CombatDemo>("EveningDuel");
        Require(guard?.Match is { Wave.Id: "b1", Player.Stats.Weapon.Id: "stick" }, "Guard match must start with borrowed stick");
        Require(guard!.Match!.Player.Stamina == 100, "First match must start at full stamina");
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

        await WalkTo(430, 455);
        await Select("观察快拳手");
        Require(main.Choices.GetNode<Label>("Panel/Content/Title").Text.Contains("无法再约战"),
            "Spending a slot with a bout remaining must warn the player");
        KeyPress(Key.Escape);
        await Frames(3);
        Require(task.Text.Contains("2/6"), "Cancel must preserve the time reserved for the second bout");

        await WalkTo(550, 520);
        await Select("约战");
        await Select("快拳手");
        await Select("开始约战");
        var quick = main.GetNodeOrNull<CombatDemo>("EveningDuel");
        Require(quick?.Match is { Wave.Id: "a1", Player.Stats.Weapon.Id: "wraps" } && quick.Match.Player.Stamina < 75,
            "Second match must open near 70 stamina with the default weapon");
        KeyPress(Key.Escape);
        await Frames(3);
        var end = main.Dialogue.GetNode<Label>("Panel/Content/Body/Text");
        Require(main.Dialogue.IsOpen && end.Text.Contains("提前收手") && end.Text.Contains("守势手") && end.Text.Contains("快拳手"),
            "Both results must be present when time runs out");
        await Capture("evening-summary");
        await Finish(main);
        Require(main.World.Player.Position == new Vector2(550, 520), "Summary must return the player to the original street position");

        await WalkTo(550, 520);
        await Select("开始街区的一晚");
        Require(task.Text.Contains("6/6") && task.Text.Contains("疲劳 0"), "Starting again must clear last evening");
        await WalkTo(430, 455);
        await Select("观察快拳手");
        await Select("确认");
        await WalkTo(550, 520);
        await Select("约战");
        await Select("快拳手");
        await Select("开始约战");
        var observedQuick = main.GetNode<CombatDemo>("EveningDuel");
        await WaitUntil(() => observedQuick.GetNode<Label>("Hud/Wave").Text.Contains("观察提示"), "evening quick cue");
        var quickMatch = observedQuick.Match!;
        quickMatch.Enemies[0].ReceiveHit(quickMatch.Player, observedQuick.Catalog.Move("light1") with { Power = 100 });
        await WaitUntil(() => main.GetNodeOrNull<CombatDemo>("EveningDuel") == null, "evening victory settlement");
        await WalkTo(1500, 520);
        await WaitUntil(() => main.World.SceneId == "soup_shop" && session.Flow == FlowState.Field, "evening soup entry");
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
        await Select("守势手");
        await Select("开始约战");
        var rested = main.GetNodeOrNull<CombatDemo>("EveningDuel");
        Require(rested?.Match is { Wave.Id: "b1" } && rested.Match.Player.Stamina is >= 90 and < 93,
            "Rest after quick first must open the guard bout near 90 with the default weapon");
        var restedMatch = rested!.Match!;
        restedMatch.Player.ReceiveHit(restedMatch.Enemies[0], rested.Catalog.Move("light1") with { Power = 100 });
        await WaitUntil(() => main.Dialogue.IsOpen, "evening loss settlement");
        Require(end.Text.Contains("汤店休息") && end.Text.Contains("开局耐力 90") && end.Text.Contains("胜利") && end.Text.Contains("落败"),
            "Rest benefits and both resolved results must be visible in the summary");
        KeyPress(Key.Escape);
        await Frames(3);
        Require(!main.IsNeighborhoodEvening, "Esc must also close the evening summary");

        await WalkTo(550, 520);
        await Select("开始街区的一晚");
        KeyPress(Key.Escape);
        await Frames(3);
        await Select("结束当晚");
        await Select("结束并结算");
        Require(end.Text.Contains("快拳手 · 未约战") && end.Text.Contains("守势手 · 未约战"),
            "An early summary must identify both unplayed matchups");
        await Finish(main);
        Require(before.All(entry => entry.Value.SequenceEqual(System.IO.File.ReadAllBytes(entry.Key))), "Evening changed an existing story save");
        Require(session.Snapshot.Stage == SliceStage.SliceComplete, "Evening changed the main story stage");
        main.Free();
        await Frames(2);
    }
}
