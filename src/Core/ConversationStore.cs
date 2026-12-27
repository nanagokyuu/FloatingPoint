using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;

// Preserve the legacy JSON field names and the current user's Windows DPAPI scope.
internal sealed class ConversationStore {
    public sealed class Summary {
        public string id {get;set;}
        public string title {get;set;}
        public string model {get;set;}
        public string search {get;set;}
        public int windowK {get;set;}
        public bool hasDraft {get;set;}
        public DateTime time {get;set;}
        public long ticks {get;set;}
    }
    readonly string root;
    static readonly object indexGate=new object();
    public ConversationStore(string directory) { root=directory; }
    static JavaScriptSerializer Serializer() {
        return new JavaScriptSerializer {MaxJsonLength=Int32.MaxValue};
    }
    public string FileFor(string id) { return Path.Combine(root,Guid.Parse(id).ToString("D")+".bin"); }
    internal static Summary Summarize(WinHelper.Conversation c,long ticks){
        string name=String.IsNullOrWhiteSpace(c.title)?(String.IsNullOrWhiteSpace(c.draft)?"图片会话":c.draft):c.title;
        if(c.documentDraft!=null&&c.documentDraft.Length>0&&String.IsNullOrWhiteSpace(c.title)&&String.IsNullOrWhiteSpace(c.draft))name=c.documentDraft[0].name;
        bool hasDraft=c.draft!=null||c.draftPics!=null||c.documentDraft!=null||c.voiceDraft!=null;
        var sb=new StringBuilder();
        sb.AppendLine(name);
        if(!String.IsNullOrEmpty(c.draft))sb.AppendLine(c.draft);
        if(c.rows!=null)foreach(var m in c.rows){
            if(String.IsNullOrEmpty(m.text))continue;
            sb.AppendLine(m.text);
        }
        return new Summary{
            id=c.id,title=name,model=c.model,windowK=c.windowK,
            hasDraft=hasDraft,time=c.time,ticks=ticks,search=sb.ToString()
        };
    }
    static string IndexPath(string path){return Path.ChangeExtension(path,".summary");}
    static void Cache(string path,Summary summary){
        try{
            var data=Encoding.UTF8.GetBytes(Serializer().Serialize(summary));
            AtomicFile.Write(IndexPath(path),ProtectedData.Protect(data,null,DataProtectionScope.CurrentUser));
        }catch(Exception ex){RunLog.Error("会话索引写入失败",ex);}
    }
    static Summary Cached(string path){
        try{
            if(!File.Exists(IndexPath(path)))return null;
            var data=ProtectedData.Unprotect(File.ReadAllBytes(IndexPath(path)),null,DataProtectionScope.CurrentUser);
            return Serializer().Deserialize<Summary>(Encoding.UTF8.GetString(data));
        }catch{return null;}
    }
    public void Save(WinHelper.Conversation state) {
        string path=FileFor(state.id);
        Directory.CreateDirectory(root);
        var payload=Encoding.UTF8.GetBytes(Serializer().Serialize(state));
        byte[] bytes=ProtectedData.Protect(payload,null,DataProtectionScope.CurrentUser);
        lock(indexGate){
            AtomicFile.Write(path,bytes);
            Cache(path,Summarize(state,File.GetLastWriteTimeUtc(path).Ticks));
        }
    }
    public bool Delete(string id){
        string path=FileFor(id);
        lock(indexGate){
            try{File.Delete(IndexPath(path));File.Delete(path);return true;}
            catch(Exception ex){RunLog.Error("删除会话失败",ex);return false;}
        }
    }
    public List<Summary> ListSummaries(out int failed){
        failed=0;
        var result=new List<Summary>();
        if(!Directory.Exists(root))return result;
        foreach(var path in Directory.GetFiles(root,"*.bin")){
            Guid key;
            if(!Guid.TryParse(Path.GetFileNameWithoutExtension(path),out key))continue;
            try{
                lock(indexGate){
                    long ticks=File.GetLastWriteTimeUtc(path).Ticks;
                    var cached=Cached(path);
                    if(cached==null||cached.ticks!=ticks||cached.id!=key.ToString("D")){
                        cached=Summarize(Read(path),ticks);
                        if(cached.id!=key.ToString("D"))throw new InvalidDataException();
                        Cache(path,cached);
                    }
                    result.Add(cached);
                }
            }catch{failed++;}
        }
        result.Sort((a,b)=>b.time.CompareTo(a.time));
        return result;
    }
    public WinHelper.Conversation Read(string path) {
        string file=FileFor(Path.GetFileNameWithoutExtension(path));
        if(!String.Equals(Path.GetFullPath(path),Path.GetFullPath(file),StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("会话路径无效");
        var bytes=ProtectedData.Unprotect(File.ReadAllBytes(file),null,DataProtectionScope.CurrentUser);
        var item=Serializer().Deserialize<WinHelper.Conversation>(Encoding.UTF8.GetString(bytes));
        if(item==null||item.rows==null||FileFor(item.id)!=file||item.rows.Exists(r=>r==null))
            throw new InvalidDataException("会话内容无效");
        // Older builds compared the display label to "完成". A verification
        // label was only written after the entire reply had arrived.
        foreach(var row in item.rows)
            if(!row.mine&&!row.error&&row.incomplete&&!String.IsNullOrEmpty(row.verification)&&!String.IsNullOrWhiteSpace(row.text))
                row.incomplete=false;
        return item;
    }
}

internal static class AtomicFile {
    public static void Write(string path,byte[] bytes) {
        string temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        try {
            using(var output=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None)) {
                output.Write(bytes,0,bytes.Length);
                output.Flush(true);
            }
            if(File.Exists(path)) File.Replace(temp,path,null);
            else File.Move(temp,path);
        } finally {
            try { if(File.Exists(temp)) File.Delete(temp); } catch(IOException) {}
        }
    }
    public static void WriteText(string path,string text) {
        Write(path,new UTF8Encoding(false).GetBytes(text));
    }
}
