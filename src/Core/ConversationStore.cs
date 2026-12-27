using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;

// Preserve the legacy JSON field names and the current user's Windows DPAPI scope.
internal sealed class ConversationStore {
    readonly string root;
    public ConversationStore(string directory) { root=directory; }
    static JavaScriptSerializer Serializer() {
        return new JavaScriptSerializer {MaxJsonLength=Int32.MaxValue};
    }
    public string FileFor(string id) { return Path.Combine(root,Guid.Parse(id).ToString("D")+".bin"); }
    public void Save(WinHelper.Conversation state) {
        string path=FileFor(state.id);
        Directory.CreateDirectory(root);
        var payload=Encoding.UTF8.GetBytes(Serializer().Serialize(state));
        byte[] bytes=ProtectedData.Protect(payload,null,DataProtectionScope.CurrentUser);
        AtomicFile.Write(path,bytes);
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
