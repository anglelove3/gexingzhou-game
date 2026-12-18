using GeXingzhou.Domain;
namespace GeXingzhou.DomainChecks;

public static class SceneRegistryChecks
{
    public static void Register(List<(string,string,Action)> tests)
    {
        tests.Add(("SceneRegistry","LoadsProjectScenes",()=>{
            var registry=SceneRegistry.Parse(File.ReadAllText("content/vs01/scenes.json"));
            Check.Equal(5,registry.Scenes.Count);
            Check.Equal(1600,registry.Scenes["community_gate"].Width);
            Check.Equal(1600,registry.Scenes["convenience_street"].Width);
            Check.Equal(960,registry.Scenes["soup_shop"].Width);
            Check.Equal(640,registry.Scenes["memory_soup_table"].Width);
            Check.Equal(6,registry.Scenes["soup_shop"].RequiredAnchors.Count);
            Check.Equal(3,registry.Scenes["convenience_street"].RequiredAnchors.Count);
            Check.Equal(0,registry.Scenes["memory_soup_table"].RequiredAnchors.Count);
            Check.Equal(1280,registry.Scenes["hotel_soundcheck"].Width);
            Check.Equal("slice_complete",registry.Scenes["hotel_soundcheck"].Stage);
            Check.Equal(3,registry.Scenes["hotel_soundcheck"].RequiredAnchors.Count);
        }));
        tests.Add(("SceneRegistry","RejectsMalformed",()=>{
            foreach(var json in new[]{
                "{}",
                "[]",
                "[{\"width\":1600,\"stage\":\"free_arrival\"}]",
                "[{\"scene_id\":\"x\",\"stage\":\"free_arrival\"}]",
                "[{\"scene_id\":\"x\",\"width\":0,\"stage\":\"free_arrival\"}]",
                "[{\"scene_id\":\"x\",\"width\":1600,\"stage\":\"impossible\"}]",
                "[{\"scene_id\":\"x\",\"width\":1600,\"stage\":\"free_arrival\"},{\"scene_id\":\"x\",\"width\":1600,\"stage\":\"free_arrival\"}]"})
                Check.Throws<ArgumentException>(()=>SceneRegistry.Parse(json));
        }));
        tests.Add(("SceneRegistry","RejectsInvalidRequiredAnchors",()=>{
            foreach(var json in new[]{
                "[{\"scene_id\":\"x\",\"width\":1600,\"stage\":\"free_arrival\",\"required_anchors\":[\"spawn\"]}]",
                "[{\"scene_id\":\"x\",\"width\":1600,\"stage\":\"free_arrival\",\"required_anchors\":[\"entry\",\"entry\"]}]",
                "[{\"scene_id\":\"x\",\"width\":1600,\"stage\":\"free_arrival\",\"required_anchors\":\"entry\"}]",
                "[{\"scene_id\":\"x\",\"width\":1600,\"stage\":\"free_arrival\",\"required_anchors\":[1]}]"})
                Check.Throws<ArgumentException>(()=>SceneRegistry.Parse(json));
        }));
    }
}
