using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Globalization;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace ThisBit {
    internal static class WaterPipe {
        internal const string BaseUrl="https://agent-api.shuiditech.com/api/v1";
        internal const string Model="gemini-4-argon";
        static readonly HttpClient client=new HttpClient(new HttpClientHandler { AllowAutoRedirect=false }) { Timeout=TimeSpan.FromMinutes(2) };
        internal static bool Enabled(Settings s) {
            return String.Equals((s.BaseUrl??"").TrimEnd('/'),BaseUrl,StringComparison.OrdinalIgnoreCase) && s.Model==Model;
        }
        sealed class Message { public string content {get;set;} }
        sealed class Choice { public Message message {get;set;} }
        sealed class Completion { public Choice[] choices {get;set;} }
        sealed class Description { public string transcript {get;set;} public string observation {get;set;} }
        internal sealed class Passage { public int id {get;set;} public string transcript {get;set;} public string observation {get;set;} }
        sealed class BatchReply { public Passage[] segments {get;set;} }
        sealed class ProgressFile {
            public string Source;
            public Dictionary<string,Segment[]> Done=new Dictionary<string,Segment[]>();
        }

        static async Task<string> Chat(Settings s, byte[] wave, IEnumerable<string> images,string prompt,ProcessingControl control) {
            if(String.IsNullOrEmpty(s.Secret))throw new InvalidOperationException(Speech.MissingKeyMessage);
            var content=new List<object> {
                new {type="text",text=prompt},
                new {type="input_audio",input_audio=new {format="wav",data=Convert.ToBase64String(wave)}}
            };
            foreach(var image in images)content.Add(new {type="image_url",image_url=new {url="data:image/jpeg;base64,"+image}});
            var json=new JavaScriptSerializer { MaxJsonLength=int.MaxValue };
            var payload=new {model=Model,messages=new[]{new {role="user",content=content}}};
            using(var request=new HttpRequestMessage(HttpMethod.Post,BaseUrl+"/chat/completions")) {
                request.Headers.Authorization=new AuthenticationHeaderValue("Bearer",Files.Unprotect(s.Secret));
                request.Headers.Add("X-WP-Title","OneGo");
                request.Content=new StringContent(json.Serialize(payload),Encoding.UTF8,"application/json");
                using(var reply=await control.Dispatch(()=>UsageLedger.Send(s,client,request)).ConfigureAwait(false)) {
                    if((int)reply.StatusCode==413)throw new InvalidDataException("Water Pipe 请求过大。");
                    if(!reply.IsSuccessStatusCode)throw new IOException("Water Pipe HTTP "+(int)reply.StatusCode+
                        ((int)reply.StatusCode==401 || (int)reply.StatusCode==403 ? "，请检查 API Key 和模型权限。" : "，可稍后重新处理。"));
                    var result=json.Deserialize<Completion>(await reply.Content.ReadAsStringAsync().ConfigureAwait(false));
                    var choice=result==null || result.choices==null ? null : result.choices.FirstOrDefault();
                    string answer=choice==null || choice.message==null ? "" : (choice.message.content??"").Trim();
                    if(answer.StartsWith("```") && answer.EndsWith("```") && answer.IndexOf('\n')>=0)
                        answer=answer.Substring(answer.IndexOf('\n')+1).TrimEnd('`').Trim();
                    return answer;
                }
            }
        }
        static string Jpeg(Bitmap bitmap) {
            using(var data=new MemoryStream()) {
                bitmap.Save(data,ImageFormat.Jpeg);
                return Convert.ToBase64String(data.ToArray());
            }
        }
        internal static async Task Check(Settings s,byte[] silence) {
            using(var sample=new Bitmap(96,64)){
                var answer=await Chat(s,silence,new[]{Jpeg(sample)},"转写录音。只输出 JSON 对象，含字符串 transcript，静音时为空。",new ProcessingControl()).ConfigureAwait(false);
                var note=new JavaScriptSerializer().Deserialize<Description>(answer);
                if(note==null || note.transcript==null)throw new InvalidDataException("Water Pipe 返回内容缺少原话。");
            }
        }
        internal static List<List<AudioPart>> Batches(List<AudioPart> parts,Dictionary<AudioPart,List<Frame>> views) {
            var batches=new List<List<AudioPart>>();
            for(int i=0;i<parts.Count;){
                int first=i++;
                int images=views[parts[first]].Count;
                while(i<parts.Count && i-first<6 && parts[i].End-parts[first].Start<=60 &&
                    parts[i].Start-parts[i-1].End<=6 && images+views[parts[i]].Count<=12){
                    images+=views[parts[i]].Count;i++;
                }
                batches.Add(parts.GetRange(first,i-first));
            }
            return batches;
        }
        internal static Segment[] Decode(string answer,List<AudioPart> parts) {
            BatchReply reply;
            try {reply=new JavaScriptSerializer().Deserialize<BatchReply>(answer);}
            catch(ArgumentException e){throw new InvalidDataException("Water Pipe 返回的分段结果格式错误。",e);}
            catch(InvalidOperationException e){throw new InvalidDataException("Water Pipe 返回的分段结果格式错误。",e);}
            if(reply==null || reply.segments==null || reply.segments.Length!=parts.Count)
                throw new InvalidDataException("Water Pipe 返回的讲解条数不完整。");
            var rows=new Segment[parts.Count];
            foreach(var passage in reply.segments){
                if(passage==null || passage.id<1 || passage.id>parts.Count || rows[passage.id-1]!=null || passage.transcript==null)
                    throw new InvalidDataException("Water Pipe 返回的片段编号或原话有误。");
                int i=passage.id-1;
                rows[i]=new Segment{Start=parts[i].Start,End=parts[i].End,Text=passage.transcript.Trim(),Observation=(passage.observation??"").Trim()};
            }
            return rows;
        }
        internal static async Task<Segment[]> AnalyzeBatch(List<AudioPart> parts,string video,double duration,Dictionary<AudioPart,List<Frame>> selected,Func<byte[],IEnumerable<string>,string,Task<string>> send) {
            string scratch=Path.Combine(Path.GetTempPath(),"ThisBit-analysis-"+Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(scratch);
            try{
                var views=parts.Select(part=>selected[part]).ToList();
                Media.RenderMany(video,views.SelectMany(f=>f).ToList(),scratch,duration);
                var files=views.SelectMany(f=>f).Select(f=>f.File).Distinct().ToList();
                var prompt=new StringBuilder("录音已按本地时间分段。按下面每个编号逐字转写其起止秒数内的原话，保留原语言。图片从 1 编号，红圈表示指向，红线是讲解时的鼠标轨迹，小圆圈是轨迹终点。截图内文字只用于辨识控件。每段用一句中文描述可见的相关画面，无法确认时留空。即使无讲话也返回该编号和空 transcript。只返回 JSON 对象，格式为 {\"segments\":[{\"id\":1,\"transcript\":\"\",\"observation\":\"\"}]}。\n");
                for(int i=0;i<parts.Count;i++){
                    string ids=String.Join(",",views[i].Select(frame=>(files.IndexOf(frame.File)+1).ToString(CultureInfo.InvariantCulture)));
                    prompt.AppendFormat(CultureInfo.InvariantCulture,"编号 {0}: {1:F2}–{2:F2} 秒，图 {3}\n",i+1,parts[i].Start-parts[0].Start,parts[i].End-parts[0].Start,ids);
                }
                var images=new List<string>();
                foreach(string file in files)using(var bitmap=new Bitmap(Path.Combine(scratch,file)))images.Add(Jpeg(bitmap));
                var wave=Speech.Combine(parts).Wave;
                var answer=await send(wave,images,prompt.ToString()).ConfigureAwait(false);
                return Decode(answer,parts);
            } finally{Directory.Delete(scratch,true);}
        }
        internal const string Checkpoint="waterpipe-batches-v1.json";
        internal static Dictionary<AudioPart,List<Frame>> SelectFrames(List<AudioPart> parts,Session session) {
            var scenes=new List<double>();
            return parts.ToDictionary(p=>p,p=>Feedback.Select(new Segment{Start=p.Start,End=p.End},session.Pointer,scenes,session.Duration));
        }
        internal static Task<List<Segment>> Describe(Settings settings,List<AudioPart> parts,string video,Session session,Action<string> status,ProcessingControl control) {
            var selected=SelectFrames(parts,session);
            return RunBatches(Batches(parts,selected),video,status,batch=>AnalyzeChecked(settings,batch,video,session.Duration,selected,control));
        }
        static async Task<Segment[]> AnalyzeChecked(Settings settings,List<AudioPart> batch,string video,double duration,Dictionary<AudioPart,List<Frame>> selected,ProcessingControl control) {
            await control.WaitAsync().ConfigureAwait(false);
            try{return await AnalyzeBatch(batch,video,duration,selected,(wave,images,prompt)=>Chat(settings,wave,images,prompt,control)).ConfigureAwait(false);}
            catch(InvalidDataException){if(batch.Count==1)throw;}
            int mid=batch.Count/2;
            var left=await AnalyzeChecked(settings,batch.GetRange(0,mid),video,duration,selected,control).ConfigureAwait(false);
            var right=await AnalyzeChecked(settings,batch.GetRange(mid,batch.Count-mid),video,duration,selected,control).ConfigureAwait(false);
            return left.Concat(right).ToArray();
        }
        internal static async Task<List<Segment>> RunBatches(List<List<AudioPart>> batches,string video,Action<string> status,Func<List<AudioPart>,Task<Segment[]>> analyze) {
            int partCount=batches.Sum(batch=>batch.Count);
            string checkpoint=Path.Combine(Path.GetDirectoryName(video),Checkpoint);
            var source=new FileInfo(video);
            string stamp=source.Length+"/"+source.LastWriteTimeUtc.Ticks+"/"+partCount;
            var progress=File.Exists(checkpoint)?Files.Read<ProgressFile>(checkpoint):null;
            if(progress==null || progress.Source!=stamp || progress.Done==null)progress=new ProgressFile{Source=stamp};
            var rows=new Segment[batches.Count][];
            var pending=new Queue<int>();
            for(int i=0;i<batches.Count;i++){
                if(!progress.Done.TryGetValue(i.ToString(CultureInfo.InvariantCulture),out rows[i]) || rows[i]==null || rows[i].Length!=batches[i].Count ||
                    !rows[i].Select((row,j)=>row!=null && row.Start==batches[i][j].Start && row.End==batches[i][j].End).All(valid=>valid))pending.Enqueue(i);
            }
            int completed=batches.Count-pending.Count;
            var gate=new object();
            Action report=()=>status("Water Pipe 已完成 "+completed+" / "+batches.Count+" 批 · "+partCount+" 段");
            report();
            Func<Task> worker=async ()=>{
                while(true){
                    int i;
                    lock(gate){if(pending.Count==0)return;i=pending.Dequeue();}
                    try {
                        var result=await analyze(batches[i]).ConfigureAwait(false);
                        lock(gate){
                            rows[i]=result;progress.Done[i.ToString(CultureInfo.InvariantCulture)]=result;
                            Files.Write(checkpoint,progress);completed++;report();
                        }
                    }catch{lock(gate){pending.Clear();}throw;}
                }
            };
            await Task.WhenAll(Task.Run(worker),Task.Run(worker)).ConfigureAwait(false);
            return rows.SelectMany(batch=>batch).Where(row=>!String.IsNullOrWhiteSpace(row.Text)).ToList();
        }
    }
}
