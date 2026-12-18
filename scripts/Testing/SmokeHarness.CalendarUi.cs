using Godot;
using GeXingzhou.Domain;
public partial class SmokeHarness
{
    private static T CalendarNode<T>(MainView main,string path) where T:Node =>
        main.Calendar.GetNodeOrNull<T>(path)??throw new InvalidOperationException("Calendar missing node "+path);
    private static Button CalendarButton(MainView main,string name)=>CalendarNode<Button>(main,"Panel/Content/BodyScroll/Body/"+name);
    private static Label CalendarLabel(MainView main,string name)=>CalendarNode<Label>(main,"Panel/Content/BodyScroll/Body/"+name);
    private static Label CalendarStatus(MainView main)=>CalendarNode<Label>(main,"Panel/Content/Status");
    private static Control CalendarPreviewRow(MainView main)=>CalendarNode<Control>(main,"Panel/Content/PreviewRow");
    private static Label CalendarPreview(MainView main)=>CalendarNode<Label>(main,"Panel/Content/PreviewRow/PreviewText");
    private static Button CalendarConfirm(MainView main)=>CalendarNode<Button>(main,"Panel/Content/PreviewRow/ConfirmButton");
    private static Button CalendarCancel(MainView main)=>CalendarNode<Button>(main,"Panel/Content/PreviewRow/CancelButton");
    private static Button CalendarReset(MainView main)=>CalendarNode<Button>(main,"Panel/Content/Footer/ResetButton");
    private static Button CalendarClose(MainView main)=>CalendarNode<Button>(main,"Panel/Content/Footer/CloseButton");
    private async Task CalendarClick(MainView main,Control control)
    {
        var scroll=CalendarNode<ScrollContainer>(main,"Panel/Content/BodyScroll");
        if(scroll.IsAncestorOf(control)){scroll.EnsureControlVisible(control);await Frames(3);}
        await JournalClick(control);
    }
    private async Task CalendarOpenDay2(MainView main)
    {
        var s=GetNode<GameSession>("/root/GameSession");
        if(main.Calendar.IsOpen)main.Calendar.Close();
        s.NewGame();await Frames(2);
        Require(main.Calendar.Open(),"Calendar Day2 fixture open failed");
        await CalendarClick(main,CalendarButton(main,"AdvanceButton"));
        await CalendarClick(main,CalendarConfirm(main));
        Require(s.CalendarState!.Day==2&&s.CalendarState.BlockIndex==0&&s.CalendarState.ActionBudgetRemaining==3,"Calendar Day2 fixture state wrong");
    }
    private static void CalendarReachDay3(GameSession s)
    {
        s.NewGame();
        Require(s.AdvanceCalendarDay().Applied,"Day1 advance fixture failed");
        Require(s.EnterCalendarHotel().Applied,"Hotel fixture failed");
        Require(s.CompleteCalendarAction("night.rehearsal").Applied,"Rehearsal fixture failed");
        Require(s.AdvanceCalendarDay().Applied,"Day2 advance fixture failed");
    }
    private async Task CalendarUiChecks()
    {
        await CalendarOpenClose();GD.Print("CALENDAR_UI_PASS OpenClose");
        await CalendarBlockedSources();GD.Print("CALENDAR_UI_PASS BlockedSources");
        await CalendarModalIsolation();GD.Print("CALENDAR_UI_PASS ModalIsolation");
        await CalendarDay1Advance();GD.Print("CALENDAR_UI_PASS Day1Advance");
        await CalendarActionPreviewConfirm();GD.Print("CALENDAR_UI_PASS ActionPreviewAndConfirm");
        await CalendarFamilyChain();GD.Print("CALENDAR_UI_PASS FamilyChainAndZeroBudget");
        await CalendarHotelFollowup();GD.Print("CALENDAR_UI_PASS HotelPreviewAndFollowup");
        await CalendarZeroBudgetHotel();GD.Print("CALENDAR_UI_PASS ZeroBudgetHotel");
        await CalendarSequenceAndChips();GD.Print("CALENDAR_UI_PASS SequenceAndChips");
        await CalendarResetPreviewConfirm();GD.Print("CALENDAR_UI_PASS ResetPreviewAndConfirm");
        await CalendarScenePersistenceReload();GD.Print("CALENDAR_UI_PASS ScenePersistenceAndReload");
        await CalendarFocusAndLayout();GD.Print("CALENDAR_UI_PASS FocusAndLayout");
        await CalendarBindingFailure();GD.Print("CALENDAR_UI_PASS BindingFailure");
    }
    private async Task CalendarOpenClose()
    {
        var main=await NewPolishMain();var s=GetNode<GameSession>("/root/GameSession");
        Require(main.GetNodeOrNull<Control>("Calendar")!=null&&main.GetNodeOrNull<Button>("HUD/CalendarButton")!=null,"Missing authored Calendar nodes");
        KeyPress(Key.C);await Frames(3);
        Require(main.Calendar.IsOpen&&s.Flow==FlowState.Calendar,"C did not open calendar");
        Input.ParseInputEvent(new InputEventKey{Keycode=Key.C,PhysicalKeycode=Key.C,Pressed=true,Echo=true});await Frames(2);
        Require(main.Calendar.IsOpen,"Echo C closed calendar");
        KeyPress(Key.Escape);await Frames(3);
        Require(!main.Calendar.IsOpen&&s.Flow==FlowState.Field,"Esc did not restore Field");
        var hud=main.GetNode<Button>("HUD/CalendarButton");hud.GrabFocus();KeyPress(Key.C);await Frames(3);
        Require(main.Calendar.IsOpen,"Focused C did not open calendar");
        KeyPress(Key.Escape);await Frames(3);
        Require(!main.Calendar.IsOpen&&s.Flow==FlowState.Field&&hud.HasFocus(),"Esc did not restore HUD focus");
        await JournalClick(hud);await Frames(2);
        Require(main.Calendar.IsOpen&&s.Flow==FlowState.Calendar,"HUD click did not open calendar");
        await JournalClick(CalendarClose(main));
        Require(!main.Calendar.IsOpen&&s.Flow==FlowState.Field,"Close click did not restore Field");
        main.Calendar.Close();main.Calendar.Close();
        main.Free();await Frames(2);
    }
    private async Task CalendarAssertBlocked(MainView main,string source)
    {
        var s=GetNode<GameSession>("/root/GameSession");var flow=s.Flow;var focus=GetViewport().GuiGetFocusOwner();var files=JournalFiles(s.SaveDirectory);var stage=s.Snapshot.Stage;
        KeyPress(Key.C);KeyPress(Key.C);await Frames(2);
        Require(!main.Calendar.IsOpen&&s.Flow==flow&&s.Snapshot.Stage==stage,"Blocked C changed "+source);
        Require(GetViewport().GuiGetFocusOwner()==focus&&files==JournalFiles(s.SaveDirectory),"Blocked C changed focus/save "+source);
    }
    private async Task CalendarBlockedSources()
    {
        var main=await NewPolishMain();var s=GetNode<GameSession>("/root/GameSession");
        Require(s.SaveManual().Success,"Calendar blocked save fixture failed");
        main.Phone.Open("messages");await CalendarAssertBlocked(main,"phone");main.Phone.Close();
        main.Dialogue.ShowText("葛行舟","只是站一会儿。");await CalendarAssertBlocked(main,"dialogue");main.Dialogue.HandleKey(Key.Escape);
        main.Choices.Open("先做什么？",new(string,Action)[]{("继续走",()=>{})});await CalendarAssertBlocked(main,"choices");main.Choices.Close();
        s.Flow=FlowState.Transition;await CalendarAssertBlocked(main,"transition");s.Flow=FlowState.Field;
        Require(main.Pause.Open(),"Pause fixture failed");await CalendarAssertBlocked(main,"pause");
        main.Settings.Open();await CalendarAssertBlocked(main,"settings");main.Settings.Close();main.Pause.Close();
        main.Free();await Frames(3);
        s.SetOptions(s.Options with{TextSpeed=0,ReducedMotion=true},false);
        Require(s.Restore(JournalCompletedSnapshot(s.Options,SeededQuickWin()) with{SceneId="convenience_street",PlayerPosition=new(550,520)}).Success,"Evening blocked fixture failed");
        main=GD.Load<PackedScene>("res://scenes/Main.tscn").Instantiate<MainView>();
        AddChild(main);await Frames(4);
        KeyPress(Key.Escape);await Frames(3);
        main.World.Player.Position=new(550,520);await Frames(19);KeyPress(Key.E);await Frames(3);
        Require(main.Choices.IsOpen,"Street practice menu missing");
        var options=main.Choices.GetNode<VBoxContainer>("Panel/Content/Options").GetChildren().OfType<Button>().ToArray();
        var index=Array.FindIndex(options,o=>o.Text.StartsWith("开始街区的一晚",StringComparison.Ordinal));
        Require(index>=0,"Evening option missing");
        for(int i=0;i<index;i++){KeyPress(Key.Down);await Frames(2);}
        KeyPress(Key.Enter);await Frames(3);
        Require(main.IsNeighborhoodEvening,"Evening fixture did not start");
        var calendarButton=main.GetNode<Button>("HUD/CalendarButton");
        Require(!calendarButton.Visible&&calendarButton.Disabled,"Evening must hide and disable the calendar button");
        var flow=s.Flow;var files=JournalFiles(s.SaveDirectory);
        KeyPress(Key.C);await Frames(2);
        Require(!main.Calendar.IsOpen&&s.Flow==flow&&files==JournalFiles(s.SaveDirectory),"Evening allowed C");
        Require(!main.Calendar.Open(),"Evening allowed Calendar.Open()");
        main.Free();await Frames(3);
    }
    private async Task CalendarModalIsolation()
    {
        var main=await NewDepthSoupMain(new(120,480));var s=GetNode<GameSession>("/root/GameSession");s.SetOptions(s.Options with{RecordEventsEnabled=true},false);
        Require(s.SaveManual().Success,"Calendar save fixture failed");
        await GameTime(.85);main.Audio.PlayCue(AudioCue.PhoneRing);var music=main.Audio.GetNode<AudioStreamPlayer>("Music");var gain=music.VolumeLinear;var stream=music.Stream;
        KeyPress(Key.C);await GameTime(.85);Require(main.Calendar.IsOpen,"Calendar isolation open failed");
        var beforeJson=SnapshotJson(s.Snapshot);var beforeFiles=JournalFiles(s.SaveDirectory);var foot=main.World.Player.Position;
        Require(music.Playing&&ReferenceEquals(stream,music.Stream)&&Math.Abs(music.VolumeLinear-gain*.35)<.001,"Calendar audio did not attenuate continuing music");
        Require(main.Audio.GetNode("Effects").GetChildren().OfType<AudioStreamPlayer>().All(p=>!p.Playing),"Calendar did not stop transient audio");
        s.AdvanceClock(60);foreach(var key in new[]{Key.E,Key.F5,Key.F9,Key.Enter})KeyPress(key);
        foreach(var action in new[]{"move_up","move_down","move_left","move_right"})
        {Input.ActionPress(action);await DepthPhysics(8);Input.ActionRelease(action);await DepthPhysics(2);Require(main.World.Player.Position==foot,"Calendar allowed "+action);}
        Require(!main.Observations.TryObserve(main.World.GetTargets().OfType<ObservationHotspot>().First()),"Calendar allowed observation callback");
        var target=main.World.GetTargets().OfType<ObservationHotspot>().First();var point=main.WorldToUi(target.Shape.GlobalPosition);
        GetViewport().PushInput(new InputEventMouseButton{Position=point,GlobalPosition=point,ButtonIndex=MouseButton.Left,Pressed=true},true);
        GetViewport().PushInput(new InputEventMouseButton{Position=point,GlobalPosition=point,ButtonIndex=MouseButton.Left,Pressed=false},true);await DepthPhysics(4);
        Require(beforeJson==SnapshotJson(s.Snapshot),"Calendar mutated snapshot");Require(beforeFiles==JournalFiles(s.SaveDirectory),"Calendar wrote save/event files");
        Require(main.World.Player.Position==foot&&!main.Dialogue.IsOpen&&main.Calendar.IsOpen,"Calendar allowed movement/observation/load");
        KeyPress(Key.Escape);await GameTime(.85);Require(music.Playing&&ReferenceEquals(stream,music.Stream)&&Math.Abs(music.VolumeLinear-gain)<.001,"Calendar close restarted or attenuated music");
        Require(main.Observations.TryObserve(target),"Observation not restored after calendar");await Finish(main);main.Free();await Frames(3);
    }
    private async Task CalendarDay1Advance()
    {
        var main=await NewPolishMain();var s=GetNode<GameSession>("/root/GameSession");
        Require(main.Calendar.Open(),"Calendar Day1 open failed");await Frames(2);
        Require(CalendarStatus(main).Text=="第 1 天 · 抵达 · 自由探索","Day1 status "+CalendarStatus(main).Text);
        Require(CalendarLabel(main,"Blocks_1").Text=="【抵达】","Day1 blocks line "+CalendarLabel(main,"Blocks_1").Text);
        var advance=CalendarButton(main,"AdvanceButton");
        Require(advance.Text=="进入第二天"&&!advance.Disabled,"Day1 advance not ready");
        await CalendarClick(main,advance);
        Require(CalendarPreviewRow(main).Visible&&CalendarPreview(main).Text=="进入第二天？","Day1 advance preview "+CalendarPreview(main).Text);
        Require(s.CalendarState!.Day==1&&s.CalendarState.BlockIndex==0,"Day1 preview mutated state");
        await CalendarClick(main,CalendarCancel(main));
        Require(!CalendarPreviewRow(main).Visible&&s.CalendarState.Day==1&&CalendarButton(main,"AdvanceButton").HasFocus(),"Day1 cancel wrong");
        await CalendarClick(main,CalendarButton(main,"AdvanceButton"));
        await CalendarClick(main,CalendarConfirm(main));
        Require(s.CalendarState.Day==2&&s.CalendarState.BlockIndex==0&&s.CalendarState.ActionBudgetRemaining==3,"Day1 confirm state wrong");
        Require(CalendarStatus(main).Text=="第 2 天 · 早晨 · 剩余行动点 3","Day2 status "+CalendarStatus(main).Text);
        Require(CalendarLabel(main,"Blocks_2").Text=="【早晨】 → 下午 → 傍晚 → 夜晚","Day2 blocks line "+CalendarLabel(main,"Blocks_2").Text);
        Require(!CalendarPreviewRow(main).Visible,"Day2 preview row still visible");
        main.Calendar.Close();main.Free();await Frames(2);
    }
    private async Task CalendarActionPreviewConfirm()
    {
        var main=await NewPolishMain();var s=GetNode<GameSession>("/root/GameSession");
        await CalendarOpenDay2(main);
        var suit=CalendarButton(main,"Action_errand_suit");
        Require(suit.Text=="取伴郎服"&&!suit.Disabled,"errand.suit should be available: "+CalendarLabel(main,"Hint_errand_suit").Text);
        Require(CalendarLabel(main,"Hint_errand_suit").Text=="花费 1 行动点，早晨 → 下午","errand.suit hint "+CalendarLabel(main,"Hint_errand_suit").Text);
        await CalendarClick(main,suit);
        Require(CalendarPreviewRow(main).Visible&&CalendarPreview(main).Text=="取伴郎服：花费 1 行动点，早晨 → 下午","Action preview text "+CalendarPreview(main).Text);
        Require(s.CalendarState!.Completed.Count==0&&s.CalendarState.ActionBudgetRemaining==3&&s.CalendarState.BlockIndex==0,"Action preview mutated state");
        await CalendarClick(main,CalendarCancel(main));
        Require(!CalendarPreviewRow(main).Visible&&s.CalendarState.Completed.Count==0&&CalendarButton(main,"Action_errand_suit").HasFocus(),"Action cancel wrong");
        await CalendarClick(main,CalendarButton(main,"Action_errand_suit"));
        await CalendarClick(main,CalendarConfirm(main));
        Require(s.CalendarState!.ActionBudgetRemaining==2&&s.CalendarState.BlockIndex==1&&s.CalendarState.Completed.Contains("errand.suit"),"Action confirm state wrong");
        Require(CalendarStatus(main).Text=="第 2 天 · 下午 · 剩余行动点 2","After action status "+CalendarStatus(main).Text);
        var done=CalendarButton(main,"Action_errand_suit");
        Require(done.Disabled&&CalendarLabel(main,"Hint_errand_suit").Text=="已完成","Completed action state wrong: "+CalendarLabel(main,"Hint_errand_suit").Text);
        var locked=CalendarButton(main,"Action_family_stay_conflict");
        Require(locked.Disabled&&CalendarLabel(main,"Hint_family_stay_conflict").Text=="需先完成：送饭给父亲","Requirement hint wrong: "+CalendarLabel(main,"Hint_family_stay_conflict").Text);
        var meal=CalendarButton(main,"Action_family_deliver_meal");
        Require(!meal.Disabled&&CalendarLabel(main,"Hint_family_deliver_meal").Text=="花费 1 行动点，下午 → 傍晚","Meal hint wrong: "+CalendarLabel(main,"Hint_family_deliver_meal").Text);
        Require(!CalendarPreviewRow(main).Visible,"Preview row visible after confirm");
        main.Calendar.Close();main.Free();await Frames(2);
    }
    private async Task CalendarFamilyChain()
    {
        var main=await NewPolishMain();var s=GetNode<GameSession>("/root/GameSession");
        await CalendarOpenDay2(main);
        foreach(var (name,hint) in new[]{("family_deliver_meal","花费 1 行动点，早晨 → 下午"),("family_stay_conflict","花费 1 行动点，下午 → 傍晚"),("family_farm_and_visit","花费 1 行动点，傍晚 → 夜晚")})
        {
            var button=CalendarButton(main,"Action_"+name);
            Require(!button.Disabled&&CalendarLabel(main,"Hint_"+name).Text==hint,"Chain hint wrong for "+name+": "+CalendarLabel(main,"Hint_"+name).Text);
            await CalendarClick(main,button);
            await CalendarClick(main,CalendarConfirm(main));
        }
        Require(s.CalendarState!.ActionBudgetRemaining==0&&s.CalendarState.BlockIndex==3,"Family chain budget/block wrong");
        Require(CalendarStatus(main).Text=="第 2 天 · 夜晚 · 剩余行动点 0","Family chain status "+CalendarStatus(main).Text);
        foreach(var name in new[]{"family_deliver_meal","family_stay_conflict","family_farm_and_visit"})
            Require(CalendarLabel(main,"Hint_"+name).Text=="已完成"&&CalendarButton(main,"Action_"+name).Disabled,"Family action not marked done: "+name);
        var audio=CalendarButton(main,"Action_errand_audio");
        Require(audio.Disabled&&CalendarLabel(main,"Hint_errand_audio").Text=="行动点已用完","Zero budget hint wrong: "+CalendarLabel(main,"Hint_errand_audio").Text);
        var rehearsal=CalendarButton(main,"Action_night_rehearsal");
        Require(rehearsal.Disabled&&CalendarLabel(main,"Hint_night_rehearsal").Text=="进酒店后的夜晚可做","Rehearsal hint wrong: "+CalendarLabel(main,"Hint_night_rehearsal").Text);
        Require(!CalendarButton(main,"HotelButton").Disabled,"Hotel must stay available at zero budget");
        Require(CalendarLabel(main,"Blocks_2").Text=="早晨 → 下午 → 傍晚 → 【夜晚】","Night blocks line "+CalendarLabel(main,"Blocks_2").Text);
        main.Calendar.Close();main.Free();await Frames(2);
    }
    private async Task CalendarHotelFollowup()
    {
        var main=await NewPolishMain();var s=GetNode<GameSession>("/root/GameSession");
        await CalendarOpenDay2(main);
        await CalendarClick(main,CalendarButton(main,"Action_errand_suit"));
        await CalendarClick(main,CalendarConfirm(main));
        var hotel=CalendarButton(main,"HotelButton");
        Require(!hotel.Disabled,"Hotel button should be available");
        await CalendarClick(main,hotel);
        Require(CalendarPreview(main).Text=="前往酒店：剩余 2 行动点；朋友代办：白天送齐喜糖、搬音响配件；今晚收尾「收尾：音响配件」","Hotel preview text "+CalendarPreview(main).Text);
        Require(!s.CalendarState!.AtHotel,"Hotel preview mutated state");
        await CalendarClick(main,CalendarCancel(main));
        Require(!s.CalendarState.AtHotel&&!CalendarPreviewRow(main).Visible,"Hotel cancel mutated state");
        await CalendarClick(main,CalendarButton(main,"HotelButton"));
        await CalendarClick(main,CalendarConfirm(main));
        Require(s.CalendarState.AtHotel&&s.CalendarState.BlockIndex==3,"Hotel confirm state wrong");
        Require(!main.Calendar.IsOpen&&s.InHotelPreview,"Hotel confirm did not close calendar and start preview");
        await WaitUntil(()=>main.World.SceneId=="hotel_soundcheck"&&s.Flow==FlowState.Field,"Hotel enter");
        Require(main.Calendar.Open(),"Hotel calendar reopen failed");await Frames(2);
        Require(CalendarStatus(main).Text=="第 2 天 · 夜晚 · 已在酒店 · 剩余行动点 2","Hotel status "+CalendarStatus(main).Text);
        foreach(var name in new[]{"errand_candy","errand_audio"})
            Require(CalendarButton(main,"Action_"+name).Disabled&&CalendarLabel(main,"Hint_"+name).Text=="朋友代办","Friend cover hint wrong: "+CalendarLabel(main,"Hint_"+name).Text);
        var follow=CalendarButton(main,"Action_followup_audio");
        Require(!follow.Disabled&&CalendarLabel(main,"Hint_followup_audio").Text=="不扣行动点","Followup hint wrong: "+CalendarLabel(main,"Hint_followup_audio").Text);
        foreach(var name in new[]{"followup_suit","followup_candy"})
            Require(CalendarButton(main,"Action_"+name).Disabled&&CalendarLabel(main,"Hint_"+name).Text=="今晚不需要这个收尾","Wrong followup hint: "+CalendarLabel(main,"Hint_"+name).Text);
        var hotelAt=CalendarButton(main,"HotelButton");
        Require(hotelAt.Disabled&&hotelAt.Text=="回到酒店"&&CalendarLabel(main,"HotelHint").Text=="已在酒店现场","Hotel after entry hint wrong: "+CalendarLabel(main,"HotelHint").Text);
        var advance=CalendarButton(main,"AdvanceButton");
        Require(advance.Disabled&&CalendarLabel(main,"AdvanceHint").Text=="先完成晚宴试音","Advance before rehearsal wrong: "+CalendarLabel(main,"AdvanceHint").Text);
        await CalendarClick(main,follow);
        Require(CalendarPreview(main).Text=="收尾：音响配件：不扣行动点","Followup preview text "+CalendarPreview(main).Text);
        await CalendarClick(main,CalendarConfirm(main));
        Require(CalendarButton(main,"Action_followup_audio").Disabled&&CalendarLabel(main,"Hint_followup_audio").Text=="已收尾","Resolved followup hint wrong: "+CalendarLabel(main,"Hint_followup_audio").Text);
        var rehearsal=CalendarButton(main,"Action_night_rehearsal");
        Require(!rehearsal.Disabled,"Rehearsal should be available at hotel");
        await CalendarClick(main,rehearsal);
        Require(CalendarPreview(main).Text=="晚宴试音：不扣行动点","Rehearsal preview text "+CalendarPreview(main).Text);
        await CalendarClick(main,CalendarConfirm(main));
        var advanceReady=CalendarButton(main,"AdvanceButton");
        Require(!advanceReady.Disabled&&CalendarLabel(main,"AdvanceHint").Text=="","Advance not ready after rehearsal: "+CalendarLabel(main,"AdvanceHint").Text);
        await CalendarClick(main,advanceReady);
        Require(CalendarPreview(main).Text=="进入第三天？","Advance preview text "+CalendarPreview(main).Text);
        await CalendarClick(main,CalendarConfirm(main));
        Require(s.CalendarState!.Day==3&&s.CalendarState.BlockIndex==0&&s.CalendarState.HintChipsRemaining==3,"Day3 state wrong");
        Require(CalendarStatus(main).Text=="第 3 天 · 清晨 · 提示筹码 3","Day3 status "+CalendarStatus(main).Text);
        main.Calendar.Close();main.Free();await Frames(2);
    }
    private async Task CalendarZeroBudgetHotel()
    {
        var main=await NewPolishMain();var s=GetNode<GameSession>("/root/GameSession");
        await CalendarOpenDay2(main);
        foreach(var name in new[]{"family_deliver_meal","family_stay_conflict","family_farm_and_visit"})
        {
            await CalendarClick(main,CalendarButton(main,"Action_"+name));
            await CalendarClick(main,CalendarConfirm(main));
        }
        Require(s.CalendarState!.ActionBudgetRemaining==0&&s.CalendarState.BlockIndex==3,"Zero budget fixture wrong");
        var hotel=CalendarButton(main,"HotelButton");
        Require(!hotel.Disabled,"Zero budget hotel must remain enabled");
        await CalendarClick(main,hotel);
        Require(CalendarPreview(main).Text=="前往酒店：剩余 0 行动点；朋友代办：取伴郎服、白天送齐喜糖、搬音响配件；今晚收尾「收尾：音响配件」","Zero budget hotel preview text "+CalendarPreview(main).Text);
        await CalendarClick(main,CalendarConfirm(main));
        Require(s.CalendarState.AtHotel&&s.CalendarState.ActionBudgetRemaining==0,"Zero budget hotel state wrong");
        Require(!main.Calendar.IsOpen&&s.InHotelPreview,"Zero budget hotel confirm did not enter preview");
        await WaitUntil(()=>main.World.SceneId=="hotel_soundcheck"&&s.Flow==FlowState.Field,"Zero budget hotel enter");
        Require(main.Calendar.Open(),"Zero budget hotel calendar reopen failed");await Frames(2);
        Require(CalendarStatus(main).Text=="第 2 天 · 夜晚 · 已在酒店 · 剩余行动点 0","Zero budget hotel status "+CalendarStatus(main).Text);
        var hotelAt=CalendarButton(main,"HotelButton");
        Require(hotelAt.Disabled&&hotelAt.Text=="回到酒店"&&CalendarLabel(main,"HotelHint").Text=="已在酒店现场","Zero budget hotel in-scene hint wrong: "+CalendarLabel(main,"HotelHint").Text);
        main.Calendar.Close();main.Free();await Frames(2);
    }
    private async Task CalendarSequenceAndChips()
    {
        var main=await NewPolishMain();var s=GetNode<GameSession>("/root/GameSession");
        CalendarReachDay3(s);await Frames(2);
        Require(main.Calendar.Open(),"Day3 calendar open failed");await Frames(2);
        Require(CalendarStatus(main).Text=="第 3 天 · 清晨 · 提示筹码 3","Day3 morning status "+CalendarStatus(main).Text);
        Require(CalendarLabel(main,"Blocks_3").Text=="【清晨】 → 接亲 → 晚宴","Day3 blocks line "+CalendarLabel(main,"Blocks_3").Text);
        var shoes=CalendarButton(main,"Action_day3_pickup_shoes");
        Require(shoes.Disabled&&CalendarLabel(main,"Hint_day3_pickup_shoes").Text=="当前时段不可用","Shoes hint at morning wrong: "+CalendarLabel(main,"Hint_day3_pickup_shoes").Text);
        await CalendarClick(main,CalendarButton(main,"Action_day3_morning_prepare"));
        Require(CalendarPreview(main).Text=="清晨：整理衣领与随礼：不扣行动点，清晨 → 接亲","Prepare preview text "+CalendarPreview(main).Text);
        await CalendarClick(main,CalendarConfirm(main));
        Require(CalendarStatus(main).Text=="第 3 天 · 接亲 · 提示筹码 3","Day3 pickup status "+CalendarStatus(main).Text);
        foreach(var remaining in new[]{3,2,1})
        {
            await CalendarClick(main,CalendarButton(main,"Action_day3_pickup_hint"));
            Require(CalendarPreview(main).Text==$"接亲：婚鞋提示：花费 1 枚提示筹码（剩余 {remaining}）","Hint preview text "+CalendarPreview(main).Text);
            await CalendarClick(main,CalendarConfirm(main));
        }
        Require(s.CalendarState!.HintChipsRemaining==0,"Chips not exhausted");
        Require(CalendarStatus(main).Text=="第 3 天 · 接亲 · 提示筹码 0","Zero chips status "+CalendarStatus(main).Text);
        var hint=CalendarButton(main,"Action_day3_pickup_hint");
        Require(hint.Disabled&&CalendarLabel(main,"Hint_day3_pickup_hint").Text=="提示筹码不足","Hint exhaustion text wrong: "+CalendarLabel(main,"Hint_day3_pickup_hint").Text);
        var shoesReady=CalendarButton(main,"Action_day3_pickup_shoes");
        Require(!shoesReady.Disabled&&CalendarLabel(main,"Hint_day3_pickup_shoes").Text=="不扣行动点，接亲 → 晚宴","Shoes hint at pickup wrong: "+CalendarLabel(main,"Hint_day3_pickup_shoes").Text);
        await CalendarClick(main,shoesReady);
        Require(CalendarPreview(main).Text=="接亲：婚鞋与生活问答：不扣行动点，接亲 → 晚宴","Shoes preview text "+CalendarPreview(main).Text);
        await CalendarClick(main,CalendarConfirm(main));
        Require(CalendarStatus(main).Text=="第 3 天 · 晚宴 · 提示筹码 0","Day3 banquet status "+CalendarStatus(main).Text);
        var guitar=CalendarButton(main,"Action_day3_banquet_guitar");
        Require(!guitar.Disabled&&CalendarLabel(main,"Hint_day3_banquet_guitar").Text=="不扣行动点，走完第三天行程","Guitar hint wrong: "+CalendarLabel(main,"Hint_day3_banquet_guitar").Text);
        await CalendarClick(main,guitar);
        Require(CalendarPreview(main).Text=="晚宴：停电与原声吉他：不扣行动点，走完第三天行程","Guitar preview text "+CalendarPreview(main).Text);
        await CalendarClick(main,CalendarConfirm(main));
        Require(CalendarStatus(main).Text=="第 3 天 · 行程已走完 · 提示筹码 0","Day3 complete status "+CalendarStatus(main).Text);
        Require(CalendarLabel(main,"Blocks_3").Text=="清晨 → 接亲 → 晚宴（已走完）","Day3 complete blocks line "+CalendarLabel(main,"Blocks_3").Text);
        var advance=CalendarButton(main,"AdvanceButton");
        Require(advance.Text=="结束三天"&&!advance.Disabled,"Day3 advance not ready");
        await CalendarClick(main,advance);
        Require(CalendarPreview(main).Text=="结束三天？","Finish preview text "+CalendarPreview(main).Text);
        await CalendarClick(main,CalendarConfirm(main));
        Require(s.CalendarState!.Finished&&CalendarStatus(main).Text=="三天已走完","Finished status wrong: "+CalendarStatus(main).Text);
        Require(CalendarLabel(main,"FinishedNote").Text=="三天已走完。可点「重置预演」重新走一遍。","FinishedNote missing or wrong");
        Require(!CalendarPreviewRow(main).Visible,"Finished preview row visible");
        var body=CalendarNode<VBoxContainer>(main,"Panel/Content/BodyScroll/Body");
        Require(body.GetChildren().All(n=>!n.Name.ToString().StartsWith("Action_")&&n.Name.ToString()!="AdvanceButton"&&n.Name.ToString()!="HotelButton"),"Finished body still has action buttons");
        main.Calendar.Close();main.Free();await Frames(2);
    }
    private async Task CalendarResetPreviewConfirm()
    {
        var main=await NewPolishMain();var s=GetNode<GameSession>("/root/GameSession");
        await CalendarOpenDay2(main);
        await CalendarClick(main,CalendarButton(main,"Action_errand_suit"));
        await CalendarClick(main,CalendarConfirm(main));
        Require(s.CalendarState!.Completed.Count==1,"Reset fixture did not advance");
        Require(s.SaveManual().Success,"Reset save fixture failed");
        var beforeJson=SnapshotJson(s.Snapshot);var beforeFiles=JournalFiles(s.SaveDirectory);
        await CalendarClick(main,CalendarReset(main));
        Require(CalendarPreviewRow(main).Visible&&CalendarPreview(main).Text=="重置预演：回到第 1 天 · 抵达？","Reset preview text "+CalendarPreview(main).Text);
        Require(s.CalendarState.Day==2&&s.CalendarState.Completed.Count==1,"Reset preview changed state");
        await CalendarClick(main,CalendarCancel(main));
        Require(!CalendarPreviewRow(main).Visible&&s.CalendarState.Day==2,"Reset cancel changed state");
        await CalendarClick(main,CalendarReset(main));
        await CalendarClick(main,CalendarConfirm(main));
        Require(s.CalendarState!.Day==1&&s.CalendarState.BlockIndex==0&&s.CalendarState.Completed.Count==0&&s.CalendarState.CoveredByFriend.Count==0&&s.CalendarState.FollowupResolved.Count==0,"Reset confirm state wrong");
        Require(CalendarStatus(main).Text=="第 1 天 · 抵达 · 自由探索","Reset status "+CalendarStatus(main).Text);
        Require(beforeJson==SnapshotJson(s.Snapshot),"Calendar reset mutated snapshot");
        Require(beforeFiles==JournalFiles(s.SaveDirectory),"Calendar reset wrote save files");
        main.Calendar.Close();main.Free();await Frames(2);
    }
    private async Task CalendarScenePersistenceReload()
    {
        var main=await NewPolishMain();var s=GetNode<GameSession>("/root/GameSession");
        await CalendarOpenDay2(main);
        Require(s.CompleteCalendarAction("errand.suit").Applied,"Persistence fixture action failed");
        main.Calendar.Close();
        Require(main.ChangeWorld("convenience_street",new(550,520)),"Persistence world change failed");
        await Frames(3);
        Require(main.Calendar.Open(),"Persistence calendar reopen failed");
        Require(CalendarStatus(main).Text=="第 2 天 · 下午 · 剩余行动点 2","Calendar did not survive world change: "+CalendarStatus(main).Text);
        main.Calendar.Close();
        s.NewGame();await Frames(2);
        Require(main.Calendar.Open(),"NewGame calendar reopen failed");
        Require(CalendarStatus(main).Text=="第 1 天 · 抵达 · 自由探索","NewGame did not reset calendar: "+CalendarStatus(main).Text);
        main.Calendar.Close();
        Require(s.AdvanceCalendarDay().Applied,"Restore fixture day advance failed");
        Require(s.Restore(s.Snapshot).Success,"Restore fixture failed");
        Require(s.CalendarState!.Day==1&&s.CalendarState.BlockIndex==0,"Restore did not reset calendar");
        Require(s.AdvanceCalendarDay().Applied,"Reload fixture day advance failed");
        Require(s.SaveManual().Success,"Reload fixture save failed");
        GetTree().CurrentScene=null;KeyPress(Key.F9);await Frames(8);
        var loaded=GetTree().CurrentScene as MainView;Require(loaded!=null,"F9 calendar Main reload failed");
        main.Free();
        Require(loaded!.Calendar.Open(),"Reloaded calendar open failed");
        Require(CalendarStatus(loaded).Text=="第 1 天 · 抵达 · 自由探索","F9 reload did not reset calendar: "+CalendarStatus(loaded).Text);
        loaded.Calendar.Close();GetTree().CurrentScene=null;loaded.Free();await Frames(3);
    }
    private void AssertCalendarFits(MainView main,int font)
    {
        var panel=main.Calendar.GetNode<Control>("Panel");var rect=panel.GetGlobalRect();
        Require(rect.Size.X<=900.1&&rect.Size.Y<=720.1&&main.GetGlobalRect().Grow(-23.9f).Encloses(rect),"Calendar size/safe margin failed: "+rect);
        Require(main.Calendar.GetNode<Label>("Panel/Content/Status").GetThemeFontSize("font_size")==font,"Calendar silently shrank font");
        foreach(var path in new[]{"Panel/Content/Title","Panel/Content/Status","Panel/Content/Caption","Panel/Content/BodyScroll","Panel/Content/Footer"})
            Require(rect.Encloses(main.Calendar.GetNode<Control>(path).GetGlobalRect()),"Calendar fixed control clipped "+path);
        foreach(var button in main.Calendar.FindChildren("*","Button",true,false).OfType<Button>().Where(b=>b.IsVisibleInTree()))
        {
            if(button.Disabled)continue;
            button.GrabFocus();var color=button.GetThemeColor("font_focus_color");
            Require(color.R*.2126f+color.G*.7152f+color.B*.0722f<.5,"Calendar focus text unreadable");
        }
    }
    private async Task CalendarFocusAndLayout()
    {
        var main=await NewPolishMain();var s=GetNode<GameSession>("/root/GameSession");
        var hud=main.GetNode<Button>("HUD/CalendarButton");var fold=main.GetNode<Button>("HUD/TaskFold");var foldText=fold.Text;
        hud.GrabFocus();KeyPress(Key.C);await Frames(3);
        Require(main.Calendar.IsOpen,"Focus fixture open failed");
        foreach(var direction in new[]{Key.Up,Key.Down,Key.Left,Key.Right,Key.Tab})
        {
            KeyPress(direction);await Frames(2);
            Require(main.Calendar.IsAncestorOf(GetViewport().GuiGetFocusOwner()),"Calendar focus escaped via "+direction+" to "+GetViewport().GuiGetFocusOwner()?.GetPath());
        }
        Require(fold.Text==foldText,"Calendar focus activated background HUD");
        KeyPress(Key.Escape);await Frames(2);
        Require(!main.Calendar.IsOpen&&hud.HasFocus(),"Calendar did not restore HUD focus");
        CalendarReachDay3(s);await Frames(2);
        Require(main.Calendar.Open(),"Day3 focus fixture open failed");await Frames(2);
        var enabled=new[]{"Action_day3_morning_prepare","ResetButton","CloseButton"}.Select(n=>n=="ResetButton"?CalendarReset(main):n=="CloseButton"?CalendarClose(main):CalendarButton(main,n)).ToArray();
        var allButtons=main.Calendar.GetNode<Control>("Panel").FindChildren("*","Button",true,false).OfType<Button>().Where(b=>b.IsVisibleInTree()).ToArray();
        Require(allButtons.Count(b=>!b.Disabled)==3&&allButtons.Count(b=>b.Disabled)==4,"Day3 button counts wrong: enabled="+allButtons.Count(b=>!b.Disabled)+" disabled="+allButtons.Count(b=>b.Disabled));
        Require(allButtons.Where(b=>!b.Disabled).SequenceEqual(enabled),"Day3 enabled button order changed");
        Require(GetViewport().GuiGetFocusOwner()==enabled[0],"Calendar initial focus is not first enabled button");
        for(int i=1;i<=3;i++){KeyPress(Key.Tab);await Frames(2);Require(enabled[i%3].HasFocus(),"Calendar Tab cycle broke at step "+i);}
        foreach(var direction in new[]{Key.Up,Key.Down,Key.Left,Key.Right})
        {
            KeyPress(direction);await Frames(2);
            Require(GetViewport().GuiGetFocusOwner() is Button focused&&!focused.Disabled&&main.Calendar.IsAncestorOf(focused),"Calendar "+direction+" hit disabled or escaped");
        }
        Require(CalendarButton(main,"Action_day3_morning_prepare").HasFocus(),"Arrow keys left the enabled action button");
        KeyPress(Key.Enter);await Frames(2);
        Require(CalendarPreviewRow(main).Visible&&CalendarPreview(main).Text=="清晨：整理衣领与随礼：不扣行动点，清晨 → 接亲","Enter did not arm panel action: "+CalendarPreview(main).Text);
        Require(s.CalendarState!.Day==3&&s.CalendarState.BlockIndex==0,"Enter on action mutated state before confirm");
        Require(fold.Text==foldText,"Calendar Enter reached background HUD");
        await CalendarClick(main,CalendarCancel(main));
        Require(!CalendarPreviewRow(main).Visible&&CalendarButton(main,"Action_day3_morning_prepare").HasFocus(),"Cancel did not restore action focus");
        KeyPress(Key.Tab);await Frames(2);
        Require(CalendarReset(main).HasFocus(),"Tab from action did not reach ResetButton");
        main.Calendar.Close();main.Free();await Frames(3);
        var window=GetWindow();var oldSize=window.Size;var oldMode=window.ContentScaleMode;window.ContentScaleMode=Window.ContentScaleModeEnum.Disabled;
        try
        {
            foreach(var size in new[]{new Vector2I(1280,720),new Vector2I(1920,1080),new Vector2I(1440,1080)})
            foreach(var font in new[]{20,24,32})
            {
                window.Size=size;s.SetOptions(new(){SubtitleSize=font,TextSpeed=0,ReducedMotion=true},false);
                var layoutMain=await NewPolishMain();
                var calendarButton=layoutMain.GetNode<Button>("HUD/CalendarButton");
                foreach(var other in new Control[]{layoutMain.GetNode<Button>("HUD/PauseButton"),layoutMain.GetNode<Button>("HUD/JournalButton"),layoutMain.GetNode<Button>("HUD/TaskFold"),layoutMain.GetNode<PanelContainer>("HUD/TaskCard")})
                    Require(!calendarButton.GetGlobalRect().Intersects(other.GetGlobalRect()),"Calendar HUD overlap font="+font+" window="+size+" other="+other.Name);
                Require(layoutMain.GetGlobalRect().Encloses(calendarButton.GetGlobalRect()),"Calendar HUD button clipped at "+size);
                Require(layoutMain.Calendar.Open(),"Calendar layout open failed font="+font+" window="+size);
                await Frames(4);
                AssertCalendarFits(layoutMain,font);
                layoutMain.Calendar.Close();layoutMain.Free();await Frames(2);
            }
        }
        finally{window.Size=oldSize;window.ContentScaleMode=oldMode;await Frames(3);}
    }
    private async Task CalendarBindingFailure()
    {
        var s=GetNode<GameSession>("/root/GameSession");s.NewGame();var before=SnapshotJson(s.Snapshot);
        var main=GD.Load<PackedScene>("res://scenes/Main.tscn").Instantiate<MainView>();
        main.GetNode("Calendar/Panel/Content/BodyScroll").Free();
        AddChild(main);await Frames(3);
        Require(main.HasMeta("binding_error")&&main.Calendar.HasMeta("binding_error")&&!main.Calendar.Open(),"Missing calendar binding silently repaired");
        Require(before==SnapshotJson(s.Snapshot),"Broken calendar binding mutated snapshot");
        main.Free();await Frames(3);
    }
}
