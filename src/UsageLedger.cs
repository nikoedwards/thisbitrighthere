using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace ThisBit {
    internal sealed class ModelUsage {
        public string Service,Model;
        public long Input,Output,Total,Requests,WithInput,WithOutput,WithTotal;
    }
    internal static class UsageLedger {
        static readonly object sync=new object();
        internal static string LedgerPath=Path.Combine(Files.Home,"model-usage.json");
        internal static List<ModelUsage> Read(){
            lock(sync)return File.Exists(LedgerPath)?Files.Read<List<ModelUsage>>(LedgerPath):new List<ModelUsage>();
        }
        static long? Count(Dictionary<string,object> usage,params string[] names){
            object value;long number;
            foreach(var key in names)
                if(usage.TryGetValue(key,out value) && Int64.TryParse(Convert.ToString(value,CultureInfo.InvariantCulture),out number) && number>=0)return number;
            return null;
        }
        internal static void Record(Settings settings,string body){
            Dictionary<string,object> usage=null;
            if(!String.IsNullOrWhiteSpace(body)){
                try{
                    var json=new JavaScriptSerializer{MaxJsonLength=int.MaxValue}.DeserializeObject(body) as Dictionary<string,object>;
                    object data;if(json!=null && json.TryGetValue("usage",out data))usage=data as Dictionary<string,object>;
                }catch(ArgumentException){}catch(InvalidOperationException){}
            }
            long? input=null,output=null,total=null;
            if(usage!=null){
                input=Count(usage,"input_tokens","prompt_tokens");output=Count(usage,"output_tokens","completion_tokens");
                total=Count(usage,"total_tokens") ?? (input+output);
            }
            string service=new Uri(settings.BaseUrl).Authority;
            lock(sync){
                var all=Read();
                var row=all.FirstOrDefault(x=>x.Service==service && x.Model==settings.Model);
                if(row==null){row=new ModelUsage{Service=service,Model=settings.Model};all.Add(row);}
                row.Requests++;
                if(input.HasValue){row.Input+=input.Value;row.WithInput++;}
                if(output.HasValue){row.Output+=output.Value;row.WithOutput++;}
                if(total.HasValue){row.Total+=total.Value;row.WithTotal++;}
                Files.Write(LedgerPath,all);
            }
        }
        internal static async Task<HttpResponseMessage> Send(Settings settings,HttpClient client,HttpRequestMessage request){
            string body=null;
            try{
                var response=await client.SendAsync(request).ConfigureAwait(false);
                try{body=await response.Content.ReadAsStringAsync().ConfigureAwait(false);return response;}
                catch{response.Dispose();throw;}
            }finally{
                // Accounting failures must never retry an already-billed operation.
                try{Record(settings,body);}catch(Exception e){System.Diagnostics.Trace.TraceWarning("Usage ledger: "+e.GetType().Name);}
            }
        }
        internal static string Format(List<ModelUsage> rows){
            if(rows.Count==0)return "尚无 API 调用记录。用量从本版本开始统计。";
            return String.Join("\n\n",rows.OrderByDescending(r=>r.Total).Select(r=>r.Service+"  /  "+r.Model+"\n"+
                "输入 "+Amount(r.Input,r.WithInput,r.Requests)+"    输出 "+Amount(r.Output,r.WithOutput,r.Requests)+
                "    总计 "+Amount(r.Total,r.WithTotal,r.Requests)+" token\n"+r.Requests+" 次请求，其中 "+(r.Requests-r.WithTotal)+" 次未返回总用量"));
        }
        static string Amount(long tokens,long reports,long requests){
            return reports==0?"—":tokens.ToString("N0")+(reports<requests?"（已报告）":"");
        }
    }
}
