using Windows.Devices.Bluetooth;
using System;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Automation;
using System.Windows.Forms;
using Windows.Media;
using Windows.Media.Playback;
using Microsoft.Win32;

[assembly: System.Reflection.AssemblyTitle("AI Headset Remote")]
[assembly: System.Reflection.AssemblyProduct("AI Headset Remote")]
[assembly: System.Reflection.AssemblyVersion("0.1.1.0")]
[assembly: System.Reflection.AssemblyInformationalVersion("0.1.1")]

[ComImport,Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] class MM {}
[ComImport,Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface EnumDevices{
 void EnumAudioEndpoints();
 void DefaultEndpoint(int flow,int role,out Dev device);
 void GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id,out Dev device); }

[ComImport,Guid("D666063F-1587-4E43-81F1-B948E807363F"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface Dev{
 void Activate(ref Guid i,int c,IntPtr p,[MarshalAs(UnmanagedType.IUnknown)] out object m);void skip();void Id([MarshalAs(UnmanagedType.LPWStr)] out string id);}
[ComImport,Guid("5CDF2C82-841E-4546-9722-0CF74078229A"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]interface EndpointVolume{
 void Register(IVolumeNotice listener);
 void Unregister(IVolumeNotice listener);
 void GetChannelCount(out uint count);
 void SetMasterVolumeLevel(float db,ref Guid context);
 void Set(float v,ref Guid context);void GetMasterVolumeLevel(out float db);void Get(out float v);
}
[ComVisible(true),Guid("657804FA-D6AD-4496-8A60-352752AF4F89"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
public interface IVolumeNotice { [PreserveSig] int OnNotify(IntPtr data); }
[ComVisible(true),ClassInterface(ClassInterfaceType.None)]
public sealed class VolumeNotice : IVolumeNotice {
    [DllImport("user32.dll")] static extern bool PostMessage(IntPtr h,uint m,IntPtr w,IntPtr l);
    readonly IntPtr window;
    public VolumeNotice(IntPtr h) { window=h; }
    public int OnNotify(IntPtr data) {
        PostMessage(window,0x8011,IntPtr.Zero,IntPtr.Zero);
        return 0;
    }
}
sealed class HeadsetControl : NativeWindow, IDisposable {
    const int F8 = 0x77, PlayPause = 0xB3;
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hwnd, out int pid);
    [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr hwnd, int id, uint mods, uint key);
    [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr hwnd, int id);
    readonly NotifyIcon icon = new NotifyIcon();
    readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer { Interval = 120 };
    readonly MediaPlayer player = new MediaPlayer();
    readonly Stopwatch clock = Stopwatch.StartNew();
    readonly SynchronizationContext ui;
    IntPtr target, lastForeground;
    bool keyboard, media, centerKey;
    long lastPress = -1000;
    readonly bool test;
    static bool verify;

    static IntPtr appWindow;
    static int appPid;
    static bool IsApp(IntPtr h) {
        if (h == IntPtr.Zero) return false;
        int pid;
        GetWindowThreadProcessId(h, out pid);
        if (h==appWindow && pid==appPid && pid!=0) return true;
        try {
            using (var process = Process.GetProcessById(pid)) {
                if (!process.ProcessName.Equals("ChatGPT",StringComparison.OrdinalIgnoreCase)) return false;
                var path = process.MainModule.FileName;
                bool matches=path.StartsWith(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles)
                    + @"\WindowsApps\OpenAI.Codex_",StringComparison.OrdinalIgnoreCase)
                    && path.EndsWith(@"__2p2nqsd0c76g0\app\ChatGPT.exe",StringComparison.OrdinalIgnoreCase);
                if(matches){appWindow=h;appPid=pid;}
                return matches;
            }
        } catch (Exception) { return false; }
    }
    static HeadsetProfile profile;
    long nextScan;
    bool Connected() { return HeadsetProfile.Active(profile.CaptureId); }
    bool UpdateDevice() {
        if(online && Connected()) {
            if(clock.ElapsedMilliseconds<nextScan) return true;
            nextScan=clock.ElapsedMilliseconds+850;
            return profile.Exclusive();
        }
        if(online || clock.ElapsedMilliseconds<nextScan) return false;
        long loss=Interlocked.Read(ref lastLoss);
        nextScan=clock.ElapsedMilliseconds+(loss!=0 && clock.ElapsedMilliseconds-loss<30000 ? 300 : 1200);
        try {
            if(!profile.Resolve() || !profile.Exclusive()) return false;
        } catch(System.IO.IOException) { return false; }
          catch(UnauthorizedAccessException) { return false; }
        stereo.Bind(profile.StereoId);
        handsFree.Bind(profile.HandsFreeId);
        return true;
    }
    // Never pair or open an audio stream. Probe only the selected, previously active device.
    volatile bool maintain = true, closing, inCall;
    long lastLoss;
    internal static bool RetryLink(long age,int attempts) {
        return attempts>=0 && attempts<3 && age>=0 && age<30000 &&
               age>=(attempts==0 ? 1500 : attempts==1 ? 6500 : 16000);
    }
    static ulong BluetoothAddress() {
        ulong match=0;
        using (var devices = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Enum\BTHENUM")) {
            if (devices == null) return 0;
            foreach (string name in devices.GetSubKeyNames()) {
                if (!name.StartsWith("DEV_",StringComparison.OrdinalIgnoreCase) || name.Length != 16) continue;
                using (var device = devices.OpenSubKey(name)) {
                    if (device == null) continue;
                    foreach (string path in device.GetSubKeyNames()) {
                        using (var instance = device.OpenSubKey(path)) {
                            if (instance != null && profile.Name.Equals(instance.GetValue("FriendlyName"))) {
                                ulong candidate=Convert.ToUInt64(name.Substring(4),16);
                                if(match!=0 && match!=candidate) return 0;
                                match=candidate;
                            }
                        }
                    }
                }
            }
        }
        return match;
    }
    // Radio state is independent of the three Windows audio endpoints.
    void RadioChanged(BluetoothDevice device,object unused) {
        if(closing || !maintain) return;
        try {
            ButtonTiming.Write(device.ConnectionStatus==BluetoothConnectionStatus.Connected ?
                "radio-up" : "radio-down");
        } catch(Exception) { } // The selected device may already be closed.
    }
    void KeepLink() {
        ulong selected=0;
        int attempts=0;
        long next=0;
        BluetoothDevice device=null;
        try {
            while(!closing) {
                try {
                    Thread.Sleep(300);
                    if(!maintain) {
                        if(device!=null) { device.ConnectionStatusChanged-=RadioChanged; device.Dispose(); device=null; }
                        selected=0;
                        continue;
                    }
                    long now=clock.ElapsedMilliseconds;
                    bool recovery=!online;
                    if(!recovery) {
                        attempts=0;
                        if(now<next) continue;
                        if(selected==0) selected=BluetoothAddress();
                        next=now+4000;
                    } else {
                        long lost=Interlocked.Read(ref lastLoss);
                        if(lost==0 || selected==0 || !RetryLink(now-lost,attempts)) continue;
                        attempts++;
                        if(Connected() || !profile.Exclusive()) continue;
                    }
                    if(selected==0 || BluetoothAddress()!=selected) {
                        if(device!=null) { device.ConnectionStatusChanged-=RadioChanged; device.Dispose(); device=null; }
                        selected=0;
                        continue;
                    }
                    if(device==null) {
                        device=BluetoothDevice.FromBluetoothAddressAsync(selected).AsTask().GetAwaiter().GetResult();
                        if(device==null) continue;
                        if(device.Name!=profile.Name || !device.DeviceInformation.Pairing.IsPaired) {
                            device.Dispose(); device=null;
                            continue;
                        }
                        device.ConnectionStatusChanged+=RadioChanged;
                        RadioChanged(device,null);
                    }
                    if(closing || !maintain || inCall || recovery==online) continue;
                    if(recovery) {
                        if(!device.DeviceInformation.Pairing.IsPaired || Connected() || !profile.Exclusive()) continue;
                        ButtonTiming.Write("link-retry");
                    } else if(!Connected() || device.ConnectionStatus!=BluetoothConnectionStatus.Connected) continue;
                    var result=device.GetRfcommServicesAsync(BluetoothCacheMode.Uncached).AsTask().GetAwaiter().GetResult();
                    foreach(var service in result.Services) service.Dispose();
                    if(result.Error!=BluetoothError.Success) ButtonTiming.Write("link-error");
                    else if(recovery) ButtonTiming.Write("link-reply");
                } catch(Exception) {
                    ButtonTiming.Write("link-error");
                    if(device!=null) {
                        try { device.ConnectionStatusChanged-=RadioChanged; device.Dispose(); } catch(Exception) { }
                        device=null;
                    }
                    Thread.Sleep(2000);
                }
            }
        } finally {
            if(device!=null) {
                try { device.ConnectionStatusChanged-=RadioChanged; device.Dispose(); } catch(Exception) { }
            }
        }
    }
    static readonly Condition ButtonCondition = new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.Button);
    // Match accessible names from the composer, independent of the Windows display language.
    internal sealed class ButtonLabel {
        readonly string en, ko;
        internal ButtonLabel(string english, string korean) { en=english; ko=korean; }
        internal bool Matches(string name) { return name==en || name==ko; }
        internal string ForRow(string anchor) {
            if(anchor==AddFiles.en || anchor==StopDictation.en) return en;
            if(anchor==AddFiles.ko || anchor==StopDictation.ko) return ko;
            return null;
        }
        static Condition Named(string value) {
            return new PropertyCondition(AutomationElement.NameProperty,value);
        }
        internal Condition Names() { return new OrCondition(Named(en),Named(ko)); }
    }
    internal static readonly ButtonLabel
        AddFiles=new ButtonLabel("Add files and more","파일 등 추가"),
        Dictate=new ButtonLabel("Dictate","음성 입력"),
        StopDictation=new ButtonLabel("Stop dictation","음성 입력 중지"),
        CancelDictation=new ButtonLabel("Cancel dictation","받아쓰기 취소"),
        StartingDictation=new ButtonLabel("Starting dictation; click to cancel","받아쓰기 시작 중, 클릭하여 취소"),
        Send=new ButtonLabel("Send","보내기"),
        Steer=new ButtonLabel("Steer","현재 작업 조정"),
        SendMessage=new ButtonLabel("Send message","메시지 보내기");

    static AutomationElement One(AutomationElement root, ButtonLabel label, AutomationElement row) {
        Condition names;
        if(row==null) names=label.Names();
        else {
            string name=label.ForRow(row.Current.Name);
            if(name==null) return null;
            names=new PropertyCondition(AutomationElement.NameProperty,name);
        }
        var matches = root.FindAll(TreeScope.Descendants,new AndCondition(ButtonCondition,names));
        AutomationElement match = null;
        foreach (AutomationElement b in matches) {
            if (!b.Current.IsEnabled || b.Current.IsOffscreen) continue;
            var r = b.Current.BoundingRectangle;
            if (r.IsEmpty) continue;
            if (row != null) {
                var a = row.Current.BoundingRectangle;
                if (r.Top >= a.Bottom || r.Bottom <= a.Top) continue;
            }
            if (match != null) { ButtonTiming.Write("ambiguous"); return null; }
            match = b;
        }
        return match;
    }
    static AutomationElement FindVoice(IntPtr h) {
        var root = AutomationElement.FromHandle(h);
        var stop = One(root,StopDictation,null);
        if (stop != null)
            return One(root,CancelDictation,stop) == null ? null : stop;
        var add = One(root,AddFiles,null);
        if (add == null) return null;
        var box = TreeWalker.ControlViewWalker.GetParent(add);
        return box == null ? null : One(box,Dictate,add);
    }
    void Check() {
        Console.WriteLine("connected={0} active={1} F8={2} media={3}",Connected(),target!=IntPtr.Zero,keyboard,media);
        foreach (var p in Process.GetProcessesByName("ChatGPT")) {
            if (!IsApp(p.MainWindowHandle)) continue;
            var button = FindVoice(p.MainWindowHandle);
            Console.WriteLine("ChatGPT button={0}",button==null ? "none" : button.Current.Name);
        }
        if (keyboard) {
            var msg=Message.Create(Handle,0x312,(IntPtr)F8,IntPtr.Zero);
            WndProc(ref msg);
            WndProc(ref msg);
            Thread.Sleep(700);
            Press(ToggleKey);
            Press(DeleteKey);
            Press(PlayPause);
        }
    }
    // Endpoint profiles read volume changes on the selected device.
    const int ToggleKey=175, DeleteKey=174, NextTrack=176, PreviousTrack=177;
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
    [DllImport("user32.dll")] static extern bool ShowWindowAsync(IntPtr h,int state);
    [DllImport("user32.dll")] static extern bool GetPhysicalCursorPos(out Point p);
    [DllImport("user32.dll")] static extern bool SetPhysicalCursorPos(int x,int y);
    [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);
    [DllImport("user32.dll")] static extern void mouse_event(uint flags,uint dx,uint dy,uint data,UIntPtr extra);
    static void SelectApp(IntPtr h) {
        if(IsIconic(h)) ShowWindowAsync(h,9);
        if(SetForegroundWindow(h) || GetForegroundWindow()==h) return;
        // Windows may decline foreground activation from a tray process.
        // Resolve the ChatGPT taskbar button afresh and never click a covered or stale tile.
        try {
            var bar=AutomationElement.RootElement.FindFirst(TreeScope.Children,
                new PropertyCondition(AutomationElement.ClassNameProperty,"Shell_TrayWnd"));
            if(bar==null) return;
            var tiles=bar.FindAll(TreeScope.Descendants,new PropertyCondition(
                AutomationElement.AutomationIdProperty,"Appid: OpenAI.Codex_2p2nqsd0c76g0!App"));
            if(tiles.Count!=1 || tiles[0].Current.IsOffscreen) return;
            var r=tiles[0].Current.BoundingRectangle;
            if(r.IsEmpty || r.Width<10 || r.Height<10) return;
            var p=new System.Windows.Point((int)(r.Left+r.Width/2),(int)(r.Top+r.Height/2));
            var hit=AutomationElement.FromPoint(p);
            if(!Automation.Compare(hit,bar) && !Automation.Compare(hit,tiles[0])) return;
            foreach(int k in new[]{1,2,4,16,17,18,91,92})if(GetAsyncKeyState(k)<0)return;
            Point old;
            if(!GetPhysicalCursorPos(out old) || GetForegroundWindow()==h ||
                !SetPhysicalCursorPos((int)p.X,(int)p.Y)) return;
            try {
                Point pos;
                if(GetPhysicalCursorPos(out pos) && pos.X==p.X && pos.Y==p.Y &&
                    tiles[0].Current.BoundingRectangle==r && GetForegroundWindow()!=h)
                    mouse_event(0x0002|0x0004,0,0,0,UIntPtr.Zero);
            } finally {
                Point now;
                if(GetPhysicalCursorPos(out now) && now.X==p.X && now.Y==p.Y)
                    SetPhysicalCursorPos(old.X,old.Y);
            }
        } catch (Exception ex) { if(verify) Console.WriteLine(ex.GetType().Name); }
    }
    internal sealed class Level : IDisposable {
        string id;
        EndpointVolume endpoint;
        float previous;
        VolumeNotice listener;
        public float Last { get { return previous; } }
        public void Recenter(float target) {
            if(endpoint==null) return;
            try {
                var context=Guid.Empty;
                endpoint.Set(target,ref context);
                endpoint.Get(out previous);
            } catch(COMException){ Dispose(); }
        }
        public void Bind(string guid) { Dispose(); id=guid==null ? null : "{0.0.0.00000000}.{"+guid+"}"; }
        public int Read(IntPtr window, bool stopping) {
            float step=Sample(window);
            int direction=profile.Direction(step,stopping);
            if(step!=0 && direction==0) ButtonTiming.Write("filtered");
            return direction==0 ? 0 : direction>0 ? ToggleKey : DeleteKey;
        }
        public float Sample(IntPtr window) {
            if(id==null) return 0;
            try {
                if (endpoint==null) {
                    var devices=(EnumDevices)new MM();
                    Dev d=null;
                    try {
                        devices.GetDevice(id,out d);
                        Guid iid=typeof(EndpointVolume).GUID;
                        object result;
                        d.Activate(ref iid,23,IntPtr.Zero,out result);
                        endpoint=(EndpointVolume)result;
                        endpoint.Get(out previous);
                        listener=new VolumeNotice(window);
                        endpoint.Register(listener);
                    } finally {
                        if(d!=null) Marshal.ReleaseComObject(d);
                        Marshal.ReleaseComObject(devices);
                    }
                    return 0;
                }
                float current;
                endpoint.Get(out current);
                float diff=current-previous;
                previous=current;
                if (Math.Abs(diff)<0.0001f) return 0;
                if (verify) Console.WriteLine("Volume step "+diff);
                return diff;
            } catch (COMException) { Dispose(); return 0; }
        }
        public void Dispose() {
            if (endpoint!=null) {
                try { if(listener!=null) endpoint.Unregister(listener); } catch(COMException){}
                Marshal.ReleaseComObject(endpoint); endpoint=null; listener=null;
            }
        }
    }
    readonly Level stereo = new Level();
    readonly Level handsFree = new Level();
    long volumeAfter, minusAfter, settleUntil, activateUntil, lastVolume;
    float stereoStep;
    // Independent deadlines let an immediate cancel through without double-toggling.
    internal static int GuardMs(int action, bool inCall) {
        if(action==PlayPause) return 300;
        if(action==DeleteKey) return 230;
        return inCall ? 190 : 110;
    }
    internal static bool MergedRestart(int signal,float before, float prior, float call, float now, float step) {
        // The call-to-stereo restore and the next + can arrive as one notification.
        // Only infer a restart for a calibrated single step above the old stereo level.
        // A filtered automatic volume restoration alone is never a button press.
        return signal!=0 && before>=0 && step>0 && Math.Abs(prior-call)<0.003f &&
            Math.Abs(prior-before)>0.004f && Math.Abs(now-before-step)<0.001f;
    }
    IntPtr pendingWindow;
    int pendingKey;
    bool pendingStartOnly;
    IntPtr voiceWindow;
    volatile bool online;
    float stereoBeforeMic=-1;
    long restoreUntil, restartUntil, syncCallAfter;
    void SyncCallLevel() {
        // The hands-free endpoint can remember a different level from the headset.
        // Wait for the stereo mirror; write once, never to the PC's default speakers.
        if(syncCallAfter==0 || clock.ElapsedMilliseconds<syncCallAfter) return;
        if (clock.ElapsedMilliseconds>syncCallAfter+3000 || !recording || voiceWindow==IntPtr.Zero) {
            syncCallAfter=0;
            return;
        }
        if(Math.Abs(stereo.Last-handsFree.Last)>=0.003f) return;
        syncCallAfter=0;
        handsFree.Recenter(HeadsetProfile.CallBaseline(handsFree.Last));
    }
    internal static int Map(string action) {
        switch(action) {
            case "toggle": return ToggleKey;
            case "cancel": return DeleteKey;
            case "center": return PlayPause;
            default: return 0;
        }
    }
    long centerAfter;
    void CenterButton() {
        ButtonTiming.Write("center-in");
        if(closing || !media || !Current(target,PlayPause)) { ButtonTiming.Write("inactive"); return; }
        if(clock.ElapsedMilliseconds<centerAfter) { ButtonTiming.Write("duplicate"); return; }
        int action=Map(profile.CenterAction);
        if(action==0) return;
        centerAfter=clock.ElapsedMilliseconds+(action==PlayPause ? 240 : GuardMs(action,recording));
        Press(action);
    }
    void ReadKeys(bool connected) {
        if (connected!=online) {
            if(!connected) {
                bool lost=!Connected();
                ButtonTiming.Write(lost ? "audio-lost" : "device-conflict");
                Interlocked.Exchange(ref lastLoss,lost ? clock.ElapsedMilliseconds : 0);
                nextScan=clock.ElapsedMilliseconds+200;
                inCall=false;
                ResetDraft();
            }
            online=connected;
            ButtonTiming.Write(online ? "online" : "offline");
            settleUntil=clock.ElapsedMilliseconds+1250;
            volumeAfter=minusAfter=clock.ElapsedMilliseconds+300;
            stereoStep=0;
            pendingKey=0; voiceWindow=IntPtr.Zero;
            restoreUntil=restartUntil=0;
            stereo.Dispose(); handsFree.Dispose();
        }
        if(!online || test) return;
        float prior=stereo.Last;
        int key=stereo.Read(Handle,voiceWindow!=IntPtr.Zero && profile.HandsFree=="");
        int callKey=handsFree.Read(Handle,voiceWindow!=IntPtr.Zero);
        long now=clock.ElapsedMilliseconds;
        int raw=callKey!=0 ? callKey : key;
        if(raw!=0) ButtonTiming.Write(raw==ToggleKey ? "plus-in" : "minus-in");
        bool afterCall=restartUntil!=0 && now<=restartUntil;
        bool merged=false;
        if(restoreUntil!=0) {
            if(now>restoreUntil || profile.HandsFree=="") restoreUntil=0;
            else if(Math.Abs(stereo.Last-stereoBeforeMic)<0.004f) {
                if(key!=0) ButtonTiming.Write("restore");
                key=0;
                restoreUntil=0;
            } else if(callKey==0 && prior!=stereo.Last && profile.PlusAction=="toggle" &&
                      MergedRestart(key,stereoBeforeMic,prior,handsFree.Last,stereo.Last,stereoStep)) {
                ButtonTiming.Write("restore");
                key=ToggleKey;
                merged=true;
                restoreUntil=0;
            }
        }
        if(afterCall && callKey==ToggleKey) key=ToggleKey;
        else if((afterCall || DictationSendPending) && key==0 && callKey==DeleteKey &&
                (undoUntil!=0 || (cancelledEditor!=null && now<cancelledUntil))) key=DeleteKey;
        if(voiceWindow!=IntPtr.Zero) {
            // Entering hands-free mirrors its current level onto stereo without a tap.
            if (callKey!=0) key=callKey;
            else if (profile.HandsFree!="" && (Math.Abs(stereo.Last-handsFree.Last)<0.003f ||
                     Math.Abs(stereo.Last-stereoBeforeMic)<0.004f)) {
                if(key!=0) ButtonTiming.Write("mirror");
                key=0;
            }
        }
        if(key==0 && callKey==0 && pendingKey==0 && recording) SyncCallLevel();
        if (profile.Recenter && key==0 && callKey==0 && voiceWindow==IntPtr.Zero && pendingKey==0 &&
                now>lastVolume+1550 && now>settleUntil) {
            // Leave room for the next tap. Never touch the default PC speaker.
            if (stereo.Last>0.78f || stereo.Last<0.15f) stereo.Recenter(40/127f);
            if (handsFree.Last<0.21f || handsFree.Last>0.81f) handsFree.Recenter(0.6f);
        }
        if(key==0) return;
        bool plus=key==ToggleKey;
        key=Map(plus ? profile.PlusAction : profile.MinusAction);
        if(key==0) { ButtonTiming.Write("blocked"); return; }
        // Keep destructive actions disarmed for the full reconnect interval.
        if(now<settleUntil && !(key==ToggleKey || (key==DeleteKey && recording))) {
            ButtonTiming.Write("reconnect"); return;
        }
        if(now<(plus ? volumeAfter : minusAfter)) {
            ButtonTiming.Write("duplicate"); return;
        }
        if(plus && !merged && callKey==0 && !recording && key==ToggleKey)
            stereoStep=Math.Abs(stereo.Last-prior);
        lastVolume=now;
        if(plus) volumeAfter=now+GuardMs(key,recording || inCall);
        else minusAfter=now+GuardMs(key,recording);
        if(key==PlayPause) {
            if(Current(target,PlayPause)) Press(key);
            return;
        }
        if(key==DeleteKey && pendingKey==ToggleKey && voiceWindow==IntPtr.Zero) {
            pendingKey=0; // Cancelling a pending start must never erase a draft.
            ButtonTiming.Write("interrupted");
            return;
        }
        IntPtr h=GetForegroundWindow();
        // Only an already identified recording may be stopped without activation.
        if(key==ToggleKey && inCall && voiceWindow!=IntPtr.Zero && h!=voiceWindow) {
            RequestBackgroundStop();
            return;
        }
        // Never defer clearing text across a window switch or bring a draft forward to erase it.
        if(key==DeleteKey && voiceWindow==IntPtr.Zero) {
            if(h==target && media) Press(DeleteKey);
            else ButtonTiming.Write("inactive");
            return;
        }
        if (!IsApp(h)) {
            h=IntPtr.Zero;
            foreach (var p in Process.GetProcessesByName("ChatGPT")) using(p) {
                var candidate=p.MainWindowHandle;
                if (!IsApp(candidate)) continue;
                if(h!=IntPtr.Zero) return;
                h=candidate;
            }
            if (h==IntPtr.Zero || (key==DeleteKey && voiceWindow!=h)) return;
            if(verify) Console.WriteLine("activate "+h);
            SelectApp(h);
        }
        // Ignore a late volume notification from the same stop while sending.
        if(key==ToggleKey && DictationSendPending) return;
        DropQueue();
        pendingKey=key;
        pendingWindow=h;
        // Give dictation time to hand the composer back after a quick second recording.
        pendingStartOnly=key==ToggleKey && clock.ElapsedMilliseconds<restartUntil;
        activateUntil=clock.ElapsedMilliseconds+(pendingStartOnly ? 4500 : 2200);
    }
    void DispatchKey() {
        if(pendingKey==0) return;
        if(clock.ElapsedMilliseconds>activateUntil) {
            pendingKey=0;
            ButtonTiming.Write("timeout");
            icon.ShowBalloonTip(1800,profile.Name,"Open Codex and try again.",ToolTipIcon.Info);
        } else if(target==pendingWindow && Current(target,pendingKey)) {
            int key=pendingKey; pendingKey=0;
            // A queued minus was a cancellation, never a request to erase a later draft.
            if(key==DeleteKey && voiceWindow!=target) return;
            Press(key);
        }
    }
    string editorId, initialText, transcript;
    AutomationElement sourceEditor;
    long undoUntil, stopUntil, cancelUntil, actionUntil, preloadAfter;
    AutomationElement cachedStop, cachedCancel, cachedAdd, composerBox;
    IntPtr conversionWindow;
    long conversionUntil, nextRootProbe, stoppedAt;
    int stopKey;
    internal static bool BlockTab(bool queued,bool sameWindow,long remaining) {
        return queued || (sameWindow && remaining>0);
    }
    bool recording, claimedDraft, clearWhenReady;
    // Observe only while an action is queued. Keyboard headers carry no key values.
    [StructLayout(LayoutKind.Sequential)]
    struct InputDevice { public ushort page, usage; public uint flags; public IntPtr window; }
    [DllImport("user32.dll")] static extern bool RegisterRawInputDevices(InputDevice[] devices,uint count,uint size);
    [DllImport("user32.dll")] static extern uint GetRawInputData(IntPtr raw,uint command,IntPtr data,ref uint size,uint header);
    bool watchingInput, interrupted;
    bool WatchInput(bool enable) {
        if(enable==watchingInput) return !enable || !interrupted;
        uint flags=enable ? 0x100u : 1u; // INPUTSINK / REMOVE
        var mouse=new InputDevice { page=1, usage=2, flags=flags, window=enable ? Handle : IntPtr.Zero };
        var keyboard=mouse; keyboard.usage=6;
        if(!RegisterRawInputDevices(new[]{mouse,keyboard},2,(uint)Marshal.SizeOf(mouse))) return false;
        watchingInput=enable;
        interrupted=false;
        return true;
    }
    internal static bool Interrupts(uint type,ushort buttons) {
        return type!=0 || buttons!=0; // Ignore pointer motion only.
    }
    static bool InterruptsWait(IntPtr raw) {
        uint header=(uint)(8+2*IntPtr.Size), size=header;
        IntPtr data=Marshal.AllocHGlobal((int)header+24);
        try {
            if(GetRawInputData(raw,0x10000005,data,ref size,header)!=header) return true;
            if(Marshal.ReadInt32(data)!=0) return true;
            size=header+24;
            if(GetRawInputData(raw,0x10000003,data,ref size,header)!=header+24) return true;
            return Interrupts(0,(ushort)Marshal.ReadInt16(data,(int)header+4));
        } finally { Marshal.FreeHGlobal(data); }
    }
    [DllImport("user32.dll")] static extern uint GetQueueStatus(uint flags);
    static bool InputPending() { return (GetQueueStatus(0x0400) >> 16)!=0; } // QS_RAWINPUT
    bool Uninterrupted() { return watchingInput && !interrupted; }
    void DropQueue() {
        // Windows can report one press through both SMTC and WM_HOTKEY.
        // A delayed duplicate must not re-arm a cancelled send.
        if(DictationSendPending) centerAfter=Math.Max(centerAfter,clock.ElapsedMilliseconds+650);
        actionUntil=0;
        clearWhenReady=waitingForControl=false;
        WatchInput(false);
    }
    long cancelledUntil;
    AutomationElement cancelledEditor;
    string cancelledId,cancelledText;
    internal static bool SameDraft(string expectedId,string currentId,string expectedText,string currentText) {
        return expectedId!=null && expectedId==currentId && !String.IsNullOrEmpty(currentText) &&
               expectedText==currentText;
    }
    void ForgetCancel() {
        cancelledUntil=0;
        cancelledEditor=null;
        cancelledId=cancelledText=null;
    }
    void ResetForFocus() {
        // Drop text, queued actions and editor references across every focus
        // change. Keep only the matched stop/cancel controls for this recording.
        var stop=cachedStop;
        var cancel=cachedCancel;
        ResetDraft();
        if(online && inCall && voiceWindow!=IntPtr.Zero) {
            cachedStop=stop;
            cachedCancel=cancel;
        }
    }
    void ResetDraft() {
        backgroundUntil=0;
        warmEditorId=null;
        ForgetCancel();
        generation++;
        recording = false;
        DropQueue();
        undoUntil = stopUntil = cancelUntil = preloadAfter = 0;
        cachedStop = cachedCancel = cachedAdd = composerBox = null;
        nextRootProbe=0;
        syncCallAfter=0;
        editorId = initialText = transcript = null;
        sourceEditor = null;
    }
    static AutomationElement Editor(AutomationElement add) {
        if (add == null) return null;
        var box = TreeWalker.ControlViewWalker.GetParent(add);
        if (box == null) return null;
        var list = box.FindAll(TreeScope.Descendants,new PropertyCondition(
            AutomationElement.ControlTypeProperty,ControlType.Edit));
        // An open question may have its own editor above the main one.
        AutomationElement lowest = null;
        foreach (AutomationElement e in list)
            if (Array.IndexOf(e.Current.ClassName.Split(' '),"ProseMirror") >= 0 &&
                e.Current.IsEnabled && !e.Current.IsOffscreen && (lowest == null ||
                e.Current.BoundingRectangle.Bottom > lowest.Current.BoundingRectangle.Bottom)) lowest = e;
        return lowest;
    }
    static string Identity(AutomationElement e) {
        return e == null ? null : string.Join(".",e.GetRuntimeId());
    }
    static string Value(AutomationElement e) {
        string value=((ValuePattern)e.GetCurrentPattern(ValuePattern.Pattern)).Current.Value;
        return value=="\n" || value=="\r\n" ? "" : value;
    }
    bool Current(IntPtr h, int key) {
        return h == target && h == GetForegroundWindow() && IsApp(h) && (key == F8 || (media && Connected() && (key!=PlayPause || profile.Exclusive())));
    }
    bool CanCommit(IntPtr h,AutomationElement edit) {
        if(Identity(edit)!=editorId || Value(edit)!=transcript || GetForegroundWindow()!=h ||
           !Uninterrupted() || clock.ElapsedMilliseconds>=actionUntil) {
            DropQueue();
            return false;
        }
        // Defer to the message loop if another input arrived during UI checks.
        return !InputPending();
    }
    bool Click(IntPtr h, int key, AutomationElement b, ButtonLabel label, AutomationElement queuedEdit=null) {
        if (b==null) return false;
        string name=b.Current.Name;
        if (!label.Matches(name) || !b.Current.IsEnabled || b.Current.IsOffscreen) return false;
        var invoke = (InvokePattern)b.GetCurrentPattern(InvokePattern.Pattern);
        if (!Current(h,key) || b.Current.Name != name) return false;
        if (verify) Console.WriteLine(DateTime.Now.ToString("HH:mm:ss.fff")+" click "+key+" "+(label==Dictate?"start":label==StopDictation?"finish":key==DeleteKey?"cancel":"send"));
        if (test || (verify && key == PlayPause)) Console.WriteLine("test {0} => {1}",key,name);
        else {
            if(queuedEdit!=null && !CanCommit(h,queuedEdit)) return false;
            invoke.Invoke();
            ButtonTiming.Write(label==Dictate ? "start" : label==StopDictation ? "stop" :
                key==DeleteKey ? "cancel" : "send");
        }
        return true;
    }
    static bool Ready(string saved, string current, string before, string after, long remaining) {
        return saved != null && saved == current && remaining > 0 &&
            !string.IsNullOrWhiteSpace(after) && after != before;
    }
    // The editor can return a frame before it accepts input or enables Send.
    // Only retry a known, nonempty draft, never a Tab or an already invoked send.
    bool waitingForControl;
    void WaitForControl(AutomationElement edit,string id,string draft,bool clear) {
        if(test || verify || recording || actionUntil!=0 || pendingKey!=0 ||
           string.IsNullOrWhiteSpace(draft) || !WatchInput(true)) return;
        sourceEditor=edit;
        editorId=id;
        transcript=draft;
        waitingForControl=true;
        clearWhenReady=clear;
        undoUntil=actionUntil=clock.ElapsedMilliseconds+(clear ? 850 : 500);
    }
    // A queued action is valid only for the same unchanged editor.
    void TryQueuedAction() {
        if(actionUntil==0) return;
        if(clock.ElapsedMilliseconds>=actionUntil || !Uninterrupted() || pendingKey!=0 || !Current(target,PlayPause)) {
            DropQueue();
            return;
        }
        if(transcript==null || InputPending()) return;
        if(!waitingForControl && !IsInsertion(initialText,transcript)) { DropQueue(); return; }
        AutomationElement root=null;
        if(clearWhenReady) ClearComposer(target,root,true);
        else HandleCenter(target,root,true);
    }
    void TrackResult() {
        if(cancelledUntil!=0 && clock.ElapsedMilliseconds>=cancelledUntil) ForgetCancel();
        if (undoUntil == 0) return;
        try {
            if (clock.ElapsedMilliseconds >= undoUntil || sourceEditor == null) {
                if(transcript==null) ButtonTiming.Write("result-timeout");
                ResetDraft(); return;
            }
            if (transcript == null) {
                // Wait until dictation has handed the editor back to the user.
                var add=ResultAnchor();
                if(add==null) return;
                var box = TreeWalker.ControlViewWalker.GetParent(add);
                if(box==null) return;
                // Some Codex states enable Send before restoring the microphone.
                bool idle=One(box,Dictate,add)!=null;
                if(!idle && (SendButton(box,add)==null ||
                    One(box,StopDictation,null)!=null || One(box,StartingDictation,null)!=null)) return;
                var edit = Editor(add);
                if (edit == null) return;
                string value = Value(edit);
                string id=Identity(edit);
                if (!Ready(editorId,id,initialText,value,undoUntil-clock.ElapsedMilliseconds)) {
                    // An empty editor may reappear seconds before the actual transcript.
                    if(editorId!=id) { ButtonTiming.Write("editor-changed"); ResetDraft(); }
                    else if(idle && actionUntil==0 && !string.IsNullOrWhiteSpace(value) && value==initialText)
                        undoUntil=Math.Min(undoUntil,clock.ElapsedMilliseconds+650);
                    return;
                }
                conversionUntil=0;
                composerBox=box;
                sourceEditor = edit;
                cachedAdd = add;
                if (verify) Console.WriteLine("transcript ready");
                transcript = value;
                ButtonTiming.Write("ready",clock.ElapsedMilliseconds-stoppedAt);
                undoUntil = clock.ElapsedMilliseconds + 60000;
                // Let pending input run first, then recheck identity, foreground and the draft.
                if(actionUntil!=0 && ui!=null) ui.Post(_ => {
                    if(!closing && actionUntil!=0 && transcript!=null) TrackResult();
                },null);
                return;
            } else if(waitingForControl && clearWhenReady) {
                // ClearComposer resolves the live editor and checks both ID and text.
                TryQueuedAction();
                return;
            } else if (sourceEditor.Current.IsOffscreen || Value(sourceEditor) != transcript) ResetDraft();
            TryQueuedAction();
        } catch(ElementNotAvailableException) {
            // Retry discovery, never transfer an action to a different editor.
            cachedAdd=composerBox=null;
            if(transcript!=null) ResetDraft();
        } catch (Exception) { ButtonTiming.Write("error"); ResetDraft(); }
    }
    // Only send a queued result when it is an insertion into the original draft.
    internal static bool IsInsertion(string before,string after) {
        if (before==null || after==null || after.Length<=before.Length) return false;
        int pos=0;
        while(pos<before.Length && before[pos]==after[pos]) pos++;
        return after.EndsWith(before.Substring(pos),StringComparison.Ordinal) &&
               !string.IsNullOrWhiteSpace(after.Substring(pos,after.Length-before.Length));
    }
    bool CachedPair() {
        try {
            return Usable(cachedStop,StopDictation) && Usable(cachedCancel,CancelDictation) &&
                   CancelDictation.ForRow(cachedStop.Current.Name)==cachedCancel.Current.Name &&
                   SameRow(cachedStop,cachedCancel);
        } catch(ElementNotAvailableException) { return false; }
    }
    bool RecordingButtons(AutomationElement root) {
        if(CachedPair()) return true;
        cachedStop=cachedCancel=null;
        if(composerBox!=null) {
            try {
                if(FindRecordingPair(composerBox)) return true;
            } catch(ElementNotAvailableException) { composerBox=null; }
        }
        return FindRecordingPair(root ?? AutomationElement.FromHandle(target));
    }
    bool FindRecordingPair(AutomationElement scope) {
        var stop=One(scope,StopDictation,null);
        if(stop==null) return false;
        var cancel=One(scope,CancelDictation,stop);
        if(cancel==null) return false;
        cachedStop=stop;
        cachedCancel=cancel;
        return true;
    }
    void CancelRecording(IntPtr h,AutomationElement root) {
        if(voiceWindow!=h) return;
        bool ready=RecordingButtons(root);
        var stop=cachedStop;
        if(!ready && root==null) root=AutomationElement.FromHandle(h);
        var cancel=ready ? cachedCancel : stop==null ? One(root,StartingDictation,null) : null;
        var action=stop==null ? StartingDictation : CancelDictation;
        if(cancel!=null && Click(h,DeleteKey,cancel,action)) {
            restoreUntil=clock.ElapsedMilliseconds+3000;
            voiceWindow=IntPtr.Zero;
            inCall=false;
            restartUntil=restoreUntil;
            var previous=sourceEditor;
            string id=editorId, text=initialText;
            ResetDraft();
            // A cancel never clears text. A separate minus may arrive before
            // the original editor becomes visible again.
            if(previous!=null && id!=null && !String.IsNullOrEmpty(text) && profile.AllowClear) {
                cancelledUntil=clock.ElapsedMilliseconds+1800;
                cancelledEditor=previous;
                cancelledId=id;
                cancelledText=text;
            }
        }
        if(cancel==null && recording && clock.ElapsedMilliseconds-lastPress<1000) {
            stopUntil=0;
            cancelUntil=lastPress+1200;
            ButtonTiming.Write("pending");
        } else if(cancel==null && One(root,AddFiles,null)!=null) {
            voiceWindow=IntPtr.Zero;
            inCall=false;
            ResetDraft();
        }
    }
    static bool SameRow(AutomationElement a,AutomationElement b) {
        var x=a.Current.BoundingRectangle;
        var y=b.Current.BoundingRectangle;
        return !x.IsEmpty && !y.IsEmpty && x.Top<y.Bottom && x.Bottom>y.Top;
    }
    static bool Usable(AutomationElement button,ButtonLabel label) {
        return button!=null && label.Matches(button.Current.Name) && button.Current.IsEnabled && !button.Current.IsOffscreen;
    }
    internal static ButtonLabel SubmitAction(string anchor,string name) {
        if(!AddFiles.Matches(anchor) || String.IsNullOrEmpty(name)) return null;
        if(name==Send.ForRow(anchor)) return Send;
        if(name==Steer.ForRow(anchor)) return Steer;
        if(name==SendMessage.ForRow(anchor)) return SendMessage;
        return null;
    }
    static AutomationElement SendButton(AutomationElement box,AutomationElement add) {
        return One(box,Send,add) ?? One(box,Steer,add) ?? One(box,SendMessage,add);
    }
    AutomationElement Composer(AutomationElement root) {
        try { if(Usable(cachedAdd,AddFiles)) return cachedAdd; }
        catch(ElementNotAvailableException) { }
        warmEditorId=null;
        cachedAdd=One(root ?? AutomationElement.FromHandle(target),AddFiles,null);
        if(cachedAdd!=null) composerBox=TreeWalker.ControlViewWalker.GetParent(cachedAdd);
        return cachedAdd;
    }
    AutomationElement ResultAnchor() {
        if(composerBox!=null) {
            try {
                var local=One(composerBox,AddFiles,null);
                if(local!=null) return local;
            } catch(ElementNotAvailableException) { composerBox=null; }
        }
        cachedAdd=null;
        if(clock.ElapsedMilliseconds<nextRootProbe) return null;
        nextRootProbe=clock.ElapsedMilliseconds+200;
        if(ui==null) return Composer(AutomationElement.FromHandle(target));
        Probe(false);
        return null;
    }
    string warmEditorId;
    // Invalidate the unique empty-editor shortcut when Codex's control tree
    // changes. This out-of-context hook is restricted to the app process.
    delegate void LayoutCallback(IntPtr hook,uint evt,IntPtr window,int obj,int child,uint thread,uint time);
    [DllImport("user32.dll")] static extern IntPtr SetWinEventHook(uint first,uint last,IntPtr module,
        LayoutCallback callback,uint process,uint thread,uint flags);
    [DllImport("user32.dll")] static extern bool UnhookWinEvent(IntPtr hook);
    LayoutCallback layoutCallback;
    IntPtr layoutHook;
    int layoutVersion;
    void WatchLayout(IntPtr window) {
        if(layoutHook!=IntPtr.Zero) UnhookWinEvent(layoutHook);
        layoutHook=IntPtr.Zero;
        warmEditorId=null;
        if(window==IntPtr.Zero || test) return;
        int process;
        GetWindowThreadProcessId(window,out process);
        if(process==0) return;
        if(layoutCallback==null) layoutCallback=LayoutChanged;
        layoutHook=SetWinEventHook(0x8000,0x8004,IntPtr.Zero,layoutCallback,(uint)process,0,0);
    }
    void LayoutChanged(IntPtr hook,uint evt,IntPtr window,int obj,int child,uint thread,uint time) {
        if(hook!=layoutHook || closing) return;
        layoutVersion++;
        warmEditorId=null;
        // Wait for a burst of layout events to settle before another idle scan.
        warmAfter=Math.Max(warmAfter,clock.ElapsedMilliseconds+300);
    }
    static bool OtherEditorFocused(AutomationElement edit) {
        var focus=AutomationElement.FocusedElement;
        return focus!=null && focus.Current.ControlType==ControlType.Edit && !Automation.Compare(focus,edit);
    }
    // A cached button alone is insufficient for a send. Resolve the live anchor again
    // inside its original container and require the current editor to own focus.
    AutomationElement CenterAnchor(AutomationElement root,out bool focused) {
        bool unused;
        return ResolveAnchor(root,false,out focused,out unused);
    }
    AutomationElement ResolveAnchor(AutomationElement root,bool suggest,out bool focused,out bool emptyOnly) {
        focused=emptyOnly=false;
        if(cachedAdd!=null && composerBox!=null) {
            try {
                var live=One(composerBox,AddFiles,null);
                if(live!=null && Automation.Compare(live,cachedAdd)) {
                    var edit=Editor(live);
                    if(edit!=null && edit.Current.HasKeyboardFocus) {
                        focused=true;
                        return live;
                    }
                    // Only the previously unique editor qualifies. This route
                    // may focus an empty draft for Tab but can never send or clear.
                    if(suggest && warmEditorId!=null && Identity(edit)==warmEditorId &&
                       string.IsNullOrWhiteSpace(Value(edit)) && !OtherEditorFocused(edit)) {
                        emptyOnly=true;
                        return live;
                    }
                }
            } catch(ElementNotAvailableException) { cachedAdd=composerBox=null; }
        }
        return One(root ?? AutomationElement.FromHandle(target),AddFiles,null);
    }
    // Only discover controls off-thread. Never read text or invoke actions there.
    // The owner thread rejects results from another foreground window or dictation.
    int generation;
    bool probing;
    internal static bool AcceptProbe(int before,int current,IntPtr window,IntPtr foreground,
                                     bool expectedRecording,bool activeRecording) {
        return before==current && window!=IntPtr.Zero && window==foreground && expectedRecording==activeRecording;
    }
    void Probe(bool stop) {
        if(probing || closing || target==IntPtr.Zero || ui==null) return;
        probing=true;
        int epoch=generation,layout=layoutVersion;
        IntPtr window=target;
        var scope=composerBox;
        long started=clock.ElapsedMilliseconds;
        ThreadPool.QueueUserWorkItem(_ => {
            AutomationElement first=null,second=null,box=null;
            string editor=null;
            try {
                if(stop && scope!=null) {
                    try { first=One(scope,StopDictation,null); }
                    catch(ElementNotAvailableException) { }
                }
                if(first!=null) second=One(scope,CancelDictation,first);
                if(!stop || second==null) {
                    var root=AutomationElement.FromHandle(window);
                    first=One(root,stop ? StopDictation : AddFiles,null);
                    if(first!=null) {
                        box=TreeWalker.ControlViewWalker.GetParent(first);
                        if(stop) second=One(box ?? root,CancelDictation,first);
                        else editor=Identity(Editor(first));
                    }
                }
            } catch(Exception) { first=second=null; }
            if(closing) return;
            try {
                ui.Post(unused => {
                    probing=false;
                    long elapsed=clock.ElapsedMilliseconds-started;
                    if(!stop && elapsed>300)
                        warmAfter=Math.Max(warmAfter,clock.ElapsedMilliseconds+Math.Min(3000,elapsed));
                    if(closing || target!=window || !AcceptProbe(epoch,generation,window,GetForegroundWindow(),stop,recording)) return;
                    if(first==null || (stop && second==null)) return;
                    if(stop) {
                        cachedStop=first;
                        cachedCancel=second;
                    } else if(box!=null && (cachedAdd==null || (warmEditorId==null && undoUntil==0))) {
                        cachedAdd=first;
                        composerBox=box;
                        warmEditorId=layoutHook!=IntPtr.Zero && layoutVersion==layout ? editor : null;
                    } else return;
                    ButtonTiming.Write(stop ? "stop-cache" : "cache",clock.ElapsedMilliseconds-started);
                },null);
            } catch(InvalidOperationException) { } // Window closed.
        });
    }
    long warmAfter;
    void WarmComposer() {
        if(!media || recording || voiceWindow!=IntPtr.Zero || pendingKey!=0 || undoUntil!=0 ||
           (cachedAdd!=null && (warmEditorId!=null || layoutHook==IntPtr.Zero || !profile.AcceptSuggestion)) ||
           clock.ElapsedMilliseconds<warmAfter) return;
        warmAfter=clock.ElapsedMilliseconds+850;
        Probe(false);
    }
    void ClearComposer(IntPtr h,AutomationElement root,bool queued) {
        bool focused;
        var add=CenterAnchor(root,out focused);
        var edit=Editor(add);
        if(test || verify || !profile.AllowClear || (focused && (edit==null || !edit.Current.HasKeyboardFocus))) return;
        string id=Identity(edit), draft=edit==null ? "" : Value(edit);
        if(draft.Length==0) {
            if(!queued && cancelledEditor!=null && clock.ElapsedMilliseconds<cancelledUntil &&
               (edit==null || cancelledId==id)) {
                WaitForControl(cancelledEditor,cancelledId,cancelledText,true);
                ForgetCancel();
                if(clearWhenReady) ButtonTiming.Write("clear-wait");
            } else if(!queued) ButtonTiming.Write(edit==null ? "no-editor" : "empty");
            return;
        }
        if(!queued && cancelledEditor!=null && clock.ElapsedMilliseconds<cancelledUntil &&
           !SameDraft(cancelledId,id,cancelledText,draft)) {
            ForgetCancel();
            ButtonTiming.Write("interrupted");
            return;
        }
        ForgetCancel();
        if(queued && !SameDraft(editorId,id,transcript,draft)) { ResetDraft(); return; }
        var value=(ValuePattern)edit.GetCurrentPattern(ValuePattern.Pattern);
        if(value.Current.IsReadOnly) {
            if(!queued) WaitForControl(edit,id,draft,true);
            return;
        }
        if(!profile.Exclusive() || Identity(Editor(add))!=id || Value(edit)!=draft || !Current(h,DeleteKey)) return;
        if(focused && !edit.Current.HasKeyboardFocus) return;
        if(queued && !CanCommit(h,edit)) return;
        value.SetValue("");
        if(Value(edit)!="") {
            if(!queued) {
                WaitForControl(edit,id,draft,true);
                ButtonTiming.Write("clear-wait");
            } else {
                ButtonTiming.Write("clear-miss");
                ResetDraft();
            }
            return;
        }
        conversionUntil=0;
        ButtonTiming.Write("clear");
        ResetDraft();
    }
    // Send the down/up pair together without a nested SendWait message loop.
    [StructLayout(LayoutKind.Sequential)]
    internal struct KeyStroke {
        public ushort key,scan;
        public uint flags,time;
        public UIntPtr extra;
    }
    [StructLayout(LayoutKind.Explicit)]
    internal struct InputData {
        [FieldOffset(0)] public KeyStroke keyboard;
        [FieldOffset(0)] public MouseLayout mouse;
    }
    [StructLayout(LayoutKind.Sequential)]
    internal struct MouseLayout {
        public int x,y;
        public uint data,flags,time;
        public UIntPtr extra;
    }
    [StructLayout(LayoutKind.Sequential)]
    internal struct KeyInput { public uint type; public InputData data; }
    [DllImport("user32.dll",SetLastError=true)]
    static extern uint SendInput(uint count,KeyInput[] keys,int size);
    internal static KeyInput[] TabPair() {
        var keys=new KeyInput[2];
        keys[0].type=keys[1].type=1; // INPUT_KEYBOARD
        keys[0].data.keyboard.key=keys[1].data.keyboard.key=(ushort)Keys.Tab;
        keys[1].data.keyboard.flags=2; // KEYEVENTF_KEYUP
        return keys;
    }
    static bool SendTab() {
        return SendInput(2,TabPair(),Marshal.SizeOf(typeof(KeyInput)))==2;
    }
    long nextSend;
    void HandleCenter(IntPtr h, AutomationElement root, bool queued) {
        // The live foreground composer decides when sending is available.
        if (clock.ElapsedMilliseconds < nextSend) return;
        bool focused=false,emptyOnly=false;
        long started=clock.ElapsedMilliseconds;
        bool suggest=!queued && profile.AcceptSuggestion && !test && !verify &&
                     !BlockTab(false,h==conversionWindow,conversionUntil-clock.ElapsedMilliseconds);
        AutomationElement add;
        if(queued && !waitingForControl) {
            // TrackResult already bound this transcript to its editor. Recheck the
            // live row locally without asking Windows which element owns focus.
            // Never redirect a queued dictation to a different composer.
            if(composerBox==null || cachedAdd==null) { DropQueue(); return; }
            add=One(composerBox,AddFiles,null);
            if(add==null || !Automation.Compare(add,cachedAdd)) { DropQueue(); return; }
            ButtonTiming.Write("result-lookup",clock.ElapsedMilliseconds-started);
        } else {
            add=ResolveAnchor(root,suggest,out focused,out emptyOnly);
            ButtonTiming.Write(emptyOnly ? "empty-lookup" : focused ? "focus-lookup" : "full-lookup",
                               clock.ElapsedMilliseconds-started);
        }
        var edit=Editor(add);
        if(edit==null || (focused && !edit.Current.HasKeyboardFocus)) {
            ButtonTiming.Write("miss"); return;
        }
        string id=Identity(edit), draft=Value(edit);
        if(emptyOnly && (id!=warmEditorId || !string.IsNullOrWhiteSpace(draft))) return;
        if(queued && (!Uninterrupted() || !SameDraft(editorId,id,transcript,draft) || clock.ElapsedMilliseconds>=actionUntil)) {
            DropQueue();
            return;
        }
        if (string.IsNullOrWhiteSpace(draft)) {
            if(BlockTab(queued,h==conversionWindow,conversionUntil-clock.ElapsedMilliseconds)) {
                ButtonTiming.Write("tab-blocked"); return;
            }
            // Let Codex accept its own suggestion. This press can never invoke Send.
            if (!profile.AcceptSuggestion || test || verify || !Current(h,PlayPause) || Control.ModifierKeys != Keys.None) return;
            if (!edit.Current.HasKeyboardFocus) {
                if(OtherEditorFocused(edit) || (emptyOnly && id!=warmEditorId) || GetForegroundWindow()!=h) return;
                edit.SetFocus();
            }
            if (Identity(Editor(add)) != id || !string.IsNullOrWhiteSpace(Value(edit)) ||
                !edit.Current.HasKeyboardFocus || Control.ModifierKeys != Keys.None || !Current(h,PlayPause)) return;
            // Ignore a duplicate media notification even if Tab fills the draft immediately.
            nextSend=clock.ElapsedMilliseconds+650;
            long sent=clock.ElapsedMilliseconds;
            if(GetForegroundWindow()!=h || !edit.Current.HasKeyboardFocus || !SendTab()) { ButtonTiming.Write("miss"); return; }
            ButtonTiming.Write("tab",clock.ElapsedMilliseconds-sent);
            return;
        }
        var box = TreeWalker.ControlViewWalker.GetParent(add);
        if (box == null) return;
        if(!profile.AllowSend) { ButtonTiming.Write("blocked"); return; }
        var send=SendButton(box,add);
        if (Identity(Editor(add)) != id || Value(edit) != draft ||
            (focused && !edit.Current.HasKeyboardFocus)) return;
        if(send==null) {
            if(!queued) WaitForControl(edit,id,draft,false);
            return;
        }
        var action=SubmitAction(add.Current.Name,send.Current.Name);
        if(action==null) return;
        // Windows can deliver the same physical press via SMTC and WM_HOTKEY.
        nextSend=clock.ElapsedMilliseconds+380;
        if (Click(h,PlayPause,send,action,queued ? edit : null)) {
            pendingKey=0;
            conversionUntil=0;
            ResetDraft();
        } else if(queued) nextSend=0;
    }
    void EndVoice(IntPtr h, int key, AutomationElement button) {
        if (Click(h,key,button,StopDictation)) AfterStop(h);
    }
    long backgroundUntil,backgroundRetry;
    internal static bool OwnsRecording(int owner,int stopProcess,int cancelProcess) {
        return owner!=0 && owner==stopProcess && owner==cancelProcess;
    }
    void RequestBackgroundStop() {
        if(test || !online || !inCall || !IsApp(voiceWindow) || pendingKey!=0) return;
        DropQueue();
        if(IsIconic(voiceWindow)) ShowWindowAsync(voiceWindow,4); // SW_SHOWNOACTIVATE
        backgroundUntil=clock.ElapsedMilliseconds+1800;
        backgroundRetry=0;
        FinishBackgroundStop();
    }
    void FinishBackgroundStop() {
        if(backgroundUntil==0 || clock.ElapsedMilliseconds<backgroundRetry) return;
        if(!online || !inCall || voiceWindow==IntPtr.Zero || clock.ElapsedMilliseconds>=backgroundUntil) {
            backgroundUntil=0;
            if(online && inCall && voiceWindow!=IntPtr.Zero) {
                // A manual stop while away can leave our session flag stale.
                try {
                    if(!IsApp(voiceWindow)) { inCall=false; voiceWindow=IntPtr.Zero; }
                    else ReconcileComposer(voiceWindow);
                } catch(Exception) { ButtonTiming.Write("miss"); }
            }
            ButtonTiming.Write("timeout");
            return;
        }
        backgroundRetry=clock.ElapsedMilliseconds+220;
        if(TryBackgroundStop(voiceWindow)) backgroundUntil=0;
    }
    // Invoke only the original stop control. No focus change, keystrokes,
    // composer access or queued send is permitted in this path.
    bool TryBackgroundStop(IntPtr window) {
        if(test || closing || !online || !inCall || window!=voiceWindow ||
           pendingKey!=0 || !IsApp(window) || IsIconic(window)) return false;
        bool attempted=false;
        long started=clock.ElapsedMilliseconds;
        try {
            if(!CachedPair() && !FindRecordingPair(AutomationElement.FromHandle(window))) return false;
            var stop=cachedStop;
            var invoke=(InvokePattern)stop.GetCurrentPattern(InvokePattern.Pattern);
            int owner;
            GetWindowThreadProcessId(window,out owner);
            if(!OwnsRecording(owner,stop.Current.ProcessId,cachedCancel.Current.ProcessId) ||
               !Connected() || !profile.Exclusive() || !IsApp(window) || !CachedPair()) return false;
            ResetDraft();
            attempted=true;
            invoke.Invoke();
            AfterStop(window);
            ButtonTiming.Write("stop");
            ButtonTiming.Write("background-stop",clock.ElapsedMilliseconds-started);
            return true;
        } catch(Exception) {
            // An Invoke failure can occur after delivery. Do not toggle again.
            ButtonTiming.Write("miss");
            return attempted;
        }
    }
    void AfterStop(IntPtr h) {
        backgroundUntil=0;
        generation++;
        stoppedAt=clock.ElapsedMilliseconds;
        conversionWindow=h;
        conversionUntil=stoppedAt+12000;
        if(recording && sourceEditor!=null) undoUntil=conversionUntil;
        if(undoUntil==0) DropQueue();
        restoreUntil=clock.ElapsedMilliseconds+3000;
        cachedStop=cachedCancel=null; preloadAfter=syncCallAfter=0;
        recording=false; voiceWindow=IntPtr.Zero; inCall=false;
        restartUntil=restoreUntil;
        stopUntil=cancelUntil=0;
        lastPress=clock.ElapsedMilliseconds;
    }
    // Resolve the two recording controls once while the user is speaking.
    void PreloadStop() {
        if(!recording || (cachedStop!=null && cachedCancel!=null) || preloadAfter==0 ||
           cancelUntil!=0 || stopUntil!=0 || clock.ElapsedMilliseconds<preloadAfter) return;
        preloadAfter=clock.ElapsedMilliseconds+300;
        if(ui!=null) { Probe(true); return; }
        try {
            long started=clock.ElapsedMilliseconds;
            if(RecordingButtons(AutomationElement.FromHandle(target)))
                ButtonTiming.Write("stop-cache",clock.ElapsedMilliseconds-started);
        } catch(Exception) { cachedStop=cachedCancel=null; }
    }
    void FinishWhenReady() {
        if(cancelUntil!=0) {
            if(!recording || target!=voiceWindow || clock.ElapsedMilliseconds>=cancelUntil) {
                cancelUntil=0;
                ButtonTiming.Write("timeout");
            } else {
                try { CancelRecording(target,AutomationElement.FromHandle(target)); }
                catch(Exception) { cachedStop=cachedCancel=null; ButtonTiming.Write("error"); }
            }
            return;
        }
        if (stopUntil == 0) return;
        if (clock.ElapsedMilliseconds >= stopUntil || !recording || target!=voiceWindow) {
            stopUntil=0;
            DropQueue();
            ButtonTiming.Write("timeout");
            return;
        }
        try {
            if(RecordingButtons(null)) EndVoice(target,stopKey,cachedStop);
            else if(clock.ElapsedMilliseconds-lastPress>=1000) ReconcileComposer(target);
        } catch (Exception) { stopUntil=0; DropQueue(); }
    }
    // A click on Codex's own stop/cancel button bypasses EndVoice.
    void ReconcileComposer(IntPtr h) {
        if(!recording && voiceWindow!=h) return;
        var add=One(AutomationElement.FromHandle(h),AddFiles,null);
        if(add==null) return;
        var box=TreeWalker.ControlViewWalker.GetParent(add);
        if(box==null || One(box,Dictate,add)==null) return;
        ResetDraft();
        voiceWindow=IntPtr.Zero;
        inCall=false;
        restoreUntil=clock.ElapsedMilliseconds+3000;
        if(target==h) cachedAdd=add;
    }
    long checkComposerAfter;
    void RecoverIdle() {
        if(voiceWindow==IntPtr.Zero || target!=voiceWindow || clock.ElapsedMilliseconds-lastPress<700 ||
           clock.ElapsedMilliseconds<checkComposerAfter) return;
        checkComposerAfter=clock.ElapsedMilliseconds+450;
        try {
            if(cachedStop!=null && !cachedStop.Current.IsOffscreen && cachedStop.Current.IsEnabled &&
               StopDictation.Matches(cachedStop.Current.Name)) return;
        } catch(Exception) { cachedStop=null; }
        try {
            if(recording && probing && clock.ElapsedMilliseconds-lastPress<3000) return;
            if(!RecordingButtons(null)) ReconcileComposer(target);
        } catch(Exception) { cachedAdd=null; }
    }
    bool trackKeys, nextRegistered, previousRegistered;
    internal static int TrackAction(string action) {
        int mapped=Map(action);
        return mapped==ToggleKey || mapped==DeleteKey ? mapped : 0;
    }
    void SetTrackKeys(bool enabled) {
        if(enabled==trackKeys) return;
        trackKeys=enabled;
        var controls=player.SystemMediaTransportControls;
        controls.IsNextEnabled=enabled && TrackAction(profile.PlusAction)!=0;
        controls.IsPreviousEnabled=enabled && TrackAction(profile.MinusAction)!=0;
        if(profile.CenterAction=="off") {
            controls.IsEnabled=controls.IsNextEnabled || controls.IsPreviousEnabled;
            controls.PlaybackStatus=controls.IsEnabled ? MediaPlaybackStatus.Playing : MediaPlaybackStatus.Closed;
        }
        if(enabled) {
            nextRegistered=controls.IsNextEnabled && RegisterHotKey(Handle,NextTrack,0x4000,NextTrack);
            previousRegistered=controls.IsPreviousEnabled && RegisterHotKey(Handle,PreviousTrack,0x4000,PreviousTrack);
        } else {
            if(nextRegistered) UnregisterHotKey(Handle,NextTrack);
            if(previousRegistered) UnregisterHotKey(Handle,PreviousTrack);
            nextRegistered=previousRegistered=false;
        }
    }
    bool DictationSendPending {
        get { return actionUntil!=0 && !waitingForControl && !clearWhenReady; }
    }
    void QueueDictationSend(IntPtr h) {
        if(!profile.AllowSend || sourceEditor==null || editorId==null || initialText==null ||
           pendingKey!=0 || cancelUntil!=0 || !WatchInput(true)) return;
        long now=clock.ElapsedMilliseconds;
        if(undoUntil!=0 && now<undoUntil) undoUntil=Math.Max(undoUntil,conversionUntil);
        actionUntil=now+8000;
        ButtonTiming.Write("queued");
        if(!recording) {
            TrackResult();
        } else if(stopUntil==0) {
            // Start observing user input before stopping. Only the resulting
            // insertion in the original editor may be submitted.
            StopRecording(h,PlayPause,null);
            if(recording && stopUntil==0) DropQueue();
        }
    }
    void StopRecording(IntPtr h,int key,AutomationElement root) {
        long started=clock.ElapsedMilliseconds;
        if(RecordingButtons(root)) {
            ButtonTiming.Write("stop-lookup",clock.ElapsedMilliseconds-started);
            EndVoice(h,key,cachedStop);
        }
        else if(clock.ElapsedMilliseconds-lastPress<1000 || One(root ?? AutomationElement.FromHandle(h),StartingDictation,null)!=null) {
            stopKey=key;
            stopUntil=clock.ElapsedMilliseconds+7000;
            ButtonTiming.Write("pending");
        } else {
            ButtonTiming.Write("miss");
            ReconcileComposer(h);
        }
    }
    void RecordingCommand(IntPtr h,int key) {
        // The headset may send media keys instead of volume steps in hands-free mode.
        // Never turn a delayed notification into a new recording or a draft deletion.
        int action=TrackAction(key==NextTrack ? profile.PlusAction : profile.MinusAction);
        if(action==0 || voiceWindow!=h || !Current(h,PlayPause)) { ButtonTiming.Write("inactive"); return; }
        AutomationElement root=null;
        if(action==ToggleKey && DictationSendPending) return;
        DropQueue();
        if(action==ToggleKey) StopRecording(h,ToggleKey,root);
        else CancelRecording(h,root);
        lastVolume=clock.ElapsedMilliseconds;
        if(key==NextTrack) volumeAfter=lastVolume+GuardMs(action,true);
        else minusAfter=lastVolume+GuardMs(action,true);
    }
    void Press(int key) {
        IntPtr h = GetForegroundWindow();
        long started=clock.ElapsedMilliseconds;
        try {
            if (!Current(h,key)) { ButtonTiming.Write("inactive"); return; }
            if(key==DeleteKey && pendingKey==ToggleKey && voiceWindow==IntPtr.Zero) {
                pendingKey=0;
                ButtonTiming.Write("interrupted");
                return;
            }
            if(DictationSendPending) {
                if(key==PlayPause || key==ToggleKey) return;
                if(!recording && (key==DeleteKey ||
                    (key==PreviousTrack && TrackAction(profile.MinusAction)==DeleteKey))) {
                    DropQueue();
                    minusAfter=Math.Max(minusAfter,clock.ElapsedMilliseconds+GuardMs(DeleteKey,false));
                    ButtonTiming.Write("interrupted");
                    return;
                }
            }
            if(key==NextTrack || key==PreviousTrack) {
                RecordingCommand(h,key);
                return;
            }
            if (key == PlayPause) {
                ForgetCancel();
                if(!profile.AllowSend && !profile.AcceptSuggestion) { ButtonTiming.Write("blocked"); return; }
                if(clearWhenReady) DropQueue();
                if(clock.ElapsedMilliseconds<nextSend) { ButtonTiming.Write("duplicate"); return; }
                if(voiceWindow==h && clock.ElapsedMilliseconds-lastPress>=300 && !probing) {
                    try { if(!Usable(cachedStop,StopDictation)) ReconcileComposer(h); }
                    catch(ElementNotAvailableException) { cachedStop=null; ReconcileComposer(h); }
                }
                if(recording && online) {
                    ReadKeys(true);
                    DispatchKey();
                    if(!recording && undoUntil==0) return; // A simultaneous cancel won.
                }
                if(recording || (undoUntil!=0 && transcript==null)) {
                    if(!recording || (online && voiceWindow==h)) QueueDictationSend(h);
                    return;
                }
                HandleCenter(h,null,false);
                return;
            }
            if (key != ToggleKey && key != DeleteKey && key != F8) return;
            if (key == F8 && clock.ElapsedMilliseconds-lastPress < 350) return;
            DropQueue();
            AutomationElement root=null;
            if (key==DeleteKey) {
                if(voiceWindow==h) CancelRecording(h,root);
                else if(profile.AllowClear && !recording && voiceWindow==IntPtr.Zero) {
                    if(undoUntil!=0 && transcript==null) {
                        if(sourceEditor==null || !WatchInput(true)) return;
                        clearWhenReady=true;
                        actionUntil=clock.ElapsedMilliseconds+8000;
                        TrackResult();
                    } else ClearComposer(h,root,false);
                }
                return;
            }
            if(voiceWindow==h && (recording || RecordingButtons(root))) {
                StopRecording(h,key,root);
                return;
            }
            var anchor=Composer(root);
            AutomationElement button=null;
            if (anchor!=null) {
                var box=TreeWalker.ControlViewWalker.GetParent(anchor);
                if(box!=null) button=One(box,Dictate,anchor);
            } else if (key!=ToggleKey || !pendingStartOnly) {
                // A stale stop button belongs to the last recording. Retry the start below.
                root=AutomationElement.FromHandle(h);
                button=One(root,StopDictation,null);
                if(button!=null && One(root,CancelDictation,button)==null) return;
            }
            if (button == null) {
                // Codex can replace the toolbar while returning from Cancel.
                // Do not spend every retry checking the same obsolete anchor.
                if(anchor!=null && cachedAdd!=null && clock.ElapsedMilliseconds>=nextRootProbe) {
                    cachedAdd=composerBox=null;
                    nextRootProbe=clock.ElapsedMilliseconds+450;
                    Probe(false);
                }
                if (key == ToggleKey && !recording && pendingWindow==h &&
                    clock.ElapsedMilliseconds < activateUntil) pendingKey=key;
                ButtonTiming.Write(pendingKey==key ? "retry" : "miss");
                return;
            }
            if (StopDictation.Matches(button.Current.Name)) {
                EndVoice(h,key,button);
                return;
            }
            if (!Dictate.Matches(button.Current.Name)) return;
            ResetDraft();
            composerBox=TreeWalker.ControlViewWalker.GetParent(anchor);
            conversionUntil=0;
            try {
                var edit=Editor(anchor);
                if (edit != null) { editorId=Identity(edit); initialText=Value(edit); sourceEditor=edit; }
            } catch (Exception) { ResetDraft(); } // A missing editor disables queued sending.
            stereoBeforeMic=stereo==null ? -1 : stereo.Last;
            restoreUntil=restartUntil=0;
            recording=Click(h,key,button,Dictate);
            voiceWindow=recording?h:IntPtr.Zero;
            inCall=recording;
            if(recording) {
                preloadAfter=clock.ElapsedMilliseconds+100;
                if(profile.SyncCall && profile.HandsFree!="") syncCallAfter=clock.ElapsedMilliseconds+320;
            }
            lastPress=clock.ElapsedMilliseconds;
        } catch (Exception) {
            ButtonTiming.Write("error");
            ResetDraft();
            if (!test) icon.ShowBalloonTip(2000,profile.Name,"Check the microphone button in the Codex composer.",ToolTipIcon.Warning);
        } finally {
            ButtonTiming.Write(key==PlayPause ? "center" : key==ToggleKey ? "plus" :
                key==DeleteKey ? "minus" : key==F8 ? "f8" : key==NextTrack ? "next" : "previous",
                clock.ElapsedMilliseconds-started);
        }
    }
    protected override void WndProc(ref Message m) {
        if(m.Msg==0x00ff && watchingInput && !interrupted && InterruptsWait(m.LParam))
            interrupted=true;
        if (m.Msg == 0x8011) {
            // VolumeNotice already posts to the UI thread. Avoid a second queue round trip.
            if(!closing && !refreshing) Refresh(null,EventArgs.Empty);
            return;
        }
        if (m.Msg == 0x10) { Application.Exit(); return; }
        if (m.Msg == 0x312) {
            int key = m.WParam.ToInt32();
            if (verify) Console.WriteLine(DateTime.Now.ToString("HH:mm:ss.fff")+" key "+key);
            if(key==PlayPause) CenterButton();
            else if(!closing && (key==F8 || (trackKeys && (key==NextTrack || key==PreviousTrack)))) Press(key);
        } else base.WndProc(ref m);
    }
    Windows.Media.Control.GlobalSystemMediaTransportControlsSessionManager sessions;
    readonly string ownSession = System.IO.Path.GetFileName(Application.ExecutablePath);
    long checkOwnerAfter;
    async void WatchTransport() {
        try {
            var manager=await Windows.Media.Control.GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
            if(closing) return;
            sessions=manager;
            sessions.CurrentSessionChanged+=TransportChanged;
        } catch(Exception) { } // Foreground activation still works without session access.
    }
    void TransportChanged(Windows.Media.Control.GlobalSystemMediaTransportControlsSessionManager manager,
                          Windows.Media.Control.CurrentSessionChangedEventArgs args) {
        if(!closing) ui.Post(_ => { if(!closing && media) KeepTransport(); },null);
    }
    async void KeepTransport() {
        // Another player can take the media button after the window was activated.
        if(profile.CenterAction=="off" || !media || sessions==null || clock.ElapsedMilliseconds<checkOwnerAfter) return;
        checkOwnerAfter=clock.ElapsedMilliseconds+120;
        try {
            var current=sessions.GetCurrentSession();
            if(current!=null && string.Equals(current.SourceAppUserModelId,ownSession,StringComparison.OrdinalIgnoreCase)) return;
            if(!Current(target,PlayPause)) return;
            var controls=player.SystemMediaTransportControls;
            // Windows coalesces back-to-back state changes. Publish them separately.
            checkOwnerAfter=clock.ElapsedMilliseconds+400;
            controls.PlaybackStatus=MediaPlaybackStatus.Paused;
            await System.Threading.Tasks.Task.Delay(45);
            if(!closing && media) {
                controls.IsEnabled=true;
                controls.PlaybackStatus=MediaPlaybackStatus.Playing;
            }
        } catch(Exception) { checkOwnerAfter=clock.ElapsedMilliseconds+3000; }
    }
    bool refreshing;
    void Refresh(object sender, EventArgs args) {
        if(refreshing || closing) return;
        refreshing=true;
        try { RefreshCore(); }
        finally { refreshing=false; }
    }
    void RefreshCore() {
        if((actionUntil!=0 && clock.ElapsedMilliseconds>=actionUntil) || interrupted) {
            ButtonTiming.Write(interrupted ? "interrupted" : "timeout");
            DropQueue();
        }
        bool connected=UpdateDevice();
        ReadKeys(connected);
        IntPtr h = GetForegroundWindow();
        if (h != lastForeground) {
            if(recording || (undoUntil!=0 && transcript==null)) ButtonTiming.Write("focus-change");
            ResetForFocus();
            target = IsApp(h) ? h : IntPtr.Zero;
            lastForeground=h;
            WatchLayout(target);
            warmAfter=clock.ElapsedMilliseconds+80;
        } else if(pendingKey==0) TrackResult();
        bool active = target != IntPtr.Zero;
        if (active && !keyboard) keyboard = RegisterHotKey(Handle, F8, 0x4000, F8);
        if (!active && keyboard) { UnregisterHotKey(Handle,F8); keyboard = false; }
        bool enable = active && connected;
        if (enable != media) {
            media = enable;
            if (!enable) ResetForFocus();

            var controls = player.SystemMediaTransportControls;
            // Hold the transport while ChatGPT is foreground, including after a send.
            // Otherwise a repeated Play/Pause can be delivered to the browser.
            if (enable && profile.CenterAction!="off") centerKey=RegisterHotKey(Handle,PlayPause,0x4000,PlayPause);
            else if (centerKey) { UnregisterHotKey(Handle,PlayPause); centerKey=false; }
            controls.IsEnabled = enable && profile.CenterAction!="off";
            controls.PlaybackStatus = controls.IsEnabled ? MediaPlaybackStatus.Playing : MediaPlaybackStatus.Closed;
        }
        DispatchKey();
        FinishBackgroundStop();
        FinishWhenReady();
        PreloadStop();
        RecoverIdle();
        WarmComposer();
        // Keep the hands-free Previous signal available to cancel until dispatch.
        SetTrackKeys(media && !test && (voiceWindow==target || DictationSendPending));
        if(profile.CenterAction!="off") KeepTransport();
        if (profile.CenterAction!="off" && sessions==null && media && undoUntil!=0 && !claimedDraft) {
            // Reclaim the session once if a web player started after the window was activated.
            var controls=player.SystemMediaTransportControls;
            controls.PlaybackStatus=MediaPlaybackStatus.Paused;
            controls.PlaybackStatus=MediaPlaybackStatus.Playing;
            claimedDraft=true;
        }
        if(undoUntil==0) claimedDraft=false;
        icon.Text=profile.Name+" · "+(!connected ? "Headset unavailable" :
            active ? "Codex active" : "Waiting for Codex");
    }
    bool showSettings;
    HeadsetControl(bool dry) {
        test = dry;
        CreateHandle(new CreateParams { Caption = "Y3ChatGPTVoice" });
        ui = new WindowsFormsSynchronizationContext();
        player.CommandManager.IsEnabled = false;
        var controls = player.SystemMediaTransportControls;
        controls.IsEnabled = false;
        controls.IsNextEnabled = controls.IsPreviousEnabled = false;
        controls.IsPlayEnabled = controls.IsPauseEnabled = profile.CenterAction!="off";
        controls.DisplayUpdater.Type = MediaPlaybackType.Music;
        controls.DisplayUpdater.MusicProperties.Title = profile.Name+" · AI Headset Remote";
        controls.DisplayUpdater.Update();
        controls.ButtonPressed += (s,e) => {
            if (verify) Console.WriteLine(DateTime.Now.ToString("HH:mm:ss.fff")+" SMTC "+e.Button);
            if (e.Button == SystemMediaTransportControlsButton.Play || e.Button == SystemMediaTransportControlsButton.Pause)
                ui.Post(_ => CenterButton(),null);
            else if(e.Button==SystemMediaTransportControlsButton.Next || e.Button==SystemMediaTransportControlsButton.Previous) {
                int key=e.Button==SystemMediaTransportControlsButton.Next ? NextTrack : PreviousTrack;
                ui.Post(_ => { if(trackKeys && !closing) Press(key); },null);
            }
        };
        icon.Icon = SystemIcons.Information;
        maintain=profile.KeepAlive;
        var keep = new MenuItem("Keep Bluetooth connected") { Checked = maintain };
        keep.Click += (s,e) => { maintain = !maintain; keep.Checked = maintain; };
        var settings=new MenuItem("Settings...", (s,e) => {
            if(recording || voiceWindow!=IntPtr.Zero || actionUntil!=0) {
                icon.ShowBalloonTip(2500,"AI Headset Remote","Finish dictation first.",ToolTipIcon.Info);
                return;
            }
            showSettings=true;
            Application.ExitThread();
        });
        icon.ContextMenu = new ContextMenu(new [] { settings, keep, new MenuItem("Quit", (s,e) => Application.ExitThread()) });
        if (!dry) {
            WatchTransport();
            new Thread(KeepLink) { IsBackground=true }.Start();
        }
        icon.Visible = !dry;
        timer.Tick += Refresh;
        Refresh(null,null);
        timer.Start();
    }
    public void Dispose() {
        closing = true;
        WatchLayout(IntPtr.Zero);
        DropQueue();
        if(sessions!=null) sessions.CurrentSessionChanged-=TransportChanged;
        timer.Dispose();
        SetTrackKeys(false);
        stereo.Dispose(); handsFree.Dispose();
        UnregisterHotKey(Handle,F8);
        if (centerKey) UnregisterHotKey(Handle,PlayPause);
        player.SystemMediaTransportControls.IsEnabled = false;
        player.Dispose();
        icon.Visible = false;
        icon.Dispose();
        DestroyHandle();
    }
    static bool Configure(string local) {
        using(var form=new SetupForm(profile)) {
            while(form.ShowDialog()==DialogResult.OK) {
                var next=form.Result;
                bool old=profile!=null && profile.AutoStart;
                bool changed=old!=next.AutoStart;
                try {
                    if(changed) changed=CodexStartup.Set(next.AutoStart);
                    try { next.Save(local); }
                    catch {
                        if(changed) CodexStartup.Set(old);
                        throw;
                    }
                    profile=next;
                    return true;
                } catch(Exception ex) {
                    MessageBox.Show("Could not save settings. Extract to a writable folder and check startup permissions.\n"+ex.Message,
                        "AI Headset Remote",MessageBoxButtons.OK,MessageBoxIcon.Warning);
                }
            }
        }
        return profile!=null;
    }
    internal static bool ShowDuplicateNotice(string[] args) {
        return args.Length==0 || (args.Length==1 && args[0]=="--settings");
    }
    [STAThread] static void Main(string[] args) {
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        bool first;
        using (var guard = new Mutex(true,@"Local\Y3ChatGPTVoice",out first)) {
            bool settings=args.Length==1 && args[0]=="--settings";
            if(!first) {
                if(ShowDuplicateNotice(args)) MessageBox.Show(
                    "AI Headset Remote is already running.\n\nOpen Settings from its system tray icon. To use this copy, quit the running version first (including Y3Voice), then open this file again.",
                    "AI Headset Remote",MessageBoxButtons.OK,MessageBoxIcon.Information);
                return;
            }
            verify = args.Length == 1 && args[0] == "--verify";
            bool dry = args.Length == 1 && args[0]=="--test";
            string folder=AppDomain.CurrentDomain.BaseDirectory;
            ButtonTiming.Enable(folder);
            string local=System.IO.Path.Combine(folder,"headsets.local.xml");
            try {
                if(System.IO.File.Exists(local)) profile=HeadsetProfile.Load(local);
                else if(dry) profile=HeadsetProfile.Load(System.IO.Path.Combine(folder,"headsets.xml"));
            } catch(Exception) {
                MessageBox.Show("Invalid local settings. Select your headset again.","AI Headset Remote");
            }
            for(;;) {
                if((settings || profile==null) && !Configure(local)) return;
                using (var app = new HeadsetControl(dry)) {
                    if(dry) app.Check(); else Application.Run();
                    if(!app.showSettings) return;
                }
                settings=true;
            }
        }
    }
}
