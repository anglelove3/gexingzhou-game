namespace GeXingzhou.Domain;

public static class SaveV6UpgradePolicy
{
    public static VersionedResumeOffer Probe(SaveRepository current, SaveRepository v5, SaveRepository v4, SaveRepository v3, SaveRepository v2, SaveRepository v1, bool backup = false)
    {
        foreach (var (repository, source) in new[] { (current, VersionedResumeSource.Current), (v5, VersionedResumeSource.V5), (v4, VersionedResumeSource.V4), (v3, VersionedResumeSource.V3), (v2, VersionedResumeSource.V2), (v1, VersionedResumeSource.Legacy) })
        {
            var main = repository.Load(); var alternate = repository.LoadBackup();
            if (main.Status == LoadStatus.NotFound && alternate.Status == LoadStatus.NotFound) continue;
            var selected = backup ? alternate : main;
            return new(selected.Status == LoadStatus.Loaded ? source : VersionedResumeSource.Blocked, selected);
        }
        return new(VersionedResumeSource.Missing, new(LoadStatus.NotFound, null, "暂无存档。"));
    }
}
