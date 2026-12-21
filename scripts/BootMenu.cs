using Godot;
using GeXingzhou.Domain;
public partial class BootMenu : Control
{
    public AudioDirector Audio {get;private set;}=null!;
    private PackedScene gameplayScene=null!;
    public override void _Ready()
    {
        try
        {
            Audio=SceneBindings.Require<AudioDirector>(this,"Audio");
            gameplayScene=GetNode<GameSession>("/root/GameSession").GetScene("res://scenes/Main.tscn")??throw new InvalidOperationException("主场景资源缺失。");
            var start=SceneBindings.Require<Button>(this,"MenuScroll/Menu/StartButton");
            var settings=SceneBindings.Require<Button>(this,"MenuScroll/Menu/SettingsButton");
            var quit=SceneBindings.Require<Button>(this,"MenuScroll/Menu/QuitButton");
            var message=SceneBindings.Require<Label>(this,"MenuScroll/Menu/Message");
            var preferences=SceneBindings.Require<SettingsController>(this,"Settings");
            var choices=SceneBindings.Require<ChoiceController>(this,"Choices");
            var s=GetNode<GameSession>("/root/GameSession");s.EnterMainMenu();Theme=s.CreateUiTheme();Audio.SetScene("boot");
            void Continue(WorldSnapshot snapshot){s.PendingRestore=snapshot;GetTree().ChangeSceneToPacked(gameplayScene);}
            string VersionLabel(VersionedResumeSource source)=>source switch{VersionedResumeSource.V5=>"v5",VersionedResumeSource.V4=>"v4",VersionedResumeSource.V3=>"v3",VersionedResumeSource.V2=>"v2",_=>"v1"};
            void Upgrade(bool manual,bool backup)
            {
                var source=s.ProbeResume(manual,backup).Source;var version=VersionLabel(source);
                choices.Open("将"+version+"进度复制到探索与战斗成长v6？旧文件只读保留，独立练习成长会并入副本。",new (string,Action)[]{
                    ("复制并继续",()=>{var loaded=s.TryUpgradePrevious(manual,backup);message.Text=loaded.Message;if(loaded.Status==LoadStatus.Loaded)Continue(loaded.Snapshot!);}),
                    ("返回",()=>{})});
            }
            void BindSlot(bool manual)
            {
                var resume=SceneBindings.Require<Button>(this,"MenuScroll/Menu/"+(manual?"ManualResumeButton":"AutoResumeButton"));
                var upgrade=SceneBindings.Require<Button>(this,"MenuScroll/Menu/"+(manual?"LegacyManualUpgradeButton":"LegacyAutoUpgradeButton"));
                var recovery=SceneBindings.Require<Button>(this,"MenuScroll/Menu/"+(manual?"ManualRecoveryButton":"RecoveryButton"));
                var offer=s.ProbeResume(manual);var backup=s.ProbeResume(manual,true);var slot=manual?"手动":"自动";
                resume.Disabled=offer.Source!=VersionedResumeSource.Current;resume.Visible=offer.Source is not (VersionedResumeSource.Legacy or VersionedResumeSource.V2 or VersionedResumeSource.V3 or VersionedResumeSource.V4 or VersionedResumeSource.V5);
                resume.Text=resume.Disabled?"继续（暂无有效"+slot+"档）":"继续"+slot+"存档";
                resume.Pressed+=()=>{var fresh=s.ProbeResume(manual);if(fresh.Source==VersionedResumeSource.Current)Continue(fresh.Result.Snapshot!);else message.Text=fresh.Result.Message;};
                upgrade.Visible=offer.Source is VersionedResumeSource.Legacy or VersionedResumeSource.V2 or VersionedResumeSource.V3 or VersionedResumeSource.V4 or VersionedResumeSource.V5;upgrade.Text="复制"+VersionLabel(offer.Source)+slot+"进度并继续";upgrade.Pressed+=()=>Upgrade(manual,false);
                recovery.Visible=(offer.Source is VersionedResumeSource.Blocked or VersionedResumeSource.Missing)&&backup.Result.Status==LoadStatus.Loaded;
                recovery.Disabled=backup.Result.Status!=LoadStatus.Loaded;
                recovery.Text=backup.Source is VersionedResumeSource.Legacy or VersionedResumeSource.V2 or VersionedResumeSource.V3 or VersionedResumeSource.V4 or VersionedResumeSource.V5?"复制旧"+slot+"档备份并继续":"保留原"+slot+"档副本，恢复备份";
                recovery.Pressed+=()=>{
                    var fresh=s.ProbeResume(manual,true);
                    if(fresh.Source is VersionedResumeSource.Legacy or VersionedResumeSource.V2 or VersionedResumeSource.V3 or VersionedResumeSource.V4 or VersionedResumeSource.V5){Upgrade(manual,true);return;}
                    if(fresh.Source!=VersionedResumeSource.Current){message.Text=fresh.Result.Message;return;}
                    var repository=manual?s.ManualSaves:s.Saves;var preserved=repository.PreserveForNewGame();
                    if(!preserved.Success){message.Text=preserved.Message;return;}
                    var snapshot=fresh.Result.Snapshot! with{Settings=s.Options};var saved=repository.Save(snapshot);
                    message.Text=saved.Message;if(saved.Success)Continue(snapshot);
                };
                if(offer.Source==VersionedResumeSource.Blocked)message.Text+=slot+"档："+offer.Result.Message+"\n";
            }
            BindSlot(false);BindSlot(true);
            void BeginNew()
            {
                var a=s.Saves.PreserveForNewGame();var m=s.ManualSaves.PreserveForNewGame();
                if(!a.Success||!m.Success){message.Text=a.Message+"\n"+m.Message;return;}
                s.NewGame();GetTree().ChangeSceneToPacked(gameplayScene);
            }
            start.Pressed+=()=>{
                var a=s.ProbeResume(false);var m=s.ProbeResume(true);
                if(a.Source is VersionedResumeSource.Current or VersionedResumeSource.Blocked||m.Source is VersionedResumeSource.Current or VersionedResumeSource.Blocked)
                    choices.Open("开始新游戏？当前版本两槽会先保留副本，旧版文件不会改动。",new (string,Action)[]{("保留副本并开始",BeginNew),("返回",()=>{})});else BeginNew();
            };
            settings.Pressed+=preferences.Open;quit.Pressed+=s.RequestQuit;
            SceneBindings.Require<Button>(this,"MenuScroll/Menu/CombatButton").Pressed+=()=>{
                var blocked=s.EnsurePracticeSnapshot();
                if(blocked!=null){message.Text=blocked;return;}
                GetTree().ChangeSceneToFile("res://scenes/combat/CombatDemo.tscn");
            };
            if(s.ContentError.Length>0||s.Catalog==null)
            {
                foreach(var b in GetNode("MenuScroll/Menu").GetChildren().OfType<Button>())if(b!=settings&&b!=quit)b.Disabled=true;
                message.Text="内容加载失败："+s.ContentError;
            }
            if(s.FontWarning.Length>0)message.Text+="\n"+s.FontWarning;
            if(s.EventWarning.Length>0)message.Text+="\n"+s.EventWarning;
            if(s.TelemetryWarning.Length>0)message.Text+="\n"+s.TelemetryWarning;
            if(start.Disabled)settings.GrabFocus();else start.GrabFocus();
        }
        catch(InvalidOperationException ex){SceneBindings.ReportFailure(this,ex.Message);}
    }
    public override void _Input(InputEvent ev)
    {
        if(ev is not InputEventKey{Pressed:true,Echo:false} key)return;
        // A scene change can leave one final input event queued for the old menu
        // after its child controls have been detached. Ignore that event instead
        // of dereferencing a child that is no longer valid.
        var settings=GetNodeOrNull<SettingsController>("Settings");var choices=GetNodeOrNull<ChoiceController>("Choices");
        if(settings is null||choices is null||!GodotObject.IsInstanceValid(settings)||!GodotObject.IsInstanceValid(choices))return;
        var code=key.PhysicalKeycode==Key.None?key.Keycode:key.PhysicalKeycode;
        if(settings.IsOpen&&code==Key.Escape)
        {
            GetViewport().SetInputAsHandled();
            settings.Close();
        }
        else if(choices.IsOpen&&code is Key.Escape or Key.E)
        {
            GetViewport().SetInputAsHandled();
            choices.HandleKey(code);
        }
    }
    public override void _Process(double delta)
    {
        var s=GetNode<GameSession>("/root/GameSession");if(Theme?.DefaultFontSize!=s.Options.SubtitleSize)Theme=s.CreateUiTheme();
    }
}
