using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace ThisBit {
    // Uses the same persisted session and marked frames that the clipboard formatter reads.
    internal sealed class HandoffView : TableLayoutPanel {
        readonly PictureBox image;
        readonly Label meta, stamp, quote, placeholder;
        readonly TableLayoutPanel body;
        readonly Panel stage;
        string lastDir;
        DateTime lastWrite;
        internal bool CanCopy {get;private set;}
        internal void Compact(bool value){
            meta.Visible=!value;
            Padding=new Padding(value?8:18);
            body.ColumnStyles[0].Width=value?24:57;body.ColumnStyles[1].Width=value?76:43;
            stamp.Margin=new Padding(0,0,0,value?2:10);
        }
        public HandoffView() {
            Dock=DockStyle.Fill; BackColor=Ui.Surface; Margin=Padding.Empty;
            Padding=new Padding(18); ColumnCount=1; RowCount=2;
            RowStyles.Add(new RowStyle(SizeType.AutoSize));RowStyles.Add(new RowStyle(SizeType.Percent,100));
            meta=new Label{AutoSize=true,ForeColor=Ui.Muted,Margin=new Padding(0,0,0,14)};
            Controls.Add(meta,0,0);
            body=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=2,RowCount=1,Margin=Padding.Empty};
            body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,57));body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,43));
            body.RowStyles.Add(new RowStyle(SizeType.Percent,100));Controls.Add(body,0,1);
            stage=new Panel{Dock=DockStyle.Fill,Margin=Padding.Empty,Padding=new Padding(6),BackColor=Color.FromArgb(224,226,242)};
            image=new PictureBox{Dock=DockStyle.Fill,SizeMode=PictureBoxSizeMode.Zoom,AccessibleName="交付给 agent 的标注截图"};
            placeholder=new Label{Dock=DockStyle.Fill,TextAlign=ContentAlignment.MiddleCenter,ForeColor=Ui.Muted};
            stage.Controls.Add(image);stage.Controls.Add(placeholder);body.Controls.Add(stage,0,0);
            var words=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=1,RowCount=2,Padding=new Padding(16,6,0,0),Margin=Padding.Empty};
            words.RowStyles.Add(new RowStyle(SizeType.AutoSize));words.RowStyles.Add(new RowStyle(SizeType.Percent,100));
            stamp=new Label{AutoSize=true,ForeColor=Ui.Accent,Margin=new Padding(0,0,0,10)};
            quote=new Label{Dock=DockStyle.Fill,AutoEllipsis=true,Font=new Font("Microsoft YaHei UI",13),Margin=Padding.Empty};
            words.Controls.Add(stamp,0,0);words.Controls.Add(quote,0,1);body.Controls.Add(words,1,0);
        }
        public void LoadSession(string dir,bool refresh=false) {
            DateTime modified=dir==null ? DateTime.MinValue : File.GetLastWriteTimeUtc(Path.Combine(dir,"session.json"));
            if(!refresh && dir==lastDir && lastWrite==modified && meta.Text.Length>0)return;
            lastDir=dir;lastWrite=modified;CanCopy=false;
            var old=image.Image;image.Image=null;if(old!=null)old.Dispose();
            stamp.Text="";quote.Text="";placeholder.Visible=true;
            meta.Text="最近的反馈";placeholder.Text="录制后在这里查看反馈";
            if(dir==null || !File.Exists(Path.Combine(dir,"session.json"))) {
                quote.Text="指向需要修改的位置，同时说出你的要求。";return;
            }
            try {
                var s=Session.Load(dir);
                bool video=File.Exists(Path.Combine(dir,"recording.mp4"));
                CanCopy=s.Output!=2 || video;
                meta.Text=Directory.GetCreationTime(dir).ToString("MM月dd日   HH:mm")+"     ·     "+s.Duration.ToString("0.#")+" 秒";
                if(s.State!="ready") {
                    placeholder.Text=video?"录像已保存":"源录像已不在本地";stamp.Text=video?"待处理":"历史记录";quote.Text=video?"点「重新处理」生成交付内容。":"";return;
                }
                var notes=s.Notes;
                var note=notes.OrderByDescending(n=>n.Frames.Count>0).ThenByDescending(n=>(n.Text??"").Length).FirstOrDefault();
                if(note==null){placeholder.Text=video?"MP4":"源录像已不在本地";stamp.Text="视频文件";quote.Text=video?"复制后可将录像交给 agent。":"";return;}
                var evidence=s.BriefFrames(dir);
                int count=evidence.Values.Sum(frames=>frames.Count);
                meta.Text+="     ·     "+notes.Count+" 段讲解"+(count>0?"   /   "+count+" 张关键图":"");
                stamp.Text=TimeSpan.FromSeconds(note.Start).ToString(@"mm\:ss")+"  –  "+TimeSpan.FromSeconds(note.End).ToString(@"mm\:ss");
                quote.Text=note.Text;placeholder.Text="讲解转写";
                var frame=evidence.ContainsKey(note) ? evidence[note].FirstOrDefault(f=>File.Exists(Path.Combine(dir,f.File))) : null;
                if(frame!=null) {
                    using(var source=Image.FromFile(Path.Combine(dir,frame.File)))
                        image.Image=new Bitmap(source,new Size(600,Math.Max(1,(int)(600.0*source.Height/source.Width))));
                    placeholder.Visible=false;
                }
            } catch(Exception) {
                placeholder.Text="预览暂不可用";quote.Text="从录制目录查看本地文件。";
            }
        }
        protected override void Dispose(bool disposing) {
            if(disposing && image.Image!=null)image.Image.Dispose();
            base.Dispose(disposing);
        }
    }
}
