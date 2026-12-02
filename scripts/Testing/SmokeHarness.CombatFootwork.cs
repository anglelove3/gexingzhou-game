using Godot;
using GeXingzhou.Domain;
using System.Reflection;

public partial class SmokeHarness
{
    private async Task CombatFootworkChecks()
    {
        var session = GetNode<GameSession>("/root/GameSession");
        var options = session.Options;
        if (OS.GetCmdlineUserArgs().Contains("--combat-font=32"))
            session.SetOptions(options with { SubtitleSize = 32, ReducedMotion = true }, false);
        var scene = GD.Load<PackedScene>("res://scenes/combat/CombatDemo.tscn");
        var demo = scene.Instantiate<CombatDemo>();
        AddChild(demo);
        await Frames(4);
        var selectPose = typeof(CombatArena).GetMethod("FootworkPose", BindingFlags.Static | BindingFlags.NonPublic)
            ?.CreateDelegate<Func<CombatFighter, int?>>()
            ?? throw new InvalidOperationException("Footwork pose selector missing");

        async Task Until(Func<bool> predicate, string label)
        {
            for (var frame = 0; frame < 80 && !predicate(); frame++)
                await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
            Require(predicate(), "Footwork did not reach " + label);
        }

        void SetPhysicalKey(Key key, bool pressed) => Input.ParseInputEvent(new InputEventKey
            { PhysicalKeycode = key, Keycode = key, Pressed = pressed });

        Require(demo.StartWave(), "Can start separate kick fixture");
        var solo = demo.Match!;
        solo.Enemies[0].Cooldown = 900;
        SetPhysicalKey(Key.S, true);
        KeyPress(Key.K);
        SetPhysicalKey(Key.S, false);
        await Until(() => solo.Player.State == CombatState.Attack && solo.Player.Attack?.Id == "light3", "standalone K while holding S");
        Require(solo.Player.Stamina == 82 && selectPose(solo.Player) == 4, "Standalone K must start with the front kick pose and cost");
        demo.ReturnToPreparation();
        await Frames(3);
        Require(demo.StartWave(), "Can start separate heavy fixture");
        var heavy = demo.Match!;
        heavy.Enemies[0].Cooldown = 900;
        KeyPress(Key.U);
        await Until(() => heavy.Player.State == CombatState.Attack && heavy.Player.Attack?.Id == "heavy", "tapped U");
        demo.ReturnToPreparation();
        await Frames(3);

        foreach (var (sweep, earlyFrames) in new[] { (false, 0), (true, 0), (true, 4) })
        {
            demo.GetNode<Button>("Prepare/Footer/Content/Actions/Start").EmitSignal(Button.SignalName.Pressed);
            Require(demo.Screen == "fight" && demo.Match?.Wave.Footwork == true, "First wave must open footwork through normal Start");
            var match = demo.Match!;
            var opponent = match.Enemies.Single();
            Require(opponent.Name == "快拳手", "First wave opponent changed");
            if (!sweep)
            {
                await Frames(3);
                var hint = demo.GetNode<Label>("Hud/Wave");
                Require(hint.IsVisibleInTree() && hint.Text.Contains(match.Wave.Hint, StringComparison.Ordinal) &&
                    hint.Text.Contains("扫倒后先横移，快拳手再起手时继续走位。", StringComparison.Ordinal),
                    "First wave HUD must show positioning guidance with its split controls");
                Require(hint.GetLineCount() == hint.GetVisibleLineCount() &&
                    demo.GetGlobalRect().Encloses(hint.GetGlobalRect()) &&
                    !hint.GetGlobalRect().Intersects(demo.GetNode<Control>("Hud/Top").GetGlobalRect()),
                    "First wave positioning guidance must fit beside the combat HUD");
                await Capture("footwork-positioning-hint");
            }
            opponent.X = match.Player.X + 27; opponent.Y = match.Player.Y; opponent.Cooldown = 900;
            KeyPress(Key.J);
            await Until(() => match.Player.Attack?.Id == "light1" && match.HitStopped, "jab impact");
            KeyPress(Key.J);
            if (earlyFrames > 0)
            {
                await Until(() => match.Player.Attack is { Id: "light2" } attack &&
                    match.Player.AttackFrame == attack.Startup - earlyFrames, "four frames before turning punch contact");
                Require(!match.SweepCanBuffer, "Early K must arrive before hit confirmation");
            }
            else
            {
                await Until(() => match.Player.Attack?.Id == "light2" && match.SweepCanBuffer, "turning punch and K prompt");
                if (!sweep) await Capture("footwork-hook");
            }
            var down = earlyFrames > 0 ? Key.Down : Key.S;
            if (sweep) SetPhysicalKey(down, true);
            KeyPress(Key.K);
            if (sweep) SetPhysicalKey(down, false);
            var id = sweep ? "sweep" : "light3";
            var readyPose = sweep ? 7 : 4;
            await Until(() => match.Player.Attack?.Id == id, id + " startup");
            Require(match.Player.AttackFrame <= 1, id + " startup sample missed first frames");
            Require(selectPose(match.Player) == readyPose,
                id + " must use its own preparation pose as soon as the linked attack starts");
            await Capture("footwork-" + id + "-startup");
            await Until(() => match.Player.Attack?.Id == id && match.HitStopped, id + " impact");
            Require(match.Player.AttackFrame == match.Player.Attack!.Startup &&
                selectPose(match.Player) == (sweep ? 6 : 5),
                id + " contact pose must match the first hit frame");
            Require(match.Player.Stamina == (sweep ? 52 : 58), "Displayed branch deducted wrong stamina");
            Require(sweep ? opponent.State == CombatState.Down : opponent.State == CombatState.Hurt, "Branches must produce different target states");
            if (sweep) await Capture("footwork-sweep");
            else await Capture("footwork-kick");
            await Until(() => match.Player.Attack is { } move && move.Id == id &&
                match.Player.AttackFrame == move.Startup + move.Active,
                id + " recovery");
            Require(selectPose(match.Player) == readyPose,
                id + " must return through its preparation pose on recovery");
            demo.ReturnToPreparation();
            await Frames(3);
        }
        demo.Free();
        await Frames(3);
        session.SetOptions(options, false);
        GD.Print("COMBAT_FOOTWORK_PASS NormalStart PositioningHint QuickOpponent KeyboardEarlyJ FourFrameEarlyDownK HitConfirmedDownK Stamina SeparateHitStates StartupContactRecoveryPoses");
    }
}
