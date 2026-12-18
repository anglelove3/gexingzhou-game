using Godot;
using GeXingzhou.Domain;
public partial class CalendarController : Control
{
    private enum PendingKind { None,Action,Hotel,Advance,Reset }
    private static readonly Color Dark=new(0.2f,0.22f,0.18f,1);
    private static readonly Color Muted=new(0.34f,0.35f,0.3f,1);
    private MainView main=null!;
    private PanelContainer panel=null!;
    private ScrollContainer scroll=null!;
    private Label status=null!,previewText=null!;
    private VBoxContainer body=null!;
    private HBoxContainer previewRow=null!;
    private Button confirm=null!,cancel=null!,reset=null!,close=null!;
    private Control? previousFocus;
    private PendingKind pending=PendingKind.None;
    private string pendingActionId="";
    public bool IsOpen {get;private set;}
    public void Configure(MainView owner)=>main=owner;
    public override void _Ready()
    {
        try
        {
            SceneBindings.Require<ColorRect>(this,"Dim");SceneBindings.Require<Label>(this,"StartupError");
            panel=SceneBindings.Require<PanelContainer>(this,"Panel");
            SceneBindings.Require<Label>(this,"Panel/Content/Title");
            status=SceneBindings.Require<Label>(this,"Panel/Content/Status");
            SceneBindings.Require<Label>(this,"Panel/Content/Caption");
            scroll=SceneBindings.Require<ScrollContainer>(this,"Panel/Content/BodyScroll");
            body=SceneBindings.Require<VBoxContainer>(this,"Panel/Content/BodyScroll/Body");
            previewRow=SceneBindings.Require<HBoxContainer>(this,"Panel/Content/PreviewRow");
            previewText=SceneBindings.Require<Label>(this,"Panel/Content/PreviewRow/PreviewText");
            confirm=SceneBindings.Require<Button>(this,"Panel/Content/PreviewRow/ConfirmButton");confirm.Pressed+=ConfirmPending;
            cancel=SceneBindings.Require<Button>(this,"Panel/Content/PreviewRow/CancelButton");cancel.Pressed+=CancelPending;
            reset=SceneBindings.Require<Button>(this,"Panel/Content/Footer/ResetButton");reset.Pressed+=()=>BeginPending(PendingKind.Reset,"");
            close=SceneBindings.Require<Button>(this,"Panel/Content/Footer/CloseButton");close.Pressed+=Close;
            Resized+=LayoutPanel;LayoutPanel();Visible=false;
        }
        catch(InvalidOperationException ex){SceneBindings.ReportFailure(this,ex.Message);}
    }
    private void LayoutPanel()
    {
        if(panel==null)return;
        var width=Math.Min(900,Math.Max(0,Size.X-48));var height=Math.Min(720,Math.Max(0,Size.Y-48));
        panel.OffsetLeft=-width/2;panel.OffsetRight=width/2;panel.OffsetTop=-height/2;panel.OffsetBottom=height/2;
    }
    public bool Open()
    {
        if(IsOpen||HasMeta("binding_error")||!GodotObject.IsInstanceValid(main)||!main.CanOpenCalendar)return false;
        var session=GetNode<GameSession>("/root/GameSession");
        if(session.Calendar==null||session.CalendarState==null)return false;
        previousFocus=GetViewport().GuiGetFocusOwner();
        IsOpen=true;Visible=true;session.Flow=FlowState.Calendar;
        main.Audio.SetPaused(true);pending=PendingKind.None;pendingActionId="";Refresh();FocusDefault();return true;
    }
    public void Close()
    {
        if(!IsOpen)return;
        IsOpen=false;Visible=false;pending=PendingKind.None;pendingActionId="";previewRow.Visible=false;
        var session=GetNode<GameSession>("/root/GameSession");if(session.Flow==FlowState.Calendar)session.Flow=FlowState.Field;
        main.Audio.SetPaused(false);
        if(GodotObject.IsInstanceValid(previousFocus)&&previousFocus!.IsVisibleInTree())previousFocus.GrabFocus();
        previousFocus=null;
    }
    public bool HandleKey(Key key)
    {
        if(!IsOpen)return false;
        var step=Math.Max(32,(int)scroll.Size.Y-16);
        if(key is Key.C or Key.Escape)Close();
        else if(key==Key.Pagedown)scroll.ScrollVertical+=step;
        else if(key==Key.Pageup)scroll.ScrollVertical-=step;
        else if(key==Key.Home)scroll.ScrollVertical=0;
        else if(key==Key.End)scroll.ScrollVertical=int.MaxValue;
        else if(key is not (Key.E or Key.F5 or Key.F9))return false;
        return true;
    }
    private void Refresh()
    {
        var session=GetNode<GameSession>("/root/GameSession");
        var catalog=session.Calendar;var state=session.CalendarState;
        if(catalog==null||state==null)return;
        foreach(var child in body.GetChildren())child.Free();
        previewRow.Visible=false;pending=PendingKind.None;pendingActionId="";
        status.Text=StatusText(catalog,state);
        foreach(var day in catalog.Days)
        {
            var current=day.Day==state.Day;
            AddLabel($"Day_{day.Day}",$"第 {day.Day} 天 · {ModeName(day.Mode)}",Dark);
            var blockNow=current&&state.BlockIndex<day.Blocks.Count?day.Blocks[state.BlockIndex]:null;
            var blocks=string.Join(" → ",day.Blocks.Select(b=>b==blockNow?$"【{BlockLabel(day.Day,b)}】":BlockLabel(day.Day,b)));
            if(current&&state.BlockIndex>=day.Blocks.Count)blocks+="（已走完）";
            AddLabel($"Blocks_{day.Day}",blocks,Muted);
            if(!current||state.Finished)continue;
            foreach(var action in day.Actions)
            {
                var preview=session.PreviewCalendarAction(action.Id);
                var button=MakeButton("Action_"+Sanitize(action.Id),action.Name);
                button.Disabled=!preview.Allowed;button.SetMeta("action_id",action.Id);
                var id=action.Id;button.Pressed+=()=>BeginPending(PendingKind.Action,id);
                body.AddChild(button);
                var hintText=ActionStateText(day,action,state,preview,catalog);
                AddLabel("Hint_"+Sanitize(action.Id),hintText,Muted).Visible=hintText.Length>0;
            }
            if(day.Mode==CalendarDayMode.Budget)
            {
                var hotel=session.PreviewCalendarHotel();var inHotel=session.InHotelPreview;
                var hotelButton=MakeButton("HotelButton",state.AtHotel?"回到酒店":"前往酒店");
                hotelButton.Disabled=state.AtHotel?inHotel:!hotel.Allowed;
                hotelButton.Pressed+=()=>BeginPending(PendingKind.Hotel,"");
                body.AddChild(hotelButton);
                var hotelHint=state.AtHotel?(inHotel?"已在酒店现场":"已在酒店（夜晚）"):hotel.Allowed?"":ErrorText(hotel.ErrorCode,Array.Empty<string>());
                AddLabel("HotelHint",hotelHint,Muted).Visible=hotelHint.Length>0;
            }
            var advance=session.PreviewCalendarAdvance();
            var advanceButton=MakeButton("AdvanceButton",AdvanceLabel(day));
            advanceButton.Disabled=!advance.Applied;
            advanceButton.Pressed+=()=>BeginPending(PendingKind.Advance,"");
            body.AddChild(advanceButton);
            var advanceHint=AdvanceHintText(day,advance);
            AddLabel("AdvanceHint",advanceHint,Muted).Visible=advanceHint.Length>0;
        }
        if(state.Finished)AddLabel("FinishedNote","三天已走完。可点「重置预演」重新走一遍。",Dark);
        ApplyFocusLoop();
    }
    private Label AddLabel(string name,string text,Color color)
    {
        var label=new Label{Name=name,Text=text,SizeFlagsHorizontal=Control.SizeFlags.ExpandFill,AutowrapMode=TextServer.AutowrapMode.WordSmart};
        label.AddThemeColorOverride("font_color",color);
        body.AddChild(label);
        return label;
    }
    private Button MakeButton(string name,string text)
    {
        var button=new Button{Name=name,Text=text,SizeFlagsHorizontal=Control.SizeFlags.ExpandFill,CustomMinimumSize=new Vector2(0,48)};
        foreach(var slot in new[]{"normal","hover","pressed","focus","disabled"})button.AddThemeStyleboxOverride(slot,close.GetThemeStylebox(slot));
        foreach(var slot in new[]{"font_color","font_focus_color","font_hover_color","font_pressed_color"})button.AddThemeColorOverride(slot,close.GetThemeColor(slot));
        button.AddThemeColorOverride("font_disabled_color",Muted);
        return button;
    }
    private void BeginPending(PendingKind kind,string actionId)
    {
        var session=GetNode<GameSession>("/root/GameSession");
        if(session.Calendar==null||session.CalendarState==null)return;
        pending=kind;pendingActionId=actionId;
        previewText.Text=KindText(kind,actionId);
        previewRow.Visible=true;ApplyFocusLoop();confirm.GrabFocus();
    }
    private string KindText(PendingKind kind,string actionId)
    {
        var session=GetNode<GameSession>("/root/GameSession");var catalog=session.Calendar!;var state=session.CalendarState!;
        if(kind==PendingKind.Action)
        {
            var action=catalog.Actions[actionId];var day=catalog.Days[state.Day-1];var preview=session.PreviewCalendarAction(actionId);
            return $"{action.Name}：{CostText(day,action,preview,state)}";
        }
        if(kind==PendingKind.Hotel)
        {
            if(state.AtHotel)return $"回到酒店：仍为夜晚，剩余 {state.ActionBudgetRemaining} 行动点";
            var hotel=session.PreviewCalendarHotel();
            var names=hotel.WillCover.Count==0?"无":string.Join("、",hotel.WillCover.Select(id=>catalog.Actions[id].Name));
            var followup=hotel.Followup==null?"今晚收尾：无":$"今晚收尾「{catalog.Actions[hotel.Followup].Name}」";
            return $"前往酒店：剩余 {hotel.RemainingBudget} 行动点；朋友代办：{names}；{followup}";
        }
        if(kind==PendingKind.Advance)return $"{AdvanceLabel(catalog.Days[state.Day-1])}？";
        return "重置预演：回到第 1 天 · 抵达？";
    }
    private void ConfirmPending()
    {
        if(pending==PendingKind.None)return;
        var kind=pending;var actionId=pendingActionId;pending=PendingKind.None;pendingActionId="";
        var session=GetNode<GameSession>("/root/GameSession");
        if(kind==PendingKind.Hotel)
        {
            if(session.CalendarState?.AtHotel!=true)
            {
                var entered=session.EnterCalendarHotel();
                if(!entered.Applied){previewText.Text="未能完成："+ErrorText(entered.ErrorCode,Array.Empty<string>());previewRow.Visible=true;return;}
            }
            previewRow.Visible=false;Close();_=main.EnterHotelPreview();return;
        }
        CalendarTransition result;
        if(kind==PendingKind.Action)result=session.CompleteCalendarAction(actionId);
        else if(kind==PendingKind.Advance)result=session.AdvanceCalendarDay();
        else {session.ResetCalendar();result=new CalendarTransition(true,session.CalendarState??new CalendarState());}
        if(!result.Applied)
        {
            var missing=Array.Empty<string>();
            if(kind==PendingKind.Action&&session.Calendar!=null&&session.CalendarState!=null&&session.Calendar.Actions.TryGetValue(actionId,out var failed))missing=MissingNames(failed,session.CalendarState,session.Calendar);
            previewText.Text="未能完成："+ErrorText(result.ErrorCode,missing);previewRow.Visible=true;return;
        }
        previewRow.Visible=false;Refresh();FocusDefault();
    }
    private void CancelPending()
    {
        if(pending==PendingKind.None)return;
        var kind=pending;var actionId=pendingActionId;pending=PendingKind.None;pendingActionId="";
        previewRow.Visible=false;ApplyFocusLoop();
        Button? target=kind switch
        {
            PendingKind.Action=>body.GetNodeOrNull<Button>("Action_"+Sanitize(actionId)),
            PendingKind.Hotel=>body.GetNodeOrNull<Button>("HotelButton"),
            PendingKind.Advance=>body.GetNodeOrNull<Button>("AdvanceButton"),
            PendingKind.Reset=>reset,
            _=>null
        };
        if(target!=null&&target.IsVisibleInTree()&&!target.Disabled)target.GrabFocus();else FocusDefault();
    }
    private void FocusDefault()
    {
        var first=body.FindChildren("*","Button",true,false).OfType<Button>().FirstOrDefault(b=>b.IsVisibleInTree()&&!b.Disabled);
        (first??close).GrabFocus();
    }
    private void ApplyFocusLoop()
    {
        var buttons=panel.FindChildren("*","Button",true,false).OfType<Button>().Where(b=>b.IsVisibleInTree()&&!b.Disabled).ToList();
        SceneBindings.BindFocusLoop(buttons);
    }
    private static string StatusText(CalendarCatalog catalog,CalendarState state)
    {
        if(state.Finished)return "三天已走完";
        var day=catalog.Days[state.Day-1];
        var block=state.BlockIndex<day.Blocks.Count?BlockLabel(day.Day,day.Blocks[state.BlockIndex]):"行程已走完";
        var summary=day.Mode switch
        {
            CalendarDayMode.Free=>"自由探索",
            CalendarDayMode.Budget=>state.AtHotel?$"已在酒店 · 剩余行动点 {state.ActionBudgetRemaining}":$"剩余行动点 {state.ActionBudgetRemaining}",
            _=>$"提示筹码 {state.HintChipsRemaining}"
        };
        return $"第 {day.Day} 天 · {block} · {summary}";
    }
    private static string ModeName(CalendarDayMode mode)=>mode switch{CalendarDayMode.Free=>"自由日",CalendarDayMode.Budget=>"行动预算",_=>"固定行程"};
    private static string BlockLabel(int day,string block)=>day switch
    {
        1=>block=="arrival"?"抵达":block,
        2=>block switch{"morning"=>"早晨","afternoon"=>"下午","evening"=>"傍晚","night"=>"夜晚",_=>block},
        3=>block switch{"morning"=>"清晨","pickup"=>"接亲","banquet"=>"晚宴",_=>block},
        _=>block
    };
    private static string AdvanceLabel(CalendarDay day)=>day.Day switch{1=>"进入第二天",2=>"进入第三天",_=>"结束三天"};
    private static string ActionStateText(CalendarDay day,CalendarAction action,CalendarState state,CalendarPreview preview,CalendarCatalog catalog)
    {
        if(action.FollowupFor!=null&&state.FollowupResolved.Contains(action.FollowupFor))return "已收尾";
        if(state.Completed.Contains(action.Id))return "已完成";
        if(state.CoveredByFriend.Contains(action.Id))return "朋友代办";
        if(preview.Allowed)return CostText(day,action,preview,state);
        return ErrorText(preview.ErrorCode,MissingNames(action,state,catalog));
    }
    private static string CostText(CalendarDay day,CalendarAction action,CalendarPreview preview,CalendarState state)
    {
        var cost=action.Cost>0?$"花费 {action.Cost} 行动点":action.ChipCost>0?$"花费 {action.ChipCost} 枚提示筹码（剩余 {state.HintChipsRemaining}）":"不扣行动点";
        var span=preview.BlockAfter==preview.BlockBefore?"":preview.BlockAfter.Length==0?"，走完第三天行程":$"，{BlockLabel(day.Day,preview.BlockBefore)} → {BlockLabel(day.Day,preview.BlockAfter)}";
        return cost+span;
    }
    private static string[] MissingNames(CalendarAction action,CalendarState state,CalendarCatalog catalog)
    {
        var missing=new List<string>();
        foreach(var id in action.Requires)if(!state.Completed.Contains(id))missing.Add(catalog.Actions.TryGetValue(id,out var required)?required.Name:id);
        return missing.ToArray();
    }
    private static string ErrorText(string? code,IReadOnlyList<string> missing)=>code switch
    {
        "unavailable"=>"日历暂不可用",
        "unknown_action"=>"未找到这项安排",
        "finished"=>"三天已结束",
        "wrong_day"=>"不在今天",
        "duplicate"=>"已完成",
        "requires_missing"=>"需先完成："+string.Join("、",missing),
        "no_budget"=>"行动点已用完",
        "at_hotel"=>"已进酒店，不能再做",
        "not_at_hotel"=>"进酒店后的夜晚可做",
        "no_followup"=>"今晚不需要这个收尾",
        "no_chips"=>"提示筹码不足",
        "wrong_block"=>"当前时段不可用",
        "day_not_ready"=>"当前行程未走完",
        "already_at_hotel"=>"已在酒店（夜晚）",
        _=>"暂时不能这样做"
    };
    private static string AdvanceHintText(CalendarDay day,CalendarTransition advance)
    {
        if(advance.Applied)return "";
        return advance.ErrorCode switch
        {
            "not_at_hotel"=>"先前往酒店",
            "day_not_ready"=>day.Mode==CalendarDayMode.Budget?"先完成晚宴试音":"先走完当前行程",
            _=>ErrorText(advance.ErrorCode,Array.Empty<string>())
        };
    }
    private static string Sanitize(string id)=>id.Replace('.','_');
}
