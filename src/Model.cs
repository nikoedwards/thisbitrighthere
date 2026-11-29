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
        public static Settings Load() { return File.Exists(Files.Config) ? Files.Read<Settings>(Files.Config) : new Settings(); }
    }
    public class Pointer {
        public double T, X, Y;
        public bool Click;
    }
    public class Segment {
        public double Start, End;
        public string Text;
    }
    public class Frame {
        public double Time, X, Y;
        public bool Mark;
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
        public string Format(string dir) {
            var b = new StringBuilder();
            if (Output == 2) return Path.Combine(dir, "recording.mp4");
            b.AppendLine("# 桌面演示反馈").AppendLine();
            if (Output == 0) b.AppendLine("请打开每条反馈列出的本地截图，结合标记位置和我的原话处理。").AppendLine();
            var figures = new Dictionary<string,int>(StringComparer.OrdinalIgnoreCase);
            foreach (var note in Notes) {
                b.AppendFormat("- [{0}–{1}] {2}\n", Stamp(note.Start), Stamp(note.End), note.Text);
                foreach (var frame in note.Frames) {
                    int number;
                    if(figures.TryGetValue(frame.File,out number)) b.AppendFormat("  - {0}  图 {1}（见上）\n",Stamp(frame.Time),number);
                    else {
                        number=figures.Count+1;figures.Add(frame.File,number);
                        b.AppendFormat("  - {0}  图 {1}  {2}\n",Stamp(frame.Time),number,Path.Combine(dir,frame.File));
                    }
                }
            }
            b.AppendLine().Append("原始有声录像").AppendLine().Append(Path.Combine(dir, "recording.mp4"));
            return b.ToString();
        }
        public static string Stamp(double seconds) { return TimeSpan.FromSeconds(Math.Max(0, seconds)).ToString(@"hh\:mm\:ss\.fff"); }
    }
}
