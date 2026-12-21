using Godot;
using GeXingzhou.Domain;
public partial class MainView : Control
{
    public WorldView World {get;private set;}=null!;
    public DialogueController Dialogue {get;private set;}=null!;
    public PhoneController Phone {get;private set;}=null!;
    public ChoiceController Choices {get;private set;}=null!;
    public SceneFlow SceneFlow {get;private set;}=null!;
    public SoupMemoryController? Memory {get;private set;}
    public SettingsController Settings {get;private set;}=null!;private int lastFont;
    public RestController Rest {get;private set;}=null!;
    public GuidanceController Guidance {get;private set;}=null!;
    public ObservationController Observations {get;private set;}=null!;
    private bool goalExpanded;
    public SoupSeatController SoupSeat {get;private set;}=null!;
    public AudioDirector Audio {get;private set;}=null!;
    public PauseController Pause {get;private set;}=null!;
    public SliceEndController SliceEnd {get;private set;}=null!;
    public JournalController Journal {get;private set;}=null!;
    public CalendarController Calendar {get;private set;}=null!;
    public bool CanOpenJournal=>!IsNeighborhoodEvening&&!HasMeta("binding_error")&&GodotObject.IsInstanceValid(World)&&World.IsInsideTree()&&GetNode<GameSession>("/root/GameSession").Flow==FlowState.Field&&Memory==null&&!Rest.IsActive&&!SoupSeat.IsActive&&!Phone.IsOpen&&!Dialogue.IsOpen&&!Choices.IsOpen&&!Pause.IsOpen&&!Settings.IsOpen&&!SliceEnd.IsOpen;
    public bool CanOpenCalendar=>!IsNeighborhoodEvening&&!HasMeta("binding_error")&&GodotObject.IsInstanceValid(World)&&World.IsInsideTree()&&GetNode<GameSession>("/root/GameSession").Flow==FlowState.Field&&Memory==null&&!Rest.IsActive&&!SoupSeat.IsActive&&!Phone.IsOpen&&!Dialogue.IsOpen&&!Choices.IsOpen&&!Pause.IsOpen&&!Settings.IsOpen&&!SliceEnd.IsOpen&&GetNode<GameSession>("/root/GameSession").CalendarState!=null;
    public bool CanPause=>!IsNeighborhoodEvening&&World!=null&&GetNode<GameSession>("/root/GameSession").Flow==FlowState.Field&&!Rest.IsActive&&!SoupSeat.IsActive&&!Phone.IsOpen&&!Dialogue.IsOpen&&!Choices.IsOpen&&Memory==null;
    public bool InHotelPreview=>GetNode<GameSession>("/root/GameSession").InHotelPreview;
    public Position2 SafeSavePosition
    {
        get
        {
            var s=GetNode<GameSession>("/root/GameSession");
            if(s.InHotelPreview)return s.HotelReturnPosition;
            return s.Snapshot.SceneId=="memory_soup_table"?s.Snapshot.PlayerPosition:
                SoupSeat?.IsActive==true?SoupSeat.SavePosition:Rest?.IsActive==true?Rest.SavePosition:new(World.Player.Position.X,World.Player.Position.Y);
        }
    }
    public string WorldLoadError {get;private set;}="";
    public int PaymentFeedbackCount {get;private set;}
    private Label prompt=null!;private Label status=null!;private SubViewport viewport=null!;
    private WorldDisplayController display=null!;private bool heardVoice,heardRing;private double noticeSeconds;
    private float noticeTop, noticeHeight;
    private CombatDemo? storySpar;
    private string streetDuelOpponent = StoryOpponents.Quick;
    private static readonly Dictionary<string, Rect2> StreetDuelAreas = new()
    {
        [StoryOpponents.Quick] = new(440, 458, 220, 94),
        [StoryOpponents.Guard] = new(900, 458, 220, 94),
        [StoryOpponents.Roamer] = new(120, 458, 220, 94),
        [StoryOpponents.Leader] = new(1240, 458, 220, 94)
    };
    public override void _Ready()
    {
        try
        {
            Audio=SceneBindings.Require<AudioDirector>(this,"Audio");
            viewport=SceneBindings.Require<SubViewport>(this,"WorldDisplay/WorldViewport");
            display=SceneBindings.Require<WorldDisplayController>(this,"WorldDisplay");
            Dialogue=SceneBindings.Require<DialogueController>(this,"Dialogue");
            Phone=SceneBindings.Require<PhoneController>(this,"Phone");
            Choices=SceneBindings.Require<ChoiceController>(this,"Choices");
            Settings=SceneBindings.Require<SettingsController>(this,"Settings");
            Rest=SceneBindings.Require<RestController>(this,"Rest");
            Guidance=SceneBindings.Require<GuidanceController>(this,"Guidance");
            Guidance.Configure(this);
            Observations=SceneBindings.Require<ObservationController>(this,"Observations");Observations.Configure(this);
            SoupSeat=SceneBindings.Require<SoupSeatController>(this,"SoupSeat");SoupSeat.Configure(this);
            Pause=SceneBindings.Require<PauseController>(this,"Pause");Pause.Configure(this);
            SliceEnd=SceneBindings.Require<SliceEndController>(this,"SliceEnd");SliceEnd.Configure(this);
            Journal=SceneBindings.Require<JournalController>(this,"Journal");Journal.Configure(this);
            SceneBindings.Require<Button>(this,"HUD/JournalButton").Pressed+=()=>Journal.Open();
            Calendar=SceneBindings.Require<CalendarController>(this,"Calendar");Calendar.Configure(this);
            SceneBindings.Require<Button>(this,"HUD/CalendarButton").Pressed+=()=>Calendar.Open();
            SceneBindings.Require<Button>(this,"HUD/PauseButton").Pressed+=()=>{if(IsNeighborhoodEvening)OpenEveningPause();else Pause.Open();};
            SceneFlow=SceneBindings.Require<SceneFlow>(this,"SceneFlow");SceneFlow.Main=this;
            status=SceneBindings.Require<Label>(this,"HUD/TaskCard/TaskText");
            SceneBindings.Require<Button>(this,"HUD/TaskFold").Pressed+=()=>goalExpanded=!goalExpanded;
            prompt=SceneBindings.Require<Label>(this,"HUD/InteractionHint");
            var notice=SceneBindings.Require<Label>(this,"Notice");
            noticeTop=notice.OffsetTop;noticeHeight=notice.OffsetBottom-notice.OffsetTop;
            if(FindChildren("*","",true,false).Any(n=>n.HasMeta("binding_error")))
                throw new InvalidOperationException("界面或世界引用不完整，请查看场景错误提示。");
            var s=GetNode<GameSession>("/root/GameSession");var growthNotice=s.TakeGrowthImportNotice();var candidate=s.PendingRestore??s.Snapshot;
            if(s.Saves.ValidateSnapshot(candidate) is {} invalid)throw new InvalidOperationException("无法读取进度："+invalid);
            var worldScene=candidate.SceneId=="memory_soup_table"?"soup_shop":candidate.SceneId;
            var worldPosition=candidate.SceneId=="memory_soup_table"?candidate.ReturnContext!.Position:candidate.PlayerPosition;
            World=viewport.GetChildren().OfType<WorldView>().Single();
            if(World.SceneId!=worldScene&&!ChangeWorld(worldScene,worldPosition))
                throw new InvalidOperationException("无法加载存档中的场景。");
            if(World.HasMeta("binding_error"))throw new InvalidOperationException(World.GetMeta("binding_error").AsString());
            World.Player.Position=new(worldPosition.X,worldPosition.Y);
            if(s.PendingRestore!=null)
            {
                World.Player.Position=candidate.SceneId=="memory_soup_table"?new Vector2(candidate.ReturnContext!.Position.X,candidate.ReturnContext.Position.Y):new(candidate.PlayerPosition.X,candidate.PlayerPosition.Y);
                if(candidate.SceneId=="memory_soup_table"&&!EnterMemoryView()){ShowNotice("继续失败","回忆场景无法加载，原档保留。请返回菜单重试。");return;}
                if(!s.Restore(candidate).Success){ShowNotice("继续失败","存档内容无效，原档保留。");return;}
                if(candidate.SceneId=="memory_soup_table"&&candidate.MemoryState!.Completed)_=ReturnMemory(true);
            }
            Theme=s.CreateUiTheme();lastFont=s.Options.SubtitleSize;
            display.Configure(World);
            heardVoice=s.Snapshot.InvitationState.VoiceReceived;heardRing=s.Snapshot.InvitationState.PhoneRinging;Audio.SetScene(s.Snapshot.SceneId);
            if(s.Snapshot.Evening is {} eveningState)RestoreEvening(eveningState);
            if(growthNotice.Length>0)ShowNonBlockingNotice("成长",growthNotice);
            if(s.Snapshot.Stage==SliceStage.SliceComplete&&s.Snapshot.Evening==null)SliceEnd.ShowCompleted();
        }
        catch(InvalidOperationException ex){SceneBindings.ReportFailure(this,ex.Message);}
    }
    public override void _Process(double delta)
    {
        var s=GetNode<GameSession>("/root/GameSession");
        if(s.TakeGrowthImportNotice() is {Length:>0} laterGrowthNotice)ShowNonBlockingNotice("成长",laterGrowthNotice);
        if(!IsNeighborhoodEvening)s.AdvanceClock(delta);
        noticeSeconds=Math.Max(0,noticeSeconds-delta);
        var invitation=s.Snapshot.InvitationState;
        if(invitation.VoiceReceived&&!heardVoice)Audio.PlayCue(AudioCue.PhoneMessage);
        if(invitation.PhoneRinging&&!heardRing)Audio.PlayCue(AudioCue.PhoneRing);
        if(!invitation.PhoneRinging)Audio.StopCue(AudioCue.PhoneRing);
        heardVoice=invitation.VoiceReceived;heardRing=invitation.PhoneRinging;
        if(lastFont!=s.Options.SubtitleSize){lastFont=s.Options.SubtitleSize;Theme=s.CreateUiTheme();}
        if(Rest.IsActive)prompt.Text=GetNode<RestOptionsController>("RestOptions").IsOpen?"Esc 收起选项":"E 休息选项 · Esc 起身 · Tab 手机";
        else if(SoupSeat.IsActive)prompt.Text=SoupSeat.IsActing?"稍等一会儿":"E 桌边选项 · Esc 起身 · Tab 手机";
        else if(World.Interactions.Prompt.StartsWith("E"))prompt.Text=World.Interactions.Prompt;
        else
        {
            prompt.Text=World.Interactions.Prompt+(IsNeighborhoodEvening?" · Esc 当晚菜单":" · Tab 手机 · J 今日记事");
            if(s.Options.Assistance)prompt.Text+=" · 靠近标记按 E";
        }
        prompt.Visible=s.Flow==FlowState.Field;
        var place=World.SceneId switch{"soup_shop"=>"鸭血粉丝汤店","convenience_street"=>"便利店街","hotel_soundcheck"=>"酒店试音间",_=>"安置小区"};
        status.Text=EveningStatus()??((goalExpanded?"葛行舟 · "+place+"\n":"")+GameSession.TaskText(s.Snapshot)+(s.Snapshot.InvitationState.PhoneRinging?" · 【来电】":"")+(s.SaveMessage.Length>0?"\n"+s.SaveMessage:""));
        if(goalExpanded&&!IsNeighborhoodEvening)status.Text+="\n"+JournalProjection.RouteHint(s.Snapshot);
        var card=GetNode<PanelContainer>("HUD/TaskCard");var fold=GetNode<Button>("HUD/TaskFold");
        var font=status.GetThemeFont("font");var fontSize=status.GetThemeFontSize("font_size");
        var desiredWidth=status.Text.Split('\n').Max(line=>font.GetStringSize(line,fontSize:fontSize).X)+48;
        var foldWidth=Math.Max(44,fold.GetCombinedMinimumSize().X);
        var maximumWidth=Math.Max(160,Size.X-504-card.OffsetLeft-8-foldWidth-16);
        card.OffsetRight=card.OffsetLeft+Math.Clamp(desiredWidth,Math.Min(240,maximumWidth),maximumWidth);
        var availableTextWidth=Math.Max(1,card.OffsetRight-card.OffsetLeft-48);
        var lines=status.Text.Split('\n').Sum(line=>Math.Max(1,(int)Math.Ceiling(font.GetStringSize(line,fontSize:fontSize).X/availableTextWidth)));
        card.OffsetBottom=card.OffsetTop+lines*font.GetHeight(fontSize)+40;
        var notice=GetNode<Label>("Notice");
        notice.Visible=noticeSeconds>0&&(!IsNeighborhoodEvening||s.Flow==FlowState.Field);
        notice.OffsetTop=IsNeighborhoodEvening?card.OffsetBottom+8:noticeTop;
        notice.OffsetBottom=notice.OffsetTop+noticeHeight;
        fold.OffsetLeft=card.OffsetRight+8;fold.OffsetRight=fold.OffsetLeft+foldWidth;fold.Text=goalExpanded?"－":"＋";
        var hintFont=prompt.GetThemeFont("font");var hintSize=prompt.GetThemeFontSize("font_size");
        var hintLines=Math.Max(1,(int)Math.Ceiling(hintFont.GetStringSize(prompt.Text,fontSize:hintSize).X/Math.Max(1,Size.X-60)));
        prompt.OffsetTop=-20-Math.Max(48,hintLines*hintFont.GetHeight(hintSize)+12);
        var guidance=GetNode<Label>("HUD/Guidance");guidance.OffsetBottom=prompt.OffsetTop-8;guidance.OffsetTop=guidance.OffsetBottom-hintFont.GetHeight(hintSize)-12;
        World.RefreshQuestActors(s.Snapshot, storySpar?.Name == "StreetDuel" || storySpar?.Name == "EveningDuel" || storySpar?.Name == "StreetPair");
        Guidance.Refresh();
        var pauseButton=GetNode<Button>("HUD/PauseButton");pauseButton.Visible=CanPause||(IsNeighborhoodEvening&&s.Flow==FlowState.Field);pauseButton.Disabled=!pauseButton.Visible;
        var journalButton=GetNode<Button>("HUD/JournalButton");
        journalButton.Visible=!IsNeighborhoodEvening;journalButton.Disabled=!CanOpenJournal;
        var calendarButton=GetNode<Button>("HUD/CalendarButton");calendarButton.Visible=!IsNeighborhoodEvening;calendarButton.Disabled=!CanOpenCalendar;
    }
    public void ShowNotice(string title,string body)
    {
        Dialogue.ShowText(title,body);
    }
    public void ShowNonBlockingNotice(string title,string body)
    {
        var label=GetNode<Label>("Notice");label.Text=title+"："+body;label.Visible=true;noticeSeconds=8;
    }
    public void ShowDialogue(string id,Action? done=null){if(!Dialogue.Open(id,done))ShowNotice("内容提示","这段内容暂时无法加载。按E或Esc回到自由走动。");}
    public void HandleInteraction(Interactable target)
    {
        if(IsNeighborhoodEvening){HandleEveningInteraction(target);return;}
        var s=GetNode<GameSession>("/root/GameSession");
        if(target is BenchView bench&&target.ActionId=="rest.bench"){Rest.Begin(bench);return;}
        if(target.ActionId=="invitation.meeting_complete")ShowDialogue("invitation.meeting",()=>s.TryDispatch(new(target.ActionId,"meeting","invitation-1")));
        else if(target.ActionId=="candy.hey.delivered")
        {
            if(s.Snapshot.Stage==SliceStage.CandyHeyPending)ShowDialogue("hey.delivery",()=>{if(s.TryDispatch(new(target.ActionId,"delivered","hey-1")).Applied){World.ShowCandyHandover();Audio.PlayCue(AudioCue.Candy);}OfferHey();});
            else if(s.Snapshot.Stage>=SliceStage.CandyHeyDelivered)OfferHey();else ShowNotice("Hey哥","先去小区门口找张大炮吧。");
        }
        else if (target.ActionId == "street.duel" && s.Snapshot.Stage == SliceStage.SliceComplete)
            OpenStreetPracticeMenu(target);
        else if(target.ActionId=="soup.meet")
        {
            if(s.Snapshot.Stage<SliceStage.CandyHeyDelivered){ShowNotice("桌边","先把张大炮托你的喜糖交给Hey哥。");return;}
            if(SoupSeat.IsActing)return;
            if(SoupSeat.IsActive)OpenSoupMeeting();else SoupSeat.Begin(OpenSoupMeeting);
        }
        else if(target.ActionId.StartsWith("scene:")){var id=target.ActionId[6..];if(id=="soup_shop"&&s.Snapshot.Stage<SliceStage.CandyHeyDelivered)ShowNotice("去汤店之前","先把喜糖送到Hey哥手里，别让他等着。");else if(s.Navigation.Profiles.TryGetValue(id,out var nav))_=EnterWorld(id,nav.Anchors["entry"]);else ShowNonBlockingNotice("切场失败","目标场景导航不可用，当前进度保留。");}
        else if(target.ActionId=="observe")ShowObservation(target);
        else if(target.ActionId=="hotel.exit")_=LeaveHotelPreview();
        else ShowNotice(target.Caption,target.Description);
    }
    public void ShowObservation(Interactable target)
    {
        if(target is ObservationHotspot hotspot&&!Observations.CanObserve(hotspot))return;
        if(IsNeighborhoodEvening){HandleEveningInteraction(target);return;}
        var s=GetNode<GameSession>("/root/GameSession");
        if(World.SceneId=="community_gate"&&(target.Id=="old_sign"||target is BenchView)&&!s.Snapshot.CompletedActions.Contains("observation.community.first"))
        {
            var id=s.Snapshot.InvitationState.Resolution==InvitationResolution.Answered?"observation.community.answered":s.Snapshot.InvitationState.VoiceReceived?"observation.community.unanswered":"observation.community.quiet";
            if(s.Catalog!.Dialogues.TryGetValue(id,out var node)&&node is not null)
                Dialogue.ShowText("葛行舟",target.Description+"\n"+string.Join("\n",node.Lines),()=>{s.UpdatePosition(SafeSavePosition);if(target.Id=="old_sign")s.MarkCommunitySignObserved();else s.MarkFirstCommunityObservation();},DialogueLineKind.Thought);
            else ShowNotice(target.Caption,target.Description);
        }
        else if(target is ObservationHotspot observed)Observations.TryObserve(observed);
        else ShowNotice(target.Caption,target.Description);
    }
    public Vector2 WorldToUi(Vector2 point)
    {
        var canvas=viewport.GetCanvasTransform()*point;
        var global=display.GetGlobalTransformWithCanvas()*(canvas*display.Size/(Vector2)viewport.Size);
        return GetGlobalTransformWithCanvas().AffineInverse()*global;
    }
    public Vector2 UiToWorld(Vector2 global)
    {
        var local=display.GetGlobalTransformWithCanvas().AffineInverse()*global;
        return viewport.GetCanvasTransform().AffineInverse()*(local*(Vector2)viewport.Size/display.Size);
    }
    private void OfferHey()
    {
        var options = new List<(string, Action)>
        {
            ("收起手机，站一会儿", () => ShowDialogue("hey.stay")),
            ("看一眼手机", () => ShowDialogue("hey.phone")),
            ("转身去汤店", () => ShowDialogue("hey.leave"))
        };
        if (GetNode<GameSession>("/root/GameSession").Snapshot.Stage == SliceStage.CandyHeyDelivered)
            options.Add(("试两招", () => ShowDialogue("hey.spar.invite", BeginStorySpar)));
        Choices.Open("糖已经收好。接下来你怎么做？", options);
    }

    private void BeginStorySpar()
    {
        var session = GetNode<GameSession>("/root/GameSession");
        if (session.Snapshot.Stage != SliceStage.CandyHeyDelivered) return;
        var fit = Math.Min(Size.X / 1280, Size.Y / 720);
        var origin = (WorldToUi(World.Player.Position) - (Size - new Vector2(1280, 720) * fit) / 2) / fit;
        BeginPractice("StorySpar", (spar, finished) => spar.ConfigureStorySpar(origin, finished));
    }

    private void BeginStreetDuel(string opponentId)
    {
        var session = GetNode<GameSession>("/root/GameSession");
        if (session.Snapshot.Stage != SliceStage.SliceComplete || World.SceneId != "convenience_street") return;
        if (!TryStreetDuelBounds(opponentId, out var bounds)) return;
        streetDuelOpponent = opponentId;
        BeginPractice("StreetDuel", (spar, finished) => spar.ConfigureStreetDuel(bounds, ProjectStreetDuel, StoryOpponents.WaveId(opponentId), finished));
    }

    private static string StreetDuelIntroId(string opponentId) => opponentId == StoryOpponents.Quick ? "street.duel.intro" : $"street.duel.{opponentId}.intro";

    private void BeginStreetPair()
    {
        var session = GetNode<GameSession>("/root/GameSession");
        if (session.Snapshot.Stage != SliceStage.SliceComplete || World.SceneId != "convenience_street" ||
            !TryStreetDuelBounds(StoryOpponents.Quick, out var bounds)) return;
        BeginPractice("StreetPair", (spar, finished) => spar.ConfigureStreetPair(bounds, ProjectStreetDuel, finished));
    }

    private bool TryStreetDuelBounds(string opponentId, out CombatBounds bounds)
    {
        var area = StreetDuelAreas[opponentId];
        bounds = new(area.Position.X, area.Position.Y, area.End.X, area.End.Y);
        var corners = new Position2[] { new(area.Position.X, area.Position.Y), new(area.End.X, area.Position.Y),
            new(area.End.X, area.End.Y), new(area.Position.X, area.End.Y) };
        var nav = World.Navigation;
        var blocked = nav.Obstacles.Any(poly => poly.Any(point => area.HasPoint(new Vector2(point.X, point.Y)))) ||
            corners.SelectMany((corner, index) => corners.Skip(index + 1).Select(other => (corner, other)))
                .Any(pair => !NavigationGeometry.CanTraverse(nav, pair.corner, pair.other));
        if (blocked)
        {
            ShowNonBlockingNotice("街边对练", "这块地现在站不开，过会儿再来吧。");
            return false;
        }
        return true;
    }

    private (Vector2 Origin, Vector2 Scale) ProjectStreetDuel()
    {
        var origin = WorldToUi(Vector2.Zero);
        return (origin, (WorldToUi(new Vector2(100, 100)) - origin) / 100);
    }

    private void BeginPractice(string name, Action<CombatDemo, Action> configure, Func<bool>? onReady = null)
    {
        var session = GetNode<GameSession>("/root/GameSession");
        if (storySpar != null || session.Flow != FlowState.Field) return;
        var scene = session.GetScene("res://scenes/combat/CombatDemo.tscn");
        if (scene == null)
        {
            ShowNonBlockingNotice("对练", "对练暂时进不去，可以接着在街上走走。");
            return;
        }
        var spar = scene.Instantiate<CombatDemo>();
        spar.Name = name;
        configure(spar, () => EndStorySpar(spar));
        storySpar = spar;
        session.Flow = FlowState.Transition;
        World.Player.SetInputLocked(true);
        World.Player.Hide();
        GetNode<Control>("HUD").Hide();
        Audio.SetPaused(true);
        AddChild(spar);
        if (spar.HasMeta("binding_error") || onReady?.Invoke() == false) EndStorySpar(spar, showDialogue: false);
    }

    private void EndStorySpar(CombatDemo spar, bool showDialogue = true)
    {
        if (storySpar != spar) return;
        storySpar = null;
        var session = GetNode<GameSession>("/root/GameSession");
        if (showDialogue && spar.BoutDraft is { } draft && spar.Match is { } match)
        {
            var (mode, opponentId, waveId) = spar.Name.ToString() switch
            {
                "StorySpar" => ("story_spar", StoryOpponents.Quick, "a1"),
                "StreetDuel" => ("street_duel", streetDuelOpponent, StoryOpponents.WaveId(streetDuelOpponent)),
                "StreetPair" => ("street_pair", StoryOpponents.Roamer, "b2"),
                "EveningDuel" => ("evening_duel", StoryOpponents.OpponentId(spar.CurrentEveningFight!.Opponent), spar.CurrentEveningFight!.WaveId),
                _ => ("", "", "")
            };
            if (mode.Length > 0)
            {
                var unlockedBefore = StoryUnlockPolicy.Unlocked(session.Snapshot);
                (bool Credited, string Message) growth = draft.Result == CombatResult.Won ? session.CreditGrowth(waveId) : (false, "");
                var recorded = session.RecordBout(draft with { Mode = mode, OpponentId = opponentId, WaveId = waveId,
                    WeaponId = match.Player.Stats.Weapon.Id, GrowthCredited = growth.Credited });
                session.RecordCombatTelemetry(match, spar.Progress, mode);
                if (!recorded.Success) ShowNonBlockingNotice("战绩", "这一场没能记进存档：" + recorded.Message);
                else if (growth.Message.Length > 0 && growth.Message != GameSession.GrowthAlreadyCredited) ShowNonBlockingNotice("成长", growth.Message);
                var arrived = StoryUnlockPolicy.Unlocked(session.Snapshot).Where(id => !unlockedBefore.Contains(id)).ToArray();
                if (arrived.Length > 0) ShowNonBlockingNotice("街口", string.Join("、", arrived.Select(StoryOpponents.Name)) + "来了。");
            }
        }
        spar.SetProcessInput(false);
        spar.Hide();
        spar.QueueFree();
        World.Player.Show();
        World.Player.SetInputLocked(true);
        World.Player.SetInputLocked(false);
        GetNode<Control>("HUD").Show();
        Audio.SetPaused(false);
        session.Flow = FlowState.Field;
        if (showDialogue && spar.Name == "StreetPair") Dialogue.ShowText("双人短练", spar.StreetPairReport(), bodyLines: 3);
        else if (showDialogue && spar.Name == "EveningDuel") FinishEveningFight(spar);
        else if (showDialogue) ShowDialogue(spar.Name == "StreetDuel" ? spar.StreetDuelFeedback(streetDuelOpponent) : "hey.spar.end");
        else ShowNonBlockingNotice("对练", "对练暂时进不去，可以接着在街上走走。");
    }
    private void OpenSoupMeeting()
    {
        var s=GetNode<GameSession>("/root/GameSession");
        if(s.Snapshot.Stage==SliceStage.CandyHeyDelivered)s.TryDispatch(new("soup.meet","sit","soup-seat-1"));
        if(s.Snapshot.Stage==SliceStage.SoupMeet){if(s.Snapshot.ChoiceCodes.ContainsKey("soup-response-1"))ShowMemoryEntry();else ShowDialogue("soup.start",OfferSoup);}
        else if(s.Snapshot.Stage==SliceStage.MemoryActive)ShowMemoryEntry();
        else if(s.Snapshot.Stage==SliceStage.MemoryReturned)ShowSoupReturn("soup.return");
        else if(s.Snapshot.Stage==SliceStage.SliceComplete)ShowMemoryEntry(true);
    }
    private void OfferSoup()
    {
        var options=new List<(string,Action)>();
        foreach(var (code,caption) in new[]{("eat","先吃一口汤"),("set_chopsticks","替他摆好筷子"),("check_phone","看一眼旧手机")})
            options.Add((caption,()=>{var s=GetNode<GameSession>("/root/GameSession");if(s.TryDispatch(new("soup.response",code,"soup-response-1")).Applied&&!SoupSeat.PlayAction(code,()=>ShowDialogue("soup."+code,ShowMemoryEntry)))ShowDialogue("soup."+code,ShowMemoryEntry);}));
        Choices.Open("张大炮：最近怎么样？你可以用行动回答。",options);
    }
    private void ShowMemoryEntry()=>ShowMemoryEntry(false);
    private void ShowMemoryEntry(bool replay)=>Choices.Open("汤气里的清晨 · 那年网吧包夜回来",new (string,Action)[]{(replay?"主动重看（不改写历史）":"想起那碗汤",async()=>await BeginMemory(replay)),("暂时离开",()=>{})});
    private async Task BeginMemory(bool replay)
    {
        var s=GetNode<GameSession>("/root/GameSession");var context=s.Snapshot.ReturnContext??new SceneReturnContext("soup_shop",new(World.Player.Position.X,World.Player.Position.Y),"soup.return",true);
        var result=await SceneFlow.TryEnter("memory_soup_table",new(320,280));if(result.Success)s.BeginMemory(context,replay);else ShowNotice("切场失败","回忆暂时无法打开，当前进度没有推进。");
    }
    public bool EnterMemoryView()
    {
        var packed=GetNode<GameSession>("/root/GameSession").GetScene("res://scenes/world/MemorySoupTable.tscn");if(packed==null)return false;
        var next=packed.Instantiate<SoupMemoryController>();
        try{next.ValidateBindings();}catch(InvalidOperationException){next.Free();return false;}
        next.Main=this;next.ProcessMode=ProcessModeEnum.Disabled;next.Visible=false;AddChild(next);
        if(next.HasMeta("binding_error")){next.Free();return false;}
        Rest.Cancel();SoupSeat.Cancel();Audio.StopTransient();Memory?.Free();Memory=next;
        next.ProcessMode=ProcessModeEnum.Inherit;next.Visible=true;World.Visible=false;Audio.SetScene("memory_soup_table");return true;
    }
    public async Task ReturnMemory(bool complete)
    {
        var s=GetNode<GameSession>("/root/GameSession");if(s.Snapshot.ReturnContext is not {} context)return;
        var result=await SceneFlow.TryReturn(context);if(!result.Success){ShowNotice("切场失败","返回暂时失败，回忆进度保留。请重试。");return;}
        if(Memory!=null){Memory.Free();Memory=null;}World.Visible=true;
        s.RecordMemoryReturned();
        s.SaveCheckpoint();
        if(complete&&s.Snapshot.MemoryState is {} m)
        {
            s.TryDispatch(new("memory.return","return",m.InstanceId));
            SoupSeat.Begin(()=>{if(!m.Replay)ShowSoupReturn(context.DialogueNodeId);else ShowNotice("回忆结束","过去没有被改写。你仍坐在现实的汤店里。");});
        }
    }
    private void ShowSoupReturn(string fallbackId)
    {
        var memory=GetNode<GameSession>("/root/GameSession").Snapshot.MemoryState;
        var id=fallbackId=="soup.return"&&memory is {Completed:true,Replay:false}?memory.FoodChoice switch
        {
            FoodChoice.Take=>"soup.return.take",FoodChoice.Wait=>"soup.return.wait",FoodChoice.Share=>"soup.return.share",_=>fallbackId
        }:fallbackId;
        ShowDialogue(id,FinishSlice);
    }
    private void FinishSlice()
    {
        var s=GetNode<GameSession>("/root/GameSession");
        if(s.TryDispatch(new("soup.payment","zhang_pays","soup-payment-1")).Applied)
        {
            PaymentFeedbackCount++;
            World.ShowPayment();Audio.PlayCue(AudioCue.Coin);
            var feedback=GetNode<Label>("HUD/PaymentCaption");feedback.Visible=true;
            var tween=CreateTween();tween.TweenInterval(s.Options.FadeDuration+.8);tween.TweenCallback(Callable.From(()=>feedback.Visible=false));
        }
        ShowDialogue("soup.tomorrow",()=>{if(s.TryDispatch(new("slice.complete","completed","slice-1")).Applied)SliceEnd.ShowCompleted();});
    }
    public WorldView? PrepareWorld(string sceneId,Position2 position)
    {
        WorldLoadError="";
        WorldView? next=null;
        try
        {
            var s=GetNode<GameSession>("/root/GameSession");var path=ScenePath(sceneId);
            if(path==null||s.Navigation==null||!s.Navigation.Profiles.TryGetValue(sceneId,out var nav)||!NavigationGeometry.CanStand(nav,position)){WorldLoadError="场景或导航站位无效，当前进度保留。";return null;}
            var packed=GetNode<GameSession>("/root/GameSession").GetScene("res://scenes/world/"+path+".tscn");if(packed==null){WorldLoadError="场景资源缺失，当前进度保留。";return null;}
            next=packed.Instantiate<WorldView>();
            if(!NavigationSceneReader.Matches(NavigationSceneReader.Read(next),nav)){WorldLoadError="导航数据与编辑场景不一致，请检查并重新导出；当前进度保留。";next.Free();return null;}
            next.ProcessMode=ProcessModeEnum.Disabled;next.Visible=false;return next;
        }
        catch(InvalidOperationException ex){WorldLoadError=ex.Message;next?.Free();return null;}
    }
    public bool CommitWorld(WorldView next,Position2 position)
    {
        viewport.AddChild(next);
        if(next.HasMeta("binding_error")){next.Free();return false;}
        Rest?.Cancel();SoupSeat?.Cancel();Audio.StopTransient();
        World.Free();World=next;next.Name=ScenePath(next.SceneId)!;
        World.Player.Position=new(position.X,position.Y);World.Player.SetInputLocked(false);
        next.ProcessMode=ProcessModeEnum.Inherit;next.Visible=Memory==null;display.Configure(World);
        if(!IsNeighborhoodEvening)GetNode<GameSession>("/root/GameSession").UpdateScene(next.SceneId,position);
        Audio.SetScene(next.SceneId);return true;
    }
    public bool ChangeWorld(string sceneId,Position2 position)=>PrepareWorld(sceneId,position) is {} next&&CommitWorld(next,position);
    private async Task EnterWorld(string id,Position2 position)
    {
        var result=await SceneFlow.TryEnter(id,position);
        if(!result.Success)ShowNonBlockingNotice("切场失败",WorldLoadError.Length>0?WorldLoadError:"场景暂不能加载，当前进度保留，请重试。");
    }
    public async Task<bool> EnterHotelPreview()
    {
        var s=GetNode<GameSession>("/root/GameSession");
        if(s.Flow!=FlowState.Field||s.InHotelPreview)return false;
        if(s.Navigation==null||!s.Navigation.Profiles.TryGetValue(GameSession.HotelPreviewScene,out var hotelNav))
        {ShowNonBlockingNotice("切场失败","酒店场景导航不可用，当前进度保留。");return false;}
        var returnScene=s.Snapshot.SceneId;
        if(s.Navigation==null||!s.Navigation.Profiles.TryGetValue(returnScene,out var returnNav))
        {ShowNonBlockingNotice("切场失败","来时的场景导航不可用，当前进度保留。");return false;}
        var returnPosition=new Position2(World.Player.Position.X,World.Player.Position.Y);
        if(!NavigationGeometry.CanStand(returnNav,returnPosition))returnPosition=returnNav.Anchors["safe"];
        s.BeginHotelPreview(returnScene,returnPosition);
        var result=await SceneFlow.TryEnter(GameSession.HotelPreviewScene,hotelNav.Anchors["entry"]);
        if(!result.Success)
        {
            s.EndHotelPreview();
            ShowNonBlockingNotice("切场失败",WorldLoadError.Length>0?WorldLoadError:"场景暂不能加载，当前进度保留，请重试。");
            return false;
        }
        return true;
    }
    private async Task LeaveHotelPreview()
    {
        var s=GetNode<GameSession>("/root/GameSession");
        if(s.HotelReturnScene is not {} scene)return;
        var result=await SceneFlow.TryEnter(scene,s.HotelReturnPosition);
        if(!result.Success){ShowNonBlockingNotice("切场失败",WorldLoadError.Length>0?WorldLoadError:"场景暂不能加载，当前进度保留，请重试。");return;}
        s.EndHotelPreview();
    }
    private static string? ScenePath(string id)=>id switch{"convenience_street"=>"ConvenienceStreet","community_gate"=>"CommunityGate","soup_shop"=>"SoupShop","hotel_soundcheck"=>"HotelSoundcheck",_=>null};
    private void LoadManual()
    {
        var s=GetNode<GameSession>("/root/GameSession");
        var loaded=s.ManualSaves.Load();
        if(loaded.Status==LoadStatus.Loaded)
        {
            var snapshot=loaded.Snapshot!;var scene=snapshot.SceneId=="memory_soup_table"?"soup_shop":snapshot.SceneId;
            var position=snapshot.SceneId=="memory_soup_table"?snapshot.ReturnContext!.Position:snapshot.PlayerPosition;
            var candidate=PrepareWorld(scene,position);if(candidate==null){ShowNonBlockingNotice("手动存档",WorldLoadError);return;}
            viewport.AddChild(candidate);var invalid=candidate.HasMeta("binding_error");candidate.Free();
            if(invalid){GetNode<Label>("StartupError").Visible=false;ShowNonBlockingNotice("手动存档","场景资源暂不能加载；原进度保留。");return;}
            if(snapshot.SceneId=="memory_soup_table")
            {
                SoupMemoryController? memoryCandidate=null;
                try
                {
                    var packed=s.GetScene("res://scenes/world/MemorySoupTable.tscn")??throw new InvalidOperationException("回忆场景资源缺失。");
                    memoryCandidate=packed.Instantiate<SoupMemoryController>();memoryCandidate.ValidateBindings();
                }
                catch(InvalidOperationException ex){ShowNonBlockingNotice("手动存档",ex.Message+" 原进度保留。");return;}
                finally{memoryCandidate?.Free();}
            }
            if(Pause.IsOpen)Pause.Close();
            if(Phone.IsOpen)Phone.Close();Rest.Cancel();SoupSeat.Cancel();Audio.StopTransient();
            s.PendingRestore=snapshot;GetTree().ChangeSceneToPacked(s.GetScene("res://scenes/Main.tscn")!);
        }
        else ShowNonBlockingNotice("手动存档",loaded.Message);
    }
    public override void _Input(InputEvent ev)
    {
        if (storySpar != null) return;
        if(ev is not InputEventKey{Pressed:true,Echo:false} key)return;
        var code=key.PhysicalKeycode==Key.None?key.Keycode:key.PhysicalKeycode;var s=GetNode<GameSession>("/root/GameSession");
        if(s.Flow==FlowState.Transition){GetViewport().SetInputAsHandled();return;}
        if(IsNeighborhoodEvening){if(HandleEveningKey(code))GetViewport().SetInputAsHandled();return;}
        if(Journal.IsOpen){if(Journal.HandleKey(code))GetViewport().SetInputAsHandled();return;}
        if(Calendar.IsOpen){if(Calendar.HandleKey(code))GetViewport().SetInputAsHandled();return;}
        if(code==Key.C){Calendar.Open();GetViewport().SetInputAsHandled();return;}
        if(code==Key.J){Journal.Open();GetViewport().SetInputAsHandled();return;}
        if(Settings.IsOpen){if(code==Key.Escape)Settings.Close();else return;}
        else if(SliceEnd.IsOpen){if(code==Key.Escape)SliceEnd.Close();else if(SliceEnd.HandleReadingKey(code)){GetViewport().SetInputAsHandled();return;}else return;}
        else if(Pause.IsOpen)
        {
            if(code==Key.Escape)Pause.Close();
            else if(code==Key.F5)Pause.Save();
            else if(code==Key.F9)LoadManual();
            else return;
        }
        else if(code==Key.F5){s.UpdatePosition(SafeSavePosition);s.SaveManual();}
        else if(code==Key.F9)LoadManual();
        else if(Phone.IsOpen){if(code is Key.Tab or Key.Escape)Phone.Close();else return;}
        else if(code==Key.Tab&&!Choices.IsOpen){Memory?.CancelDrag();Phone.Open("messages");}
        else if(Choices.IsOpen){if(code is Key.Escape or Key.E)Choices.HandleKey(code);else return;}
        else if(Dialogue.IsOpen)Dialogue.HandleKey(code);
        else if(Memory!=null)Memory.HandleKey(code);
        else if(Rest.HandleKey(code)){}
        else if(SoupSeat.HandleKey(code)){}
        else if(code==Key.Escape)Pause.Open();
        else return;
        GetViewport().SetInputAsHandled();
    }
}
