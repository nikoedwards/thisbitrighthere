using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace ThisBit {
    // Modeless capture feedback stays on the recording monitor without taking keyboard focus.
    internal sealed class CapturePopup : Form {
        [DllImport("user32.dll")] static extern bool SetWindowDisplayAffinity(IntPtr window,uint affinity);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr window,IntPtr after,int x,int y,int width,int height,uint flags);
        static readonly Color Surface=Color.FromArgb(29,30,34), Secondary=Color.FromArgb(188,190,199);
        readonly Screen screen;
        readonly int radius,designHeight;
        readonly Timer dismiss=new Timer();
        readonly ToolTip tips=new ToolTip();
        readonly float[] levels=new float[14];
        Label clock,caption;
        Rectangle wave;

        CapturePopup(Screen screen,Size size,int radius) {
            this.screen=screen;this.radius=radius;designHeight=size.Height;
            FormBorderStyle=FormBorderStyle.None;StartPosition=FormStartPosition.Manual;
            ShowInTaskbar=false;DoubleBuffered=true;BackColor=Surface;ForeColor=Color.White;
            AutoScaleDimensions=new SizeF(96,96);AutoScaleMode=AutoScaleMode.Dpi;
            Font=new Font("Microsoft YaHei UI",9);ClientSize=size;Location=screen.WorkingArea.Location;
            dismiss.Tick+=delegate{if(!Bounds.Contains(Cursor.Position))Close();};
        }
        protected override bool ShowWithoutActivation {get{return true;}}
        protected override CreateParams CreateParams {get{var p=base.CreateParams;p.ExStyle|=0x08000080;return p;}}
        protected override void WndProc(ref Message m) {
            if(m.Msg==0x21){m.Result=(IntPtr)3;return;} // MA_NOACTIVATE, deliver the click
            base.WndProc(ref m);
        }
        protected override void OnLoad(EventArgs e) {
            base.OnLoad(e);
            var area=screen.WorkingArea;
            Location=new Point(area.Left+(area.Width-Width)/2,area.Bottom-Height-18);
            int r=Math.Min(Height,2*radius*Height/designHeight);
            using(var p=Outline(new Rectangle(0,0,Width,Height),Math.Max(2,r)))Region=new Region(p);
            SetWindowDisplayAffinity(Handle,0x11);
            SetWindowPos(Handle,new IntPtr(-1),0,0,0,0,0x13); // topmost, no activation, move or resize
        }
        static GraphicsPath Outline(Rectangle box,int diameter) {
            var path=new GraphicsPath();
            path.AddArc(box.Left,box.Top,diameter,diameter,180,90);
            path.AddArc(box.Right-diameter,box.Top,diameter,diameter,270,90);
            path.AddArc(box.Right-diameter,box.Bottom-diameter,diameter,diameter,0,90);
            path.AddArc(box.Left,box.Bottom-diameter,diameter,diameter,90,90);
            path.CloseFigure();return path;
        }
        Label Line(string text,Rectangle bounds,Color color,float size,bool bold=false) {
            var label=new Label{Text=text,Bounds=bounds,ForeColor=color,BackColor=Surface,
                TextAlign=ContentAlignment.MiddleLeft,AutoEllipsis=true,UseMnemonic=false,
                Font=new Font(Font.FontFamily,size,bold?FontStyle.Bold:FontStyle.Regular)};
            Controls.Add(label);return label;
        }
        void Button(string name,string text,Rectangle bounds,Color fill,Color ink,Action action) {
            var button=new PopupButton{Text=text,AccessibleName=name,Name=name,Bounds=bounds,BackColor=fill,
                ForeColor=ink,FlatStyle=FlatStyle.Flat,TabStop=false,Cursor=Cursors.Hand};
            if(text.Length==1)button.Font=new Font("Segoe UI Symbol",13);
            button.FlatAppearance.BorderSize=0;
            button.Click+=delegate{action();};tips.SetToolTip(button,name);Controls.Add(button);
        }
        sealed class PopupButton : Button {
            protected override void OnPaint(PaintEventArgs e) {
                e.Graphics.Clear(Surface);e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;
                var box=new Rectangle(0,0,Width-1,Height-1);
                var fill=ClientRectangle.Contains(PointToClient(Cursor.Position))?ControlPaint.Light(BackColor,.12f):BackColor;
                using(var p=Outline(box,box.Height))using(var b=new SolidBrush(fill))e.Graphics.FillPath(b,p);
                TextRenderer.DrawText(e.Graphics,Text,Font,ClientRectangle,ForeColor,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine);
            }
        }
        internal static CapturePopup Recording(Screen screen,bool escape,Action cancel,Action finish) {
            var p=new CapturePopup(screen,new Size(204,48),24){Text="正在录制"};
            p.Button(escape?"取消录制 (Esc)":"取消录制","×",new Rectangle(8,8,32,32),Color.FromArgb(66,67,73),Color.White,cancel);
            p.clock=p.Line("00:00",new Rectangle(110,5,54,20),Color.White,9);
            p.Line(escape?"Esc 取消":"录制中",new Rectangle(110,23,54,19),Secondary,7);
            p.Button("完成录制","✓",new Rectangle(164,8,32,32),Color.White,Surface,finish);
            p.wave=new Rectangle(49,8,58,32);
            return p;
        }
        internal void Meter(double seconds,float level) {
            if(clock==null || IsDisposed)return;
            clock.Text=TimeSpan.FromSeconds(seconds).ToString(seconds>=3600?@"h\:mm\:ss":@"mm\:ss");
            Array.Copy(levels,1,levels,0,levels.Length-1);levels[levels.Length-1]=level;
            Invalidate();
        }
        protected override void OnPaint(PaintEventArgs e) {
            base.OnPaint(e);if(clock==null)return;
            float scale=ClientSize.Width/204f;
            e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;
            using(var pen=new Pen(Color.White,2*scale)){
                pen.StartCap=pen.EndCap=LineCap.Round;
                for(int i=0;i<levels.Length;i++){
                    float x=(wave.X+2+4*i)*scale,mid=(wave.Y+wave.Height/2)*scale,h=(1+levels[i]*12)*scale;
                    e.Graphics.DrawLine(pen,x,mid-h,x,mid+h);
                }
            }
        }
        internal static CapturePopup Progress(Screen screen,string text,int timeout=0) {
            var p=new CapturePopup(screen,new Size(224,40),20){Text=text};
            p.caption=p.Line(text,new Rectangle(12,2,200,36),Color.White,9);
            p.caption.TextAlign=ContentAlignment.MiddleCenter;
            if(timeout>0){p.dismiss.Interval=timeout;p.dismiss.Start();}
            return p;
        }
        internal void ProgressText(string text){if(caption!=null && !IsDisposed)caption.Text=text;}
        internal static CapturePopup ConfirmAnalysis(Screen screen,double duration,int limit,Action<bool> choose) {
            var p=new CapturePopup(screen,new Size(360,158),14){Text="长录像待确认"};
            p.Line("录像已保存 · "+Session.Stamp(duration),new Rectangle(16,10,332,29),Color.White,12,true);
            p.Line("超过 "+limit+" 秒。分析会调用模型，可能产生费用。",new Rectangle(16,46,334,27),Secondary,9);
            p.Line("也可以先保留录像，稍后从历史记录处理。",new Rectangle(16,72,334,23),Secondary,9);
            p.Button("仅保存录像","仅保存录像",new Rectangle(16,109,108,32),Color.FromArgb(58,59,67),Color.White,()=>choose(false));
            p.Button("开始分析","开始分析",new Rectangle(137,109,108,32),Color.White,Surface,()=>choose(true));
            p.FormClosed+=delegate{choose(false);};
            return p;
        }
        Button pauseButton;
        internal static CapturePopup Processing(Screen screen,Action toggle) {
            var p=new CapturePopup(screen,new Size(348,50),20){Text="处理录像"};
            p.caption=p.Line("准备分析…",new Rectangle(14,4,240,42),Color.White,9);
            p.Button("暂停处理","暂停处理",new Rectangle(254,9,83,32),Color.White,Surface,toggle);
            p.pauseButton=(Button)p.Controls["暂停处理"];
            return p;
        }
        internal void PauseState(bool paused,string progress){
            if(pauseButton==null || IsDisposed)return;
            pauseButton.Text=pauseButton.AccessibleName=paused?"继续处理":"暂停处理";
            tips.SetToolTip(pauseButton,pauseButton.Text);
            ProgressText(paused?"已暂停新请求 · 已发请求可能计费":progress);
        }
        internal static CapturePopup Result(Screen screen,string title,string summary,string excerpt,Action preview,Action copy) {
            int extra=String.IsNullOrWhiteSpace(excerpt)?0:26;
            var p=new CapturePopup(screen,new Size(316,148+extra),14){Text=title};
            p.Line("This Bit Right Here",new Rectangle(18,10,240,21),Secondary,8,true);
            p.Line(title,new Rectangle(18,35,280,29),Color.White,13,true);
            p.Line(summary,new Rectangle(18,65,280,25),Secondary,9);
            if(extra>0)p.Line(excerpt.Replace('\r',' ').Replace('\n',' '),new Rectangle(18,90,280,23),Color.White,9);
            p.Button("关闭提示","×",new Rectangle(278,9,28,28),Surface,Secondary,p.Close);
            p.Button("预览结果","预览结果",new Rectangle(18,101+extra,92,32),Color.FromArgb(58,59,67),Color.White,()=>{p.Close();preview();});
            p.Button("复制给 agent","复制给 agent",new Rectangle(119,101+extra,120,32),Color.White,Surface,()=>{copy();p.Close();});
            p.dismiss.Interval=10000;p.dismiss.Start();return p;
        }
        protected override void Dispose(bool disposing){if(disposing){dismiss.Dispose();tips.Dispose();}base.Dispose(disposing);}
    }
}
