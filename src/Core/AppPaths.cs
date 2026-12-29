using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Principal;

internal static class AppPaths {
    public const string AppVersion="2.3.0";
    public const string MutexName=@"Local\FloatingPoint.App.Panel";
    public const string WakeName=@"Local\FloatingPoint.App.Wake";
#if FLOAT_TEST
    public static readonly string Root=Path.Combine(Path.GetTempPath(),"FloatTests-"+Guid.NewGuid().ToString("N"));
#else
    public static readonly string Root=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"FloatingPoint");
#endif
    public static string ProvidersDir { get { return Path.Combine(Root,"ModelProviders"); } }
    public static string ConversationsDir { get { return Path.Combine(Root,"conversations"); } }
    public static string RunLogsDir { get { return Path.Combine(Root,"RunLogs"); } }
    public static string RecordingsDir { get { return Path.Combine(Root,"Recordings"); } }
    public static string ChatRuntimeDir { get { return Path.Combine(Root,"ChatRuntime"); } }

    public static void EnsureSensitiveDirectory(string dir){
        Directory.CreateDirectory(dir);
        NativeJob.ProtectSensitiveDirectory(dir);
    }
    public static void ProtectAll(){
        try{
            Directory.CreateDirectory(Root);
            EnsureSensitiveDirectory(ProvidersDir);
            EnsureSensitiveDirectory(ConversationsDir);
            EnsureSensitiveDirectory(RunLogsDir);
        }catch(Exception ex){RunLog.Error("目录安全保护初始化失败",ex);}
    }

    [DllImport("user32.dll")] static extern IntPtr GetShellWindow();
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hwnd,out uint pid);
    [DllImport("kernel32.dll",SetLastError=true)] static extern IntPtr OpenProcess(uint access,bool inherit,uint pid);
    [DllImport("advapi32.dll",SetLastError=true)] static extern bool OpenProcessToken(IntPtr process,uint access,out IntPtr token);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);

    public static SecurityIdentifier ShellUserSid(){
        IntPtr shell=GetShellWindow();
        if(shell==IntPtr.Zero)return null;
        uint pid;
        GetWindowThreadProcessId(shell,out pid);
        if(pid==0)return null;
        IntPtr proc=OpenProcess(0x1000,false,pid); // PROCESS_QUERY_LIMITED_INFORMATION
        if(proc==IntPtr.Zero)return null;
        IntPtr tok=IntPtr.Zero;
        try{
            if(!OpenProcessToken(proc,0x0008,out tok))return null; // TOKEN_QUERY
            using(var id=new WindowsIdentity(tok))return id.User;
        }catch{return null;}
        finally{
            if(tok!=IntPtr.Zero)CloseHandle(tok);
            CloseHandle(proc);
        }
    }
    public static bool IsSameShellUser(){
        try{
            var shellSid=ShellUserSid();
            if(shellSid==null)return true;
            using(var current=WindowsIdentity.GetCurrent())
                return current.User!=null&&current.User.Equals(shellSid);
        }catch{return true;}
    }

    public static string[] FindLegacyDataDirs(){
        var local=Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var list=new System.Collections.Generic.List<string>();
        foreach(string name in new[]{"WinHelper","FloatingPoint.Public"}){
            string dir=Path.Combine(local,name);
            if(Directory.Exists(dir)&&!String.Equals(Path.GetFullPath(dir),Path.GetFullPath(Root),StringComparison.OrdinalIgnoreCase))
                list.Add(dir);
        }
        return list.ToArray();
    }
    public static int ImportLegacyData(string sourceDir){
        if(String.IsNullOrEmpty(sourceDir)||!Directory.Exists(sourceDir))return 0;
        int copied=0;
        Directory.CreateDirectory(Root);
        foreach(string file in new[]{"colors.txt","position.txt","chat-size.txt","typing.ini","shortcuts.txt","skip-launch.txt"}){
            string src=Path.Combine(sourceDir,file),dst=Path.Combine(Root,file);
            if(File.Exists(src)&&!File.Exists(dst)){try{File.Copy(src,dst,false);copied++;}catch{}}
        }
        // Never copy ChatRuntime (WebView2 UDF) across folders/ACL contexts.
        foreach(string sub in new[]{"conversations","Recordings","ModelProviders"}){
            string srcSub=Path.Combine(sourceDir,sub),dstSub=Path.Combine(Root,sub);
            if(!Directory.Exists(srcSub))continue;
            Directory.CreateDirectory(dstSub);
            foreach(string srcFile in Directory.GetFiles(srcSub)){
                string name=Path.GetFileName(srcFile);
                if(String.Equals(name,"index.bin",StringComparison.OrdinalIgnoreCase))continue;
                string dstFile=Path.Combine(dstSub,name);
                if(!File.Exists(dstFile)){try{File.Copy(srcFile,dstFile,false);copied++;}catch{}}
            }
        }
        string legacyConn=Path.Combine(sourceDir,"connection.bin");
        string targetConn=Path.Combine(ProvidersDir,"connection.bin");
        if(File.Exists(legacyConn)&&!File.Exists(targetConn)){
            try{Directory.CreateDirectory(ProvidersDir);File.Copy(legacyConn,targetConn,false);copied++;}catch{}
        }
        ProtectAll();
        return copied;
    }
}
