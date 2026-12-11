using GeXingzhou.Domain;
namespace GeXingzhou.DomainChecks;

public static class NavigationFixtures
{
    public static NavigationProfile Soup()=>new("soup_shop",WorldMode.Depth2D,960,540,8,
        new Position2[]{new(24,360),new(936,360),new(936,520),new(24,520)},
        new[]{new Position2[]{new(460,414),new(558,414),new(558,442),new(460,442)}},
        new Dictionary<string,Position2>{["entry"]=new(100,460),["exit"]=new(48,460),
            ["stand"]=new(400,430),["memory_return"]=new(400,430),["safe"]=new(120,480),["seat"]=new(430,430)});

    public const string SoupJson="""
    {"schema_version":1,"profiles":[{"scene_id":"soup_shop","mode":"depth2d","width":960,"height":540,"foot_radius":8,
    "ground":[{"x":24,"y":360},{"x":936,"y":360},{"x":936,"y":520},{"x":24,"y":520}],
    "obstacles":[[{"x":460,"y":414},{"x":558,"y":414},{"x":558,"y":442},{"x":460,"y":442}]],
    "anchors":{"entry":{"x":100,"y":460},"exit":{"x":48,"y":460},"stand":{"x":400,"y":430},
    "memory_return":{"x":400,"y":430},"safe":{"x":120,"y":480},"seat":{"x":430,"y":430}}}]}
    """;

    public static NavigationProfile Community()=>new("community_gate",WorldMode.Depth2D,1600,540,8,
        new Position2[]{new(0,360),new(1600,360),new(1600,540),new(0,540)},
        Array.Empty<Position2[]>(),
        new Dictionary<string,Position2>{["entry"]=new(100,460),["exit"]=new(48,460),
            ["stand"]=new(400,430),["safe"]=new(120,480),["seat"]=new(430,430)});

    public static NavigationProfile Street()=>new("convenience_street",WorldMode.Depth2D,1600,720,8,
        new Position2[]{new(0,400),new(1600,400),new(1600,720),new(0,720)},
        Array.Empty<Position2[]>(),
        new Dictionary<string,Position2>{["entry"]=new(100,500),["exit"]=new(48,500),["safe"]=new(120,560)});

    public static NavigationProfile HomePhone()=>new("home_phone",WorldMode.Horizontal,960,360,8,
        Array.Empty<Position2>(),Array.Empty<Position2[]>(),
        new Dictionary<string,Position2>{["entry"]=new(100,280),["exit"]=new(860,280),["safe"]=new(480,280)});

    public static SceneRegistry FourScenes()=>SceneRegistry.Parse("""
    [{"scene_id":"soup_shop","width":960,"stage":"soup_meet","required_anchors":["entry","exit","stand","memory_return","safe","seat"]},
     {"scene_id":"community_gate","width":1600,"stage":"free_arrival","required_anchors":["entry","exit","stand","safe","seat"]},
     {"scene_id":"convenience_street","width":1600,"stage":"candy_hey_pending","required_anchors":["entry","exit","safe"]},
     {"scene_id":"home_phone","width":960,"stage":"free_arrival","required_anchors":["entry","exit","safe"]}]
    """);
}
