using GeXingzhou.Domain;

namespace GeXingzhou.DomainChecks;

public static class NeighborhoodEveningChecks
{
    public static void Register(List<(string, string, Action)> tests)
    {
        tests.Add(("NeighborhoodEvening", "BothOrdersAndRestBudget", () =>
        {
            var catalog = CombatChecks.Catalog();
            var progress = CombatProgress.New(catalog);
            foreach (var first in Enum.GetValues<EveningOpponent>())
            {
                var second = first == EveningOpponent.Quick ? EveningOpponent.Guard : EveningOpponent.Quick;
                var evening = new NeighborhoodEvening(Enum.GetValues<EveningOpponent>());
                var initial = evening.Preview(first)!;
                var match = CombatMatch.CreateEvening(catalog, initial, progress);
                Check.Equal(100d, match.Player.Stamina);
                Check.Equal(6, evening.TimeRemaining);
                Check.True(evening.Begin(initial));
                Check.True(!evening.Begin(initial));
                Check.True(evening.Settle(new EveningFightRecord(initial, CombatResult.Lost, 1, 0, 100, null, 60, 0)));
                Check.True(!evening.Settle(new EveningFightRecord(initial, CombatResult.Lost, 1, 0, 100, null, 60, 0)));
                Check.Equal(30, evening.Fatigue);
                Check.Equal(70d, CombatMatch.CreateEvening(catalog, evening.Preview(second)!, progress).Player.Stamina);
                Check.True(evening.Rest());
                Check.True(!evening.Rest());
                Check.Equal(90d, CombatMatch.CreateEvening(catalog, evening.Preview(second)!, progress).Player.Stamina);
                Check.Equal(3, evening.TimeRemaining);
                Check.True(evening.Preview(first) == null);
            }
        }));
        tests.Add(("NeighborhoodEvening", "BorrowObservationAndStalePreview", () =>
        {
            var catalog = CombatChecks.Catalog();
            var progress = CombatProgress.New(catalog);
            var evening = new NeighborhoodEvening(Enum.GetValues<EveningOpponent>());
            Check.True(!evening.Rest());
            Check.Equal(6, evening.TimeRemaining);
            var stale = evening.Preview(EveningOpponent.Guard)!;
            Check.True(evening.Observe(EveningOpponent.Guard));
            Check.True(!evening.Observe(EveningOpponent.Guard));
            Check.True(evening.Borrow(EveningWeapon.Stick));
            Check.True(!evening.Borrow(EveningWeapon.Gloves));
            Check.True(!evening.Begin(stale));
            var prepared = evening.Preview(EveningOpponent.Guard)!;
            Check.True(prepared.Observed);
            var match = CombatMatch.CreateEvening(catalog, prepared, progress);
            Check.Equal("guard", match.Enemies.Single().Enemy!.Id);
            Check.Equal("stick", match.Player.Stats.Weapon.Id);
            Check.True(evening.Begin(prepared));
            Check.True(evening.Settle(new EveningFightRecord(prepared, CombatResult.Running, .5, 100, 100, null, 100, 0)));
            var second = evening.Preview(EveningOpponent.Quick)!;
            Check.Equal(EveningWeapon.Wraps, second.Weapon);
            Check.True(!second.Observed);
            Check.True(evening.Begin(second));
            Check.Equal(0, evening.TimeRemaining);
            Check.True(!evening.IsComplete);
            Check.True(evening.Settle(new EveningFightRecord(second, CombatResult.Won, 2, 80, 70, 72, 40, 0)));
            Check.True(evening.IsComplete);
            Check.Equal(60, evening.Fatigue);
        }));
        tests.Add(("NeighborhoodEvening", "UnspendableTimeAndRepeat", () =>
        {
            var evening = new NeighborhoodEvening(new[] { EveningOpponent.Quick, EveningOpponent.Guard });
            var first = evening.Preview(EveningOpponent.Quick)!;
            Check.True(evening.Begin(first));
            Check.True(evening.Settle(new EveningFightRecord(first, CombatResult.Running, .5, 100, 100, null, 100, 0)));
            Check.True(evening.Rest());
            Check.True(evening.Borrow(EveningWeapon.Gloves));
            Check.True(evening.Observe(EveningOpponent.Guard));
            Check.Equal(1, evening.TimeRemaining);
            Check.True(evening.IsComplete);
            Check.True(evening.Preview(EveningOpponent.Guard) == null);
            Check.Equal(6, new NeighborhoodEvening(Enum.GetValues<EveningOpponent>()).TimeRemaining);
        }));
        tests.Add(("NeighborhoodEvening", "StateRoundTripsFresh", () =>
        {
            var evening = new NeighborhoodEvening(Enum.GetValues<EveningOpponent>());
            var restored = NeighborhoodEvening.FromState(evening.ToState("convenience_street", new Position2(240, 520)));
            Check.Equal(6, restored.TimeRemaining);
            Check.Equal(0, restored.Fatigue);
            Check.True(!restored.Rested && restored.Borrowed == null && restored.NextWeapon == null, "新的一晚不应带借用或休息");
            Check.Equal(0, restored.Fights.Count);
            Check.Equal(4, restored.Opponents.Count);
            Check.True(!restored.IsComplete, "新的一晚不应直接结算");
            Check.True(restored.Preview(EveningOpponent.Quick) is { Weapon: EveningWeapon.Wraps, Observed: false }, "新的一晚应能约战快拳手");
        }));
        tests.Add(("NeighborhoodEvening", "StateRoundTripsAfterPreparationAndFight", () =>
        {
            var evening = new NeighborhoodEvening(Enum.GetValues<EveningOpponent>());
            Check.True(evening.Observe(EveningOpponent.Guard));
            Check.True(evening.Borrow(EveningWeapon.Stick));
            var fight = evening.Preview(EveningOpponent.Guard)!;
            Check.True(evening.Begin(fight));
            Check.True(evening.Settle(new EveningFightRecord(fight, CombatResult.Lost, 3, 0, 100, null, 80, 0)));
            var state = evening.ToState("convenience_street", new Position2(240, 520));
            Check.Equal(2, state.TimeRemaining);
            Check.Equal(30, state.Fatigue);
            var restored = NeighborhoodEvening.FromState(state);
            Check.Equal(2, restored.TimeRemaining);
            Check.Equal(30, restored.Fatigue);
            Check.True(!restored.Rested && restored.Borrowed == EveningWeapon.Stick && restored.NextWeapon == null, "借用只管下一场");
            Check.True(restored.Observed.Count == 1 && restored.Observed.Contains(EveningOpponent.Guard), "观察记录应保留");
            Check.Equal(1, restored.Fights.Count);
            Check.True(restored.Preview(EveningOpponent.Guard) == null, "打过的不应再约");
            Check.True(restored.CanRest && !restored.CanBorrow && !restored.CanObserve(EveningOpponent.Guard) && restored.CanObserve(EveningOpponent.Quick),
                "读回后的可做事项");
            Check.True(restored.Preview(EveningOpponent.Quick) is { Weapon: EveningWeapon.Wraps, Fatigue: 30, Observed: false },
                "下一场应回到旧护手并带疲劳");
            Check.True(!restored.IsComplete, "还剩两格不应结算");
        }));
        tests.Add(("NeighborhoodEvening", "TwoFightsKeepPreparationOpen", () =>
        {
            Check.Equal(3, NeighborhoodEvening.MaxFights);
            var evening = new NeighborhoodEvening(new[] { EveningOpponent.Quick, EveningOpponent.Guard });
            foreach (var opponent in new[] { EveningOpponent.Quick, EveningOpponent.Guard })
            {
                var fight = evening.Preview(opponent)!;
                Check.True(evening.Begin(fight));
                Check.True(evening.Settle(new EveningFightRecord(fight, CombatResult.Won, 2, 60, 100, null, 70, 0)));
            }
            Check.Equal(2, evening.TimeRemaining);
            Check.Equal(60, evening.Fatigue);
            Check.True(evening.CanRest && evening.CanBorrow, "打完两名对手仍应能准备");
            Check.True(!evening.IsComplete, "还能准备时不应结算");
            Check.True(evening.Rest());
            Check.True(evening.Borrow(EveningWeapon.Gloves));
            Check.Equal(0, evening.TimeRemaining);
            Check.Equal(40, evening.Fatigue);
            Check.True(evening.IsComplete, "时间用完且无可做之事应结算");
        }));
        tests.Add(("NeighborhoodEvening", "StateSurvivesRepositoryRoundTrip", () =>
        {
            var navigation = StreetFixtures.Current();
            var origin = new Position2(240, 520);
            var evening = new NeighborhoodEvening(Enum.GetValues<EveningOpponent>());
            Check.True(evening.Observe(EveningOpponent.Quick));
            var fight = evening.Preview(EveningOpponent.Guard)!;
            Check.True(evening.Begin(fight));
            Check.True(evening.Settle(new EveningFightRecord(fight, CombatResult.Running, 1.5, 90, 100, null, 95, 0, 3, 2, true, false)));
            var upgraded = SaveV5Adapter.Upgrade(SaveMigrationFixtures.LegacyMemory(FoodChoice.Take, true),
                CommunityFixtures.FrozenV2(), StreetFixtures.FrozenV3(), navigation);
            Check.Equal(LoadStatus.Loaded, upgraded.Status);
            var snapshot = upgraded.Snapshot! with
            {
                SceneId = "convenience_street",
                PlayerPosition = origin,
                Evening = evening.ToState("convenience_street", origin)
            };
            var repository = new SaveRepository(SaveMigrationFixtures.DirectoryFor("evening-resume"), "auto", new SaveV5Codec(navigation));
            Check.True(repository.Save(snapshot).Success, "带当晚状态的存档应能写入");
            var loaded = repository.Load();
            Check.Equal(LoadStatus.Loaded, loaded.Status);
            var state = loaded.Snapshot!.Evening!;
            Check.Equal("convenience_street", state.SceneId);
            Check.Equal(origin, state.Origin);
            Check.Equal(3, state.TimeRemaining);
            Check.Equal(30, state.Fatigue);
            Check.Equal(4, state.Opponents.Count);
            Check.Equal(1, state.Fights.Count);
            Check.Equal(CombatResult.Running, state.Fights[0].Result);
            Check.True(state.Fights[0].CounterHit && state.Fights[0].Hits == 2 && state.Fights[0].Attacks == 3, "约战数值应原样读回");
            Check.True(state.Observed.SequenceEqual(new[] { EveningOpponent.Quick }), "观察记录应原样读回");
            var restored = NeighborhoodEvening.FromState(state);
            Check.True(restored.CanObserve(EveningOpponent.Quick) == evening.CanObserve(EveningOpponent.Quick) &&
                restored.CanObserve(EveningOpponent.Guard) == evening.CanObserve(EveningOpponent.Guard) &&
                !restored.CanObserve(EveningOpponent.Quick) && !restored.CanObserve(EveningOpponent.Guard),
                "读回后可观察项应与原实例一致：已观察的快拳手与已约战的守势手都不能再观察");
        }));
        tests.Add(("NeighborhoodEvening", "FourOpponentPoolStopsAtMaxFights", () =>
        {
            var evening = new NeighborhoodEvening(Enum.GetValues<EveningOpponent>());
            Check.Equal(4, evening.Opponents.Count);
            foreach (var opponent in new[] { EveningOpponent.Quick, EveningOpponent.Guard, EveningOpponent.Roamer })
            {
                var fight = evening.Preview(opponent)!;
                Check.True(evening.Begin(fight));
                Check.True(evening.Settle(new EveningFightRecord(fight, CombatResult.Won, 2, 60, 100, null, 70, 0)));
            }
            Check.Equal(0, evening.TimeRemaining);
            Check.True(evening.Preview(EveningOpponent.Leader) == null, "时间用完后不应再约第四名");
            Check.True(evening.IsComplete, "打满三场应结算");
        }));
    }
}
