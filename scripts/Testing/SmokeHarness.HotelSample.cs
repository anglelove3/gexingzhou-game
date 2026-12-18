using Godot;
using GeXingzhou.Domain;
public partial class SmokeHarness
{
    private async Task EnterHotelViaCalendar(MainView main,GameSession s)
    {
        await CalendarClick(main,CalendarButton(main,"HotelButton"));
        await CalendarClick(main,CalendarConfirm(main));
        Require(!main.Calendar.IsOpen&&s.InHotelPreview,"Hotel confirm did not close calendar and start preview");
        await WaitUntil(()=>main.World.SceneId=="hotel_soundcheck"&&s.Flow==FlowState.Field,"Hotel enter");
    }
    private async Task HotelSampleChecks()
    {
        await HotelOfflineTree();GD.Print("HOTEL_PASS OfflineTree");
        await HotelCalendarEntry();GD.Print("HOTEL_PASS CalendarEntry");
        await HotelSnapshotFreeze();GD.Print("HOTEL_PASS SnapshotFreeze");
        await HotelWalkableAndProps();GD.Print("HOTEL_PASS WalkableAndProps");
        await HotelSaveBlocked();GD.Print("HOTEL_PASS SaveBlocked");
        await HotelExitAndReenter();GD.Print("HOTEL_PASS ExitAndReenter");
        await HotelResetKeepsReturn();GD.Print("HOTEL_PASS ResetKeepsReturn");
        await HotelReloadLeavesHotel();GD.Print("HOTEL_PASS ReloadLeavesHotel");
    }
    private Task HotelOfflineTree()
    {
        var world=GD.Load<PackedScene>("res://scenes/world/HotelSoundcheck.tscn").Instantiate<WorldView>();
        Require(world.SceneId=="hotel_soundcheck"&&world.Width==1280&&world.Mode==WorldMode.Depth2D,"Hotel header wrong");
        Require(world.ViewBounds==new Rect2(0,0,1280,540),"Hotel view bounds wrong");
        Require(world.GetNodeOrNull<Sprite2D>("Backdrop")?.Texture!=null,"Hotel backdrop missing");
        Require(world.GetNodeOrNull<PlayerController>("DepthLayers/Actors/Player")!=null,"Hotel player missing");
        var foot=world.GetNodeOrNull<CollisionShape2D>("DepthLayers/Actors/Player/FootCollisionShape2D");
        Require(foot?.Shape is CircleShape2D circle&&Math.Abs(circle.Radius-8)<.001,"Hotel foot radius wrong");
        var ground=world.GetNodeOrNull<CollisionPolygon2D>("Navigation/GroundBoundary/CollisionPolygon2D");
        Require(ground!=null&&!ground.Disabled&&ground.BuildMode==CollisionPolygon2D.BuildModeEnum.Segments,"Hotel ground boundary wrong");
        foreach(var name in new[]{"Console","Stage"})
        {
            var obstacle=world.GetNodeOrNull<CollisionPolygon2D>($"Navigation/Obstacles/{name}/CollisionPolygon2D");
            Require(obstacle!=null&&!obstacle.Disabled&&obstacle.BuildMode==CollisionPolygon2D.BuildModeEnum.Solids,"Hotel obstacle wrong "+name);
        }
        Require(world.GetAnchor("entry").Position==new Vector2(120,460),"Hotel entry anchor wrong");
        Require(world.GetAnchor("exit").Position==new Vector2(48,460),"Hotel exit anchor wrong");
        Require(world.GetAnchor("safe").Position==new Vector2(140,480),"Hotel safe anchor wrong");
        Require(world.GetNodeOrNull<InteractionController>("Interactions")!=null,"Hotel interactions node missing");
        Require(world.GetNodeOrNull<Polygon2D>("DepthLayers/Props/Console")!=null&&world.GetNodeOrNull<Polygon2D>("DepthLayers/Props/Stage")!=null,"Hotel prop blocks missing");
        foreach(var (id,action,caption) in new[]{("hotel_exit","hotel.exit","门口"),("sound_console","hotel.console","调音台"),("sound_stage","hotel.stage","小舞台")})
        {
            var target=world.GetTarget(id);
            Require(target!=null&&target.ActionId==action&&target.Caption==caption&&target.Description.Length>0,"Hotel target wrong "+id);
        }
        var authored=NavigationSceneReader.Read(world);
        var exported=NavigationCatalog.Parse(Godot.FileAccess.GetFileAsString("res://content/vs01/navigation.json"),SceneRegistry.Parse(Godot.FileAccess.GetFileAsString("res://content/vs01/scenes.json")));
        Require(exported.Profiles.TryGetValue("hotel_soundcheck",out var baked)&&NavigationSceneReader.Matches(authored,baked),"Offline hotel navigation differs from baked profile");
        Require(authored.Obstacles.Length==2&&authored.Anchors.Count==3&&authored.FootRadius==8,"Hotel navigation shape wrong");
        world.Free();
        return Task.CompletedTask;
    }
    private async Task HotelCalendarEntry()
    {
        var main=await NewPolishMain();var s=GetNode<GameSession>("/root/GameSession");
        await CalendarOpenDay2(main);
        var hotel=CalendarButton(main,"HotelButton");
        Require(!hotel.Disabled&&hotel.Text=="前往酒店","Day2 hotel button wrong: "+hotel.Text);
        await CalendarClick(main,hotel);
        Require(CalendarPreview(main).Text=="前往酒店：剩余 3 行动点；朋友代办：取伴郎服、白天送齐喜糖、搬音响配件；今晚收尾「收尾：音响配件」","Hotel preview text "+CalendarPreview(main).Text);
        await CalendarClick(main,CalendarCancel(main));
        Require(!CalendarPreviewRow(main).Visible&&!s.CalendarState!.AtHotel&&!s.InHotelPreview&&main.World.SceneId=="community_gate","Hotel cancel mutated state or scene");
        await EnterHotelViaCalendar(main,s);
        Require(s.CalendarState!.AtHotel&&s.CalendarState.BlockIndex==3&&s.InHotelPreview&&main.InHotelPreview,"Hotel entry state wrong");
        Require(main.Calendar.Open(),"Hotel calendar reopen failed");await Frames(2);
        Require(CalendarStatus(main).Text=="第 2 天 · 夜晚 · 已在酒店 · 剩余行动点 3","Hotel entry status "+CalendarStatus(main).Text);
        var hotelAt=CalendarButton(main,"HotelButton");
        Require(hotelAt.Disabled&&hotelAt.Text=="回到酒店"&&CalendarLabel(main,"HotelHint").Text=="已在酒店现场","Hotel entry button/hint wrong: "+CalendarLabel(main,"HotelHint").Text);
        main.Calendar.Close();main.Free();await Frames(2);
    }
    private async Task HotelSnapshotFreeze()
    {
        var main=await NewPolishMain();var s=GetNode<GameSession>("/root/GameSession");
        await CalendarOpenDay2(main);
        var before=SnapshotJson(s.Snapshot);
        await EnterHotelViaCalendar(main,s);
        await Frames(35);
        Require(main.Calendar.Open(),"Hotel freeze calendar open failed");await Frames(5);
        main.Calendar.Close();await Frames(5);
        Require(SnapshotJson(s.Snapshot)==before,"Hotel visit mutated snapshot");
        Require(s.Snapshot.SceneId=="community_gate"&&s.Snapshot.Stage==SliceStage.FreeArrival,"Hotel snapshot scene/stage wrong");
        main.Free();await Frames(2);
    }
    private async Task HotelWalkableAndProps()
    {
        var main=await NewPolishMain();var s=GetNode<GameSession>("/root/GameSession");
        await CalendarOpenDay2(main);
        await EnterHotelViaCalendar(main,s);
        var start=main.World.Player.Position;
        Input.ActionPress("move_right");await DepthPhysics(30);Input.ActionRelease("move_right");await DepthPhysics(15);
        var walked=main.World.Player.Position;
        Require(walked.X>start.X+10,"Hotel player did not walk: "+start+" -> "+walked);
        Require(NavigationGeometry.CanStand(main.World.Navigation,new Position2(walked.X,walked.Y)),"Hotel walked position not standable");
        var beforeJson=SnapshotJson(s.Snapshot);var beforeCount=s.Snapshot.DiscoveredIds.Count;
        main.World.Player.Position=new Vector2(660,450);main.World.Player.Velocity=Vector2.Zero;await Frames(19);
        KeyPress(Key.E);await Frames(3);
        Require(main.Dialogue.IsOpen&&s.Flow==FlowState.Dialogue,"Hotel console notice did not open");
        Require(main.Dialogue.GetNode<Label>("Panel/Content/NameLabel").Text=="调音台","Hotel console notice title wrong");
        KeyPress(Key.Escape);await Frames(3);
        Require(!main.Dialogue.IsOpen&&s.Flow==FlowState.Field,"Hotel console notice did not close");
        Require(SnapshotJson(s.Snapshot)==beforeJson&&s.Snapshot.DiscoveredIds.Count==beforeCount,"Hotel prop notice mutated snapshot");
        main.Free();await Frames(2);
    }
    private async Task HotelSaveBlocked()
    {
        var main=await NewPolishMain();var s=GetNode<GameSession>("/root/GameSession");
        Require(s.SaveManual().Success,"Hotel save fixture failed");
        await CalendarOpenDay2(main);
        await EnterHotelViaCalendar(main,s);
        var files=JournalFiles(s.SaveDirectory);
        var manual=s.SaveManual();
        Require(!manual.Success&&manual.Message.Contains("不写入存档"),"Hotel manual save allowed: "+manual.Message);
        Require(s.SaveMessage.Contains("不写入存档")&&s.SaveMessage==manual.Message,"Hotel manual save message wrong: "+s.SaveMessage);
        var checkpoint=s.SaveCheckpoint();
        Require(!checkpoint.Success&&checkpoint.Message.Contains("不写入存档"),"Hotel checkpoint allowed: "+checkpoint.Message);
        Require(s.SaveMessage==manual.Message,"Hotel checkpoint overwrote save message: "+s.SaveMessage);
        Require(main.SafeSavePosition==s.HotelReturnPosition,"Hotel safe save position leaked: "+main.SafeSavePosition);
        KeyPress(Key.F5);await Frames(2);
        Require(s.SaveMessage==manual.Message,"Hotel F5 changed save message: "+s.SaveMessage);
        Require(JournalFiles(s.SaveDirectory)==files,"Hotel save touched disk");
        main.Free();await Frames(2);
    }
    private async Task HotelExitAndReenter()
    {
        var main=await NewPolishMain();var s=GetNode<GameSession>("/root/GameSession");
        await CalendarOpenDay2(main);
        var returnScene=s.Snapshot.SceneId;
        var returnPosition=new Position2(main.World.Player.Position.X,main.World.Player.Position.Y);
        Require(returnScene=="community_gate","Hotel return scene fixture wrong: "+returnScene);
        await EnterHotelViaCalendar(main,s);
        Require(main.World.GetTarget("hotel_exit")!.TryInteract(s),"Hotel exit interaction rejected");
        await WaitUntil(()=>main.World.SceneId==returnScene&&s.Flow==FlowState.Field&&!s.InHotelPreview,"Hotel exit return");
        var back=main.World.Player.Position;
        Require(Math.Abs(back.X-returnPosition.X)<.05&&Math.Abs(back.Y-returnPosition.Y)<.05,"Hotel exit position drifted: "+back+" vs "+returnPosition);
        Require(s.Snapshot.SceneId==returnScene&&s.CalendarState!.Day==2&&s.CalendarState.AtHotel&&s.CalendarState.BlockIndex==3,"Hotel exit state wrong");
        Require(main.Calendar.Open(),"Hotel after exit calendar reopen failed");await Frames(2);
        Require(CalendarStatus(main).Text=="第 2 天 · 夜晚 · 已在酒店 · 剩余行动点 3","Hotel after exit status "+CalendarStatus(main).Text);
        var hotel=CalendarButton(main,"HotelButton");
        Require(!hotel.Disabled&&hotel.Text=="回到酒店"&&CalendarLabel(main,"HotelHint").Text=="已在酒店（夜晚）","Hotel after exit button/hint wrong: "+CalendarLabel(main,"HotelHint").Text);
        await CalendarClick(main,hotel);
        Require(CalendarPreview(main).Text=="回到酒店：仍为夜晚，剩余 3 行动点","Hotel reenter preview text "+CalendarPreview(main).Text);
        await CalendarClick(main,CalendarConfirm(main));
        Require(!main.Calendar.IsOpen&&s.CalendarState.ActionBudgetRemaining==3,"Hotel reenter did not close or charged budget");
        await WaitUntil(()=>main.World.SceneId=="hotel_soundcheck"&&s.Flow==FlowState.Field,"Hotel reenter");
        Require(s.InHotelPreview&&s.CalendarState.AtHotel&&s.CalendarState.ActionBudgetRemaining==3,"Hotel reenter state wrong");
        Require(s.Snapshot.SceneId==returnScene&&s.Snapshot.Stage==SliceStage.FreeArrival,"Hotel reenter mutated snapshot scene");
        main.Free();await Frames(2);
    }
    private async Task HotelResetKeepsReturn()
    {
        var main=await NewPolishMain();var s=GetNode<GameSession>("/root/GameSession");
        await CalendarOpenDay2(main);
        var returnScene=s.Snapshot.SceneId;
        await EnterHotelViaCalendar(main,s);
        Require(main.Calendar.Open(),"Hotel reset calendar reopen failed");await Frames(2);
        await CalendarClick(main,CalendarReset(main));
        Require(CalendarPreview(main).Text=="重置预演：回到第 1 天 · 抵达？","Hotel reset preview text "+CalendarPreview(main).Text);
        await CalendarClick(main,CalendarConfirm(main));
        Require(s.CalendarState!.Day==1&&s.CalendarState.BlockIndex==0&&!s.CalendarState.AtHotel,"Hotel reset state wrong");
        Require(CalendarStatus(main).Text=="第 1 天 · 抵达 · 自由探索","Hotel reset status "+CalendarStatus(main).Text);
        Require(s.InHotelPreview&&main.InHotelPreview&&main.World.SceneId=="hotel_soundcheck","Hotel reset dropped preview state");
        main.Calendar.Close();await Frames(2);
        Require(main.World.GetTarget("hotel_exit")!.TryInteract(s),"Hotel reset exit interaction rejected");
        await WaitUntil(()=>main.World.SceneId==returnScene&&s.Flow==FlowState.Field&&!s.InHotelPreview,"Hotel reset exit return");
        main.Free();await Frames(2);
    }
    private async Task HotelReloadLeavesHotel()
    {
        var main=await NewPolishMain();var s=GetNode<GameSession>("/root/GameSession");
        var savedScene=s.Snapshot.SceneId;
        Require(s.SaveManual().Success,"Hotel reload manual save fixture failed");
        await CalendarOpenDay2(main);
        await EnterHotelViaCalendar(main,s);
        Require(s.InHotelPreview&&main.InHotelPreview,"Hotel reload preview fixture failed");
        GetTree().CurrentScene=null;KeyPress(Key.F9);await Frames(8);
        var loaded=GetTree().CurrentScene as MainView;
        Require(loaded!=null,"Hotel F9 did not load main");
        main.Free();
        Require(loaded!.World.SceneId==savedScene&&!s.InHotelPreview&&!loaded.InHotelPreview,"Hotel F9 kept preview state");
        Require(s.CalendarState!.Day==1&&s.CalendarState.BlockIndex==0&&!s.CalendarState.AtHotel,"Hotel F9 calendar not reset");
        Require(loaded.Calendar.Open(),"Hotel F9 calendar open failed");await Frames(2);
        Require(CalendarStatus(loaded).Text=="第 1 天 · 抵达 · 自由探索","Hotel F9 status "+CalendarStatus(loaded).Text);
        loaded.Calendar.Close();GetTree().CurrentScene=null;loaded.Free();await Frames(3);
    }
}
