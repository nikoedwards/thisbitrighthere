using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace ThisBit {
    public class Preview : Form {
        readonly string dir,video;
        readonly Session session;
        readonly ListBox list=new ListBox { Dock=DockStyle.Fill };
        readonly ComboBox frames=new ComboBox {DropDownStyle=ComboBoxStyle.DropDownList,Width=100};
        readonly PictureBox pic=new PictureBox {Dock=DockStyle.Fill,SizeMode=PictureBoxSizeMode.Zoom,BackColor=Color.FromArgb(35,39,41)};
        readonly NumericUpDown time=new NumericUpDown {DecimalPlaces=2,Increment=.10m,Width=85};
        readonly TextBox words=new TextBox {Dock=DockStyle.Fill,Multiline=true,ScrollBars=ScrollBars.Vertical};
        readonly List<string> staged=new List<string>();
        bool loading,committed;
        Note Note {get{return list.SelectedIndex<0 ? null : session.Notes[list.SelectedIndex];}}
        Frame Frame {get{return Note==null || frames.SelectedIndex<0 ? null : Note.Frames[frames.SelectedIndex];}}
        public Preview(string path) {
            dir=path;session=Session.Load(dir);video=Path.Combine(dir,"recording.mp4");
            Ui.Style(this,"预览反馈 · This Bit Right Here",920,610);MinimumSize=new Size(660,420);
            var grid=new TableLayoutPanel {Dock=DockStyle.Fill,ColumnCount=2,RowCount=4,Padding=new Padding(12)};
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,25));grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,75));
            grid.RowStyles.Add(new RowStyle(SizeType.Percent,100));grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            grid.RowStyles.Add(new RowStyle(SizeType.Absolute,76));grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            Controls.Add(grid);grid.Controls.Add(list,0,0);grid.SetRowSpan(list,3);grid.Controls.Add(pic,1,0);
            time.Maximum=(decimal)session.Duration;
            grid.Controls.Add(Ui.Row(frames,new Label{Text="秒",AutoSize=true},time,Ui.Button("换到这一帧",()=>EditFrame(null))),1,1);
            grid.Controls.Add(words,1,2);
            var row=Ui.Row(Ui.Button("保存并复制",Commit,true),Ui.Button("播放录像",()=>Process.Start(video)),
                Ui.Button("删除本条",RemoveNote),Ui.Button("关闭",Close));
            grid.Controls.Add(row,0,3);grid.SetColumnSpan(row,2);
            words.TextChanged+=delegate{if(!loading && Note!=null) Note.Text=words.Text;};
            list.SelectedIndexChanged+=delegate{LoadNote();};frames.SelectedIndexChanged+=delegate{ShowFrame();};
            pic.MouseClick+=delegate(object o,MouseEventArgs e) {
                if(Frame==null || pic.Image==null) return;
                double scale=Math.Min((double)pic.ClientSize.Width/pic.Image.Width,(double)pic.ClientSize.Height/pic.Image.Height);
                double w=pic.Image.Width*scale,h=pic.Image.Height*scale;
                double x=(e.X-(pic.ClientSize.Width-w)/2)/w,y=(e.Y-(pic.ClientSize.Height-h)/2)/h;
                if(x>=0 && x<=1 && y>=0 && y<=1) EditFrame(new PointF((float)x,(float)y));
            };
            ReloadList(0);
            if(session.Output==2) {words.Text=video;words.ReadOnly=true;}
            new ToolTip().SetToolTip(pic,"点击画面可移动红圈");
        }
        void ReloadList(int selection) {
            list.Items.Clear(); foreach(var n in session.Notes)list.Items.Add(Session.Stamp(n.Start)+"  "+n.Text);
            if(list.Items.Count>0)list.SelectedIndex=Math.Min(selection,list.Items.Count-1);else LoadNote();
        }
        void LoadNote() {
            loading=true;
            try {
                words.Text=Note==null ? "" : Note.Text;frames.Items.Clear();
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
                Feedback.Save(dir,session);committed=true;MainWindow.Copy(dir,session);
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
