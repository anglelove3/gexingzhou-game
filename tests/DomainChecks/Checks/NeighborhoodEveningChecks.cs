using GeXingzhou.Domain;

namespace GeXingzhou.DomainChecks;

public static class NeighborhoodEveningChecks
{
    public static void Register(List<(string, string, Action)> tests)
    {
        tests.Add(("NeighborhoodEvening", "BothOrdersAndRestBudget", () =>
        {
            var catalog = CombatChecks.Catalog();
            foreach (var first in Enum.GetValues<EveningOpponent>())
            {
                var second = first == EveningOpponent.Quick ? EveningOpponent.Guard : EveningOpponent.Quick;
                var evening = new NeighborhoodEvening();
                var initial = evening.Preview(first)!;
                var match = CombatMatch.CreateEvening(catalog, initial);
                Check.Equal(100d, match.Player.Stamina);
                Check.Equal(6, evening.TimeRemaining);
                Check.True(evening.Begin(initial));
                Check.True(!evening.Begin(initial));
                Check.True(evening.Settle(new EveningFightRecord(initial, CombatResult.Lost, 1, 0, 100, null, 60, 0)));
                Check.True(!evening.Settle(new EveningFightRecord(initial, CombatResult.Lost, 1, 0, 100, null, 60, 0)));
                Check.Equal(30, evening.Fatigue);
                Check.Equal(70d, CombatMatch.CreateEvening(catalog, evening.Preview(second)!).Player.Stamina);
                Check.True(evening.Rest());
                Check.True(!evening.Rest());
                Check.Equal(90d, CombatMatch.CreateEvening(catalog, evening.Preview(second)!).Player.Stamina);
                Check.Equal(3, evening.TimeRemaining);
                Check.True(evening.Preview(first) == null);
            }
        }));
        tests.Add(("NeighborhoodEvening", "BorrowObservationAndStalePreview", () =>
        {
            var catalog = CombatChecks.Catalog();
            var evening = new NeighborhoodEvening();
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
            var match = CombatMatch.CreateEvening(catalog, prepared);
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
            var evening = new NeighborhoodEvening();
            var first = evening.Preview(EveningOpponent.Quick)!;
            Check.True(evening.Begin(first));
            Check.True(evening.Settle(new EveningFightRecord(first, CombatResult.Running, .5, 100, 100, null, 100, 0)));
            Check.True(evening.Rest());
            Check.True(evening.Borrow(EveningWeapon.Gloves));
            Check.True(evening.Observe(EveningOpponent.Guard));
            Check.Equal(1, evening.TimeRemaining);
            Check.True(evening.IsComplete);
            Check.True(evening.Preview(EveningOpponent.Guard) == null);
            Check.Equal(6, new NeighborhoodEvening().TimeRemaining);
        }));
    }
}
