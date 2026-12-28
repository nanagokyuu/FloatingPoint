using System;
using System.IO;
using System.Net.Sockets;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using System.Runtime.InteropServices;
using System.Security.Cryptography.X509Certificates;

internal static class OllamaRuntime {
    internal const string KeepAlive="10m";
    const string DefaultUrl="http://127.0.0.1:11434/api";
    static readonly SemaphoreSlim gate=new SemaphoreSlim(1,1);
    internal static bool Managed(Uri root){
        return root.Scheme=="http"&&root.Port==11434&&
            (root.Host=="127.0.0.1"||root.Host=="localhost")&&root.AbsolutePath.TrimEnd('/')=="/api";
    }
    [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
    struct SignedFile {public int size;public string path;public IntPtr handle,subject;}
    [StructLayout(LayoutKind.Sequential)]
    struct Trust {
        public int size;
        public IntPtr policy,client;
        public uint ui,revocation,choice;
        public IntPtr file;
        public uint action;
        public IntPtr state,url;
        public uint flags,context;
        public IntPtr signature;
    }
    [DllImport("wintrust.dll",ExactSpelling=true)]
    static extern int WinVerifyTrust(IntPtr hwnd,ref Guid action,ref Trust data);
    internal static string Find(){
        string exe=LocalCompiler.Find("ollama");
        if(!File.Exists(exe))exe=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Programs","Ollama","ollama.exe");
        if(!File.Exists(exe))throw new ApplicationException("未找到 Ollama，请安装后重试或手动启动服务。");
        var file=new SignedFile{size=Marshal.SizeOf(typeof(SignedFile)),path=exe};
        var ptr=Marshal.AllocHGlobal(file.size);
        Marshal.StructureToPtr(file,ptr,false);
        try{
            var action=new Guid("00AAC56B-CD44-11D0-8CC2-00C04FC295EE");
            var trust=new Trust{size=Marshal.SizeOf(typeof(Trust)),ui=2,choice=1,file=ptr,flags=0x1000};
            if(WinVerifyTrust(new IntPtr(-1),ref action,ref trust)==0){
                using(var cert=new X509Certificate2(X509Certificate.CreateFromSignedFile(exe)))
                    if(cert.GetNameInfo(X509NameType.SimpleName,false)=="Ollama Inc.")return exe;
            }
            throw new ApplicationException("无法确认 Ollama 官方签名，请手动启动服务。");
        }finally{Marshal.DestroyStructure(ptr,typeof(SignedFile));Marshal.FreeHGlobal(ptr);}
    }
    static async Task<bool> Listening(CancellationToken token){
        using(var tcp=new TcpClient())
        using(token.Register(tcp.Close)){
            try{await tcp.ConnectAsync("127.0.0.1",11434).ConfigureAwait(false);return true;}
            catch(SocketException ex){token.ThrowIfCancellationRequested();if(ex.SocketErrorCode==SocketError.ConnectionRefused)return false;throw;}
        }
    }
    static async Task Launch(CancellationToken token){
        string exe=await Task.Run(()=>Find(),token).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        var info=new ProcessStartInfo(exe,"serve"){WorkingDirectory=Path.GetDirectoryName(exe),CreateNoWindow=true,UseShellExecute=false};
        info.EnvironmentVariables["OLLAMA_HOST"]="127.0.0.1:11434";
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
            throw new ApplicationException("Ollama 启动超时，请检查 11434 端口或手动启动。");
        }finally{gate.Release();}
    }
    internal static Task Ensure(Uri root,CancellationToken token){
        return Managed(root)?StartOnce(Listening,Launch,token):Task.FromResult(0);
    }
    internal static string SelectQwen(string[] ids,int tag){
        foreach(var target in new[]{"qwen3.5:9b-"+tag+"k","qwen3.5:9b","qwen3.5:9b-16k","qwen3.5:9b-8k","qwen3.5:9b-32k","qwen3.5:9b-4k"})
            if(Array.IndexOf(ids,target)>=0)return target;
        throw new ApplicationException("本机缺少 Qwen 3.5 9B，请下载模型或在模型管理中选择其他模型。");
    }
    internal static async Task<string> ResolveQwen(int tag,CancellationToken token){
        await Ensure(new Uri(DefaultUrl),token);
        return SelectQwen(await Endpoint.DetectOllama(DefaultUrl,token),tag);
    }
}
