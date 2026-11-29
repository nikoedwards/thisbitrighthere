using System;
using System.Threading.Tasks;

namespace ThisBit {
    internal sealed class ProcessingControl {
        readonly object sync=new object();
        TaskCompletionSource<bool> resume;

        internal bool Paused {get{lock(sync)return resume!=null;}}
        internal void Pause(){
            lock(sync)if(resume==null)resume=new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        }
        internal void Resume(){
            lock(sync){
                if(resume==null)return;
                var waiting=resume;resume=null;waiting.SetResult(true);
            }
        }
        internal async Task WaitAsync(){
            while(true){
                Task wait;
                lock(sync){if(resume==null)return;wait=resume.Task;}
                await wait.ConfigureAwait(false);
            }
        }
        // Admit a request and start it under the same lock so Pause cannot race with dispatch.
        internal async Task<T> Dispatch<T>(Func<Task<T>> send){
            while(true){
                Task wait;Task<T> request=null;
                lock(sync){
                    wait=resume==null?null:resume.Task;
                    if(wait==null)request=send();
                }
                if(request!=null)return await request.ConfigureAwait(false);
                await wait.ConfigureAwait(false);
            }
        }
    }
}
