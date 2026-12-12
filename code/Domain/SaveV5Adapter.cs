namespace GeXingzhou.Domain;

public static class SaveV5Adapter
{
    public static LoadResult Upgrade(WorldSnapshot source,NavigationCatalog frozenV2,NavigationCatalog frozenV3,NavigationCatalog current)
    {
        if(source==null)return new(LoadStatus.Corrupt,null,"空存档。");
        string? message=null;
        if(source.SchemaVersion is 1 or 2 or 3)
        {
            var upgraded=SaveV4Adapter.Upgrade(source,frozenV2,frozenV3,current);
            if(upgraded.Status!=LoadStatus.Loaded)return upgraded;
            source=upgraded.Snapshot!;message=upgraded.Message;
        }
        else if(source.SchemaVersion!=4||source.ContentVersion!="vs01-0.4")return new(LoadStatus.UnsupportedVersion,null,"不支持的旧档版本，原档已保留。");
        var error=new SaveV4Codec(current).Validate(source);
        if(error!=null)return new(LoadStatus.Corrupt,null,error);
        var candidate=source with
        {
            SchemaVersion=5,ContentVersion="vs01-0.5",Bouts=Array.Empty<StoryBout>(),Evening=null,
            CompletedActions=new(source.CompletedActions),ChoiceCodes=new(source.ChoiceCodes),DiscoveredIds=new(source.DiscoveredIds),
            SceneActiveMilliseconds=new(source.SceneActiveMilliseconds),Settings=source.Settings with{},InvitationState=source.InvitationState with{},
            ReturnContext=source.ReturnContext is {} context?context with{}:null,
            MemoryState=source.MemoryState is {} memory?memory with{PushedCoinIds=new(memory.PushedCoinIds)}:null
        };
        error=new SaveV5Codec(current).Validate(candidate);
        if(error!=null)return new(LoadStatus.Corrupt,null,error);
        return new(LoadStatus.Loaded,candidate,message?.Contains("安全位置")==true?"旧档已复制升级为v5副本；家具占位已调整，原档未修改。":"旧档已复制升级为v5副本，原档未修改。");
    }
}
