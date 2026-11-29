using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace ThisBit {
    internal class SoftButton : Button {
        public bool Outline;
        public string Glyph;
        protected override void OnPaint(PaintEventArgs e) {
            Color surface=Parent==null ? Color.White : Parent.BackColor;
            e.Graphics.Clear(surface);
            var bounds=new Rectangle(1,1,Width-3,Height-3);
            if(bounds.Width<10 || bounds.Height<10)return;
            using(var path=new GraphicsPath()) {
                int d=Math.Min(14,bounds.Height);
                path.AddArc(bounds.Left,bounds.Top,d,d,180,90);
                path.AddArc(bounds.Right-d,bounds.Top,d,d,270,90);
                path.AddArc(bounds.Right-d,bounds.Bottom-d,d,d,0,90);
                path.AddArc(bounds.Left,bounds.Bottom-d,d,d,90,90);
                path.CloseFigure();
                var fill=Enabled ? BackColor : Ui.Side;
                if(Enabled && ClientRectangle.Contains(PointToClient(Cursor.Position)))
                    fill=ControlPaint.Dark(fill,.05f);
                e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;
                using(var brush=new SolidBrush(fill))e.Graphics.FillPath(brush,path);
                if(Outline)using(var pen=new Pen(Ui.Line))e.Graphics.DrawPath(pen,path);
            }
            var area=ClientRectangle;
            var align=TextFormatFlags.HorizontalCenter;
            var tint=Enabled?ForeColor:SystemColors.GrayText;
            if(Glyph!=null) {
                var symbol=new Rectangle(10,0,26,Height);
                using(var font=new Font("Segoe MDL2 Assets",12))
                    TextRenderer.DrawText(e.Graphics,Glyph,font,symbol,tint,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter);
                area.X=43;area.Width-=49;align=TextFormatFlags.Left;
            }
            TextRenderer.DrawText(e.Graphics,Text,Font,area,tint,
                align|TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine|TextFormatFlags.EndEllipsis);
            if(Focused && ShowFocusCues)ControlPaint.DrawFocusRectangle(e.Graphics,Rectangle.Inflate(bounds,-4,-4));
        }
        protected override void OnMouseEnter(EventArgs e){base.OnMouseEnter(e);Invalidate();}
        protected override void OnMouseLeave(EventArgs e){base.OnMouseLeave(e);Invalidate();}
    }

    internal sealed class WorkspaceShell : TableLayoutPanel {
        readonly TableLayoutPanel rail;
        readonly FlowLayoutPanel links;
        readonly Panel content=new Panel { Dock=DockStyle.Fill, BackColor=Color.White, Margin=Padding.Empty };
        readonly Dictionary<Button,Control> views=new Dictionary<Button,Control>();
        static readonly Color railInk=Color.FromArgb(36,40,65),railActive=Color.FromArgb(65,68,104);
        public WorkspaceShell(string title,Icon icon) {
            Dock=DockStyle.Fill; Margin=Padding.Empty; ColumnCount=2; RowCount=1;
            ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,184));ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
            RowStyles.Add(new RowStyle(SizeType.Percent,100));
            rail=new TableLayoutPanel{Dock=DockStyle.Fill,BackColor=railInk,Padding=new Padding(12,20,12,14),Margin=Padding.Empty,ColumnCount=1,RowCount=3};
            rail.RowStyles.Add(new RowStyle(SizeType.Absolute,62));rail.RowStyles.Add(new RowStyle(SizeType.Percent,100));rail.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            var brand=Ui.Row(new PictureBox{Size=new Size(26,26),Image=icon.ToBitmap(),SizeMode=PictureBoxSizeMode.Zoom,Margin=new Padding(2,4,6,0)},
                new Label{Text=title,AutoSize=true,ForeColor=Color.White,Font=new Font("Segoe UI",11,FontStyle.Bold),Margin=new Padding(0,5,0,0)});
            rail.Controls.Add(brand,0,0);
            links=new FlowLayoutPanel{Dock=DockStyle.Fill,FlowDirection=FlowDirection.TopDown,WrapContents=false,Margin=Padding.Empty};
            rail.Controls.Add(links,0,1);Controls.Add(rail,0,0);Controls.Add(content,1,0);
        }
        public Button Page(string name,Control view,string glyph,Action entered=null) {
            var button=Link(name,glyph,()=>ShowPage(view,entered));
            button.Name="Page"+name;
            links.Controls.Add(button);views[button]=view;
            view.Dock=DockStyle.Fill;content.Controls.Add(view);
            if(views.Count==1)ShowPage(view,entered);else view.Visible=false;
            return button;
        }
        void ShowPage(Control selected,Action entered) {
            foreach(var pair in views) {
                bool active=pair.Value==selected;
                pair.Value.Visible=active;pair.Key.BackColor=active ? railActive : railInk;
                pair.Key.ForeColor=active ? Color.White : Color.FromArgb(214,218,236);
            }
            selected.BringToFront();
            if(entered!=null)entered();
        }
        static Button Link(string title,string glyph,Action activate) {
            var b=Ui.Button(title,activate);b.Width=150;b.Height=42;b.AutoSize=false;b.BackColor=railInk;b.ForeColor=Color.FromArgb(214,218,236);
            ((SoftButton)b).Outline=false;((SoftButton)b).Glyph=glyph;return b;
        }
        public Button Footer(string name,Action action) {
            var b=Link(name,"\uE713",action);rail.Controls.Add(b,0,2);return b;
        }
        public void AddPageFooter(Control footer) {
            var column=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=1,RowCount=2,Margin=Padding.Empty};
            column.RowStyles.Add(new RowStyle(SizeType.Percent,100));column.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            Controls.Remove(content);column.Controls.Add(content,0,0);column.Controls.Add(footer,0,1);Controls.Add(column,1,0);
        }
    }
}
