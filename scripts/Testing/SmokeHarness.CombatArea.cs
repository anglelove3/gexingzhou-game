using Godot;
using GeXingzhou.Domain;
using System.Reflection;

public partial class SmokeHarness
{
    private const string AreaTimingAdvice = "两人快靠拢时提前按 Q 回身横扫，留意对手起手。";
    private const string FifthWaveAreaAdvice = "聚拢时 Q 回身横扫 · 贴身 E 踏地震步 · 正面 R 推掌开路。遇到正面格挡可蓄力 U。";
    private const string FifthWaveAreaCount = "横扫多目标次数（≥2）";

    private async Task CombatAreaChecks()
    {
        var session = GetNode<GameSession>("/root/GameSession");
        var options = session.Options;
        if (OS.GetCmdlineUserArgs().Contains("--combat-font=32"))
            session.SetOptions(options with { SubtitleSize = 32, ReducedMotion = true }, false);

        const string prefix = "--test-save-root=";
        var root = OS.GetCmdlineUserArgs().First(a => a.StartsWith(prefix, StringComparison.Ordinal))[prefix.Length..];
        Require(root.StartsWith("res://test-output/", StringComparison.Ordinal) && !root.Contains(".."), "Unsafe area fixture save root");
        var catalog = CombatCatalog.Parse(Godot.FileAccess.GetFileAsString("res://content/combat/combat.json"));
        var progress = catalog.Waves.Take(3).Aggregate(CombatProgress.New(catalog), (p, wave) => p.Reward(wave.Id, catalog));
        var repository = new CombatRepository(ProjectSettings.GlobalizePath(root + "/combat-v1"), catalog);
        Require(repository.Save(progress).Success, "Could not seed fourth-wave progress");

        var demo = GD.Load<PackedScene>("res://scenes/combat/CombatDemo.tscn").Instantiate<CombatDemo>();
        AddChild(demo);
        await Frames(3);
        var preparationHint = demo.GetNode<Label>("Prepare/Panel/Scroll/Content/WaveHint");
        Require(preparationHint.IsVisibleInTree() && preparationHint.Text.Contains(AreaTimingAdvice, StringComparison.Ordinal) &&
            preparationHint.Text.Contains("轻击与正踢有效命中偶尔暴击。", StringComparison.Ordinal) &&
            preparationHint.Text.Contains("横移让快拳手挡在前，游走手会停步绕侧。", StringComparison.Ordinal),
            "Fourth-wave preparation must teach when to anticipate with Q");
        Require(preparationHint.GetLineCount() == preparationHint.GetVisibleLineCount(), "Fourth-wave preparation hint was clipped");
        await Capture("area-timing-prepare");
        var start = demo.GetNode<Button>("Prepare/Footer/Content/Actions/Start");
        var action = demo.GetNode<Label>("Hud/Top/Content/Action");
        var arena = demo.GetNode<CombatArena>("Arena");
        var audio = demo.GetNode<AudioDirector>("Audio");
        var audioSlots = audio.GetNode("Effects").GetChildren().OfType<AudioStreamPlayer>().ToArray();
        var numberFont = GD.Load<Font>("res://assets/fonts/SourceHanSerifSC-SemiBold.otf");
        (CombatEvent Event, float OffsetX)[] ReadPopups() =>
            ((System.Collections.IEnumerable)DiagnosticField(arena, "floating")!).Cast<object>()
                .Select(hit => ((CombatEvent)hit.GetType().GetField("Event")!.GetValue(hit)!,
                    (float?)hit.GetType().GetField("OffsetX")?.GetValue(hit) ?? 0)).ToArray();
        int DoubleHitPopups() => ReadPopups().Count(hit => hit.Event.Kind == "area-double-hit");
        (CombatEvent Event, float OffsetX)[] SweepNumbers() => ReadPopups()
            .Where(hit => hit.Event.MoveId == CombatMove.AreaSkillId && hit.Event.TargetId.Length > 0)
            .OrderBy(hit => hit.Event.X).ToArray();
        var readNameplates = typeof(CombatArena).GetMethod("GetFourthWaveNameplateOffsets", BindingFlags.Instance | BindingFlags.NonPublic)
            ?.CreateDelegate<Func<(float Quick, float Roamer)>>(arena) ?? (() => default);
        void RequireNameplateSpacing(CombatFighter quick, CombatFighter roamer)
        {
            var (quickOffset, roamerOffset) = readNameplates();
            var left = quick.X + quickOffset;
            var right = roamer.X + roamerOffset;
            Require(quickOffset < 0 && roamerOffset > 0 && right - left >= 85.9 &&
                left - 39 >= 0 && right + 39 <= 1280, "Close opponent nameplates must fit side by side in target order");
        }
        void RequireSeparatedSweepNumbers()
        {
            var numbers = SweepNumbers();
            Require(numbers.Length == 2 && numbers[0].Event.TargetId != numbers[1].Event.TargetId,
                "Each sweep number must remain linked to its original target");
            var left = numbers[0];
            var right = numbers[1];
            var leftText = left.Event.Kind == "block" ? "格挡 " + left.Event.Damage : left.Event.Damage.ToString();
            var gap = right.Event.X + right.OffsetX - left.Event.X - left.OffsetX -
                numberFont.GetStringSize(leftText, fontSize: 20).X;
            Require(left.OffsetX < 0 && right.OffsetX > 0 && gap >= 7.9,
                "Close sweep numbers must keep a gap in target order");
        }
        var selectPose = typeof(CombatArena).GetMethod("FootworkPose", BindingFlags.Static | BindingFlags.NonPublic)
            ?.CreateDelegate<Func<CombatFighter, int?>>()
            ?? throw new InvalidOperationException("Footwork pose selector missing");

        async Task Until(Func<bool> reached, string phase)
        {
            for (var i = 0; i < 80 && !reached(); i++)
            {
                await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
                if (demo.Screen == "pause" && session.ApplicationFocused) demo.ResumeCombat();
            }
            Require(reached(), "Q did not reach " + phase);
        }

        for (var targets = 0; targets <= 2; targets++)
        {
            start.GrabFocus();
            KeyPress(Key.Enter);
            await Frames(3);
            Require(demo.Screen == "fight" && demo.Match?.Wave.Id == "b2", "Fourth wave did not start with the saved progress");
            var match = demo.Match!;
            Require(action.Text.Contains("Q就绪", StringComparison.Ordinal), "Fourth wave HUD did not show a ready skill");
            if (targets == 0)
            {
                var hint = demo.GetNode<Label>("Hud/Wave");
                Require(hint.IsVisibleInTree() && hint.Text == $"{match.Wave.Name}\n{preparationHint.Text}",
                    "Fourth-wave HUD and preparation must show the same timing advice");
                Require(hint.GetLineCount() == hint.GetVisibleLineCount() &&
                    demo.GetGlobalRect().Encloses(hint.GetGlobalRect()) &&
                    !hint.GetGlobalRect().Intersects(demo.GetNode<Control>("Hud/Top").GetGlobalRect()),
                    "Fourth-wave HUD timing hint must fit beside the combat HUD");
                await Capture("area-timing-hud");
            }
            for (var i = 0; i < match.Enemies.Count; i++)
            {
                var e = match.Enemies[i];
                e.X = match.Player.X + (i >= targets ? 300 : targets == 2 ? (i == 0 ? 40 : 33) : -42);
                e.Y = match.Player.Y + (i == 0 ? -4 : 6);
                e.Cooldown = 900;
            }
            if (targets == 2)
            {
                var roamer = match.Enemies[0];
                var quick = match.Enemies[1];
                var (quickX, quickY, roamerX, roamerY) = (quick.X, quick.Y, roamer.X, roamer.Y);
                foreach (var left in new[] { 92d, 1186d })
                {
                    quick.X = left; roamer.X = left + 2;
                    quick.Y = roamer.Y = 390;
                    RequireNameplateSpacing(quick, roamer);
                }
                roamer.X = 1000; quick.X = 800;
                Require(readNameplates() == default, "Horizontally separated opponents must keep their normal labels");
                roamer.X = quick.X; roamer.Y = quick.Y + 60;
                Require(readNameplates() == default, "Opponents far apart in depth must keep their normal labels");
                (quick.X, quick.Y, roamer.X, roamer.Y) = (quickX, quickY, roamerX, roamerY);
            }

            KeyPress(Key.Q);
            await Until(() => match.Player.Attack?.IsAreaSkill == true, "startup");
            Require(match.Player.Attack?.IsAreaSkill == true && match.Player.Stamina == 75, "Q did not start a paid area skill");
            Require(match.Player.AttackFrame <= 1 && selectPose(match.Player) == 7,
                "Q must lower its stance as soon as the sweep starts");
            var move = match.Player.Attack!;
            await Until(() => match.Player.AttackFrame == move.Startup / 2, "raised knee");
            Require(selectPose(match.Player) == 3 && match.Statistics.AreaHits == 0,
                "Q must show the raised knee before the first hit");
            Require(action.Text.Contains("Q冷却", StringComparison.Ordinal), "The skill cooldown was not displayed");
            if (targets == 2) await Capture("area-range");
            audio.StopTransient();
            Require(DoubleHitPopups() == 0, "A sweep displayed a double hit before contact");
            await Until(() => match.Player.AttackFrame == move.Startup, "first active frame");
            Require(selectPose(match.Player) == 6 && match.Statistics.AreaHits == targets,
                "Q must extend the sweeping leg on the same frame as the hit check");
            if (targets == 2)
            {
                RequireSeparatedSweepNumbers();
                RequireNameplateSpacing(match.Enemies[1], match.Enemies[0]);
            }
            else Require(SweepNumbers().Length == targets && SweepNumbers().All(hit => hit.OffsetX == 0),
                "A single hit or whiff must not shift any sweep numbers");
            Require(DoubleHitPopups() == (targets == 2 ? 1 : 0), "Only two valid Q hits should show one double hit popup");
            var accents = audioSlots.Where(slot => slot.Stream == audio.CombatDownStream).ToArray();
            Require(accents.Length == (targets == 2 ? 1 : 0), "Only a double hit should play one low impact layer");
            if (targets == 2)
                Require(audioSlots.Any(slot => slot.Stream == audio.CombatHitStream) && accents[0].PitchScale < 1,
                    "A double hit must keep the normal strike and add a low impact layer");
            if (targets == 2) await Capture("area-double-hit");
            await Until(() => match.Player.AttackFrame == move.Startup + move.Active, "recovery");
            Require(selectPose(match.Player) == 7, "Q must pull the leg back into its low stance after contact");
            if (targets == 2) await Capture("area-recovery");
            await Until(() => match.Player.CanAct, "end of recovery");
            Require(match.Statistics.AreaHits == targets, "Unexpected number of Q hits");
            KeyPress(Key.Q);
            await Frames(3);
            Require(match.Statistics.AreaCasts == 1, "Q bypassed cooldown via keyboard");
            if (targets == 2)
            {
                // End the fixture after the real Q hit so the result screen follows its normal path.
                match.Player.ReceiveHit(match.Enemies[0], demo.Catalog.Move("light1") with { Power = 100 });
                await Until(() => demo.Screen == "result", "result");
                var panel = "Result/Panel/Scroll/Content/";
                var statistics = demo.GetNode<Label>(panel + "Statistics");
                Require(statistics.Text.Contains("横扫双中次数 1", StringComparison.Ordinal) &&
                    statistics.Text.Contains("范围伤害 27", StringComparison.Ordinal),
                    "Fourth-wave results must show the actual Q double hits and damage");
                Require(statistics.GetLineCount() == statistics.GetVisibleLineCount(), "Q statistics were clipped");
                await Capture("area-result");
                demo.GetNode<Button>(panel + "Export").EmitSignal(Button.SignalName.Pressed);
                var export = System.IO.Directory.GetFiles(ProjectSettings.GlobalizePath(root + "/combat-v1/exports"), "combat-*.json").Single();
                using var json = System.Text.Json.JsonDocument.Parse(System.IO.File.ReadAllText(export));
                var totals = json.RootElement.GetProperty("statistics");
                Require(totals.GetProperty("AreaDoubleHits").GetInt32() == 1 &&
                    totals.GetProperty("AreaDamage").GetInt32() == 27, "Q export differs from the result screen");
                match.Enemies[0].ReceiveHit(match.Player, demo.Catalog.Move("light1") with { Power = 100 });
                Require(match.Enemies[0].Health == 0 && readNameplates() == default,
                    "The remaining opponent must regain its regular nameplate position when the other is defeated");
            }
            demo.ReturnToPreparation();
            await Frames(3);
            Require(DoubleHitPopups() == 0, "The double hit popup leaked into preparation");
        }

        foreach (var guard in new[] { false, true })
        {
            start.GrabFocus();
            KeyPress(Key.Enter);
            await Frames(3);
            Require(demo.Screen == "fight" && demo.Match?.Wave.Id == "b2", "Sweep layout fixture did not start b2");
            var match = demo.Match!;
            var first = match.Enemies[0];
            var second = match.Enemies[1];
            first.X = match.Player.X + (guard ? 40 : -42);
            second.X = match.Player.X + 300;
            first.Y = second.Y = match.Player.Y;
            first.Cooldown = second.Cooldown = 900;
            KeyPress(Key.Q);
            await Until(() => SweepNumbers().Length == 1, "first hit of a split sweep");
            Require(SweepNumbers()[0].OffsetX == 0, "The first hit should stay in place until a second target is hit");
            second.X = match.Player.X + (guard ? 33 : 41);
            second.Y = match.Player.Y;
            second.Facing = -1;
            second.SetGuard(guard);
            await Until(() => SweepNumbers().Length == 2, "second hit of a split sweep");
            if (guard)
            {
                Require(SweepNumbers()[0].Event.Kind == "block" && DoubleHitPopups() == 0,
                    "The blocked target must keep its guard label and must not trigger a double hit");
                RequireSeparatedSweepNumbers();
                await Capture("area-close-mixed");
            }
            else Require(SweepNumbers().All(hit => hit.OffsetX == 0), "Separated sweep numbers should stay in place");
            demo.ReturnToPreparation();
            await Frames(3);
        }

        var getCues = typeof(CombatArena).GetMethod("GetBorrowPositionCues", BindingFlags.Instance | BindingFlags.NonPublic)
            ?.CreateDelegate<Func<float, (Rect2 Startup, Rect2 Sidestep)>>(arena)
            ?? throw new InvalidOperationException("Fourth-wave draw layout must expose separate startup and sidestep cues");
        (Rect2 Startup, Rect2 Sidestep) ReadCues() => getCues(readNameplates().Quick);
        foreach (var moveInDepth in new[] { false, true })
        {
            start.GrabFocus();
            KeyPress(Key.Enter);
            await Frames(3);
            Require(demo.Screen == "fight" && demo.Match?.Wave.LaneBlocking == true, "Borrow-position fixture did not start b2");
            var lane = demo.Match!;
            var roamer = lane.Enemies[0];
            var quick = lane.Enemies[1];
            lane.Player.X = 500;
            lane.Player.Y = 440;
            roamer.X = 544; roamer.Y = 478;
            quick.X = 528; quick.Y = 492;
            roamer.Cooldown = quick.Cooldown = 900;
            Require(ReadCues() == (default, default), "Idle opponents must not display either cue");
            if (moveInDepth)
            {
                Input.ParseInputEvent(new InputEventKey { Keycode = Key.S, PhysicalKeycode = Key.S, Pressed = true });
                await Frames(8);
                Input.ParseInputEvent(new InputEventKey { Keycode = Key.S, PhysicalKeycode = Key.S, Pressed = false });
                Require(lane.Player.Y > 440, "Depth movement did not alter the line of approach");
                await Until(() => lane.IsSidestepping(roamer), "borrow-position sidestep");
                var detourX = roamer.X;
                var detourY = roamer.Y;
                await Frames(3);
                Require(roamer.X == detourX && Math.Abs(roamer.Y - detourY) > 0, "Roamer did not move laterally after yielding");
                Require(ReadCues().Startup == default && ReadCues().Sidestep.Size.Y > 0,
                    "The sidestep alone should only display the roamer cue");
                quick.X = lane.Player.X + 35;
                quick.Y = lane.Player.Y;
                quick.Cooldown = 0;
                await Until(() => quick.Attack != null, "front opponent's startup");
                var attack = quick.Attack!;
                var (startup, sidestep) = ReadCues();
                var quickOffset = readNameplates().Quick;
                Require(startup.Size.Y > 0 && startup.End.Y < quick.Y - 162 && sidestep.Position.Y > roamer.Y &&
                    !startup.Intersects(sidestep) && Math.Abs(quickOffset) > 1 &&
                    Math.Abs(startup.GetCenter().X - quick.X - quickOffset) < .01 && Math.Abs(sidestep.GetCenter().X - roamer.X) < .01,
                    "The startup cue must follow the quick opponent's nameplate and the sidestep cue the roamer");
                var (roamerY, quickX, quickY) = (roamer.Y, quick.X, quick.Y);
                roamer.Y = 400;
                quick.X = roamer.X;
                quick.Y = 608;
                var stacked = ReadCues();
                Require(stacked.Sidestep.Position.Y > stacked.Startup.End.Y,
                    "Labels on the same screen line must keep a gap");
                (roamer.Y, quick.X, quick.Y) = (roamerY, quickX, quickY);
                await Capture("borrow-position-both-cues");
                await Until(() => quick.AttackFrame >= attack.Startup, "enemy contact");
                Require(ReadCues().Startup == default, "The startup cue must clear on the first active frame");
                await Until(() => !lane.IsSidestepping(roamer), "end of sidestep");
                Require(ReadCues().Sidestep == default, "The roamer cue must clear when the sidestep ends");
            }
            else
            {
                for (var frame = 0; frame < 40; frame++)
                {
                    await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
                    Require(!lane.IsSidestepping(roamer), "Stationary player should leave this lane open");
                }
            }
            demo.ReturnToPreparation();
            await Frames(3);
        }

        if (captureDirectory != null)
        {
            var index = demo.Catalog.Waves.FindIndex(w => w.Id == "b2");
            var configured = demo.Catalog.Waves[index];
            demo.Catalog.Waves[index] = configured with { CriticalChance = 1 };
            start.GrabFocus();
            KeyPress(Key.Enter);
            await Frames(3);
            Require(demo.Screen == "fight", "Critical capture could not start");
            var match = demo.Match!;
            var enemy = match.Enemies[0];
            var before = enemy.Health;
            enemy.X = match.Player.X + 28;
            enemy.Y = match.Player.Y;
            enemy.Cooldown = 900;
            KeyPress(Key.J);
            for (var i = 0; i < 20 && match.Statistics.CriticalHits == 0; i++)
                await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
            Require(match.Statistics.CriticalHits == 1 && before - enemy.Health == 18, "Visible J hit did not apply critical damage");
            await Capture("critical-hit");
            demo.Catalog.Waves[index] = configured;
        }

        demo.Free();
        await Frames(3);
        Require(repository.Save(progress.Reward("b2", catalog)).Success, "Could not seed fifth-wave progress");
        demo = GD.Load<PackedScene>("res://scenes/combat/CombatDemo.tscn").Instantiate<CombatDemo>();
        AddChild(demo);
        await Frames(3);
        arena = demo.GetNode<CombatArena>("Arena");
        preparationHint = demo.GetNode<Label>("Prepare/Panel/Scroll/Content/WaveHint");
        Require(preparationHint.Text.Contains(FifthWaveAreaAdvice, StringComparison.Ordinal) &&
            preparationHint.GetLineCount() == preparationHint.GetVisibleLineCount(), "Fifth-wave area skills and U advice is missing or clipped");
        await Capture("wave5-sweep-prepare");
        demo.GetNode<Button>("Prepare/Footer/Content/Actions/Start").GrabFocus();
        KeyPress(Key.Enter);
        await Frames(3);
        Require(demo.Screen == "fight" && demo.Match?.Wave is { Id: "c1", AreaSkill: true }, "Fifth-wave Q fixture did not start");
        var fifth = demo.Match!;
        for (var i = 0; i < fifth.Enemies.Count; i++)
        {
            var enemy = fifth.Enemies[i];
            enemy.X = fifth.Player.X + 28 + 5 * i;
            enemy.Y = fifth.Player.Y;
            enemy.Cooldown = 900;
            enemy.SetGuard(false);
        }
        var readFifthNameplates = typeof(CombatArena).GetMethod("GetFifthWaveNameplateOffsets", BindingFlags.Instance | BindingFlags.NonPublic)
            ?.CreateDelegate<Func<Dictionary<CombatFighter, float>>>(arena) ?? (() => new());
        var readBodyOffset = typeof(CombatArena).GetMethod("BodyOffset", BindingFlags.Instance | BindingFlags.NonPublic)!
            .CreateDelegate<Func<CombatFighter, Vector2>>(arena);
        var ordered = fifth.Enemies.ToArray();
        var fifthGuard = ordered.Single(enemy => enemy.Enemy!.Id == "guard");
        const string guardHint = "守势 · 可蓄力破势";
        var guardHalfWidth = numberFont.GetStringSize(guardHint, fontSize: 16).X / 2;
        void RequireFifthSpacing(float x, bool guarding, bool attacking = false)
        {
            for (var i = 0; i < ordered.Length; i++)
            {
                ordered[i].X = x + 5 * i;
                ordered[i].Y = fifth.Player.Y;
            }
            fifthGuard.SetGuard(guarding);
            Require((fifthGuard.State == CombatState.Guard) == guarding && (fifthGuard.State == CombatState.Attack) == attacking,
                "Fifth-wave guard or startup cue fixture is in the wrong state");
            var offsets = readFifthNameplates();
            Require(offsets.Count == 3, "Fifth wave needs a layout for all three living opponents");
            var right = 0f;
            foreach (var enemy in ordered)
            {
                var center = enemy.X + readBodyOffset(enemy).X + offsets[enemy];
                var halfWidth = enemy == fifthGuard && guarding ? guardHalfWidth :
                    enemy == fifthGuard && attacking ? numberFont.GetStringSize("重击！", fontSize: 22).X / 2 : 39;
                halfWidth = Math.Max(39, halfWidth);
                Require(center - halfWidth >= right + 7.9 && center + halfWidth <= 1272.1,
                    "Fifth-wave names, health bars and tied cues must fit in target order with a visible gap");
                right = (float)(center + halfWidth);
            }
        }
        RequireFifthSpacing(96, true);
        RequireFifthSpacing(1172, true);
        RequireFifthSpacing((float)fifth.Player.X + 28, false);
        ordered[2].X += 300;
        Require(Math.Abs(readFifthNameplates()[ordered[2]]) < .01, "A distant fifth-wave nameplate moved with the group");
        ordered[2].X -= 300;
        ordered[2].Y -= 110;
        Require(Math.Abs(readFifthNameplates()[ordered[2]]) < .01, "A fifth-wave nameplate in a different depth band moved");
        ordered[2].Y = fifth.Player.Y;
        Require(fifthGuard.TryAttack(demo.Catalog.Move("light1") with { Id = "enemy_heavy", Startup = 60 }), "Could not start fifth-wave heavy cue");
        RequireFifthSpacing((float)fifth.Player.X + 28, false, true);
        await Capture("wave5-sweep-startup-nameplates");
        fifthGuard.Recover(1);
        await Frames(3);
        RequireFifthSpacing((float)fifth.Player.X + 28, true);
        await Capture("wave5-sweep-guard-nameplates");
        var nameplateAnchor = typeof(CombatArena).GetMethod("FifthWaveNameplateAnchor", BindingFlags.Instance | BindingFlags.NonPublic)!
            .CreateDelegate<Func<CombatFighter, Vector2>>(arena);
        var nameplateBounds = typeof(CombatArena).GetMethod("FifthWaveNameplateBounds", BindingFlags.Instance | BindingFlags.NonPublic)!
            .CreateDelegate<Func<CombatFighter, Vector2, Rect2>>(arena);
        var hudTop = demo.GetNode<Control>("Hud/Top");
        var hudWave = demo.GetNode<Control>("Hud/Wave");
        Rect2 ScreenNameplate(CombatFighter enemy, Dictionary<CombatFighter, float> offsets)
        {
            var anchor = nameplateAnchor(enemy) + new Vector2(offsets[enemy], 0);
            var bounds = nameplateBounds(enemy, anchor);
            return new Rect2(arena.ToGlobal(bounds.Position), bounds.Size * arena.Scale);
        }
        bool FifthNameplatesClearHud()
        {
            var offsets = readFifthNameplates();
            var plates = ordered.Select(enemy => ScreenNameplate(enemy, offsets)).ToArray();
            var viewport = GetViewport().GetVisibleRect();
            for (var i = 0; i < plates.Length; i++)
            {
                if (!viewport.Encloses(plates[i]) ||
                    plates[i].Intersects(hudTop.GetGlobalRect()) || plates[i].Intersects(hudWave.GetGlobalRect())) return false;
                for (var j = 0; j < i; j++)
                    if (plates[i].Intersects(plates[j])) return false;
            }
            return true;
        }
        var startY = fifth.Player.Y;
        fifth.Player.Y = 390;
        RequireFifthSpacing((float)fifth.Player.X + 28, true);
        await Capture("wave5-upper-guard");
        var guardClear = FifthNameplatesClearHud();
        Require(fifthGuard.TryAttack(demo.Catalog.Move("light1") with { Id = "enemy_heavy", Startup = 60 }), "Could not start upper-court heavy cue");
        RequireFifthSpacing((float)fifth.Player.X + 28, false, true);
        await Capture("wave5-upper-startup");
        var startupClear = FifthNameplatesClearHud();
        Require(guardClear && startupClear, $"Fifth-wave upper alerts overlap the HUD or each other (guard clear={guardClear}, startup clear={startupClear})");
        fifthGuard.Recover(1);
        await Frames(3);
        fifthGuard.SetGuard(true);
        Require(fifthGuard.State == CombatState.Guard, "Upper-right fixture must display a guard cue");
        fifthGuard.X = 1188;
        fifthGuard.Y = 390;
        ordered[1].X = 800;
        ordered[2].X = 960;
        Require(FifthNameplatesClearHud(), "An isolated fifth-wave alert at the upper-right edge must fit inside the viewport");
        fifth.Player.Y = startY;
        RequireFifthSpacing((float)fifth.Player.X + 28, false);
        KeyPress(Key.Q);
        await Until(() => fifth.Statistics.AreaHits == 3, "three fifth-wave contacts");
        var triple = SweepNumbers();
        Require(triple.Length == 3 && triple.Select(hit => hit.Event.TargetId).Distinct().Count() == 3 && DoubleHitPopups() == 1,
            "Three targets must display three damage popups and one confirmation");
        for (var i = 1; i < triple.Length; i++)
        {
            var previous = triple[i - 1];
            var next = triple[i];
            var gap = next.Event.X + next.OffsetX - previous.Event.X - previous.OffsetX -
                numberFont.GetStringSize(previous.Event.Damage.ToString(), fontSize: 20).X;
            Require(gap >= 7.9, "All three fifth-wave damage popups must have room");
        }
        await Capture("wave5-sweep-three-targets");
        fifth.Player.ReceiveHit(fifth.Enemies[0], demo.Catalog.Move("light1") with { Power = 100 });
        await Until(() => demo.Screen == "result", "fifth-wave result");
        var fifthStats = demo.GetNode<Label>("Result/Panel/Scroll/Content/Statistics");
        Require(fifthStats.Text.Contains(FifthWaveAreaCount + " 1", StringComparison.Ordinal) &&
            fifthStats.Text.Contains("范围伤害 52", StringComparison.Ordinal) &&
            fifthStats.GetLineCount() == fifthStats.GetVisibleLineCount(), "Three-hit result is missing or clipped");
        await Capture("wave5-sweep-result");
        demo.GetNode<Button>("Result/Panel/Scroll/Content/Export").EmitSignal(Button.SignalName.Pressed);
        var reports = System.IO.Directory.GetFiles(ProjectSettings.GlobalizePath(root + "/combat-v1/exports"), "combat-*.json");
        var fifthExport = reports.Select(path => System.Text.Json.JsonSerializer.Deserialize<System.Text.Json.JsonElement>(System.IO.File.ReadAllText(path)))
            .Single(report => report.GetProperty("wave").GetString() == "c1").GetProperty("statistics");
        Require(fifthExport.GetProperty("AreaHits").GetInt32() == 3 &&
            fifthExport.GetProperty("AreaDoubleHits").GetInt32() == 1 && fifthExport.GetProperty("AreaDamage").GetInt32() == 52,
            "Fifth-wave multi-target export must use the existing statistics fields");

        foreach (var enemy in ordered.Where(enemy => enemy != fifthGuard))
            enemy.ReceiveHit(fifth.Player, demo.Catalog.Move("light1") with { Power = 100 });
        var survivingPlate = readFifthNameplates();
        Require(survivingPlate.Count == 1 && survivingPlate.TryGetValue(fifthGuard, out var remainingOffset) && remainingOffset == 0,
            "Defeated fifth-wave opponents must give the remaining nameplate its original position");

        foreach (var (key, moveId, caption) in new[]
        {
            (Key.E, CombatMove.GroundStompId, "wave5-ground-stomp"),
            (Key.R, CombatMove.OpeningPalmsId, "wave5-opening-palms")
        })
        {
            demo.ReturnToPreparation();
            await Frames(3);
            demo.GetNode<Button>("Prepare/Footer/Content/Actions/Start").GrabFocus();
            KeyPress(Key.Enter);
            await Frames(3);
            Require(demo.Screen == "fight" && demo.Match is { Wave.AdditionalAreaSkills: true },
                "Additional area skill fixture did not start");
            var bout = demo.Match!;
            for (var i = 0; i < bout.Enemies.Count; i++)
            {
                var enemy = bout.Enemies[i];
                enemy.X = bout.Player.X + (i == 2 ? -32 : 32 + i * 6);
                enemy.Y = bout.Player.Y;
                enemy.Cooldown = 900;
                enemy.SetGuard(false);
            }
            KeyPress(key);
            await Until(() => bout.Player.Attack?.Id == moveId && bout.Player.ActivePulse >= 0, caption + " contact");
            Require(bout.AreaCooldownRemainingFor(moveId) > 0 && bout.AreaCooldownRemaining == 0,
                "New area moves must have an independent cooldown");
            var stats = key == Key.E ? bout.Statistics.GroundStomp : bout.Statistics.OpeningPalms;
            Require(stats is { Casts: 1 } && stats.Value.Hits == (key == Key.E ? 3 : 2),
                "Stomp must hit nearby enemies on either side while palms hit only in front");
            await Capture(caption);
        }
        demo.Free();
        await Frames(3);
        session.SetOptions(options, false);
        GD.Print("COMBAT_AREA_PASS FourthWave FifthWave KeyboardQ ZeroOneTwoThree Cooldown StartupContactRecoveryPoses");
    }
}
