using GeXingzhou.Domain;

namespace GeXingzhou.DomainChecks;

public static class NeighborhoodEveningBalance
{
    public static int Run()
    {
        var catalog = CombatChecks.Catalog();
        Console.WriteLine("config,first,preparation,policy,layout,bout,opponent,weapon,result,seconds,health,opening_stamina,first_contact_stamina,first_five_minimum,empty_stamina,attacks,hits,time_spent");
        foreach (var first in Enum.GetValues<EveningOpponent>())
        foreach (var route in new[] { "direct", "rest", "gloves", "stick" })
        foreach (var strategy in new[] { "advance", "guard-first" })
        foreach (var layout in new[] { -14, 0, 14 })
        {
            var run = new NeighborhoodEvening(Enum.GetValues<EveningOpponent>());
            var second = first == EveningOpponent.Quick ? EveningOpponent.Guard : EveningOpponent.Quick;
            foreach (var opponent in new[] { first, second })
            {
                if (opponent == second)
                {
                    if (route == "rest") run.Rest();
                    else if (route == "gloves") run.Borrow(EveningWeapon.Gloves);
                    else if (route == "stick") run.Borrow(EveningWeapon.Stick);
                }
                var fight = run.Preview(opponent)!;
                var match = CombatMatch.CreateEvening(catalog, fight, CombatProgress.New(catalog), new(440, 458, 660, 552));
                match.Player.X = 504;
                match.Player.Y = match.Enemies[0].Y = 505;
                match.Enemies[0].X = 596 + layout;
                var metrics = new EveningFightMetrics(match);
                if (!run.Begin(fight)) throw new InvalidOperationException("Evening matchup did not open");
                for (int frame = 0; frame < 3600 && match.Result == CombatResult.Running; frame++)
                {
                    var input = strategy == "guard-first" && match.TickCount < 90
                        ? new CombatInput(GuardHeld: true) : CombatAutomation.Decide(match);
                    match.Step(input);
                    metrics.ObserveStep();
                }
                var result = metrics.Result(fight);
                if (!run.Settle(result)) throw new InvalidOperationException("Evening matchup did not settle");
                var resolved = result.Result == CombatResult.Running ? "Timeout" : result.Result.ToString();
                Console.WriteLine(FormattableString.Invariant($"{catalog.ConfigHash},{first},{route},{strategy},{layout},{run.Fights.Count},{opponent},{fight.WeaponId},{resolved},{result.Seconds:0.00},{result.Health},{result.OpeningStamina:0.00},{result.FirstContactStamina:0.00},{result.FirstFiveSecondsMinimum:0.00},{result.EmptyStamina},{result.Attacks},{result.Hits},{NeighborhoodEvening.TimeBudget - run.TimeRemaining}"));
            }
        }
        return 0;
    }
}
