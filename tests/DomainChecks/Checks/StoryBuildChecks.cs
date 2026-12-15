using GeXingzhou.Domain;

namespace GeXingzhou.DomainChecks;

public static class StoryBuildChecks
{
    public static void Register(List<(string, string, Action)> tests)
    {
        tests.Add(("StoryBuild", "StoryBypassesWaveGateButValidatesProgress", () =>
        {
            var catalog = CombatChecks.Catalog();
            var fresh = CombatProgress.New(catalog);
            var match = CombatMatch.CreateStory(catalog, fresh, "c2");
            Check.Equal("c2", match.Wave.Id);
            Check.Equal(2, match.Enemies.Count);
            Check.Equal(catalog.Stats(fresh).Stamina, match.Player.Stats.Stamina);
            Check.Throws<ArgumentException>(() => CombatMatch.CreateStory(catalog, fresh with { Experience = -1 }, "a1"));
            Check.Throws<ArgumentException>(() => CombatMatch.CreateStory(catalog, fresh, "unknown"));
        }));
        tests.Add(("StoryBuild", "EveningAndPairUseSharedProgress", () =>
        {
            var catalog = CombatChecks.Catalog();
            var maxed = CombatProgress.New(catalog);
            foreach (var wave in catalog.Waves) maxed = maxed.Reward(wave.Id, catalog);
            maxed = maxed.Equip("stick", catalog);
            Check.True(maxed.Validate(catalog) == null, "满级共享档应仍然合法");
            var fight = new EveningFight(EveningOpponent.Quick, EveningWeapon.Stick, 0, false);
            var expected = catalog.Stats(maxed);
            Check.Equal(expected, catalog.EveningStats(fight, maxed));
            Check.Equal("stick", expected.Weapon.Id);
            Check.True(expected.Stamina > catalog.EveningStats(fight, CombatProgress.New(catalog)).Stamina, "共享档满级后当晚耐力应高于初始档");
            var evening = CombatMatch.CreateEvening(catalog, fight, maxed, new(440, 458, 660, 552));
            Check.Equal(expected, evening.Player.Stats);
            var pair = CombatMatch.CreateStreetPair(catalog, new(440, 458, 660, 552), maxed);
            Check.Equal(expected, pair.Player.Stats);
            Check.True(pair.Wave.AdditionalAreaSkills, "双人短练仍应带范围招式");
        }));
    }
}
