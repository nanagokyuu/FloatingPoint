using System;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Security.Cryptography;
using System.Diagnostics;
using System.Collections.Generic;

// One local file per operation; encrypted records are independently recoverable.
internal sealed class RunLog {
    static string root;
    static readonly object gate=new object();
    static readonly UTF8Encoding utf8=new UTF8Encoding(false);
    static readonly Regex secret=new Regex(@"(?i)(?:bearer\s+|(?:api[_-]?key|token|password|authorization|secret|密钥|密码)[""']?\s*[:=]\s*[""']?)[^\r\n]+|(?:sk-|ghp_|AIza)[a-zA-Z0-9_\-]{8,}");
    public static bool WriteFailed{get;private set;}
    public static void Initialize(string folder){root=Path.Combine(folder,"RunLogs");}
    public readonly string id=Guid.NewGuid().ToString("N");
    readonly Stopwatch time=Stopwatch.StartNew();
    bool started;
    static FileInfo[] Files(){
        if(!Directory.Exists(root))return new FileInfo[0];
        var files=new List<FileInfo>();
        foreach(var f in new DirectoryInfo(root).GetFiles("*.flog")){
            Guid key;
            if(Guid.TryParseExact(Path.GetFileNameWithoutExtension(f.Name),"N",out key))files.Add(f);
        }
        files.Sort((a,b)=>b.LastWriteTimeUtc.CompareTo(a.LastWriteTimeUtc));
        return files.ToArray();
    }
    static void Trim(){
        int n=0;
        foreach(var f in Files())if(++n>100||f.LastWriteTimeUtc<DateTime.UtcNow.AddDays(-7))f.Delete();
    }
    public static bool Clear(){
        lock(gate)try{foreach(var f in Files())f.Delete();WriteFailed=false;return true;}catch{return false;}
    }
    public static string Clean(string value){
        if(value==null)return "（无输出）";
        if(value.Length==0)return "（空）";
        string s=secret.Replace(value,"[已隐藏]").Replace("\0","\\0");
        return s.Length>2048?s.Substring(0,2048)+"…（已截断）":s;
    }
    // Ollama may split a sensitive string across dozens of network packets.
    // Accumulate complete lines before redaction; flush the last line on every exit.
    internal sealed class ThinkingTrace : IDisposable {
        readonly RunLog log;
        readonly string phase;
        readonly StringBuilder pending=new StringBuilder();
        readonly Stopwatch clock=Stopwatch.StartNew();
        int completed,part,chars;
        bool closed;
        internal ThinkingTrace(RunLog log,string phase){this.log=log;this.phase=phase;}
        public void Push(string delta){
            if(closed||String.IsNullOrEmpty(delta))return;
            int take=Math.Min(98304-chars,delta.Length);
            if(take<delta.Length&&take>0&&Char.IsHighSurrogate(delta[take-1]))take--;
            pending.Append(delta,0,take);chars+=take;
            if(take<delta.Length){Flush(pending.Length);log.Add("本地思考 · 已达记录上限");closed=true;return;}
            int nl=delta.LastIndexOf('\n');
            if(nl>=0)completed=pending.Length-delta.Length+nl+1;
            if(completed>0&&(completed>=1024||clock.ElapsedMilliseconds>=3000))Flush(completed);
        }
        void Flush(int count){
            if(count==0)return;
            string text=pending.ToString(0,count);
            pending.Remove(0,count);completed=0;clock.Restart();
            log.Write("本地思考 · "+phase+" · "+(++part),text,true);
        }
        public void Dispose(){if(!closed)Flush(pending.Length);closed=true;}
    }
    public void Add(string title,string detail=""){Write(title,detail,false);}
    void Write(string title,string detail,bool trace){
        if(root==null)return;
        lock(gate)try{
            string path=Path.Combine(root,id+".flog");
            if(!started)Directory.CreateDirectory(root);
            else if(!File.Exists(path)||new FileInfo(path).Length>=(trace?524288:655360))return;
            string line=DateTime.Now.ToString("HH:mm:ss.fff")+"  "+title;
            if(!String.IsNullOrEmpty(detail))line+="\n"+(trace?secret.Replace(detail,"[已隐藏]").Replace("\0","\\0"):Clean(detail));
            byte[] data=ProtectedData.Protect(utf8.GetBytes(line),null,DataProtectionScope.CurrentUser);
            File.AppendAllText(path,Convert.ToBase64String(data)+"\n",utf8);
            if(!started){started=true;Trim();}
        }catch{WriteFailed=true;}
    }
    public void Failure(string category,Exception ex){
        if(ex==null)return;
        var method=ex.TargetSite;
        Add(category,ex.GetType().Name+" · 0x"+ex.HResult.ToString("X8")+
            (method==null?"":" · "+method.Name)+(ex is ApplicationException?"\n"+ex.Message:""));
    }
    public static void Error(string category,Exception ex){new RunLog().Failure(category,ex);}
    public string Elapsed{get{return time.Elapsed.TotalSeconds.ToString("0.00")+" s";}}
    public class Item{
        public string key,title,stamp,state;
        public override string ToString(){return stamp+"  "+title+"  #"+key.Substring(0,8);}
    }
    static string Decode(string line){
        try{return utf8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(line),null,DataProtectionScope.CurrentUser));}
        catch{return "无法读取该条记录";}
    }
    public static List<Item> Recent(){
        lock(gate){
            Trim();var result=new List<Item>();
            foreach(var f in Files()){
                using(var reader=f.OpenText()){
                    var first=Decode(reader.ReadLine()).Split('\n')[0];
                    string last=null,line;
                    while((line=reader.ReadLine())!=null)if(line.Length>0)last=line;
                    var final=last==null?first:Decode(last);
                    string state=final.Contains("未通过")?"未通过":final.Contains("未验证")?"未验证":
                        final.Contains("中断")?"中断":final.Contains("失败")||final.Contains("异常")||final.Contains("不匹配")?"异常":
                        final.Contains("通过")?"通过":final.Contains("已取消")?"取消":final.Contains("完成")?"完成":"";
                    result.Add(new Item{state=state,key=Path.GetFileNameWithoutExtension(f.Name),stamp=f.LastWriteTime.ToString("MM-dd HH:mm:ss"),title=first.Length>14?first.Substring(14):first});
                }
            }
            return result;
        }
    }
    public static List<string> Read(Item item){
        var rows=new List<string>();
        lock(gate){
            var path=Path.Combine(root,Guid.ParseExact(item.key,"N").ToString("N")+".flog");
            foreach(var line in File.ReadAllLines(path))if(line.Length>0)rows.Add(Decode(line));
        }
        return rows;
    }
}
