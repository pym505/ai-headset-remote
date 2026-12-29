using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Xml;
using Microsoft.Win32;

sealed class HeadsetProfile {
    public string Name, Capture, Stereo, HandsFree;
    public bool KeepAlive, Recenter, SyncCall;
    public float MinStep, MaxStep;
    public static HeadsetProfile Load(string path) {
        var doc=new XmlDocument { XmlResolver=null };
        using(var reader=XmlReader.Create(path,new XmlReaderSettings { DtdProcessing=DtdProcessing.Prohibit }))
            doc.Load(reader);
        var root=doc.DocumentElement;
        string active=root.GetAttribute("active").Trim();
        var names=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        HeadsetProfile selected=null;
        foreach(XmlElement e in root.SelectNodes("headset")) {
            var p=new HeadsetProfile {
                Name=e.GetAttribute("name").Trim(), Capture=e.GetAttribute("capture").Trim(),
                Stereo=e.GetAttribute("stereo").Trim(), HandsFree=e.GetAttribute("handsFree").Trim(),
                KeepAlive=Flag(e,"keepAlive"), Recenter=Flag(e,"recenter"), SyncCall=Flag(e,"syncCall"),
                MinStep=Step(e,"minStep",0.052f), MaxStep=Step(e,"maxStep",0.081f)
            };
            if(p.Name=="" || p.Name.Length>30 || !names.Add(p.Name) || p.Capture=="" ||
                p.Stereo=="" || (p.HandsFree!="" && Equal(p.HandsFree,p.Stereo)) ||
                !(p.MinStep>0 && p.MinStep<=p.MaxStep && p.MaxStep<=1) ||
                (e.HasAttribute("input") && e.GetAttribute("input")!="endpoint"))
                throw new InvalidDataException("헤드셋 설정을 확인하세요. "+p.Name);
            if(Equal(p.Name,active)) selected=p;
        }
        if(selected==null) throw new InvalidDataException("active에 지정한 헤드셋이 없습니다.");
        return selected;
    }
    static bool Flag(XmlElement e,string key) {
        return e.HasAttribute(key) && bool.Parse(e.GetAttribute(key));
    }
    static float Step(XmlElement e,string key,float fallback) {
        return e.HasAttribute(key)?float.Parse(e.GetAttribute(key),CultureInfo.InvariantCulture):fallback;
    }
    static bool Equal(string a,string b) {
        return String.Equals(a,b,StringComparison.OrdinalIgnoreCase);
    }
    // Use absolute HFP steps. Leave room on both sides and avoid a no-op write.
    internal static float CallBaseline(float current) {
        return current>0.50f ? 6/15f : 8/15f;
    }
    public int Direction(float delta, bool stopping) {
        float magnitude=Math.Abs(delta);
        // Two same-direction changes can arrive in the same Windows notification during a call.
        if(stopping && magnitude>=2*MinStep && magnitude<=2*MaxStep) return Math.Sign(delta);
        if(magnitude<MinStep || magnitude>MaxStep) return 0;
        return Math.Sign(delta);
    }
    const string Audio=@"SOFTWARE\Microsoft\Windows\CurrentVersion\MMDevices\Audio\";
    const string DeviceName="{b3f8fa53-0004-438e-9003-51a46e139bfc},6";
    public static bool Active(string id) {
        if(id==null) return false;
        return (int)(Registry.GetValue(@"HKEY_LOCAL_MACHINE\"+Audio+@"Capture\{"+id+"}","DeviceState",0)??0)==1;
    }
    public static string Match(IEnumerable<KeyValuePair<string,string>> devices,string expected) {
        string result=null;
        foreach(var item in devices) {
            if(!Equal(item.Value,expected) && !Equal(item.Key,expected.Trim('{','}'))) continue;
            if(result!=null) return null; // Never guess between identical devices.
            result=item.Key;
        }
        return result;
    }
    static IEnumerable<KeyValuePair<string,string>> Devices(string flow) {
        using(var root=Registry.LocalMachine.OpenSubKey(Audio+flow)) {
            if(root==null) yield break;
            foreach(string id in root.GetSubKeyNames()) {
                using(var dev=root.OpenSubKey(id)) {
                    if(dev==null || (int)dev.GetValue("DeviceState",0)!=1) continue;
                    using(var props=dev.OpenSubKey("Properties")) {
                        if(props==null) continue;
                        yield return new KeyValuePair<string,string>(id.Trim('{','}'),props.GetValue(DeviceName,"").ToString());
                    }
                }
            }
        }
    }
    public string CaptureId, StereoId, HandsFreeId;
    // Media transport reports Play/Pause without an originating hardware ID.
    // Refuse to arm it while another exposed headset could have sent the press.
    internal bool Conflicts(string flow,string id,string bus,int form) {
        if(flow=="Render" ? id==StereoId || id==HandsFreeId : id==CaptureId) return false;
        return form==3 || form==5 || bus.StartsWith("BTH",StringComparison.OrdinalIgnoreCase) ||
               bus.IndexOf("bluetooth",StringComparison.OrdinalIgnoreCase)>=0;
    }
    public bool Exclusive() {
        try {
            foreach(var flow in new[]{"Render","Capture"}) {
                using(var root=Registry.LocalMachine.OpenSubKey(Audio+flow)) {
                    if(root==null) return false;
                    foreach(string id in root.GetSubKeyNames()) {
                        using(var dev=root.OpenSubKey(id)) {
                            if(dev==null || (int)dev.GetValue("DeviceState",0)!=1) continue;
                            using(var props=dev.OpenSubKey("Properties")) {
                                if(props==null) return false;
                                string bus=props.GetValue("{a45c254e-df1c-4efd-8020-67d146a850e0},24","").ToString();
                                int form=(int)props.GetValue("{1da5d803-d492-4edd-8c23-e0c0ffee7f0e},0",-1);
                                if(Conflicts(flow,id.Trim('{','}'),bus,form)) return false;
                            }
                        }
                    }
                }
            }
            return true;
        } catch(IOException) { return false; }
          catch(UnauthorizedAccessException) { return false; }
    }
    public bool Resolve() {
        CaptureId=Match(Devices("Capture"),Capture);
        if(CaptureId==null) return false;
        var outputs=new List<KeyValuePair<string,string>>(Devices("Render"));
        StereoId=Match(outputs,Stereo);
        HandsFreeId=HandsFree=="" ? null : Match(outputs,HandsFree);
        return StereoId!=null && (HandsFree=="" || HandsFreeId!=null) && StereoId!=HandsFreeId;
    }
}
