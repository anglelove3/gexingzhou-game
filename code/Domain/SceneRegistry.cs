using System.Collections.ObjectModel;
using System.Text.Json;
namespace GeXingzhou.Domain;

public sealed record SceneEntry(string SceneId,int Width,string Stage,IReadOnlyList<string> RequiredAnchors);

public sealed class SceneRegistry
{
    public IReadOnlyDictionary<string,SceneEntry> Scenes {get;}
    private SceneRegistry(IReadOnlyDictionary<string,SceneEntry> scenes)=>Scenes=scenes;

    public static SceneRegistry Parse(string json)
    {
        try
        {
            using var document=JsonDocument.Parse(json);
            if(document.RootElement.ValueKind!=JsonValueKind.Array)throw new ArgumentException("Expected scenes array");
            var stages=new HashSet<string>(Enum.GetNames<SliceStage>().Select(n=>JsonNamingPolicy.SnakeCaseLower.ConvertName(n)),StringComparer.Ordinal);
            var scenes=new Dictionary<string,SceneEntry>(StringComparer.Ordinal);
            foreach(var item in document.RootElement.EnumerateArray())
            {
                if(item.ValueKind!=JsonValueKind.Object)throw new ArgumentException("Expected scene object");
                if(!item.TryGetProperty("scene_id",out var id)||id.ValueKind!=JsonValueKind.String||string.IsNullOrWhiteSpace(id.GetString()))
                    throw new ArgumentException("Missing scene_id");
                var sceneId=id.GetString()!;
                if(!item.TryGetProperty("width",out var width)||!width.TryGetInt32(out var sceneWidth)||sceneWidth<=0)
                    throw new ArgumentException("Invalid scene width: "+sceneId);
                if(!item.TryGetProperty("stage",out var stage)||stage.ValueKind!=JsonValueKind.String||!stages.Contains(stage.GetString()??""))
                    throw new ArgumentException("Unknown stage: "+sceneId);
                var required=new List<string>();
                if(item.TryGetProperty("required_anchors",out var anchors))
                {
                    if(anchors.ValueKind!=JsonValueKind.Array)throw new ArgumentException("Invalid required_anchors: "+sceneId);
                    var seen=new HashSet<string>(StringComparer.Ordinal);
                    foreach(var anchor in anchors.EnumerateArray())
                    {
                        var name=anchor.ValueKind==JsonValueKind.String?anchor.GetString():null;
                        if(name==null||!seen.Add(name)||!NavigationProfile.AnchorNames.Contains(name,StringComparer.Ordinal))
                            throw new ArgumentException("Invalid required anchor: "+sceneId);
                        required.Add(name);
                    }
                }
                if(!scenes.TryAdd(sceneId,new SceneEntry(sceneId,sceneWidth,stage.GetString()!,required)))
                    throw new ArgumentException("Duplicate scene_id: "+sceneId);
            }
            if(scenes.Count==0)throw new ArgumentException("No scenes");
            return new(new ReadOnlyDictionary<string,SceneEntry>(scenes));
        }
        catch(Exception ex) when(ex is JsonException or InvalidOperationException or KeyNotFoundException or OverflowException or FormatException){throw new ArgumentException("Invalid scenes data",ex);}
    }
}
