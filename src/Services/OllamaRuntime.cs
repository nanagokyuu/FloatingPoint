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
    internal static string Find(bool studio=false){
        string exe=LocalCompiler.Find(studio?"lms":"ollama");
        if(!File.Exists(exe))exe=studio
            ?Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),".lmstudio","bin","lms.exe")
            :Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Programs","Ollama","ollama.exe");
        if(!File.Exists(exe))throw new ApplicationException(studio
            ?"未找到本机 lms CLI，请在 LM Studio 中手动开启本地服务器。"
            :"未找到本机 Ollama，请安装或手动启动服务。");
        return exe;
    }
    static async Task<bool> Listening(string host,int port,CancellationToken token){
        using(var tcp=new TcpClient())
        using(token.Register(tcp.Close)){
            try{await tcp.ConnectAsync(host,port).ConfigureAwait(false);return true;}
            catch(SocketException ex){token.ThrowIfCancellationRequested();if(ex.SocketErrorCode==SocketError.ConnectionRefused)return false;throw;}
        }
    }
    static async Task Launch(string host,int port,bool studio,CancellationToken token){
        string exe=await Task.Run(()=>Find(studio),token).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        string cwd=Path.GetDirectoryName(exe);
        string args=studio?("server start --bind "+host+" --port "+port):"serve";
        var env=studio?null:new Dictionary<string,string>{{"OLLAMA_HOST",host+":"+port}};
        // Strictly require Medium Integrity launch via Shell token: NEVER fall back to elevated Process.Start.
        if(!NativeJob.LaunchMediumProcess(exe,args,cwd,env,"DEEPSEEK_API_KEY","OPENAI_API_KEY","ANTHROPIC_API_KEY"))
            throw new ApplicationException("无法以降权模式拉起本机 "+(studio?"LM Studio":"Ollama")+"，请手动启动服务。");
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
            throw new ApplicationException("本机服务启动超时，请检查端口或手动启动。");
        }finally{gate.Release();}
    }
    internal static Task Ensure(Uri root,CancellationToken token,bool studio=false){
        if(!Managed(root))return Task.FromResult(0);
        string host=root.Host=="localhost"?"127.0.0.1":root.Host;
        int port=root.Port>0?root.Port:(studio?1234:11434);
        return StartOnce(t=>Listening(host,port,t),t=>Launch(host,port,studio,t),token);
    }
}