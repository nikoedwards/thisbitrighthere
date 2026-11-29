using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace ThisBit {
    public class Preview : WorkspaceForm {
        readonly string dir,video;
        readonly Session session;
        readonly ListBox list=new ListBox { Dock=DockStyle.Fill };
        readonly ComboBox frames=new ComboBox {DropDownStyle=ComboBoxStyle.DropDownList,Width=100};
        readonly PictureBox pic=new PictureBox {Dock=DockStyle.Fill,SizeMode=PictureBoxSizeMode.Zoom,BackColor=Color.FromArgb(35,39,41)};
        readonly NumericUpDown time=new NumericUpDown {DecimalPlaces=2,Increment=.10m,Width=85};
        readonly TextBox words=new TextBox {Dock=DockStyle.Fill,Multiline=true,ScrollBars=ScrollBars.Vertical};
        readonly TextBox observation=new TextBox {Dock=DockStyle.Fill};
        readonly List<string> staged=new List<string>();
        bool loading,committed;
        Note Note {get{return list.SelectedIndex<0 ? null : session.Notes[list.SelectedIndex];}}
        Frame Frame {get{return Note==null || frames.SelectedIndex<0 ? null : Note.Frames[frames.SelectedIndex];}}
        readonly string prompt;
        public Preview(string path,string prompt=null) {
            this.prompt=prompt;
            dir=path;session=Session.Load(dir);video=Path.Combine(dir,"recording.mp4");
            foreach(var n in session.Notes)n.Frames.RemoveAll(f=>!File.Exists(Path.Combine(dir,f.File)));
            bool hasVideo=File.Exists(video);
            Ui.Style(this,"预览反馈 · OneGo",920,610);MinimumSize=new Size(660,420);
            var grid=new TableLayoutPanel {Dock=DockStyle.Fill,ColumnCount=2,RowCount=1,Margin=Padding.Empty};
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,208));grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
            Icon=Icon.ExtractAssociatedIcon(typeof(Preview).Assembly.Location);
            grid.RowStyles.Add(new RowStyle(SizeType.Percent,100));SetWorkspace(grid,"反馈预览",Ui.Side);
            var rail=new Panel{Dock=DockStyle.Fill,BackColor=Ui.Side,Padding=new Padding(12,18,12,12),Margin=Padding.Empty};
            var railTitle=new Label{Dock=DockStyle.Top,Text="讲解片段",Height=42,Font=new Font(Font,FontStyle.Bold)};
            list.BorderStyle=BorderStyle.None;list.BackColor=Ui.Side;list.DrawMode=DrawMode.OwnerDrawFixed;
            list.ItemHeight=Math.Max(54,list.Font.Height*2+14);
            list.DrawItem+=delegate(object sender,DrawItemEventArgs e) {
                if(e.Index<0 || e.Index>=session.Notes.Count)return;
                var note=session.Notes[e.Index];bool selected=(e.State&DrawItemState.Selected)!=0;
                using(var brush=new SolidBrush(selected ? Ui.Selected : Ui.Side)) e.Graphics.FillRectangle(brush,e.Bounds);
                var box=Rectangle.Inflate(e.Bounds,-7,-4);
                TextRenderer.DrawText(e.Graphics,Session.Stamp(note.Start),list.Font,new Rectangle(box.X,box.Y,box.Width,list.Font.Height+1),Ui.Accent,TextFormatFlags.EndEllipsis);
                box.Y+=list.Font.Height+3;box.Height=list.Font.Height+3;
                TextRenderer.DrawText(e.Graphics,note.Text,list.Font,box,Ui.Ink,TextFormatFlags.EndEllipsis|TextFormatFlags.SingleLine);
                if((e.State&DrawItemState.Focus)!=0)e.DrawFocusRectangle();
            };
            rail.Controls.Add(list);rail.Controls.Add(railTitle);grid.Controls.Add(rail,0,0);
            var pane=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=1,RowCount=7,Padding=new Padding(18,15,18,10)};
            pane.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
            bool hasImages=session.Notes.Any(n=>n.Frames.Count>0);
            pane.RowStyles.Add(new RowStyle(SizeType.AutoSize));pane.RowStyles.Add(new RowStyle(hasImages?SizeType.Percent:SizeType.Absolute,hasImages?100:0));
            pane.RowStyles.Add(new RowStyle(SizeType.AutoSize));pane.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            pane.RowStyles.Add(new RowStyle(hasImages?SizeType.Absolute:SizeType.Percent,hasImages?82:100));pane.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            pane.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            grid.Controls.Add(pane,1,0);
            pic.Visible=hasImages;pane.Controls.Add(pic,0,1);time.Maximum=(decimal)session.Duration;
            var replace=Ui.Button("换到这一帧",()=>EditFrame(null));replace.Enabled=time.Enabled=hasVideo;
            var tools=Ui.Row(frames,new Label{Text="秒",AutoSize=true},time,replace);
            tools.Visible=hasImages;pane.Controls.Add(tools,0,2);
            pane.Controls.Add(new Label{AutoSize=true,Text=session.Output==2?"视频文件":"讲解原话",ForeColor=Ui.Muted,Margin=new Padding(3,8,3,3)},0,3);
            words.BorderStyle=BorderStyle.FixedSingle;pane.Controls.Add(words,0,4);
            if(session.Notes.Any(n=>!String.IsNullOrEmpty(n.Observation))) {
                var context=new TableLayoutPanel{Dock=DockStyle.Top,ColumnCount=2,AutoSize=true};
                context.Controls.Add(new Label{AutoSize=true,Text="画面说明（模型）"},0,0);
                context.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));context.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
                context.Controls.Add(observation,1,0);pane.Controls.Add(context,0,5);
                observation.TextChanged+=delegate{if(!loading && Note!=null)Note.Observation=observation.Text;};
            }
            var remove=Ui.Button("删除本条",RemoveNote);remove.Visible=session.Output!=2;
            var play=Ui.Button("播放录像",()=>Process.Start(video));play.Enabled=hasVideo;
            var save=Ui.Button("保存并复制",Commit,true);save.Enabled=session.Output!=2 || hasVideo;
            pane.Controls.Add(Ui.Row(save,play,remove,Ui.Button("关闭",Close)),0,6);
            words.TextChanged+=delegate{if(!loading && Note!=null){Note.Text=words.Text;list.Invalidate();}};
            list.SelectedIndexChanged+=delegate{LoadNote();};frames.SelectedIndexChanged+=delegate{ShowFrame();};
            pic.MouseClick+=delegate(object o,MouseEventArgs e) {
                if(!hasVideo || Frame==null || pic.Image==null) return;
                double scale=Math.Min((double)pic.ClientSize.Width/pic.Image.Width,(double)pic.ClientSize.Height/pic.Image.Height);
                double w=pic.Image.Width*scale,h=pic.Image.Height*scale;
                double x=(e.X-(pic.ClientSize.Width-w)/2)/w,y=(e.Y-(pic.ClientSize.Height-h)/2)/h;
                if(x>=0 && x<=1 && y>=0 && y<=1) EditFrame(new PointF((float)x,(float)y));
            };
            ReloadList(0);
            if(session.Output==2) {words.Text=hasVideo?video:"源录像已不在本地。";words.ReadOnly=true;}
            new ToolTip().SetToolTip(pic,"点击画面可移动红圈");
        }
        void ReloadList(int selection) {
            list.Items.Clear(); foreach(var n in session.Notes)list.Items.Add(Session.Stamp(n.Start)+"  "+n.Text);
            if(list.Items.Count>0)list.SelectedIndex=Math.Min(selection,list.Items.Count-1);else LoadNote();
        }
        void LoadNote() {
            loading=true;
            try {
                words.Text=Note==null ? "" : Note.Text;observation.Text=Note==null ? "" : Note.Observation;frames.Items.Clear();
                if(Note!=null)for(int i=0;i<Note.Frames.Count;i++)frames.Items.Add("图 "+(i+1));
                if(frames.Items.Count>0)frames.SelectedIndex=0;else ShowFrame();
            } finally {loading=false;}
        }
        void ShowFrame() {
            var old=pic.Image;pic.Image=null;if(old!=null)old.Dispose();
            if(Frame==null)return;
            using(var img=Image.FromFile(Path.Combine(dir,Frame.File)))pic.Image=new Bitmap(img);
            time.Value=Math.Min(time.Maximum,(decimal)Frame.Time);
        }
        void EditFrame(PointF? position) {
            if(Frame==null)return;
            try {
                var edited=new Frame {Time=(double)time.Value,X=position.HasValue ? position.Value.X : Frame.X,
                    Y=position.HasValue ? position.Value.Y : Frame.Y,Mark=position.HasValue || Frame.Mark,
                    Trail=position.HasValue || Math.Abs((double)time.Value-Frame.Time)>.011?null:Frame.Trail,
                    File="edit-"+Guid.NewGuid().ToString("N")+".png"};
                string target=Path.Combine(dir,edited.File);staged.Add(target);
                Media.Render(video,edited,target,session.Duration);
                Note.Frames[frames.SelectedIndex]=edited;ShowFrame();
            }catch(Exception e){Ui.Error(e);}
        }
        void RemoveNote() {
            if(Note==null)return;int i=list.SelectedIndex;session.Notes.RemoveAt(i);ReloadList(i);
        }
        void Commit() {
            try {
                Feedback.Save(dir,session,prompt);committed=true;MainWindow.Copy(dir,session,prompt);
                DialogResult=DialogResult.OK;
            } catch(Exception e){Ui.Error(e);}
        }
        protected override void OnFormClosed(FormClosedEventArgs e) {
            if(pic.Image!=null)pic.Image.Dispose();
            foreach(var p in staged)if(!committed || !session.Notes.SelectMany(n=>n.Frames).Any(f=>Path.Combine(dir,f.File)==p))File.Delete(p);
            base.OnFormClosed(e);
        }
    }
}
