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
        var finish = new[] { "exit", "guard", "counter", "late", "far", "loss" };
        foreach (var ending in finish)
        {
            await Frames(20);
            KeyPress(Key.E);
            await Frames(3);
            await Choose(main, 0);
            Require(main.Dialogue.IsOpen, $"E must open the street duel introduction ({ending}, {session.Flow}, {main.World.Interactions.SelectedId})");
            await Finish(main);
            var duel = main.GetNodeOrNull<CombatDemo>("StreetDuel");
            Require(duel?.Match is { Wave.Id: "a1" } && !main.World.Player.Visible, "The street duel did not start one opponent");
            var match = duel!.Match!;
            var opponent = match.Enemies.Single();
            var hint = duel.GetNode<Label>("Hud/Wave");
            var feedback = main.Dialogue.GetNode<Label>("Panel/Content/Body/Text");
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
                Input.ParseInputEvent(new InputEventKey { PhysicalKeycode = Key.L, Pressed = true });
                await Frames(8);
                Require(!hint.Text.Contains("按 J"), "Holding guard without contact must not offer a counter");
                Input.ParseInputEvent(new InputEventKey { PhysicalKeycode = Key.L, Pressed = false });
                KeyPress(Key.Escape);
            }
            else if (ending is "guard" or "counter" or "late" or "far")
            {
                if (ending == "counter")
                {
                    Input.ParseInputEvent(new InputEventKey { PhysicalKeycode = Key.D, Pressed = true });
                    for (int i = 0; i < 22 && opponent.X - match.Player.X > 31; i++) await Frames();
                    Input.ParseInputEvent(new InputEventKey { PhysicalKeycode = Key.D, Pressed = false });
                    Require(opponent.X - match.Player.X is > 0 and <= 34, "Normal approach must close to counter distance");
                }
                else
                {
                    opponent.X = match.Player.X + (ending == "far" ? 110 : 25);
                    opponent.Y = match.Player.Y;
                    opponent.Facing = -1;
                    opponent.Cooldown = 900;
                    Require(opponent.TryAttack(duel.Catalog.Move("light1") with { Startup = 7, Reach = 180 }),
                        "Could not start an opponent move for a genuine block");
                }
                Input.ParseInputEvent(new InputEventKey { PhysicalKeycode = Key.L, Pressed = true });
                if (ending == "counter")
                {
                    for (int i = 0; i < 65 && !hint.Text.Contains("松开 L"); i++) await Frames();
                }
                else await Frames(16);
                Require(match.Statistics.Blocks > 0, "L did not produce an effective block");
                if (ending == "far")
                    Require(!hint.Text.Contains("按 J"), "An out-of-range block must not offer a punch");
                else
                {
                    Require(hint.Text.Contains("松开 L，按 J 还拳"), "A blocked attack in recovery must offer a counter");
                    await Capture("street-duel-counter-prompt");
                }
                if (ending == "late")
                {
                    await Frames(62);
                    Require(!hint.Text.Contains("按 J"), "The counter prompt must expire at the end of recovery");
                    opponent.X = match.Player.X + 22;
                    opponent.Y = match.Player.Y;
                }
                Input.ParseInputEvent(new InputEventKey { PhysicalKeycode = Key.L, Pressed = false });
                if (ending is "counter" or "late")
                {
                    await Frames(2);
                    if (ending == "counter")
                        Require(hint.Text.Contains("按 J 还拳") && !hint.Text.Contains("松开 L"), "The prompt must reflect released guard");
                    var health = opponent.Health;
                    KeyPress(Key.J);
                    await Frames(18);
                    Require(opponent.Health < health, "The J input must actually hit the opponent");
                    KeyPress(Key.Escape);
                }
                else opponent.ReceiveHit(match.Player, duel.Catalog.Move("light1") with { Power = 100 });
            }
            else
            {
                opponent.X = match.Player.X + 25;
                opponent.Y = match.Player.Y;
                opponent.Facing = -1;
                Require(opponent.TryAttack(duel.Catalog.Move("light1") with { Startup = 6 }), "Could not start an unguarded hit");
                await Frames(16);
                Require(match.Statistics.HitsTaken > 0 && !hint.Text.Contains("按 J"), "Getting hit must not offer a counter");
                match.Player.ReceiveHit(opponent, duel.Catalog.Move("light1") with { Power = 100 });
            }
            await Frames(5);
            Require(waitingOpponent.IsVisibleInTree(), "The quick fighter must return for the closing dialogue");
            if (ending == "guard")
            {
                Require(feedback.Text.Contains("格挡") && !feedback.Text.Contains("还拳"), "The reaction must acknowledge the block alone");
                await Capture("street-duel-feedback");
            }
            if (ending == "counter")
            {
                Require(feedback.Text.Contains("还拳"), "A timely counter that hits must affect the closing dialogue even when leaving with Escape");
                await Capture("street-duel-counter-feedback");
            }
            if (ending == "late")
                Require(!feedback.Text.Contains("还拳"), "An unrelated punch after recovery must not be credited as a counter");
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
