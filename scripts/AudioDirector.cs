using Godot;
using GeXingzhou.Domain;

public enum AudioCue { Footstep, PhoneMessage, PhoneRing, Bowl, Chopsticks, Coin, Candy, CombatSwing, CombatHit, CombatBlock, CombatDown }
public partial class AudioDirector : Node
{
    [Export] public AudioStream? MusicStream {get;set;}
    [Export] public AudioStream? OutdoorStream {get;set;}
    [Export] public AudioStream? StreetStream {get;set;}
    [Export] public AudioStream? IndoorStream {get;set;}
    [Export] public AudioStream? FootstepStream {get;set;}
    [Export] public AudioStream? PhoneMessageStream {get;set;}
    [Export] public AudioStream? PhoneRingStream {get;set;}
    [Export] public AudioStream? BowlStream {get;set;}
    [Export] public AudioStream? ChopsticksStream {get;set;}
    [Export] public AudioStream? CoinStream {get;set;}
    [Export] public AudioStream? CandyStream {get;set;}
    [Export] public AudioStream? CombatSwingStream {get;set;}
    [Export] public AudioStream? CombatHitStream {get;set;}
    [Export] public AudioStream? CombatBlockStream {get;set;}
    [Export] public AudioStream? CombatDownStream {get;set;}
    private AudioStreamPlayer music=null!,ambience=null!;
    private AudioStreamPlayer[] slots=Array.Empty<AudioStreamPlayer>();
    private AudioCue?[] activeCues=Array.Empty<AudioCue?>();
    private float[] cueGains=Array.Empty<float>();
    private GameSettings options=new();private bool paused,ready;
    private const float FadeSeconds=.8f;
    private float musicTarget,ambienceTarget,musicRate,ambienceRate;
    private AudioStream? nextAmbience;
    private bool changingAmbience;
    private string nextAmbienceName="environment";
    private readonly HashSet<string> missing=new();
    public override void _Ready()
    {
        try
        {
            music=SceneBindings.Require<AudioStreamPlayer>(this,"Music");ambience=SceneBindings.Require<AudioStreamPlayer>(this,"Ambience");
            slots=Enumerable.Range(1,8).Select(i=>SceneBindings.Require<AudioStreamPlayer>(this,"Effects/Slot"+i)).ToArray();
            activeCues=new AudioCue?[slots.Length];
            cueGains=Enumerable.Repeat(1f,slots.Length).ToArray();
            music.VolumeLinear=0;ambience.VolumeLinear=0;
            ready=true;ApplySettings(GetNode<GameSession>("/root/GameSession").Options);
        }
        catch(InvalidOperationException ex){SceneBindings.ReportFailure(this,ex.Message);}
    }
    public override void _Process(double delta)
    {
        if(!ready)return;
        var current=GetNode<GameSession>("/root/GameSession").Options;if(current!=options)ApplySettings(current);
        music.VolumeLinear=Mathf.MoveToward(music.VolumeLinear,musicTarget,musicRate*(float)delta);
        ambience.VolumeLinear=Mathf.MoveToward(ambience.VolumeLinear,ambienceTarget,ambienceRate*(float)delta);
        if(changingAmbience&&ambience.VolumeLinear==0)
        {
            changingAmbience=false;Loop(ambience,nextAmbience,nextAmbienceName);
            var gain=(float)(options.MasterVolume*options.EnvironmentVolume*(paused?.35:1));
            SetBedGain(ambience,gain,ref ambienceTarget,ref ambienceRate,gain==0);
        }
    }
    public void ApplySettings(GameSettings settings)
    {
        options=settings.Normalize();if(!ready)return;
        var attenuation=paused?.35:1;
        var musicGain=(float)(options.MasterVolume*options.MusicVolume*attenuation);
        SetBedGain(music,musicGain,ref musicTarget,ref musicRate,musicGain==0);
        var environmentGain=(float)(options.MasterVolume*options.EnvironmentVolume*attenuation);
        SetBedGain(ambience,changingAmbience?0:environmentGain,ref ambienceTarget,ref ambienceRate,environmentGain==0);
        for(int i=0;i<slots.Length;i++){var slot=slots[i];slot.VolumeLinear=(float)(options.MasterVolume*options.EffectsVolume)*cueGains[i];slot.StreamPaused=slot.VolumeLinear==0;}
    }
    private static void SetBedGain(AudioStreamPlayer player,float target,ref float storedTarget,ref float rate,bool forceMute=false)
    {
        // Zero must silence the active render stream immediately; normal changes use a finite ramp.
        if(forceMute)
        {
            player.VolumeLinear=0;player.StreamPaused=true;storedTarget=0;rate=0;return;
        }
        if(target>0)player.StreamPaused=false;
        if(storedTarget!=target){storedTarget=target;rate=Math.Abs(player.VolumeLinear-target)/FadeSeconds;}
    }
    private void Missing(string name){if(missing.Add(name))GD.Print("AUDIO_RESOURCE_MISSING "+name+"; silent fallback");}
    private void Loop(AudioStreamPlayer player,AudioStream? stream,string name)
    {
        if(player.Stream==stream&&player.Playing)return;
        player.Stop();player.Stream=stream;
        if(stream==null){Missing(name);return;}
        if(stream is AudioStreamWav wav){wav.LoopBegin=0;wav.LoopEnd=(int)Math.Round(wav.GetLength()*wav.MixRate);wav.LoopMode=AudioStreamWav.LoopModeEnum.Forward;}
        player.Play();
    }
    public void SetScene(string sceneId)
    {
        if(!ready)return;
        StopTransient();
        Loop(music,MusicStream,"music");
        var environment=sceneId is "soup_shop" or "memory_soup_table" or "hotel_soundcheck"?IndoorStream:sceneId=="convenience_street"?StreetStream:OutdoorStream;
        if(ambience.Stream==null||!ambience.Playing){changingAmbience=false;Loop(ambience,environment,"environment:"+sceneId);}
        else if(ambience.Stream!=environment){nextAmbience=environment;nextAmbienceName="environment:"+sceneId;changingAmbience=true;}
        else changingAmbience=false;
        ApplySettings(options);
    }
    public bool PlayCue(AudioCue cue) => PlayImpactCue(cue,1,1);
    public bool PlayImpactCue(AudioCue cue,float pitch,float gain)
    {
        if(!ready||paused&&cue==AudioCue.Footstep||options.MasterVolume*options.EffectsVolume==0)return false;
        var stream=cue switch{AudioCue.Footstep=>FootstepStream,AudioCue.PhoneMessage=>PhoneMessageStream,AudioCue.PhoneRing=>PhoneRingStream,AudioCue.Bowl=>BowlStream,AudioCue.Chopsticks=>ChopsticksStream,AudioCue.Coin=>CoinStream,AudioCue.Candy=>CandyStream,AudioCue.CombatSwing=>CombatSwingStream,AudioCue.CombatHit=>CombatHitStream,AudioCue.CombatBlock=>CombatBlockStream,AudioCue.CombatDown=>CombatDownStream,_=>null};
        if(stream==null){Missing(cue.ToString());return false;}
        var index=Array.FindIndex(slots,p=>!p.Playing);if(index<0)return false;
        var slot=slots[index];activeCues[index]=cue;cueGains[index]=Math.Clamp(gain,0,1);
        slot.PitchScale=Math.Clamp(pitch,.5f,2);slot.VolumeLinear=(float)(options.MasterVolume*options.EffectsVolume)*cueGains[index];
        slot.Stream=stream;slot.Play();return true;
    }
    public void StopCue(AudioCue cue)
    {
        // Cues can share a WAV. Track the current owner of each reusable slot rather
        // than stopping every player with an equal stream (or a stale slot handle).
        for(int i=0;i<slots.Length;i++)if(activeCues[i]==cue){slots[i].Stop();slots[i].Stream=null;activeCues[i]=null;}
    }
    public void SetPaused(bool value){if(value==paused)return;paused=value;if(value)StopTransient();ApplySettings(options);}
    public void StopTransient(){foreach(var slot in slots){slot.Stop();slot.Stream=null;}Array.Clear(activeCues);}
    public void StopAll(){StopTransient();changingAmbience=false;nextAmbience=null;if(ready){music.Stop();ambience.Stop();music.Stream=null;ambience.Stream=null;}}
    public void BeginShutdown(){StopAll();ready=false;SetProcess(false);}
    public override void _ExitTree(){StopAll();ready=false;}
}
