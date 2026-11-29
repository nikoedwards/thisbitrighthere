using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace ThisBit {
    internal sealed class WelcomeWindow : WorkspaceForm {
        internal WelcomeWindow(string hotkey){
            Ui.Style(this,"欢迎使用 OneGo",800,505);MinimumSize=new Size(710,460);
            Icon=Icon.ExtractAssociatedIcon(typeof(WelcomeWindow).Assembly.Location);
            var grid=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=2,RowCount=4,Padding=new Padding(24,14,24,14)};
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,55));grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,45));
            grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            grid.RowStyles.Add(new RowStyle(SizeType.Percent,100));grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            SetWorkspace(grid,"OneGo",Color.White);
            var title=Ui.Heading("指着屏幕说，一口气交代清楚。");grid.Controls.Add(title,0,0);grid.SetColumnSpan(title,2);
            var intro=new Label{Text="把屏幕、鼠标和讲解变成一份带标注的反馈，直接粘贴给 Codex 或 Claude Code。",AutoSize=true,Margin=new Padding(0,0,0,18)};
            grid.Controls.Add(intro,0,1);grid.SetColumnSpan(intro,2);
            var evidence=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=1,RowCount=2,BackColor=Ui.Surface,Padding=new Padding(10)};
            evidence.RowStyles.Add(new RowStyle(SizeType.Percent,100));evidence.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            var preview=new PictureBox{Dock=DockStyle.Fill,SizeMode=PictureBoxSizeMode.Zoom,AccessibleName="示例反馈的标注截图"};
            using(var stream=typeof(WelcomeWindow).Assembly.GetManifestResourceStream("OneGo.Example.png"))
            using(var source=new Bitmap(stream)){
                var sample=new Bitmap(source);
                using(var g=Graphics.FromImage(sample))using(var pen=new Pen(Color.FromArgb(230,34,49),3)){
                    g.SmoothingMode=SmoothingMode.AntiAlias;
                    g.DrawCurve(pen,new[]{new Point(413,225),new Point(430,249),new Point(407,281),new Point(323,288)});
                }
                preview.Image=sample;
            }
            Disposed+=delegate{preview.Image.Dispose();};
            evidence.Controls.Add(preview,0,0);
            evidence.Controls.Add(new Label{Text="示例  ·  00:12\n“展开主题菜单后，保存按钮被挡住了。”",AutoSize=true,Margin=new Padding(3,9,3,4)},0,1);
            grid.Controls.Add(evidence,0,2);
            var steps=new FlowLayoutPanel{Dock=DockStyle.Fill,FlowDirection=FlowDirection.TopDown,WrapContents=false,AutoScroll=true,Padding=new Padding(16,0,0,0)};
            Step(steps,"按 "+hotkey+" 开始","指向有问题的地方，边移动鼠标边说出要改什么。");
            Step(steps,"再按一次，生成反馈","OneGo 把原话、时间戳和标注截图放在一起。录错可按 Esc 取消。");
            Step(steps,"交给 coding agent","点「复制给 agent」后粘贴到对话，或先点「预览与编辑」核对。");
            grid.Controls.Add(steps,1,2);
            var done=Ui.Button("知道了",Close,true);done.Name="FinishGuide";
            grid.Controls.Add(done,1,3);done.Anchor=AnchorStyles.Right;
        }
        static void Step(FlowLayoutPanel parent,string title,string text){
            parent.Controls.Add(new Label{AutoSize=true,Text=title,Font=new Font("Microsoft YaHei UI",11,FontStyle.Bold),Margin=new Padding(0,5,0,3)});
            parent.Controls.Add(new Label{AutoSize=true,MaximumSize=new Size(250,0),Text=text,ForeColor=Ui.Muted,Margin=new Padding(0,0,0,9)});
        }
    }
}
