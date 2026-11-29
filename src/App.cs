using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace ThisBit {
    static class Program {
        [STAThread] static void Main() {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            try {Desktop.SetProcessDpiAwarenessContext(new IntPtr(-4));}catch(EntryPointNotFoundException){Desktop.SetProcessDPIAware();}
            Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
            bool first;
            using(var mutex=new Mutex(true,@"Local\ThisBitRightHere.Desktop",out first)) {
                if(!first){MessageBox.Show("应用已在系统托盘运行。","OneGo");return;}
                try {Application.Run(new MainWindow());}catch(Exception e){Ui.Error(e);}
            }
        }
    }
    public class MainWindow : WorkspaceForm {
        Settings settings; NotifyIcon tray; Label status,detail; HandoffView handoff; HistoryView history; Button record,options,review,retry,copy;
        System.Windows.Forms.Timer timer=new System.Windows.Forms.Timer{Interval=40};
        readonly System.Windows.Forms.Timer cleanupTimer=new System.Windows.Forms.Timer{Interval=15000};
        Queue<string> expiredMedia;
        bool scanningMedia,removedMedia;
        CapturePopup popup; Screen recordingScreen; volatile float micLevel;
        ProcessingControl processing;
        string processingStage;
        string readyDir;
        Process capture; Stopwatch watch=new Stopwatch(); Session session;
        string dir,recordingDir,log=""; object sync=new object(); bool busy,closing,mouseDown,dialog;
        bool starting,cancelRequested,escapeRegistered;
        readonly ToolStripMenuItem cancelItem=new ToolStripMenuItem("取消本次录制"){Enabled=false};
        const int EscapeId=2;
        double offset=double.NaN; IntPtr recentCodex,target;
        readonly Func<List<string>> microphones;
        readonly Func<string,string,Action<string>,Process> startCapture;
        TableLayoutPanel home;Control actions,section;
        readonly InsightsView insights=new InsightsView();
        bool? currentLayout;
        public MainWindow() : this(Settings.Load(),Media.Microphones,Media.Capture) {
            string seen=Path.Combine(Files.Home,"welcome-seen");
            if(dir==null && !File.Exists(Files.Config) && !File.Exists(seen))Shown+=delegate{
                BeginInvoke((Action)(()=>{
                    dialog=true;
                    try{using(var guide=new WelcomeWindow(settings.Hotkey))guide.ShowDialog(this);Files.WriteText(seen,"1");}
                    catch(Exception e){Ui.Error(e);}finally{dialog=false;}
                }));
            };
        }
        internal MainWindow(Settings settings,Func<List<string>> microphones,Func<string,string,Action<string>,Process> startCapture) {
            this.settings=settings;this.microphones=microphones;this.startCapture=startCapture;
            Directory.CreateDirectory(settings.Root);
            dir=Directory.GetDirectories(settings.Root).Where(p=>File.Exists(Path.Combine(p,"session.json")))
                .OrderByDescending(p=>Directory.GetLastWriteTimeUtc(p)).FirstOrDefault();
            Ui.Style(this,"OneGo",1040,660);MinimumSize=new Size(800,550);
            Icon=Icon.ExtractAssociatedIcon(typeof(MainWindow).Assembly.Location);
            var shell=new WorkspaceShell();SetWorkspace(shell,"OneGo",WorkspaceShell.RailInk);
            home=new TableLayoutPanel{ColumnCount=1,RowCount=6,Padding=new Padding(24,14,24,14)};
            home.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
            home.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            home.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            home.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            home.RowStyles.Add(new RowStyle(SizeType.Percent,100));
            home.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            var header=new TableLayoutPanel{ColumnCount=2,RowCount=1,Dock=DockStyle.Top,AutoSize=true,Margin=Padding.Empty};
            header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            home.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            header.Controls.Add(Ui.Heading("指着屏幕说，一口气交代清楚。"),0,0);
            record=Ui.Button("开始录制",()=>{if(processing!=null)ToggleProcessing();else Toggle();},true);
            record.Name="ToggleRecording";
            record.Anchor=AnchorStyles.Right;header.Controls.Add(record,1,0);home.Controls.Add(header,0,0);
            detail=new Label{AutoSize=true,ForeColor=Ui.Muted,Margin=new Padding(0,0,0,22)};
            home.Controls.Add(detail,0,1);
            var bar=new TableLayoutPanel{ColumnCount=2,RowCount=1,AutoSize=true,Dock=DockStyle.Top,Margin=new Padding(0,0,0,9)};section=bar;
            bar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));bar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
            bar.Controls.Add(new Label{Text="最近的交付",AutoSize=true,Font=new Font(Font.FontFamily,13,FontStyle.Bold),Margin=Padding.Empty},0,0);
            status=new Label{Text="就绪",AutoEllipsis=true,Dock=DockStyle.Fill,ForeColor=Ui.Muted,TextAlign=ContentAlignment.MiddleRight};
            bar.Controls.Add(status,1,0);home.Controls.Add(bar,0,2);
            handoff=new HandoffView();home.Controls.Add(handoff,0,3);
            copy=Ui.Button("复制给 agent",CopyLatest,true);copy.Name="CopyHandoff";
            review=Ui.Button("预览与编辑",OpenPreview);review.Name="EditHandoff";retry=Ui.Button("重新处理",()=>Reprocess());
            retry.Name="ReprocessRecording";
            actions=Ui.Row(copy,review,retry,Ui.Button("录制目录",()=>Process.Start("explorer.exe",Media.Quote(settings.Root))));
            actions.Padding=new Padding(0,10,0,0);home.Controls.Add(actions,0,4);
            home.Controls.Add(insights,0,5);
            shell.Page("首页",home,"\uE80F");
            history=new HistoryView(path=>OpenPreview(path),path=>Reprocess(path),path=>Copy(path,Session.Load(path),this.settings.AgentPrompt));
            shell.Page("历史记录",history,"\uE81C",()=>history.Reload(this.settings.Root));
            options=shell.Footer("设置",Configure);
            var menu=new ContextMenuStrip();menu.Items.Add("打开",null,delegate{OpenHome();});menu.Items.Add("开始 / 停止录制",null,delegate{Toggle();});
            cancelItem.Click+=delegate{CancelRecording();};menu.Items.Add(cancelItem);
            menu.Items.Add("设置",null,delegate{Configure();});menu.Items.Add("退出",null,delegate{if(busy||capture!=null){OpenHome();return;}closing=true;Close();});
            tray=new NotifyIcon{Icon=Icon,Text="OneGo",Visible=true,ContextMenuStrip=menu};
            tray.DoubleClick+=delegate{OpenHome();};
            timer.Tick+=delegate{Tick();};timer.Start();RefreshHome();
            cleanupTimer.Tick+=async delegate{await CleanExpiredMedia();};cleanupTimer.Start();
            Disposed+=delegate{cleanupTimer.Dispose();};
            Shown+=delegate{if(!Desktop.Bind(Handle,settings.Hotkey,()=>BeginInvoke((Action)Toggle)))Status("快捷键冲突，请到设置改键。");};
        }
        void RefreshHome() {
            readyDir=dir!=null && File.Exists(Path.Combine(dir,"feedback.md"))?dir:
                Directory.EnumerateDirectories(settings.Root).Where(p=>File.Exists(Path.Combine(p,"feedback.md")) && File.Exists(Path.Combine(p,"session.json")))
                    .OrderByDescending(Path.GetFileName).FirstOrDefault();
            record.Enabled=processing!=null || !busy;options.Enabled=!busy && capture==null;review.Enabled=options.Enabled && readyDir!=null;
            retry.Enabled=options.Enabled && dir!=null && File.Exists(Path.Combine(dir,"recording.mp4"));
            detail.Text=settings.Hotkey+"  开始 / 结束     ·     "+Settings.OutputNames[settings.Output]+"     ·     "+Settings.DeliveryNames[settings.Delivery];
            handoff.LoadSession(readyDir??dir);
            copy.Enabled=review.Enabled && handoff.CanCopy;
            history.SetAvailable(options.Enabled);
            LayoutHome();insights.Reload(settings.Root);
        }
        void LayoutHome(){
            bool first=settings.InsightsFirst;if(currentLayout==first)return;
            currentLayout=first;home.SuspendLayout();
            foreach(var item in new Control[]{insights,section,handoff,actions})home.Controls.Remove(item);
            int row=2;
            foreach(var item in first?new Control[]{insights,section,handoff,actions}:new Control[]{section,handoff,actions,insights}){
                var style=home.RowStyles[row];style.SizeType=SizeType.AutoSize;
                if(item==(first?(Control)insights:handoff)){style.SizeType=SizeType.Percent;style.Height=100;}
                else if(item==handoff){style.SizeType=SizeType.Absolute;style.Height=108*DeviceScale();}
                home.Controls.Add(item,0,row++);
            }
            handoff.Compact(first);insights.Expand(first);home.ResumeLayout(true);
        }
        float DeviceScale(){using(var g=CreateGraphics())return g.DpiY/96f;}
        internal async Task CleanExpiredMedia(){
            if(scanningMedia || closing)return;
            if(busy || capture!=null || dialog){cleanupTimer.Interval=15000;return;}
            if(expiredMedia==null){
                var policy=settings;
                scanningMedia=true;
                try{
                    var due=await Task.Run(()=>MediaRetention.FindDue(policy,DateTime.UtcNow));
                    if(IsDisposed || Disposing || policy!=settings)return;
                    expiredMedia=due;
                }finally{scanningMedia=false;}
            }
            if(closing)return;
            if(busy || capture!=null || dialog){cleanupTimer.Interval=15000;return;}
            for(int i=0;i<12 && expiredMedia.Count>0;i++)
                removedMedia|=MediaRetention.RemoveExpired(settings,expiredMedia.Dequeue(),DateTime.UtcNow);
            if(expiredMedia.Count>0){cleanupTimer.Interval=500;return;}
            expiredMedia=null;cleanupTimer.Interval=24*60*60*1000;
            if(removedMedia){
                handoff.LoadSession(dir,true);RefreshHome();
                if(history.Visible)history.Reload(settings.Root);
                removedMedia=false;
            }
        }
        void Status(string value){status.Text=value;tray.Text=value.Length>45 ? value.Substring(0,45) : "OneGo · "+value;}
        void UpdateProcessing(){
            bool paused=processing.Paused;
            record.Text=paused?"继续处理":"暂停处理";
            Status(paused?"处理已暂停 · 等待继续":processingStage);
            if(popup!=null)popup.PauseState(paused,processingStage);
        }
        void ToggleProcessing(){
            if(processing==null)return;
            if(processing.Paused)processing.Resume();else processing.Pause();
            UpdateProcessing();
        }
        void ShowPopup(CapturePopup next) {
            if(popup!=null && !popup.IsDisposed)popup.Close();
            popup=next;if(next!=null)next.Show();
        }
        void Canceled() {
            Status("已取消本次录制");ShowPopup(CapturePopup.Progress(recordingScreen,"已取消本次录制",1600));
        }
        void Notice(string value){Status(value);tray.ShowBalloonTip(3500,"OneGo",value,ToolTipIcon.Info);}
        void OpenHome(){Show();WindowState=FormWindowState.Normal;Activate();if(history.Visible)history.Reload(settings.Root);}
        void Configure() { Configure(false); }
        bool Configure(bool resolveMissingKey) {
            if(busy || capture!=null || dialog)return false;dialog=true;
            Action toggle=()=>BeginInvoke((Action)Toggle);
            bool saved=false;
            Desktop.Unbind(Handle);
            try {
                using(var form=new SettingsWindow(settings, next=>{
                    if(!Desktop.Bind(Handle,next.Hotkey,toggle))
                        throw new InvalidOperationException("这个快捷键已被占用，请选择其他组合再保存。");
                    try { Files.Write(Files.Config,next); }
                    catch { Desktop.Unbind(Handle); throw; }
                    if(!String.Equals(settings.Root,next.Root,StringComparison.OrdinalIgnoreCase))
                        dir=Directory.GetDirectories(next.Root).Where(p=>File.Exists(Path.Combine(p,"session.json"))).OrderByDescending(Path.GetFileName).FirstOrDefault();
                    settings=next;expiredMedia=null;cleanupTimer.Interval=15000;saved=true;Status("设置已保存");
                },resolveMissingKey)) form.ShowDialog(this);
            } catch(Exception e){Ui.Error(e);}
            finally {
                if(!saved && !Desktop.Bind(Handle,settings.Hotkey,toggle)) Status("快捷键冲突，请到设置改键。");
                dialog=false;RefreshHome();
            }
            return saved;
        }
        bool EscapeStartsRecording {
            get {return String.Equals(settings.Hotkey,"Escape",StringComparison.OrdinalIgnoreCase) ||
                String.Equals(settings.Hotkey,"Esc",StringComparison.OrdinalIgnoreCase);}
        }
        void ReleaseEscape() {
            if(escapeRegistered){Desktop.UnregisterHotKey(Handle,EscapeId);escapeRegistered=false;}
            cancelItem.Enabled=false;
        }
        void CancelRecording() {
            if(starting){cancelRequested=true;return;}
            if(capture!=null)Stop(true);
        }
        protected override void WndProc(ref Message m){
            if(m.Msg==0x0312){
                if(m.WParam.ToInt32()==EscapeId){CancelRecording();return;}
                if(m.WParam.ToInt32()==1){
                    if(EscapeStartsRecording && (starting || capture!=null))CancelRecording();
                    else Toggle();
                    return;
                }
            }
            base.WndProc(ref m);
        }
        void Tick(){
            if(capture==null){if(!busy){var w=Desktop.CurrentCodex();if(w!=IntPtr.Zero)recentCodex=w;}return;}
            if(busy)return;
            if(capture.HasExited){Stop();return;}
            var bounds=SystemInformation.VirtualScreen;var pt=Cursor.Position;
            bool down=Desktop.MouseDown();double t=watch.Elapsed.TotalSeconds;
            if(popup!=null && !popup.IsDisposed){
                popup.Meter(t,micLevel);
                if(popup.Bounds.Contains(pt)){mouseDown=down;return;}
            }
            session.Pointer.Add(new Pointer{T=t,X=Math.Max(0,Math.Min(1,(pt.X-bounds.Left)/(double)Math.Max(1,bounds.Width-1))),
                Y=Math.Max(0,Math.Min(1,(pt.Y-bounds.Top)/(double)Math.Max(1,bounds.Height-1))),Click=down&&!mouseDown,Down=down});
            mouseDown=down;
        }
        async void Toggle() {
            if(busy||dialog||!Enabled)return;
            if(capture!=null){Stop();return;}
            if(settings.Output!=2 && Speech.MissingKey(settings)) {
                OpenHome();Status("请先设置转写服务，或选择仅视频");Configure(true);return;
            }
            if(Media.Exe==null || (!File.Exists(Files.Config) && settings.Output!=2)){
                OpenHome();Status("请先完成组件和转写设置");Configure();return;
            }
            busy=true;starting=true;cancelRequested=false;RefreshHome();
            try {
                recordingScreen=Screen.FromPoint(Cursor.Position);
                ShowPopup(CapturePopup.Progress(recordingScreen,"正在连接麦克风…"));
                escapeRegistered=!EscapeStartsRecording && Desktop.RegisterHotKey(Handle,EscapeId,0x4000,(uint)Keys.Escape);
                cancelItem.Enabled=true;
                Status("正在连接麦克风…");
                var devices=await Task.Run(microphones);
                if(cancelRequested){Canceled();return;}
                var mic=settings.Microphone.Length==0 ? devices.FirstOrDefault() : settings.Microphone;
                if(String.IsNullOrEmpty(mic))throw new IOException("没有可用麦克风。请连接设备并在 Windows 设置中允许桌面应用使用麦克风。");
                var w=Desktop.CurrentCodex();target=w==IntPtr.Zero ? recentCodex : w;
                string next=Path.Combine(settings.Root,DateTime.Now.ToString("yyyyMMdd-HHmmss")+"-"+Guid.NewGuid().ToString("N").Substring(0,6));
                Directory.CreateDirectory(next);recordingDir=next;session=new Session{Output=settings.Output};session.Save(next);
                lock(sync){log="";offset=double.NaN;}micLevel=0;
                Hide();mouseDown=Desktop.MouseDown();watch.Restart();
                try{capture=startCapture(Path.Combine(recordingDir,"recording.mp4"),mic,OnCaptureLog);}
                catch{DiscardFiles(recordingDir);recordingDir=null;throw;}
                ShowPopup(CapturePopup.Recording(recordingScreen,escapeRegistered || EscapeStartsRecording,CancelRecording,()=>Stop()));
                record.Text="结束录制";Status("正在录制");
            }catch(Exception e){if(cancelRequested)Canceled();else {ShowPopup(null);OpenHome();Status("录制未开始");Ui.Error(e);}}
            finally{starting=false;if(capture==null)ReleaseEscape();busy=false;RefreshHome();if(cancelRequested && capture!=null)Stop(true);}
        }
        static void DiscardFiles(string path) {
            File.Delete(Path.Combine(path,"recording.mp4"));
            File.Delete(Path.Combine(path,"session.json"));
            if(!Directory.EnumerateFileSystemEntries(path).Any())Directory.Delete(path);
        }
        void OnCaptureLog(string line){
            const string meter="lavfi.astats.Overall.RMS_level=";
            if(line.StartsWith(meter,StringComparison.Ordinal)){
                double db;
                micLevel=double.TryParse(line.Substring(meter.Length),System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture,out db) ? (float)Math.Max(0,Math.Min(1,(db+60)/60)) : 0;
                return;
            }
            if(line.StartsWith("frame:",StringComparison.Ordinal))return;
            lock(sync){
                long us;
                if(line.StartsWith("out_time_us=") && Int64.TryParse(line.Substring(12),out us) && us>0) {
                    double observed=watch.Elapsed.TotalSeconds-us/1000000.0;
                    if(double.IsNaN(offset) || observed<offset)offset=Math.Max(0,observed);
                }else if(!line.Contains("="))log=Media.Tail(log+"\n"+line);
            }
        }
        async void Stop(bool discard=false) {
            if(busy||capture==null)return;
            busy=true;var p=capture;capture=null;
            ReleaseEscape();
            string path=recordingDir;recordingDir=null;
            if(!discard)dir=path;
            ShowPopup(CapturePopup.Progress(recordingScreen,discard ? "正在取消录制…" : "正在保存录像…"));
            Status(discard ? "正在取消录制…" : "正在保存录像…");RefreshHome();
            try {
                await Task.Run(()=>{
                    if(discard){
                        try{if(!p.HasExited)p.Kill();}catch(InvalidOperationException){if(!p.HasExited)throw;}
                        p.WaitForExit();
                        DiscardFiles(path);
                        return;
                    }
                    if(!p.HasExited){try{p.StandardInput.WriteLine("q");p.StandardInput.Flush();}catch(IOException){}}
                    if(!p.WaitForExit(12000)){p.Kill();p.WaitForExit();throw new IOException("录制组件停止超时，已保留可恢复的录像片段。");}
                    p.WaitForExit();
                    if(p.ExitCode!=0)throw new IOException("录制失败。"+log);
                });
                if(discard){session=null;Canceled();if(history.Visible)history.Reload(settings.Root);return;}
                double skew;lock(sync)skew=double.IsNaN(offset)?0:offset;
                foreach(var point in session.Pointer)point.T=Math.Max(0,point.T-skew);
                session.State="recorded";session.Save(dir);
                await ProcessAndDeliver();
            }catch(Exception e){
                ShowPopup(null);
                if(discard){OpenHome();Status("取消录制时清理失败");Ui.Error(new IOException("请检查本次录制目录 "+path+"。 "+e.Message));}
                else Failed(e);
            }
            finally{watch.Stop();p.Dispose();busy=false;record.Text="开始录制";RefreshHome();}
        }
        void Failed(Exception e){
            if(session!=null && dir!=null && session.State!="ready"){session.State="pending";session.Save(dir);}
            OpenHome();Status("未完成 · 可更改设置后重新处理");Ui.Error(e);
        }
        void Reprocess(){ Reprocess(dir); }
        async void Reprocess(string path){
            if(busy || capture!=null || dialog || path==null)return;
            if(settings.Output!=2 && !File.Exists(Feedback.TranscriptPath(path,settings)) && Speech.MissingKey(settings)) {
                OpenHome();Status("录像已保存 · 配置后继续处理");
                if(!Configure(true)) return;
            }
            busy=true;RefreshHome();
            recordingScreen=Screen.FromPoint(Cursor.Position);ShowPopup(CapturePopup.Progress(recordingScreen,"正在处理录像…"));
            try {var selected=Session.Load(path);selected.Output=settings.Output;target=recentCodex;await ProcessAndDeliver(path,selected);}
            catch(Exception e){ShowPopup(null);OpenHome();Status("未完成 · 可重新处理");Ui.Error(e);}finally{busy=false;RefreshHome();if(history.Visible)history.Reload(settings.Root);}
        }
        Task ProcessAndDeliver(){return ProcessAndDeliver(dir,session);}
        async Task ProcessAndDeliver(string dir,Session session){
            double duration=await Task.Run(()=>Media.Duration(Path.Combine(dir,"recording.mp4")));
            bool useCache=File.Exists(Feedback.TranscriptPath(dir,settings));
            if(settings.NeedsConfirmation(duration,session.Output,useCache)){
                var decision=new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                Status("长录像已保存，等待确认");
                ShowPopup(CapturePopup.ConfirmAnalysis(recordingScreen,duration,settings.ConfirmationLimit,value=>decision.TrySetResult(value)));
                if(!await decision.Task){
                    Status("已保留录像，可从历史记录重新处理");
                    ShowPopup(CapturePopup.Progress(recordingScreen,"已保留录像，未开始分析",2200));return;
                }
            }
            var job=new ProcessingControl();
            processing=job;processingStage="正在处理录像…";
            ShowPopup(CapturePopup.Processing(recordingScreen,ToggleProcessing));UpdateProcessing();record.Enabled=true;
            try{
                Action<string> report=value=>{if(!IsDisposed)BeginInvoke((Action)(()=>{
                    if(processing!=job)return;
                    processingStage=value;UpdateProcessing();
                }));};
                await Task.Run(()=>Feedback.Process(dir,session,settings,report,job,duration,useCache));
                while(job.Paused)await job.WaitAsync();
            }finally{
                processing=null;record.Text="开始录制";record.Enabled=!busy;
            }
            string message;
            if(settings.Delivery==1){
                ShowPopup(null);
                using(var p=new Preview(dir,settings.AgentPrompt)){message=p.ShowDialog()==DialogResult.OK ? "反馈已复制" : "反馈已保存";}
                session=Session.Load(dir);
            }else{
                Copy(dir,session,settings.AgentPrompt);message=settings.Delivery==2 ? "已复制，可粘贴到 Codex" : "反馈已复制";
                if(settings.Delivery==2 && Desktop.IsCodex(target)){
                    Desktop.FocusTarget(target);await Task.Delay(280);
                    if(Desktop.PasteIfEditor(target))message="已填入 Codex 草稿";
                }
            }
            string summary=Session.Stamp(session.Duration).Substring(0,8)+"   ·   "+
                (session.Output==2 ? "视频文件" : session.Notes.Count+" 段讲解");
            Status(message);
            string excerpt=session.Notes.Select(n=>n.Text).FirstOrDefault(t=>!String.IsNullOrWhiteSpace(t));
            ShowPopup(CapturePopup.Result(recordingScreen,message,summary,excerpt,()=>OpenPreview(dir),()=>{
                try{Copy(dir,Session.Load(dir),settings.AgentPrompt);Status("反馈已复制");}catch(Exception e){Ui.Error(e);}
            }));
        }
        void CopyLatest() {
            if(readyDir==null || busy || capture!=null)return;
            try { Copy(readyDir,Session.Load(readyDir),settings.AgentPrompt);Notice("已复制，可粘贴到当前 agent 对话"); }
            catch(Exception e){Ui.Error(e);}
        }
        public static DataObject ClipboardData(string path,Session s,string prompt=null) {
            var data=new DataObject();data.SetText(s.AgentBrief(path,prompt),TextDataFormat.UnicodeText);
            string video=Path.Combine(path,"recording.mp4");
            if(s.Output!=0 && File.Exists(video)){var files=new StringCollection();files.Add(video);data.SetFileDropList(files);}
            return data;
        }
        public static void Copy(string path,Session s,string prompt=null) {Clipboard.SetDataObject(ClipboardData(path,s,prompt),true,8,80);}
        void OpenPreview(){OpenPreview(readyDir);}
        void OpenPreview(string dir){
            if(busy||dialog||capture!=null||dir==null)return;dialog=true;
            try {using(var form=new Preview(dir,settings.AgentPrompt))form.ShowDialog(this);}catch(Exception e){Ui.Error(e);}finally{dialog=false;RefreshHome();}
        }
        protected override void OnFormClosing(FormClosingEventArgs e){
            if(!closing && e.CloseReason==CloseReason.UserClosing){e.Cancel=true;Hide();return;}base.OnFormClosing(e);
        }
        protected override void OnFormClosed(FormClosedEventArgs e){
            timer.Stop();cleanupTimer.Stop();ShowPopup(null);ReleaseEscape();Desktop.Unbind(Handle);tray.Visible=false;tray.Dispose();
            if(capture!=null){try{capture.StandardInput.WriteLine("q");capture.StandardInput.Flush();}catch(IOException){}capture.Dispose();}
            base.OnFormClosed(e);
        }
    }
}
