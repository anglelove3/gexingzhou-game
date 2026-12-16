using Godot;
using GeXingzhou.Domain;
public partial class PhoneController : Control
{
    private enum PhonePage { Messages,Home,App,Entry }
    private static readonly Color Ink=new(0.11f,0.12f,0.13f,1);
    private static readonly Color Muted=new(0.36f,0.38f,0.39f,1);
    private FlowState source;
    private Label statusBar=null!,contact=null!,messages=null!,task=null!,empty=null!,callNotice=null!;
    private Label appsTitle=null!,appsHint=null!;
    private Control incoming=null!,outgoing=null!;
    private PanelContainer frame=null!;private ScrollContainer messageScroll=null!,appsScroll=null!;
    private VBoxContainer appsBody=null!;
    [Export(PropertyHint.Range,"360,520,1")] public float HandsetWidth {get;set;}=430;
    [Export(PropertyHint.Range,"600,900,1")] public float HandsetMaxHeight {get;set;}=760;
    private Button answer=null!,close=null!,appsButton=null!,backButton=null!;
    private Control? previousFocus;
    private PhonePage page=PhonePage.Messages;
    private string appId="",entryId="",messagesStatus="";
    public bool IsOpen {get;private set;}
    public string CurrentPage {get;private set;}="messages";
    public override void _Ready()
    {
        try
        {
            contact=SceneBindings.Require<Label>(this,"Frame/Content/Contact");
            frame=SceneBindings.Require<PanelContainer>(this,"Frame");
            statusBar=SceneBindings.Require<Label>(this,"Frame/Content/StatusBar");
            messageScroll=SceneBindings.Require<ScrollContainer>(this,"Frame/Content/MessageScroll");
            incoming=SceneBindings.Require<Control>(this,"Frame/Content/MessageScroll/Messages/Incoming");
            outgoing=SceneBindings.Require<Control>(this,"Frame/Content/MessageScroll/Messages/Outgoing");
            empty=SceneBindings.Require<Label>(this,"Frame/Content/MessageScroll/Messages/Empty");
            callNotice=SceneBindings.Require<Label>(this,"Frame/Content/MessageScroll/Messages/CallNotice");
            messages=SceneBindings.Require<Label>(this,"Frame/Content/MessageScroll/Messages/Incoming/Bubble/Text");
            task=SceneBindings.Require<Label>(this,"Frame/Content/Task");
            appsTitle=SceneBindings.Require<Label>(this,"Frame/Content/AppsTitle");
            appsHint=SceneBindings.Require<Label>(this,"Frame/Content/AppsHint");
            appsScroll=SceneBindings.Require<ScrollContainer>(this,"Frame/Content/AppsScroll");
            appsBody=SceneBindings.Require<VBoxContainer>(this,"Frame/Content/AppsScroll/AppsBody");
            answer=SceneBindings.Require<Button>(this,"Frame/Content/AnswerButton");
            appsButton=SceneBindings.Require<Button>(this,"Frame/Content/AppsButton");
            backButton=SceneBindings.Require<Button>(this,"Frame/Content/BackButton");
            close=SceneBindings.Require<Button>(this,"Frame/Content/CloseButton");
            messagesStatus=statusBar.Text;
            answer.Pressed+=Answer;close.Pressed+=Close;appsButton.Pressed+=ShowHome;backButton.Pressed+=GoBack;
            Resized+=LayoutHandset;LayoutHandset();Visible=false;
        }
        catch(InvalidOperationException ex){SceneBindings.ReportFailure(this,ex.Message);}
    }
    public void Open(string pageId)
    {
        if(IsOpen||HasMeta("binding_error"))return;
        var s=GetNode<GameSession>("/root/GameSession");source=s.Flow;
        if(source==FlowState.Transition)return;
        previousFocus=GetViewport().GuiGetFocusOwner();
        var main=FindMain();if(main?.Dialogue.IsOpen==true)main.Dialogue.Visible=false;
        main?.Rest.Suspend();
        IsOpen=true;Visible=true;s.Flow=FlowState.Phone;
        var apps=s.PhoneApps;
        if(pageId=="home")ShowHome();
        else if(apps!=null&&apps.FindApp(pageId) is {} app)ShowApp(app.Id);
        else ShowMessages();
    }
    private void ShowMessages()
    {
        var s=GetNode<GameSession>("/root/GameSession");var apps=s.PhoneApps;
        page=PhonePage.Messages;appId="";entryId="";CurrentPage="messages";ClearBody();
        statusBar.Text=messagesStatus;
        contact.Visible=true;messageScroll.Visible=true;task.Visible=true;
        appsTitle.Visible=false;appsHint.Visible=false;appsScroll.Visible=false;backButton.Visible=false;
        appsButton.Visible=apps!=null;
        var inv=s.Snapshot.InvitationState;
        contact.Text="张大炮";
        incoming.Visible=inv.VoiceReceived;empty.Visible=!inv.VoiceReceived;
        messages.Text="葛大爷，别装死，我要结婚了！等会儿来找你。";
        outgoing.Visible=inv.Resolution==InvitationResolution.Answered;
        callNotice.Visible=inv.PhoneRinging||inv.Resolution==InvitationResolution.Arrived;
        callNotice.Text=inv.PhoneRinging?"语音通话 · 正在呼叫你…":"未接听语音通话";
        task.Text="行程已记下，收起手机后按J查看";
        messageScroll.ScrollVertical=0;
        answer.Visible=inv.PhoneRinging;
        SceneBindings.BindFocusLoop(FocusRing());
        if(answer.Visible)answer.GrabFocus();else close.GrabFocus();
    }
    private void ShowHome()
    {
        var s=GetNode<GameSession>("/root/GameSession");var apps=s.PhoneApps;
        if(apps==null){ShowMessages();return;}
        page=PhonePage.Home;appId="";entryId="";CurrentPage="home";ClearBody();
        statusBar.Text="旧手机 · 应用";
        ShowAppsPage();
        appsTitle.Text="应用";appsHint.Text="旧手机里还留着这些。";backButton.Text="返回消息";
        var message=MakeButton("App_messages","消息");message.Pressed+=ShowMessages;appsBody.AddChild(message);
        foreach(var app in apps.Apps)
        {
            var id=app.Id;var button=MakeButton("App_"+Sanitize(id),app.Title);
            button.Pressed+=()=>ShowApp(id);appsBody.AddChild(button);
        }
        appsScroll.ScrollVertical=0;
        SceneBindings.BindFocusLoop(FocusRing());
        message.GrabFocus();
    }
    private void ShowApp(string id)
    {
        var s=GetNode<GameSession>("/root/GameSession");
        var app=s.PhoneApps?.FindApp(id);
        if(app==null){ShowMessages();return;}
        page=PhonePage.App;appId=app.Id;entryId="";CurrentPage="app:"+app.Id;ClearBody();
        statusBar.Text="旧手机 · "+app.Title;
        ShowAppsPage();
        appsTitle.Text=app.Title;appsHint.Text=app.Tagline;backButton.Text="返回主屏";
        Button? first=null;
        foreach(var entry in app.Entries)
        {
            var key=Sanitize(entry.Id);var appKey=app.Id;var entryKey=entry.Id;
            var button=MakeButton("Entry_"+key,entry.Title);
            button.Pressed+=()=>ShowEntry(appKey,entryKey);appsBody.AddChild(button);
            AddLabel("Meta_"+key,entry.Meta,16,Muted);
            first??=button;
        }
        appsScroll.ScrollVertical=0;
        SceneBindings.BindFocusLoop(FocusRing());
        (first??backButton).GrabFocus();
    }
    private void ShowEntry(string id,string entry)
    {
        var s=GetNode<GameSession>("/root/GameSession");
        var app=s.PhoneApps?.FindApp(id);var item=app?.Entries.FirstOrDefault(e=>e.Id==entry);
        if(app==null||item==null){ShowMessages();return;}
        page=PhonePage.Entry;appId=app.Id;entryId=item.Id;CurrentPage="entry:"+item.Id;ClearBody();
        statusBar.Text="旧手机 · "+app.Title;
        ShowAppsPage();
        appsTitle.Text=item.Title;appsHint.Text=item.Meta;backButton.Text="返回列表";
        var added=s.MarkPhoneDiscovery(item.Id);
        var noteText=added?"已记入今日记事「见闻」":s.Snapshot.DiscoveredIds.Contains(item.Discovery)?"这条见闻已记在今日记事里":"";
        AddLabel("DetailBody",item.Body,20,Ink);
        AddLabel("DetailNote",noteText,16,Muted).Visible=noteText.Length>0;
        appsScroll.ScrollVertical=0;
        SceneBindings.BindFocusLoop(FocusRing());
        backButton.GrabFocus();
    }
    private void ShowAppsPage()
    {
        contact.Visible=false;messageScroll.Visible=false;task.Visible=false;answer.Visible=false;appsButton.Visible=false;
        appsTitle.Visible=true;appsHint.Visible=true;appsScroll.Visible=true;backButton.Visible=true;
    }
    private void GoBack()
    {
        if(page==PhonePage.Entry)ShowApp(appId);
        else if(page==PhonePage.App)ShowHome();
        else if(page==PhonePage.Home)ShowMessages();
    }
    private Control[] FocusRing()
    {
        if(page==PhonePage.Messages)
        {
            var ring=new List<Control>();
            if(answer.Visible)ring.Add(answer);
            if(appsButton.Visible)ring.Add(appsButton);
            ring.Add(close);
            return ring.ToArray();
        }
        if(page==PhonePage.Entry)return new Control[]{backButton,close};
        var controls=new List<Control>();
        foreach(var child in appsBody.GetChildren())if(child is Button button)controls.Add(button);
        controls.Add(backButton);controls.Add(close);
        return controls.ToArray();
    }
    private void ClearBody()
    {
        foreach(var child in appsBody.GetChildren()){appsBody.RemoveChild(child);child.QueueFree();}
    }
    private Button MakeButton(string name,string text)
    {
        var button=new Button{Name=name,Text=text,SizeFlagsHorizontal=Control.SizeFlags.ExpandFill,CustomMinimumSize=new Vector2(0,48)};
        foreach(var slot in new[]{"normal","hover","pressed","focus","disabled"})button.AddThemeStyleboxOverride(slot,close.GetThemeStylebox(slot));
        foreach(var slot in new[]{"font_color","font_focus_color","font_hover_color","font_pressed_color"})button.AddThemeColorOverride(slot,close.GetThemeColor(slot));
        button.AddThemeColorOverride("font_disabled_color",Muted);
        return button;
    }
    private Label AddLabel(string name,string text,int fontSize,Color color)
    {
        var label=new Label{Name=name,Text=text,SizeFlagsHorizontal=Control.SizeFlags.ExpandFill,AutowrapMode=TextServer.AutowrapMode.WordSmart};
        label.AddThemeFontSizeOverride("font_size",fontSize);label.AddThemeColorOverride("font_color",color);
        appsBody.AddChild(label);
        return label;
    }
    private static string Sanitize(string id)=>id.Replace('.','_');
    private void LayoutHandset()
    {
        if(frame==null)return;
        var height=Math.Min(HandsetMaxHeight,Size.Y-40);
        var width=Math.Min(HandsetWidth,Math.Min(Size.X-40,height/1.5f));
        frame.OffsetLeft=-width/2;frame.OffsetRight=width/2;
        frame.OffsetTop=-height/2;frame.OffsetBottom=height/2;
    }
    public override void _UnhandledKeyInput(InputEvent ev)
    {
        if(!IsOpen||ev is not InputEventKey{Pressed:true} key)return;
        var code=key.PhysicalKeycode==Key.None?key.Keycode:key.PhysicalKeycode;
        if(code==Key.Backspace){GoBack();GetViewport().SetInputAsHandled();return;}
        var active=page==PhonePage.Messages?messageScroll:appsScroll;
        var step=Math.Max(32,(int)active.Size.Y-16);
        if(code==Key.Pagedown)active.ScrollVertical+=step;
        else if(code==Key.Pageup)active.ScrollVertical-=step;
        else if(code==Key.Home)active.ScrollVertical=0;
        else if(code==Key.End)active.ScrollVertical=int.MaxValue;
        else return;
        GetViewport().SetInputAsHandled();
    }
    private void Answer()
    {
        var s=GetNode<GameSession>("/root/GameSession");
        if(!s.TryDispatch(new("invitation.answer","answered","invitation-1")).Applied)return;
        Close();FindMain()?.ShowDialogue("invitation.answer");
    }
    public void Close()
    {
        if(!IsOpen)return;IsOpen=false;Visible=false;
        page=PhonePage.Messages;appId="";entryId="";CurrentPage="messages";ClearBody();
        GetNode<GameSession>("/root/GameSession").Flow=source;
        var main=FindMain();if(main?.Dialogue.IsOpen==true)main.Dialogue.Visible=true;
        if(source==FlowState.Field)main?.Rest.Resume();
        if(GodotObject.IsInstanceValid(previousFocus)&&previousFocus!.IsVisibleInTree())previousFocus.GrabFocus();
        previousFocus=null;
    }
    private MainView? FindMain(){for(Node? p=GetParent();p!=null;p=p.GetParent())if(p is MainView m)return m;return null;}
}
