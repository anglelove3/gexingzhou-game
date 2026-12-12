using GeXingzhou.Domain;

namespace GeXingzhou.DomainChecks;

public static class StoryBoutChecks
{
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
        }));
    }
}
