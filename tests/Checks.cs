using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;
using ThisBit;

class Checks {
    static int checks;
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern IntPtr SendMessage(IntPtr window,int message,IntPtr wParam,IntPtr lParam);

    static int FrameHit(Form window,Point screen) {
        int packed=(screen.X & 0xffff) | (screen.Y << 16);
        return SendMessage(window.Handle,0x84,IntPtr.Zero,new IntPtr(packed)).ToInt32();
    }
    static void CheckWindowFrame(SettingsWindow window) {
        var top=window.PointToScreen(Point.Empty);
        var origin=new Point(top.X-window.Left,top.Y-window.Top);
        int width=window.ClientSize.Width,height=window.ClientSize.Height;
        var outline=window.Region;
        Check(outline!=null && !outline.IsVisible(origin) &&
            !outline.IsVisible(origin.X+width-1,origin.Y) && !outline.IsVisible(origin.X,origin.Y+height-1) &&
            !outline.IsVisible(origin.X+width-1,origin.Y+height-1) &&
            outline.IsVisible(origin.X+45,origin.Y) && !outline.IsVisible(origin.X+45,origin.Y-1),
            "all four corners are clipped and the outline begins on the first client row");
        Check(FrameHit(window,new Point(top.X+240,top.Y+20))==2,"integrated header uses native caption dragging");
        Check(FrameHit(window,new Point(top.X+240,top.Y+1))==12 &&
            FrameHit(window,new Point(top.X+2,top.Y+height/2))==10 &&
            FrameHit(window,new Point(top.X+width/2,top.Y+height-2))==15,"visible top, side and bottom resize handles");
        var maximize=(Button)window.Controls.Find("窗口最大化",true).Single();
        var normal=window.Bounds;
        maximize.PerformClick();Application.DoEvents();
        Check(window.Region==null && window.WindowState==FormWindowState.Maximized && maximize.AccessibleName=="还原" &&
            System.Windows.Forms.Screen.FromControl(window).WorkingArea.Contains(window.RectangleToScreen(window.ClientRectangle)),
            "maximize fits the monitor working area");
        maximize.PerformClick();Application.DoEvents();
        Check(window.Region!=null && window.WindowState==FormWindowState.Normal && window.Bounds==normal,"restore keeps the original bounds and rounded outline");
        var header=window.PointToScreen(new Point(240,20));
        var position=new IntPtr((header.X & 0xffff) | (header.Y << 16));
        SendMessage(window.Handle,0xa3,new IntPtr(2),position);Application.DoEvents();
        Check(window.WindowState==FormWindowState.Maximized,"double-clicking the header maximizes");
        maximize.PerformClick();Application.DoEvents();
        ((Button)window.Controls.Find("窗口最小化",true).Single()).PerformClick();Application.DoEvents();
        Check(window.WindowState==FormWindowState.Minimized,"integrated minimize button");
        window.WindowState=FormWindowState.Normal;Application.DoEvents();
    }
    static void CheckWorkspacePages(string sample) {
        using(var settings=new SettingsWindow(new Settings(),null,true)) {
            settings.Show();Application.DoEvents();
            var address=settings.Controls.Find("SpeechBaseUrl",true).Single();
            var section=(Button)settings.Controls.Find("Page录制",true).Single();
            Check(address.Visible,"missing key opens transcription settings");
            section.PerformClick();
            Check(!address.Visible && settings.Controls.Find("ShortcutValue",true).Single().Visible,"settings navigation swaps fields");
            ((Button)settings.Controls.Find("Page转写服务",true).Single()).PerformClick();
            Check(address.Visible,"return to service settings");
            CheckWindowFrame(settings);
            ((Button)settings.Controls.Find("窗口关闭",true).Single()).PerformClick();
            Check(!settings.Visible,"settings caption close dismisses the window");
        }
        string other=Path.Combine(sample,"history-test");
        Directory.CreateDirectory(other);
        string first=Path.Combine(other,"20240101-older"),second=Path.Combine(other,"20240201-newer");
        Directory.CreateDirectory(first);Directory.CreateDirectory(second);
        new Session().Save(first);new Session().Save(second);
        File.WriteAllText(Path.Combine(first,"feedback.md"),"- [00:00] Older feedback");
        File.WriteAllBytes(Path.Combine(second,"recording.mp4"),new byte[0]);
        string opened=null,processed=null;
        using(var host=new Form())using(var view=new HistoryView(p=>opened=p,p=>processed=p)) {
            host.Controls.Add(view);view.Dock=DockStyle.Fill;host.Show();view.Reload(other);Application.DoEvents();
            var list=(ListView)view.Controls.Find("SessionList",true).Single();
            Check(list.Items.Count==2 && (string)list.Items[0].Tag==second,"history includes old and pending recordings in date order");
            ((Button)view.Controls.Find("RetrySelected",true).Single()).PerformClick();
            list.Items[1].Selected=true;Application.DoEvents();
            ((Button)view.Controls.Find("PreviewSelected",true).Single()).PerformClick();
            Check(processed==second && opened==first,"history actions target the selected session");
        }
    }
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern bool PostMessage(IntPtr window,int message,IntPtr key,IntPtr data);
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern void keybd_event(byte key,byte scan,uint flags,UIntPtr extra);
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern IntPtr GetForegroundWindow();
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern uint GetWindowThreadProcessId(IntPtr h,IntPtr pid);
    [System.Runtime.InteropServices.DllImport("kernel32.dll")]
    static extern uint GetCurrentThreadId();
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern bool AttachThreadInput(uint a,uint b,bool attach);
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern bool SetForegroundWindow(IntPtr h);

    sealed class HotkeyProbe : Form {
        public int Hits;
        public void FocusForInput() {
            uint current=GetCurrentThreadId(), active=GetWindowThreadProcessId(GetForegroundWindow(),IntPtr.Zero);
            bool attached=active!=current && AttachThreadInput(current,active,true);
            try { SetForegroundWindow(Handle); Activate(); }
            finally { if(attached)AttachThreadInput(current,active,false); }
            Application.DoEvents();
        }
        protected override void WndProc(ref Message m) {
            if(m.Msg==0x0312) Hits++;
            base.WndProc(ref m);
        }
        public void Press(Keys key,bool release) {
            if(GetForegroundWindow()!=Handle)throw new Exception("Test window lost focus before "+key+(release?" up":" down")+"; active form="+(ActiveForm==null?"none":ActiveForm.Text));
            uint flags=key==Keys.RControlKey ? 1u : 0u;
            keybd_event((byte)key,0,flags|(release?2u:0u),UIntPtr.Zero);
            for(int i=0;i<5;i++){Application.DoEvents();System.Threading.Thread.Sleep(5);}
        }
    }
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern uint GetClipboardSequenceNumber();
    static void WaitFor(Func<bool> ready,string description) {
        var timer=Stopwatch.StartNew();
        while(!ready()){
            if(timer.ElapsedMilliseconds>12000)throw new Exception("Timed out: "+description);
            Application.DoEvents();System.Threading.Thread.Sleep(15);
        }
    }
    static CapturePopup Popup(string title) {
        return Application.OpenForms.OfType<CapturePopup>().FirstOrDefault(p=>p.Text==title);
    }
    static void CheckProcessingControl() {
        var settings=new System.Web.Script.Serialization.JavaScriptSerializer().Deserialize<Settings>("{}");
        Check(settings.ConfirmAfterSeconds==60 && !settings.NeedsConfirmation(60,0,false)
            && settings.NeedsConfirmation(60.01,0,false),"legacy settings prompt only above sixty seconds");
        settings.ConfirmAfterSeconds=15;
        Check(settings.NeedsConfirmation(16,1,false) && !settings.NeedsConfirmation(16,1,true)
            && !settings.NeedsConfirmation(16,2,false),"custom threshold applies only when model work is needed");
        int sent=0;
        var control=new ProcessingControl();
        var pending=new TaskCompletionSource<int>();
        var first=control.Dispatch(()=>{sent++;return pending.Task;});
        control.Pause();control.Pause();
        var queued=control.Dispatch(()=>Task.FromResult(System.Threading.Interlocked.Increment(ref sent)));
        var retry=control.Dispatch(()=>Task.FromResult(System.Threading.Interlocked.Increment(ref sent)));
        pending.SetResult(1);
        Check(first.Result==1 && sent==1 && !queued.IsCompleted && !retry.IsCompleted,"pause allows in-flight completion and holds queued requests");
        control.Resume();control.Resume();
        Check(Task.WaitAll(new Task[]{queued,retry},3000) && sent==3,"resume dispatches each waiting request exactly once");
    }
    static void CheckMediaRetention(){
        var settings=new System.Web.Script.Serialization.JavaScriptSerializer().Deserialize<Settings>("{}");
        Check(settings.VideoRetentionDays==7 && settings.ScreenshotRetentionDays==30,"existing settings acquire independent media retention defaults");
        settings.Root=Path.Combine(Path.GetTempPath(),"ThisBit-Retention-"+Guid.NewGuid().ToString("N"));
        string dir=Path.Combine(settings.Root,"20260101-120000-abcdef");
        string batch=Path.Combine(dir,"frames-a123456789");
        Directory.CreateDirectory(batch);
        var now=new DateTime(2026,11,29,0,0,0,DateTimeKind.Utc);
        Func<string,int,string> make=(relative,days)=>{
            string file=Path.Combine(dir,relative);File.WriteAllText(file,"fixture");
            File.SetLastWriteTimeUtc(file,now.AddDays(-days));return file;
        };
        string video=make("recording.mp4",7),audio=make("speech.tmp.wav",6);
        string frame=make(@"frames-a123456789\frame-001.png",30),fresh=make(@"frames-a123456789\frame-002.png",29);
        string edited=make("edit-"+new string('a',32)+".png",31);
        string personal=make(@"frames-a123456789\my-notes.png",90),loose=make("personal.png",90);
        string transcript=make("transcript.json",90);
        var session=new Session{State="ready"};
        session.Notes.Add(new Note{Text="keep my words",Frames=new List<Frame>{new Frame{File=Path.Combine(Path.GetFileName(batch),"frame-001.png")}}});
        Feedback.Save(dir,session);
        string savedFeedback=File.ReadAllText(Path.Combine(dir,"feedback.md"));
        string unknown=Path.Combine(settings.Root,"other");
        Directory.CreateDirectory(unknown);new Session().Save(unknown);
        string other=Path.Combine(unknown,"recording.mp4");File.Copy(video,other);
        var due=MediaRetention.FindDue(settings,now);
        Check(due.Count==3 && due.Contains(frame) && due.Contains(video) && due.Contains(edited),"scan selects only expired app-owned media at each threshold");
        settings.VideoRetentionDays=0;
        Check(!MediaRetention.RemoveExpired(settings,video,now) && !MediaRetention.FindDue(settings,now).Contains(video),"zero disables a class including queued deletions");
        File.SetLastWriteTimeUtc(edited,now);
        Check(!MediaRetention.RemoveExpired(settings,edited,now),"recheck preserves media updated after scanning");
        settings.VideoRetentionDays=7;
        Check(MediaRetention.RemoveExpired(settings,video,now) && MediaRetention.RemoveExpired(settings,frame,now),"eligible source video and frame expire");
        Check(!MediaRetention.RemoveExpired(settings,other,now) && File.Exists(other) && File.Exists(personal) && File.Exists(loose)
            && File.Exists(audio) && File.Exists(fresh) && File.Exists(edited),"custom files, unowned directories, and newer media survive");
        Check(File.ReadAllText(Path.Combine(dir,"feedback.md"))==savedFeedback && File.Exists(transcript) && Session.Load(dir).Notes[0].Text=="keep my words",
            "cleanup preserves saved text and session history");
        var data=MainWindow.ClipboardData(dir,session);
        Check(data.GetText().Contains("keep my words") && !data.GetText().Contains(frame) && !data.GetText().Contains(video),
            "copying again omits expired attachments and preserves narration");
        using(var preview=new Preview(dir)){preview.Show();Application.DoEvents();preview.Close();}
        session.Output=1;Check(MainWindow.ClipboardData(dir,session).GetFileDropList().Count==0,"no dead video attachment in video-and-text mode");
        Check(MediaRetention.FindDue(settings,now).Count==0,"second cleanup is idempotent");
    }
    static void CheckCostGuard() {
        string root=Path.Combine(Path.GetTempPath(),"ThisBit-Guard-"+Guid.NewGuid().ToString("N"));
        string dir=Path.Combine(root,"take");Directory.CreateDirectory(dir);
        string video=Path.Combine(dir,"recording.mp4");
        Media.Run("-loglevel error -f lavfi -i color=s=160x120:r=10 -f lavfi -i sine=frequency=320 -t 2 -c:v libx264 -threads 1 -c:a aac "+Media.Quote(video));
        new Session{State="recorded",Output=1}.Save(dir);
        using(var mock=new Mock(true)){
            var settings=new Settings{Root=root,Output=1,Delivery=1,ConfirmAfterSeconds=1,Hotkey="F23",BaseUrl=mock.Url,Secret=Files.Protect("test-only")};
            using(var window=new MainWindow(settings,null,null)){
                window.Show();
                var retry=(Button)window.Controls.Find("ReprocessRecording",true).Single();
                var home=(Button)window.Controls.Find("ToggleRecording",true).Single();
                retry.PerformClick();WaitFor(()=>Popup("长录像待确认")!=null,"long recording confirmation");
                Check(mock.Requests==0 && !File.Exists(Path.Combine(dir,"speech.tmp.wav")),"long recording awaits consent before extraction or upload");
                ((Button)Popup("长录像待确认").Controls["仅保存录像"]).PerformClick();
                WaitFor(()=>retry.Enabled && Popup("已保留录像，未开始分析")!=null,"save only");
                Check(mock.Requests==0 && File.Exists(video) && !File.Exists(Path.Combine(dir,"feedback.md")),"declining preserves the video without sending requests");
                retry.PerformClick();WaitFor(()=>Popup("长录像待确认")!=null,"fresh confirmation on retry");
                ((Button)Popup("长录像待确认").Controls["开始分析"]).PerformClick();
                WaitFor(()=>Popup("处理录像")!=null,"processing controls");
                var button=(Button)Popup("处理录像").Controls["暂停处理"];
                button.PerformClick();
                Check(home.Text=="继续处理" && button.Text==home.Text,"popup pause synchronizes the main window");
                string old=Path.Combine(root,"20260101-120001-abc123");
                Directory.CreateDirectory(old);new Session{State="recorded"}.Save(old);
                string oldVideo=Path.Combine(old,"recording.mp4");File.WriteAllText(oldVideo,"expired");
                File.SetLastWriteTimeUtc(oldVideo,DateTime.UtcNow.AddDays(-8));
                window.CleanExpiredMedia().GetAwaiter().GetResult();
                Check(File.Exists(oldVideo),"scheduled cleanup defers while a job is paused");
                using(var dismiss=new System.Windows.Forms.Timer{Interval=25}){
                    dismiss.Tick+=delegate{
                        var preview=Application.OpenForms.OfType<Preview>().FirstOrDefault();
                        if(preview!=null){dismiss.Stop();preview.DialogResult=DialogResult.Cancel;preview.Close();}
                    };
                    dismiss.Start();home.PerformClick();
                    Check(button.Text=="暂停处理","resume from the main window updates the popup");
                    WaitFor(()=>Popup("反馈已保存")!=null,"approved handoff");
                }
                Check(mock.Requests==1 && Session.Load(dir).State=="ready","approved analysis completes via loopback with one upload");
                Popup("反馈已保存").Close();
                var cleanup=window.CleanExpiredMedia();
                WaitFor(()=>cleanup.IsCompleted,"idle cleanup pass");cleanup.GetAwaiter().GetResult();
                Check(!File.Exists(oldVideo) && File.Exists(video),"idle scheduler cleans old unprocessed media and preserves the current recording");
            }
        }
    }
    static void CheckCaptureWorkflow() {
        var root=Path.Combine(Path.GetTempPath(),"ThisBit-Cancel-"+Guid.NewGuid().ToString("N"));
        var previous=Path.Combine(root,"previous");Directory.CreateDirectory(previous);
        new Session{State="ready",Output=2}.Save(previous);
        var settings=new Settings{Root=root,Hotkey="F21",Output=2,Delivery=1};
        int captures=0;
        using(var gate=new System.Threading.ManualResetEventSlim(false))
        using(var window=new MainWindow(settings,()=>{gate.Wait();return new List<string>{"fixture"};},(file,mic,log)=>{
            captures++;
            return Media.Start("-y -loglevel error -re -f lavfi -i color=green:s=160x120:r=15 -f lavfi -i sine=frequency=350 "+
                "-t 20 -c:v libx264 -preset ultrafast -g 10 -threads 1 -pix_fmt yuv420p -c:a aac -flush_packets 1 -movflags +frag_keyframe+empty_moov "+Media.Quote(file),log);
        }))
        using(var probe=new HotkeyProbe()) {
            window.Show();probe.Show();probe.FocusForInput();
            uint clipboard=GetClipboardSequenceNumber();
            var record=(Button)window.Controls.Find("ToggleRecording",true).Single();
            record.PerformClick();WaitFor(()=>Popup("正在连接麦克风…")!=null,"connection popup");probe.FocusForInput();
            probe.Press(Keys.Escape,false);probe.Press(Keys.Escape,true);gate.Set();
            WaitFor(()=>Popup("已取消本次录制")!=null && record.Enabled,"cancel during startup");
            Check(captures==0 && Directory.GetDirectories(root).Length==1,"Esc during startup cancels before capture");
            for(int take=0;take<3;take++){
                // Start via the global hotkey from the same foreground window each time.
                probe.FocusForInput();probe.Press(Keys.F21,false);probe.Press(Keys.F21,true);
                WaitFor(()=>Popup("正在录制")!=null,"recording pill");var pill=Popup("正在录制");
                Check(GetForegroundWindow()==probe.Handle,"recording pill preserves foreground focus");
                if(take==0){Check(pill.Controls.Find("取消录制 (Esc)",true).Length==1,"Esc registered for the active take");probe.Press(Keys.Escape,false);probe.Press(Keys.Escape,true);}
                else if(take==1)((Button)pill.Controls.Find("取消录制 (Esc)",true).Single()).PerformClick();
                else {
                    WaitFor(()=>Directory.GetFiles(root,"recording.mp4",SearchOption.AllDirectories)
                        .Any(f=>new FileInfo(f).Length>100),"synthetic recording");
                    using(var closePreview=new System.Windows.Forms.Timer{Interval=100}){
                        closePreview.Tick+=delegate{
                            var preview=Application.OpenForms.OfType<Preview>().FirstOrDefault();
                            if(preview!=null){closePreview.Stop();preview.DialogResult=DialogResult.Cancel;preview.Close();}
                        };
                        closePreview.Start();((Button)pill.Controls.Find("完成录制",true).Single()).PerformClick();
                        WaitFor(()=>Popup("反馈已保存")!=null,"result card");
                    }
                    var result=Popup("反馈已保存");
                    Check(result.Controls.Find("预览结果",true).Length==1 && result.Controls.Find("复制给 agent",true).Length==1,
                        "finished recording offers preview and copy on the result card");
                    ((Button)result.Controls.Find("关闭提示",true).Single()).PerformClick();
                    Check(Popup("反馈已保存")==null && Directory.GetFiles(root,"feedback.md",SearchOption.AllDirectories).Length==1,
                        "dismissing the card preserves the completed handoff");
                    break;
                }
                WaitFor(()=>Popup("已取消本次录制")!=null && record.Enabled,"discard completed");
                Check(Directory.GetDirectories(root).SequenceEqual(new[]{previous}) && clipboard==GetClipboardSequenceNumber(),
                    "discard preserves prior session and clipboard");
                Check(Desktop.RegisterHotKey(probe.Handle,8,0x4000,(uint)Keys.Escape),"Esc is available again when idle");
                Desktop.UnregisterHotKey(probe.Handle,8);
            }
        }
    }
    static void CheckLiveSingleKeys() {
        using(var probe=new HotkeyProbe()) {
            probe.Show();probe.Activate();Application.DoEvents();
            try {
                foreach(var pair in new Dictionary<string,Keys>{{"X",Keys.X},{"7",Keys.D7},{"RightCtrl",Keys.RControlKey},{"LeftShift",Keys.LShiftKey}}) {
                    using(var settings=new SettingsWindow(new Settings(),next=>{
                        Check(Desktop.Bind(probe.Handle,next.Hotkey,()=>probe.Hits++),"bind saved single "+next.Hotkey);
                    })) {
                        settings.Show(probe);
                        ((ComboBox)settings.Controls.Find("ShortcutValue",true).Single()).Text=pair.Key;
                        ((Button)settings.Controls.Find("SaveSettings",true).Single()).PerformClick();
                        Check(settings.Result.Hotkey==pair.Key,"save single "+pair.Key);
                    }
                    probe.FocusForInput();probe.Hits=0;
                    probe.Press(pair.Value,false);probe.Press(pair.Value,false);probe.Press(pair.Value,true);
                    Check(probe.Hits==1,"one global toggle per press including repeat: "+pair.Key);
                    if(pair.Value==Keys.RControlKey || pair.Value==Keys.LShiftKey) {
                        probe.Press(pair.Value,false);probe.Press(Keys.F23,false);probe.Press(Keys.F23,true);probe.Press(pair.Value,true);
                        Check(probe.Hits==1,"using modifier in a chord does not trigger: "+pair.Key);
                    }
                    Desktop.Unbind(probe.Handle);
                }
            } finally { Desktop.Unbind(probe.Handle); }
        }
    }

    static void CaptureSingle(Button capture,ComboBox entry,Keys vk,int data,string expected) {
        capture.PerformClick();
        PostMessage(capture.Handle,0x100,(IntPtr)vk,(IntPtr)data);
        PostMessage(capture.Handle,0x101,(IntPtr)vk,(IntPtr)data);
        Application.DoEvents();
        Check(entry.Text==expected,"single key capture: "+expected);
    }

    static void CheckShortcutEditor() {
        using(var hotkeyOwner=new Form())
        using(var window=new SettingsWindow(new Settings(), next=>{
            Check(Desktop.Bind(hotkeyOwner.Handle,next.Hotkey,delegate{}),"saved shortcut registers with Windows");
        })) {
            string file=Path.Combine(Path.GetTempPath(),"ThisBit-shortcut-"+Guid.NewGuid().ToString("N")+".json");
            try {
                window.ShowInTaskbar=false;
                window.Show();
                var entry=(ComboBox)window.Controls.Find("ShortcutValue",true).Single();
                var capture=(Button)window.Controls.Find("RecordShortcut",true).Single();
                entry.SelectedItem="Ctrl+Shift+F8";
                Check(entry.Text=="Ctrl+Shift+F8","choose a hotkey from the dropdown");
                capture.PerformClick();
                PostMessage(capture.Handle,0x100,(IntPtr)Keys.F23,IntPtr.Zero);
                PostMessage(capture.Handle,0x101,(IntPtr)Keys.F23,IntPtr.Zero);
                Application.DoEvents();
                Check(entry.Text=="F23","capture function key in the actual settings window");
                capture.PerformClick();
                PostMessage(capture.Handle,0x104,(IntPtr)Keys.Menu,(IntPtr)(1<<24));
                PostMessage(capture.Handle,0x105,(IntPtr)Keys.Menu,(IntPtr)(1<<24));
                Application.DoEvents();
                Check(entry.Text=="RightAlt","capture standalone right Alt on release");
                CaptureSingle(capture,entry,Keys.X,0,"X");
                CaptureSingle(capture,entry,Keys.D7,0,"7");
                CaptureSingle(capture,entry,Keys.Space,0,"Space");
                CaptureSingle(capture,entry,Keys.ControlKey,0,"LeftCtrl");
                CaptureSingle(capture,entry,Keys.ControlKey,1<<24,"RightCtrl");
                CaptureSingle(capture,entry,Keys.Menu,0,"LeftAlt");
                CaptureSingle(capture,entry,Keys.ShiftKey,0x2a<<16,"LeftShift");
                CaptureSingle(capture,entry,Keys.ShiftKey,0x36<<16,"RightShift");
                ((NumericUpDown)window.Controls.Find("VideoRetentionDays",true).Single()).Value=0;
                ((ComboBox)window.Controls.Find("HomeLayout",true).Single()).SelectedIndex=1;
                ((TextBox)window.Controls.Find("AgentPrompt",true).Single()).Text="先核对截图。";
                ((NumericUpDown)window.Controls.Find("ScreenshotRetentionDays",true).Single()).Value=18;
                entry.Text=" ctrl + alt + 1 ";
                ((Button)window.Controls.Find("SaveSettings",true).Single()).PerformClick();
                var expected=Keys.Control|Keys.Alt|Keys.D1;
                Check((Keys)new KeysConverter().ConvertFromInvariantString(window.Result.Hotkey)==expected,"type and save a custom chord");
                Files.Write(file,window.Result);
                using(var reopened=new SettingsWindow(Files.Read<Settings>(file))) {
                    var restored=(ComboBox)reopened.Controls.Find("ShortcutValue",true).Single();
                    Check(restored.Text==window.Result.Hotkey,"saved shortcut survives settings reload");
                    Check(((ComboBox)reopened.Controls.Find("HomeLayout",true).Single()).SelectedIndex==1 &&
                        ((TextBox)reopened.Controls.Find("AgentPrompt",true).Single()).Text=="先核对截图。","personalization and custom handoff prompt survive restart");
                    Check(((NumericUpDown)reopened.Controls.Find("VideoRetentionDays",true).Single()).Value==0 &&
                        ((NumericUpDown)reopened.Controls.Find("ScreenshotRetentionDays",true).Single()).Value==18,"storage settings survive save and reload");
                }
            } finally { Desktop.Unbind(hotkeyOwner.Handle); File.Delete(file); }
        }
    }
    static void Check(bool ok,string name) {if(!ok)throw new Exception(name);checks++;Console.WriteLine("PASS "+name);}
    static void CheckOneGo(string dir){
        var take=Session.Load(dir);
        var gesture=new List<Pointer>();
        for(int i=0;i<=40;i++){
            double angle=2*Math.PI*i/40;
            gesture.Add(new Pointer{T=.04*i,X=.47+.07*Math.Cos(angle),Y=.55+.09*Math.Sin(angle)});
        }
        var part=new Segment{Start=0,End=1.6};
        var frame=Feedback.Select(part,gesture,new List<double>(),4).Single(f=>f.Trail!=null);
        Check(frame.Trail.Count>=30 && Math.Abs(frame.Trail[0].X-frame.X)<.001,"freehand loop retains the sampled path");
        var drag=gesture.Take(9).Select((p,i)=>new Pointer{T=.04*i,X=.2+i*.012,Y=.3,Down=true}).ToList();
        Check(PointerTrail.Find(drag,part,new List<double>(),4)!=null,"pressed straight drag is retained");
        foreach(var p in drag)p.Down=false;
        Check(PointerTrail.Find(drag,part,new List<double>(),4)==null,"fast travel between controls is omitted");
        var split=PointerTrail.Find(gesture,part,new List<double>{.80},4);
        Check(split!=null && (split.Last().T<.80 || split.First().T>=.80),"gesture stops at a scene boundary");
        var ring=new Frame{Time=frame.Time,X=frame.X,Y=frame.Y,Mark=true};
        Media.RenderMany(Path.Combine(dir,"recording.mp4"),new List<Frame>{frame,ring},dir,4);
        Check(frame.File!=ring.File,"frame deduplication preserves different marks on the same pixels");
        using(var img=new Bitmap(Path.Combine(dir,frame.File))){
            var p=frame.Trail[10];var color=img.GetPixel((int)Math.Round(p.X*(img.Width-1)),(int)Math.Round(p.Y*(img.Height-1)));
            Check(color.R>160 && color.G<90,"real PNG shows the trajectory away from the endpoint");
        }
        string custom="先读文字。\n只在必要时回看。";
        Check(MainWindow.ClipboardData(dir,take,custom).GetText().Contains(custom) && take.Format(dir,custom).Contains(custom) &&
            take.AgentBrief(dir).Contains("请避免从头播放整段视频"),"custom header and video fallback reach both handoff formats");
        var meter=new Settings{Model="usage fixture",BaseUrl="https://example.invalid/path"};
        Parallel.For(0,6,i=>UsageLedger.Record(meter,"{\"usage\":{\"prompt_tokens\":7,\"completion_tokens\":3,\"total_tokens\":10}}"));
        UsageLedger.Record(meter,"{\"usage\":{\"input_tokens\":5,\"output_tokens\":2}}");
        UsageLedger.Record(meter,"{\"usage\":{\"type\":\"duration\",\"seconds\":5}}");
        var row=UsageLedger.Read().Single(r=>r.Model==meter.Model);
        Check(row.Requests==8 && row.WithTotal==7 && row.Input==47 && row.Output==20 && row.Total==67,
            "usage aggregation survives concurrent writes and separates unreported token counts");
        string root=Path.Combine(dir,"home-fixture"),sample=Path.Combine(root,"20260101-121314-abcdef");
        Directory.CreateDirectory(sample);File.Copy(Path.Combine(dir,frame.File),Path.Combine(sample,"marked.png"));
        frame.File="marked.png";var session=new Session{State="ready",Duration=4};
        session.Notes.Add(new Note{Start=0,End=1.6,Text="展开主题菜单后，保存按钮被挡住了。",Frames=new List<Frame>{frame}});Feedback.Save(sample,session);
        foreach(bool first in new[]{false,true}){
            using(var window=new MainWindow(new Settings{Root=root,InsightsFirst=first,Hotkey="F23"},null,null)){
                window.Show();Application.DoEvents();
                var copy=window.Controls.Find("CopyHandoff",true).Single();var edit=window.Controls.Find("EditHandoff",true).Single();
                var insight=window.Controls.Find("ModelUsage",true).Single();
                Check(copy.Visible && copy.Enabled && edit.Visible && edit.Enabled &&
                    (insight.PointToScreen(Point.Empty).Y<copy.PointToScreen(Point.Empty).Y)==first,"both handoff actions available in layout "+(first?"B":"A"));
                Snapshot(window,first?"insights":"workbench");
                if(!first)CheckSettingsLayers(window);
                foreach(float factor in new[]{1f,1.25f,1.2f}){
                    if(factor!=1)window.Scale(new SizeF(factor,factor));window.PerformLayout();Application.DoEvents();
                    Check(window.RectangleToScreen(window.ClientRectangle).Contains(copy.RectangleToScreen(copy.ClientRectangle)) &&
                        window.RectangleToScreen(window.ClientRectangle).Contains(edit.RectangleToScreen(edit.ClientRectangle)),"handoff buttons fit scaled window");
                }
            }
        }
        using(var guide=new WelcomeWindow("RightAlt")){guide.Show();Application.DoEvents();Check(guide.Controls.Find("FinishGuide",true).Single().Visible,"offline first-use guide includes an embedded example");Snapshot(guide,"welcome");}
        using(var settings=new SettingsWindow(new Settings{Root=root})){
            settings.Show();((Button)settings.Controls.Find("Page个性化",true).Single()).PerformClick();Application.DoEvents();
            Snapshot(settings,"settings");
        }
    }
    static void CheckSettingsLayers(Form home){
        for(int i=0;i<2;i++){
            bool separated=false;
            using(var settings=new SettingsWindow(new Settings()))
            using(var tick=new System.Windows.Forms.Timer{Interval=200}){
                tick.Tick+=delegate{
                    tick.Stop();
                    var shade=settings.Owner;
                    separated=shade!=null && shade.Name=="SettingsBackdrop" && shade.Owner==home &&
                        shade.Bounds==home.Bounds && shade.Visible && shade.Opacity<.5 && shade.Opacity>.2 &&
                        settings.Visible && home.Bounds.Contains(settings.Bounds);
                    var folder=Environment.GetEnvironmentVariable("ONEGO_TEST_SCREENS");
                    if(i==0 && separated && !String.IsNullOrEmpty(folder)){
                        var box=home.RectangleToScreen(home.ClientRectangle);
                        using(var bitmap=new Bitmap(box.Width,box.Height)){
                            using(var g=Graphics.FromImage(bitmap))g.CopyFromScreen(box.Location,Point.Empty,box.Size);
                            bitmap.Save(Path.Combine(folder,"settings-layer.png"),System.Drawing.Imaging.ImageFormat.Png);
                        }
                    }
                    settings.Close();
                };
                tick.Start();settings.ShowOver(home);
            }
            Check(separated && home.Enabled && home.OwnedForms.All(f=>f.Name!="SettingsBackdrop"),
                "settings opens above an owner-sized dimmer and releases it on close");
        }
    }
    static void Snapshot(Form window,string name){
        var folder=Environment.GetEnvironmentVariable("ONEGO_TEST_SCREENS");if(String.IsNullOrEmpty(folder))return;
        Directory.CreateDirectory(folder);
        using(var image=new Bitmap(window.Width,window.Height)){window.DrawToBitmap(image,new Rectangle(Point.Empty,window.Size));image.Save(Path.Combine(folder,name+".png"),System.Drawing.Imaging.ImageFormat.Png);}
    }
    static void Dwell(List<Pointer> p,double start,double end,double x,double y) {
        for(int i=0;start+i*.05<=end;i++)p.Add(new Pointer{T=start+i*.05,X=x,Y=y});
    }
    static void Screen(string path,bool expanded) {
        using(var b=new Bitmap(832,480))
        using(var g=Graphics.FromImage(b))
        using(var title=new Font("Segoe UI",21,FontStyle.Bold))
        using(var small=new Font("Segoe UI",13))
        using(var bold=new Font("Segoe UI",13,FontStyle.Bold))
        using(var dark=new SolidBrush(Color.FromArgb(31,50,55)))
        using(var green=new SolidBrush(Color.FromArgb(9,98,84))) {
            g.Clear(Color.FromArgb(246,247,243));g.FillRectangle(dark,0,0,175,480);
            g.DrawString("STUDIO",bold,Brushes.White,22,28);g.DrawString("Workspace",small,Brushes.White,22,110);
            g.DrawString("Settings",small,Brushes.White,22,155);g.DrawString("Appearance",title,dark,214,60);
            g.DrawString("Color theme",bold,dark,218,150);g.FillRectangle(Brushes.White,220,190,300,48);
            g.DrawRectangle(Pens.Gray,220,190,300,48);g.DrawString("System default      v",small,dark,240,200);
            g.FillRectangle(green,220,267,180,48);g.DrawString("Save changes",bold,Brushes.White,241,277);
            if(expanded){g.FillRectangle(Brushes.White,220,238,300,91);g.DrawRectangle(Pens.Gray,220,238,300,91);
                g.DrawString("Light",small,dark,239,248);g.DrawString("Dark",small,dark,239,286);}
            b.Save(path,System.Drawing.Imaging.ImageFormat.Png);
        }
    }
    // A loopback multipart fixture exercises the same HTTP path as a configured speech service.
    sealed class Mock : IDisposable {
        TcpListener listener=new TcpListener(IPAddress.Loopback,0);
        public string Url; public int Requests; public string Error; public Task Worker;
        readonly bool timed, rejectKey, anonymous;
        public Mock(bool withTimestamps=false,bool rejectKey=false,bool anonymous=false) {
            timed=withTimestamps;
            this.rejectKey=rejectKey; this.anonymous=anonymous;
            listener.Start();Url="http://127.0.0.1:"+((IPEndPoint)listener.LocalEndpoint).Port+"/v1";
            Worker=Task.Run((Action)Serve);
        }
        void Serve() {
            try {
                while(true) using(var client=listener.AcceptTcpClient()) using(var stream=client.GetStream()){
                    var bytes=new List<byte>();while(bytes.Count<16384) {
                        int one=stream.ReadByte();if(one<0)throw new IOException();bytes.Add((byte)one);
                        int n=bytes.Count;if(n>=4 && bytes[n-4]==13 && bytes[n-3]==10 && bytes[n-2]==13 && bytes[n-1]==10)break;
                    }
                    string headers=Encoding.ASCII.GetString(bytes.ToArray());
                    if(!headers.StartsWith("POST /v1/audio/transcriptions ") || (anonymous ? headers.Contains("Authorization:") : !headers.Contains("Bearer test-only")))throw new Exception("Invalid request route or authorization");
                    int length=int.Parse(headers.Split(new[]{"\r\n"},StringSplitOptions.None).Single(h=>h.StartsWith("Content-Length:",StringComparison.OrdinalIgnoreCase)).Split(':')[1]);
                    if(headers.IndexOf("100-continue",StringComparison.OrdinalIgnoreCase)>=0){var cont=Encoding.ASCII.GetBytes("HTTP/1.1 100 Continue\r\n\r\n");stream.Write(cont,0,cont.Length);}
                    var body=new byte[length];for(int i=0;i<length;){int n=stream.Read(body,i,length-i);if(n==0)throw new IOException();i+=n;}
                    string payload=Encoding.ASCII.GetString(body);
                    if(!payload.Contains("RIFF") || !payload.Contains("speech.wav"))throw new Exception("Missing audio");
                    int index=++Requests;
                    string json=index==1 ? "{\"error\":\"unsupported response_format\"}" : (index==2 ? "{\"text\":\"Opening this theme menu hides Save.\"}" : "{\"text\":\"Keep Save visible.\"}");
                    if(timed)json="{\"text\":\"open menu\",\"segments\":[{\"start\":0.1,\"end\":0.3,\"text\":\"open menu\"}],\"usage\":{\"input_tokens\":16,\"output_tokens\":4,\"total_tokens\":20}}";
                    var content=Encoding.UTF8.GetBytes(json);
                    var head=Encoding.ASCII.GetBytes("HTTP/1.1 "+(rejectKey?"401 Unauthorized":(!timed && index==1?"400 Bad Request":"200 OK"))+"\r\nConnection: close\r\nContent-Type: application/json\r\nContent-Length: "+content.Length+"\r\n\r\n");
                    stream.Write(head,0,head.Length);stream.Write(content,0,content.Length);
                }
            }catch(SocketException){}catch(Exception e){Error=e.Message;}
        }
        public void Dispose(){listener.Stop();Worker.Wait(2000);}
    }
    static void WaterPipeBenchmark(string fixture) {
        string dir=Path.Combine(Path.GetTempPath(),"ThisBit-batch-check-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        string video=Path.Combine(dir,"recording.mp4");
        try{
            Media.Run("-v error -stream_loop -1 -i "+Media.Quote(fixture)+" -t 36 -c copy "+Media.Quote(video));
            var session=new Session{Duration=Media.Duration(video)};
            var parts=new List<AudioPart>();
            for(int i=0;i<18;i++){
                parts.Add(new AudioPart{Start=i*2,End=i*2+1,Wave=new byte[32044]});
                session.Pointer.Add(new Pointer{T=i*2+.5,X=.3,Y=.5,Click=true});
            }
            var selected=WaterPipe.SelectFrames(parts,session);
            var batches=WaterPipe.Batches(parts,selected);
            int oldFrames=0,calls=0;
            var timer=Stopwatch.StartNew();
            foreach(var part in parts){
                foreach(var frame in selected[part]){
                    string png=Path.Combine(dir,"old.png");
                    Media.Render(video,frame,png,session.Duration);
                    using(var bitmap=new Bitmap(png))using(var jpeg=new MemoryStream())bitmap.Save(jpeg,System.Drawing.Imaging.ImageFormat.Jpeg);
                    oldFrames++;
                }
                System.Threading.Thread.Sleep(150);
            }
            long oldMs=timer.ElapsedMilliseconds;timer.Restart();
            Func<List<AudioPart>,Task<Segment[]>> analyze=batch=>WaterPipe.AnalyzeBatch(batch,video,session.Duration,selected,async (wave,images,prompt)=>{
                System.Threading.Interlocked.Increment(ref calls);
                if(!images.Any() || wave.Length<32044)throw new Exception("Missing media");
                await Task.Delay(150).ConfigureAwait(false);
                var reversed=Enumerable.Range(1,batch.Count).Reverse().Select(i=>new {id=i,transcript="text "+i,observation="frame"});
                return new System.Web.Script.Serialization.JavaScriptSerializer().Serialize(new {segments=reversed});
            });
            var rows=WaterPipe.RunBatches(batches,video,s=>{},analyze).GetAwaiter().GetResult();
            long newMs=timer.ElapsedMilliseconds;
            Check(rows.Select(r=>r.Start).SequenceEqual(parts.Select(p=>p.Start)) && calls==batches.Count && calls<parts.Count,
                "batched analysis preserves all source time boundaries when replies arrive out of order");
            WaterPipe.RunBatches(batches,video,s=>{},analyze).GetAwaiter().GetResult();
            Check(calls==batches.Count,"completed batches resume without another request");
            File.Delete(Path.Combine(dir,WaterPipe.Checkpoint));
            try{
                WaterPipe.RunBatches(batches,video,s=>{},batch=>{
                    if(batch==batches.Last())throw new IOException("simulated interruption");
                    return Task.FromResult(batch.Select(p=>new Segment{Start=p.Start,End=p.End,Text="completed"}).ToArray());
                }).GetAwaiter().GetResult();
                throw new Exception("Expected interruption");
            }catch(IOException e){if(e.Message!="simulated interruption")throw;}
            int retried=0;
            var resumed=WaterPipe.RunBatches(batches,video,s=>{},batch=>{
                System.Threading.Interlocked.Increment(ref retried);
                return Task.FromResult(batch.Select(p=>new Segment{Start=p.Start,End=p.End,Text="resumed"}).ToArray());
            }).GetAwaiter().GetResult();
            Check(retried==1 && resumed.Count==parts.Count,"retry after partial failure requests only the missing batch");
            try{WaterPipe.Decode("{\"segments\":[]}",parts);throw new Exception("Incomplete replies must fail");}
            catch(InvalidDataException){Check(true,"incomplete model replies cannot silently drop feedback");}
            Console.WriteLine("Synthetic 36s; mock API 150ms/request; old_ms={0} new_ms={1} old_requests={2} new_requests={3} old_frame_processes={4} new_frame_processes={5}",
                oldMs,newMs,parts.Count,batches.Count,oldFrames,batches.Count);
        }finally{Directory.Delete(dir,true);}
    }
    [STAThread] static int Main(string[] args) {
        UsageLedger.LedgerPath=Path.Combine(Path.GetTempPath(),"OneGo-usage-"+Guid.NewGuid().ToString("N"),"usage.json");
        try {
            if(args.Length==2 && args[0]=="--waterpipe-benchmark"){WaterPipeBenchmark(args[1]);return 0;}
            if(args.Contains("--live-hotkeys")) { CheckLiveSingleKeys(); return 0; }
            if(args.Contains("--capture-workflow") || args.Contains("--cost-guard")) {
                Exception failure=null;
                EventHandler run=null;run=delegate{
                    Application.Idle-=run;
                    try{if(args.Contains("--cost-guard"))CheckCostGuard();else CheckCaptureWorkflow();}catch(Exception e){failure=e;}finally{Application.ExitThread();}
                };
                Application.Idle+=run;Application.Run();if(failure!=null)throw failure;
                return 0;
            }
            CheckProcessingControl();
            CheckMediaRetention();
            try {
                Speech.Check(new Settings()).GetAwaiter().GetResult();
                throw new Exception("Expected a local missing-key error");
            } catch(InvalidOperationException e){Check(e.Message==Speech.MissingKeyMessage,"OpenAI missing key caught before upload");}
            using(var local=new Mock(true,false,true)) {
                Speech.Check(new Settings{BaseUrl=local.Url}).GetAwaiter().GetResult();
                Check(local.Requests==1,"keyless local transcription provider remains supported");
            }
            using(var denied=new Mock(true,true)) {
                try {
                    Speech.Check(new Settings{BaseUrl=denied.Url,Secret=Files.Protect("test-only")}).GetAwaiter().GetResult();
                    throw new Exception("Expected authentication failure");
                }catch(IOException e){Check(e.Message.Contains("401") && e.Message.Contains("API Key") && !e.Message.Contains("test-only"),"actionable 401 without credential disclosure");}
            }
            if(args.Length==2 && args[0]=="--benchmark") {
                string original=Path.GetFullPath(args[1]);
                foreach(int seconds in new[]{15,60,180}) {
                    string benchDir=Path.Combine(Path.GetTempPath(),"ThisBit-Bench-"+Guid.NewGuid().ToString("N"));
                    Directory.CreateDirectory(benchDir);
                    string benchVideo=Path.Combine(benchDir,"recording.mp4");
                    Media.Run("-loglevel error -stream_loop -1 -i "+Media.Quote(original)+" -t "+seconds+" -c copy "+Media.Quote(benchVideo));
                    var s=new Session();
                    for(int t=0;t<seconds;t+=4) {
                        Dwell(s.Pointer,t,t+1.4,.47,.44);
                        s.Pointer.Add(new Pointer{T=t+1.48,X=.47,Y=.44,Click=true});
                        Dwell(s.Pointer,t+1.52,t+3.99,.37,.60);
                    }
                    using(var mock=new Mock()) {
                        var config=new Settings{BaseUrl=mock.Url,Secret=Files.Protect("test-only"),Model="fixture"};
                        var sw=Stopwatch.StartNew();
                        Feedback.Process(benchDir,s,config,v=>{}).GetAwaiter().GetResult();
                        long elapsed=sw.ElapsedMilliseconds;
                        var images=s.Notes.SelectMany(n=>n.Frames).ToList();
                        var distinct=images.Select(f=>f.File).Distinct().ToList();
                        long pngBytes=distinct.Sum(f=>new FileInfo(Path.Combine(benchDir,f)).Length);
                        s.Output=2;sw.Restart();Feedback.Process(benchDir,s,config,v=>{}).GetAwaiter().GetResult();
                        Console.WriteLine("seconds={0} annotated_ms={1} video_export_ms={2} unique_png={3} png_bytes={4} video_bytes={5} loopback_requests={6}",
                            seconds,elapsed,sw.ElapsedMilliseconds,distinct.Count,pngBytes,new FileInfo(benchVideo).Length,mock.Requests);
                    }
                }
                return 0;
            }
            if(args.Contains("--hardware")) {
                var mic=Media.Microphones().First();
                string capture=Path.Combine(Path.GetTempPath(),"ThisBit-hardware-"+Guid.NewGuid().ToString("N")+".mp4");
                try {
                    using(var p=Media.Capture(capture,mic,s=>{})) {
                        System.Threading.Thread.Sleep(3400);
                        if(!p.HasExited){p.StandardInput.WriteLine("q");p.StandardInput.Flush();}
                        if(!p.WaitForExit(10000)){p.Kill();p.WaitForExit();throw new IOException("FFmpeg did not finish");}
                        Check(p.ExitCode==0 && Media.Duration(capture)>1,"physical desktop and microphone recording");
                        var info=Media.Run("-i "+Media.Quote(capture),true);
                        Check(info.Contains("Video: h264") && info.Contains("Audio: aac"),"physical capture contains video and audio streams");
                    }
                } finally { File.Delete(capture); }
                return 0;
            }
            var samples=new List<Pointer>();Dwell(samples,0,1,.13,.23);Dwell(samples,1.2,2.2,.78,.65);
            var seg=new Segment{Start=0,End=2.2,Text="first, second"};
            var points=Feedback.Select(seg,samples,new List<double>(),3);
            Check(points.Count==2 && points[0].X<points[1].X,"two distinct hover targets in one utterance");
            for(int i=0;i<20;i++){
                double x=.04+.045*i,y=.15+.12*(i%5);
                var ps=new List<Pointer>();Dwell(ps,.1,.9,x,y);
                var picked=Feedback.Select(new Segment{Start=.35,End=.85},ps,new List<double>(),1);
                if(!picked.Any(f=>f.Mark && Math.Abs(f.X-x)<.001 && Math.Abs(f.Y-y)<.001))throw new Exception("target "+i);
            }
            Check(true,"20 normalized pointer locations including off-center positions");
            Check(!Feedback.Select(seg,new List<Pointer>(),new List<double>(),3).Single().Mark,"ambiguous input uses an unmarked view");
            var late=new List<Pointer>();Dwell(late,1.15,1.65,.18,.94);
            Check(Feedback.Select(new Segment{Start=0,End=1},late,new List<double>(),2).Single().Mark,"point immediately after speaking");
            Check(Feedback.Select(new Segment{Start=1.8,End=2.4},late,new List<double>(),3).Single().Mark,"point immediately before speaking");
            using(var timed=new Mock(true)) {
                var config=new Settings{BaseUrl=timed.Url,Secret=Files.Protect("test-only"),Model="timed"};
                var parts=new List<AudioPart>();
                for(int i=0;i<4;i++) {
                    var wave=new byte[32044];Encoding.ASCII.GetBytes("RIFF").CopyTo(wave,0);
                    parts.Add(new AudioPart{Start=i*2,End=i*2+1,Wave=wave});
                }
                var rows=Speech.Transcribe(config,parts,v=>{}).GetAwaiter().GetResult();
                Check(timed.Requests==2 && rows.Count==2 && Math.Abs(rows[1].Start-2.1)<.001,"native segment times and batched upload with gaps");
                var metered=UsageLedger.Read().Single(item=>item.Model=="timed");
                Check(metered.Total==40 && metered.Requests==2,"real transcription transport meters each loopback response once");
            }
            Check(Files.Unprotect(Files.Protect("sample secret"))=="sample secret","Windows DPAPI round trip");
            Check(Media.Quote("C:\\demo folder\\")=="\"C:\\demo folder\\\\\"","Windows path quoting");
            var dir=Path.Combine(Path.GetTempPath(),"ThisBit-Checks-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(dir);
            var argon=new Settings{BaseUrl=WaterPipe.BaseUrl,Model=WaterPipe.Model};
            Check(Speech.MissingKey(argon) && Feedback.TranscriptPath(dir,argon)!=Feedback.TranscriptPath(dir,new Settings()),
                "Water Pipe requires its own key and keeps visual analysis separate from speech-only transcripts");
            Console.WriteLine("Synthetic session: "+dir);
            var before=Path.Combine(dir,"before.png");var after=Path.Combine(dir,"after.png");
            Screen(before,false);Screen(after,true);
            var video=Path.Combine(dir,"recording.mp4");
            string speech=Environment.GetEnvironmentVariable("THISBIT_TEST_WAV");
            string source=String.IsNullOrEmpty(speech)?"-f lavfi -i sine=frequency=320:sample_rate=16000":"-i "+Media.Quote(speech);
            Media.Run("-y -loglevel error -loop 1 -framerate 15 -t 1.5 -i "+Media.Quote(before)+" -loop 1 -framerate 15 -t 2.5 -i "+Media.Quote(after)+" "+source+
                " -filter_complex \"[0:v][1:v]concat=n=2:v=1:a=0[v]\" -map [v] -map 2:a -af apad -t 4 -c:v libx264 -pix_fmt yuv420p -threads 2 -c:a aac "+Media.Quote(video));
            Check(Math.Abs(Media.Duration(video)-4)<.15,"four-second H.264/AAC fixture");
            var cached=new Session{Output=1};
            Files.Write(Feedback.TranscriptPath(dir,argon),new[]{new Segment{Start=0,End=1,Text="my words",Observation="visible control"}});
            Feedback.Process(dir,cached,argon,Console.WriteLine).GetAwaiter().GetResult();
            Check(cached.Notes[0].Text=="my words" && cached.AgentBrief(dir).Contains("画面说明（模型） visible control"),
                "cached Water Pipe visual context is separate from the original narration");
            var session=new Session();Dwell(session.Pointer,0,1.42,.47,.44);
            session.Pointer.Add(new Pointer{T=1.48,X=.47,Y=.44,Click=true});
            Dwell(session.Pointer,1.52,3.95,.37,.6);session.Save(dir);
            using(var mock=new Mock()) {
                var settings=new Settings{BaseUrl=mock.Url,Secret=Files.Protect("test-only"),Model="fixture"};
                var sw=Stopwatch.StartNew();
                Feedback.Process(dir,session,settings,Console.WriteLine).GetAwaiter().GetResult();
                Console.WriteLine("Stop-to-ready fixture ms: "+sw.ElapsedMilliseconds);
                Check(mock.Requests>=2 && mock.Error==null,"multipart ASR, format fallback, local timing");
                int requests=mock.Requests;
                Check(session.Notes.Count>0 && session.Notes.Any(n=>n.Frames.Count>=2),"click and hover generate contextual frames");
                var frame=session.Notes.SelectMany(n=>n.Frames).First(f=>f.Mark);
                using(var bitmap=new Bitmap(Path.Combine(dir,frame.File))){
                    int red=0;for(int x=0;x<bitmap.Width;x++)for(int y=0;y<bitmap.Height;y++){
                        var c=bitmap.GetPixel(x,y);
                        if(c.R>180 && c.G<70 && c.B<80 && Math.Abs(x-frame.X*bitmap.Width)<30 && Math.Abs(y-frame.Y*bitmap.Height)<30)red++;
                    }
                    Check(red>40,"real PNG contains ring at specified coordinate");
                }
                Check(File.ReadAllText(Path.Combine(dir,"feedback.md")).Contains(Path.Combine(dir,frame.File)),"Markdown links actual absolute image path");
                Check(File.ReadAllText(Path.Combine(dir,"agent-brief.md"))==MainWindow.ClipboardData(dir,session).GetText(),"default clipboard matches the agent brief on disk");
                var many=new Session();
                for(int n=0;n<10;n++)many.Notes.Add(new Note{Start=n,End=n+1,Text="request "+n,Frames=new List<Frame>{new Frame{Time=n,File=n+".png"}}});
                foreach(var n in many.Notes)File.WriteAllBytes(Path.Combine(dir,n.Frames[0].File),new byte[0]);
                var compact=many.AgentBrief(dir);
                Check(compact.Split(new[]{".png"},StringSplitOptions.None).Length==7 && many.Notes.All(n=>compact.Contains(n.Text)) &&
                    compact.Contains(Path.Combine(dir,"feedback.md")),"six images maximum, every utterance retained, full evidence linked");
                session.Output=1;Feedback.Process(dir,session,settings,Console.WriteLine).GetAwaiter().GetResult();
                Check(mock.Requests==requests && session.Notes.All(n=>n.Frames.Count==0),"video + text reuses transcript");
                var data=MainWindow.ClipboardData(dir,session);
                Check(data.GetText().Contains("theme menu") && data.GetFileDropList().Contains(video),"clipboard exposes Unicode description and MP4 file");
                session.Output=2;Feedback.Process(dir,session,settings,Console.WriteLine).GetAwaiter().GetResult();
                Check(mock.Requests==requests && session.Format(dir)==video,"video-only skips speech calls");
                session.Output=0;Feedback.Process(dir,session,settings,Console.WriteLine).GetAwaiter().GetResult();
            }
            using(var window=new Preview(dir))Check(window.Controls.Count>0,"preview loads saved assets");
            CheckOneGo(dir);
            CheckWorkspacePages(dir);
            CheckShortcutEditor();
            Console.WriteLine(checks+" checks passed.");return 0;
        }catch(Exception e){Console.Error.WriteLine(e);return 1;}
    }
}
