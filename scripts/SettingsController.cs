using Godot;
using GeXingzhou.Domain;
public partial class SettingsController : Control
{
    public bool IsOpen {get;private set;}
    private FlowState source;private Control? previousFocus;
    private SpinBox font=null!;private OptionButton speed=null!,difficulty=null!;
    private CheckButton assistance=null!,motion=null!,records=null!;
    private Label message=null!,combatMessage=null!;
    private HSlider[] volumes=Array.Empty<HSlider>();
    private const string Prefix="Panel/Scroll/Content/";
    public override void _Ready()
    {
        try
        {
            font=SceneBindings.Require<SpinBox>(this,Prefix+"FontSize");speed=SceneBindings.Require<OptionButton>(this,Prefix+"TextSpeed");difficulty=SceneBindings.Require<OptionButton>(this,Prefix+"Difficulty");
            assistance=SceneBindings.Require<CheckButton>(this,Prefix+"Assistance");motion=SceneBindings.Require<CheckButton>(this,Prefix+"ReducedMotion");
            records=SceneBindings.Require<CheckButton>(this,Prefix+"RecordEvents");message=SceneBindings.Require<Label>(this,Prefix+"Message");
            combatMessage=SceneBindings.Require<Label>(this,Prefix+"CombatMessage");
            var s=GetNode<GameSession>("/root/GameSession");
            volumes=new[]{"MasterVolume","MusicVolume","EffectsVolume","EnvironmentVolume"}.Select(id=>SceneBindings.Require<HSlider>(this,Prefix+id)).ToArray();
            for(int i=0;i<4;i++){var index=i;volumes[i].ValueChanged+=v=>{if(IsOpen)s.SetOptions(index switch{0=>s.Options with {MasterVolume=v},1=>s.Options with {MusicVolume=v},2=>s.Options with {EffectsVolume=v},_=>s.Options with {EnvironmentVolume=v}},false);};}
            font.ValueChanged+=v=>{if(IsOpen)s.SetOptions(s.Options with {SubtitleSize=(int)v},false);};
            speed.ItemSelected+=i=>{if(IsOpen)s.SetOptions(s.Options with {TextSpeed=speed.GetItemId((int)i)},false);};
            difficulty.ItemSelected+=i=>{if(IsOpen)s.SetOptions(s.Options with {CombatDifficulty=(int)i switch{0=>"story",1=>"standard",_=>"challenge"}},false);};
            assistance.Toggled+=v=>{if(IsOpen)s.SetOptions(s.Options with {Assistance=v},false);};
            motion.Toggled+=v=>{if(IsOpen)s.SetOptions(s.Options with {ReducedMotion=v},false);};
            records.Toggled+=v=>{if(IsOpen)s.SetOptions(s.Options with {RecordEventsEnabled=v},false);};
            SceneBindings.Require<Button>(this,Prefix+"ClearButton").Pressed+=()=>message.Text=s.Recorder.Clear().Message;
            SceneBindings.Require<Button>(this,Prefix+"ExportButton").Pressed+=()=>{
                var path=System.IO.Path.Combine(s.SaveDirectory,"exports","events-"+Guid.NewGuid()+".jsonl");
                var r=s.Recorder.Export(path);message.Text=r.Success?"已导出到："+path:r.Message;};
            SceneBindings.Require<Button>(this,Prefix+"CombatExportButton").Pressed+=()=>{
                var path=System.IO.Path.Combine(s.SaveDirectory,"exports","combat-telemetry-"+Guid.NewGuid()+".jsonl");
                var r=s.Telemetry.Export(path);combatMessage.Text=r.Success?"已导出到："+path:r.Message;};
            SceneBindings.Require<Button>(this,Prefix+"CombatClearButton").Pressed+=()=>combatMessage.Text=s.Telemetry.Clear().Message;
            SceneBindings.Require<Button>(this,Prefix+"CloseButton").Pressed+=Close;Visible=false;
            var focus=new List<Control>{font.GetLineEdit(),speed,difficulty,assistance,motion,records};
            focus.AddRange(volumes);focus.AddRange(new[]{"ClearButton","ExportButton","CombatExportButton","CombatClearButton","CloseButton"}.Select(n=>GetNode<Control>(Prefix+n)));
            SceneBindings.BindFocusLoop(focus);
        }
        catch(InvalidOperationException ex){SceneBindings.ReportFailure(this,ex.Message);}
    }
    public void Open()
    {
        if(IsOpen||HasMeta("binding_error"))return;var s=GetNode<GameSession>("/root/GameSession");
        source=s.Flow;previousFocus=GetViewport().GuiGetFocusOwner();s.Flow=FlowState.Phone;
        font.Value=s.Options.SubtitleSize;
        speed.Select(s.Options.TextSpeed==0?0:s.Options.TextSpeed<=15?1:s.Options.TextSpeed<=30?2:s.Options.TextSpeed<=45?3:4);
        difficulty.Select(s.Options.CombatDifficulty=="story"?0:s.Options.CombatDifficulty=="challenge"?2:1);
        assistance.SetPressedNoSignal(s.Options.Assistance);motion.SetPressedNoSignal(s.Options.ReducedMotion);records.SetPressedNoSignal(s.Options.RecordEventsEnabled);
        var gains=new[]{s.Options.MasterVolume,s.Options.MusicVolume,s.Options.EffectsVolume,s.Options.EnvironmentVolume};
        for(int i=0;i<4;i++)volumes[i].SetValueNoSignal(gains[i]);
        IsOpen=true;Visible=true;UpdateVolumeLabels();GetNode<ScrollContainer>("Panel/Scroll").ScrollVertical=0;font.GetLineEdit().GrabFocus();
    }
    public void Close()
    {
        if(!IsOpen)return;var s=GetNode<GameSession>("/root/GameSession");s.SetOptions(s.Options);s.Flow=source;IsOpen=false;Visible=false;
        if(GodotObject.IsInstanceValid(previousFocus)&&previousFocus!.IsVisibleInTree())previousFocus.GrabFocus();previousFocus=null;
    }
    public override void _Process(double delta)
    {
        if(IsOpen)UpdateVolumeLabels();
    }
    private void UpdateVolumeLabels()
    {
        var ids=new[]{"MasterVolume","MusicVolume","EffectsVolume","EnvironmentVolume"};
        var titles=new[]{"总音量","音乐","音效","环境"};
        for(int i=0;i<volumes.Length;i++)GetNode<Label>(Prefix+ids[i]+"Label").Text=titles[i]+"  "+Math.Round(volumes[i].Value*100)+"%";
    }
}
