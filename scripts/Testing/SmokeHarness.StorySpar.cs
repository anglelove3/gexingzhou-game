using Godot;
using GeXingzhou.Domain;

public partial class SmokeHarness
{
    private async Task StorySparChecks()
    {
        var session = GetNode<GameSession>("/root/GameSession");
        if (OS.GetCmdlineUserArgs().Contains("--combat-font=32"))
            session.SetOptions(session.Options with { SubtitleSize = 32, ReducedMotion = true }, false);
        session.NewGame();
        session.AdvanceClock(65);
        Require(session.TryDispatch(new("invitation.meeting_complete", "meeting", "invitation-1")).Applied, "Could not start a normal candy delivery");
        var main = GD.Load<PackedScene>("res://scenes/Main.tscn").Instantiate<MainView>();
        AddChild(main);
        await Frames(3);
        Require(main.ChangeWorld("convenience_street", new(800, 540)), "Could not enter the street safely");
        await Frames(3);
        Require(session.SaveCheckpoint().Success, "Could not seed the original street checkpoint");
        var catalog = CombatCatalog.Parse(Godot.FileAccess.GetFileAsString("res://content/combat/combat.json"));
        var combatDirectory = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(session.SaveDirectory)!, "combat-v1");
        var combatSaves = new CombatRepository(combatDirectory, catalog);
        Require(combatSaves.Save(CombatProgress.New(catalog).Reward("a1", catalog)).Success, "Could not seed independent combat growth");
        var combatSave = System.IO.Path.Combine(combatDirectory, "save.json");
        var combatBefore = System.IO.File.ReadAllBytes(combatSave);
        var hey = main.World.GetTarget("hey")!;
        Require(hey.TryInteract(session), "Could not open the original delivery");
        await Finish(main);
        Require(session.Snapshot.Stage == SliceStage.CandyHeyDelivered && session.Snapshot.CandyCount == 0, "Delivery must finish first");
        var choices = main.Choices.GetNode<VBoxContainer>("Panel/Content/Options");
        Require(choices.GetChildCount() == 4 && choices.GetNode<Button>("Option4").Text == "试两招", "The optional sparring choice is missing");
        await Capture("story-spar-choice");
        await Choose(main, 2);
        await Finish(main);
        Require(main.GetNodeOrNull<CombatDemo>("StorySpar") == null, "Going straight to the soup shop must skip the spar");
        Require(hey.TryInteract(session), "Could not reopen the spar invitation");
        await Choose(main, 3);
        KeyPress(Key.Escape);
        await Frames(3);
        Require(main.GetNodeOrNull<CombatDemo>("StorySpar") == null && session.Flow == FlowState.Field,
            "Cancelling the invitation must keep the player in the street");

        foreach (var outcome in new[] { "skip", "win", "loss", "timeout" })
        {
            var fieldPosition = main.World.Player.Position;
            var before = session.Snapshot;
            Require(hey.TryInteract(session), "Could not reopen the street conversation");
            await Choose(main, 3);
            await Finish(main);
            var spar = main.GetNodeOrNull<CombatDemo>("StorySpar");
            Require(spar?.Match?.Wave.Id == "a1" && spar.Match.Enemies.Count == 1, "Sparring must enter one fixed opponent");
            var bout = spar!.Match!;
            Require(spar.Progress.Experience == 50 && !main.World.Player.Visible, "Sparring must use shared stats with a single visible player");
            KeyPress(Key.J);
            await Frames(4);
            Require(bout.Statistics.LightAttacks == 1 && !main.Journal.IsOpen, "J must reach the spar without opening the street journal");
            if (outcome == "skip")
            {
                bout.Enemies[0].Cooldown = 900;
                await WaitUntil(() => bout.Player.CanAct, "story spar hand-off from J to K");
                KeyPress(Key.K);
                await WaitUntil(() => bout.Player.Attack?.Id == "light3", "K during the optional story spar");
            }
            KeyPress(Key.F5);
            await Frames(2);
            Require(session.ManualSaves.Load().Status == LoadStatus.NotFound, "Sparring must not replace a manual story slot");
            await Capture("story-spar-play");
            var move = spar.Catalog.Move("light1") with { Power = 100 };
            if (outcome == "skip") KeyPress(Key.Escape);
            else if (outcome == "win") bout.Enemies[0].ReceiveHit(bout.Player, move);
            else if (outcome == "loss") bout.Player.ReceiveHit(bout.Enemies[0], move);
            else
            {
                bout.Enemies[0].Cooldown = 900;
                await Frames(750);
            }
            await Frames(6);
            await Finish(main);
            Require(main.GetNodeOrNull<CombatDemo>("StorySpar") == null && main.World.Player.Visible &&
                main.World.Player.Position == fieldPosition && session.Flow == FlowState.Field,
                "Ending the spar must restore the same street position and input");
            Require(session.Snapshot.Stage == before.Stage && session.Snapshot.CandyCount == before.CandyCount &&
                session.Snapshot.CompletedActions.SetEquals(before.CompletedActions), "The spar must not change story progress");
            Require(spar.Progress.Experience == 50, "Story spar must use the shared practice experience");
        }
        var bouts = session.Snapshot.Bouts!;
        Require(bouts.Count == 4, "Story spar must record one bout per fight");
        Require(bouts.Select(b => b.Id).SequenceEqual(new[] { "bout-1", "bout-2", "bout-3", "bout-4" }), "Bout ids must be sequential");
        Require(bouts.All(b => b.Mode == "story_spar" && b.OpponentId == "quick" && b.WaveId == "a1" && b.WeaponId == "wraps" && !b.GrowthCredited),
            "Story spar bout fields wrong");
        Require(bouts[0].Result == CombatResult.Running && bouts[1].Result == CombatResult.Won &&
            bouts[2].Result == CombatResult.Lost && bouts[3].Result == CombatResult.Running, "Story spar results wrong");
        Require(bouts.All(b => b.Hits >= 0 && b.Attacks >= 0 && b.Seconds >= 0 && b.Health >= 0), "Story spar bout numbers out of range");
        Require(session.Saves.Load().Snapshot!.Bouts!.Count == 4, "Story checkpoint must persist the bouts");
        Require(System.IO.File.ReadAllBytes(combatSave).SequenceEqual(combatBefore), "Story spar changed independent combat save bytes");
        Require(session.Saves.Load().Snapshot is { Stage: SliceStage.CandyHeyDelivered, SceneId: "convenience_street" },
            "The story checkpoint must remain safe after returning");
        main = await Restart(main);
        Require(main.World.SceneId == "convenience_street" && main.GetNodeOrNull<CombatDemo>("StorySpar") == null,
            "Reload must restore the street after a completed spar");
        Require(main.ChangeWorld("soup_shop", new(400, 430)), "Could not continue to the soup shop");
        Require(session.Snapshot.Stage == SliceStage.CandyHeyDelivered, "Sparring must retain the soup meeting stage");
        main.Free();
        await Frames(3);
    }
}
