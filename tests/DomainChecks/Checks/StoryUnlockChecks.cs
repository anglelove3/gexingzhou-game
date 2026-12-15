using GeXingzhou.Domain;

namespace GeXingzhou.DomainChecks;

public static class StoryUnlockChecks
{
    private static StoryBout Bout(int index, string mode, string opponent, string wave, CombatResult result) => new()
    {
        Id = "bout-" + index, Mode = mode, OpponentId = opponent, WaveId = wave, WeaponId = "wraps", Result = result,
        Seconds = 12.5, Health = 80, Attacks = 7, Hits = 5
    };

    public static void Register(List<(string, string, Action)> tests)
    {
        tests.Add(("StoryUnlock", "UnlockChainFollowsDuelWins", () =>
        {
            WorldSnapshot With(params StoryBout[] bouts) => new() { Stage = SliceStage.SliceComplete, Bouts = bouts };
            Check.Equal("quick", string.Join(',', StoryUnlockPolicy.Unlocked(new WorldSnapshot { Stage = SliceStage.SliceComplete })));
            Check.Equal("quick", string.Join(',', StoryUnlockPolicy.Unlocked(With())));
            Check.Equal("quick", string.Join(',', StoryUnlockPolicy.Unlocked(With(Bout(1, "story_spar", StoryOpponents.Quick, "a1", CombatResult.Won)))));
            Check.Equal("quick", string.Join(',', StoryUnlockPolicy.Unlocked(With(Bout(1, "street_duel", StoryOpponents.Quick, "a1", CombatResult.Lost)))));
            Check.Equal("quick", string.Join(',', StoryUnlockPolicy.Unlocked(With(Bout(1, "street_duel", StoryOpponents.Quick, "a1", CombatResult.Running)))));
            Check.Equal("quick,guard", string.Join(',', StoryUnlockPolicy.Unlocked(With(Bout(1, "street_duel", StoryOpponents.Quick, "a1", CombatResult.Won)))));
            Check.Equal("quick,guard", string.Join(',', StoryUnlockPolicy.Unlocked(With(Bout(1, "evening_duel", StoryOpponents.Quick, "a1", CombatResult.Won)))));
            Check.Equal("quick", string.Join(',', StoryUnlockPolicy.Unlocked(With(Bout(1, "street_pair", StoryOpponents.Roamer, "b2", CombatResult.Won)))));
            Check.Equal("quick,guard,roamer,leader", string.Join(',', StoryUnlockPolicy.Unlocked(With(
                Bout(1, "street_duel", StoryOpponents.Quick, "a1", CombatResult.Won),
                Bout(2, "street_duel", StoryOpponents.Guard, "b1", CombatResult.Won)))));
        }));
        tests.Add(("StoryUnlock", "NodeIdsRoundTrip", () =>
        {
            foreach (var id in StoryOpponents.All)
            {
                Check.Equal(id, StoryOpponents.FromNodeId(StoryOpponents.NodeId(id)));
                Check.Equal(StoryOpponents.Name(id), StoryOpponents.Name(StoryOpponents.FromNodeId(StoryOpponents.NodeId(id))));
            }
            Check.Equal("street-duel", StoryOpponents.NodeId(StoryOpponents.Quick));
            Check.Equal("street-duel-guard", StoryOpponents.NodeId(StoryOpponents.Guard));
            Check.Equal("street-duel-roamer", StoryOpponents.NodeId(StoryOpponents.Roamer));
            Check.Equal("street-duel-leader", StoryOpponents.NodeId(StoryOpponents.Leader));
            Check.Equal("", StoryOpponents.FromNodeId("newsstand"));
            Check.Throws<ArgumentException>(() => StoryOpponents.NodeId("unknown"));
        }));
    }
}
