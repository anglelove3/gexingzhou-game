using Godot;
using GeXingzhou.Domain;
using System.Text.Json;
public sealed record RestoreResult(bool Success,string? ErrorCode=null);
public partial class GameSession : Node
{
    // Scene resources belong to the autoload lifetime, not a temporary GD.Load wrapper.
    // Re-entering a scene must not race a previous wrapper's managed finalizer.
    private readonly Dictionary<string,PackedScene> sceneResources=new();
    public PackedScene? GetScene(string path)=>sceneResources.GetValueOrDefault(path);
    public WorldSnapshot Snapshot {get;private set;} = new();
    public ContentCatalog? Catalog {get;private set;}
    public NavigationCatalog Navigation {get;private set;}=null!;
    public NavigationCatalog FrozenV3Navigation {get;private set;}=null!;
    public NavigationCatalog FrozenV2Navigation {get;private set;}=null!;
    public string V5Directory {get;private set;}="";
    public string V4Directory {get;private set;}="";
    public string V3Directory {get;private set;}="";
    public string V2Directory {get;private set;}="";
    public string LegacyDirectory {get;private set;}="";
    public bool HasActiveSession {get;private set;}
    private string growthImportNotice="";
    private GrowthImportResult? pendingGrowthImport;
    private string pendingGrowthPlaythrough="";
    private void ClearPendingGrowthImport(){pendingGrowthImport=null;pendingGrowthPlaythrough="";}
    public string TakeGrowthImportNotice(){var value=growthImportNotice;growthImportNotice="";return value;}
    public void EnterMainMenu(){HasActiveSession=false;growthImportNotice="";}
    public VersionedResumeOffer ProbeResume(bool manual,bool backup=false)
    {
        if(Navigation==null||FrozenV3Navigation==null||FrozenV2Navigation==null||CombatCatalog==null)
            return new(VersionedResumeSource.Blocked,new(LoadStatus.Corrupt,null,ContentError));
        var slot=manual?"manual":"auto";
        return SaveV6UpgradePolicy.Probe(manual?ManualSaves:Saves,
            new SaveRepository(V5Directory,slot,new SaveV5Codec(Navigation)),
            new SaveRepository(V4Directory,slot,new SaveV4Codec(Navigation)),
            new SaveRepository(V3Directory,slot,new SaveV3Codec(FrozenV3Navigation)),
            new SaveRepository(V2Directory,slot,new SaveV2Codec(FrozenV2Navigation)),
            new SaveRepository(LegacyDirectory,slot),backup);
    }
    public LoadResult TryUpgradeLegacy(bool manual,bool backup=false)=>TryUpgradePrevious(manual,backup);
    public LoadResult TryUpgradePrevious(bool manual,bool backup=false)
    {
        ClearPendingGrowthImport();
        growthImportNotice="";
        var offer=ProbeResume(manual,backup);
        if(offer.Source is not (VersionedResumeSource.Legacy or VersionedResumeSource.V2 or VersionedResumeSource.V3 or VersionedResumeSource.V4 or VersionedResumeSource.V5))
            return offer.Result.Status==LoadStatus.Loaded?
                new(LoadStatus.Corrupt,null,"该槽已有新版本进度，请使用继续或恢复入口。"):offer.Result;
        if(CombatCatalog==null||LegacyCombatCatalog==null||Navigation==null)
            return new(LoadStatus.Corrupt,null,"战斗配置不可用，原档已保留。");
        var import=CombatGrowthImporter.RunOnce(CombatSaveDirectory,SaveDirectory,LegacyCombatCatalog,CombatCatalog,writeMarker:false);
        var importedGrowth=import.Outcome==GrowthImportOutcome.Imported?import.Growth:null;
        var upgraded=SaveV6Adapter.Upgrade(offer.Result.Snapshot!,FrozenV2Navigation,FrozenV3Navigation,Navigation,CombatCatalog,importedGrowth);
        if(upgraded.Status!=LoadStatus.Loaded)return upgraded;
        var snapshot=upgraded.Snapshot! with {Settings=Options};
        if(RestoreCandidateValidator.Validate(this,snapshot) is {} invalid)
            return new(LoadStatus.Corrupt,null,invalid);
        var saved=(manual?ManualSaves:Saves).Save(snapshot);
        if(!saved.Success)return new(LoadStatus.IoError,null,saved.Message);
        if(import.Outcome==GrowthImportOutcome.Retry){pendingGrowthImport=import;pendingGrowthPlaythrough=snapshot.PlaythroughId;}
        else if(import.Outcome is GrowthImportOutcome.Imported or GrowthImportOutcome.None or GrowthImportOutcome.Invalid)
        {
            if(!CombatGrowthImporter.WriteMarker(SaveDirectory,import)){pendingGrowthImport=import;pendingGrowthPlaythrough=snapshot.PlaythroughId;}
        }
        SaveMessage=upgraded.Message;
        ApplyGrowthImportNotice(import);
        return new(LoadStatus.Loaded,snapshot,SaveMessage);
    }
    public string ContentError {get;private set;} = "";
    public string SaveMessage {get;private set;}="";
    public string SaveDirectory {get;private set;}="";
    public SaveRepository Saves {get;private set;}=null!;
    public SaveRepository ManualSaves {get;private set;}=null!;
    public WorldSnapshot? PendingRestore {get;set;}
    public GameSettings Options {get;private set;}=new();
    public SettingsRepository Preferences {get;private set;}=null!;
    public LocalEventRecorder Recorder {get;private set;}=null!;
    public string EventWarning {get;private set;}="";
    public LocalCombatTelemetry Telemetry {get;private set;}=null!;
    public string TelemetryWarning {get;private set;}="";
    public string FontWarning {get;private set;}="";
    public FlowState Flow {get;set;} = FlowState.Field;
    public CombatCatalog? CombatCatalog {get;private set;}
    public CombatCatalog? LegacyCombatCatalog {get;private set;}
    public string CombatSaveDirectory {get;private set;}="";
    public CalendarCatalog? Calendar {get;private set;}
    public CalendarState? CalendarState {get;private set;}
    public PhoneCatalog? PhoneApps {get;private set;}
    public CombatProgress? LoadCombatProgress()=>Snapshot.Growth;
    public CombatProgress CurrentCombatProgress()=>Snapshot.Growth??CombatProgress.New(CombatCatalog??throw new InvalidOperationException("战斗配置不可用。"));
    public SaveResult SaveCombatGrowth(CombatProgress next)
    {
        if(CombatCatalog==null)return new(false,"战斗配置不可用。");
        if(next==null)return new(false,"战斗成长记录异常。");
        var error=next.Validate(CombatCatalog);if(error!=null)return new(false,error);
        Snapshot=Snapshot with {Growth=next.Copy()};
        return SaveCheckpoint();
    }
    public SaveResult ResetPracticeGrowth()
    {
        if(CombatCatalog==null)return new(false,"战斗配置不可用。");
        var preserved=Saves.PreserveForNewGame();
        if(!preserved.Success)return preserved;
        if(pendingGrowthImport?.Outcome==GrowthImportOutcome.Retry)ClearPendingGrowthImport();
        return SaveCombatGrowth(CombatProgress.New(CombatCatalog));
    }
    private void ApplyGrowthImportNotice(GrowthImportResult import)
    {
        if(import.Outcome==GrowthImportOutcome.Imported)growthImportNotice=CombatGrowthImporter.ImportedNotice;
        else if(import.Outcome==GrowthImportOutcome.Invalid)growthImportNotice=CombatGrowthImporter.InvalidNotice;
        else if(import.Outcome==GrowthImportOutcome.Retry)growthImportNotice=import.Message;
    }
    private CombatProgress NewGrowthForFirstSnapshot()
    {
        var catalog=CombatCatalog!;
        ClearPendingGrowthImport();
        if(LegacyCombatCatalog==null)return CombatProgress.New(catalog);
        var import=CombatGrowthImporter.RunOnce(CombatSaveDirectory,SaveDirectory,LegacyCombatCatalog,catalog,writeMarker:false);
        ApplyGrowthImportNotice(import);
        pendingGrowthImport=import.Outcome==GrowthImportOutcome.Skipped?null:import;
        return import.Outcome==GrowthImportOutcome.Imported&&import.Growth!=null?import.Growth:CombatProgress.New(catalog);
    }
    private WorldSnapshot CreateNewSnapshot()
    {
        var snapshot=SaveV6Codec.CreateNew(Options,Navigation,NewGrowthForFirstSnapshot());
        if(pendingGrowthImport!=null)pendingGrowthPlaythrough=snapshot.PlaythroughId;
        return snapshot;
    }
    private void CommitPendingGrowthImport(SaveRepository repo)
    {
        if(pendingGrowthImport is not {} import)return;
        if(import.Outcome==GrowthImportOutcome.Retry)
        {
            if(LegacyCombatCatalog==null||CombatCatalog==null)return;
            var retried=CombatGrowthImporter.RunOnce(CombatSaveDirectory,SaveDirectory,LegacyCombatCatalog,CombatCatalog,writeMarker:false);
            if(retried.Outcome==GrowthImportOutcome.Retry){pendingGrowthImport=retried;return;}
            if(retried.Outcome==GrowthImportOutcome.Skipped){ClearPendingGrowthImport();return;}
            import=retried;
            if(import.Outcome==GrowthImportOutcome.Imported)
            {
                var incoming=import.Growth!.Copy();
                var current=Snapshot.Growth;
                if(current==null||incoming.Completed.Count>current.Completed.Count)
                {
                    Snapshot=Snapshot with {Growth=incoming};
                    if(!repo.Save(Snapshot).Success){pendingGrowthImport=import;return;}
                }
            }
            ApplyGrowthImportNotice(import);
            pendingGrowthImport=import;
            if(CombatGrowthImporter.WriteMarker(SaveDirectory,import))ClearPendingGrowthImport();
            return;
        }
        if(CombatGrowthImporter.WriteMarker(SaveDirectory,import))ClearPendingGrowthImport();
    }
    public string? EnsurePracticeSnapshot()
    {
        if(HasActiveSession)return null;
        if(Navigation==null||CombatCatalog==null)return ContentError.Length>0?ContentError:"战斗配置不可用。";
        var current=Saves.Load();
        if(current.Status==LoadStatus.Loaded)
        {
            if(!Restore(current.Snapshot!).Success)return "存档内容无效，原档保留。";
            return null;
        }
        if(current.Status!=LoadStatus.NotFound)return current.Message;
        var previous=ProbeResume(false);
        if(previous.Source is VersionedResumeSource.Legacy or VersionedResumeSource.V2 or VersionedResumeSource.V3 or VersionedResumeSource.V4 or VersionedResumeSource.V5)
            return "主菜单先复制升级旧进度，再进入独立练习。";
        if(previous.Source!=VersionedResumeSource.Missing)return previous.Result.Message;
        Snapshot=CreateNewSnapshot();
        activeSeconds.Clear();PendingRestore=null;Flow=FlowState.Field;ResetCalendar();EndHotelPreview();SaveMessage="";HasActiveSession=true;
        return null;
    }
    // Autoload outlives detached scene candidates and retains notifications they cannot receive.
    public bool ApplicationFocused {get;private set;}=true;
    private bool quitting;
    public void RequestQuit()
    {
        if(quitting||!IsInsideTree())return;
        quitting=true;
        var tree=GetTree();tree.Paused=true;
        foreach(var audio in tree.Root.FindChildren("*","",true,false).OfType<AudioDirector>())audio.BeginShutdown();
        FinishQuit(tree);
    }
    private async void FinishQuit(SceneTree tree)
    {
        // Stop() queues playback retirement on the audio thread. Tree teardown in the same
        // frame can leave looping WAV/playback references alive. Observe two mixer cycles;
        // process frames alone are insufficient on an uncapped/headless renderer.
        var started=Time.GetTicksMsec();var previous=AudioServer.GetTimeSinceLastMix();var mixes=0;
        while(mixes<2&&Time.GetTicksMsec()-started<500)
        {
            await ToSignal(tree,SceneTree.SignalName.ProcessFrame);
            var current=AudioServer.GetTimeSinceLastMix();
            if(current<previous)mixes++;
            previous=current;
        }
        tree.Quit();
    }
    public override void _ExitTree()=>GetTree().Root.CloseRequested-=RequestQuit;
    public override void _Notification(int what)
    {
        if(what==NotificationApplicationFocusOut)ApplicationFocused=false;
        else if(what==NotificationApplicationFocusIn)ApplicationFocused=true;
    }
    private readonly Dictionary<string,double> activeSeconds=new();
    public const string HotelPreviewScene="hotel_soundcheck";
    public const string HotelSaveBlockedMessage="酒店样板不写入存档，离店后可正常存档。";
    public string? HotelReturnScene {get;private set;}
    public Position2 HotelReturnPosition {get;private set;}
    public bool InHotelPreview=>HotelReturnScene!=null;
    public void BeginHotelPreview(string returnScene,Position2 returnPosition){if(InHotelPreview)return;HotelReturnScene=returnScene;HotelReturnPosition=returnPosition;}
    public void EndHotelPreview(){HotelReturnScene=null;HotelReturnPosition=default;}
    public void UpdatePosition(Position2 position) => Snapshot=Snapshot with {PlayerPosition=position};
    public void UpdateScene(string sceneId,Position2 position){if(sceneId==HotelPreviewScene)return;Snapshot=Snapshot with {SceneId=sceneId,PlayerPosition=position};}
    public void BeginMemory(SceneReturnContext context,bool replay)
    {
        var m=MemorySession.Begin(Snapshot,context,replay);Snapshot=Snapshot with {MemoryState=m,ReturnContext=context,MemoryOrdinal=int.Parse(m.InstanceId.Split('-')[1]),MemoryVisitOrdinal=Snapshot.MemoryVisitOrdinal+1};
        Record("soup.memory.enter","entered",m.InstanceId+":visit-"+Snapshot.MemoryVisitOrdinal);
        if(Snapshot.Stage==SliceStage.SoupMeet)TryDispatch(new("memory.soup.enter","enter",m.InstanceId));
    }
    public override void _Ready()
    {
        GetTree().AutoAcceptQuit=false;GetTree().Root.CloseRequested+=RequestQuit;
        foreach(var path in new[]{"res://scenes/Main.tscn","res://scenes/world/CommunityGate.tscn","res://scenes/world/ConvenienceStreet.tscn","res://scenes/world/SoupShop.tscn","res://scenes/world/MemorySoupTable.tscn","res://scenes/world/HotelSoundcheck.tscn","res://scenes/combat/CombatDemo.tscn"})
            if(GD.Load<PackedScene>(path) is {} scene)sceneResources[path]=scene;
        var result=ContentCatalog.LoadText(name => Godot.FileAccess.GetFileAsString("res://content/vs01/"+name));
        Catalog=result.Catalog; ContentError=string.Join("\n",result.Errors);
        var args=OS.GetCmdlineUserArgs();var supplied=args.FirstOrDefault(a=>a.StartsWith("--test-save-root="))?.Split('=',2)[1];
        var testing=args.Any(a=>a.StartsWith("--suite="));
        var location=testing?"res://test-output/integration/"+Guid.NewGuid():"user://saves/vs01-explore-v6";
        if(supplied!=null&&supplied.StartsWith("res://test-output/")&&!supplied.Contains(".."))location=supplied;
        SaveDirectory=ProjectSettings.GlobalizePath(testing?location+"/v6":location);
        V5Directory=ProjectSettings.GlobalizePath(testing?location+"/v5":"user://saves/vs01-explore-v5");
        V4Directory=ProjectSettings.GlobalizePath(testing?location+"/v4":"user://saves/vs01-explore-v4");
        V3Directory=ProjectSettings.GlobalizePath(testing?location+"/v3":"user://saves/vs01-explore-v3");
        V2Directory=ProjectSettings.GlobalizePath(testing?location+"/v2":"user://saves/vs01-explore-v2");
        LegacyDirectory=ProjectSettings.GlobalizePath(testing?location+"/v1":"user://saves/vs01");
        CombatSaveDirectory=ProjectSettings.GlobalizePath(testing?location+"/combat-v1":"user://saves/combat-v1");
        try{Navigation=NavigationSceneReader.LoadCatalog();FrozenV3Navigation=NavigationCatalog.Parse(Godot.FileAccess.GetFileAsString("res://content/vs01/compat/navigation-v3.json"));FrozenV2Navigation=NavigationCatalog.Parse(Godot.FileAccess.GetFileAsString("res://content/vs01/compat/navigation-v2.json"));}
        catch(Exception ex) when(ex is ArgumentException or InvalidOperationException or System.IO.IOException)
        {ContentError+="\n导航加载失败："+ex.Message;Catalog=null;}
        try
        {
            CombatCatalog=GeXingzhou.Domain.CombatCatalog.Parse(Godot.FileAccess.GetFileAsString("res://content/combat/combat.json"));
            LegacyCombatCatalog=GeXingzhou.Domain.CombatCatalog.ParseAny(Godot.FileAccess.GetFileAsString("res://content/combat/compat/combat-0.1.json"));
        }
        catch(ArgumentException ex){ContentError+="\n战斗配置加载失败："+ex.Message;CombatCatalog=null;LegacyCombatCatalog=null;}
        ISaveCodec codec=Navigation!=null&&CombatCatalog!=null?new SaveV6Codec(Navigation,CombatCatalog):new UnavailableSaveCodec();
        Saves=new(SaveDirectory,"auto",codec);ManualSaves=new(SaveDirectory,"manual",codec);
        InitializePreferences();
        Snapshot=Navigation!=null&&CombatCatalog!=null?SaveV6Codec.CreateNew(Options,Navigation,CombatProgress.New(CombatCatalog)):
            new(){SchemaVersion=6,ContentVersion="vs01-0.6",PlayerPosition=new(320,460),Settings=Options,Bouts=Array.Empty<StoryBout>()};
        Recorder=new(System.IO.Path.Combine(SaveDirectory,"behavior"),Options.RecordEventsEnabled);
        Telemetry=new(System.IO.Path.Combine(SaveDirectory,"telemetry"),Options.RecordEventsEnabled);
        try
        {
            Calendar=CalendarCatalog.Parse(Godot.FileAccess.GetFileAsString("res://content/calendar/calendar.json"));
            CalendarState=CalendarReducer.StartNew(Calendar);
        }
        catch(ArgumentException ex){ContentError+="\n日历配置加载失败："+ex.Message;Calendar=null;CalendarState=null;}
        try
        {
            PhoneApps=PhoneCatalog.Parse(Godot.FileAccess.GetFileAsString("res://content/phone/phone.json"));
        }
        catch(ArgumentException ex){ContentError+="\n手机应用配置加载失败："+ex.Message;PhoneApps=null;}
    }
    private void InitializePreferences()
    {
        var directory=System.IO.Path.Combine(SaveDirectory,"preferences");
        Preferences=new(directory);Options=Preferences.Load();EventWarning=Preferences.Message;
        if(Preferences.IsMissing)
        {
            foreach(var oldRoot in new[]{V5Directory,V4Directory,V3Directory,V2Directory,LegacyDirectory}){
                var old=new SettingsRepository(System.IO.Path.Combine(oldRoot,"preferences"));var oldOptions=old.Load();
                if(old.IsMissing)continue;
                if(old.HasValidFile){Options=oldOptions;var copied=Preferences.Save(Options);if(!copied.Success)EventWarning=copied.Message;}
                else EventWarning=old.Message;
                break;
            }
        }
        Snapshot=Snapshot with {Settings=Options};
    }
    private sealed class UnavailableSaveCodec:ISaveCodec
    {
        public string? Validate(WorldSnapshot snapshot)=>"导航数据不可用，未保存；原档保留。";
        public LoadResult Read(string json)=>new(LoadStatus.Corrupt,null,"导航数据不可用，原档保留。");
    }
    public void NewGame()
    {
        growthImportNotice="";
        Snapshot=CreateNewSnapshot();
        activeSeconds.Clear();PendingRestore=null;Flow=FlowState.Field;ResetCalendar();EndHotelPreview();SaveMessage="";HasActiveSession=true;
    }
    public RestoreResult Restore(WorldSnapshot snapshot)
    {
        var error=Saves.ValidateSnapshot(snapshot);if(error!=null)return new(false,error);
        growthImportNotice="";
        if(pendingGrowthImport!=null&&pendingGrowthPlaythrough!=snapshot.PlaythroughId)ClearPendingGrowthImport();
        Snapshot=ResumePolicy.Normalize(snapshot) with {Settings=Options};activeSeconds.Clear();foreach(var time in Snapshot.SceneActiveMilliseconds)activeSeconds[time.Key]=time.Value/1000.0;
        Flow=Snapshot.SceneId=="memory_soup_table"?FlowState.Memory:FlowState.Field;PendingRestore=null;ResetCalendar();EndHotelPreview();HasActiveSession=true;return new(true);
    }
    public CalendarPreview PreviewCalendarAction(string actionId)
    {
        if(Calendar==null||CalendarState==null)return new(false,"unavailable",0,0,"","");
        return CalendarReducer.Preview(CalendarState,Calendar,actionId);
    }
    public CalendarTransition CompleteCalendarAction(string actionId)
    {
        if(Calendar==null||CalendarState==null)return new(false,CalendarState??new CalendarState(),"unavailable");
        var result=CalendarReducer.Complete(CalendarState,Calendar,actionId);
        if(result.Applied)CalendarState=result.Next;
        return result;
    }
    public CalendarHotelPreview PreviewCalendarHotel()
    {
        if(Calendar==null||CalendarState==null)return new(false,"unavailable",0,Array.Empty<string>(),null);
        return CalendarReducer.PreviewEnterHotel(CalendarState,Calendar);
    }
    public CalendarTransition EnterCalendarHotel()
    {
        if(Calendar==null||CalendarState==null)return new(false,CalendarState??new CalendarState(),"unavailable");
        var result=CalendarReducer.EnterHotel(CalendarState,Calendar);
        if(result.Applied)CalendarState=result.Next;
        return result;
    }
    public CalendarTransition PreviewCalendarAdvance()
    {
        if(Calendar==null||CalendarState==null)return new(false,CalendarState??new CalendarState(),"unavailable");
        return CalendarReducer.AdvanceDay(CalendarState,Calendar);
    }
    public CalendarTransition AdvanceCalendarDay()
    {
        if(Calendar==null||CalendarState==null)return new(false,CalendarState??new CalendarState(),"unavailable");
        var result=CalendarReducer.AdvanceDay(CalendarState,Calendar);
        if(result.Applied)CalendarState=result.Next;
        return result;
    }
    public void ResetCalendar()=>CalendarState=Calendar!=null?CalendarReducer.StartNew(Calendar):null;
    public void SetOptions(GameSettings options,bool persist=true){Options=options.Normalize();Snapshot=Snapshot with {Settings=Options};Recorder.Enabled=Options.RecordEventsEnabled;Telemetry.Enabled=Options.RecordEventsEnabled;if(persist)EventWarning=Preferences.Save(Options).Message;}
    public Theme CreateUiTheme()
    {
        var template=GD.Load<Theme>("res://assets/theme.tres");var font=template.DefaultFont;
        FontWarning=font.HasChar('中')?"":"缺少中文字体，请安装支持中文的系统字体；未改成英文。";
        var theme=(Theme)template.Duplicate();theme.DefaultFontSize=Options.SubtitleSize;return theme;
    }
    public void RecordMemoryReturned(){if(Snapshot.MemoryState is {} m)Record("soup.memory.return","returned",m.InstanceId+":visit-"+Snapshot.MemoryVisitOrdinal);}
    private void Record(string id,string choice,string opportunity)
    {
        var r=Recorder.TryAppend(new(){PlaythroughId=Snapshot.PlaythroughId,SceneId=Snapshot.SceneId,EventId=id,OpportunityId=opportunity,ChoiceCode=choice.ToLowerInvariant(),CheckpointId=JsonNamingPolicy.SnakeCaseLower.ConvertName(Snapshot.Stage.ToString()),ActiveMilliseconds=Snapshot.SceneActiveMilliseconds.GetValueOrDefault(Snapshot.SceneId)});if(!r.Success)EventWarning=r.Message;
    }
    public RecordResult RecordCombatTelemetry(CombatMatch match, CombatProgress progress, string mode,
        string? challengeAttemptId = null, int? waveIndex = null)
    {
        var stats = match.Statistics.Copy();
        var record = new CombatTelemetryRecord
        {
            CombatVersion = match.Catalog.Version,
            BalanceVersion = match.Catalog.BalanceVersion,
            ConfigHash = match.Catalog.ConfigHash,
            PlaythroughId = Snapshot.PlaythroughId,
            Mode = mode,
            Difficulty = match.Difficulty.Id,
            WaveId = match.Wave.Id,
            OpponentIds = match.Wave.Enemies.ToArray(),
            Level = match.Catalog.Level(progress.Experience),
            Equipment = new CombatTelemetryEquipment
            {
                Weapon = progress.Equipment.GetValueOrDefault("weapon") ?? "",
                Coat = progress.Equipment.GetValueOrDefault("coat") ?? "",
                Shoes = progress.Equipment.GetValueOrDefault("shoes") ?? ""
            },
            Result = match.Result switch { CombatResult.Won => "won", CombatResult.Lost => "lost", _ => "abandoned" },
            PlayerHealthEnd = match.Player.Health,
            ActiveSeconds = stats.ActiveSeconds,
            TotalSeconds = stats.TotalSeconds,
            Statistics = stats,
            ChallengeAttemptId = challengeAttemptId,
            WaveIndex = waveIndex
        };
        var written = Telemetry.TryAppend(record);
        if (!written.Success) TelemetryWarning = written.Message;
        return written;
    }
    public SaveResult SaveCheckpoint(){if(InHotelPreview)return new(false,HotelSaveBlockedMessage);var r=Saves.Save(Snapshot);SaveMessage=r.Success?"":r.Message;if(r.Success)CommitPendingGrowthImport(Saves);return r;}
    public SaveResult SaveManual(){if(InHotelPreview){SaveMessage=HotelSaveBlockedMessage;return new(false,HotelSaveBlockedMessage);}var r=ManualSaves.Save(Snapshot);SaveMessage=r.Message;if(r.Success)CommitPendingGrowthImport(ManualSaves);return r;}
    public SaveResult RecordBout(StoryBout bout)
    {
        var bouts=Snapshot.Bouts??Array.Empty<StoryBout>();
        Snapshot=Snapshot with{Bouts=bouts.Append(bout with{Id="bout-"+(bouts.Count+1)}).ToArray()};
        return SaveCheckpoint();
    }
    public SaveResult SaveEvening(EveningRunState? state)
    {
        Snapshot=Snapshot with{Evening=state};
        return SaveCheckpoint();
    }
    public const string GrowthAlreadyCredited="这一关的成长已经记过了。";
    public (bool Credited,string Message) CreditGrowth(string waveId)
    {
        if(CombatCatalog==null)return (false,"战斗配置不可用，这次不计成长。");
        var catalog=CombatCatalog;var current=CurrentCombatProgress();
        if(!current.CanEnter(waveId,catalog))return (false,"独立练习还没打到这一关，这次只记故事战绩。");
        if(current.Completed.Contains(waveId))return (false,GrowthAlreadyCredited);
        var saved=SaveCombatGrowth(current.Reward(waveId,catalog));
        return saved.Success?(true,"成长已记入存档。"):(false,saved.Message);
    }
    public void MarkFirstCommunityObservation()
    {
        if(Snapshot.CompletedActions.Contains("observation.community.first"))return;
        Snapshot=Snapshot with {CompletedActions=new HashSet<string>(Snapshot.CompletedActions){"observation.community.first"}};
        SaveCheckpoint();
    }
    public void MarkCommunitySignObserved()
    {
        if(Snapshot.DiscoveredIds.Contains("community.sign")&&Snapshot.CompletedActions.Contains("observation.community.first"))return;
        Snapshot=Snapshot with {DiscoveredIds=new HashSet<string>(Snapshot.DiscoveredIds){"community.sign"},CompletedActions=new HashSet<string>(Snapshot.CompletedActions){"observation.community.first"}};
        SaveCheckpoint();
    }
    public bool MarkDiscovery(string id)
    {
        var next=DiscoveryPolicy.Mark(Snapshot,id);if(ReferenceEquals(next,Snapshot))return false;
        Snapshot=next;SaveCheckpoint();return true;
    }
    public bool MarkPhoneDiscovery(string entryId)
    {
        var entry=PhoneApps?.FindEntry(entryId);if(entry==null)return false;
        var next=DiscoveryPolicy.Mark(Snapshot,entry.Discovery);if(ReferenceEquals(next,Snapshot))return false;
        Snapshot=next;SaveCheckpoint();return true;
    }
    public void AdvanceClock(double delta)
    {
        if(!double.IsFinite(delta)||delta<0)return;
        if(InHotelPreview)return;
        if(Flow is FlowState.Field or FlowState.Memory){var scene=Snapshot.SceneId;activeSeconds[scene]=activeSeconds.GetValueOrDefault(scene)+delta;var times=new Dictionary<string,long>(Snapshot.SceneActiveMilliseconds){[scene]=(long)Math.Round(activeSeconds[scene]*1000)};Snapshot=Snapshot with {SceneActiveMilliseconds=times};}
        if(Catalog==null||Snapshot.Stage>=SliceStage.CandyHeyPending)return;
        var p=Catalog.Parameters;var inv=InvitationClock.Advance(Snapshot.InvitationState,delta,Flow==FlowState.Field,p["invitation.voice_delay"],p["invitation.call_delay"],p["invitation.car_fallback"]);
        Snapshot=Snapshot with {InvitationState=inv,Stage=Snapshot.Stage==SliceStage.FreeArrival&&inv.VoiceReceived?SliceStage.InvitationPending:Snapshot.Stage};
    }
    public TransitionResult TryDispatch(StoryAction action)
    {
        var r=QuestReducer.Apply(Snapshot,action);if(r.Applied)
        {
            Snapshot=r.Next;
            if(action.Id is "invitation.answer" or "invitation.meeting_complete")Record("invitation.resolve",Snapshot.InvitationState.Resolution==InvitationResolution.Answered?"answered":"arrived","invitation-1");
            else if(action.Id=="candy.hey.delivered")Record(action.Id,"delivered","hey-1");
            else if(action.Id=="memory.coin.push"&&Snapshot.MemoryState!.PushedTotal==5)Record("memory.coin.complete","completed",Snapshot.MemoryState.InstanceId);
            else if(action.Id=="memory.food.resolve")Record(action.Id,action.ChoiceCode,Snapshot.MemoryState!.InstanceId);
            else if(action.Id=="slice.complete")Record(action.Id,"completed","slice-1");
            if(action.Id is "invitation.meeting_complete" or "candy.hey.delivered" or "soup.meet" or "soup.response" or "memory.soup.enter" or "memory.coin.push" or "memory.food.resolve" or "memory.return" or "soup.payment" or "slice.complete")SaveCheckpoint();
        }return r;
    }
    public static string TaskText(WorldSnapshot s)=>JournalProjection.CurrentGoal(s);
}
