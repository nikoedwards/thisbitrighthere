using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace ThisBit {
    public static class Ui {
        public static readonly Color Ink=Color.FromArgb(27,41,46), Accent=Color.FromArgb(0,105,90);
        public static void Style(Form w,string title,int width,int height) {
            w.Text=title; w.ClientSize=new Size(width,height); w.Font=new Font("Segoe UI",10); w.ForeColor=Ink;
            w.BackColor=Color.White; w.StartPosition=FormStartPosition.CenterScreen; w.AutoScaleMode=AutoScaleMode.Dpi;
        }
        public static Button Button(string title,Action action,bool primary=false) {
            var b=new Button{Text=title,AutoSize=true,MinimumSize=new Size(90,34),Padding=new Padding(7,1,7,1),
                FlatStyle=FlatStyle.Flat,BackColor=primary ? Accent : Color.White, ForeColor=primary ? Color.White : Ink};
            b.FlatAppearance.BorderColor=primary ? Accent : Color.Silver; b.Click+=delegate{action();}; return b;
        }
        public static void Error(Exception e) { MessageBox.Show(e.GetBaseException().Message,"This Bit Right Here",MessageBoxButtons.OK,MessageBoxIcon.Warning); }
        public static FlowLayoutPanel Row(params Control[] c) {
            var row=new FlowLayoutPanel{AutoSize=true,WrapContents=true,Dock=DockStyle.Fill,Margin=new Padding(0)};
            row.Controls.AddRange(c); return row;
        }
    }
    public class SettingsWindow : Form {
        TextBox url=new TextBox(),key=new TextBox{UseSystemPasswordChar=true},model=new TextBox(),root=new TextBox();
        readonly ShortcutEditor shortcut;
        ComboBox output=new ComboBox(),delivery=new ComboBox(),mic=new ComboBox();
        TableLayoutPanel table=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=2,Padding=new Padding(16),AutoScroll=true};
        public Settings Result;
        void Field(string label,Control control) {
            int row=table.RowCount++; table.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            table.Controls.Add(new Label{Text=label,AutoSize=true,Anchor=AnchorStyles.Left,Margin=new Padding(2,8,6,8)},0,row);
            control.Dock=DockStyle.Fill; control.Margin=new Padding(3,6,3,6); table.Controls.Add(control,1,row);
        }
        public SettingsWindow(Settings s, Action<Settings> save=null, bool resolveMissingKey=false) {
            Ui.Style(this,"设置 · This Bit Right Here",620,526); MinimumSize=new Size(520,510);
            table.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize)); table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100)); Controls.Add(table);
            url.Text=s.BaseUrl; key.Text=Files.Unprotect(s.Secret); model.Text=s.Model; root.Text=s.Root;
            shortcut=new ShortcutEditor(s.Hotkey);
            output.DropDownStyle=delivery.DropDownStyle=ComboBoxStyle.DropDownList;
            output.Items.AddRange(new[]{"标注截图 + 原话","视频 + 原话","仅视频"});
            delivery.Items.AddRange(new[]{"自动复制","预览后复制","填入 Codex 草稿"});
            output.SelectedIndex=s.Output; delivery.SelectedIndex=s.Delivery;
            mic.Items.Add("自动选择第一个麦克风"); mic.Text=String.IsNullOrEmpty(s.Microphone) ? mic.Items[0].ToString() : s.Microphone;
            Field("快捷键",shortcut); Field("输出内容",output); Field("完成后",delivery);
            Field("麦克风",mic); Field("保存目录",root); Field("API Base URL",url); Field("API Key",key); Field("转写模型",model);
            if(resolveMissingKey) {
                Field("",new Label{AutoSize=true,Text=Speech.MissingKeyMessage,ForeColor=Ui.Accent});
                Shown+=delegate{key.Focus();};
            }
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
            Field("组件",Ui.Row(install,test));
            var saveButton=Ui.Button("保存",delegate {
                try {
                    var next=Values();
                    if(resolveMissingKey && next.Output!=2 && Speech.MissingOpenAIKey(next)) {
                        key.Focus();throw new ArgumentException(Speech.MissingKeyMessage);
                    }
                    Directory.CreateDirectory(next.Root);
                    if(save!=null) save(next);
                    Result=next;
                    DialogResult=DialogResult.OK;
                } catch(Exception e){Ui.Error(e);}
            },true);
            saveButton.Name="SaveSettings";
            Field("",Ui.Row(saveButton, Ui.Button("取消",delegate{DialogResult=DialogResult.Cancel;})));
        }
        Settings Values() {
            var s=new Settings{BaseUrl=url.Text.Trim(),Secret=Files.Protect(key.Text.Trim()),Model=model.Text.Trim(),
                Root=Path.GetFullPath(root.Text.Trim()),Hotkey=shortcut.Value,Output=output.SelectedIndex,Delivery=delivery.SelectedIndex,
                Microphone=mic.Text==mic.Items[0].ToString() ? "" : mic.Text.Trim()};
            if(s.Output!=2) {Speech.Endpoint(s); if(s.Model.Length==0) throw new ArgumentException("请输入转写模型。");}
            return s;
        }
    }
}
