using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace ThisBit {
    public sealed class AudioPart {
        public double Start, End;
        public byte[] Wave;
    }
    public static class Speech {
        public const string MissingKeyMessage="当前服务需要 API Key。请在设置里填写，或将输出改为“仅视频”。";
        public static bool MissingKey(Settings s) {
            Uri uri;
            return String.IsNullOrWhiteSpace(s.Secret) && Uri.TryCreate(s.BaseUrl,UriKind.Absolute,out uri) &&
                (WaterPipe.Enabled(s) || String.Equals(uri.Host,"api.openai.com",StringComparison.OrdinalIgnoreCase));
        }
        static readonly HttpClient net = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false }) { Timeout = TimeSpan.FromSeconds(90) };
        public static Uri Endpoint(Settings settings) {
            Uri uri;
            if (!Uri.TryCreate(settings.BaseUrl.TrimEnd('/') + "/audio/transcriptions", UriKind.Absolute, out uri) ||
                !(uri.Scheme == "https" || (uri.Scheme == "http" && uri.IsLoopback)) ||
                uri.UserInfo.Length > 0 || uri.Query.Length > 0 || uri.Fragment.Length > 0)
                throw new ArgumentException("请输入 HTTPS Base URL 或本机 HTTP 地址，例如 https://api.openai.com/v1。");
            return uri;
        }
        static byte[] Wav(byte[] pcm) {
            using (var stream = new MemoryStream())
            using (var w = new BinaryWriter(stream)) {
                w.Write(Encoding.ASCII.GetBytes("RIFF")); w.Write(36 + pcm.Length); w.Write(Encoding.ASCII.GetBytes("WAVEfmt "));
                w.Write(16); w.Write((short)1); w.Write((short)1); w.Write(16000); w.Write(32000); w.Write((short)2); w.Write((short)16);
                w.Write(Encoding.ASCII.GetBytes("data")); w.Write(pcm.Length); w.Write(pcm);
                return stream.ToArray();
            }
        }
        public static List<AudioPart> Split(string path) {
            var parts = new List<AudioPart>();
            using (var reader = new BinaryReader(File.OpenRead(path))) {
                reader.BaseStream.Position = 12;
                while (reader.BaseStream.Position + 8 <= reader.BaseStream.Length) {
                    string id = Encoding.ASCII.GetString(reader.ReadBytes(4));
                    int length = reader.ReadInt32();
                    if (length < 0) throw new InvalidDataException("音频文件过大。");
                    if (id != "data") { reader.BaseStream.Seek(length + (length & 1), SeekOrigin.Current); continue; }
                    // 20 ms at 16 kHz, signed 16-bit mono. Keep quiet audio for the ASR
                    // inside an utterance. Only sustained pauses end the request.
                    int consumed = 0, quiet = 0; long start = 0;
                    using (var active = new MemoryStream()) {
                        while (consumed < length) {
                            byte[] block = reader.ReadBytes(Math.Min(640, length-consumed));
                            if (block.Length < 2) break;
                            double power = 0;
                            for (int i=0; i+1<block.Length; i+=2) { int sample = (short)(block[i] | (block[i+1]<<8)); power += sample * (double)sample; }
                            bool voiced = Math.Sqrt(power / (block.Length/2)) > 65;
                            if (active.Length == 0) start = consumed;
                            if (voiced || active.Length > 0) { active.Write(block,0,block.Length); quiet = voiced ? 0 : quiet+1; }
                            consumed += block.Length;
                            if (active.Length > 0 && (quiet >= 25 || active.Length >= 32000*20 || consumed == length)) {
                                parts.Add(new AudioPart { Start=start/32000.0, End=consumed/32000.0, Wave=Wav(active.ToArray()) });
                                active.SetLength(0); quiet = 0;
                            }
                        }
                    }
                    break;
                }
            }
            return parts;
        }
        sealed class Reply { public string text {get;set;} public List<Row> segments {get;set;} }
        sealed class Row { public double start {get;set;} public double end {get;set;} public string text {get;set;} }
        static async Task<HttpResponseMessage> Request(Settings s, AudioPart part, string format,ProcessingControl control) {
            if(MissingKey(s)) throw new InvalidOperationException(MissingKeyMessage);
            using (var request = new HttpRequestMessage(HttpMethod.Post, Endpoint(s))) {
                var key = Files.Unprotect(s.Secret);
                if (key.Length > 0) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
                var form = new MultipartFormDataContent(); request.Content = form;
                var audio = new ByteArrayContent(part.Wave); audio.Headers.ContentType = new MediaTypeHeaderValue("audio/wav");
                form.Add(audio, "file", "speech.wav"); form.Add(new StringContent(s.Model), "model");
                form.Add(new StringContent(format), "response_format");
                var response=await control.Dispatch(()=>UsageLedger.Send(s,net,request)).ConfigureAwait(false);
                if(response.StatusCode==System.Net.HttpStatusCode.Unauthorized) {
                    response.Dispose();
                    string reason=String.IsNullOrWhiteSpace(key) ? "请求未配置 API Key" : "服务拒绝了当前 API Key";
                    throw new IOException("转写服务 "+request.RequestUri.Host+" 返回 401："+reason+"。请在设置中核对 API Key 和 Base URL，再测试连接。");
                }
                return response;
            }
        }
        public static async Task Check(Settings s) {
            var part = new AudioPart { Start=0, End=1, Wave=Wav(new byte[32000]) };
            if(WaterPipe.Enabled(s)){await WaterPipe.Check(s,part.Wave).ConfigureAwait(false);return;}
            using (var response = await Request(s,part,"json",new ProcessingControl()).ConfigureAwait(false)) {
                await Parse(response).ConfigureAwait(false);
            }
        }
        static async Task<Reply> Parse(HttpResponseMessage response) {
            var body = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
            if (!response.IsSuccessStatusCode) throw new IOException("转写服务 HTTP " + (int)response.StatusCode + " " + Media.Tail(body));
            var result = new JavaScriptSerializer().Deserialize<Reply>(body);
            if (result == null || (result.text == null && result.segments == null)) throw new IOException("服务没有返回 text 或 segments。请检查模型和 URL。");
            return result;
        }
        static List<Segment> Rows(Reply result, AudioPart part) {
            var rows=new List<Segment>();
            if(result.segments!=null) foreach(var row in result.segments.Where(r=>!String.IsNullOrWhiteSpace(r.text))) {
                double a=Math.Min(part.End,part.Start+Math.Max(0,row.start));
                rows.Add(new Segment {Start=a,End=Math.Max(a,Math.Min(part.End,part.Start+row.end)),Text=row.text.Trim()});
            }
            if(rows.Count==0 && !String.IsNullOrWhiteSpace(result.text))
                rows.Add(new Segment {Start=part.Start,End=part.End,Text=result.text.Trim()});
            return rows;
        }
        static async Task<Reply> Fetch(Settings s,AudioPart part,string format,ProcessingControl control) {
            using(var response=await Request(s,part,format,control).ConfigureAwait(false))
                return await Parse(response).ConfigureAwait(false);
        }
        // Preserve the original gaps so timestamps in a combined upload still map to the screen.
        internal static AudioPart Combine(List<AudioPart> parts) {
            if(parts.Count==1)return parts[0];
            double start=parts[0].Start,end=parts[parts.Count-1].End;
            byte[] pcm=new byte[(int)Math.Round((end-start)*16000)*2];
            foreach(var p in parts)Buffer.BlockCopy(p.Wave,44,pcm,(int)Math.Round((p.Start-start)*16000)*2,p.Wave.Length-44);
            return new AudioPart{Start=start,End=end,Wave=Wav(pcm)};
        }
        public static Task<List<Segment>> Transcribe(Settings s,List<AudioPart> parts,Action<string> status) {
            return Transcribe(s,parts,status,new ProcessingControl());
        }
        internal static async Task<List<Segment>> Transcribe(Settings s, List<AudioPart> parts, Action<string> status,ProcessingControl control) {
            var output=new List<Segment>();
            if(parts.Count==0)return output;
            status("转写 1 / "+parts.Count);
            Reply first;
            using(var response=await Request(s,parts[0],"verbose_json",control).ConfigureAwait(false)) {
                if((int)response.StatusCode==400 || (int)response.StatusCode==422) {
                    string body=await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                    if(body.IndexOf("format",StringComparison.OrdinalIgnoreCase)<0 && body.IndexOf("verbose",StringComparison.OrdinalIgnoreCase)<0)
                        throw new IOException("转写服务 HTTP "+(int)response.StatusCode+" "+Media.Tail(body));
                    first=await Fetch(s,parts[0],"json",control).ConfigureAwait(false);
                }else first=await Parse(response).ConfigureAwait(false);
            }
            output.AddRange(Rows(first,parts[0]));
            bool timed=first.segments!=null && first.segments.Any(r=>!String.IsNullOrWhiteSpace(r.text));
            int next=1;
            while(next<parts.Count) {
                status("转写 "+(next+1)+" / "+parts.Count);
                if(timed) {
                    int start=next++;
                    while(next<parts.Count && parts[next].End-parts[start].Start<=180) next++;
                    var chunk=Combine(parts.GetRange(start,next-start));
                    output.AddRange(Rows(await Fetch(s,chunk,"verbose_json",control).ConfigureAwait(false),chunk));
                }else {
                    var batch=parts.Skip(next).Take(3).ToList();
                    var results=await Task.WhenAll(batch.Select(async part=>Rows(await Fetch(s,part,"json",control).ConfigureAwait(false),part))).ConfigureAwait(false);
                    foreach(var rows in results)output.AddRange(rows);
                    next+=batch.Count;
                }
            }
            return output.OrderBy(r=>r.Start).ToList();
        }
    }
}
