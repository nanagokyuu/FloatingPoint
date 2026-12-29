using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Sockets;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;

internal static class OllamaRuntime {
    internal const string KeepAlive="10m";
    internal const string DefaultUrl="http://127.0.0.1:11434/api";
    static readonly SemaphoreSlim gate=new SemaphoreSlim(1,1);
    internal static bool Managed(Uri root){
        return root!=null&&root.IsLoopback&&(root.Scheme=="http"||root.Scheme=="https");
    }
    internal static string Find(){
        string exe=LocalCompiler.Find("ollama");
        if(!File.Exists(exe))exe=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Programs","Ollama","ollama.exe");
        if(!File.Exists(exe))throw new ApplicationException("未找到本机 Ollama，请安装或手动启动服务。");
        return exe;
    }
    static async Task<bool> Listening(string host,int port,CancellationToken token){
        using(var tcp=new TcpClient())
        using(token.Register(tcp.Close)){
            try{await tcp.ConnectAsync(host,port).ConfigureAwait(false);return true;}
            catch(SocketException ex){token.ThrowIfCancellationRequested();if(ex.SocketErrorCode==SocketError.ConnectionRefused)return false;throw;}
        }
    }
    static async Task Launch(string host,int port,CancellationToken token){
        string exe=await Task.Run(()=>Find(),token).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        string cwd=Path.GetDirectoryName(exe);
        var env=new Dictionary<string,string>{{"OLLAMA_HOST",host+":"+port}};
        // Prefer launching ollama serve at Medium Integrity via Shell token so it never inherits Admin.
        if(NativeJob.LaunchMediumProcess(exe,"serve",cwd,env,"DEEPSEEK_API_KEY","OPENAI_API_KEY","ANTHROPIC_API_KEY"))return;
        var info=new ProcessStartInfo(exe,"serve"){WorkingDirectory=cwd,CreateNoWindow=true,UseShellExecute=false};
        info.EnvironmentVariables["OLLAMA_HOST"]=host+":"+port;
        info.EnvironmentVariables.Remove("DEEPSEEK_API_KEY");
        using(Process.Start(info)){}
    }
    internal static async Task StartOnce(Func<CancellationToken,Task<bool>> check,Func<CancellationToken,Task> launch,CancellationToken token){
        await gate.WaitAsync(token).ConfigureAwait(false);
        try{
            if(await check(token).ConfigureAwait(false))return;
            token.ThrowIfCancellationRequested();
            await launch(token).ConfigureAwait(false);
            var clock=Stopwatch.StartNew();
            while(clock.Elapsed.TotalSeconds<20){
                await Task.Delay(300,token).ConfigureAwait(false);
                if(await check(token).ConfigureAwait(false))return;
            }
            throw new ApplicationException("Ollama 启动超时，请检查端口或手动启动。");
        }finally{gate.Release();}
    }
    internal static Task Ensure(Uri root,CancellationToken token){
        if(!Managed(root))return Task.FromResult(0);
        string host=root.Host=="localhost"?"127.0.0.1":root.Host;
        int port=root.Port>0?root.Port:11434;
        return StartOnce(t=>Listening(host,port,t),t=>Launch(host,port,t),token);
    }
}
