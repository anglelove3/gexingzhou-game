using Godot;
using GeXingzhou.Domain;
public partial class SmokeHarness
{
    private static T PhoneNode<T>(MainView main,string path) where T:Node =>
        main.Phone.GetNodeOrNull<T>(path)??throw new InvalidOperationException("Phone missing node "+path);
    private static Button PhoneBodyButton(MainView main,string name)=>PhoneNode<Button>(main,"Frame/Content/AppsScroll/AppsBody/"+name);
    private static Label PhoneBodyLabel(MainView main,string name)=>PhoneNode<Label>(main,"Frame/Content/AppsScroll/AppsBody/"+name);
    private static string PhoneSanitize(string id)=>id.Replace('.','_');
    private async Task PhoneClick(MainView main,Control control)
    {
        var scroll=PhoneNode<ScrollContainer>(main,"Frame/Content/AppsScroll");
        if(scroll.IsAncestorOf(control)){scroll.EnsureControlVisible(control);await Frames(3);}
        await JournalClick(control);
    }
    private async Task<MainView> PhoneMain(string page="home")
    {
        var main=await NewPolishMain();main.Phone.Open(page);await Frames(3);return main;
    }
    private async Task PhoneLoop(MainView main,Control[] ring,string name)
    {
        for(int i=0;i<ring.Length;i++)
        {
            ring[i].GrabFocus();await Frames(2);
            foreach(var step in new[]{-1,1})
            {
                ring[i].GrabFocus();await Frames(2);
                KeyPress(step<0?Key.Up:Key.Down);await Frames(2);
                var expected=ring[(i+step+ring.Length)%ring.Length];
                Require(GetViewport().GuiGetFocusOwner()==expected,"Focus loop "+name+" wrong from "+i+" step "+step);
            }
            ring[i].GrabFocus();await Frames(2);
            KeyPress(Key.Left);await Frames(2);
            Require(GetViewport().GuiGetFocusOwner()==ring[i],"Focus loop "+name+" moved on Left");
            KeyPress(Key.Right);await Frames(2);
            Require(GetViewport().GuiGetFocusOwner()==ring[i],"Focus loop "+name+" moved on Right");
        }
        GD.Print("PHONE_APPS_LOOP "+name);
    }
    private async Task PhoneAppsChecks()
    {
        await PhoneOpenHome();GD.Print("PHONE_APPS_PASS OpenHome");
        await PhoneAppListAndBack();GD.Print("PHONE_APPS_PASS AppListAndBack");
        await PhoneAllAppsReachable();GD.Print("PHONE_APPS_PASS AllAppsReachable");
        await PhoneEntryDetailMarksDiscovery();GD.Print("PHONE_APPS_PASS EntryDetailMarksDiscovery");
        await PhoneAllEntriesRecorded();GD.Print("PHONE_APPS_PASS AllEntriesRecorded");
        await PhoneStoryAndClockIsolation();GD.Print("PHONE_APPS_PASS StoryAndClockIsolation");
        await PhoneFocusLoops();GD.Print("PHONE_APPS_PASS FocusLoops");
        await PhoneBackLevels();GD.Print("PHONE_APPS_PASS BackLevels");
        await PhoneLongDetailScroll();GD.Print("PHONE_APPS_PASS LongDetailScroll");
        await PhoneLayoutContainment();GD.Print("PHONE_APPS_PASS LayoutContainment");
        await PhoneBindingFailure();GD.Print("PHONE_APPS_PASS BindingFailure");
    }
    private async Task PhoneOpenHome()
    {
        var main=await PhoneMain();var s=GetNode<GameSession>("/root/GameSession");
        var apps=s.PhoneApps;
        Require(apps!=null&&apps.Apps.Count==5&&apps.Apps.Sum(a=>a.Entries.Count)==10,"Phone apps catalog not loaded");
        Require(main.Phone.IsOpen&&s.Flow==FlowState.Phone&&main.Phone.CurrentPage=="home","Phone home page did not open");
        Require(PhoneNode<Label>(main,"Frame/Content/StatusBar").Text=="旧手机 · 应用","Phone home status "+PhoneNode<Label>(main,"Frame/Content/StatusBar").Text);
        var title=PhoneNode<Label>(main,"Frame/Content/AppsTitle");var hint=PhoneNode<Label>(main,"Frame/Content/AppsHint");
        Require(title.Text=="应用"&&title.IsVisibleInTree()&&hint.IsVisibleInTree()&&hint.Text.Length>0,"Phone home title/hint missing");
        foreach(var path in new[]{"Frame/Content/Contact","Frame/Content/MessageScroll","Frame/Content/Task","Frame/Content/AnswerButton","Frame/Content/AppsButton"})
            Require(!PhoneNode<Control>(main,path).IsVisibleInTree(),"Phone home leaked messages control "+path);
        foreach(var path in new[]{"Frame/Content/AppsScroll","Frame/Content/BackButton","Frame/Content/CloseButton"})
            Require(PhoneNode<Control>(main,path).IsVisibleInTree(),"Phone home missing control "+path);
        var message=PhoneBodyButton(main,"App_messages");
        Require(message.Text=="消息"&&message.HasFocus(),"Phone home messages entry missing focus");
        foreach(var app in apps!.Apps)
            Require(PhoneBodyButton(main,"App_"+app.Id).Text==app.Title,"Phone home app button wrong "+app.Id);
        Require(PhoneNode<Button>(main,"Frame/Content/BackButton").Text=="返回消息","Phone home back text wrong");
        main.Phone.Close();main.Free();await Frames(3);
    }
    private async Task PhoneAppListAndBack()
    {
        var main=await PhoneMain();var s=GetNode<GameSession>("/root/GameSession");
        var album=s.PhoneApps!.FindApp("album")!;
        await PhoneClick(main,PhoneBodyButton(main,"App_album"));
        Require(main.Phone.CurrentPage=="app:album","Album page not opened: "+main.Phone.CurrentPage);
        Require(PhoneNode<Label>(main,"Frame/Content/StatusBar").Text=="旧手机 · 相册","Album status wrong");
        Require(PhoneNode<Label>(main,"Frame/Content/AppsTitle").Text==album.Title&&PhoneNode<Label>(main,"Frame/Content/AppsHint").Text==album.Tagline,"Album title/tagline wrong");
        foreach(var entry in album.Entries)
        {
            var key=PhoneSanitize(entry.Id);
            Require(PhoneBodyButton(main,"Entry_"+key).Text==entry.Title,"Album entry title wrong "+entry.Id);
            Require(PhoneBodyLabel(main,"Meta_"+key).Text==entry.Meta,"Album entry meta wrong "+entry.Id);
        }
        Require(PhoneBodyButton(main,"Entry_album_netbar").HasFocus(),"Album first entry not focused");
        var back=PhoneNode<Button>(main,"Frame/Content/BackButton");
        Require(back.Text=="返回主屏","Album back text wrong");
        await PhoneClick(main,back);
        Require(main.Phone.CurrentPage=="home"&&PhoneNode<Button>(main,"Frame/Content/BackButton").Text=="返回消息"&&PhoneBodyButton(main,"App_messages").HasFocus(),"Album back to home wrong");
        await PhoneClick(main,PhoneNode<Button>(main,"Frame/Content/BackButton"));
        Require(main.Phone.CurrentPage=="messages"&&s.Flow==FlowState.Phone,"Home back to messages wrong");
        Require(PhoneNode<Label>(main,"Frame/Content/Contact").Text=="张大炮"&&PhoneNode<Label>(main,"Frame/Content/Contact").IsVisibleInTree(),"Messages contact not restored");
        Require(PhoneNode<Label>(main,"Frame/Content/Task").Text=="行程已记下，收起手机后按J查看"&&PhoneNode<Label>(main,"Frame/Content/Task").IsVisibleInTree(),"Messages task not restored");
        Require(PhoneNode<Button>(main,"Frame/Content/AppsButton").IsVisibleInTree()&&!PhoneNode<Button>(main,"Frame/Content/BackButton").IsVisibleInTree(),"Messages apps/back visibility wrong");
        Require(PhoneNode<Button>(main,"Frame/Content/CloseButton").HasFocus(),"Empty messages default focus not close");
        main.Phone.Close();main.Phone.Open("nope");await Frames(3);
        Require(main.Phone.IsOpen&&main.Phone.CurrentPage=="messages","Unknown page did not fall back to messages");
        main.Phone.Close();main.Free();await Frames(3);
    }
    private async Task PhoneAllAppsReachable()
    {
        var main=await PhoneMain();var s=GetNode<GameSession>("/root/GameSession");
        foreach(var app in s.PhoneApps!.Apps)
        {
            await PhoneClick(main,PhoneBodyButton(main,"App_"+app.Id));
            Require(main.Phone.CurrentPage=="app:"+app.Id,"App page wrong "+app.Id);
            Require(PhoneNode<Label>(main,"Frame/Content/StatusBar").Text=="旧手机 · "+app.Title,"App status wrong "+app.Id);
            Require(PhoneNode<Label>(main,"Frame/Content/AppsTitle").Text==app.Title,"App title wrong "+app.Id);
            Require(PhoneNode<Label>(main,"Frame/Content/AppsHint").Text==app.Tagline,"App tagline wrong "+app.Id);
            foreach(var entry in app.Entries)
            {
                var key=PhoneSanitize(entry.Id);
                Require(PhoneBodyButton(main,"Entry_"+key).Text==entry.Title,"App entry title wrong "+entry.Id);
                Require(PhoneBodyLabel(main,"Meta_"+key).Text==entry.Meta,"App entry meta wrong "+entry.Id);
            }
            Require(PhoneBodyButton(main,"Entry_"+PhoneSanitize(app.Entries[0].Id)).HasFocus(),"App first entry not focused "+app.Id);
            await PhoneClick(main,PhoneNode<Button>(main,"Frame/Content/BackButton"));
            Require(main.Phone.CurrentPage=="home","App back to home wrong "+app.Id);
        }
        main.Phone.Close();main.Free();await Frames(3);
    }
    private async Task PhoneEntryDetailMarksDiscovery()
    {
        var main=await PhoneMain();var s=GetNode<GameSession>("/root/GameSession");
        Require(s.SaveManual().Success,"Phone discovery save fixture failed");
        var entry=s.PhoneApps!.FindEntry("album.netbar")!;
        await PhoneClick(main,PhoneBodyButton(main,"App_album"));
        await PhoneClick(main,PhoneBodyButton(main,"Entry_album_netbar"));
        Require(main.Phone.CurrentPage=="entry:album.netbar","Entry page not opened: "+main.Phone.CurrentPage);
        Require(PhoneNode<Label>(main,"Frame/Content/StatusBar").Text=="旧手机 · 相册","Entry status wrong");
        Require(PhoneNode<Label>(main,"Frame/Content/AppsTitle").Text==entry.Title&&PhoneNode<Label>(main,"Frame/Content/AppsHint").Text==entry.Meta,"Entry title/meta wrong");
        var body=PhoneBodyLabel(main,"DetailBody");var note=PhoneBodyLabel(main,"DetailNote");
        Require(body.Text==entry.Body&&body.Text.Contains("包子"),"Entry body wrong");
        Require(note.IsVisibleInTree()&&note.Text=="已记入今日记事「见闻」","Entry note first open wrong: "+note.Text);
        Require(s.Snapshot.DiscoveredIds.Contains("phone.album.netbar"),"Entry discovery not recorded");
        var loaded=s.Saves.Load();
        Require(loaded.Status==LoadStatus.Loaded&&loaded.Snapshot!.DiscoveredIds.Contains("phone.album.netbar"),"Saved v5 snapshot missing discovery");
        var json=SnapshotJson(s.Snapshot);var files=JournalFiles(s.SaveDirectory);
        await PhoneClick(main,PhoneNode<Button>(main,"Frame/Content/BackButton"));
        Require(main.Phone.CurrentPage=="app:album"&&PhoneBodyButton(main,"Entry_album_netbar").HasFocus(),"Back from entry focus wrong");
        await PhoneClick(main,PhoneBodyButton(main,"Entry_album_netbar"));
        Require(PhoneBodyLabel(main,"DetailNote").Text=="这条见闻已记在今日记事里","Reopen note wrong: "+PhoneBodyLabel(main,"DetailNote").Text);
        Require(SnapshotJson(s.Snapshot)==json&&JournalFiles(s.SaveDirectory)==files,"Reopening entry rewrote snapshot/files");
        Require(!s.MarkPhoneDiscovery("album.netbar")&&!s.MarkPhoneDiscovery("missing.entry"),"Duplicate/unknown MarkPhoneDiscovery returned true");
        main.Phone.Close();main.Free();await Frames(3);
    }
    private async Task PhoneAllEntriesRecorded()
    {
        var main=await PhoneMain();var s=GetNode<GameSession>("/root/GameSession");
        var before=s.Snapshot.DiscoveredIds.ToHashSet();
        var entries=s.PhoneApps!.Apps.SelectMany(a=>a.Entries).ToArray();
        Require(entries.Length==10,"Phone entries count wrong");
        foreach(var app in s.PhoneApps!.Apps)
        {
            foreach(var entry in app.Entries)
            {
                await PhoneClick(main,PhoneBodyButton(main,"App_"+app.Id));
                await PhoneClick(main,PhoneBodyButton(main,"Entry_"+PhoneSanitize(entry.Id)));
                Require(main.Phone.CurrentPage=="entry:"+entry.Id,"Entry page wrong "+entry.Id);
                Require(PhoneBodyLabel(main,"DetailBody").Text==entry.Body,"Entry body wrong "+entry.Id);
                Require(PhoneBodyLabel(main,"DetailNote").Text=="已记入今日记事「见闻」","Entry first-visit note wrong "+entry.Id+": "+PhoneBodyLabel(main,"DetailNote").Text);
                await PhoneClick(main,PhoneNode<Button>(main,"Frame/Content/BackButton"));
                Require(main.Phone.CurrentPage=="app:"+app.Id,"Entry back to app wrong "+entry.Id);
                await PhoneClick(main,PhoneNode<Button>(main,"Frame/Content/BackButton"));
                Require(main.Phone.CurrentPage=="home","App back to home wrong "+entry.Id);
            }
        }
        Require(s.Snapshot.DiscoveredIds.SetEquals(entries.Select(e=>e.Discovery)),"Phone discoveries mismatch: "+string.Join(",",s.Snapshot.DiscoveredIds));
        Require(before.Count==0&&s.Snapshot.DiscoveredIds.Count==10,"Phone entries mixed world discoveries");
        var view=JournalProjection.Build(s.Snapshot);
        Require(view.Discoveries.Count==10,"Journal phone discoveries count wrong: "+view.Discoveries.Count);
        foreach(var entry in entries)Require(view.Discoveries.Any(d=>d.Id==entry.Discovery&&d.Title==entry.Title),"Journal missing phone discovery "+entry.Discovery);
        main.Phone.Close();main.Free();await Frames(3);
    }
    private async Task PhoneStoryAndClockIsolation()
    {
        var main=await PhoneMain();var s=GetNode<GameSession>("/root/GameSession");
        var stage=s.Snapshot.Stage;var elapsed=s.Snapshot.InvitationState.Elapsed;
        var facts=s.Snapshot.CompletedActions.ToHashSet();var choices=s.Snapshot.ChoiceCodes.ToDictionary(p=>p.Key,p=>p.Value);
        await PhoneClick(main,PhoneBodyButton(main,"App_album"));
        await PhoneClick(main,PhoneBodyButton(main,"Entry_album_netbar"));
        s.AdvanceClock(60);await Frames(2);
        Require(s.Snapshot.InvitationState.Elapsed==elapsed&&s.Snapshot.Stage==stage,"Phone app pages advanced invitation");
        Require(s.Snapshot.CompletedActions.SetEquals(facts)&&s.Snapshot.ChoiceCodes.Count==choices.Count&&choices.All(p=>s.Snapshot.ChoiceCodes.TryGetValue(p.Key,out var code)&&code==p.Value),"Phone app pages mutated story facts");
        Require(s.Flow==FlowState.Phone&&main.Phone.IsOpen,"Phone app pages changed flow");
        Require(s.SaveManual().Success&&s.ManualSaves.Load().Status==LoadStatus.Loaded,"Phone manual save unreadable");
        Require(s.ManualSaves.Load().Snapshot!.DiscoveredIds.Contains("phone.album.netbar")&&s.Flow==FlowState.Phone,"Phone manual save lost discovery or flow");
        main.Phone.Close();
        main.Dialogue.ShowText("葛行舟","我把手机放回口袋。");await Frames(3);
        var focus=GetViewport().GuiGetFocusOwner();
        main.Phone.Open("home");await Frames(3);
        await PhoneClick(main,PhoneBodyButton(main,"App_dialect"));
        await PhoneClick(main,PhoneBodyButton(main,"Entry_dialect_nvjiang"));
        KeyPress(Key.Escape);await Frames(3);
        Require(!main.Phone.IsOpen&&main.Dialogue.IsOpen&&main.Dialogue.Visible&&s.Flow==FlowState.Dialogue,"Phone Esc from app page lost dialogue");
        Require(GetViewport().GuiGetFocusOwner()==focus&&main.Phone.CurrentPage=="messages","Phone close did not restore focus/reset page");
        main.Phone.Open("messages");await Frames(3);
        Require(main.Phone.CurrentPage=="messages"&&PhoneNode<Control>(main,"Frame/Content/MessageScroll").IsVisibleInTree(),"Phone reopen did not show messages");
        main.Phone.Close();
        main.Dialogue.HandleKey(Key.Escape);await Frames(2);
        main.Free();await Frames(3);
    }
    private async Task PhoneFocusLoops()
    {
        var main=await PhoneMain("messages");var s=GetNode<GameSession>("/root/GameSession");
        var apps=PhoneNode<Button>(main,"Frame/Content/AppsButton");var close=PhoneNode<Button>(main,"Frame/Content/CloseButton");
        await PhoneLoop(main,new Control[]{apps,close},"Empty");
        main.Phone.Close();await Frames(2);
        s.AdvanceClock(23);await Frames(2);main.Phone.Open("messages");await Frames(3);
        var answer=PhoneNode<Button>(main,"Frame/Content/AnswerButton");
        Require(answer.IsVisibleInTree()&&answer.HasFocus(),"Phone call answer not focused");
        await PhoneLoop(main,new Control[]{answer,apps,close},"Call");
        main.Phone.Close();await Frames(2);
        main.Phone.Open("home");await Frames(3);
        var back=PhoneNode<Button>(main,"Frame/Content/BackButton");
        await PhoneLoop(main,new Control[]{PhoneBodyButton(main,"App_messages"),PhoneBodyButton(main,"App_album"),PhoneBodyButton(main,"App_recordings"),PhoneBodyButton(main,"App_oldspace"),PhoneBodyButton(main,"App_contacts"),PhoneBodyButton(main,"App_dialect"),back,close},"Home");
        await PhoneClick(main,PhoneBodyButton(main,"App_album"));
        var appBack=PhoneNode<Button>(main,"Frame/Content/BackButton");
        await PhoneLoop(main,new Control[]{PhoneBodyButton(main,"Entry_album_netbar"),PhoneBodyButton(main,"Entry_album_singing"),appBack,close},"App");
        await PhoneClick(main,PhoneBodyButton(main,"Entry_album_netbar"));
        await PhoneLoop(main,new Control[]{PhoneNode<Button>(main,"Frame/Content/BackButton"),close},"Entry");
        KeyPress(Key.Tab);await Frames(3);
        Require(!main.Phone.IsOpen&&s.Flow==FlowState.Field,"Phone Tab from entry did not close");
        main.Phone.Open("home");await Frames(3);
        KeyPress(Key.Escape);await Frames(3);
        Require(!main.Phone.IsOpen&&s.Flow==FlowState.Field,"Phone Esc from home did not close");
        main.Free();await Frames(3);
    }
    private async Task PhoneBackLevels()
    {
        var main=await PhoneMain();var s=GetNode<GameSession>("/root/GameSession");
        var back=PhoneNode<Button>(main,"Frame/Content/BackButton");
        await PhoneClick(main,PhoneBodyButton(main,"App_dialect"));
        await PhoneClick(main,PhoneBodyButton(main,"Entry_dialect_li"));
        Require(main.Phone.CurrentPage=="entry:dialect.li"&&back.Text=="返回列表","Entry back text wrong: "+back.Text);
        await PhoneClick(main,back);
        Require(main.Phone.CurrentPage=="app:dialect"&&back.Text=="返回主屏","App back text wrong: "+back.Text);
        Require(PhoneBodyButton(main,"Entry_dialect_nvjiang").HasFocus(),"App first entry not focused after back");
        await PhoneClick(main,back);
        Require(main.Phone.CurrentPage=="home"&&back.Text=="返回消息","Home back text wrong: "+back.Text);
        await PhoneClick(main,back);
        Require(main.Phone.CurrentPage=="messages"&&!back.IsVisibleInTree(),"Messages should hide back button");
        KeyPress(Key.Backspace);await Frames(3);KeyPress(Key.Backspace);await Frames(3);
        Require(main.Phone.IsOpen&&main.Phone.CurrentPage=="messages","Backspace on messages changed page/closed phone");
        main.Phone.Close();main.Phone.Open("home");await Frames(3);
        await PhoneClick(main,PhoneBodyButton(main,"App_album"));
        await PhoneClick(main,PhoneBodyButton(main,"Entry_album_netbar"));
        Require(main.Phone.CurrentPage=="entry:album.netbar","Backspace fixture entry wrong");
        KeyPress(Key.Backspace);await Frames(3);
        Require(main.Phone.CurrentPage=="app:album"&&PhoneBodyButton(main,"Entry_album_netbar").HasFocus(),"Backspace entry->app wrong");
        KeyPress(Key.Backspace);await Frames(3);
        Require(main.Phone.CurrentPage=="home"&&PhoneBodyButton(main,"App_messages").HasFocus(),"Backspace app->home wrong");
        KeyPress(Key.Backspace);await Frames(3);
        Require(main.Phone.CurrentPage=="messages"&&PhoneNode<Button>(main,"Frame/Content/CloseButton").HasFocus(),"Backspace home->messages wrong");
        main.Phone.Close();main.Free();await Frames(3);
    }
    private async Task PhoneLongDetailScroll()
    {
        var main=await PhoneMain();var s=GetNode<GameSession>("/root/GameSession");
        var entry=s.PhoneApps!.FindEntry("dialect.li")!;
        await PhoneClick(main,PhoneBodyButton(main,"App_dialect"));
        await PhoneClick(main,PhoneBodyButton(main,"Entry_dialect_li"));
        Require(main.Phone.CurrentPage=="entry:dialect.li","Long detail page wrong: "+main.Phone.CurrentPage);
        var scroll=PhoneNode<ScrollContainer>(main,"Frame/Content/AppsScroll");
        var detail=PhoneBodyLabel(main,"DetailBody");
        Require(detail.Text==entry.Body,"Detail body fixture wrong");
        detail.Text=string.Join('\n',Enumerable.Repeat("这一段用于核对长文滚动，读完可以返回列表。",30));await Frames(5);
        KeyPress(Key.Pagedown);await Frames(3);
        Require(scroll.ScrollVertical>0,"Keyboard PageDown cannot scroll long detail");
        KeyPress(Key.Home);await Frames(3);
        Require(scroll.ScrollVertical==0,"Keyboard Home did not reset detail scroll: "+scroll.ScrollVertical);
        detail.Text=string.Join('\n',Enumerable.Repeat("这一段用于核对长文滚动，读完可以返回列表。",60));await Frames(5);
        KeyPress(Key.End);await Frames(3);
        Require(scroll.ScrollVertical>0,"Keyboard End cannot scroll long detail");
        scroll.ScrollVertical=0;await Frames(3);
        var wheelPoint=scroll.GetGlobalRect().GetCenter();
        GetViewport().PushInput(new InputEventMouseButton{Position=wheelPoint,GlobalPosition=wheelPoint,ButtonIndex=MouseButton.WheelDown,Pressed=true},true);await Frames(3);
        Require(scroll.ScrollVertical>0,"Mouse wheel cannot scroll long detail");
        // PushInput 直接进视口，Wheel 按下不配对释放会卡住后续鼠标点击
        GetViewport().PushInput(new InputEventMouseButton{Position=wheelPoint,GlobalPosition=wheelPoint,ButtonIndex=MouseButton.WheelDown,Pressed=false},true);await Frames(2);
        KeyPress(Key.Backspace);await Frames(3);
        Require(main.Phone.CurrentPage=="app:dialect","Backspace from long detail failed");
        await PhoneClick(main,PhoneBodyButton(main,"Entry_dialect_li"));
        Require(main.Phone.CurrentPage=="entry:dialect.li"&&PhoneBodyLabel(main,"DetailBody").Text==entry.Body&&scroll.ScrollVertical==0,"Reopening detail kept test text/scroll: "+main.Phone.CurrentPage);
        main.Phone.Close();main.Free();await Frames(3);
    }
    private static void RequirePhoneFits(MainView main,PanelContainer frame,Vector2I size,int font,string page)
    {
        foreach(var path in new[]{"Frame/Content/StatusBar","Frame/Content/AppsTitle","Frame/Content/AppsHint","Frame/Content/AppsScroll","Frame/Content/BackButton","Frame/Content/CloseButton","Frame/Content/Contact","Frame/Content/Task","Frame/Content/AppsButton"})
        {
            var control=PhoneNode<Control>(main,path);
            if(!control.IsVisibleInTree())continue;
            Require(frame.GetGlobalRect().Grow(.5f).Encloses(control.GetGlobalRect()),"Phone control clipped on "+page+" "+path+" at "+size+" font="+font);
        }
    }
    private async Task PhoneLayoutContainment()
    {
        var window=GetWindow();var oldSize=window.Size;var oldMode=window.ContentScaleMode;
        var s=GetNode<GameSession>("/root/GameSession");
        window.ContentScaleMode=Window.ContentScaleModeEnum.Disabled;
        try
        {
            foreach(var size in new[]{new Vector2I(1280,720),new Vector2I(1920,1080)})
            foreach(var font in new[]{20,32})
            {
                window.Size=size;
                s.SetOptions(new(){SubtitleSize=font,TextSpeed=0,ReducedMotion=true},false);
                var main=await NewPolishMain();
                main.Phone.Open("home");await Frames(4);
                var frame=main.Phone.GetNode<PanelContainer>("Frame");
                var scroll=PhoneNode<ScrollContainer>(main,"Frame/Content/AppsScroll");
                Require(frame.Size.Y>frame.Size.X*1.4f,"Phone lost portrait silhouette "+size+" font="+font);
                Require(main.GetGlobalRect().Encloses(frame.GetGlobalRect()),"Phone frame outside window "+size+" font="+font);
                RequirePhoneFits(main,frame,size,font,"home");
                Require(scroll.Size.Y>=96,"AppsScroll below minimum height "+size+" font="+font);
                foreach(var button in PhoneNode<VBoxContainer>(main,"Frame/Content/AppsScroll/AppsBody").GetChildren().OfType<Button>())
                    Require(button.Size.X<=scroll.Size.X+.5f,"AppsBody button wider than scroll "+button.Name);
                main.Phone.Close();await Frames(2);
                main.Phone.Open("messages");await Frames(4);
                RequirePhoneFits(main,frame,size,font,"messages");
                main.Phone.Close();await Frames(2);
                main.Phone.Open("home");await Frames(4);
                await PhoneClick(main,PhoneBodyButton(main,"App_album"));
                RequirePhoneFits(main,frame,size,font,"app");
                Require(PhoneBodyLabel(main,"Meta_album_netbar").GetThemeFontSize("font_size")==16,"Meta font override wrong");
                await PhoneClick(main,PhoneBodyButton(main,"Entry_album_netbar"));
                RequirePhoneFits(main,frame,size,font,"entry");
                Require(PhoneBodyLabel(main,"DetailBody").GetThemeFontSize("font_size")==20,"Detail body font override wrong");
                Require(PhoneBodyLabel(main,"DetailBody").Size.X<=scroll.Size.X+.5f,"Detail body wider than scroll");
                Require(frame.Size.Y>frame.Size.X*1.4f,"Phone detail lost portrait silhouette");
                main.Phone.Close();main.Free();await Frames(3);
            }
        }
        finally
        {
            window.Size=oldSize;window.ContentScaleMode=oldMode;
            s.SetOptions(new(){SubtitleSize=24,TextSpeed=0,ReducedMotion=true},false);
            await Frames(3);
        }
        GD.Print("PHONE_APPS_LAYOUT_DONE 1280x720 1920x1080");
    }
    private async Task PhoneBindingFailure()
    {
        var s=GetNode<GameSession>("/root/GameSession");s.NewGame();var before=SnapshotJson(s.Snapshot);
        var main=GD.Load<PackedScene>("res://scenes/Main.tscn").Instantiate<MainView>();
        main.GetNode("Phone/Frame/Content/AppsScroll").Free();
        AddChild(main);await Frames(3);
        Require(main.HasMeta("binding_error")&&main.Phone.HasMeta("binding_error"),"Missing phone binding silently repaired");
        Require(main.Phone.CurrentPage=="messages"&&!main.Phone.IsOpen,"Broken phone binding opened");
        main.Phone.Open("home");await Frames(2);
        Require(!main.Phone.IsOpen&&main.Phone.CurrentPage=="messages"&&s.Flow==FlowState.Field,"Broken phone opened home page");
        main.Phone.Open("messages");await Frames(2);
        Require(!main.Phone.IsOpen&&s.Flow==FlowState.Field,"Broken phone opened messages page");
        Require(before==SnapshotJson(s.Snapshot),"Broken phone binding mutated snapshot");
        main.Free();await Frames(3);
    }
}
