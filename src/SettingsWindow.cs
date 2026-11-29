using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace ThisBit {
    public static class Ui {
        static readonly Icon WindowIcon=LoadIcon(SystemInformation.IconSize);
        internal static readonly Icon TrayIcon=LoadIcon(SystemInformation.SmallIconSize);
        static Icon LoadIcon(Size size) {
            using(var stream=typeof(Ui).Assembly.GetManifestResourceStream("OneGo.ico"))
            using(var icon=new Icon(stream,size))return (Icon)icon.Clone();
        }
        public static readonly Color Ink=Color.FromArgb(29,35,46), Accent=Color.FromArgb(37,83,208),
            Side=Color.FromArgb(239,241,248), Selected=Color.FromArgb(220,222,245),
            Surface=Color.FromArgb(246,247,251), Line=Color.FromArgb(212,216,228), Muted=Color.FromArgb(86,95,114);
        public static void Style(Form w,string title,int width,int height) {
            w.Icon=WindowIcon;
            w.Text=title; w.Font=new Font("Microsoft YaHei UI",10); w.ClientSize=new Size(width,height); w.ForeColor=Ink;
            w.BackColor=Color.White; w.StartPosition=FormStartPosition.CenterScreen; w.AutoScaleMode=AutoScaleMode.Dpi;
        }
        public static Button Button(string title,Action action,bool primary=false) {
            var b=new SoftButton{Text=title,Outline=!primary,AutoSize=true,MinimumSize=new Size(90,36),Padding=new Padding(8,2,8,2),
                FlatStyle=FlatStyle.Flat,BackColor=primary ? Accent : Color.White, ForeColor=primary ? Color.White : Ink};
            b.FlatAppearance.BorderColor=primary ? Accent : Color.Silver; b.Click+=delegate{action();}; return b;
        }
        public static void Error(Exception e) { MessageBox.Show(e.GetBaseException().Message,"OneGo",MessageBoxButtons.OK,MessageBoxIcon.Warning); }
        public static Label Heading(string text) {
            return new Label{Text=text,AutoSize=true,Font=new Font("Microsoft YaHei UI",20,FontStyle.Bold),Margin=new Padding(0,0,0,16)};
        }
        public static FlowLayoutPanel Row(params Control[] c) {
            var row=new FlowLayoutPanel{AutoSize=true,WrapContents=true,Dock=DockStyle.Fill,Margin=new Padding(0)};
            row.Controls.AddRange(c); return row;
        }
    }
    public class SettingsWindow : WorkspaceForm {
        internal DialogResult ShowOver(Form owner){
            if(!owner.Visible || owner.WindowState==FormWindowState.Minimized)return ShowDialog(owner);
            // The dimmer owns the modal, which keeps it below Settings even after Alt+Tab.
            using(var backdrop=new SettingsBackdrop(owner)){
                backdrop.Show(owner);
                StartPosition=FormStartPosition.CenterParent;
                return ShowDialog(backdrop);
            }
        }
        sealed class SettingsBackdrop : Form {
            readonly Form host;
            public SettingsBackdrop(Form host){
                this.host=host;Name="SettingsBackdrop";
                FormBorderStyle=FormBorderStyle.None;ShowInTaskbar=false;StartPosition=FormStartPosition.Manual;
                BackColor=System.Drawing.Color.FromArgb(20,29,46);Opacity=.31;
                Follow(null,EventArgs.Empty);
                host.LocationChanged+=Follow;host.SizeChanged+=Follow;host.RegionChanged+=Follow;
            }
            protected override bool ShowWithoutActivation {get{return true;}}
            protected override CreateParams CreateParams {get{var p=base.CreateParams;p.ExStyle|=0x08000080;return p;}}
            void Follow(object sender,EventArgs e){
                Bounds=host.Bounds;
                Region=host.Region==null?null:host.Region.Clone();
            }
            protected override void Dispose(bool disposing){
                if(disposing){host.LocationChanged-=Follow;host.SizeChanged-=Follow;host.RegionChanged-=Follow;}
                base.Dispose(disposing);
            }
        }
        protected override void OnPaint(PaintEventArgs e){
            base.OnPaint(e);
            if(WindowState!=FormWindowState.Normal || ClientSize.Width<32 || ClientSize.Height<32)return;
            using(var path=new System.Drawing.Drawing2D.GraphicsPath()){
                int w=ClientSize.Width-1,h=ClientSize.Height-1,d=Math.Max(10,Padding.Left*4);
                path.AddArc(0,0,d,d,180,90);path.AddArc(w-d,0,d,d,270,90);
                path.AddArc(w-d,h-d,d,d,0,90);path.AddArc(0,h-d,d,d,90,90);path.CloseFigure();
                using(var edge=new Pen(System.Drawing.Color.FromArgb(153,165,182))){
                    e.Graphics.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;e.Graphics.DrawPath(edge,path);
                }
            }
        }
        TextBox url=new TextBox(),key=new TextBox{UseSystemPasswordChar=true},model=new TextBox(),root=new TextBox();
        readonly ShortcutEditor shortcut;
        readonly TextBox prompt=new TextBox{Name="AgentPrompt",Multiline=true,AcceptsReturn=true,ScrollBars=ScrollBars.Vertical,Height=104};
        readonly ComboBox layout=new ComboBox{Name="HomeLayout",DropDownStyle=ComboBoxStyle.DropDownList};
        readonly NumericUpDown confirmSeconds=new NumericUpDown{Name="ConfirmAfterSeconds",Minimum=1,Maximum=int.MaxValue};
        readonly NumericUpDown videoDays=new NumericUpDown{Name="VideoRetentionDays",Maximum=int.MaxValue};
        readonly NumericUpDown screenshotDays=new NumericUpDown{Name="ScreenshotRetentionDays",Maximum=int.MaxValue};
        ComboBox output=new ComboBox(),delivery=new ComboBox(),mic=new ComboBox();
        TableLayoutPanel table;
        readonly WorkspaceShell shell;
        Button servicePage;
        public Settings Result;
        Button Section(string name,string glyph) {
            var page=new Panel{Padding=new Padding(30,27,30,12),AutoScroll=true};
            var heading=Ui.Heading(name);heading.Dock=DockStyle.Top;heading.AutoSize=false;heading.Height=62;
            table=new TableLayoutPanel{Dock=DockStyle.Top,ColumnCount=2,AutoSize=true,AutoSizeMode=AutoSizeMode.GrowAndShrink};
            table.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
            page.Controls.Add(table);page.Controls.Add(heading);
            return shell.Page(name,page,glyph);
        }
        void Field(string label,Control control,string hint=null) {
            int row=table.RowCount++; table.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            var caption=new FlowLayoutPanel{AutoSize=true,FlowDirection=FlowDirection.TopDown,WrapContents=false,Anchor=AnchorStyles.Left,Margin=new Padding(2,14,6,14)};
            caption.Controls.Add(new Label{Text=label,AutoSize=true,Margin=Padding.Empty});
            if(hint!=null)caption.Controls.Add(new Label{Text=hint,AutoSize=true,Font=new Font(Font.FontFamily,9),ForeColor=Ui.Muted,Margin=new Padding(0,3,0,0)});
            table.Controls.Add(caption,0,row);
            if(control is TextBox || control is ComboBox) {
                var text=control as TextBox;var combo=control as ComboBox;
                if(text!=null)text.BorderStyle=BorderStyle.None;
                if(combo!=null)combo.FlatStyle=FlatStyle.Flat;
                var well=new Panel{BackColor=Ui.Surface,Height=text!=null && text.Multiline?120:40,Padding=new Padding(10,8,8,5)};
                control.BackColor=Ui.Surface;control.Dock=DockStyle.Top;well.Controls.Add(control);
                well.Paint+=delegate(object o,PaintEventArgs e){using(var p=new Pen(well.ContainsFocus?Ui.Accent:Ui.Line))e.Graphics.DrawLine(p,0,well.Height-1,well.Width,well.Height-1);};
                control.Enter+=delegate{well.Invalidate();};control.Leave+=delegate{well.Invalidate();};
                control=well;
            }
            control.Anchor=AnchorStyles.Left|AnchorStyles.Right;control.Margin=new Padding(14,12,3,12);table.Controls.Add(control,1,row);
        }
        public SettingsWindow(Settings s, Action<Settings> save=null, bool resolveMissingKey=false) {
            Ui.Style(this,"设置 · OneGo",840,480); MinimumSize=new Size(720,470);
            shell=new WorkspaceShell();SetWorkspace(shell,"设置",WorkspaceShell.RailInk);
            url.Name="SpeechBaseUrl";url.Text=s.BaseUrl; key.Text=Files.Unprotect(s.Secret); model.Text=s.Model; root.Text=s.Root;
            shortcut=new ShortcutEditor(s.Hotkey);
            output.DropDownStyle=delivery.DropDownStyle=ComboBoxStyle.DropDownList;
            output.Items.AddRange(Settings.OutputNames);
            delivery.Items.AddRange(Settings.DeliveryNames);
            output.SelectedIndex=s.Output; delivery.SelectedIndex=s.Delivery;
            mic.Items.Add("自动选择第一个麦克风"); mic.Text=String.IsNullOrEmpty(s.Microphone) ? mic.Items[0].ToString() : s.Microphone;
            Section("录制","\uE720");Field("快捷键",shortcut,"点按开始，再按一次结束");Field("麦克风",mic,"录制时使用的输入设备");
            var test=Ui.Button("测试转写连接",delegate{}); test.Click+=async delegate {
                test.Enabled=false; try {await Speech.Check(Values()); MessageBox.Show("连接成功。",Text);} catch(Exception e){Ui.Error(e);} finally {test.Enabled=true;}
            };
            var install=Ui.Button(Media.Exe==null ? "下载 FFmpeg" : "刷新麦克风",delegate{});
            install.Click+=async delegate {
                install.Enabled=false;
                try {
                    if(Media.Exe==null){install.Text="下载中…";await Media.Download();}
                    var list=await Task.Run(()=>Media.Microphones());
                    mic.Items.Clear();mic.Items.Add("自动选择第一个麦克风");mic.Items.AddRange(list.ToArray());
                    install.Text="刷新麦克风"; MessageBox.Show("发现 "+list.Count+" 个录音设备。",Text);
                }catch(Exception e){Ui.Error(e);}finally{install.Enabled=true;}
            };
            Field("录制组件",Ui.Row(install),Media.Exe==null?"首次使用需下载 FFmpeg":"FFmpeg 已就绪");
            Section("输出与交付","\uE72D");Field("输出内容",output,"粘贴给 agent 的内容");Field("完成后",delivery,"生成反馈时执行的操作");Field("保存目录",root);
            confirmSeconds.Value=s.ConfirmationLimit;
            Field("长录像确认（秒）",confirmSeconds,"超过此时长，先确认再调用模型");
            string standard=Settings.HandoffPrompt(null,true,true);
            prompt.Text=String.IsNullOrWhiteSpace(s.AgentPrompt)?standard:s.AgentPrompt;
            Field("给 coding agent 的提示词",prompt);
            Field("",Ui.Row(Ui.Button("恢复默认",()=>prompt.Text=standard),Ui.Button("预览示例",()=>MessageBox.Show(
                Settings.HandoffPrompt(prompt.Text,true,true)+"\n\n[00:12–00:15] 把这个下拉框移到右侧。\n图 1 · 标注截图.png","交付示例",MessageBoxButtons.OK))));
            Section("存储与清理","\uE74D");
            videoDays.Value=Math.Max(0,s.VideoRetentionDays);screenshotDays.Value=Math.Max(0,s.ScreenshotRetentionDays);
            Field("源录像保留天数",videoDays,"含录制中产生的临时音轨，0 表示长期保留");
            Field("截图保留天数",screenshotDays,"含标注和编辑后的截图，0 表示长期保留");
            Field("",new Label{AutoSize=true,Text="应用运行时每天检查。到期后删除本地媒体，保留转写和反馈文字。",ForeColor=Ui.Muted});
            servicePage=Section("转写服务","\uE753");
            var preset=Ui.Button("使用 Gemini 4 Argon",delegate{
                if(!String.Equals(url.Text.Trim().TrimEnd('/'),WaterPipe.BaseUrl,StringComparison.OrdinalIgnoreCase))key.Clear();
                url.Text=WaterPipe.BaseUrl;model.Text=WaterPipe.Model;key.Focus();
            });
            Field("Water Pipe",Ui.Row(preset),"发送分段语音和关键截图");
            Field("API Base URL",url);Field("API Key",key);Field("转写模型",model);
            Field("",Ui.Row(test));
            if(resolveMissingKey) {
                Field("",new Label{AutoSize=true,Text=Speech.MissingKeyMessage,ForeColor=Ui.Accent});
                Shown+=delegate{servicePage.PerformClick();key.Focus();};
            }
            Section("个性化","\uE771");layout.Items.AddRange(new[]{"最近交付优先","使用洞察优先"});layout.SelectedIndex=s.InsightsFirst?1:0;
            Field("首页布局",layout,"两种布局都可以复制和预览反馈");
            Section("关于与帮助","\uE897");
            Field("OneGo",new Label{Text="指着屏幕说，一口气交代清楚。",AutoSize=true});
            Field("版本",new Label{Text=typeof(SettingsWindow).Assembly.GetName().Version.ToString(3),AutoSize=true});
            Field("使用指南",Ui.Button("查看首次使用引导",()=>{using(var guide=new WelcomeWindow(shortcut.Value))guide.ShowDialog(this);}));
            var saveButton=Ui.Button("保存",delegate {
                try {
                    var next=Values();
                    if(resolveMissingKey && next.Output!=2 && Speech.MissingKey(next)) {
                        servicePage.PerformClick();key.Focus();throw new ArgumentException(Speech.MissingKeyMessage);
                    }
                    Directory.CreateDirectory(next.Root);
                    if(save!=null) save(next);
                    Result=next;
                    DialogResult=DialogResult.OK;
                } catch(Exception e){Ui.Error(e);}
            },true);
            saveButton.Name="SaveSettings";
            var footer=Ui.Row(saveButton,Ui.Button("取消",delegate{DialogResult=DialogResult.Cancel;}));
            footer.Dock=DockStyle.Bottom;footer.FlowDirection=FlowDirection.RightToLeft;
            footer.Padding=new Padding(8,8,24,12);shell.AddPageFooter(footer);
        }
        Settings Values() {
            var s=new Settings{BaseUrl=url.Text.Trim(),Secret=Files.Protect(key.Text.Trim()),Model=model.Text.Trim(),
                Root=Path.GetFullPath(root.Text.Trim()),Hotkey=shortcut.Value,Output=output.SelectedIndex,Delivery=delivery.SelectedIndex,ConfirmAfterSeconds=(int)confirmSeconds.Value,
                VideoRetentionDays=(int)videoDays.Value,ScreenshotRetentionDays=(int)screenshotDays.Value,
                InsightsFirst=layout.SelectedIndex==1,AgentPrompt=prompt.Text==Settings.HandoffPrompt(null,true,true)?"":prompt.Text,
                Microphone=mic.Text==mic.Items[0].ToString() ? "" : mic.Text.Trim()};
            if(s.Output!=2) {Speech.Endpoint(s); if(s.Model.Length==0) throw new ArgumentException("请输入转写模型。");}
            return s;
        }
    }
}
