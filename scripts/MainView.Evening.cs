using Godot;
using GeXingzhou.Domain;

public partial class MainView
{
    private static readonly EveningOpponent[] EveningOpponents = Enum.GetValues<EveningOpponent>();
    private NeighborhoodEvening? evening;
    private CombatCatalog? eveningCatalog;
    private Position2 eveningOrigin;
    private bool eveningSummaryOpen;
    public bool IsNeighborhoodEvening => evening != null;

    private void OpenStreetPracticeMenu() => Choices.Open("报刊亭旁 · 快拳手", new (string, Action)[]
    {
        ("街边对练", () => ShowDialogue("street.duel.intro", BeginStreetDuel)),
        ("开始街区的一晚", StartEvening),
        ("双人短练 · 范围招式", BeginStreetPair),
        ("离开", () => {})
    });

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
        eveningOrigin = SafeSavePosition;
        evening = new NeighborhoodEvening();
        ShowNonBlockingNotice("街区的一晚", "街口约战 · 报刊亭观察 · 汤店休息");
    }

    private string? EveningStatus()
    {
        if (evening is not { } run) return null;
        var caption = $"街区的一晚 · 时间 {run.TimeRemaining}/{NeighborhoodEvening.TimeBudget}\n疲劳 {run.Fatigue} · 约战 {run.Fights.Count}/2";
        if (run.NextWeapon is { } weapon) caption += "\n下场借用 " + WeaponName(weapon);
        if (goalExpanded) caption += "\n报刊亭观察 · 汤店休息";
        return caption;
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
        if (EveningOpponents.Any(o => run.Preview(o) != null)) options.Add(("约战 · 2 格", OpenEveningOpponents));
        if (run.CanBorrow) options.Add(("借用武器 · 1 格", OpenEveningBorrow));
        options.Add(("结束当晚", ConfirmEveningEnd));
        options.Add(("回街上", () => {}));
        var title = run.TimeRemaining < NeighborhoodEvening.DuelCost ? "街口空地\n剩余时间不足 2 格，今晚无法再约战。" : "街口空地";
        Choices.Open(title, options);
    }

    private void OpenEveningOpponents()
    {
        var options = new List<(string, Action)>();
        foreach (var opponent in EveningOpponents)
            if (evening!.Preview(opponent) is { } fight)
                options.Add((OpponentName(opponent), () => PreviewEveningFight(fight)));
        options.Add(("返回", OpenEveningHub));
        Choices.Open("约谁切磋？", options);
    }

    private void PreviewEveningFight(EveningFight fight)
    {
        var stats = eveningCatalog!.EveningStats(fight);
        var title = $"{OpponentName(fight.Opponent)} · {stats.Weapon.Name}\n开局耐力 {fight.OpeningStamina(stats):0}/{stats.Stamina}";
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
            !TryStreetDuelBounds(out var bounds)) return;
        BeginPractice("EveningDuel", (spar, finished) => spar.ConfigureEveningDuel(bounds, ProjectStreetDuel, fight, finished),
            () => run.Begin(fight));
    }

    private void FinishEveningFight(CombatDemo spar)
    {
        if (evening is not { } run || spar.EveningResult is not { } finished || !run.Settle(finished)) return;
        if (run.IsComplete) ShowEveningSummary();
        else ShowNonBlockingNotice(OpponentName(finished.Fight.Opponent), $"{ResultName(finished.Result)} · 疲劳 {run.Fatigue}");
    }

    private void OpenEveningObservation()
    {
        var run = evening!;
        var options = new List<(string, Action)>();
        foreach (var opponent in EveningOpponents.Where(run.CanObserve))
            options.Add(("观察" + OpponentName(opponent), () => ConfirmEveningPreparation(
                "观察" + OpponentName(opponent) + " · 下次约战时获得临场提示", () => run.Observe(opponent), OpenEveningObservation)));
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
        Choices.Open("借一件武器给下一场用。\n轻拳套出手快，练习短棍擅长距离与破防。", new (string, Action)[]
        {
            ("轻拳套", () => ConfirmEveningPreparation("下场借用轻拳套", () => run.Borrow(EveningWeapon.Gloves), OpenEveningBorrow)),
            ("练习短棍", () => ConfirmEveningPreparation("下场借用练习短棍", () => run.Borrow(EveningWeapon.Stick), OpenEveningBorrow)),
            ("返回", OpenEveningHub)
        });
    }

    private void OpenEveningRest()
    {
        var run = evening!;
        if (!run.CanRest)
        {
            ShowNonBlockingNotice("汤店", run.Rested ? "今晚已经歇过一次。" : "现在不用休息。");
            return;
        }
        ConfirmEveningPreparation($"歇一会儿 · 疲劳 {run.Fatigue} → {Math.Max(0, run.Fatigue - NeighborhoodEvening.RestRecovery)}", run.Rest, () => {});
    }

    private void ConfirmEveningPreparation(string title, Func<bool> apply, Action back)
    {
        if (evening!.TimeRemaining == NeighborhoodEvening.DuelCost)
            title += "\n花掉这格时间后，今晚将无法再约战。";
        Choices.Open(title, new (string, Action)[]
        {
            ("确认 · 1 格", () => { if (apply() && evening!.IsComplete) ShowEveningSummary(); }),
            ("返回", back)
        });
    }

    private void OpenEveningPause()
    {
        if (GetNode<GameSession>("/root/GameSession").Flow != FlowState.Field) return;
        Choices.Open("街区的一晚", new (string, Action)[]
        {
            ("继续走走", () => {}), ("设置", () => Settings.Open()), ("结束当晚", ConfirmEveningEnd)
        });
    }

    private void ConfirmEveningEnd() => Choices.Open("现在结束当晚并查看结算？", new (string, Action)[]
    {
        ("结束并结算", ShowEveningSummary), ("继续走走", () => {})
    });

    private void ShowEveningSummary()
    {
        var run = evening!;
        var preparation = new List<string>();
        if (run.Rested) preparation.Add("汤店休息");
        preparation.AddRange(run.Observed.OrderBy(o => o).Select(o => "观察" + OpponentName(o)));
        if (run.Borrowed is { } weapon) preparation.Add("借用" + WeaponName(weapon));
        var report = new List<string>
        {
            $"用时 {NeighborhoodEvening.TimeBudget - run.TimeRemaining}/{NeighborhoodEvening.TimeBudget} 格 · 疲劳 {run.Fatigue} · 胜 {run.Fights.Count(f => f.Result == CombatResult.Won)}/2",
            "准备 · " + (preparation.Count > 0 ? string.Join("、", preparation) : run.Fights.Count == 0 ? "未做准备" : "直接赴约")
        };
        foreach (var fight in run.Fights)
        {
            report.Add($"{OpponentName(fight.Fight.Opponent)} · {ResultName(fight.Result)} · {fight.Seconds:0.0} 秒 · 剩余生命 {fight.Health}");
            var contact = fight.FirstContactStamina is { } value ? value.ToString("0") : "无接触";
            report.Add($"{WeaponName(fight.Fight.Weapon)} · 开局耐力 {fight.OpeningStamina:0} · 首次交手耐力 {contact} · 命中 {fight.Hits}/{fight.Attacks}");
        }
        foreach (var opponent in EveningOpponents.Where(o => run.Fights.All(f => f.Fight.Opponent != o)))
            report.Add(OpponentName(opponent) + " · 未约战");
        eveningSummaryOpen = true;
        Dialogue.ShowText("这一晚的记录", string.Join("\n", report), LeaveEvening, bodyLines: 6);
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
        evening = null;
    }

    private bool HandleEveningKey(Key key)
    {
        if (key is Key.F5 or Key.F9 or Key.J or Key.Tab && !Choices.IsOpen && !Settings.IsOpen)
        {
            if (key is Key.F5 or Key.F9) ShowNonBlockingNotice("街区的一晚", "结束当晚后可以使用故事存读档。");
            return true;
        }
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

    private static string OpponentName(EveningOpponent opponent) => opponent == EveningOpponent.Quick ? "快拳手" : "守势手";
    private static string WeaponName(EveningWeapon weapon) => weapon switch { EveningWeapon.Gloves => "轻拳套", EveningWeapon.Stick => "练习短棍", _ => "旧护手" };
    private static string ResultName(CombatResult result) => result switch { CombatResult.Won => "胜利", CombatResult.Lost => "落败", _ => "提前收手" };
    private static string OpponentTip(EveningOpponent opponent) => opponent == EveningOpponent.Quick
        ? "看见起手先格挡，收招时近身还拳。" : "正面守势出现后可用 U 蓄力破防，或从侧面绕入。";
}
