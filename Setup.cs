using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Windows.Forms;
using Windows.Media;
using Windows.Media.Playback;

// Setup has its own passive listeners. No controller, UI automation or microphone is started here.
sealed class ButtonProbe : NativeWindow, IDisposable {
    [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr h,int id,uint mods,uint key);
    [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr h,int id);
    [DllImport("user32.dll")] static extern bool PostMessage(IntPtr h,uint msg,IntPtr w,IntPtr l);
    readonly Timer timer=new Timer { Interval=60 };
    readonly HeadsetControl.Level stereo=new HeadsetControl.Level(), call=new HeadsetControl.Level();
    readonly HeadsetProfile device;
    readonly Action<string,float> notify;
    readonly MediaPlayer player=new MediaPlayer();
    readonly System.Diagnostics.Stopwatch clock=System.Diagnostics.Stopwatch.StartNew();
    long last=-500;
    bool registered, disposed;
    public ButtonProbe(HeadsetProfile draft, Action<string,float> observed) {
        device=draft; notify=observed;
        try {
            if(!device.Resolve() || !device.Exclusive())
                throw new InvalidOperationException("Connect the selected headset and disconnect other active headsets first.");
            CreateHandle(new CreateParams());
            stereo.Bind(device.StereoId);
            call.Bind(device.HandsFreeId);
            Sample();
            registered=RegisterHotKey(Handle,179,0x4000,179);
            player.CommandManager.IsEnabled=false;
            var controls=player.SystemMediaTransportControls;
            controls.IsPlayEnabled=controls.IsPauseEnabled=true;
            controls.DisplayUpdater.Type=MediaPlaybackType.Music;
            controls.DisplayUpdater.MusicProperties.Title="AI Headset Remote · Button test";
            controls.DisplayUpdater.Update();
            controls.ButtonPressed+=OnButton;
            controls.IsEnabled=true;
            controls.PlaybackStatus=MediaPlaybackStatus.Playing;
            timer.Tick+=(s,e)=>Sample();
            timer.Start();
        } catch { Dispose(); throw; }
    }
    void OnButton(SystemMediaTransportControls sender,SystemMediaTransportControlsButtonPressedEventArgs e) {
        if(!disposed && (e.Button==SystemMediaTransportControlsButton.Play || e.Button==SystemMediaTransportControlsButton.Pause))
            PostMessage(Handle,0x8012,IntPtr.Zero,IntPtr.Zero);
    }
    void Report(string key,float step) {
        if(disposed || clock.ElapsedMilliseconds-last<180 || !HeadsetProfile.Active(device.CaptureId) || !device.Exclusive()) return;
        last=clock.ElapsedMilliseconds;
        notify(key,step);
    }
    void Sample() {
        if(disposed) return;
        float a=stereo.Sample(Handle), b=call.Sample(Handle);
        float delta=a!=0 ? a : b;
        if(Math.Abs(delta)>=0.001f) Report(delta>0 ? "plus" : "minus",Math.Abs(delta));
    }
    protected override void WndProc(ref Message m) {
        if(m.Msg==0x8011) { Sample(); return; }
        if(m.Msg==0x8012 || (m.Msg==0x312 && m.WParam.ToInt32()==179)) { Report("center",0); return; }
        base.WndProc(ref m);
    }
    public void Dispose() {
        if(disposed) return;
        disposed=true;
        timer.Dispose();
        if(registered) UnregisterHotKey(Handle,179);
        stereo.Dispose();
        call.Dispose();
        player.SystemMediaTransportControls.ButtonPressed-=OnButton;
        player.SystemMediaTransportControls.IsEnabled=false;
        player.Dispose();
        if(Handle!=IntPtr.Zero) DestroyHandle();
    }
}

static class CodexStartup {
    const string TaskName="Y3Voice-On-Codex";
    const string Description="Start AI Headset Remote for the current user when Codex opens";
    const string Query="<QueryList><Query Id='0' Path='Microsoft-Windows-AppModel-Runtime/Admin'><Select Path='Microsoft-Windows-AppModel-Runtime/Admin'>*[System[EventID=201] and EventData[Data[@Name='ApplicationName']='OpenAI.Codex_2p2nqsd0c76g0!App' and Data[@Name='ImageName']='ChatGPT.exe']]</Select></Query></QueryList>";
    public static bool Set(bool enabled) {
        dynamic service=Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service",true));
        service.Connect();
        dynamic folder=service.GetFolder("\\");
        string exe=Application.ExecutablePath;
        string user=WindowsIdentity.GetCurrent().Name;
        foreach(dynamic task in folder.GetTasks(1)) {
            if(!String.Equals((string)task.Name,TaskName,StringComparison.OrdinalIgnoreCase)) continue;
            dynamic def=task.Definition;
            if(def.RegistrationInfo.Description!=Description || def.Actions.Count!=1 ||
               !String.Equals((string)def.Actions[1].Path,exe,StringComparison.OrdinalIgnoreCase) ||
               !String.Equals((string)def.Principal.UserId,user,StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Another startup task exists. This app will not replace or remove it.");
            if(!enabled) folder.DeleteTask(TaskName,0);
            return !enabled;
        }
        if(!enabled) return false;
        dynamic item=service.NewTask(0);
        item.RegistrationInfo.Description=Description;
        item.Principal.UserId=user;
        item.Principal.LogonType=3;
        item.Principal.RunLevel=0;
        item.Settings.DisallowStartIfOnBatteries=false;
        item.Settings.StopIfGoingOnBatteries=false;
        item.Settings.ExecutionTimeLimit="PT0S";
        item.Settings.MultipleInstances=2;
        dynamic trigger=item.Triggers.Create(0);
        trigger.Subscription=Query;
        dynamic action=item.Actions.Create(0);
        action.Path=exe;
        action.Arguments="--startup";
        action.WorkingDirectory=Path.GetDirectoryName(exe);
        folder.RegisterTaskDefinition(TaskName,item,2,user,null,3);
        return true;
    }
}
