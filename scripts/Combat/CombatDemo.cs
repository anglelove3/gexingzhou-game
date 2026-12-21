using Godot;
using GeXingzhou.Domain;

public partial class CombatDemo : Control
{
    public CombatCatalog Catalog { get; private set; } = null!;
    public CombatProgress Progress { get; private set; } = null!;
    public CombatMatch? Match { get; private set; }
    public string Screen { get; private set; } = "prepare";
    public string ProgressWarning { get; private set; } = "";
    private CombatRepository repository = null!;
    private CombatArena arena = null!;
    private AudioDirector audio = null!;
    private SettingsController settings = null!;
    private ChoiceController choices = null!;
    private GameSession gameSession = null!;
    private string CurrentDifficulty => gameSession.Options.CombatDifficulty;
    private CombatProgress? pendingReward, attemptProgress;
    private CombatMatch? telemetryRecorded;
    private bool blockedSave, focused = true;
    private string selectedWave = "a1", saveDirectory = "";
    private double accumulator;
    private double finishRemaining;
    private const int StorySparFrames = 12 * 60;
    private Action? storySparFinished;
    private Vector2 storySparOrigin;
    private int storySparRemaining;
    private CombatBounds? streetDuelBounds;
    private string storyWaveId = "a1";
    private bool streetPair;
    private Func<(Vector2 Origin, Vector2 Scale)>? streetProjection;
    private bool streetDuelSweepHit;
    private bool streetDuelCounterHit;
    private int blockedSequence = -1, counterPunchSequence = -1;
    private EveningFight? eveningFight;
    private EveningFightMetrics? eveningMetrics;
    private StoryBoutMetrics? boutMetrics;
    private int eveningCueUntil = -1;
    public EveningFight? CurrentEveningFight => eveningFight;
    public StoryBout? BoutDraft { get; private set; }
    public EveningFightRecord? EveningResult => eveningFight is { } fight ? eveningMetrics?.Result(fight, streetDuelCounterHit) : null;
    public string StreetPairReport()
    {
        var stats = Match!.Statistics;
        return $"回身横扫 · 命中 {stats.AreaHits} · 双中 {stats.AreaDoubleHits} 次 · 伤害 {stats.AreaDamage}\n"
            + $"踏地震步 · 命中 {stats.GroundStomp?.Hits ?? 0} · 伤害 {stats.GroundStomp?.Damage ?? 0}\n"
            + $"推掌开路 · 命中 {stats.OpeningPalms?.Hits ?? 0} · 伤害 {stats.OpeningPalms?.Damage ?? 0}";
    }
    public string StreetDuelFeedback(string opponentId)
    {
        if (opponentId == StoryOpponents.Quick)
            return Match!.Result switch
            {
                _ when streetDuelCounterHit => "street.duel.counter",
                CombatResult.Running => "street.duel.exit",
                _ when streetDuelSweepHit => "street.duel.sweep",
                _ when Match.Statistics.Blocks > 0 => "street.duel.block",
                CombatResult.Won => "street.duel.win",
                _ => "street.duel.loss"
            };
        var suffix = Match!.Result switch { CombatResult.Running => "exit", CombatResult.Won => "win", _ => "loss" };
        return $"street.duel.{opponentId}.{suffix}";
    }
    private readonly HashSet<Key> held = new(), suppressed = new();
    private CombatInput pendingInput;
    private const string Prep = "Prepare/Panel/Scroll/Content/";
    private const string PrepActions = "Prepare/Footer/Content/Actions/";
    private const string Pause = "Pause/Panel/Scroll/Content/";
    private const string ResultPath = "Result/Panel/Scroll/Content/";
    private static readonly Key[] CombatKeys = { Key.W, Key.A, Key.S, Key.D, Key.Up, Key.Down, Key.Left, Key.Right, Key.J, Key.K, Key.U, Key.L, Key.Q, Key.E, Key.R, Key.Space };
    private bool SplitControls => (Match?.Catalog ?? Catalog).SplitControls;
    private Key HeavyKey => SplitControls ? Key.U : Key.K;

    public void ConfigureStorySpar(Vector2 origin, Action finished)
    {
        storySparOrigin = new Vector2(Mathf.Clamp(origin.X, 235, 1030), Mathf.Clamp(origin.Y, 430, 584));
        storySparFinished = finished;
    }

    public void ConfigureStreetDuel(CombatBounds bounds, Func<(Vector2 Origin, Vector2 Scale)> projection, string waveId, Action finished)
    {
        streetDuelBounds = bounds;
        streetProjection = projection;
        storyWaveId = waveId;
        storySparFinished = finished;
    }

    public void ConfigureEveningDuel(CombatBounds bounds, Func<(Vector2 Origin, Vector2 Scale)> projection, EveningFight fight, Action finished)
    {
        ConfigureStreetDuel(bounds, projection, fight.WaveId, finished);
        eveningFight = fight;
    }

    public void ConfigureStreetPair(CombatBounds bounds, Func<(Vector2 Origin, Vector2 Scale)> projection, Action finished)
    {
        ConfigureStreetDuel(bounds, projection, "b2", finished);
        streetPair = true;
    }

    private void ObserveEveningFight(CombatMatch match)
    {
        eveningMetrics!.ObserveStep();
        if (eveningFight is not { Observed: true } fight || eveningCueUntil >= 0) return;
        var opponent = match.Enemies[0].Id;
        if (fight.Opponent != EveningOpponent.Guard
            ? match.Events.Any(e => e.Kind == "warning" && e.SourceId == opponent)
            : match.Events.Any(e => e.Kind == "block" && e.SourceId == match.Player.Id && e.TargetId == opponent))
            eveningCueUntil = match.TickCount + 150;
    }

    private bool StreetCounterAvailable()
    {
        if (streetPair || !streetDuelBounds.HasValue || Match is not { Result: CombatResult.Running } match) return false;
        var opponent = match.Enemies[0];
        return blockedSequence == opponent.AttackSequence && match.CanCounterQuickOpponent(opponent);
    }

    private void TrackStreetDuelFeedback(CombatMatch match, bool counterWasAvailable)
    {
        var opponent = match.Enemies[0];
        foreach (var ev in match.Events)
        {
            if (ev.SourceId == opponent.Id && ev.TargetId == match.Player.Id)
                blockedSequence = ev.Kind == "block" ? opponent.AttackSequence : -1;
            if (ev.SourceId != match.Player.Id) continue;
            if (ev.Kind == "attack" && ev.MoveId == "light1")
                counterPunchSequence = counterWasAvailable ? match.Player.AttackSequence : -1;
            if (ev.Kind is not ("hit" or "down") || ev.TargetId != opponent.Id || ev.Damage <= 0) continue;
            streetDuelSweepHit |= ev.MoveId == "sweep";
            streetDuelCounterHit |= ev.MoveId == "light1" && counterPunchSequence == match.Player.AttackSequence;
        }
    }

    public override void _Ready()
    {
        try
        {
            gameSession = GetNode<GameSession>("/root/GameSession"); Theme = gameSession.CreateUiTheme();
            Catalog = gameSession.CombatCatalog ?? throw new InvalidOperationException("战斗配置不可用。");
            arena = GetNode<CombatArena>("Arena");
            audio = GetNode<AudioDirector>("Audio"); settings = GetNode<SettingsController>("Settings"); choices = GetNode<ChoiceController>("Choices");
            if (storySparFinished != null)
            {
                StartStorySpar(gameSession, gameSession.Options.ReducedMotion);
                return;
            }
            saveDirectory = gameSession.CombatSaveDirectory;
            repository = gameSession.CombatSaves ?? throw new InvalidOperationException("战斗配置不可用。");
            BindUi(); BindChallengeUi();
            var loaded = repository.Load();
            blockedSave = loaded.Status != LoadStatus.Loaded && (loaded.Status != LoadStatus.NotFound || repository.LoadBackup().Status != LoadStatus.NotFound);
            Progress = loaded.Progress ?? CombatProgress.New(Catalog); selectedWave = Progress.LastWave;
            audio.SetScene("combat"); ShowPreparation(); Message(loaded.Message);
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.IO.IOException)
        { SceneBindings.ReportFailure(this, ex.Message); }
    }

    private void StartStorySpar(GameSession session, bool reducedMotion)
    {
        Progress = session.LoadCombatProgress() ?? CombatProgress.New(Catalog);
        ProgressWarning = session.CombatProgressWarning;
        attemptProgress = Progress;
        Match = streetPair ? CombatMatch.CreateStreetPair(Catalog, streetDuelBounds!.Value, Progress, difficultyId: CurrentDifficulty) :
            eveningFight is { } fight ? CombatMatch.CreateEvening(Catalog, fight, Progress, streetDuelBounds, CurrentDifficulty) :
            CombatMatch.CreateStory(Catalog, Progress, storyWaveId, streetDuelBounds, CurrentDifficulty);
        if (streetDuelBounds is { } bounds)
        {
            if (!streetPair)
            {
                var mid = (bounds.Top + bounds.Bottom) / 2;
                Match.Player.X = bounds.Left + 64;
                Match.Player.Y = mid;
                for (int index = 0; index < Match.Enemies.Count; index++)
                {
                    Match.Enemies[index].X = bounds.Right - 64 - index * 30;
                    Match.Enemies[index].Y = mid;
                }
            }
            arena.FootBoundary = new Rect2((float)bounds.Left, (float)bounds.Top,
                (float)(bounds.Right - bounds.Left), (float)(bounds.Bottom - bounds.Top));
        }
        else
        {
            Match.Player.X = storySparOrigin.X;
            Match.Player.Y = storySparOrigin.Y;
            Match.Enemies[0].X = storySparOrigin.X + 56;
            Match.Enemies[0].Y = storySparOrigin.Y;
        }
        if (eveningFight != null) eveningMetrics = new(Match);
        boutMetrics = new StoryBoutMetrics(Match);
        arena.DrawCourt = false;
        arena.Match = Match;
        GetNode<Control>("Letterbox").Hide();
        GetNode<Control>("Hud/Top").Visible = streetDuelBounds.HasValue;
        if (streetDuelBounds.HasValue) BindFightBars();
        var hint = GetNode<Label>("Hud/Wave");
        hint.AddThemeConstantOverride("outline_size", 5);
        hint.AddThemeColorOverride("font_outline_color", new Color(.04f, .05f, .03f, .9f));
        var skip = GetNode<Button>("Hud/SkipStorySpar");
        if (streetDuelBounds.HasValue) skip.Text = "结束 · Esc";
        skip.Pressed += FinishStorySpar;
        skip.Show();
        storySparRemaining = StorySparFrames;
        ChangeScreen("fight");
        if (!reducedMotion)
        {
            Modulate = Colors.White with { A = 0 };
            CreateTween().TweenProperty(this, "modulate", Colors.White, .16);
        }
    }

    private void FinishStorySpar()
    {
        if (storySparFinished is not { } finished || Screen != "fight") return;
        storySparRemaining = 0;
        if (Match is { } match && boutMetrics is { } metrics)
            BoutDraft = new StoryBout
            {
                Result = match.Result,
                Seconds = match.Statistics.ActiveSeconds,
                Health = match.Player.Health,
                Attacks = StoryBoutMetrics.CountAttacks(match.Statistics),
                Hits = metrics.Hits,
                CounterHit = streetDuelCounterHit,
                ChargedHit = metrics.ChargedHit
            };
        ChangeScreen("story-return");
        audio.BeginShutdown();
        finished();
    }

    private void BindFightBars()
    {
        GetNode<ProgressBar>("Hud/Top/Content/Health").AddThemeStyleboxOverride("fill", new StyleBoxFlat { BgColor = new Color(.57f, .72f, .39f) });
        GetNode<ProgressBar>("Hud/Top/Content/Stamina").AddThemeStyleboxOverride("fill", new StyleBoxFlat { BgColor = new Color(.86f, .65f, .29f) });
    }

    private void BindUi()
    {
        var panel = GetNode<PanelContainer>("Prepare/Panel");
        var style = (StyleBoxFlat)panel.GetThemeStylebox("panel").Duplicate();
        style.ContentMarginTop = 70; style.ContentMarginBottom = 108; panel.AddThemeStyleboxOverride("panel", style);
        BindFightBars();
        if (Catalog.SplitControls) GetNode<Label>(Prep + "Controls").Text =
            "WASD / 方向键移动 · J 拳 · K 正踢 · U 重击／蓄力 · L 防御 · Space 闪避\n"
            + "双拳后 K 接正踢，第二拳有效命中后下＋K 接低扫。\n"
            + "I 查看装备 · Esc 暂停。每波结束保存成长。";
        GetNode<Label>("Hud/Wave").AddThemeConstantOverride("outline_size", 5);
        GetNode<Label>("Hud/Wave").AddThemeColorOverride("font_outline_color", new Color(.04f, .05f, .03f, .9f));
        GetNode<Button>(PrepActions + "Start").Pressed += () => StartWave();
        GetNode<Button>(PrepActions + "Menu").Pressed += ReturnToMenu;
        GetNode<Button>(PrepActions + "Recover").Pressed += () =>
        {
            var saved = repository.RecoverBackup();
            if (saved.Success) { Progress = repository.Load().Progress!; blockedSave = false; selectedWave = Progress.LastWave; ShowPreparation(); }
            Message(saved.Message);
        };
        GetNode<Button>(PrepActions + "Reset").Pressed += () => choices.Open("保留当前战斗进度副本，并重新开始练习？", new (string, Action)[]
        { ("保留副本并开始", ResetProgress), ("返回", () => { }) });
        var wave = GetNode<OptionButton>(Prep + "Wave");
        for (int i = 0; i < Catalog.Waves.Count; i++) wave.AddItem(Catalog.Waves[i].Name, i);
        wave.ItemSelected += index => { selectedWave = Catalog.Waves[(int)index].Id; UpdatePreparation(); };
        foreach (var item in Catalog.Items)
        {
            var button = GetNode<Button>(Prep + "Equipment/" + item.Id);
            button.Pressed += () => TryEquip(item.Id);
            button.FocusEntered += () => PreviewItem(item.Id);
            button.MouseEntered += () => PreviewItem(item.Id);
            button.Icon = arena.ItemIcon(item.Id, Catalog);
        }
        GetNode<CheckButton>(Prep + "TheoryToggle").Toggled += value => GetNode<Label>(Prep + "Theory").Visible = value;
        GetNode<Button>(Pause + "Resume").Pressed += ResumeCombat;
        GetNode<Button>(Pause + "Help").Pressed += () => GetNode<Label>(Pause + "HelpText").Visible = !GetNode<Label>(Pause + "HelpText").Visible;
        GetNode<Button>(Pause + "Settings").Pressed += settings.Open;
        GetNode<Button>(Pause + "Prepare").Pressed += () => ConfirmLeave(ReturnToPreparation);
        GetNode<Button>(Pause + "Menu").Pressed += () => ConfirmLeave(ReturnToMenu);
        GetNode<Button>(ResultPath + "Continue").Pressed += ContinueResult;
        GetNode<Button>(ResultPath + "Retry").Pressed += RetryCombat;
        GetNode<Button>(ResultPath + "Menu").Pressed += ReturnToMenu;
        GetNode<Button>(ResultPath + "Export").Pressed += ExportStatistics;
    }

    public bool StartWave()
    {
        if (challenge != null) return false;
        if (blockedSave || pendingReward != null || !Progress.CanEnter(selectedWave, Catalog)) return false;
        var saved = repository.Save(Progress with { LastWave = selectedWave });
        if (!saved.Success) { Message(saved.Message); return false; }
        Progress = Progress with { LastWave = selectedWave }; attemptProgress = Progress;
        Match = new(Catalog, Progress, selectedWave, difficultyId: CurrentDifficulty); arena.Match = Match;
        ChangeScreen("fight"); return true;
    }

    public void PauseCombat()
    {
        if (Screen != "fight") return;
        ChangeScreen("pause"); BindFocus(Pause, new[] { "Resume", "Help", "Settings", "Prepare", "Menu" });
    }

    public void ResumeCombat() { if (Screen == "pause") ChangeScreen("fight"); }

    private void RecordTelemetryOnce(CombatMatch match, CombatProgress progress, string mode, string? attemptId = null, int? waveIndex = null)
    {
        if (ReferenceEquals(telemetryRecorded, match)) return;
        telemetryRecorded = match;
        gameSession.RecordCombatTelemetry(match, progress, mode, attemptId, waveIndex);
    }

    public void ReturnToPreparation()
    {
        bool wasChallenge = challenge != null;
        if (!EndChallenge()) return;
        if (pendingReward != null) return;
        if (!wasChallenge && Match is { Result: CombatResult.Running } running)
            RecordTelemetryOnce(running, attemptProgress ?? Progress, "practice");
        Match = null; arena.Match = null; ShowPreparation();
    }

    private void ShowPreparation()
    {
        ChangeScreen("prepare"); UpdatePreparation();
        var controls = new List<Control> { GetNode<OptionButton>(Prep + "Wave") };
        controls.AddRange(Catalog.Items.Where(i => Progress.Owned.Contains(i.Id)).Select(i => GetNode<Control>(Prep + "Equipment/" + i.Id)));
        controls.Add(GetNode<CheckButton>(Prep + "TheoryToggle"));
        controls.AddRange(new[] { "Start", "Recover", "Reset", "Menu", "Challenge", "History" }.Select(id => GetNode<Control>(PrepActions + id)).Where(c => c.Visible && !((Button)c).Disabled));
        SceneBindings.BindFocusLoop(controls); controls[0].GrabFocus();
    }

    private void ChangeScreen(string screen)
    {
        Screen = screen; GetNode<Control>("Prepare").Visible = screen == "prepare";
        GetNode<Control>("Pause").Visible = screen == "pause"; GetNode<Control>("Result").Visible = screen is "result" or "history";
        GetNode<Control>("Hud").Visible = screen is "fight" or "pause" or "finish";
        if (screen == "fight" && SplitControls)
        {
            GetNode<Label>("Hud/Hint").Text = storySparFinished != null && !streetDuelBounds.HasValue
                ? "WASD 走位    J 出拳    K 正踢    L 格挡"
                : "WASD 走位    J 出拳    K 正踢    U 重击／蓄力    L 格挡    Space 闪避";
            GetNode<Label>(Pause + "HelpText").Text =
                "J 接两拳，转身拳收势按 K 接正踢。\n第二拳有效命中后，下方向（S 或 ↓）＋K 接低扫。\n"
                + "U 点按重击，按住约半秒后松开可蓄力破防。\nL 朝向对手时格挡。Space 闪避耗 24 耐力。\n"
                + "看见耐力不足时退开恢复，纵深移动能避开攻击线。";
        }
        audio.SetPaused(screen is not ("fight" or "finish")); ClearCombatInput(); accumulator = 0;
    }

    private void ConfirmLeave(Action leave) => choices.Open("离开当前波？已保存的成长保留，下次从本波开场重试。", new (string, Action)[]
        { ("离开当前波", leave), ("继续练习", () => { }) });

    private void ResetProgress()
    {
        var saved = repository.PreserveForNewGame();
        if (saved.Success)
        {
            var fresh = CombatProgress.New(Catalog); saved = repository.Save(fresh);
            if (saved.Success) { Progress = fresh; blockedSave = false; selectedWave = fresh.LastWave; ReturnToPreparation(); }
        }
        Message(saved.Message);
    }

    private void ReturnToMenu()
    {
        bool wasChallenge = challenge != null;
        if (!EndChallenge()) return;
        if (pendingReward != null && !CommitReward()) return;
        if (!wasChallenge && Match is { Result: CombatResult.Running } running)
            RecordTelemetryOnce(running, attemptProgress ?? Progress, "practice");
        if (settings.IsOpen) settings.Close();
        choices.Close(); GetTree().ChangeSceneToFile("res://scenes/Boot.tscn");
    }

    private bool CommitReward()
    {
        if (pendingReward == null) return true;
        var candidate = pendingReward;
        var saved = repository.Save(candidate);
        if (!saved.Success)
        {
            var latest = repository.Load();
            if (latest.Progress is { } restarted && restarted.RunId != candidate.RunId)
            {
                saved = repository.PreserveAttempt(candidate);
                if (saved.Success)
                {
                    candidate = restarted;
                    saved = new(true, "另一窗口已重开或恢复练习，已保留本次进度副本并读取当前周目。");
                    GetNode<Label>(ResultPath + "Reward").Text = "练习周目已更新\n本次旧周目进度已另存副本，当前周目已保留。";
                }
            }
            else if (latest.Progress is { } current && current.Experience >= candidate.Experience &&
                candidate.Completed.All(current.Completed.Contains))
            {
                candidate = current; saved = new(true, "已同步另一窗口保存的进度，本波奖励已包含。");
                GetNode<Label>(ResultPath + "Reward").Text = $"进度已同步 · Lv.{Catalog.Level(current.Experience)}\n本波奖励包含在已保存的进度中。";
            }
        }
        if (saved.Success) { Progress = candidate; pendingReward = null; }
        GetNode<Label>(ResultPath + "Message").Text = saved.Message;
        GetNode<Button>(ResultPath + "Continue").Text = saved.Success ? "继续准备" : "重试保存并继续";
        GetNode<Button>(ResultPath + "Retry").Disabled = !saved.Success;
        return saved.Success;
    }

    private void ShowResult()
    {
        GetNode<Button>(ResultPath + "Retry").Visible = true;
        GetNode<Button>(ResultPath + "Export").Disabled = false;
        if (challenge != null) { ShowChallengeResult(); return; }
        RecordTelemetryOnce(Match!, attemptProgress ?? Progress, "practice");
        ChangeScreen("result"); bool won = Match!.Result == CombatResult.Won;
        GetNode<Label>(ResultPath + "Title").Text = won ? "本波完成" : "调整一下，再试一次";
        if (won)
        {
            bool first = !Progress.Completed.Contains(selectedWave); pendingReward = Progress.Reward(selectedWave, Catalog);
            var rewards = Catalog.Wave(selectedWave);
            GetNode<Label>(ResultPath + "Reward").Text = first ? $"经验 +{rewards.Experience} · Lv.{Catalog.Level(pendingReward.Experience)}\n" +
                string.Join("、", rewards.Items.Select(id => Catalog.Item(id).Name)) : "回放挑战完成。当前成长与装备已保留。";
            CommitReward();
        }
        else
        {
            GetNode<Label>(ResultPath + "Reward").Text = "可以回准备界面换装，观察对手预警后再出手。";
            GetNode<Button>(ResultPath + "Continue").Text = "回准备界面";
            GetNode<Button>(ResultPath + "Retry").Disabled = false;
            GetNode<Label>(ResultPath + "Message").Text = "";
        }
        GetNode<Label>(ResultPath + "Statistics").Text = StatisticsText(Match);
        GetNode<Button>(ResultPath + "Retry").Text = "重试本波";
        BindFocus(ResultPath, new[] { "Continue", "Retry", "Export", "Menu" });
    }

    private void ContinueResult()
    {
        if (Screen == "history") { ReturnToPreparation(); return; }
        if (challenge != null) { ContinueChallengeResult(); return; }
        if (!CommitReward()) return;
        if (Match?.Result == CombatResult.Won) selectedWave = Progress.LastWave;
        ReturnToPreparation();
    }

    private void BindFocus(string prefix, string[] ids)
    {
        var controls = ids.Select(id => GetNode<Button>(prefix + id)).Where(b => !b.Disabled).Cast<Control>().ToArray();
        SceneBindings.BindFocusLoop(controls); controls[0].GrabFocus();
    }

    private void Message(string value) => GetNode<Label>("Prepare/Footer/Content/Message").Text = value;

    private bool Down(params Key[] keys) => keys.Any(held.Contains);
    private void ClearCombatInput()
    {
        Match?.SuspendInput();
        foreach (var key in CombatKeys) if (Input.IsPhysicalKeyPressed(key)) suppressed.Add(key);
        held.Clear(); pendingInput = default;
    }

    public override void _Notification(int what)
    {
        if (what == NotificationApplicationFocusOut) { focused = false; if (IsNodeReady() && storySparFinished == null) PauseCombat(); ClearCombatInput(); }
        if (what == NotificationApplicationFocusIn) { focused = true; ClearCombatInput(); }
    }

    public override void _Input(InputEvent ev)
    {
        if (ev is not InputEventKey { Echo: false } key) return;
        var code = key.PhysicalKeycode == Key.None ? key.Keycode : key.PhysicalKeycode;
        if (!key.Pressed)
        {
            held.Remove(code); suppressed.Remove(code);
            if (Screen == "fight" && code == HeavyKey) pendingInput = pendingInput with { HeavyReleased = true };
            return;
        }
        if (choices.IsOpen)
        {
            if (code is Key.Escape or Key.E) { choices.HandleKey(code); GetViewport().SetInputAsHandled(); }
            return;
        }
        if (settings.IsOpen)
        {
            if (code == Key.Escape) { settings.Close(); GetViewport().SetInputAsHandled(); }
            return;
        }
        if (code == Key.Escape)
        {
            if (storySparFinished != null)
            {
                GetViewport().SetInputAsHandled();
                FinishStorySpar();
                return;
            }
            if (Screen == "fight") PauseCombat(); else if (Screen == "pause") ResumeCombat();
            else if (Screen == "history") ReturnToPreparation();
            GetViewport().SetInputAsHandled(); return;
        }
        if (Screen == "history" && code is Key.Pageup or Key.Pagedown)
        {
            GetNode<ScrollContainer>("Result/Panel/Scroll").ScrollVertical += code == Key.Pageup ? -240 : 240;
            GetViewport().SetInputAsHandled(); return;
        }
        if (Screen == "prepare" && code == Key.I) { GetNode<Button>(Prep + "Equipment/" + Progress.Equipment["weapon"]).GrabFocus(); return; }
        if (Screen != "fight" || !focused || suppressed.Contains(code) || !CombatKeys.Contains(code)) return;
        if (storySparFinished != null && !streetDuelBounds.HasValue && (code == HeavyKey || code == Key.Space))
        {
            GetViewport().SetInputAsHandled();
            return;
        }
        held.Add(code);
        var kick = SplitControls && code == Key.K;
        var sweep = kick && Match?.Player is { State: CombatState.Attack, Attack.Id: "light2" } &&
            (storySparFinished == null || streetDuelBounds.HasValue) && Down(Key.S, Key.Down);
        pendingInput = pendingInput with
        {
            LightPressed = pendingInput.LightPressed || code == Key.J,
            HeavyPressed = pendingInput.HeavyPressed || code == HeavyKey,
            KickPressed = pendingInput.KickPressed || kick && !sweep,
            SweepPressed = pendingInput.SweepPressed || sweep,
            DodgePressed = pendingInput.DodgePressed || code == Key.Space,
            AreaPressed = pendingInput.AreaPressed || code == Key.Q,
            GroundStompPressed = pendingInput.GroundStompPressed || code == Key.E,
            OpeningPalmsPressed = pendingInput.OpeningPalmsPressed || code == Key.R
        };
        GetViewport().SetInputAsHandled();
    }

    public override void _PhysicsProcess(double delta)
    {
        if (Screen == "finish")
        {
            if (!focused || settings.IsOpen || choices.IsOpen) return;
            finishRemaining -= Math.Min(delta, .25);
            if (finishRemaining <= 0)
            {
                ChangeScreen("result"); BindFocus(ResultPath, new[] { "Continue", "Retry", "Export", "Menu" });
            }
            return;
        }
        if (Screen != "fight" || !focused || settings.IsOpen || choices.IsOpen || Match == null) return;
        accumulator += Math.Min(delta, .25);
        while (accumulator >= 1d / 60 && Screen == "fight")
        {
            var input = pendingInput with
            {
                MoveX = (Down(Key.D, Key.Right) ? 1 : 0) - (Down(Key.A, Key.Left) ? 1 : 0),
                MoveY = (Down(Key.S, Key.Down) ? 1 : 0) - (Down(Key.W, Key.Up) ? 1 : 0),
                HeavyHeld = Down(HeavyKey), GuardHeld = Down(Key.L)
            };
            pendingInput = default; accumulator -= 1d / 60;
            var counterWasAvailable = StreetCounterAvailable();
            Match.Step(input); arena.ShowEvents(Match.Events);
            if (storySparFinished != null)
            {
                PlayEvents(Match.Events);
                boutMetrics?.ObserveStep();
                if (streetDuelBounds.HasValue)
                {
                    if (!streetPair) TrackStreetDuelFeedback(Match, counterWasAvailable);
                    if (eveningFight != null) ObserveEveningFight(Match);
                    if (Match.Result != CombatResult.Running) FinishStorySpar();
                }
                else
                {
                    foreach (var fighter in Match.Enemies.Append(Match.Player))
                    {
                        fighter.X = Math.Clamp(fighter.X, storySparOrigin.X - 128, storySparOrigin.X + 144);
                        fighter.Y = Math.Clamp(fighter.Y, storySparOrigin.Y - 38, storySparOrigin.Y + 38);
                    }
                    if (Match.Result != CombatResult.Running || storySparRemaining == 1) FinishStorySpar();
                    else storySparRemaining--;
                }
                continue;
            }
            if (Match.Result != CombatResult.Running)
            {
                // Persist the outcome before delaying only its presentation.
                ShowResult();
                if (pendingReward == null && !challengeSavePending)
                {
                    finishRemaining = GetNode<GameSession>("/root/GameSession").Options.ReducedMotion ? .18 : .32;
                    ChangeScreen("finish");
                }
            }
            PlayEvents(Match.Events);
        }
    }

    private void PlayEvents(IEnumerable<CombatEvent> events)
    {
        var list = events.ToArray();
        bool areaDoubleHit = list.Any(e => e.Kind == "area-double-hit");
        foreach (var ev in list.Where(e => e.Kind == "attack").Take(1))
            audio.PlayImpactCue(AudioCue.CombatSwing, ev.MoveId is "charged" or "sweep" || CombatMove.IsAreaMoveId(ev.MoveId) ? .8f : 1, 1);
        var impact = list.Where(e => e.Kind is "hit" or "block" or "down" or "break")
            .OrderByDescending(e => e.MoveId == "charged" ? 4 : e.MoveId is "heavy" or "enemy_heavy" ? 3 : e.MoveId == "light3" ? 2 : 1)
            .ThenByDescending(e => e.Kind != "block").FirstOrDefault();
        if (impact != null)
        {
            if (impact.Kind == "block") audio.PlayImpactCue(AudioCue.CombatBlock, 1.1f, .85f);
            else
            {
                bool heavy = impact.MoveId is "heavy" or "charged" or "enemy_heavy";
                var pitch = impact.MoveId switch { "light1" => 1.12f, "light2" => 1.02f, "light3" => .92f, "sweep" => .83f, "charged" => .75f, _ => .85f };
                audio.PlayImpactCue(AudioCue.CombatHit, pitch, heavy ? .68f : .9f);
                if (impact.MoveId == CombatMove.GroundStompId)
                    audio.PlayImpactCue(AudioCue.CombatDown, .76f, .47f);
                else if (!areaDoubleHit && (heavy || impact.Kind is "down" or "break"))
                    audio.PlayImpactCue(AudioCue.CombatDown, impact.MoveId == "charged" ? .9f : 1.15f, .32f);
            }
        }
        else if (list.Any(e => e.Kind == "perfect")) audio.PlayCue(AudioCue.CombatBlock);
        if (areaDoubleHit)
        {
            var strongerSweep = Match?.Wave.AdditionalAreaSkills == true;
            audio.PlayImpactCue(AudioCue.CombatDown, strongerSweep ? .82f : .9f, strongerSweep ? .45f : .28f);
        }
    }

    public override void _Process(double delta)
    {
        if (Catalog == null || HasMeta("binding_error")) return;
        var session = GetNode<GameSession>("/root/GameSession");
        arena.Animating = focused && (Screen is "fight" or "finish") && !settings.IsOpen && !choices.IsOpen;
        arena.ReducedMotion = session.Options.ReducedMotion;
        if (Theme.DefaultFontSize != session.Options.SubtitleSize) Theme = session.CreateUiTheme();
        if (streetProjection is { } project)
        {
            var (origin, scale) = project();
            arena.Position = origin;
            arena.Scale = scale;
        }
        else
        {
            arena.Scale = Vector2.One * Math.Min(Size.X / 1280, Size.Y / 720);
            arena.Position = (Size - new Vector2(1280, 720) * arena.Scale) / 2 + arena.CameraOffset * arena.Scale;
        }
        if (Screen == "prepare")
        {
            var footer = GetNode<Control>("Prepare/Footer");
            var height = GetNode<VBoxContainer>("Prepare/Footer/Content").GetCombinedMinimumSize().Y;
            var bottom = Size.Y * .945f - 18;
            footer.AnchorTop = 0; footer.AnchorBottom = 0;
            footer.OffsetTop = bottom - height; footer.OffsetBottom = bottom;
            var style = (StyleBoxFlat)GetNode<PanelContainer>("Prepare/Panel").GetThemeStylebox("panel");
            if (Math.Abs(style.ContentMarginBottom - height - 36) > .1) style.ContentMarginBottom = height + 36;
        }
        if (Match == null) return;
        if (storySparFinished != null && !streetDuelBounds.HasValue)
        {
            GetNode<Label>("Hud/Wave").Text = $"试两招 · 点到为止\n{(int)Math.Ceiling(storySparRemaining / 60d)} 秒";
            return;
        }
        var p = Match.Player;
        GetNode<Label>("Hud/Top/Content/Player").Text = $"葛行舟 · Lv.{Catalog.Level(attemptProgress!.Experience)}    生命 {p.Health}/{p.Stats.Health}\n耐力 {p.Stamina:0}/{p.Stats.Stamina}";
        GetNode<ProgressBar>("Hud/Top/Content/Health").Value = p.Health * 100d / p.Stats.Health;
        GetNode<ProgressBar>("Hud/Top/Content/Stamina").Value = p.Stamina * 100 / p.Stats.Stamina;
        GetNode<Label>("Hud/Top/Content/Action").Text = p.State == CombatState.Charging ? $"蓄力 {Math.Min(100, p.StateFrame * 100 / 27)}%" :
            p.State == CombatState.Attack ? p.Attack!.Name : p.State switch { CombatState.Guard => "正面防御", CombatState.Dodge => "闪避", CombatState.Hurt => "受击", CombatState.Down => "倒地", _ => "观察距离，留出耐力" };
        var wave = Match.Wave;
        var positioningHint = wave.Id == "a1" && wave.Footwork
            ? "\n扫倒后先横移，快拳手再起手时继续走位。" : "";
        var challengeHint = challenge != null ? "\n连战 · 生命继承 / 耐力逐波回满" : "";
        var waveHint = GetNode<Label>("Hud/Wave");
        if (streetDuelBounds.HasValue)
        {
            var cue = eveningFight?.Opponent switch
            {
                EveningOpponent.Guard => "留意守势与距离。",
                EveningOpponent.Roamer => "留意他绕到侧面。",
                EveningOpponent.Leader => "留意他身后的快手梁。",
                _ => "看清起手，再还拳。"
            };
            if (Match.TickCount < eveningCueUntil)
                cue = eveningFight!.Opponent switch
                {
                    EveningOpponent.Quick => "观察提示 · 起手时先准备格挡",
                    EveningOpponent.Guard => "观察提示 · U 蓄力破防或绕侧",
                    EveningOpponent.Roamer => "观察提示 · 他绕侧时先拉开距离",
                    _ => "观察提示 · 先解决跟班再打领队"
                };
            if (focused && StreetCounterAvailable())
                cue = p.State == CombatState.Guard ? "松开 L，按 J 还拳" : "按 J 还拳";
            if (streetPair) cue = "Q 回身横扫 · E 踏地震步 · R 推掌开路";
            var title = streetPair ? "双人短练" : eveningFight == null ? "街边对练" : "街区的一晚 · " + p.Stats.Weapon.Name;
            waveHint.Text = title + "\n" + cue;
        }
        else waveHint.Text = wave.Name + "\n" + WaveInstruction(wave) + positioningHint + challengeHint;
        if (wave.Id == "c1")
        {
            var top = GetNode<Control>("Hud/Top").GetGlobalRect().End.Y;
            var bottom = Math.Max(top, waveHint.GetGlobalRect().End.Y);
            arena.FifthWaveHudBottom = arena.ToLocal(new Vector2(0, bottom)).Y;
        }
        var action = GetNode<Label>("Hud/Top/Content/Action");
        if (Match.FootworkEnabled && p.State == CombatState.Attack)
            action.Text = p.Attack!.Id switch { "light1" => "快拳", "light2" => "转身拳", "light3" => "正踢", _ => action.Text };
        if (Match.SweepCanBuffer) action.Text += SplitControls ? " · K 正踢 / 下＋K 低扫（24耐力）" : " · J正踢 / K低扫腿（24耐力）";
        else if (p.CanDodgeCancel && p.DodgeReady) action.Text += " · Space闪避衔接（24耐力）";
        if (wave.AreaSkill)
            action.Text += " · " + AreaStatus("Q", CombatMove.AreaSkillId);
        if (wave.AdditionalAreaSkills)
            action.Text += " · " + AreaStatus("E", CombatMove.GroundStompId) + " · " + AreaStatus("R", CombatMove.OpeningPalmsId);
    }

    private string AreaStatus(string key, string moveId)
    {
        var cooldown = Match!.AreaCooldownRemainingFor(moveId);
        return cooldown > 0 ? $"{key}冷却 {cooldown / 60d:0.0}秒" :
            Match.Player.Stamina >= Catalog.Move(moveId).Cost ? $"{key}就绪" : $"{key}耐力不足";
    }

    private static string WaveInstruction(CombatWave wave) => wave is { Id: "b2", AreaSkill: true }
        ? (wave.LaneBlocking ? "横移让快拳手挡在前，游走手会停步绕侧。\n" : "") +
          "两人快靠拢时提前按 Q 回身横扫，留意对手起手。轻击与正踢有效命中偶尔暴击。"
        : wave.Hint;

    public Godot.Collections.Dictionary ReadCombatState()
    {
        var result = new Godot.Collections.Dictionary { ["screen"] = Screen, ["experience"] = Progress.Experience, ["wave"] = Match?.Wave.Id ?? selectedWave,
            ["challenge"] = challenge != null, ["challenge_completed"] = challenge?.CompletedWaves ?? 0 };
        if (Match == null) return result;
        var p = Match.Player;
        result["x"] = p.X; result["y"] = p.Y; result["health"] = p.Health; result["stamina"] = p.Stamina;
        result["facing"] = p.Facing; result["state"] = p.State.ToString(); result["frame"] = p.StateFrame; result["tick"] = Match.TickCount;
        result["attack"] = p.Attack?.Id ?? ""; result["total"] = p.Attack?.Total ?? 0;
        result["light_reach"] = Catalog.EquippedMove("light1", p.Stats).Reach;
        result["charged_reach"] = Catalog.EquippedMove("charged", p.Stats).Reach;
        var enemies = new Godot.Collections.Array<Godot.Collections.Dictionary>();
        foreach (var e in Match.Enemies)
            enemies.Add(new() { ["id"] = e.Enemy!.Id, ["x"] = e.X, ["y"] = e.Y, ["health"] = e.Health, ["state"] = e.State.ToString(), ["frame"] = e.StateFrame,
                ["startup"] = e.Attack?.Startup ?? 0, ["active_end"] = e.Attack == null ? 0 : e.Attack.Startup + e.LastActiveOffset });
        result["enemies"] = enemies; return result;
    }
}
