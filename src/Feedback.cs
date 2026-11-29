using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace ThisBit {
    public static class Feedback {
        sealed class Focus { public Pointer Point; public double Weight; }
        static bool Near(Pointer a, Pointer b) { return Math.Abs(a.X-b.X)<0.014 && Math.Abs(a.Y-b.Y)<0.02; }
        static Frame At(double time, double duration, Pointer point) {
            return new Frame { Time=Math.Max(0,Math.Min(time,Math.Max(0,duration-.15))),
                X=point==null ? 0 : point.X, Y=point==null ? 0 : point.Y, Mark=point!=null };
        }
        public static List<Frame> Select(Segment segment, List<Pointer> samples, List<double> scenes, double duration) {
            var points=samples.Where(p=>p.T>=segment.Start-.65 && p.T<=segment.End+.65).ToList();
            var focus=new List<Focus>();
            for (int i=0;i<points.Count;) {
                int j=i+1;
                while (j<points.Count && Near(points[i],points[j]) && points[j].T-points[j-1].T<.4) j++;
                var click=points.GetRange(i,j-i).FirstOrDefault(p=>p.Click && p.T>=segment.Start-.35 && p.T<=segment.End+.4);
                double dwell=points[j-1].T-points[i].T;
                if (click!=null || dwell>=.28) {
                    var p=click ?? points[(i+j-1)/2];
                    if (points[j-1].T>=segment.Start-.35 && points[i].T<=segment.End+.4) {
                        double overlap=Math.Max(0,Math.Min(points[j-1].T,segment.End)-Math.Max(points[i].T,segment.Start));
                        focus.Add(new Focus {Point=p,Weight=click!=null ? 10 : Math.Min(3,overlap)});
                    }
                }
                i=j;
            }
            var chosen=new List<Pointer>();
            foreach (var f in focus.OrderByDescending(f=>f.Weight)) {
                if (!chosen.Any(p=>Near(p,f.Point) && (!f.Point.Click || Math.Abs(p.T-f.Point.T)<.45))) chosen.Add(f.Point);
                if (chosen.Count==3) break;
            }
            var frames=new List<Frame>();
            foreach (var p in chosen.OrderBy(p=>p.T)) {
                if (p.Click) {
                    frames.Add(At(p.T-.13,duration,p));
                    var change=scenes.Where(s=>s>=p.T-.05 && s<=p.T+1).ToList();
                    frames.Add(At(change.Count==0 ? p.T+.32 : change[0]+.12,duration,p));
                } else frames.Add(At(p.T,duration,p));
            }
            if (frames.Count==0) frames.Add(At((segment.Start+segment.End)/2,duration,null));
            if (!chosen.Any(p=>p.Click)) {
                var change=scenes.FirstOrDefault(s=>s>=segment.Start && s<=segment.End);
                if (change>0 && frames.All(f=>Math.Abs(f.Time-change)>.25))
                    frames.Add(At(change+.08,duration,null));
            }
            var trail=PointerTrail.Find(points,segment,scenes,duration);
            if(trail!=null){
                var end=trail[trail.Count-1];
                var gesture=At(end.T,duration,end);gesture.Trail=trail;
                // Reuse the nearest evidence slot, including the single fallback for motion-only passages.
                var slot=frames.OrderBy(f=>Math.Abs(f.Time-end.T)).First();
                frames[frames.IndexOf(slot)]=gesture;
            }
            return frames.OrderBy(f=>f.Time).ToList();
        }
        internal static string TranscriptPath(string dir, Settings settings) {
            return Path.Combine(dir,WaterPipe.Enabled(settings) ? "transcript.waterpipe-argon.json" : "transcript.json");
        }
        public static Task Process(string dir, Session session, Settings settings, Action<string> status) {
            return Process(dir,session,settings,status,new ProcessingControl(),Media.Duration(Path.Combine(dir,"recording.mp4")));
        }
        internal static async Task Process(string dir, Session session, Settings settings, Action<string> status,ProcessingControl control,double duration,bool useCache=false) {
            string video=Path.Combine(dir,"recording.mp4");
            session.Duration=duration;
            var notes=new List<Note>();
            if (session.Output!=2) {
                string wav=Path.Combine(dir,"speech.tmp.wav"), transcript=TranscriptPath(dir,settings);
                List<Segment> segments;
                if (useCache || File.Exists(transcript)) segments=Files.Read<List<Segment>>(transcript);
                else {
                    status("提取麦克风音轨…");
                    try {
                        await control.WaitAsync().ConfigureAwait(false);
                        Media.ExtractAudio(video,wav);
                        var parts=Speech.Split(wav);
                        segments=WaterPipe.Enabled(settings)
                            ? await WaterPipe.Describe(settings,parts,video,session,status,control).ConfigureAwait(false)
                            : await Speech.Transcribe(settings,parts,status,control).ConfigureAwait(false);
                    } finally { File.Delete(wav); }
                    if (segments.Count==0) throw new InvalidDataException("未识别到讲话。可切换为仅视频导出，或检查麦克风后重录。");
                    Files.Write(transcript,segments);
                    if(WaterPipe.Enabled(settings))File.Delete(Path.Combine(dir,WaterPipe.Checkpoint));
                }
                await control.WaitAsync().ConfigureAwait(false);
                status("选择画面并生成标注…");
                var scenes=session.Output==0 ? Media.Scenes(video) : new List<double>();
                foreach (var segment in segments) {
                    var note=new Note {Start=segment.Start, End=segment.End, Text=segment.Text,Observation=segment.Observation};
                    if (session.Output==0) note.Frames=Select(segment,session.Pointer,scenes,session.Duration);
                    notes.Add(note);
                }
                await control.WaitAsync().ConfigureAwait(false);
                if(session.Output==0) Media.RenderMany(video,notes.SelectMany(n=>n.Frames).ToList(),dir,session.Duration);
            }
            await control.WaitAsync().ConfigureAwait(false);
            session.Notes=notes; session.State="ready"; Save(dir,session,settings.AgentPrompt);
        }
        public static void Save(string dir, Session s,string prompt=null) {
            Files.WriteText(Path.Combine(dir,"feedback.md"),s.Format(dir,prompt));
            if(s.Output==0) Files.WriteText(Path.Combine(dir,"agent-brief.md"),s.AgentBrief(dir,prompt));
            else File.Delete(Path.Combine(dir,"agent-brief.md"));
            s.Save(dir);
        }
    }
}
