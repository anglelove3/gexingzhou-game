namespace GeXingzhou.Domain;

public static class StoryBoutPolicy
{
    public static string? Validate(WorldSnapshot snapshot)
    {
        if (snapshot.Bouts is not { } bouts) return "战绩记录缺失。";
        for (var index = 0; index < bouts.Count; index++)
        {
            var bout = bouts[index];
            if (bout == null) return "战绩记录含空项。";
            if (bout.Id != "bout-" + (index + 1)) return "战绩编号不连续。";
            if (bout.Mode is not ("story_spar" or "street_duel" or "street_pair" or "evening_duel")) return "未知战绩类型。";
            if (!StoryOpponents.All.Contains(bout.OpponentId)) return "未知战绩对手。";
            if (bout.WaveId != StoryOpponents.WaveId(bout.OpponentId)) return "战绩波次与对手不一致。";
            if (bout.WeaponId is not ("wraps" or "gloves" or "stick")) return "未知战绩武器。";
            if (!Enum.IsDefined(bout.Result)) return "未知战绩结果。";
            if (!double.IsFinite(bout.Seconds) || bout.Seconds < 0 || bout.Health < 0 || bout.Attacks < 0 || bout.Hits < 0) return "战绩数值异常。";
            if (bout.Mode == "story_spar" ? snapshot.Stage < SliceStage.CandyHeyDelivered : snapshot.Stage != SliceStage.SliceComplete) return "战绩与任务阶段不一致。";
        }
        return null;
    }
}
