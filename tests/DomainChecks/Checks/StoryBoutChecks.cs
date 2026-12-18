using GeXingzhou.Domain;

namespace GeXingzhou.DomainChecks;

public static class StoryBoutChecks
{
    private static StoryBout Bout(int index, string mode = "street_duel", string opponent = "quick", string wave = "a1",
        string weapon = "wraps", CombatResult result = CombatResult.Won, double seconds = 12.5, int health = 80,
        int attacks = 7, int hits = 5, bool counter = false, bool charged = false, bool growth = false) =>
        new()
        {
            Id = "bout-" + index, Mode = mode, OpponentId = opponent, WaveId = wave, WeaponId = weapon, Result = result,
            Seconds = seconds, Health = health, Attacks = attacks, Hits = hits, CounterHit = counter, ChargedHit = charged,
            GrowthCredited = growth
        };

    private static WorldSnapshot Completed(params StoryBout[] bouts) =>
        new() { Stage = SliceStage.SliceComplete, Bouts = bouts };

    public static void Register(List<(string Group, string Name, Action Run)> tests)
    {
        tests.Add(("StoryBout", "OldSaveBytesKeepTwentyFields", () =>
        {
            var json = SaveMigrationFixtures.Json(StreetFixtures.V4());
            Check.True(!json.Contains("\"bouts\"", StringComparison.Ordinal), "v4 快照不应写出 bouts");
            Check.True(!json.Contains("\"evening\"", StringComparison.Ordinal), "v4 快照不应写出 evening");
            Check.Equal(LoadStatus.Loaded, new SaveV4Codec(StreetFixtures.Current()).Read(json).Status);
        }));
        tests.Add(("StoryBout", "OpponentNamesWavesAndDuelModes", () =>
        {
            Check.Equal("快手梁", StoryOpponents.Name(StoryOpponents.Quick));
            Check.Equal("钟不动", StoryOpponents.Name(StoryOpponents.Guard));
            Check.Equal("泥鳅", StoryOpponents.Name(StoryOpponents.Roamer));
            Check.Equal("周哥", StoryOpponents.Name(StoryOpponents.Leader));
            Check.Equal("未知对手", StoryOpponents.Name("未知对手"));
            Check.Equal(4, StoryOpponents.All.Count);
            Check.Equal("a1", StoryOpponents.WaveId(StoryOpponents.Quick));
            Check.Equal("b1", StoryOpponents.WaveId(StoryOpponents.Guard));
            Check.Equal("b2", StoryOpponents.WaveId(StoryOpponents.Roamer));
            Check.Equal("c2", StoryOpponents.WaveId(StoryOpponents.Leader));
            Check.Throws<ArgumentException>(() => StoryOpponents.WaveId("unknown"));
            Check.True(StoryOpponents.IsDuel("street_duel") && StoryOpponents.IsDuel("evening_duel"));
            Check.True(!StoryOpponents.IsDuel("story_spar") && !StoryOpponents.IsDuel("street_pair"));
            Check.Equal(StoryOpponents.Quick, StoryOpponents.OpponentId(EveningOpponent.Quick));
            Check.Equal(StoryOpponents.Guard, StoryOpponents.OpponentId(EveningOpponent.Guard));
            Check.Equal(StoryOpponents.Roamer, StoryOpponents.OpponentId(EveningOpponent.Roamer));
            Check.Equal(StoryOpponents.Leader, StoryOpponents.OpponentId(EveningOpponent.Leader));
            Check.Equal(EveningOpponent.Quick, StoryOpponents.ToEveningOpponent(StoryOpponents.Quick));
            Check.Equal(EveningOpponent.Guard, StoryOpponents.ToEveningOpponent(StoryOpponents.Guard));
            Check.Equal(EveningOpponent.Roamer, StoryOpponents.ToEveningOpponent(StoryOpponents.Roamer));
            Check.Equal(EveningOpponent.Leader, StoryOpponents.ToEveningOpponent(StoryOpponents.Leader));
            Check.Equal("b2", new EveningFight(EveningOpponent.Roamer, EveningWeapon.Wraps, 0, false).WaveId);
            Check.Equal("c2", new EveningFight(EveningOpponent.Leader, EveningWeapon.Wraps, 0, false).WaveId);
        }));
        tests.Add(("StoryBout", "EnemyNamesMatchStoryOpponents", () =>
        {
            var catalog = CombatChecks.Catalog();
            Check.Equal(6, catalog.Enemies.Count);
            foreach (var id in StoryOpponents.All)
                Check.True(catalog.Enemies.Any(enemy => enemy.Id == id && enemy.Name == StoryOpponents.Name(id)), id + " 的配置名应与外号一致");
        }));
        tests.Add(("StoryBout", "PolicyAcceptsSequentialBouts", () =>
        {
            Check.True(StoryBoutPolicy.Validate(Completed(
                Bout(1, "street_duel"),
                Bout(2, "street_pair", StoryOpponents.Roamer, "b2"),
                Bout(3, "evening_duel", StoryOpponents.Guard, "b1", "stick", CombatResult.Lost))) == null, "合法战绩应通过");
            var spar = new WorldSnapshot { Stage = SliceStage.CandyHeyDelivered, Bouts = new[] { Bout(1, "story_spar") } };
            Check.True(StoryBoutPolicy.Validate(spar) == null, "递糖后的试两招应通过");
            var areaDouble = Completed(Bout(1, "street_pair", StoryOpponents.Roamer, "b2", attacks: 1, hits: 2));
            Check.True(StoryBoutPolicy.Validate(areaDouble) == null, "范围技一发双中不应被拒绝");
            Check.True(StoryBoutPolicy.Validate(new WorldSnapshot { Stage = SliceStage.SliceComplete, Bouts = Array.Empty<StoryBout>() }) == null, "空战绩应通过");
        }));
        tests.Add(("StoryBout", "PolicyRejectsMissingBouts", () =>
            Check.True(StoryBoutPolicy.Validate(new WorldSnapshot { Stage = SliceStage.SliceComplete }) != null, "缺 bouts 应被拒绝")));
        tests.Add(("StoryBout", "PolicyRejectsBrokenId", () =>
            Check.True(StoryBoutPolicy.Validate(Completed(Bout(2))) != null, "编号不连续应被拒绝")));
        tests.Add(("StoryBout", "PolicyRejectsUnknownMode", () =>
            Check.True(StoryBoutPolicy.Validate(Completed(Bout(1, "practice"))) != null, "未知模式应被拒绝")));
        tests.Add(("StoryBout", "PolicyRejectsUnknownOpponent", () =>
            Check.True(StoryBoutPolicy.Validate(Completed(Bout(1, opponent: "boss"))) != null, "未知对手应被拒绝")));
        tests.Add(("StoryBout", "PolicyRejectsWaveMismatch", () =>
            Check.True(StoryBoutPolicy.Validate(Completed(Bout(1, wave: "b1"))) != null, "波次与对手不一致应被拒绝")));
        tests.Add(("StoryBout", "PolicyRejectsUnknownWeapon", () =>
            Check.True(StoryBoutPolicy.Validate(Completed(Bout(1, weapon: "club"))) != null, "未知武器应被拒绝")));
        tests.Add(("StoryBout", "PolicyRejectsUndefinedResult", () =>
            Check.True(StoryBoutPolicy.Validate(Completed(Bout(1, result: (CombatResult)7))) != null, "未定义结果应被拒绝")));
        tests.Add(("StoryBout", "PolicyRejectsBadNumbers", () =>
        {
            Check.True(StoryBoutPolicy.Validate(Completed(Bout(1, seconds: double.NaN))) != null, "秒数非有限应被拒绝");
            Check.True(StoryBoutPolicy.Validate(Completed(Bout(1, seconds: -1))) != null, "负秒数应被拒绝");
            Check.True(StoryBoutPolicy.Validate(Completed(Bout(1, health: -1))) != null, "负生命应被拒绝");
            Check.True(StoryBoutPolicy.Validate(Completed(Bout(1, attacks: -1))) != null, "负出手应被拒绝");
            Check.True(StoryBoutPolicy.Validate(Completed(Bout(1, hits: -1))) != null, "负命中应被拒绝");
        }));
        tests.Add(("StoryBout", "PolicyRejectsStageMismatch", () =>
        {
            var early = new WorldSnapshot { Stage = SliceStage.CandyHeyDelivered, Bouts = new[] { Bout(1, "street_duel") } };
            Check.True(StoryBoutPolicy.Validate(early) != null, "未通关的街边对练应被拒绝");
            var tooEarly = new WorldSnapshot { Stage = SliceStage.CandyHeyPending, Bouts = new[] { Bout(1, "story_spar") } };
            Check.True(StoryBoutPolicy.Validate(tooEarly) != null, "递糖前的试两招应被拒绝");
        }));
        tests.Add(("StoryBout", "MetricsCountsPlayerHitsEveryStep", () =>
        {
            var catalog = CombatChecks.Catalog();
            var match = new CombatMatch(catalog, CombatProgress.New(catalog), "a1");
            match.Enemies[0].X = match.Player.X + 45; match.Enemies[0].Y = match.Player.Y;
            var metrics = new StoryBoutMetrics(match);
            var expected = 0;
            match.Step(new CombatInput(LightPressed: true));
            for (var i = 0; i < 12; i++)
            {
                expected += match.Events.Count(e => e.SourceId == match.Player.Id && e.Damage > 0 && e.Kind is "hit" or "break" or "down");
                metrics.ObserveStep();
                match.Step(default);
            }
            Check.True(expected >= 1, "这一段应至少产生一次玩家有效命中");
            Check.Equal(expected, metrics.Hits);
            Check.True(!metrics.ChargedHit, "轻击不应记成蓄力命中");
            Check.Equal(match.Statistics.LightAttacks + match.Statistics.HeavyAttacks + match.Statistics.AreaCasts,
                StoryBoutMetrics.CountAttacks(match.Statistics));
        }));
        tests.Add(("StoryBout", "EveningNullIsAccepted", () =>
            Check.True(EveningStatePolicy.Validate(new WorldSnapshot(), StreetFixtures.Current()) == null, "当晚为空应放行")));
        tests.Add(("StoryBout", "EveningRejectsSceneAndStage", () =>
        {
            var state = new EveningRunState("convenience_street", new Position2(240, 520), 6, 0, false, null, null,
                new[] { EveningOpponent.Quick }, Array.Empty<EveningOpponent>(), Array.Empty<EveningFightRecord>());
            Check.True(EveningStatePolicy.Validate(new WorldSnapshot { SceneId = "soup_shop", Stage = SliceStage.SliceComplete, Evening = state }, StreetFixtures.Current()) != null, "当晚不在便利店街应被拒绝");
            Check.True(EveningStatePolicy.Validate(new WorldSnapshot { SceneId = "convenience_street", Stage = SliceStage.CandyHeyDelivered, Evening = state }, StreetFixtures.Current()) != null, "未通关的当晚应被拒绝");
            Check.True(EveningStatePolicy.Validate(new WorldSnapshot { SceneId = "convenience_street", Stage = SliceStage.SliceComplete, Evening = state }, StreetFixtures.Current()) == null, "合法当晚应通过");
        }));
        tests.Add(("StoryBout", "EveningRejectsRangesAndPool", () =>
        {
            WorldSnapshot With(EveningRunState state) => new() { SceneId = "convenience_street", Stage = SliceStage.SliceComplete, Evening = state };
            var origin = new Position2(240, 520);
            var opponents = new[] { EveningOpponent.Quick, EveningOpponent.Guard };
            Check.True(EveningStatePolicy.Validate(With(new("convenience_street", origin, 7, 0, false, null, null, opponents, Array.Empty<EveningOpponent>(), Array.Empty<EveningFightRecord>())), StreetFixtures.Current()) != null, "时间超上限应被拒绝");
            Check.True(EveningStatePolicy.Validate(With(new("convenience_street", origin, 6, 61, false, null, null, opponents, Array.Empty<EveningOpponent>(), Array.Empty<EveningFightRecord>())), StreetFixtures.Current()) != null, "疲劳超上限应被拒绝");
            Check.True(EveningStatePolicy.Validate(With(new("convenience_street", new Position2(800, 400), 6, 0, false, null, null, opponents, Array.Empty<EveningOpponent>(), Array.Empty<EveningFightRecord>())), StreetFixtures.Current()) != null, "起点在障碍里应被拒绝");
            Check.True(EveningStatePolicy.Validate(With(new("convenience_street", origin, 6, 0, false, EveningWeapon.Gloves, EveningWeapon.Stick, opponents, Array.Empty<EveningOpponent>(), Array.Empty<EveningFightRecord>())), StreetFixtures.Current()) == null, "合法借用武器应通过");
            Check.True(EveningStatePolicy.Validate(With(new("convenience_street", origin, 6, 0, false, null, null, Array.Empty<EveningOpponent>(), Array.Empty<EveningOpponent>(), Array.Empty<EveningFightRecord>())), StreetFixtures.Current()) != null, "空对手池应被拒绝");
            Check.True(EveningStatePolicy.Validate(With(new("convenience_street", origin, 6, 0, false, null, null, opponents, new[] { EveningOpponent.Quick }, Array.Empty<EveningFightRecord>())), StreetFixtures.Current()) == null, "合法观察记录应通过");
        }));
        tests.Add(("StoryBout", "EveningRejectsTooManyFights", () =>
        {
            WorldSnapshot With(EveningRunState state) => new() { SceneId = "convenience_street", Stage = SliceStage.SliceComplete, Evening = state };
            var origin = new Position2(240, 520);
            var opponents = new[] { EveningOpponent.Quick, EveningOpponent.Guard };
            var fight = new EveningFight(EveningOpponent.Quick, EveningWeapon.Wraps, 0, false);
            EveningRunState WithFights(int count) => new("convenience_street", origin, 0, 0, false, null, null, opponents,
                Array.Empty<EveningOpponent>(),
                Enumerable.Range(0, count).Select(_ => new EveningFightRecord(fight, CombatResult.Won, 1, 80, 100, null, 90, 0)).ToArray());
            Check.True(EveningStatePolicy.Validate(With(WithFights(NeighborhoodEvening.MaxFights)), StreetFixtures.Current()) == null,
                "上限内的约战记录应通过");
            Check.True(EveningStatePolicy.Validate(With(WithFights(NeighborhoodEvening.MaxFights + 1)), StreetFixtures.Current()) != null,
                "超过上限的约战记录应被拒绝");
        }));
        tests.Add(("StoryBout", "EveningRejectsPoolWeaponsAndRecords", () =>
        {
            WorldSnapshot With(EveningRunState state) => new() { SceneId = "convenience_street", Stage = SliceStage.SliceComplete, Evening = state };
            var origin = new Position2(240, 520);
            var opponents = new[] { EveningOpponent.Quick, EveningOpponent.Guard };
            var fight = new EveningFight(EveningOpponent.Quick, EveningWeapon.Wraps, 0, false);
            EveningRunState State(EveningWeapon? borrowed = null, EveningWeapon? next = null, IReadOnlyList<EveningOpponent>? pool = null,
                IReadOnlyList<EveningOpponent>? seen = null, IReadOnlyList<EveningFightRecord>? fights = null) =>
                new("convenience_street", origin, 6, 0, false, borrowed, next, pool ?? opponents, seen ?? Array.Empty<EveningOpponent>(),
                    fights ?? Array.Empty<EveningFightRecord>());
            EveningFightRecord Record(CombatResult result = CombatResult.Won, double seconds = 1, int health = 80, double opening = 100,
                double? firstContact = null, double firstFive = 90, int empty = 0, int attacks = 0, int hits = 0) =>
                new(fight, result, seconds, health, opening, firstContact, firstFive, empty, attacks, hits);
            bool Rejected(EveningRunState state) => EveningStatePolicy.Validate(With(state), StreetFixtures.Current()) != null;
            Check.True(Rejected(State(pool: new[] { EveningOpponent.Quick, EveningOpponent.Quick })), "对手池重复应被拒绝");
            Check.True(Rejected(State(pool: new[] { (EveningOpponent)7 })), "未定义对手应被拒绝");
            Check.True(Rejected(State(seen: new[] { (EveningOpponent)7 })), "观察记录超出对手池应被拒绝");
            Check.True(Rejected(State(borrowed: EveningWeapon.Wraps)), "默认护手不能当作借用武器");
            Check.True(Rejected(State(next: EveningWeapon.Wraps)), "下一场武器不能是默认护手");
            Check.True(Rejected(State(fights: new[] { Record(result: (CombatResult)7) })), "未定义约战结果应被拒绝");
            Check.True(Rejected(State(fights: new[] { Record(seconds: double.NaN) })), "非有限秒数应被拒绝");
            Check.True(Rejected(State(fights: new[] { Record(health: -1) })), "负生命应被拒绝");
            Check.True(Rejected(State(fights: new[] { Record(empty: -1) })), "负空耐力次数应被拒绝");
            Check.True(Rejected(State(fights: new[] { Record(attacks: -1) })), "负出手数应被拒绝");
            Check.True(Rejected(State(fights: new[] { Record(hits: -1) })), "负命中数应被拒绝");
            Check.True(Rejected(State(fights: new[] { Record(opening: double.NaN) })), "非有限开局耐力应被拒绝");
            Check.True(Rejected(State(fights: new[] { Record(firstContact: double.NaN) })), "非有限首次接触耐力应被拒绝");
            Check.True(Rejected(State(fights: new[] { Record(firstFive: double.NaN) })), "非有限前五秒最低耐力应被拒绝");
            Check.True(Rejected(State(fights: new[] { new EveningFightRecord(fight with { Fatigue = 61 }, CombatResult.Won, 1, 80, 100, null, 90, 0) })),
                "约战疲劳超上限应被拒绝");
            Check.True(Rejected(State(fights: new[] { (EveningFightRecord)null! })), "空约战记录应被拒绝");
            Check.True(Rejected(State(fights: new[] { new EveningFightRecord(null!, CombatResult.Won, 1, 80, 100, null, 90, 0) })), "约战缺对局应被拒绝");
            Check.True(Rejected(new EveningRunState("convenience_street", origin, 6, 0, false, null, null, null!,
                Array.Empty<EveningOpponent>(), Array.Empty<EveningFightRecord>())), "缺对手池应被拒绝");
            Check.True(Rejected(new EveningRunState("convenience_street", origin, 6, 0, false, null, null, opponents,
                null!, Array.Empty<EveningFightRecord>())), "缺观察记录应被拒绝");
            Check.True(Rejected(new EveningRunState("convenience_street", origin, 6, 0, false, null, null, opponents,
                Array.Empty<EveningOpponent>(), null!)), "缺约战记录应被拒绝");
            Check.True(EveningStatePolicy.Validate(With(State()), StreetFixtures.Current()) == null, "合法当晚应通过");
        }));
        tests.Add(("StoryBout", "JournalNoBouts", () =>
        {
            var view = JournalProjection.Build(new WorldSnapshot());
            Check.Equal(0, view.History.Count(x => x.Id.StartsWith("bout-", StringComparison.Ordinal)));
        }));
        tests.Add(("StoryBout", "JournalSingleBout", () =>
        {
            var view = JournalProjection.Build(Completed(Bout(1)));
            var entry = view.History.Single(x => x.Id == "bout-quick");
            Check.Equal("和快手梁打了 1 局 · 1 胜", entry.Title);
            Check.Equal("最近一场 · 胜 · 12.5 秒 · 命中 5/7", entry.Body);
        }));
        tests.Add(("StoryBout", "JournalSameOpponentThree", () =>
        {
            var view = JournalProjection.Build(Completed(
                Bout(1, result: CombatResult.Won), Bout(2, result: CombatResult.Lost), Bout(3, result: CombatResult.Won, seconds: 9, attacks: 3, hits: 2)));
            var entry = view.History.Single(x => x.Id == "bout-quick");
            Check.Equal("和快手梁打了 3 局 · 2 胜 1 负", entry.Title);
            Check.Equal("最近一场 · 胜 · 9.0 秒 · 命中 2/3", entry.Body);
        }));
        tests.Add(("StoryBout", "JournalOnlyStops", () =>
        {
            var view = JournalProjection.Build(Completed(Bout(1, result: CombatResult.Running)));
            var entry = view.History.Single(x => x.Id == "bout-quick");
            Check.Equal("和快手梁打了 1 局 · 1 次收手", entry.Title);
            Check.Equal("最近一场 · 收手 · 12.5 秒 · 命中 5/7", entry.Body);
        }));
        tests.Add(("StoryBout", "JournalFourOpponentsAfterFacts", () =>
        {
            var snapshot = Completed(
                Bout(1, "street_duel", StoryOpponents.Quick, "a1"),
                Bout(2, "street_pair", StoryOpponents.Roamer, "b2"),
                Bout(3, "evening_duel", StoryOpponents.Guard, "b1", "stick", CombatResult.Lost),
                Bout(4, "street_duel", StoryOpponents.Leader, "c2"),
                Bout(5, "street_duel", StoryOpponents.Quick, "a1"))
                with { CompletedActions = new HashSet<string> { "candy.hey.delivered:hey-1", "slice.complete:slice-1" } };
            var view = JournalProjection.Build(snapshot);
            var ids = view.History.Select(x => x.Id).ToArray();
            Check.Equal("bout-quick,bout-roamer,bout-guard,bout-leader", string.Join(',', ids.Where(x => x.StartsWith("bout-", StringComparison.Ordinal))));
            Check.True(ids.Take(ids.Length - 4).All(x => !x.StartsWith("bout-", StringComparison.Ordinal)), "战绩条目必须排在固定条目之后");
            Check.Equal("和周哥打了 1 局 · 1 胜", view.History.Single(x => x.Id == "bout-leader").Title);
            Check.True(JournalProjection.EndReflection(snapshot).Contains("和周哥打了 1 局"), "收尾卡应带上战绩");
        }));
    }
}
