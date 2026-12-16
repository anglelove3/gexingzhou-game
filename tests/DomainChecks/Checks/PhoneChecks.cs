using GeXingzhou.Domain;
namespace GeXingzhou.DomainChecks;
public static class PhoneChecks
{
    private static PhoneCatalog Project()=>PhoneCatalog.Parse(File.ReadAllText("content/phone/phone.json"));
    private static readonly string[] WorldIds={"community.sign","community.notice","community.planter","street.doorplate","street.newsstand","street.bike_shed","street.drain","street.wall_paint","street.laundry_rack","street.stool","soup.sign","soup.menu","soup.note"};
    private static readonly string[] PhoneIds={"phone.album.netbar","phone.album.singing","phone.recordings.singing","phone.recordings.zhang","phone.oldspace.old_house","phone.oldspace.goodbye","phone.contacts.zhang","phone.contacts.hey","phone.dialect.nvjiang","phone.dialect.li"};
    private static string Entry(string id,string discovery,string title="标题",string meta="备注",string body="正文")=>
        $"{{\"id\":\"{id}\",\"title\":\"{title}\",\"meta\":\"{meta}\",\"body\":\"{body}\",\"discovery\":\"{discovery}\"}}";
    private static string App(string id,string title,string tagline,params string[] entries)=>
        $"{{\"id\":\"{id}\",\"title\":\"{title}\",\"tagline\":\"{tagline}\",\"entries\":[{string.Join(",",entries)}]}}";
    private static string PhoneJson(params string[] apps)=>"{\"apps\":["+string.Join(",",apps)+"]}";
    private static WorldSnapshot V5(params IEnumerable<string>[] groups)=>StreetFixtures.V4() with{SchemaVersion=5,ContentVersion="vs01-0.5",Bouts=Array.Empty<StoryBout>(),DiscoveredIds=new HashSet<string>(groups.SelectMany(g=>g))};
    public static void Register(List<(string,string,Action)> tests)
    {
        tests.Add(("Phone","CatalogProject",()=>
        {
            var catalog=Project();
            Check.Equal(5,catalog.Apps.Count);
            Check.Equal("album,recordings,oldspace,contacts,dialect",string.Join(",",catalog.Apps.Select(a=>a.Id)));
            Check.Equal("相册,录音,旧空间,联系人,乡音词典",string.Join(",",catalog.Apps.Select(a=>a.Title)));
            Check.Equal(10,catalog.Apps.Sum(a=>a.Entries.Count));
            var total=0;var discoveries=new HashSet<string>();
            foreach(var app in catalog.Apps)
            {
                Check.True(!string.IsNullOrWhiteSpace(app.Tagline),"App tagline empty: "+app.Id);
                Check.Equal(2,app.Entries.Count);
                foreach(var entry in app.Entries)
                {
                    total++;
                    Check.True(!string.IsNullOrWhiteSpace(entry.Title)&&!string.IsNullOrWhiteSpace(entry.Meta)&&!string.IsNullOrWhiteSpace(entry.Body),"Entry text empty: "+entry.Id);
                    Check.Equal("phone."+entry.Id,entry.Discovery);
                    Check.True(DiscoveryPolicy.IsPhoneKnown(entry.Discovery),"Entry discovery not whitelisted: "+entry.Discovery);
                    Check.True(discoveries.Add(entry.Discovery),"Duplicate discovery: "+entry.Discovery);
                }
            }
            Check.Equal(10,total);
            var netbar=catalog.FindEntry("album.netbar");
            Check.True(netbar!=null,"Missing album.netbar");
            Check.Equal("网吧包夜的清晨",netbar!.Title);
            Check.True(catalog.FindEntry("nope")==null,"Unknown entry resolved");
            Check.Equal("相册",catalog.FindApp("album")!.Title);
            Check.True(catalog.FindApp("nope")==null,"Unknown app resolved");
            var view=JournalProjection.Build(V5(PhoneIds));
            Check.Equal(10,view.Discoveries.Count);
            for(int i=0;i<10;i++)
            {
                Check.Equal(PhoneIds[i],view.Discoveries[i].Id);
                Check.Equal(catalog.FindEntry(PhoneIds[i]["phone.".Length..])!.Title,view.Discoveries[i].Title);
            }
        }));
        tests.Add(("Phone","CatalogRejects",()=>
        {
            var valid=Entry("album.netbar","phone.album.netbar");
            foreach(var json in new[]{
                "","not json","{}","[]","{\"apps\":{}}","{\"apps\":[]}",
                PhoneJson(App("album","应用","导语",valid),App("album","应用","导语",Entry("album.singing","phone.album.singing"))),
                PhoneJson(App(" ","应用","导语",valid)),
                PhoneJson(App("album"," ","导语",valid)),
                PhoneJson(App("album","应用","",valid)),
                PhoneJson(App("album","应用","导语")),
                PhoneJson("{\"id\":\"album\",\"title\":\"应用\",\"tagline\":\"导语\",\"entries\":[{\"id\":\"album.netbar\",\"meta\":\"备注\",\"body\":\"正文\",\"discovery\":\"phone.album.netbar\"}]}"),
                PhoneJson("{\"id\":\"album\",\"title\":\"应用\",\"tagline\":\"导语\"}"),
                PhoneJson(App("album","应用","导语",Entry("album.netbar","phone.album.netbar"),Entry("album.netbar","phone.album.singing"))),
                PhoneJson(App("album","应用","导语",Entry("album.netbar","phone.album.netbar")),App("recordings","应用","导语",Entry("album.netbar","phone.recordings.singing"))),
                PhoneJson(App("album","应用","导语",Entry("album.netbar","phone.album.netbar",title:""))),
                PhoneJson(App("album","应用","导语",Entry("album.netbar","phone.album.netbar",meta:" "))),
                PhoneJson(App("album","应用","导语",Entry("album.netbar","phone.album.netbar",body:""))),
                PhoneJson(App("album","应用","导语",Entry("album.netbar","phone.fake"))),
                PhoneJson(App("album","应用","导语",Entry("album.netbar","soup.note"))),
                PhoneJson(App("album","应用","导语",Entry("album.netbar","phone.album.netbar"),Entry("album.singing","phone.album.netbar")))
            })Check.Throws<ArgumentException>(()=>PhoneCatalog.Parse(json));
        }));
        tests.Add(("Phone","DiscoveryWhitelist",()=>
        {
            foreach(var id in PhoneIds){Check.True(DiscoveryPolicy.IsKnown(id),"Phone id not known: "+id);Check.True(DiscoveryPolicy.IsPhoneKnown(id),"Phone id not phone-known: "+id);}
            foreach(var id in WorldIds){Check.True(DiscoveryPolicy.IsKnown(id),"World id not known: "+id);Check.True(!DiscoveryPolicy.IsPhoneKnown(id),"World id marked phone: "+id);}
            foreach(var id in new[]{"phone.fake","PHONE.ALBUM.NETBAR",""})Check.True(!DiscoveryPolicy.IsKnown(id),"Unknown id accepted: "+id);
            var before=StreetFixtures.V4();
            var once=DiscoveryPolicy.Mark(before,"phone.album.netbar");
            Check.Equal(1,once.DiscoveredIds.Count);
            Check.True(once.DiscoveredIds.Contains("phone.album.netbar"),"Mark did not add phone id");
            Check.Equal(0,before.DiscoveredIds.Count);
            Check.True(ReferenceEquals(once,DiscoveryPolicy.Mark(once,"phone.album.netbar")),"Mark not idempotent");
        }));
        tests.Add(("Phone","JournalView",()=>
        {
            var view=JournalProjection.Build(V5(PhoneIds));
            Check.Equal(10,view.Discoveries.Count);
            Check.Equal(string.Join(",",PhoneIds),string.Join(",",view.Discoveries.Select(d=>d.Id)));
            var prefixes=new Dictionary<string,string>{
                {"phone.album.","在旧手机的相册里看过\n"},{"phone.recordings.","在旧手机的录音里听过\n"},
                {"phone.oldspace.","在旧手机的旧空间里看过\n"},{"phone.contacts.","在旧手机的联系人里看过\n"},{"phone.dialect.","在旧手机的乡音词典里查过\n"}};
            foreach(var entry in view.Discoveries)
            {
                var prefix=prefixes.First(p=>entry.Id.StartsWith(p.Key,StringComparison.Ordinal)).Value;
                Check.True(entry.Body.StartsWith(prefix,StringComparison.Ordinal),"Discovery prefix wrong: "+entry.Id);
                Check.True(entry.Body.Length>prefix.Length,"Discovery memory empty: "+entry.Id);
            }
            Check.Equal(10,view.Discoveries.Select(d=>d.Body).Distinct().Count());
            var mixed=JournalProjection.Build(V5(WorldIds.Reverse(),PhoneIds));
            Check.Equal(23,mixed.Discoveries.Count);
            Check.Equal(string.Join(",",WorldIds.Concat(PhoneIds)),string.Join(",",mixed.Discoveries.Select(d=>d.Id)));
            Check.Equal(10,JournalProjection.Build(V5(PhoneIds.Append("phone.x"))).Discoveries.Count);
        }));
        tests.Add(("Phone","SaveV5RoundTrip",()=>
        {
            var codec=new SaveV5Codec(StreetFixtures.Current());
            var all=WorldIds.Concat(PhoneIds).ToArray();
            var snapshot=V5(all);
            Check.True(codec.Validate(snapshot)==null,"v5 rejected 23 discoveries: "+codec.Validate(snapshot));
            var loaded=codec.Read(StreetFixtures.Json(snapshot));
            Check.Equal(LoadStatus.Loaded,loaded.Status);
            Check.True(loaded.Snapshot!.DiscoveredIds.SetEquals(all),"v5 round trip lost discoveries");
            var extra=codec.Read(StreetFixtures.Json(V5(all.Append("phone.unknown"))));
            Check.Equal(LoadStatus.Corrupt,extra.Status);
            Check.Equal("未知发现记录。",extra.Message);
            var json=StreetFixtures.Json(snapshot);
            var dup=json.Replace("\"phone.dialect.li\"","\"phone.dialect.li\",\"phone.dialect.li\"",StringComparison.Ordinal);
            Check.True(dup!=json,"Duplicate fixture did not change json");
            Check.Equal(LoadStatus.Corrupt,codec.Read(dup).Status);
        }));
        tests.Add(("Phone","OlderSavesReject",()=>
        {
            var v4codec=new SaveV4Codec(StreetFixtures.Current());
            var v4=StreetFixtures.V4() with{DiscoveredIds=new(){"phone.album.netbar"}};
            Check.Equal("未知发现记录。",v4codec.Validate(v4)??"");
            Check.Equal(LoadStatus.Corrupt,v4codec.Read(StreetFixtures.Json(v4)).Status);
            var v4ok=StreetFixtures.V4() with{DiscoveredIds=new HashSet<string>(WorldIds)};
            Check.True(v4codec.Validate(v4ok)==null,"v4 rejected 13 world discoveries: "+v4codec.Validate(v4ok));
            var v3codec=new SaveV3Codec(StreetFixtures.FrozenV3());
            var v3=SaveV3Codec.CreateNew(new(),StreetFixtures.FrozenV3()) with{DiscoveredIds=new(){"phone.album.netbar"}};
            Check.Equal("未知发现记录。",v3codec.Validate(v3)??"");
            Check.Equal(LoadStatus.Corrupt,v3codec.Read(StreetFixtures.Json(v3)).Status);
            var v5codec=new SaveV5Codec(StreetFixtures.Current());
            var all=WorldIds.Concat(PhoneIds).ToArray();
            Check.True(v5codec.Validate(V5(all))==null,"v5 rejected 23 discoveries");
            Check.True(v5codec.Validate(V5(all.Append("phone.unknown")))!=null,"v5 accepted 24 discoveries");
        }));
        tests.Add(("Phone","MarkKeepsStory",()=>
        {
            var s=StreetFixtures.V4() with{SchemaVersion=5,ContentVersion="vs01-0.5",Bouts=Array.Empty<StoryBout>(),Stage=SliceStage.CandyHeyDelivered,CandyCount=0,
                CompletedActions=new(){"candy.hey.delivered:hey-1"},ChoiceCodes=new(){["hey-1"]="delivered"},
                InvitationState=new(){Elapsed=12,VoiceReceived=true,PhoneRinging=true},PlayerPosition=new Position2(700,520)};
            var next=DiscoveryPolicy.Mark(s,"phone.dialect.li");
            Check.Equal(s.Stage,next.Stage);
            Check.Equal(s.InvitationState,next.InvitationState);
            Check.True(ReferenceEquals(s.CompletedActions,next.CompletedActions),"CompletedActions changed");
            Check.True(ReferenceEquals(s.ChoiceCodes,next.ChoiceCodes),"ChoiceCodes changed");
            Check.Equal(s.PlayerPosition,next.PlayerPosition);
            Check.True(next.DiscoveredIds.SetEquals(new[]{"phone.dialect.li"}),"Discovery not added");
            Check.Equal(0,s.DiscoveredIds.Count);
        }));
    }
}
