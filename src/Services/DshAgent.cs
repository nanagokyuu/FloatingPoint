using System;
using System.IO;
using System.IO.Pipes;
using System.Text;
using System.Web.Script.Serialization;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Map=System.Collections.Generic.Dictionary<string,object>;

sealed class DshAgent:IDisposable
{
    readonly JavaScriptSerializer json=new JavaScriptSerializer{MaxJsonLength=32*1024*1024};
    readonly string directory;
    NativeJob child;
    AnonymousPipeServerStream input,output,errors;
    StreamReader reader;
    const string Model="[\"deepseek-official\",\"deepseek-flash\"]";
    public const string Id="dsh-flash";
    public static readonly string Workspace=Path.Combine(Endpoint.Root,"DSH-Workspace");
    StreamWriter writer;
    string session;
    int serial;
    public Action<string> Ready;
    public Action<string> ShowTool;
    public Action<string> OnText;
    public Func<string,CancellationToken,Task<bool>> Approve;
    string resume;
    readonly bool fullAccess;
    public DshAgent(string path,string previous=null,bool full=false){directory=path;resume=previous;fullAccess=full;}
    readonly Dictionary<string,Map> tools=new Dictionary<string,Map>();
    internal void TrackTool(Map tool){
        string id=Str(tool,"toolCallId");
        if(id.Length==0)return;
        Map known;
        if(!tools.TryGetValue(id,out known))tools[id]=known=new Map();
        foreach(string key in new[]{"title","rawInput","content"})
            if(Get(tool,key)!=null)known[key]=tool[key];
    }
    internal string DescribeTool(Map tool){
        TrackTool(tool);
        Map stored;
        if(tools.TryGetValue(Str(tool,"toolCallId"),out stored))tool=stored;
        string title=Str(tool,"title");
        object raw=Get(tool,"rawInput")??Get(tool,"content");
        var fields=raw as Map;
        if(fields==null&&raw is string)try{fields=json.Deserialize<Map>((string)raw);}catch(ArgumentException){}
        if(raw==null&&title.Length==0)return "";
        var info=new StringBuilder();
        info.AppendLine(title=="write"?"写入文件":title=="read"?"读取文件":title=="edit"?"修改文件":title.Length==0?"工具操作":title);
        if(fields==null){if(raw!=null)info.AppendLine(json.Serialize(raw));}
        else{
            foreach(string key in new[]{"file_path","path","command","justification","sandbox_permissions","content"}){
                string v=Str(fields,key);
                if(v.Length==0)continue;
                if(key=="sandbox_permissions"&&v=="danger-full-access")v="本次操作请求工作区外权限";
                if(key=="content")info.AppendLine("写入内容");
                info.AppendLine(v);
            }
            foreach(var field in fields){
                if(field.Value is string&&Array.IndexOf(new[]{"file_path","path","command","justification","sandbox_permissions","content"},field.Key)>=0)continue;
                info.AppendLine(field.Key+"  "+json.Serialize(field.Value));
            }
        }
        return info.ToString().TrimEnd();
    }
    static object Get(Map m,string k){
        object v;
        return m!=null&&m.TryGetValue(k,out v)?v:null;
    }
    static string Str(Map m,string k){return Get(m,k) as string??"";}
    async Task Send(object frame){
        if(writer==null)throw new OperationCanceledException();
        await writer.WriteLineAsync(json.Serialize(frame));
    }
    void Terminate(){
        var job=Interlocked.Exchange(ref child,null);
        if(job!=null)job.Dispose();
    }
    public void Dispose(){
        Terminate();
        if(input!=null)input.Dispose();
        if(output!=null)output.Dispose();
        if(errors!=null)errors.Dispose();
        writer=null;reader=null;session=null;
    }
    static async void DrainErrors(Stream stream){await Task.Run(()=>Drain(stream));}
    static void Drain(Stream stream){
        try{var bytes=new byte[4096];while(stream.Read(bytes,0,bytes.Length)>0){}}
        catch(IOException){}catch(ObjectDisposedException){}
    }
    async Task Permission(Map frame,CancellationToken token){
        var data=Get(frame,"params") as Map;
        var tool=Get(data,"toolCall") as Map;
        string allow=null,deny=null;
        foreach(var o in Get(data,"options") as System.Collections.IEnumerable??new object[0]){
            var opt=o as Map;
            if(Str(opt,"kind")=="allow_once")allow=Str(opt,"optionId");
            if(Str(opt,"kind")=="reject_once")deny=Str(opt,"optionId");
        }
        var detail=DescribeTool(tool);
        bool accepted=detail.Length>0&&!String.IsNullOrEmpty(allow)&&Approve!=null&&await Approve(detail,token);
        token.ThrowIfCancellationRequested();
        var choice=accepted?allow:deny;
        object outcome=String.IsNullOrEmpty(choice)?(object)new {outcome="cancelled"}:new{outcome="selected",optionId=choice};
        await Send(new {jsonrpc="2.0",id=Get(frame,"id"),result=new{outcome=outcome}});
    }
    async Task<Map> Call(string method,object args,CancellationToken token){
        int id=++serial;
        await Send(new {jsonrpc="2.0",id=id,method=method,@params=args});
        while(true){
            token.ThrowIfCancellationRequested();
            string line=await reader.ReadLineAsync();
            token.ThrowIfCancellationRequested();
            if(line==null)throw new ApplicationException("DSH 连接已断开，请重试。");
            if(!line.StartsWith("{"))continue;
            var frame=json.Deserialize<Map>(line);
            var op=Str(frame,"method");
            if(op=="session/request_permission"){await Permission(frame,token);continue;}
            if(op=="session/update"){
                var u=Get(Get(frame,"params") as Map,"update") as Map;
                var kind=Str(u,"sessionUpdate");
                if(method=="session/prompt" && kind=="agent_message_chunk"){
                    string delta=Str(Get(u,"content") as Map,"text");
                    if(delta.Length>0)OnText(delta);
                }
                if(kind=="tool_call"||kind=="tool_call_update"){
                    TrackTool(u);
                    string name=Str(u,"title");
                    if(name.Length>0&&ShowTool!=null)ShowTool(name);
                }
                continue;
            }
            if(op.Length>0){
                if(Get(frame,"id")!=null)await Send(new{jsonrpc="2.0",id=Get(frame,"id"),error=new{code=-32601,message="Unsupported method"}});
                continue;
            }
            if(Convert.ToString(Get(frame,"id"))!=id.ToString())continue;
            if(Get(frame,"error")!=null){
                var err=Get(frame,"error") as Map;
                string reason=Str(err,"message");
                if(reason.Contains("402"))throw new ApplicationException("DeepSeek 余额不足。");
                if(reason.Contains("401")||reason.Contains("credential")||reason.Contains("API key"))throw new ApplicationException("DeepSeek 密钥无效。");
                throw new ApplicationException("DSH 请求失败（"+method+" / "+Get(err,"code")+"），请重试。");
            }
            return Get(frame,"result") as Map??new Map();
        }
    }
    async Task Start(CancellationToken token){
        Directory.CreateDirectory(directory);
        input=new AnonymousPipeServerStream(PipeDirection.Out,HandleInheritability.Inheritable);
        output=new AnonymousPipeServerStream(PipeDirection.In,HandleInheritability.Inheritable);
        errors=new AnonymousPipeServerStream(PipeDirection.In,HandleInheritability.Inheritable);
        child=NativeJob.LaunchAgent(directory,fullAccess,input,output,errors);
        var err=errors;
        DrainErrors(err);
        writer=new StreamWriter(input,new UTF8Encoding(false)){AutoFlush=true};
        reader=new StreamReader(output,new UTF8Encoding(false));
        using(var deadline=CancellationTokenSource.CreateLinkedTokenSource(token)){
            deadline.CancelAfter(60000);
            using(deadline.Token.Register(Terminate)){
                await Call("initialize",new{protocolVersion=1,clientCapabilities=new{}},deadline.Token);
                if(!String.IsNullOrEmpty(resume)){
                    await Call("session/resume",new{sessionId=resume,cwd=directory,mcpServers=new object[0]},deadline.Token);
                    session=resume;
                }else{
                    var data=await Call("session/new",new{cwd=directory,mcpServers=new object[0]},deadline.Token);
                    session=Str(data,"sessionId");
                }
                if(String.IsNullOrEmpty(session))throw new ApplicationException("DSH 无法创建会话");
                await Select("model",Model,deadline.Token);
                resume=session;
                if(Ready!=null)Ready(session);
            }
        }
    }

    async Task Select(string key,string value,CancellationToken token){
        var reply=await Call("session/set_config_option",new{sessionId=session,configId=key,value=value},token);
        foreach(var item in Get(reply,"configOptions") as System.Collections.IEnumerable??new object[0]){
            var o=item as Map;
            if(Str(o,"id")==key&&Str(o,"currentValue")==value)return;
        }
        throw new ApplicationException("DSH 未确认模型或思考档位，已停止发送");
    }
    internal async Task Connect(string effort,CancellationToken token){
        if(child==null)await Start(token);
        using(token.Register(Terminate))await Select("reasoning_effort",effort,token);
    }
    public async Task Run(string text,string effort,CancellationToken token,params Picture[] photos){
        try{
            tools.Clear();
            await Connect(effort,token);
            token.ThrowIfCancellationRequested();
            using(token.Register(Terminate)){
                var parts=new List<object>();
                foreach(var pic in photos)parts.Add(new{type="image",mimeType=pic.Mime,data=pic.Data});
                if(text.Length>0)parts.Add(new{type="text",text=text});
                var result=await Call("session/prompt",new{sessionId=session,prompt=parts},token);
                var stop=Str(result,"stopReason");
                if(stop=="cancelled")throw new OperationCanceledException();
                if(stop!="end_turn")throw new ApplicationException("DSH 未完成 · "+stop);
            }
        }catch{
            Dispose();token.ThrowIfCancellationRequested();throw;
        }
    }
}
