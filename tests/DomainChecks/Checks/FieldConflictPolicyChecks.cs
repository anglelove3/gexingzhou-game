using GeXingzhou.Domain;

namespace GeXingzhou.DomainChecks;

public static class FieldConflictPolicyChecks
{
    private static void ThrowsWith(Action action, string message)
    {
        try { action(); }
        catch (ArgumentException ex)
        {
            if (ex.Message == message) return;
            throw new Exception($"Expected \"{message}\" but got \"{ex.Message}\".");
        }
        throw new Exception($"Expected ArgumentException \"{message}\" but nothing was thrown.");
    }

    public static void Register(List<(string, string, Action)> tests)
    {
        tests.Add(("FieldConflict", "ResolveFivePathMatrix", () =>
        {
            var expected = new (string Method, FieldConflictFightOutcome? Outcome, string ResultCode, string Closure, string Key)[]
            {
                (FieldConflictPolicy.Fight, FieldConflictFightOutcome.Won, "fight_won", "grandma_stop", "field.father.fight_won"),
                (FieldConflictPolicy.Fight, FieldConflictFightOutcome.Lost, "fight_lost", "grandma_stop", "field.father.fight_lost"),
                (FieldConflictPolicy.Fight, FieldConflictFightOutcome.Abandoned, "stopped", "grandma_stop", "field.father.stopped"),
                (FieldConflictPolicy.Stop, null, "stopped", "agreed", "field.father.stopped"),
                (FieldConflictPolicy.Talk, null, "talked", "agreed", "field.father.talked"),
                (FieldConflictPolicy.Grandma, null, "grandma_called", "grandma_stop", "field.father.grandma_called"),
                (FieldConflictPolicy.Contact, null, "contact_made", "agreed", "field.father.contact_made")
            };
            foreach (var row in expected)
            {
                var resolved = FieldConflictPolicy.Resolve(row.Method, row.Outcome);
                FieldConflictPolicy.Validate(resolved);
                Check.Equal(row.Method, resolved.Method);
                Check.Equal(row.ResultCode, resolved.ResultCode);
                Check.Equal(row.Closure, resolved.Closure);
                Check.Equal<FieldConflictFightOutcome?>(row.Outcome, resolved.FightOutcome);
                Check.Equal("unchanged", resolved.LandResult);
                Check.Equal(row.Key, resolved.FatherResponseKey);
                Check.True(!resolved.ResolvesMainEnding, "荒地冲突不能解决主线终局");
                Check.True(FieldConflictPolicy.Closures.Contains(resolved.Closure), "荒地冲突收束只能是奶奶叫停或谈妥");
                Check.Equal(row.Method == FieldConflictPolicy.Fight, resolved.FightOutcome.HasValue);
            }
            Check.Equal("fight,stop,talk,grandma,contact", string.Join(",", FieldConflictPolicy.Methods));
            Check.Equal("grandma_stop,agreed", string.Join(",", FieldConflictPolicy.Closures));
            var fightClosures = expected.Where(r => r.Method == FieldConflictPolicy.Fight)
                .Select(r => FieldConflictPolicy.Resolve(r.Method, r.Outcome)).ToArray();
            Check.True(fightClosures.All(c => c.Closure == "grandma_stop" && c.LandResult == "unchanged" && !c.ResolvesMainEnding),
                "动手输赢都必须停在奶奶叫停且荒地不变");
            Check.Equal(3, fightClosures.Select(c => c.FatherResponseKey).Distinct().Count());
        }));

        tests.Add(("FieldConflict", "ResolveRejectsInvalidInput", () =>
        {
            ThrowsWith(() => FieldConflictPolicy.Resolve(FieldConflictPolicy.Fight), "战斗结算结果不合法。");
            ThrowsWith(() => FieldConflictPolicy.Resolve(FieldConflictPolicy.Fight, (FieldConflictFightOutcome)9), "战斗结算结果不合法。");
            ThrowsWith(() => FieldConflictPolicy.Resolve(FieldConflictPolicy.Stop, FieldConflictFightOutcome.Won), "未进入战斗的路径不能携带战斗结果。");
            ThrowsWith(() => FieldConflictPolicy.Resolve(FieldConflictPolicy.Talk, FieldConflictFightOutcome.Abandoned), "未进入战斗的路径不能携带战斗结果。");
            ThrowsWith(() => FieldConflictPolicy.Resolve(FieldConflictPolicy.Grandma, FieldConflictFightOutcome.Lost), "未进入战斗的路径不能携带战斗结果。");
            ThrowsWith(() => FieldConflictPolicy.Resolve(FieldConflictPolicy.Contact, FieldConflictFightOutcome.Won), "未进入战斗的路径不能携带战斗结果。");
            ThrowsWith(() => FieldConflictPolicy.Resolve("win"), "未知处理路径 win");
            ThrowsWith(() => FieldConflictPolicy.Resolve(""), "未知处理路径 ");
            ThrowsWith(() => FieldConflictPolicy.Resolve(null!), "未知处理路径 ");
        }));

        tests.Add(("FieldConflict", "ValidateRejectsTamperedClosure", () =>
        {
            var fightWon = FieldConflictPolicy.Resolve(FieldConflictPolicy.Fight, FieldConflictFightOutcome.Won);
            var stop = FieldConflictPolicy.Resolve(FieldConflictPolicy.Stop);
            ThrowsWith(() => FieldConflictPolicy.Validate(null!), "冲突收束不能为空。");
            foreach (var bad in new[]
            {
                fightWon with { ResultCode = "land_taken" },
                fightWon with { Closure = "agreed" },
                fightWon with { Closure = "land_back" },
                fightWon with { FightOutcome = null },
                fightWon with { FightOutcome = FieldConflictFightOutcome.Lost },
                fightWon with { LandResult = "returned" },
                fightWon with { FatherResponseKey = "field.father.other" },
                fightWon with { ResolvesMainEnding = true },
                fightWon with { Method = "talk" },
                stop with { FightOutcome = FieldConflictFightOutcome.Won },
                stop with { ResultCode = "fight_won" },
                stop with { Closure = "grandma_stop" },
                stop with { LandResult = "returned" },
                stop with { ResolvesMainEnding = true },
                stop with { Method = "fight" },
                stop with { Method = "other" },
                stop with { FatherResponseKey = "" }
            }) Check.Throws<ArgumentException>(() => FieldConflictPolicy.Validate(bad));
        }));
    }
}
