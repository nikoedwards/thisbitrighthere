using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace ThisBit {
    internal sealed class HistoryView : TableLayoutPanel {
        readonly ListView list;
        readonly Button preview,video,retry;
        readonly Label empty;
        bool available=true;
        string Selected { get {return list.SelectedItems.Count==0 ? null : (string)list.SelectedItems[0].Tag;} }
        public HistoryView(Action<string> open,Action<string> process) {
            ColumnCount=1;RowCount=3;Padding=new Padding(28,24,28,18);
            RowStyles.Add(new RowStyle(SizeType.AutoSize));RowStyles.Add(new RowStyle(SizeType.Percent,100));RowStyles.Add(new RowStyle(SizeType.AutoSize));
            Controls.Add(Ui.Heading("历史记录"),0,0);
            var body=new Panel{Dock=DockStyle.Fill};
            list=new ListView{Name="SessionList",Dock=DockStyle.Fill,View=View.Details,BorderStyle=BorderStyle.None,FullRowSelect=true,
                HideSelection=false,MultiSelect=false,HeaderStyle=ColumnHeaderStyle.Nonclickable,AccessibleName="录制历史"};
            list.Columns.Add("录制时间",160);list.Columns.Add("状态",148);list.Columns.Add("反馈内容",290);
            list.Resize+=delegate{list.Columns[2].Width=Math.Max(100,list.ClientSize.Width-list.Columns[0].Width-list.Columns[1].Width-20);};
            empty=new Label{Text="还没有录制记录",ForeColor=Ui.Muted,Dock=DockStyle.Fill,TextAlign=ContentAlignment.MiddleCenter};
            body.Controls.Add(list);body.Controls.Add(empty);Controls.Add(body,0,1);
            preview=Ui.Button("预览反馈",()=>open(Selected),true);
            retry=Ui.Button("重新处理",()=>process(Selected));
            preview.Name="PreviewSelected";retry.Name="RetrySelected";
            video=Ui.Button("播放录像",()=>{
                try{System.Diagnostics.Process.Start(Path.Combine(Selected,"recording.mp4"));}catch(Exception e){Ui.Error(e);}
            });
            Controls.Add(Ui.Row(preview,video,retry),0,2);
            list.SelectedIndexChanged+=delegate{SyncActions();};
            list.DoubleClick+=delegate{if(preview.Enabled)preview.PerformClick();else if(video.Enabled)video.PerformClick();};
        }
        public void SetAvailable(bool value) {available=value;SyncActions();}
        void SyncActions() {
            string dir=Selected;
            preview.Enabled=available && dir!=null && File.Exists(Path.Combine(dir,"feedback.md"));
            video.Enabled=retry.Enabled=available && dir!=null && File.Exists(Path.Combine(dir,"recording.mp4"));
        }
        public void Reload(string root) {
            var selected=Selected;list.BeginUpdate();
            try {
                list.Items.Clear();
                if(Directory.Exists(root)) foreach(var dir in Directory.GetDirectories(root).OrderByDescending(Path.GetFileName)) {
                    if(!File.Exists(Path.Combine(dir,"session.json")))continue;
                    string feedback=Path.Combine(dir,"feedback.md");
                    string summary="";
                    if(File.Exists(feedback)) {
                        try {
                            string first=File.ReadLines(feedback).FirstOrDefault(l=>l.StartsWith("- ["));
                            summary=first==null ? "视频" : first.Substring(first.IndexOf(']')+1).Trim();
                        } catch(IOException) { }
                    }
                    bool missingVideo=!File.Exists(Path.Combine(dir,"recording.mp4"));
                    bool missingFrames=MissingBriefFrames(dir);
                    string state=missingVideo?(missingFrames?"缺录像和截图":"无源录像"):(missingFrames?"缺截图":File.Exists(feedback)?"已完成":"待处理");
                    var row=new ListViewItem(new[]{Directory.GetCreationTime(dir).ToString("yyyy-MM-dd  HH:mm:ss"),state,summary}){Tag=dir};
                    list.Items.Add(row);if(dir==selected)row.Selected=true;
                }
                if(list.Items.Count>0 && list.SelectedItems.Count==0)list.Items[0].Selected=true;
                empty.Visible=list.Items.Count==0;list.Visible=!empty.Visible;
            }catch(IOException e){Ui.Error(e);}
            catch(UnauthorizedAccessException e){Ui.Error(e);}
            finally{list.EndUpdate();SyncActions();}
        }
        static bool MissingBriefFrames(string dir){
            string brief=Path.Combine(dir,"agent-brief.md");
            if(!File.Exists(brief))return false;
            string prefix=Path.GetFullPath(dir)+Path.DirectorySeparatorChar;
            foreach(var line in File.ReadLines(brief).Where(l=>l.StartsWith("  - 图 "))){
                int start=line.IndexOf(prefix,StringComparison.OrdinalIgnoreCase);
                if(start<0)continue;
                string path=line.Substring(start).TrimEnd();
                if(path.EndsWith(".png",StringComparison.OrdinalIgnoreCase) && path.IndexOf("..",prefix.Length,StringComparison.Ordinal)<0 && !File.Exists(path))return true;
            }
            return false;
        }
    }
}
