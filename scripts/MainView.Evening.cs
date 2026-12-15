using Godot;
using GeXingzhou.Domain;

public partial class MainView
{
    private NeighborhoodEvening? evening;
    private CombatCatalog? eveningCatalog;
    private Position2 eveningOrigin;
    private bool eveningSummaryOpen;
    public bool IsNeighborhoodEvening => evening != null;

    private void OpenStreetPracticeMenu(Interactable target)
    {
        var opponentId = StoryOpponents.FromNodeId(target.Id);
        if (opponentId.Length == 0)
        {
            ShowNotice(target.Caption, target.Description);
            return;
        }
        var name = StoryOpponents.Name(opponentId);
        var options = new List<(string, Action)>
        {
            ("街边对练 · " + name, () => ShowDialogue(StreetDuelIntroId(opponentId), () => BeginStreetDuel(opponentId)))
        };
        if (opponentId == StoryOpponents.Quick)
        {
            options.Add(("开始街区的一晚", StartEvening));
            options.Add(("双人短练 · 范围招式", BeginStreetPair));
        }
        options.Add(("离开", () => {}));
        Choices.Open("街口空地 · " + name, options);
    }

    private void StartEvening()
    {
        try
        {
            eveningCatalog ??= CombatCatalog.Parse(Godot.FileAccess.GetFileAsString("res://content/combat/combat.json"));
        }
        catch (ArgumentException ex)
        {
            ShowNonBlockingNotice("街区的一晚", ex.Message);
            return;
        }
        var unlocked = StoryUnlockPolicy.Unlocked(GetNode<GameSession>("/root/GameSession").Snapshot).Select(StoryOpponents.ToEveningOpponent);
        eveningOrigin = SafeSavePosition;
        evening = new NeighborhoodEvening(unlocked);
        var saved = PersistEvening();
        var intro = $"时间 {NeighborhoodEvening.TimeBudget} 格，每场约战 {NeighborhoodEvening.DuelCost} 格。"
            + $"若打两场，可用 {NeighborhoodEvening.TimeBudget - 2 * NeighborhoodEvening.DuelCost} 格做准备。";
        ShowNonBlockingNotice("街区的一晚", saved.Success ? intro : intro + "\n这一晚的进度没能存下来：" + saved.Message);
    }

    private string? EveningStatus()
    {
        if (evening is not { } run) return null;
        var caption = $"街区的一晚 · 时间 {run.TimeRemaining}/{NeighborhoodEvening.TimeBudget}\n疲劳 {run.Fatigue} · 约战 {run.Fights.Count}/{run.Opponents.Count}";
        if (run.NextWeapon is { } weapon) caption += "\n下场借用 " + WeaponName(weapon);
        return caption + "\n街口约战与借用 · 报刊亭观察 · 汤店休息";
    }

    public string? EveningCaption(Interactable target) => target.ActionId switch
    {
        "street.duel" => "街口空地 · 约战与借用",
        "observe" when target.Id == "newsstand" => "报刊亭 · 观察对手",
        "soup.meet" => "汤店 · 歇一会儿",
        "scene:soup_shop" or "scene:convenience_street" => target.Caption,
        _ => null
    };

    private void HandleEveningInteraction(Interactable target)
    {
        if (EveningCaption(target) == null) return;
        switch (target.ActionId)
        {
            case "street.duel": OpenEveningHub(); break;
            case "observe": OpenEveningObservation(); break;
            case "soup.meet": OpenEveningRest(); break;
            case "scene:soup_shop":
                _ = EnterWorld("soup_shop", GetNode<GameSession>("/root/GameSession").Navigation.Profiles["soup_shop"].Anchors["entry"]);
                break;
            case "scene:convenience_street":
                _ = EnterWorld("convenience_street", GetNode<GameSession>("/root/GameSession").Navigation.Profiles["convenience_street"].Anchors["exit"]);
                break;
        }
    }

    private void OpenEveningHub()
    {
        var run = evening!;
        var options = new List<(string, Action)>();
        if (run.Opponents.Any(o => run.Preview(o) != null)) options.Add(("约战 · 2 格", OpenEveningOpponents));
        if (run.CanBorrow) options.Add(("借用武器 · 1 格", OpenEveningBorrow));
        options.Add(("结束当晚", ConfirmEveningEnd));
        options.Add(("回街上", () => {}));
        var title = run.TimeRemaining < NeighborhoodEvening.DuelCost ? "街口空地\n剩余时间不足 2 格，今晚无法再约战。" : "街口空地";
        Choices.Open(title, options);
    }

    private void OpenEveningOpponents()
    {
        var options = new List<(string, Action)>();
        foreach (var opponent in evening!.Opponents)
            if (evening!.Preview(opponent) is { } fight)
                options.Add((OpponentName(opponent), () => PreviewEveningFight(fight)));
        options.Add(("返回", OpenEveningHub));
        Choices.Open("约谁切磋？", options);
    }

    private void PreviewEveningFight(EveningFight fight)
    {
        var remaining = evening!.TimeRemaining - NeighborhoodEvening.DuelCost;
        var title = $"{OpponentName(fight.Opponent)} · {WeaponName(fight.Weapon)}\n"
            + $"开局耐力 {OpeningStaminaText(fight)} · 约战后剩余 {remaining} 格";
        if (fight.Observed) title += "\n" + OpponentTip(fight.Opponent);
        Choices.Open(title, new (string, Action)[]
        {
            ("开始约战 · 2 格", () => BeginEveningFight(fight)),
            ("返回", OpenEveningOpponents)
        });
    }

    private void BeginEveningFight(EveningFight fight)
    {
        if (evening is not { } run || run.Preview(fight.Opponent) != fight || World.SceneId != "convenience_street" ||
            !TryStreetDuelBounds(StoryOpponents.OpponentId(fight.Opponent), out var bounds)) return;
        BeginPractice("EveningDuel", (spar, finished) => spar.ConfigureEveningDuel(bounds, ProjectStreetDuel, fight, finished),
            () => run.Begin(fight));
    }

    private void FinishEveningFight(CombatDemo spar)
    {
        if (evening is not { } run || spar.EveningResult is not { } finished || !run.Settle(finished)) return;
        var saved = PersistEvening();
        var warning = saved.Success ? null : "这一晚的进度没能存下来：" + saved.Message;
        if (run.IsComplete)
        {
            ShowEveningSummary(warning);
            return;
        }
        var next = NextEveningFight(run);
        var preview = next == null ? "今晚已无法再约战" : $"下场开局耐力 {OpeningStaminaText(next)}";
        var result = $"{ResultName(finished.Result)} · 剩余 {run.TimeRemaining} 格 · {preview}";
        if (warning != null) result += "\n" + warning;
        ShowNonBlockingNotice(OpponentName(finished.Fight.Opponent), result);
    }

    private void OpenEveningObservation()
    {
        var run = evening!;
        var options = new List<(string, Action)>();
        foreach (var opponent in run.Opponents.Where(run.CanObserve))
            options.Add(("观察" + OpponentName(opponent), () => ConfirmEveningPreparation(
                "观察" + OpponentName(opponent) + " · 与他约战时可获得一次临场提示", () => run.Observe(opponent), OpenEveningObservation)));
        if (options.Count == 0)
        {
            ShowNonBlockingNotice("报刊亭", "今晚暂时没有可以观察的对手。");
            return;
        }
        options.Add(("离开", () => {}));
        Choices.Open("报刊亭 · 观察一名对手需要 1 格时间", options);
    }

    private void OpenEveningBorrow()
    {
        var run = evening!;
        var owned = OwnedEveningWeapons();
        Choices.Open("借一件武器给下一场用。\n轻拳套出手快，练习短棍擅长距离与破防。", new (string, Action)[]
        {
            ("轻拳套" + (owned.Contains(EveningWeapon.Gloves) ? "（你已经有一件，借用只管这一场）" : ""),
                () => ConfirmEveningPreparation("借用轻拳套 · 仅下一场生效", () => run.Borrow(EveningWeapon.Gloves), OpenEveningBorrow)),
            ("练习短棍" + (owned.Contains(EveningWeapon.Stick) ? "（你已经有一件，借用只管这一场）" : ""),
                () => ConfirmEveningPreparation("借用练习短棍 · 仅下一场生效", () => run.Borrow(EveningWeapon.Stick), OpenEveningBorrow)),
            ("返回", OpenEveningHub)
        });
    }

    private HashSet<EveningWeapon> OwnedEveningWeapons()
    {
        var owned = new HashSet<EveningWeapon>();
        var progress = GetNode<GameSession>("/root/GameSession").LoadCombatProgress();
        if (progress == null) return owned;
        if (progress.Owned.Contains("gloves")) owned.Add(EveningWeapon.Gloves);
        if (progress.Owned.Contains("stick")) owned.Add(EveningWeapon.Stick);
        return owned;
    }

    private void OpenEveningRest()
    {
        var run = evening!;
        if (!run.CanRest)
        {
            ShowNonBlockingNotice("汤店", run.Rested ? "今晚已经歇过一次。" : "现在不用休息。");
            return;
        }
        var restedFatigue = run.FatigueAfterRest;
        var title = $"歇一会儿 · 疲劳 {run.Fatigue} → {restedFatigue}";
        if (run.TimeRemaining - NeighborhoodEvening.PreparationCost >= NeighborhoodEvening.DuelCost &&
            NextEveningFight(run) is { } next)
            title += $"\n下场开局耐力 {OpeningStaminaText(next)} → {OpeningStaminaText(next with { Fatigue = restedFatigue })}";
        ConfirmEveningPreparation(title, run.Rest, () => {});
    }

    private void ConfirmEveningPreparation(string title, Func<bool> apply, Action back)
    {
        var time = evening!.TimeRemaining;
        if (time <= NeighborhoodEvening.DuelCost)
            title = (time == NeighborhoodEvening.DuelCost
                ? "花掉这格时间后，今晚将无法再约战。"
                : "今晚已无法再约战。") + "\n" + title;
        Choices.Open(title, new (string, Action)[]
        {
            ("确认 · 1 格", () =>
            {
                if (!apply()) return;
                var saved = PersistEvening();
                var warning = saved.Success ? null : "这一晚的进度没能存下来：" + saved.Message;
                if (evening!.IsComplete) ShowEveningSummary(warning);
                else if (warning != null) ShowNonBlockingNotice("街区的一晚", warning);
            }),
            ("返回", back)
        });
    }

    private void OpenEveningPause()
    {
        if (GetNode<GameSession>("/root/GameSession").Flow != FlowState.Field) return;
        Choices.Open("街区的一晚", new (string, Action)[]
        {
            ("继续走走", () => {}), ("设置", () => Settings.Open()), ("保存并回主菜单", SaveEveningAndReturnToMenu), ("结束当晚", ConfirmEveningEnd)
        });
    }

    private void ConfirmEveningEnd() => Choices.Open("现在结束当晚并查看结算？", new (string, Action)[]
    {
        ("结束并结算", () => ShowEveningSummary()), ("继续走走", () => {})
    });

    private void ShowEveningSummary(string? saveWarning = null)
    {
        var run = evening!;
        var preparation = new List<string>();
        if (run.Rested) preparation.Add("汤店休息");
        preparation.AddRange(run.Observed.OrderBy(o => o).Select(o => "观察" + OpponentName(o)));
        if (run.Borrowed is { } weapon) preparation.Add("借用" + WeaponName(weapon));
        var report = new List<string>
        {
            EveningClosingLine(run.Fights.LastOrDefault()),
            $"用时 {NeighborhoodEvening.TimeBudget - run.TimeRemaining}/{NeighborhoodEvening.TimeBudget} 格 · 疲劳 {run.Fatigue} · 胜 {run.Fights.Count(f => f.Result == CombatResult.Won)}/{run.Opponents.Count}",
            "准备 · " + (preparation.Count > 0 ? string.Join("、", preparation) : run.Fights.Count == 0 ? "未做准备" : "直接赴约")
        };
        foreach (var fight in run.Fights)
        {
            report.Add($"{OpponentName(fight.Fight.Opponent)} · {ResultName(fight.Result)} · {fight.Seconds:0.0} 秒 · 剩余生命 {fight.Health}");
            var contact = fight.FirstContactStamina is { } value ? value.ToString("0") : "无接触";
            report.Add($"{WeaponName(fight.Fight.Weapon)} · 开局耐力 {fight.OpeningStamina:0} · 首次交手耐力 {contact} · 命中 {fight.Hits}/{fight.Attacks}");
        }
        foreach (var opponent in run.Opponents.Where(o => run.Fights.All(f => f.Fight.Opponent != o)))
            report.Add(OpponentName(opponent) + " · 未约战");
        if (saveWarning != null) report.Add(saveWarning);
        eveningSummaryOpen = true;
        Dialogue.ShowText("这一晚的记录", string.Join("\n", report), LeaveEvening, bodyLines: 7);
    }

    private void LeaveEvening()
    {
        eveningSummaryOpen = false;
        if (World.SceneId != "convenience_street" && !ChangeWorld("convenience_street", eveningOrigin))
        {
            ShowNonBlockingNotice("返回街区", "没能回到街上，可以从当晚菜单再次结束。");
            return;
        }
        World.Player.Position = new(eveningOrigin.X, eveningOrigin.Y);
        World.Player.SetInputLocked(true);
        World.Player.SetInputLocked(false);
        noticeSeconds = 0;
        evening = null;
        var session = GetNode<GameSession>("/root/GameSession");
        session.UpdateScene("convenience_street", eveningOrigin);
        var saved = session.SaveEvening(null);
        if (!saved.Success) ShowNonBlockingNotice("街区的一晚", "结束当晚后存档没能更新：" + saved.Message);
    }

    private SaveResult PersistEvening()
    {
        if (evening is not { } run) return new(false, "当晚尚未开始。");
        var session = GetNode<GameSession>("/root/GameSession");
        session.UpdateScene("convenience_street", eveningOrigin);
        return session.SaveEvening(run.ToState("convenience_street", eveningOrigin));
    }

    private void RestoreEvening(EveningRunState state)
    {
        try
        {
            eveningCatalog ??= CombatCatalog.Parse(Godot.FileAccess.GetFileAsString("res://content/combat/combat.json"));
        }
        catch (ArgumentException ex)
        {
            var session = GetNode<GameSession>("/root/GameSession");
            var cleared = session.SaveEvening(null);
            ShowNonBlockingNotice("街区的一晚", "战斗数据读取失败，这一晚已从存档里清掉：" + ex.Message
                + (cleared.Success ? "" : "（存档也没能更新：" + cleared.Message + "）"));
            return;
        }
        evening = NeighborhoodEvening.FromState(state);
        eveningOrigin = state.Origin;
        ShowNonBlockingNotice("街区的一晚",
            $"接着这一晚 · 时间 {evening.TimeRemaining}/{NeighborhoodEvening.TimeBudget} 格 · 已约战 {evening.Fights.Count} 场");
        if (evening.IsComplete) ShowEveningSummary();
    }

    private void SaveEveningManual()
    {
        var session = GetNode<GameSession>("/root/GameSession");
        var checkpoint = PersistEvening();
        var manual = session.SaveManual();
        var message = manual.Success ? "这一晚已存进手动档。" : "手动档没能存下来：" + manual.Message;
        if (!checkpoint.Success) message += "\n自动档没能存下来：" + checkpoint.Message;
        ShowNonBlockingNotice("街区的一晚", message);
    }

    private void SaveEveningAndReturnToMenu()
    {
        var saved = PersistEvening();
        if (!saved.Success)
        {
            ShowNonBlockingNotice("街区的一晚", "这一晚的进度没能存下来：" + saved.Message);
            return;
        }
        Audio.StopTransient();
        var error = GetTree().ChangeSceneToFile("res://scenes/Boot.tscn");
        if (error != Error.Ok) ShowNonBlockingNotice("街区的一晚", "菜单未能打开，请继续游戏或重试。");
    }

    private bool HandleEveningKey(Key key)
    {
        if (key is Key.F5 or Key.F9)
        {
            if (Choices.IsOpen || Settings.IsOpen || Dialogue.IsOpen) return true;
            if (key == Key.F5) SaveEveningManual(); else LoadManual();
            return true;
        }
        if (key is Key.J or Key.Tab && !Choices.IsOpen && !Settings.IsOpen) return true;
        if (Settings.IsOpen)
        {
            if (key != Key.Escape) return false;
            Settings.Close();
        }
        else if (Choices.IsOpen)
        {
            if (key is not (Key.Escape or Key.E)) return false;
            Choices.HandleKey(key);
        }
        else if (Dialogue.IsOpen)
        {
            Dialogue.HandleKey(key);
            if (key == Key.Escape && eveningSummaryOpen) LeaveEvening();
        }
        else if (key == Key.Escape) OpenEveningPause();
        else return false;
        return true;
    }

    private static string OpponentName(EveningOpponent opponent) => StoryOpponents.Name(StoryOpponents.OpponentId(opponent));
    private static string WeaponName(EveningWeapon weapon) => weapon switch { EveningWeapon.Gloves => "轻拳套", EveningWeapon.Stick => "练习短棍", _ => "旧护手" };
    private static string ResultName(CombatResult result) => result switch { CombatResult.Won => "胜利", CombatResult.Lost => "落败", _ => "提前收手" };
    private static string OpponentTip(EveningOpponent opponent) => opponent switch
    {
        EveningOpponent.Quick => "看见起手先格挡，收招时近身还拳。",
        EveningOpponent.Guard => "正面守势出现后可用 U 蓄力破防，或从侧面绕入。",
        EveningOpponent.Roamer => "他会绕到侧面，等他停步再出拳；别让他和同伴合围。",
        _ => "两次有效重击才会倒地，留足耐力再出手。"
    };

    private static EveningFight? NextEveningFight(NeighborhoodEvening run)
    {
        foreach (var opponent in run.Opponents)
            if (run.Preview(opponent) is { } fight) return fight;
        return null;
    }

    private string OpeningStaminaText(EveningFight fight)
    {
        var session = GetNode<GameSession>("/root/GameSession");
        var progress = session.LoadCombatProgress() ?? CombatProgress.New(eveningCatalog!);
        var stats = eveningCatalog!.EveningStats(fight, progress);
        return $"{fight.OpeningStamina(stats):0}/{stats.Stamina}";
    }

    private static string EveningClosingLine(EveningFightRecord? fight)
    {
        if (fight == null) return "葛行舟：「今晚先走走，也好。」";
        var line = fight switch
        {
            { Fight.Opponent: EveningOpponent.Quick, CounterHit: true } => "刚才那记还拳挺准。下回我收拳得快点。",
            { Fight.Opponent: EveningOpponent.Guard, ChargedHit: true } => "那下蓄力够实。下回我得早点挪脚。",
            { Result: CombatResult.Won } => "这场你打得好。下回再来。",
            { Result: CombatResult.Lost } => "歇歇吧。下回咱们再练。",
            _ => "行，今天先到这儿。"
        };
        return $"{OpponentName(fight.Fight.Opponent)}：「{line}」";
    }
}
