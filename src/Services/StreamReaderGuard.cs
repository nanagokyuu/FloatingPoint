using System;
using System.Threading;
using System.Threading.Tasks;
using System.IO;

static class StreamReaderGuard {
    internal static async Task<string> ReadFrame(StreamReader input,CancellationToken token){
        using(var delay=new CancellationTokenSource()){
            var next=input.ReadLineAsync();
            if(next.IsCompleted)return await next;
            var timeout=Task.Delay(TimeSpan.FromMinutes(3),delay.Token);
            if(await Task.WhenAny(next,timeout)!=next){
                token.ThrowIfCancellationRequested();
                throw new ApplicationException("连续 3 分钟未收到数据，草稿已保留。");
            }
            delay.Cancel();return await next;
        }
    }
}
