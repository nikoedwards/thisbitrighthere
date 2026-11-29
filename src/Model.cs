using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;

namespace ThisBit {
    public static class Files {
        public static readonly string Home = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ThisBitRightHere");
        public static readonly string Config = Path.Combine(Home, "settings.json");
        public static T Read<T>(string file) { return new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.Deserialize<T>(File.ReadAllText(file)); }
        public static void Write(string file, object value) {
            WriteText(file, new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.Serialize(value));
        }
        public static void WriteText(string file, string content) {
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            string temp = file + "." + Guid.NewGuid().ToString("N") + ".tmp";
            File.WriteAllText(temp, content, new UTF8Encoding(false));
            if (File.Exists(file)) File.Replace(temp, file, null);
            else File.Move(temp, file);
        }
        public static string Protect(string value) {
            return String.IsNullOrEmpty(value) ? "" : Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(value), null, DataProtectionScope.CurrentUser));
        }
        public static string Unprotect(string value) {
            return String.IsNullOrEmpty(value) ? "" : Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(value), null, DataProtectionScope.CurrentUser));
        }
    }
    public class Settings {
        public static readonly string[] OutputNames={"标注截图 + 原话","视频 + 原话","仅视频"};
        public static readonly string[] DeliveryNames={"自动复制","预览后复制","填入 Codex 草稿"};
        public string BaseUrl = "https://api.openai.com/v1", Secret = "", Model = "whisper-1", Microphone = "";
        public string Root = Path.Combine(Files.Home, "Sessions"), Hotkey = "RightAlt";
        public int Output = 0, Delivery = 0;
        public int ConfirmAfterSeconds=60;
        public int VideoRetentionDays=7, ScreenshotRetentionDays=30;
        public bool InsightsFirst;
        public string AgentPrompt="";
        internal static string HandoffPrompt(string custom,bool screenshots,bool video){
            if(!String.IsNullOrWhiteSpace(custom))return custom;
            string text="请先阅读每段反馈的原话和画面说明。";
            if(screenshots)text+="需要确认指向时，打开该段列出的标注截图。";
            text+=screenshots?"文字和截图足以判断时，直接处理。":"文字足以判断时，直接处理。";
            if(video)text+="只有当关键信息仍然缺失，例如无法判断操作顺序、拖动轨迹或瞬时变化时，才查看对应时间段的原始录像。请避免从头播放整段视频。";
            return text;
        }
        internal int ConfirmationLimit {get{return ConfirmAfterSeconds>0?ConfirmAfterSeconds:60;}}
        internal bool NeedsConfirmation(double duration,int output,bool cached){
            return output!=2 && !cached && duration>ConfirmationLimit;
        }
        public static Settings Load() { return File.Exists(Files.Config) ? Files.Read<Settings>(Files.Config) : new Settings(); }
    }
    public class Pointer {
        public double T, X, Y;
        public bool Click, Down;
    }
    public class Segment {
        public double Start, End;
        public string Text, Observation;
    }
    public class Frame {
        public double Time, X, Y;
        public bool Mark;
        public List<Pointer> Trail;
        public string File;
    }
    public class Note : Segment {
        public List<Frame> Frames = new List<Frame>();
    }
    public class Session {
        public int Version = 1, Output;
        public double Duration;
        public string State = "recording";
        public List<Pointer> Pointer = new List<Pointer>();
        public List<Note> Notes = new List<Note>();
        public void Save(string dir) { Files.Write(Path.Combine(dir, "session.json"), this); }
        public static Session Load(string dir) { return Files.Read<Session>(Path.Combine(dir, "session.json")); }
        internal Dictionary<Note,List<Frame>> BriefFrames(string dir) {
            var slots=new Dictionary<Note,List<Frame>>();
            var files=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var available=new Dictionary<string,bool>(StringComparer.OrdinalIgnoreCase);
            Func<Frame,bool> exists=f=>{
                bool found;
                if(!available.TryGetValue(f.File,out found))available[f.File]=found=File.Exists(Path.Combine(dir,f.File));
                return found;
            };
            var ranked=Notes.Where(n=>n.Frames.Count>0).OrderByDescending(n=>(n.Text??"").Trim().Length).ToList();
            // Cover distinct passages first, then add another nearby state if space permits.
            for(int pass=0;pass<2 && files.Count<6;pass++)foreach(var note in ranked) {
                List<Frame> picked;
                if(!slots.TryGetValue(note,out picked))slots[note]=picked=new List<Frame>();
                double anchor=picked.Count==0 ? (note.Start+note.End)/2 : picked[0].Time;
                var next=note.Frames.Where(f=>!files.Contains(f.File) && exists(f)).OrderByDescending(f=>f.Trail!=null && f.Trail.Count>1).ThenBy(f=>Math.Abs(f.Time-anchor)).FirstOrDefault();
                if(next==null)continue;
                files.Add(next.File);picked.Add(next);
                if(files.Count==6)break;
            }
            return slots;
        }
        public string AgentBrief(string dir,string prompt=null) {
            if(Output!=0)return Format(dir,prompt);
            var slots=BriefFrames(dir);
            var b=new StringBuilder();
            b.AppendLine("# 桌面演示 · 修改反馈").AppendLine();
            b.AppendLine(Settings.HandoffPrompt(prompt,slots.Count>0,File.Exists(Path.Combine(dir,"recording.mp4")))).AppendLine();
            int index=0;
            foreach(var note in Notes) {
                b.AppendFormat("- [{0}–{1}] {2}\n",Stamp(note.Start),Stamp(note.End),note.Text);
                if(!String.IsNullOrWhiteSpace(note.Observation))b.AppendLine("  - 画面说明（模型） "+note.Observation);
                List<Frame> picked;
                if(slots.TryGetValue(note,out picked))foreach(var f in picked.OrderBy(f=>f.Time))
                    b.AppendFormat("  - 图 {0} · {1}  {2}\n",++index,Stamp(f.Time),Path.Combine(dir,f.File));
            }
            b.AppendLine().AppendLine("完整反馈").AppendLine(Path.Combine(dir,"feedback.md"));
            if(File.Exists(Path.Combine(dir,"recording.mp4")))b.AppendLine("备用录像").AppendLine(Path.Combine(dir,"recording.mp4"));
            return b.ToString();
        }
        public string Format(string dir,string prompt=null) {
            var b = new StringBuilder();
            string video=Path.Combine(dir,"recording.mp4");
            if (Output == 2) return File.Exists(video)?video:"源录像已不在本地。";
            b.AppendLine("# 桌面演示反馈").AppendLine();
            b.AppendLine(Settings.HandoffPrompt(prompt,Output==0 && Notes.Any(n=>n.Frames.Any(f=>File.Exists(Path.Combine(dir,f.File)))),File.Exists(video))).AppendLine();
            var figures = new Dictionary<string,int>(StringComparer.OrdinalIgnoreCase);
            foreach (var note in Notes) {
                b.AppendFormat("- [{0}–{1}] {2}\n", Stamp(note.Start), Stamp(note.End), note.Text);
                if(!String.IsNullOrWhiteSpace(note.Observation))b.AppendLine("  - 画面说明（模型） "+note.Observation);
                foreach (var frame in note.Frames.Where(f=>File.Exists(Path.Combine(dir,f.File)))) {
                    int number;
                    if(figures.TryGetValue(frame.File,out number)) b.AppendFormat("  - {0}  图 {1}（见上）\n",Stamp(frame.Time),number);
                    else {
                        number=figures.Count+1;figures.Add(frame.File,number);
                        b.AppendFormat("  - {0}  图 {1}  {2}\n",Stamp(frame.Time),number,Path.Combine(dir,frame.File));
                    }
                }
            }
            if(File.Exists(video))b.AppendLine().Append("备用录像").AppendLine().Append(video);
            return b.ToString();
        }
        public static string Stamp(double seconds) { return TimeSpan.FromSeconds(Math.Max(0, seconds)).ToString(@"hh\:mm\:ss\.fff"); }
    }
}
