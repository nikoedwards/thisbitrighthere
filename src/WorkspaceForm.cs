using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace ThisBit {
    public class WorkspaceForm : Form {
        const int NcHitTest=0x84, HitCaption=2, HitTop=12;
        [StructLayout(LayoutKind.Sequential)]
        struct MinMaxInfo {public Point Reserved,MaxSize,MaxPosition,MinTrackSize,MaxTrackSize;}
        CaptionStrip caption;
        protected override CreateParams CreateParams {
            get {
                var p=base.CreateParams;
                // Keep WS_THICKFRAME and the system menu for native resize and window commands.
                p.Style &= ~0x00c00000; // WS_CAPTION
                return p;
            }
        }

        protected void SetWorkspace(TableLayoutPanel body,string title,Color railColor) {
            caption=new CaptionStrip(this,body,title,railColor);
            Controls.Add(body);
            Controls.Add(caption);
            caption.SendToBack();
        }

        protected override void WndProc(ref Message m) {
            if(m.Msg==0x24 && caption!=null) { // WM_GETMINMAXINFO
                base.WndProc(ref m);
                var info=(MinMaxInfo)Marshal.PtrToStructure(m.LParam,typeof(MinMaxInfo));
                var screen=Screen.FromHandle(m.HWnd);
                var work=screen.WorkingArea;
                // A captionless thick frame maximizes across the taskbar by default.
                // The native max position already includes its invisible resize border.
                int borderX=Math.Max(0,-info.MaxPosition.X), borderY=Math.Max(0,-info.MaxPosition.Y);
                info.MaxPosition=new Point(work.Left-screen.Bounds.Left-borderX,work.Top-screen.Bounds.Top-borderY);
                info.MaxSize=new Point(work.Width+2*borderX,work.Height+2*borderY);
                Marshal.StructureToPtr(info,m.LParam,false);
                return;
            }
            if(m.Msg==NcHitTest && caption!=null) {
                long xy=m.LParam.ToInt64();
                var point=PointToClient(new Point((short)xy,(short)(xy>>16)));
                if(caption.Bounds.Contains(point)) {
                    int edge=Math.Max(4,caption.Height/8);
                    if(WindowState==FormWindowState.Normal && point.Y<edge) {
                        m.Result=(IntPtr)(point.X<edge ? 13 : point.X>=ClientSize.Width-edge ? 14 : HitTop);
                    } else m.Result=(IntPtr)HitCaption;
                    return;
                }
            }
            base.WndProc(ref m);
        }

        sealed class CaptionStrip : Panel {
            readonly TableLayoutPanel body;
            readonly Color railColor;
            readonly string title;
            readonly WorkspaceForm window;
            readonly Button maximize;
            readonly ToolTip tips=new ToolTip();
            readonly Font symbols=new Font("Segoe MDL2 Assets",9);
            readonly Font brand=new Font("Segoe UI",10,FontStyle.Bold);
            public CaptionStrip(WorkspaceForm window,TableLayoutPanel body,string title,Color railColor) {
                this.body=body;this.title=title;this.railColor=railColor;this.window=window;
                Dock=DockStyle.Top;Height=40;BackColor=Color.White;DoubleBuffered=true;
                AccessibleName=title;AccessibleRole=AccessibleRole.TitleBar;
                AddButton("最小化","\uE921",()=>window.WindowState=FormWindowState.Minimized);
                maximize=AddButton("最大化","\uE922",()=>window.WindowState=window.WindowState==FormWindowState.Maximized
                    ? FormWindowState.Normal : FormWindowState.Maximized);
                var close=AddButton("关闭","\uE8BB",window.Close);
                close.FlatAppearance.MouseOverBackColor=Color.FromArgb(255,223,224);
                close.FlatAppearance.MouseDownBackColor=Color.FromArgb(250,197,200);
                window.SizeChanged+=delegate{
                    bool expanded=window.WindowState==FormWindowState.Maximized;
                    maximize.Text=expanded?"\uE923":"\uE922";maximize.AccessibleName=expanded?"还原":"最大化";
                    tips.SetToolTip(maximize,maximize.AccessibleName);
                };
                body.Layout+=delegate{Invalidate();};
            }
            Button AddButton(string label,string glyph,Action action) {
                var button=new Button{Dock=DockStyle.Right,Width=43,Text=glyph,Font=symbols,
                    Name="窗口"+label,AccessibleName=label,FlatStyle=FlatStyle.Flat,ForeColor=Ui.Muted,
                    BackColor=Color.White,UseVisualStyleBackColor=false,TabStop=false};
                button.FlatAppearance.BorderSize=0;button.FlatAppearance.MouseOverBackColor=Ui.Side;
                button.Click+=delegate{action();};Controls.Add(button);button.SendToBack();
                tips.SetToolTip(button,label);return button;
            }
            protected override void OnPaint(PaintEventArgs e) {
                base.OnPaint(e);
                var widths=body.GetColumnWidths();
                if(widths.Length==0)return;
                var rail=new Rectangle(0,0,widths[0],Height);
                using(var brush=new SolidBrush(railColor))e.Graphics.FillRectangle(brush,rail);
                int inset=Height*2/5, iconSize=Height/2;
                if(window.Icon!=null)e.Graphics.DrawIcon(window.Icon,new Rectangle(inset,(Height-iconSize)/2,iconSize,iconSize));
                int x=inset+iconSize+Height/5;
                TextRenderer.DrawText(e.Graphics,title,brand,new Rectangle(x,0,Math.Max(0,rail.Width-x-3),Height),
                    railColor.GetBrightness()<.5f?Color.White:Ui.Ink,
                    TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine|TextFormatFlags.EndEllipsis);
            }
            protected override void WndProc(ref Message m) {
                // Let the window perform native dragging, double-click and system-menu handling.
                if(m.Msg==NcHitTest){m.Result=(IntPtr)(-1);return;}
                base.WndProc(ref m);
            }
            protected override void Dispose(bool disposing) {
                if(disposing){tips.Dispose();symbols.Dispose();brand.Dispose();}
                base.Dispose(disposing);
            }
        }
    }
}
