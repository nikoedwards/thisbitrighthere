using System;
using System.Collections.Specialized;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Net;
using System.Runtime.InteropServices;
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
                if(!first){MessageBox.Show("应用已在系统托盘运行。","This Bit Right Here");return;}
                try {Application.Run(new MainWindow());}catch(Exception e){Ui.Error(e);}
            }
        }
    }
    class RecordingLight : Form {
        [DllImport("user32.dll")] static extern bool SetWindowDisplayAffinity(IntPtr h,uint affinity);
        readonly Label label=new Label{Dock=DockStyle.Fill,TextAlign=ContentAlignment.MiddleCenter,ForeColor=Color.White};
        protected override bool ShowWithoutActivation { get{return true;} }
        protected override CreateParams CreateParams { get{var p=base.CreateParams;p.ExStyle|=0x08000000|0x80|0x20;return p;} }
        public RecordingLight(){FormBorderStyle=FormBorderStyle.None;TopMost=true;ShowInTaskbar=false;BackColor=Ui.Ink;
            Size=new Size(204,34);StartPosition=FormStartPosition.Manual;
            var screen=Screen.FromPoint(Cursor.Position).WorkingArea;Location=new Point(screen.Right-Width-16,screen.Top+16);
            Controls.Add(label);SetWindowDisplayAffinity(Handle,0x11);SetTime(0);}
        public void SetTime(double t){label.Text="●  录制中   "+TimeSpan.FromSeconds(t).ToString(@"mm\:ss")+"   ·   麦克风开启";}
    }
    public class MainWindow : Form {
        Settings settings; NotifyIcon tray; Label status,detail,recent,outputValue,deliveryValue; HistoryView history; Button record,options,review,retry;
        System.Windows.Forms.Timer timer=new System.Windows.Forms.Timer{Interval=40};
        RecordingLight light; Process capture; Stopwatch watch=new Stopwatch(); Session session;
        string dir,log=""; object sync=new object(); bool busy,closing,mouseDown,dialog;
        double offset=double.NaN; IntPtr recentCodex,target;
        public MainWindow() {
            settings=Settings.Load();Directory.CreateDirectory(settings.Root);
            dir=Directory.GetDirectories(settings.Root).Where(p=>File.Exists(Path.Combine(p,"session.json")))
                .OrderByDescending(p=>Directory.GetLastWriteTimeUtc(p)).FirstOrDefault();
            Ui.Style(this,"This Bit Right Here",900,530);MinimumSize=new Size(760,475);
            Icon=Icon.ExtractAssociatedIcon(typeof(MainWindow).Assembly.Location);
            var shell=new WorkspaceShell("This Bit Right Here",Icon);Controls.Add(shell);
            var home=new TableLayoutPanel{ColumnCount=1,RowCount=7,Padding=new Padding(30,26,30,22)};
            home.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
            home.RowStyles.Add(new RowStyle(SizeType.AutoSize));home.RowStyles.Add(new RowStyle(SizeType.Absolute,155));
            for(int i=0;i<4;i++)home.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            home.RowStyles.Add(new RowStyle(SizeType.Percent,100));
            home.Controls.Add(Ui.Heading("录制"),0,0);
            var card=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=1,RowCount=3,BackColor=Ui.Side,Padding=new Padding(17,12,17,10)};
            card.RowStyles.Add(new RowStyle(SizeType.AutoSize));card.RowStyles.Add(new RowStyle(SizeType.Percent,100));card.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            status=new Label{Text="就绪",AutoSize=true,ForeColor=Ui.Accent,Font=new Font(Font,FontStyle.Bold)};
            detail=new Label{Dock=DockStyle.Fill,ForeColor=Ui.Muted,TextAlign=ContentAlignment.MiddleLeft};
            record=Ui.Button("开始录制",()=>Toggle(),true);
            card.Controls.Add(status,0,0);card.Controls.Add(detail,0,1);card.Controls.Add(Ui.Row(record),0,2);
            home.Controls.Add(card,0,1);
            var summary=new TableLayoutPanel{ColumnCount=2,RowCount=2,AutoSize=true,Dock=DockStyle.Top,Margin=new Padding(0,20,0,4)};
            summary.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,50));summary.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,50));
            outputValue=new Label{AutoSize=true};deliveryValue=new Label{AutoSize=true};
            summary.Controls.Add(new Label{AutoSize=true,Text="输出内容",ForeColor=Ui.Muted},0,0);
            summary.Controls.Add(new Label{AutoSize=true,Text="完成后",ForeColor=Ui.Muted},1,0);
            summary.Controls.Add(outputValue,0,1);summary.Controls.Add(deliveryValue,1,1);home.Controls.Add(summary,0,2);
            home.Controls.Add(new Label{Text="最近一次录制",AutoSize=true,Font=new Font(Font,FontStyle.Bold),Margin=new Padding(0,20,0,6)},0,3);
            recent=new Label{AutoSize=true,ForeColor=Ui.Muted,Margin=new Padding(0,3,0,7)};home.Controls.Add(recent,0,4);
            review=Ui.Button("预览反馈",OpenPreview);retry=Ui.Button("重新处理",()=>Reprocess());
            home.Controls.Add(Ui.Row(review,retry,Ui.Button("打开录制目录",()=>Process.Start("explorer.exe",Media.Quote(settings.Root)))),0,5);
            shell.Page("首页",home,"\uE80F");
            history=new HistoryView(path=>OpenPreview(path),path=>Reprocess(path));
            shell.Page("历史记录",history,"\uE81C",()=>history.Reload(settings.Root));
            options=shell.Footer("设置",Configure);
            var menu=new ContextMenuStrip();menu.Items.Add("打开",null,delegate{OpenHome();});menu.Items.Add("开始 / 停止录制",null,delegate{Toggle();});
            menu.Items.Add("设置",null,delegate{Configure();});menu.Items.Add("退出",null,delegate{if(busy||capture!=null){OpenHome();return;}closing=true;Close();});
            tray=new NotifyIcon{Icon=Icon,Text="This Bit Right Here",Visible=true,ContextMenuStrip=menu};
            tray.DoubleClick+=delegate{OpenHome();};
            timer.Tick+=delegate{Tick();};timer.Start();RefreshHome();
            Shown+=delegate{if(!Desktop.Bind(Handle,settings.Hotkey,()=>BeginInvoke((Action)Toggle)))Status("快捷键冲突，请到设置改键。");};
        }
        void RefreshHome() {
            record.Enabled=!busy;options.Enabled=!busy && capture==null;review.Enabled=options.Enabled && dir!=null && File.Exists(Path.Combine(dir,"feedback.md"));
            retry.Enabled=options.Enabled && dir!=null;
            detail.Text="按 "+settings.Hotkey+" 开始录制，再按一次结束。";
            outputValue.Text=Settings.OutputNames[settings.Output];deliveryValue.Text=Settings.DeliveryNames[settings.Delivery];
            recent.Text=dir==null || !Directory.Exists(dir) ? "还没有录制记录" : Directory.GetCreationTime(dir).ToString("yyyy-MM-dd  HH:mm:ss")+"   ·   "+
                (File.Exists(Path.Combine(dir,"feedback.md")) ? "反馈已生成" : "等待处理");
            history.SetAvailable(options.Enabled);
        }
        void Status(string value){status.Text=value;tray.Text=value.Length>45 ? value.Substring(0,45) : "This Bit · "+value;}
        void BackgroundStatus(string value){if(!IsDisposed) BeginInvoke((Action)(()=>Status(value)));}
        void Notice(string value){Status(value);tray.ShowBalloonTip(3500,"This Bit Right Here",value,ToolTipIcon.Info);}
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
                    settings=next; saved=true; Status("设置已保存");
                },resolveMissingKey)) form.ShowDialog(this);
            } catch(Exception e){Ui.Error(e);}
            finally {
                if(!saved && !Desktop.Bind(Handle,settings.Hotkey,toggle)) Status("快捷键冲突，请到设置改键。");
                dialog=false;RefreshHome();
            }
            return saved;
        }
        protected override void WndProc(ref Message m){if(m.Msg==0x0312 && m.WParam.ToInt32()==1){BeginInvoke((Action)Toggle);return;}base.WndProc(ref m);}
        void Tick(){
            if(capture==null){if(!busy){var w=Desktop.CurrentCodex();if(w!=IntPtr.Zero)recentCodex=w;}return;}
            if(busy)return;
            if(capture.HasExited){Stop();return;}
            var bounds=SystemInformation.VirtualScreen;var pt=Cursor.Position;
            bool down=Desktop.MouseDown();double t=watch.Elapsed.TotalSeconds;
            session.Pointer.Add(new Pointer{T=t,X=Math.Max(0,Math.Min(1,(pt.X-bounds.Left)/(double)Math.Max(1,bounds.Width-1))),
                Y=Math.Max(0,Math.Min(1,(pt.Y-bounds.Top)/(double)Math.Max(1,bounds.Height-1))),Click=down&&!mouseDown});
            mouseDown=down;if(light!=null)light.SetTime(t);
        }
        async void Toggle() {
            if(busy||dialog)return;
            if(capture!=null){Stop();return;}
            if(settings.Output!=2 && Speech.MissingOpenAIKey(settings)) {
                OpenHome();Status("请先设置转写服务，或选择仅视频");Configure(true);return;
            }
            if(Media.Exe==null || (!File.Exists(Files.Config) && settings.Output!=2)){
                OpenHome();Status("请先完成组件和转写设置");Configure();return;
            }
            busy=true;RefreshHome();
            try {
                Status("正在连接麦克风…");
                var devices=await Task.Run(()=>Media.Microphones());
                var mic=settings.Microphone.Length==0 ? devices.FirstOrDefault() : settings.Microphone;
                if(String.IsNullOrEmpty(mic))throw new IOException("没有可用麦克风。请连接设备并在 Windows 设置中允许桌面应用使用麦克风。");
                var w=Desktop.CurrentCodex();target=w==IntPtr.Zero ? recentCodex : w;
                string next=Path.Combine(settings.Root,DateTime.Now.ToString("yyyyMMdd-HHmmss")+"-"+Guid.NewGuid().ToString("N").Substring(0,6));
                Directory.CreateDirectory(next);session=new Session{Output=settings.Output};session.Save(next);dir=next;
                lock(sync){log="";offset=double.NaN;}
                Hide();mouseDown=Desktop.MouseDown();watch.Restart();
                capture=Media.Capture(Path.Combine(dir,"recording.mp4"),mic,OnCaptureLog);
                light=new RecordingLight();light.Show();record.Text="结束录制";Status("正在录制");
            }catch(Exception e){OpenHome();Status("录制未开始");Ui.Error(e);}
            finally{busy=false;RefreshHome();}
        }
        void OnCaptureLog(string line){
            lock(sync){
                long us;
                if(line.StartsWith("out_time_us=") && Int64.TryParse(line.Substring(12),out us) && us>0) {
                    double observed=watch.Elapsed.TotalSeconds-us/1000000.0;
                    if(double.IsNaN(offset) || observed<offset)offset=Math.Max(0,observed);
                }else if(!line.Contains("="))log=Media.Tail(log+"\n"+line);
            }
        }
        async void Stop() {
            if(busy||capture==null)return;
            busy=true;var p=capture;capture=null;
            if(light!=null){light.Close();light.Dispose();light=null;}
            Status("正在保存录像…");RefreshHome();
            try {
                await Task.Run(()=>{
                    if(!p.HasExited){try{p.StandardInput.WriteLine("q");p.StandardInput.Flush();}catch(IOException){}}
                    if(!p.WaitForExit(12000)){p.Kill();p.WaitForExit();throw new IOException("录制组件停止超时，已保留可恢复的录像片段。");}
                    p.WaitForExit();
                    if(p.ExitCode!=0)throw new IOException("录制失败。"+log);
                });
                watch.Stop();double skew;lock(sync)skew=double.IsNaN(offset)?0:offset;
                foreach(var point in session.Pointer)point.T=Math.Max(0,point.T-skew);
                session.State="recorded";session.Save(dir);
                await ProcessAndDeliver();
            }catch(Exception e){Failed(e);}
            finally{p.Dispose();busy=false;record.Text="开始录制";RefreshHome();}
        }
        void Failed(Exception e){
            if(session!=null && dir!=null && session.State!="ready"){session.State="pending";session.Save(dir);}
            OpenHome();Status("未完成 · 可更改设置后重新处理");Ui.Error(e);
        }
        void Reprocess(){ Reprocess(dir); }
        async void Reprocess(string path){
            if(busy || capture!=null || dialog || path==null)return;
            if(settings.Output!=2 && !File.Exists(Path.Combine(path,"transcript.json")) && Speech.MissingOpenAIKey(settings)) {
                OpenHome();Status("录像已保存 · 配置后继续处理");
                if(!Configure(true)) return;
            }
            busy=true;RefreshHome();
            try {var selected=Session.Load(path);selected.Output=settings.Output;target=recentCodex;await ProcessAndDeliver(path,selected);}
            catch(Exception e){OpenHome();Status("未完成 · 可重新处理");Ui.Error(e);}finally{busy=false;RefreshHome();if(history.Visible)history.Reload(settings.Root);}
        }
        Task ProcessAndDeliver(){return ProcessAndDeliver(dir,session);}
        async Task ProcessAndDeliver(string dir,Session session){
            await Task.Run(()=>Feedback.Process(dir,session,settings,BackgroundStatus));
            if(settings.Delivery==1){using(var p=new Preview(dir)){p.ShowDialog();}Notice("反馈已保存");return;}
            Copy(dir,session);
            if(settings.Delivery==2 && Desktop.IsCodex(target)){
                Desktop.FocusTarget(target);await Task.Delay(280);
                if(Desktop.PasteIfEditor(target)){Notice("已填入 Codex 草稿");return;}
            }
            Notice(settings.Delivery==2 ? "已复制，请粘贴到 Codex 输入框" : "反馈已复制，可粘贴到现有对话");
        }
        public static DataObject ClipboardData(string path,Session s) {
            var data=new DataObject();data.SetText(s.Format(path),TextDataFormat.UnicodeText);
            if(s.Output!=0){var files=new StringCollection();files.Add(Path.Combine(path,"recording.mp4"));data.SetFileDropList(files);}
            return data;
        }
        public static void Copy(string path,Session s) {Clipboard.SetDataObject(ClipboardData(path,s),true,8,80);}
        void OpenPreview(){OpenPreview(dir);}
        void OpenPreview(string dir){
            if(busy||dialog||capture!=null||dir==null)return;dialog=true;
            try {using(var form=new Preview(dir))form.ShowDialog(this);}catch(Exception e){Ui.Error(e);}finally{dialog=false;}
        }
        protected override void OnFormClosing(FormClosingEventArgs e){
            if(!closing && e.CloseReason==CloseReason.UserClosing){e.Cancel=true;Hide();return;}base.OnFormClosing(e);
        }
        protected override void OnFormClosed(FormClosedEventArgs e){
            timer.Stop();Desktop.Unbind(Handle);tray.Visible=false;tray.Dispose();
            if(capture!=null){try{capture.StandardInput.WriteLine("q");capture.StandardInput.Flush();}catch(IOException){}capture.Dispose();}
            base.OnFormClosed(e);
        }
    }
}
