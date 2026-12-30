using System;
using System.Collections.Generic;
using System.IO;
using System.Xml;

static class Tests {
    static void Check(bool condition, string name) {
        if(!condition) throw new Exception(name);
        Console.WriteLine("PASS "+name);
    }
    static void Main(string[] args) {
        Check(HeadsetControl.ShowDuplicateNotice(new string[0]) &&
              HeadsetControl.ShowDuplicateNotice(new[]{"--settings"}) &&
              !HeadsetControl.ShowDuplicateNotice(new[]{"--startup"}) &&
              !HeadsetControl.ShowDuplicateNotice(new[]{"--test"}),"duplicate notice only on manual launches");
        const string en="Add files and more", ko="파일 등 추가";
        Check(HeadsetControl.AddFiles.Matches(en) && HeadsetControl.AddFiles.Matches(ko) &&
              HeadsetControl.Dictate.ForRow(en)=="Dictate" && HeadsetControl.Dictate.ForRow(ko)=="음성 입력",
              "English and Korean composer anchors and start buttons");
        Check(HeadsetControl.StopDictation.Matches("Stop dictation") &&
              HeadsetControl.StopDictation.Matches("음성 입력 중지") &&
              HeadsetControl.CancelDictation.ForRow("Stop dictation")=="Cancel dictation" &&
              HeadsetControl.CancelDictation.ForRow("음성 입력 중지")=="받아쓰기 취소" &&
              HeadsetControl.StartingDictation.Matches("Starting dictation; click to cancel") &&
              HeadsetControl.StartingDictation.Matches("받아쓰기 시작 중, 클릭하여 취소"),
              "English and Korean recording controls");
        Check(HeadsetControl.SubmitAction(en,"Send")==HeadsetControl.Send &&
              HeadsetControl.SubmitAction(en,"Steer")==HeadsetControl.Steer &&
              HeadsetControl.SubmitAction(en,"Send message")==HeadsetControl.SendMessage &&
              HeadsetControl.SubmitAction(ko,"보내기")==HeadsetControl.Send &&
              HeadsetControl.SubmitAction(ko,"현재 작업 조정")==HeadsetControl.Steer &&
              HeadsetControl.SubmitAction(ko,"메시지 보내기")==HeadsetControl.SendMessage,
              "submit labels match the composer language");
        Check(HeadsetControl.SubmitAction(en,"보내기")==null && HeadsetControl.SubmitAction(ko,"Send")==null &&
              HeadsetControl.SubmitAction(en,"Send feedback")==null && HeadsetControl.SubmitAction(en,"send")==null &&
              HeadsetControl.SubmitAction("unrecognized","Send")==null && HeadsetControl.SubmitAction("Stop dictation","Send")==null &&
              !HeadsetControl.Dictate.Matches("Stop dictation"),"reject mixed, partial and unknown button names");
        Check(HeadsetControl.GuardMs(175,false)<150 && HeadsetControl.GuardMs(175,false)>=80 &&
              HeadsetControl.GuardMs(175,true)>HeadsetControl.GuardMs(175,false) &&
              HeadsetControl.GuardMs(174,true)>=200 && HeadsetControl.GuardMs(179,false)>=300,
              "separate guards for fast stop, restart, cancel and submission");
        Check(HeadsetControl.IsInsertion("", "hello") &&
              HeadsetControl.IsInsertion("old text","old new text") &&
              !HeadsetControl.IsInsertion("draft","draft") &&
              !HeadsetControl.IsInsertion("draft","draft \n") &&
              !HeadsetControl.IsInsertion("draft","other text") &&
              !HeadsetControl.IsInsertion(null,"other text"),
              "queued dictation sends require a real insertion in the original draft");
        Check(!HeadsetControl.MergedRestart(0,.4f,.533f,.533f,.463f,.063f),
              "a filtered restore cannot restart dictation");
        Check(HeadsetControl.MergedRestart(174,.4f,.533f,.533f,.463f,.063f) &&
              !HeadsetControl.MergedRestart(174,.4f,.533f,.533f,.4f,.063f) &&
              !HeadsetControl.MergedRestart(174,.4f,.533f,.533f,.337f,.063f) &&
              !HeadsetControl.MergedRestart(174,.4f,.6f,.533f,.463f,.063f) &&
              !HeadsetControl.MergedRestart(174,.4f,.533f,.533f,.463f,0f),
              "only infer a measured plus combined with volume restoration");
        Check(HeadsetControl.BlockTab(false,true,1) && HeadsetControl.BlockTab(true,false,0) &&
              !HeadsetControl.BlockTab(false,true,0) && !HeadsetControl.BlockTab(false,false,12000),
              "never accept suggestions during conversion or from a queued send");
        Check(!HeadsetControl.RetryLink(1499,0) && HeadsetControl.RetryLink(1500,0) &&
            !HeadsetControl.RetryLink(6400,1) && HeadsetControl.RetryLink(6500,1) &&
            HeadsetControl.RetryLink(16000,2) && !HeadsetControl.RetryLink(18000,3) &&
            !HeadsetControl.RetryLink(30000,2),"bounded, spaced headset recovery");
        var win=new System.IntPtr(42);
        Check(HeadsetControl.AcceptProbe(1,1,win,win,true,true) &&
            !HeadsetControl.AcceptProbe(1,2,win,win,true,true) &&
            !HeadsetControl.AcceptProbe(1,1,win,System.IntPtr.Zero,false,false) &&
            !HeadsetControl.AcceptProbe(1,1,win,win,true,false),"discard late UI probes across focus and dictation changes");
        Check(HeadsetControl.SameDraft("1","1","draft","draft") &&
              !HeadsetControl.SameDraft("1","2","draft","draft") &&
              !HeadsetControl.SameDraft("1","1","draft","edit") &&
              !HeadsetControl.SameDraft(null,null,"same","same") &&
              !HeadsetControl.SameDraft("1","1","",""),"never carry a delayed minus to another draft");
        Check(HeadsetControl.OwnsRecording(42,42,42) &&
              !HeadsetControl.OwnsRecording(0,0,0) &&
              !HeadsetControl.OwnsRecording(42,43,42) &&
              !HeadsetControl.OwnsRecording(42,42,43),"background stop must belong to the original window process");
        var tab=HeadsetControl.TabPair();
        Check(System.Runtime.InteropServices.Marshal.SizeOf(typeof(HeadsetControl.KeyInput))==(IntPtr.Size==8 ? 40 : 28) &&
              tab.Length==2 && tab[0].type==1 && tab[1].type==1 &&
              tab[0].data.keyboard.key==9 && tab[1].data.keyboard.key==9 &&
              tab[0].data.keyboard.flags==0 && tab[1].data.keyboard.flags==2,"one native Tab press and release, correct INPUT layout");
        var p=HeadsetProfile.Load(args[0]);
        Check(p.Name=="Y3" && p.KeepAlive && p.Recenter && p.SyncCall,"explicit Y3 default");
        Check(!p.AllowSend && !p.AllowClear && p.AcceptSuggestion && !p.AutoStart,"destructive actions opt in");
        Check(p.PlusAction=="toggle" && p.MinusAction=="cancel" && p.CenterAction=="center","default bindings");
        Check(HeadsetProfile.CallBaseline(1f)<0.8f && HeadsetProfile.CallBaseline(0.6f)<0.6f &&
              HeadsetProfile.CallBaseline(0f)>0.2f,"call baseline leaves volume headroom");
        Check(p.Direction(8f/127,false)==1 && p.Direction(-1f/15,true)==-1,"standard taps");
        Check(p.Direction(0.1259831f,true)==1 && p.Direction(0.1259831f,false)==0,"coalesced stop during recording");
        Check(p.Direction(-0.1259831f,true)==-1 && p.Direction(-0.1259831f,false)==0,"coalesced cancel during recording only");
        Check(p.Direction(-.3f,true)==0 && p.Direction(.3f,true)==0,"ignore jumps");
        Check(!HeadsetControl.Interrupts(0,0) && HeadsetControl.Interrupts(0,1) &&
              HeadsetControl.Interrupts(0,0x400) && HeadsetControl.Interrupts(1,0),
              "only pointer movement leaves a queued action intact");
        Check(!HeadsetProfile.HeadsetEndpoint("HDAUDIO",1) && !HeadsetProfile.HeadsetEndpoint("ROOT",4) &&
              !HeadsetProfile.HeadsetEndpoint("USB",1) && HeadsetProfile.HeadsetEndpoint("BTHHFENUM",5) &&
              HeadsetProfile.HeadsetEndpoint("USB",3),"speaker and built-in endpoints rejected");
        Check(HeadsetControl.TrackAction("off")==0 && HeadsetControl.TrackAction("toggle")==175 &&
              HeadsetControl.TrackAction("cancel")==174 && HeadsetControl.TrackAction("center")==0,
              "independent track fallback never sends");
        Check(HeadsetControl.Map("off")==0 && HeadsetControl.Map("center")==179,"center remapping");
        var devices=new Dictionary<string,string>{{"a","Y3"},{"b","Y30"}};
        Check(HeadsetProfile.Match(devices,"Y3")=="a" && HeadsetProfile.Match(devices,"Y")==null,"exact device name");
        devices.Add("c","Y3");
        Check(HeadsetProfile.Match(devices,"Y3")==null && HeadsetProfile.Match(devices,"{c}")=="c","ambiguous device rejected");
        p.StereoId="a"; p.HandsFreeId="b"; p.CaptureId="mic";
        Check(!p.Conflicts("Render","a","BTHENUM",3) && !p.Conflicts("Render","pc","HDAUDIO",1),"own endpoint and PC speakers");
        Check(p.Conflicts("Render","other","BTHENUM",1) && p.Conflicts("Capture","other","USB",5),"competing headset blocks control");
        string file=Path.GetTempFileName();
        try {
            p.AllowSend=true; p.AcceptSuggestion=false; p.MinusAction="off";
            p.Save(file);
            var local=HeadsetProfile.Load(file);
            Check(local.AllowSend && !local.AllowClear && !local.AcceptSuggestion && local.MinusAction=="off" &&
                local.Capture==p.Capture && local.Stereo==p.Stereo && local.MinStep==p.MinStep,"local profile round trip");
            var doc=new XmlDocument();
            doc.Load(file);
            ((XmlElement)doc.SelectSingleNode("//headset")).SetAttribute("plusAction","invalid");
            doc.Save(file);
            try { HeadsetProfile.Load(file); throw new Exception("invalid binding accepted"); }
            catch(InvalidDataException) { Check(true,"invalid binding rejected"); }
            doc.Load(args[0]);
            doc.DocumentElement.SetAttribute("active","Example USB");
            doc.Save(file);
            var usb=HeadsetProfile.Load(file);
            Check(!usb.KeepAlive && !usb.Recenter && !usb.SyncCall && usb.HandsFree=="" && usb.Direction(.02f,false)==1 && usb.Direction(.066f,false)==0,"single endpoint profile");
            doc.DocumentElement.SetAttribute("active","missing");
            doc.Save(file);
            try { HeadsetProfile.Load(file); throw new Exception("unexpected default"); }
            catch(InvalidDataException) { Check(true,"no fallback to another headset"); }
        } finally { File.Delete(file); }
        if(args.Length>1 && args[1]=="--probe") {
            var active=HeadsetProfile.Load(args[0]);
            Check(active.Resolve() && HeadsetProfile.Active(active.CaptureId) && active.Exclusive(),"selected headset active and exclusive");
        }
    }
}
