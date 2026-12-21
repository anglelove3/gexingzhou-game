using Godot;
using GeXingzhou.Domain;
using System.Text.Json;

public partial class SmokeHarness
{
    private async Task CombatTelemetryChecks()
    {
        const string prefix = "--test-save-root=";
        var rootArg = OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith(prefix, StringComparison.Ordinal));
        Require(rootArg != null, "CombatTelemetry requires --test-save-root");
        var root = rootArg![prefix.Length..];
        Require(root.StartsWith("res://test-output/", StringComparison.Ordinal) && !root.Contains(".."), "Unsafe telemetry fixture save root");
        var session = GetNode<GameSession>("/root/GameSession");
        var oldOptions = session.Options;
        try
        {
            session.SetOptions(oldOptions with { RecordEventsEnabled = false, ReducedMotion = true, CombatDifficulty = "standard" }, false);
            session.NewGame();
            var scene = GD.Load<PackedScene>("res://scenes/combat/CombatDemo.tscn");
            var demo = scene.Instantiate<CombatDemo>();
            AddChild(demo);
            await Frames(4);
            var telemetryPath = System.IO.Path.Combine(session.SaveDirectory, "telemetry", "combat.jsonl");
            Require(telemetryPath.StartsWith(ProjectSettings.GlobalizePath("res://test-output/"), StringComparison.Ordinal), "Telemetry path escaped test output");
            var telemetryDirectory = System.IO.Path.GetDirectoryName(telemetryPath)!;

            Require(demo.StartWave(), "Telemetry practice fixture could not start");
            await Frames(2);
            demo.Match!.Enemies[0].ReceiveHit(demo.Match.Player, demo.Catalog.Move("light1") with { Power = 100 });
            await WaitUntil(() => demo.Screen == "result", "disabled practice result");
            Require(!System.IO.File.Exists(telemetryPath) && !System.IO.Directory.Exists(telemetryDirectory), "Disabled recording wrote telemetry");
            demo.GetNode<Button>("Result/Panel/Scroll/Content/Continue").EmitSignal(Button.SignalName.Pressed);
            await Frames(3);
            Require(demo.Screen == "prepare" && demo.Progress.Experience == 50, "Practice reward fixture failed");
            var waveSelect = demo.GetNode<OptionButton>("Prepare/Panel/Scroll/Content/Wave");
            waveSelect.Select(0);
            waveSelect.EmitSignal(OptionButton.SignalName.ItemSelected, 0L);
            await Frames(2);

            session.SetOptions(session.Options with { RecordEventsEnabled = true }, false);
            Require(session.Telemetry.Enabled && session.Recorder.Enabled, "Options did not enable telemetry and recorder");
            var expectedLevel = demo.Catalog.Level(demo.Progress.Experience);
            Require(demo.StartWave(), "Enabled practice fixture could not start");
            await Frames(2);
            var practiceWin = demo.Match!;
            practiceWin.Enemies[0].ReceiveHit(practiceWin.Player, demo.Catalog.Move("light1") with { Power = 100 });
            await WaitUntil(() => demo.Screen == "result", "enabled practice result");
            var lines = System.IO.File.ReadAllLines(telemetryPath);
            Require(lines.Length == 1, "Practice result should append one telemetry record");
            using (var doc = JsonDocument.Parse(lines[0]))
            {
                var r = doc.RootElement;
                Require(r.GetProperty("schema_version").GetInt32() == 1 &&
                    r.GetProperty("content_version").GetString() == "vs01-0.6" &&
                    r.GetProperty("combat_version").GetString() == demo.Catalog.Version &&
                    r.GetProperty("balance_version").GetString() == demo.Catalog.BalanceVersion &&
                    r.GetProperty("config_hash").GetString() == demo.Catalog.ConfigHash &&
                    r.GetProperty("playthrough_id").GetString() == session.Snapshot.PlaythroughId &&
                    r.GetProperty("sequence").GetInt64() == 1 &&
                    r.GetProperty("mode").GetString() == "practice" &&
                    r.GetProperty("difficulty").GetString() == "standard" &&
                    r.GetProperty("wave_id").GetString() == "a1" &&
                    r.GetProperty("opponent_ids").GetArrayLength() == 1 && r.GetProperty("opponent_ids")[0].GetString() == "quick" &&
                    r.GetProperty("level").GetInt32() == expectedLevel &&
                    r.GetProperty("equipment").GetProperty("weapon").GetString() == "wraps" &&
                    r.GetProperty("equipment").GetProperty("coat").GetString() == "jacket" &&
                    r.GetProperty("equipment").GetProperty("shoes").GetString() == "trainers" &&
                    r.GetProperty("result").GetString() == "won" &&
                    r.GetProperty("player_health_end").GetInt32() == practiceWin.Player.Health &&
                    Math.Abs(r.GetProperty("active_seconds").GetDouble() - practiceWin.Statistics.ActiveSeconds) < 1e-9 &&
                    Math.Abs(r.GetProperty("total_seconds").GetDouble() - practiceWin.Statistics.TotalSeconds) < 1e-9 &&
                    r.GetProperty("statistics").GetProperty("active_frames").GetInt32() == practiceWin.Statistics.ActiveFrames &&
                    r.GetProperty("statistics").GetProperty("total_frames").GetInt32() == practiceWin.Statistics.TotalFrames &&
                    !r.TryGetProperty("challenge_attempt_id", out _) && !r.TryGetProperty("wave_index", out _),
                    "Practice telemetry fields wrong: " + lines[0]);
            }
            await Frames(8);
            Require(System.IO.File.ReadAllLines(telemetryPath).Length == 1, "Practice telemetry duplicated");
            demo.GetNode<Button>("Result/Panel/Scroll/Content/Continue").EmitSignal(Button.SignalName.Pressed);
            await Frames(3);

            Require(demo.StartWave(), "Abandon fixture could not start");
            await Frames(2);
            var abandon = demo.Match!;
            demo.ReturnToPreparation();
            await Frames(3);
            Require(demo.Screen == "prepare" && demo.Match == null, "Practice abandon did not return to preparation");
            lines = System.IO.File.ReadAllLines(telemetryPath);
            Require(lines.Length == 2, "Practice abandon should append one record");
            using (var doc = JsonDocument.Parse(lines[1]))
            {
                var r = doc.RootElement;
                Require(r.GetProperty("sequence").GetInt64() == 2 && r.GetProperty("mode").GetString() == "practice" &&
                    r.GetProperty("result").GetString() == "abandoned" && r.GetProperty("wave_id").GetString() == "a1" &&
                    r.GetProperty("player_health_end").GetInt32() == abandon.Player.Health &&
                    !r.TryGetProperty("challenge_attempt_id", out _), "Practice abandon fields wrong: " + lines[1]);
            }
            await Frames(5);
            Require(System.IO.File.ReadAllLines(telemetryPath).Length == 2, "Practice abandon duplicated");

            var catalog = demo.Catalog;
            var completed = CombatProgress.New(catalog);
            foreach (var wave in catalog.Waves) completed = completed.Reward(wave.Id, catalog);
            demo.Free();
            await Frames(3);
            var combatRepository = new CombatRepository(session.CombatSaveDirectory, catalog);
            Require(combatRepository.PreserveForNewGame().Success && combatRepository.Save(completed).Success, "Challenge telemetry fixture save failed");
            demo = scene.Instantiate<CombatDemo>();
            AddChild(demo);
            await Frames(4);
            Require(demo.Progress.CompletedRun && demo.StartChallenge(), "Challenge telemetry fixture could not start");
            await Frames(2);
            var attemptId = demo.ChallengeRecord!.AttemptId;
            var challengeWin = demo.Match!;
            challengeWin.Enemies.Single().ReceiveHit(challengeWin.Player, demo.Catalog.Move("light1") with { Power = 1000 });
            await WaitUntil(() => demo.Screen == "result", "challenge telemetry wave result");
            lines = System.IO.File.ReadAllLines(telemetryPath);
            Require(lines.Length == 3, "Challenge wave should append one record");
            using (var doc = JsonDocument.Parse(lines[2]))
            {
                var r = doc.RootElement;
                Require(r.GetProperty("sequence").GetInt64() == 3 && r.GetProperty("mode").GetString() == "challenge" &&
                    r.GetProperty("difficulty").GetString() == "standard" && r.GetProperty("wave_id").GetString() == "a1" &&
                    r.GetProperty("opponent_ids")[0].GetString() == "quick" && r.GetProperty("level").GetInt32() == 10 &&
                    r.GetProperty("equipment").GetProperty("weapon").GetString() == "wraps" &&
                    r.GetProperty("result").GetString() == "won" &&
                    r.GetProperty("challenge_attempt_id").GetString() == attemptId &&
                    r.GetProperty("wave_index").GetInt32() == 0, "Challenge wave fields wrong: " + lines[2]);
            }
            await Frames(8);
            Require(System.IO.File.ReadAllLines(telemetryPath).Length == 3, "Challenge wave telemetry duplicated");
            demo.GetNode<Button>("Result/Panel/Scroll/Content/Continue").EmitSignal(Button.SignalName.Pressed);
            await Frames(3);
            Require(demo.Screen == "fight" && demo.Match!.Wave.Id == "a2", "Challenge continue fixture failed");
            demo.PauseCombat();
            await Frames(2);
            demo.ReturnToPreparation();
            await Frames(3);
            Require(demo.Screen == "prepare" && demo.ChallengeRecord == null, "Challenge abort fixture failed");
            lines = System.IO.File.ReadAllLines(telemetryPath);
            Require(lines.Length == 4, "Challenge abort should append one record");
            using (var doc = JsonDocument.Parse(lines[3]))
            {
                var r = doc.RootElement;
                Require(r.GetProperty("sequence").GetInt64() == 4 && r.GetProperty("mode").GetString() == "challenge" &&
                    r.GetProperty("wave_id").GetString() == "a2" && r.GetProperty("result").GetString() == "abandoned" &&
                    r.GetProperty("challenge_attempt_id").GetString() == attemptId &&
                    r.GetProperty("wave_index").GetInt32() == 1 &&
                    r.GetProperty("level").GetInt32() == 10, "Challenge abort fields wrong: " + lines[3]);
            }
            await Frames(5);
            Require(System.IO.File.ReadAllLines(telemetryPath).Length == 4, "Challenge abort telemetry duplicated");
            demo.Free();
            await Frames(3);

            session.NewGame();
            session.AdvanceClock(65);
            Require(session.TryDispatch(new("invitation.meeting_complete", "meeting", "invitation-1")).Applied, "Telemetry story fixture could not start");
            var main = GD.Load<PackedScene>("res://scenes/Main.tscn").Instantiate<MainView>();
            AddChild(main);
            await Frames(3);
            Require(main.ChangeWorld("convenience_street", new(800, 540)), "Telemetry street fixture failed");
            await Frames(3);
            Require(session.SaveCheckpoint().Success, "Telemetry street checkpoint failed");
            var hey = main.World.GetTarget("hey")!;
            Require(hey.TryInteract(session), "Telemetry hey interaction failed");
            await Finish(main);
            await Choose(main, 2);
            await Finish(main);
            Require(hey.TryInteract(session), "Telemetry hey reinteraction failed");
            await Choose(main, 3);
            await Finish(main);
            var spar = main.GetNodeOrNull<CombatDemo>("StorySpar");
            Require(spar?.Match?.Wave.Id == "a1", "Telemetry story spar missing");
            var storyMatch = spar!.Match!;
            storyMatch.Enemies[0].ReceiveHit(storyMatch.Player, spar.Catalog.Move("light1") with { Power = 100 });
            await Frames(6);
            await Finish(main);
            Require(main.GetNodeOrNull<CombatDemo>("StorySpar") == null, "Telemetry story spar did not end");
            lines = System.IO.File.ReadAllLines(telemetryPath);
            Require(lines.Length == 5, "Story spar should append one record");
            using (var doc = JsonDocument.Parse(lines[4]))
            {
                var r = doc.RootElement;
                Require(r.GetProperty("sequence").GetInt64() == 5 && r.GetProperty("mode").GetString() == "story_spar" &&
                    r.GetProperty("difficulty").GetString() == "standard" && r.GetProperty("wave_id").GetString() == "a1" &&
                    r.GetProperty("opponent_ids")[0].GetString() == "quick" && r.GetProperty("level").GetInt32() == 10 &&
                    r.GetProperty("result").GetString() == "won" &&
                    r.GetProperty("playthrough_id").GetString() == session.Snapshot.PlaythroughId,
                    "Story spar telemetry fields wrong: " + lines[4]);
            }
            await Frames(5);
            Require(System.IO.File.ReadAllLines(telemetryPath).Length == 5, "Story spar telemetry duplicated");
            var settings = main.Settings;
            settings.Open();
            await Frames(2);
            var settingsMessage = settings.GetNode<Label>("Panel/Scroll/Content/CombatMessage");
            var recordToggle = settings.GetNode<CheckButton>("Panel/Scroll/Content/RecordEvents");
            Require(recordToggle.ButtonPressed, "Settings did not reflect enabled recording");
            recordToggle.SetPressedNoSignal(false);
            recordToggle.EmitSignal(BaseButton.SignalName.Toggled, false);
            await Frames(2);
            Require(!session.Options.RecordEventsEnabled && !session.Telemetry.Enabled && !session.Recorder.Enabled,
                "Settings toggle did not disable behavior and combat recording");
            recordToggle.SetPressedNoSignal(true);
            recordToggle.EmitSignal(BaseButton.SignalName.Toggled, true);
            await Frames(2);
            Require(session.Options.RecordEventsEnabled && session.Telemetry.Enabled && session.Recorder.Enabled,
                "Settings toggle did not re-enable behavior and combat recording");
            var exports = System.IO.Path.Combine(session.SaveDirectory, "exports");
            var telemetryCopy = System.IO.File.ReadAllLines(telemetryPath);
            settings.GetNode<Button>("Panel/Scroll/Content/CombatExportButton").EmitSignal(Button.SignalName.Pressed);
            await Frames(2);
            const string exportedPrefix = "已导出到：";
            Require(settingsMessage.Text.StartsWith(exportedPrefix, StringComparison.Ordinal), "Combat export did not report path: " + settingsMessage.Text);
            var exportedPath = settingsMessage.Text[exportedPrefix.Length..];
            Require(exportedPath.StartsWith(exports, StringComparison.Ordinal) &&
                System.IO.Path.GetFileName(exportedPath).StartsWith("combat-telemetry-", StringComparison.Ordinal) &&
                exportedPath.EndsWith(".jsonl", StringComparison.Ordinal) && System.IO.File.Exists(exportedPath) &&
                System.IO.File.ReadAllLines(exportedPath).SequenceEqual(telemetryCopy),
                "Combat export content or path wrong: " + exportedPath);
            settings.GetNode<Button>("Panel/Scroll/Content/CombatClearButton").EmitSignal(Button.SignalName.Pressed);
            await Frames(2);
            Require(settingsMessage.Text == "战斗遥测已清空，存档未改变。" && System.IO.File.ReadAllLines(telemetryPath).Length == 0,
                "Combat clear failed: " + settingsMessage.Text);
            var exportCount = System.IO.Directory.GetFiles(exports).Length;
            settings.GetNode<Button>("Panel/Scroll/Content/CombatExportButton").EmitSignal(Button.SignalName.Pressed);
            await Frames(2);
            Require(settingsMessage.Text == "暂无战斗记录可导出。" && System.IO.Directory.GetFiles(exports).Length == exportCount,
                "Empty combat export created a file");
            Require(System.IO.File.ReadAllLines(telemetryPath).Length == 0, "Empty combat export rewrote source");
            settings.GetNode<Button>("Panel/Scroll/Content/CloseButton").EmitSignal(Button.SignalName.Pressed);
            await Frames(2);
            Require(!settings.IsOpen && session.Telemetry.Enabled, "Combat telemetry settings did not close cleanly");
            GD.Print("COMBAT_TELEMETRY_SETTINGS_PASS Toggle Export Clear EmptyExport");
            main.Free();
            await Frames(3);
            GD.Print("COMBAT_TELEMETRY_PASS Practice Challenge StorySpar");
        }
        finally
        {
            session.SetOptions(oldOptions, false);
        }
    }
}
