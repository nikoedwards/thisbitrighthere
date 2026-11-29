using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace ThisBit {
    public static class Media {
        // Upstream imageio-ffmpeg Windows wheel contains a standalone Gyan FFmpeg build.
        // Extract only that executable. Python is not required.
        const string Archive = "https://files.pythonhosted.org/packages/2c/c6/fa760e12a2483469e2bf5058c5faff664acf66cadb4df2ad6205b016a73d/imageio_ffmpeg-0.6.0-py3-none-win_amd64.whl";
        const string Digest = "02fa47c83703c37df6bfe4896aab339013f62bf02c5ebf2dce6da56af04ffc0a";
        public static string Exe {
            get {
                string managed = Path.Combine(Files.Home, "tools", "ffmpeg.exe");
                if (File.Exists(managed)) return managed;
                foreach (var path in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(';')) {
                    string file = Path.Combine(path.Trim('"'), "ffmpeg.exe");
                    if (File.Exists(file)) return file;
                }
                return null;
            }
        }
        public static async Task Download() {
            Directory.CreateDirectory(Path.Combine(Files.Home, "tools"));
            string zip = Path.GetTempFileName(), dest = Path.Combine(Files.Home, "tools", "ffmpeg.exe");
            string temp = dest + "." + Guid.NewGuid().ToString("N");
            try {
                using (var client = new WebClient()) await client.DownloadFileTaskAsync(new Uri(Archive), zip);
                using (var sha = SHA256.Create())
                using (var input = File.OpenRead(zip))
                    if (BitConverter.ToString(sha.ComputeHash(input)).Replace("-", "").ToLowerInvariant() != Digest)
                        throw new InvalidDataException("FFmpeg 下载校验失败。");
                using (var archive = ZipFile.OpenRead(zip)) {
                    var item = archive.GetEntry("imageio_ffmpeg/binaries/ffmpeg-win-x86_64-v7.1.exe");
                    item.ExtractToFile(temp);
                }
                if (!File.Exists(dest)) File.Move(temp, dest);
            } finally { File.Delete(zip); File.Delete(temp); }
        }
        // Quote one Windows argv value, including embedded quotes and trailing backslashes.
        public static string Quote(string value) { return "\"" + Regex.Replace(value, "(\\\\*)\"", "$1$1\\\"").TrimEnd('\\') + new string('\\', 2 * (value.Length - value.TrimEnd('\\').Length)) + "\""; }
        public static string Num(double value) { return value.ToString("0.###", CultureInfo.InvariantCulture); }
        public static Process Start(string args, Action<string> onError) {
            var exe = Exe;
            if (exe == null) throw new FileNotFoundException("未找到 FFmpeg。请在设置里安装录制组件。");
            var p = new Process { StartInfo = new ProcessStartInfo(exe, "-hide_banner " + args) {
                UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardError = true,
                StandardErrorEncoding = Encoding.UTF8
            }};
            p.ErrorDataReceived += delegate(object sender, DataReceivedEventArgs e) { if (e.Data != null) onError(e.Data); };
            p.Start(); p.BeginErrorReadLine(); return p;
        }
        public static string Run(string args, bool allowFailure = false) {
            var log = new StringBuilder();
            using (var p = Start(args, s => { lock (log) log.AppendLine(s); })) {
                p.StandardInput.Close(); p.WaitForExit();
                if (p.ExitCode != 0 && !allowFailure) throw new InvalidOperationException("FFmpeg: " + Tail(log.ToString()));
            }
            return log.ToString();
        }
        public static string Tail(string value) { return value.Substring(Math.Max(0, value.Length - 1500)).Trim(); }
        public static List<string> Microphones() {
            string output = Run("-list_devices true -f dshow -i dummy", true);
            return Regex.Matches(output, "\"([^\"]+)\" \\(audio\\)").Cast<Match>().Select(m => m.Groups[1].Value).Distinct().ToList();
        }
        public static Process Capture(string file, string mic, Action<string> events) {
            string args = "-y -stats_period 0.2 -progress pipe:2 -nostats -loglevel warning " +
                "-thread_queue_size 128 -f gdigrab -framerate 15 -draw_mouse 1 -i desktop " +
                "-thread_queue_size 256 -f dshow -audio_buffer_size 100 -i " + Quote("audio=" + mic) +
                " -map 0:v -map 1:a -vf pad=ceil(iw/2)*2:ceil(ih/2)*2 -c:v libx264 -preset ultrafast -crf 19 -threads 4 -pix_fmt yuv420p " +
                "-af \"aresample=async=1:first_pts=0,astats=metadata=1:reset=1:measure_perchannel=none:measure_overall=RMS_level,"+
                "ametadata=mode=print:key=lavfi.astats.Overall.RMS_level:file='pipe\\:2':direct=1\" "+
                "-c:a aac -ac 1 -ar 44100 -b:a 96k -movflags +frag_keyframe+empty_moov+default_base_moof -g 15 " + Quote(file);
            return Start(args, events);
        }
        public static double Duration(string video) {
            string log = Run("-i " + Quote(video), true);
            var m = Regex.Match(log, @"Duration: (\d+):(\d+):([\d.]+)");
            if (!m.Success) throw new InvalidDataException("录像尚无可读取的画面。");
            return int.Parse(m.Groups[1].Value)*3600 + int.Parse(m.Groups[2].Value)*60 + double.Parse(m.Groups[3].Value, CultureInfo.InvariantCulture);
        }
        public static void ExtractAudio(string video, string wav) {
            Run("-loglevel error -y -i " + Quote(video) + " -vn -ac 1 -ar 16000 -c:a pcm_s16le " + Quote(wav));
        }
        public static List<double> Scenes(string video) {
            var log = Run("-loglevel info -i " + Quote(video) + " -an -vf fps=6,scale=320:-2,scdet=threshold=3 -f null NUL");
            return Regex.Matches(log, @"lavfi.scd.time:\s*([\d.]+)").Cast<Match>().Select(m => double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture)).ToList();
        }
        public static void RenderMany(string video, List<Frame> frames, string dir, double duration) {
            if(frames.Count==0)return;
            string batchName="frames-"+Guid.NewGuid().ToString("N").Substring(0,10);
            string output=Path.Combine(dir,batchName);Directory.CreateDirectory(output);
            string scratch=Path.Combine(Path.GetTempPath(),"ThisBit-frames-"+Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(scratch);
            var known=new Dictionary<string,string>();
            var groups=frames.GroupBy(f=>(int)Math.Floor(Math.Max(0,Math.Min(f.Time,duration-.15))*15)).OrderBy(g=>g.Key).ToList();
            try {
                for(int start=0;start<groups.Count;) {
                    int end=start+1;
                    // Seek over long idle stretches instead of decoding them to reach the next selected frame.
                    while(end<groups.Count && end-start<32 && groups[end].Key-groups[end-1].Key<=15*6)end++;
                    var batch=groups.GetRange(start,end-start);start=end;int first=batch[0].Key;
                    string filter="fps=15,select='"+String.Join("+",batch.Select(g=>"eq(n,"+(g.Key-first)+")"))+"'";
                    Run("-y -loglevel error -ss "+Num(first/15.0)+" -i "+Quote(video)+" -an -vf "+Quote(filter)+
                        " -fps_mode vfr -frames:v "+batch.Count+" -threads 1 -compression_level 1 "+Quote(Path.Combine(scratch,"%03d.png")));
                    for(int i=0;i<batch.Count;i++) {
                        string raw=Path.Combine(scratch,(i+1).ToString("000")+".png");
                        string hash;
                        using(var sha=SHA256.Create())using(var input=File.OpenRead(raw))hash=Convert.ToBase64String(sha.ComputeHash(input));
                        foreach(var frame in batch[i]) {
                            string key=hash+(frame.Mark ? "/"+Num(frame.X)+"/"+Num(frame.Y) : "");
                            if(frame.Trail!=null)key+=":"+String.Join(";",frame.Trail.Select(p=>Num(p.X)+","+Num(p.Y)));
                            string relative;
                            if(!known.TryGetValue(key,out relative)) {
                                relative=Path.Combine(batchName,String.Format("frame-{0:000}.png",known.Count+1));
                                Decorate(raw,frame,Path.Combine(dir,relative));known.Add(key,relative);
                            }
                            frame.File=relative;
                        }
                        File.Delete(raw);
                    }
                }
            }catch{
                foreach(var f in Directory.GetFiles(output))File.Delete(f);
                Directory.Delete(output);throw;
            }finally{
                foreach(var f in Directory.GetFiles(scratch))File.Delete(f);
                Directory.Delete(scratch);
            }
        }
        public static void Render(string video, Frame frame, string target, double duration) {
            string temp = target + "." + Guid.NewGuid().ToString("N") + ".png";
            try {
                double t = Math.Min(frame.Time, Math.Max(0, duration - 0.15));
                Run("-loglevel error -y -ss " + Num(Math.Max(0,t)) + " -i " + Quote(video) + " -frames:v 1 -threads 1 " + Quote(temp));
                Decorate(temp,frame,target);
            } finally { File.Delete(temp); }
        }
        static void Decorate(string source, Frame frame, string target) {
                using (var bitmap = new Bitmap(source)) {
                    if (frame.Mark) using (var g = Graphics.FromImage(bitmap)) {
                        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                        float r = Math.Max(13, Math.Min(bitmap.Width, bitmap.Height) / 45f);
                        float x = (float)(frame.X * (bitmap.Width - 1)), y = (float)(frame.Y * (bitmap.Height - 1));
                        using (var halo = new Pen(Color.White, 5))
                        using (var ring = new Pen(Color.FromArgb(230, 34, 49), 3)) {
                            if(frame.Trail!=null && frame.Trail.Count>1){
                                var points=frame.Trail.Select(p=>new PointF((float)(p.X*(bitmap.Width-1)),(float)(p.Y*(bitmap.Height-1)))).ToArray();
                                halo.LineJoin=ring.LineJoin=System.Drawing.Drawing2D.LineJoin.Round;
                                g.DrawLines(halo,points);g.DrawLines(ring,points);
                                r=Math.Max(4,r*.30f);
                            }
                            g.DrawEllipse(halo, x-r, y-r, 2*r, 2*r); g.DrawEllipse(ring, x-r, y-r, 2*r, 2*r);
                        }
                    }
                    bitmap.Save(target, System.Drawing.Imaging.ImageFormat.Png);
                }
        }
    }
}
