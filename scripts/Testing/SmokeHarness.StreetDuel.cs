using Godot;
using GeXingzhou.Domain;

public partial class SmokeHarness
{
    private async Task StreetDuelChecks()
    {
        var session = GetNode<GameSession>("/root/GameSession");
        session.SetOptions(session.Options with { TextSpeed = 0,
            SubtitleSize = OS.GetCmdlineUserArgs().Contains("--combat-font=32") ? 32 : session.Options.SubtitleSize }, false);
        session.NewGame();
        var main = GD.Load<PackedScene>("res://scenes/Main.tscn").Instantiate<MainView>();
        AddChild(main);
        await Frames(3);
        Require(main.ChangeWorld("convenience_street", new(550, 520)), "Could not enter the street fixture");
        var target = main.World.GetTarget("street-duel");
        Require(target is { IsActive: false, Visible: false }, "The street opponent must stay hidden before the ending");
        Require(session.Restore(JournalCompletedSnapshot(session.Options) with
        {
            SceneId = "convenience_street", PlayerPosition = new(550, 520)
        }).Success, "Could not restore the completed story");
        Require(session.SaveCheckpoint().Success, "Could not seed the completed street checkpoint");
        var savePath = System.IO.Path.Combine(session.SaveDirectory, "save.json");
        var savedBytes = System.IO.File.ReadAllBytes(savePath);
        await Frames(3);
        Require(main.World.Interactions.SelectedId == "street-duel", "The unlocked spot must have normal E interaction");
        var waitingOpponent = target!.GetNode<Sprite2D>("Artwork");
        Require(waitingOpponent.IsVisibleInTree(), "The quick fighter must be visible at the invitation");
        await Capture("street-duel-entry");
        var finish = new[] { "exit", "guard", "loss" };
        foreach (var ending in finish)
        {
            await Frames(20);
            KeyPress(Key.E);
            await Frames(3);
            Require(main.Dialogue.IsOpen, $"E must open the street duel introduction ({ending}, {session.Flow}, {main.World.Interactions.SelectedId})");
            await Finish(main);
            var duel = main.GetNodeOrNull<CombatDemo>("StreetDuel");
            Require(duel?.Match is { Wave.Id: "a1" } && !main.World.Player.Visible, "The street duel did not start one opponent");
            var match = duel!.Match!;
            var opponent = match.Enemies.Single();
            var approachDistance = match.TickCount * opponent.Stats.MoveSpeed / 60;
            Require(waitingOpponent.GlobalPosition.DistanceTo(new Vector2((float)opponent.X, (float)opponent.Y)) <= 1 + approachDistance,
                "The combat opponent must start where the field opponent waits before advancing");
            Require(NavigationGeometry.CanStand(main.World.Navigation, new((float)match.Player.X, (float)match.Player.Y)) &&
                NavigationGeometry.CanStand(main.World.Navigation, new((float)opponent.X, (float)opponent.Y)),
                "Both fighters must spawn on walkable street ground");
            if (ending == "exit")
            {
                await Frames(14);
                Require(!waitingOpponent.IsVisibleInTree(), "The field opponent must be hidden while his combat sprite is active");
                await Capture("street-duel-fight");
                opponent.Cooldown = 900;
                Input.ParseInputEvent(new InputEventKey { PhysicalKeycode = Key.W, Pressed = true });
                await Frames(100);
                Input.ParseInputEvent(new InputEventKey { PhysicalKeycode = Key.W, Pressed = false });
                Require(match.Player.Y is >= 448 and <= 480 && duel.Screen == "fight",
                    "Holding W must stop at the street boundary while the full bout remains active");
                KeyPress(Key.Escape);
            }
            else if (ending == "guard")
            {
                opponent.X = match.Player.X + 25;
                opponent.Y = match.Player.Y;
                opponent.Facing = -1;
                Require(opponent.TryAttack(duel.Catalog.Move("light1") with { Startup = 7 }), "Could not start a genuine block fixture");
                Input.ParseInputEvent(new InputEventKey { PhysicalKeycode = Key.L, Pressed = true });
                await Frames(14);
                Input.ParseInputEvent(new InputEventKey { PhysicalKeycode = Key.L, Pressed = false });
                Require(match.Statistics.Blocks > 0, "L did not produce an effective block");
                opponent.ReceiveHit(match.Player, duel.Catalog.Move("light1") with { Power = 100 });
            }
            else match.Player.ReceiveHit(opponent, duel.Catalog.Move("light1") with { Power = 100 });
            await Frames(5);
            Require(waitingOpponent.IsVisibleInTree(), "The quick fighter must return for the closing dialogue");
            if (ending == "guard")
            {
                Require(main.Dialogue.GetNode<Label>("Panel/Content/Body/Text").Text.Contains("格挡"), "The reaction must acknowledge the real block");
                await Capture("street-duel-feedback");
            }
            await Finish(main);
            Require(main.GetNodeOrNull<CombatDemo>("StreetDuel") == null && main.World.Player.Position == new Vector2(550, 520) &&
                session.Snapshot.Stage == SliceStage.SliceComplete && session.Flow == FlowState.Field, "The duel did not restore position and completed story");
            await Frames(3);
        }
        Require(savedBytes.SequenceEqual(System.IO.File.ReadAllBytes(savePath)), "Street practice changed the story checkpoint");
        main = await Restart(main);
        Require(main.World.GetTarget("street-duel") is { IsActive: true } && main.GetNodeOrNull<CombatDemo>("StreetDuel") == null,
            "Completed story must reload with a fresh street practice spot");
        main.Free();
        await Frames(2);
    }
}
