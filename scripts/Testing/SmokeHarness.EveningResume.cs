using Godot;
using GeXingzhou.Domain;

public partial class SmokeHarness
{
    private async Task EveningResumeChecks()
    {
        var session = GetNode<GameSession>("/root/GameSession");
        session.SetOptions(session.Options with { TextSpeed = 0, ReducedMotion = true }, false);
        session.NewGame();
        Require(session.Restore(JournalCompletedSnapshot(session.Options, SeededQuickWin()) with
        {
            SceneId = "convenience_street", PlayerPosition = new(550, 520)
        }).Success, "Could not initialize a completed story");
        Require(session.SaveCheckpoint().Success && session.SaveManual().Success, "Could not seed both story slots");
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

        Label TaskText() => main.GetNode<Label>("HUD/TaskCard/TaskText");
        Label NoticeText() => main.GetNode<Label>("Notice");
        string SummaryText() => main.Dialogue.GetNode<Label>("Panel/Content/Body/Text").Text;
        string ManualPath() => System.IO.Path.Combine(session.SaveDirectory, "manual.json");

        EveningRunState LoadEvening(bool manual, string name)
        {
            var loaded = (manual ? session.ManualSaves : session.Saves).Load();
            var state = loaded.Snapshot?.Evening;
            Require(loaded.Status == LoadStatus.Loaded && state != null, name);
            return state!;
        }

        // A. 开始 → 借短棍 → 自动档 → 重载一致
        await WalkTo(550, 520);
        await Select("开始街区的一晚");
        await WalkTo(550, 520);
        await Select("借用武器");
        await Select("练习短棍");
        await Select("确认");
        var borrowed = LoadEvening(false, "Starting the evening and borrowing must reach the checkpoint");
        Require(borrowed.TimeRemaining == 5 && borrowed.Borrowed == EveningWeapon.Stick && borrowed.NextWeapon == EveningWeapon.Stick &&
            borrowed.Fights.Count == 0 && borrowed.Opponents.Count == 2, "The checkpoint must keep the borrowed stick and five slots");
        main = await Restart(main);
        session = GetNode<GameSession>("/root/GameSession");
        session.SetOptions(session.Options with { TextSpeed = 0, ReducedMotion = true }, false);
        Require(main.IsNeighborhoodEvening && TaskText().Text.Contains("5/6") && TaskText().Text.Contains("下场借用 练习短棍"),
            "Reload must resume the evening with five slots and the borrowed stick");

        // B. 观察钟不动 → F5 写手动档 → F9 回到当晚
        await WalkTo(430, 455);
        await Select("观察钟不动");
        await Select("确认");
        KeyPress(Key.F5);
        await Frames(3);
        var observed = LoadEvening(true, "F5 must write the running evening into the manual slot");
        Require(observed.TimeRemaining == 4 && observed.Observed.SequenceEqual(new[] { EveningOpponent.Guard }) && observed.Fights.Count == 0,
            "The manual slot must keep the observation and four slots");
        Require(NoticeText().Text.Contains("已存进手动档"), "F5 must confirm the manual save");
        GetTree().CurrentScene = null;
        KeyPress(Key.F9);
        await Frames(8);
        var reloaded = GetTree().CurrentScene as MainView;
        Require(reloaded != null && reloaded != main && reloaded.IsNeighborhoodEvening, "F9 must reload the evening");
        main.Free();
        await Frames(3);
        main = reloaded!;
        Require(TaskText().Text.Contains("4/6") && main.World.Player.Position == new Vector2(550, 520),
            "F9 must restore the evening at its origin");

        // C. Esc → 保存并回主菜单 → 主菜单继续 → 回到当晚
        GetTree().CurrentScene = null;
        KeyPress(Key.Escape);
        await Frames(3);
        await Select("保存并回主菜单");
        await Frames(8);
        var boot = GetTree().CurrentScene as BootMenu;
        Require(boot != null, "Saving and returning must open the boot menu");
        main.Free();
        await Frames(3);
        var resume = boot!.GetNode<Button>("MenuScroll/Menu/AutoResumeButton");
        Require(!resume.Disabled, "The auto slot must be resumable after saving the evening");
        resume.EmitSignal(Button.SignalName.Pressed);
        await Frames(8);
        var resumed = GetTree().CurrentScene as MainView;
        Require(resumed != null && resumed.IsNeighborhoodEvening, "Boot continue must resume the evening");
        main = resumed!;
        Require(TaskText().Text.Contains("4/6"), "The resumed evening must still have four slots");

        // D. 约战钟不动 → 战斗中 F5 不写盘 → Esc 结算
        await WalkTo(550, 520);
        await Select("约战");
        await Select("钟不动");
        await Select("开始约战");
        var duel = main.GetNodeOrNull<CombatDemo>("EveningDuel");
        Require(duel?.Match is { Wave.Id: "b1", Player.Stats.Weapon.Id: "stick" }, "The guard bout must start with the borrowed stick");
        var manualBefore = System.IO.File.ReadAllBytes(ManualPath());
        KeyPress(Key.F5);
        await Frames(3);
        Require(System.IO.File.ReadAllBytes(ManualPath()).SequenceEqual(manualBefore), "F5 during a bout must not write the manual slot");
        KeyPress(Key.Escape);
        await Frames(3);
        var settled = LoadEvening(false, "Settling the bout must persist the evening");
        Require(settled.TimeRemaining == 2 && settled.Fatigue == 30 && settled.Fights.Count == 1 &&
            settled.Fights[0].Result == CombatResult.Running, "The settled bout must be on disk");
        Require(main.GetNodeOrNull<CombatDemo>("EveningDuel") == null, "The bout node must be gone after settling");

        // E. Esc → 结束当晚 → 结束并结算 → 清档
        KeyPress(Key.Escape);
        await Frames(3);
        await Select("结束当晚");
        await Select("结束并结算");
        Require(main.Dialogue.IsOpen && SummaryText().Contains("用时 4/6"), "Ending the evening must show the summary");
        await Finish(main);
        Require(!main.IsNeighborhoodEvening && session.Snapshot.Evening == null, "Leaving the evening must clear the state");
        var cleared = session.Saves.Load();
        Require(cleared.Status == LoadStatus.Loaded && cleared.Snapshot!.Evening == null, "Leaving the evening must clear the saved state");

        // F. 借轻拳套 → 观察两名 → 约战快手梁后 Esc → 汤店休息用掉最后一格 → 重载直接显示结算
        await WalkTo(550, 520);
        await Select("开始街区的一晚");
        await WalkTo(550, 520);
        await Select("借用武器");
        await Select("轻拳套");
        await Select("确认");
        await WalkTo(430, 455);
        await Select("观察快手梁");
        await Select("确认");
        await WalkTo(430, 455);
        await Select("观察钟不动");
        await Select("确认");
        await WalkTo(550, 520);
        await Select("约战");
        await Select("快手梁");
        await Select("开始约战");
        KeyPress(Key.Escape);
        await Frames(3);
        Require(main.GetNodeOrNull<CombatDemo>("EveningDuel") == null, "The quick bout must settle on Escape");
        await WalkTo(1500, 520);
        await WaitUntil(() => main.World.SceneId == "soup_shop" && session.Flow == FlowState.Field, "evening soup entry");
        await WalkTo(400, 430);
        await Select("确认");
        var completed = session.Saves.Load();
        Require(completed.Status == LoadStatus.Loaded && completed.Snapshot!.Evening is { TimeRemaining: 0, Fights.Count: 1 },
            "The completed evening must be on disk");
        GetTree().CurrentScene = null;
        main.Free();
        await Frames(2);
        session.Free();
        await Frames(2);
        session = new GameSession { Name = "GameSession" };
        GetTree().Root.AddChild(session);
        session.SetOptions(session.Options with { TextSpeed = 0, ReducedMotion = true }, false);
        session.PendingRestore = completed.Snapshot;
        main = GD.Load<PackedScene>("res://scenes/Main.tscn").Instantiate<MainView>();
        AddChild(main);
        await Frames(4);
        Require(main.Dialogue.IsOpen && SummaryText().Contains("用时 6/6") && SummaryText().Contains("借用轻拳套") &&
            SummaryText().Contains("观察快手梁") && SummaryText().Contains("观察钟不动") &&
            SummaryText().Contains("快手梁 · 提前收手") && SummaryText().Contains("钟不动 · 未约战"),
            "Reloading a completed evening must show its summary");
        await Finish(main);
        Require(!main.IsNeighborhoodEvening && session.Snapshot.Evening == null, "Closing the reloaded summary must clear the evening");
        main.Free();
        await Frames(2);
    }
}
