using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace ThisBit {
    internal sealed class InsightsView : TableLayoutPanel {
        sealed class Totals {
            public int Deliveries;
            public double Minutes;
            public readonly Dictionary<DateTime,int> Days=new Dictionary<DateTime,int>();
        }
        readonly Label values=new Label{AutoSize=true,ForeColor=Ui.Ink,Dock=DockStyle.Top};
        readonly Panel calendar=new Panel{Dock=DockStyle.Fill,AccessibleName="近十二周交付活动"};
        Totals totals=new Totals();
        readonly Button usage;
        int revision;
        public InsightsView(){
            Dock=DockStyle.Fill;AutoSize=true;ColumnCount=1;RowCount=3;Padding=new Padding(14,8,14,8);Margin=Padding.Empty;BackColor=Ui.Surface;
            RowStyles.Add(new RowStyle(SizeType.AutoSize));RowStyles.Add(new RowStyle(SizeType.AutoSize));RowStyles.Add(new RowStyle(SizeType.Percent,100));
            var header=Ui.Row(new Label{Text="使用洞察",AutoSize=true,ForeColor=Ui.Muted,Margin=new Padding(0,7,15,0)});
            usage=Ui.Button("模型用量",ShowUsage);usage.Name="ModelUsage";usage.MinimumSize=Size.Empty;
            header.Controls.Add(usage);Controls.Add(header,0,0);
            values.Font=new Font("Microsoft YaHei UI",12,FontStyle.Bold);Controls.Add(values,0,1);Controls.Add(calendar,0,2);
            calendar.Paint+=PaintCalendar;
        }
        public void Expand(bool value){
            calendar.Visible=value;calendar.MinimumSize=new Size(0,value?90:0);
            values.Margin=new Padding(3,value?12:0,3,value?16:2);
        }
        static Totals Read(string root){
            var result=new Totals();
            if(!Directory.Exists(root))return result;
            foreach(var dir in Directory.EnumerateDirectories(root)){
                string feedback=Path.Combine(dir,"feedback.md");
                if(!File.Exists(feedback) || !File.Exists(Path.Combine(dir,"session.json")))continue;
                try{
                    double seconds=0;
                    foreach(var line in File.ReadLines(feedback).Where(s=>s.StartsWith("- ["))){
                        int end=line.IndexOf(']');if(end<4)continue;
                        var range=line.Substring(3,end-3).Split('–');TimeSpan a,b;
                        if(range.Length==2 && TimeSpan.TryParse(range[0],CultureInfo.InvariantCulture,out a) &&
                            TimeSpan.TryParse(range[1],CultureInfo.InvariantCulture,out b))seconds+=Math.Max(0,(b-a).TotalSeconds);
                    }
                    var day=Directory.GetCreationTime(dir).Date;DateTime recorded;
                    var name=Path.GetFileName(dir);
                    if(name.Length>=8 && DateTime.TryParseExact(name.Substring(0,8),"yyyyMMdd",CultureInfo.InvariantCulture,DateTimeStyles.None,out recorded))day=recorded;
                    int count;result.Days.TryGetValue(day,out count);result.Days[day]=count+1;
                    result.Deliveries++;result.Minutes+=seconds/60;
                }catch(IOException){}catch(UnauthorizedAccessException){}
            }
            return result;
        }
        public async void Reload(string root){
            int id=++revision;
            try{
                var result=await Task.Run(()=>Read(root));if(IsDisposed || id!=revision)return;
                string length=result.Minutes>0 && result.Minutes<1?Math.Ceiling(result.Minutes*60)+" 秒":result.Minutes.ToString("0.#")+" 分钟";
                totals=result;values.Text=result.Deliveries+" 次交付       "+length+"讲解       "+result.Days.Count+" 天活跃";
                var rows=UsageLedger.Read();
                usage.Text=rows.Any(r=>r.WithTotal>0)?"模型用量  "+rows.Sum(r=>r.Total).ToString("N0")+" token":"模型用量";
                calendar.Invalidate();
            }catch(IOException){}catch(UnauthorizedAccessException){}
        }
        void ShowUsage(){
            try{
                using(var view=new Form()){
                    Ui.Style(view,"模型用量 · OneGo",540,390);
                    var body=new TextBox{Multiline=true,ReadOnly=true,Dock=DockStyle.Fill,ScrollBars=ScrollBars.Vertical,BorderStyle=BorderStyle.None,
                        BackColor=Color.White,Text=UsageLedger.Format(UsageLedger.Read()).Replace("\n",Environment.NewLine)};
                    view.Padding=new Padding(22);view.Controls.Add(body);var title=Ui.Heading("模型用量");title.Dock=DockStyle.Top;view.Controls.Add(title);
                    view.ShowDialog(FindForm());
                }
            }catch(Exception e){Ui.Error(e);}
        }
        void PaintCalendar(object sender,PaintEventArgs e){
            var today=DateTime.Today;
            var first=today.AddDays(-((int)today.DayOfWeek+6)%7-77);
            int cell=Math.Min(18,Math.Min((calendar.Height-18)/7,(calendar.Width-16)/12));
            if(cell<5)return;
            for(int i=0;i<84;i++){
                var day=first.AddDays(i);if(day>today)break;
                int count;totals.Days.TryGetValue(day,out count);
                using(var ink=new SolidBrush(count==0?Ui.Line:count==1?Color.LightSteelBlue:Ui.Accent))
                    e.Graphics.FillRectangle(ink,3+(i/7)*cell,5+(i%7)*cell,cell-2,cell-2);
            }
            TextRenderer.DrawText(e.Graphics,"最近 12 周",Font,new Point(6+12*cell,4),Ui.Muted);
        }
    }
}
