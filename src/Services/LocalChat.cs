using System;
using System.Collections.Generic;
using System.Net.Http;

using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

sealed class LocalChat
{
    public const string FocusPrompt = "你是对话助手。自然简洁地回答，按需用 Markdown 和 LaTeX。只给用户需要的答案和解释，不输出内部思考，不声称执行过操作。";
    static readonly HttpClient LocalClient = new HttpClient(new HttpClientHandler { AllowAutoRedirect=false,UseProxy=false })
        {Timeout=TimeSpan.FromMinutes(6)};

    static LocalChat(){System.Net.ServicePointManager.SecurityProtocol=System.Net.SecurityProtocolType.Tls12;}
    static readonly HttpClient Cloud=new HttpClient(new HttpClientHandler{AllowAutoRedirect=false}){Timeout=TimeSpan.FromMinutes(8)};
    readonly HttpClient transport;
    readonly Func<string> keySource;
    public LocalChat() : this(null,ReadUserKey) {}
    internal LocalChat(HttpClient client,Func<string> key){
        transport=client;keySource=key;
    }
    static string ReadUserKey(){
        var key=Environment.GetEnvironmentVariable("DEEPSEEK_API_KEY",EnvironmentVariableTarget.User);
        return String.IsNullOrWhiteSpace(key)?Environment.GetEnvironmentVariable("DEEPSEEK_API_KEY"):key;
    }
    public const string Flash="deepseek-flash";
    public static bool IsCloud(string id){return id==Flash||(Connection.IsCustom(id)&&Endpoint.Active!=null&&Endpoint.Active.Protocol!="Ollama");}
    public static string ModelLabel(string id){return Connection.IsCustom(id)?Connection.ModelName(id):id==Flash?"Flash 4.1":"Qwen 9B";}
    public static string Level(string id,string effort){
        if(String.IsNullOrEmpty(effort)||effort=="off")return "off";
        if(!IsCloud(id))return "on";
        if(Connection.IsCustom(id))return effort;
        return effort=="low"||effort=="max"?effort:"high";
    }
    static object ToCloud(object item,JavaScriptSerializer json){
        var m=json.Deserialize<Dictionary<string,object>>(json.Serialize(item));
        if(!m.ContainsKey("images"))return item;
        var blocks=new List<object>();
        foreach(string img in (System.Collections.IEnumerable)m["images"]){
            string mime=img.StartsWith("/9j/")?"image/jpeg":"image/png";
            blocks.Add(new{type="image_url",image_url=new{url="data:"+mime+";base64,"+img}});
        }
        if(!String.IsNullOrEmpty((string)m["content"]))blocks.Add(new{type="text",text=m["content"]});
        return new{role="user",content=blocks};
    }
    public int OmittedTurns {get;private set;}
    readonly DialogueBuffer buffer=new DialogueBuffer();
    public Action<string,bool> Measure;
    public double EvalSeconds {get;private set;}
    void Count(string thought,string content){
        if(Measure==null)return;
        if(!String.IsNullOrEmpty(thought))Measure(thought,true);
        if(!String.IsNullOrEmpty(content))Measure(content,false);
    }
    public int InputCount {get;private set;}
    public int GeneratedCount {get;private set;}
    public void Clear(){buffer.Clear();OmittedTurns=0;}
    public void Restore(List<WinHelper.Imported> rows){buffer.Restore(rows);}
    public async Task<string> Ask(string text, CancellationToken token,int windowK,string model,string effort,Action<string> append,params Picture[] photos)
    {
        log=new RunLog();
        log.Add("模型请求 · "+ModelLabel(model), (IsCloud(model)?"云端":windowK+"K")+" · 思考 "+effort+" · "+text.Length+" 字符 · "+photos.Length+" 张图");
        try{
            var answer=await Answer(text,token,windowK,model,effort,append,photos);
            log.Add("完成 · "+log.Elapsed,Verification??"");
            return answer;
        }catch(Exception ex){
            if(token.IsCancellationRequested)log.Add("已取消 · "+log.Elapsed);
            else log.Failure("请求失败 · "+log.Elapsed,ex);
            throw;
        }
    }
    RunLog log;
    async Task<string> Answer(string text,CancellationToken token,int windowK,string model,string effort,Action<string> append,Picture[] photos){
        Verification=null;Trials=null;CheckStage=null;
        var sent=new StringBuilder();var held=new StringBuilder();
        Action<string> route=chunk=>{
            if(CheckStage!=null)return;
            held.Append(chunk);
            string part=held.ToString();
            int fence=part.IndexOf("```",StringComparison.Ordinal);
            if(fence>=0){
                if(fence>0){sent.Append(part,0,fence);append(part.Substring(0,fence));}
                CheckStage="正在撰写代码";return;
            }
            if(part.EndsWith("`",StringComparison.Ordinal))return;
            if(sent.Length==0&&CodeCheck.CouldStartSource(part)){
                if(part.Length<32)return;
                CheckStage="正在撰写代码";return;
            }
            sent.Append(part);append(part);held.Clear();
        };
        string answer=await Generate(text,token,windowK,model,effort,route,photos,FocusPrompt);
        if(CheckStage!=null||held.Length>0){
            string prefix=sent.ToString().TrimStart();
            string tail=answer.StartsWith(prefix,StringComparison.Ordinal)?answer.Substring(prefix.Length):answer;
            string candidate=CodeCheck.Candidate(tail);
            if(candidate!=null){
                int generated=GeneratedCount;
                double elapsed=EvalSeconds;
                Verification="未验证";
                try{
                    var check=new CodeCheck{Log=log,Stage=v=>CheckStage=v};
                    Trials=check.Trials;
                    check.Extract=async audit=>{
                        using(var timeout=CancellationTokenSource.CreateLinkedTokenSource(token)){
                            timeout.CancelAfter(TimeSpan.FromSeconds(45));
                            string request=(audit?"独立复查下列题面的输入输出边界，只摘录实际数据行，返回指定 JSON。":"请从下列题面提取所有样例的真实输入和输出，按指定的 JSON 格式返回。")+"\n<题面>\n"+text+"\n</题面>\n请逐行复制真实数据，不含说明。题目只展示输出而不要求读取输入时也要摘录，input 填 []，output 逐行照抄。";
                            var data=await Generate(request,timeout.Token,windowK,model,"off",delegate{},new Picture[0],audit?CodeCheck.AuditRule:CodeCheck.ExtractRule);
                            generated+=GeneratedCount;elapsed+=EvalSeconds;
                            return data;
                        }
                    };
                    var verified=await check.Verify(text,candidate,async correction=>{
                        string fixedText=await Generate(text+"\n\n"+correction,token,windowK,model,effort,delegate{},photos,CodeCheck.Fix);
                        generated+=GeneratedCount;elapsed+=EvalSeconds;
                        return CodeCheck.OnlySource(fixedText);
                    },token);
                    if(verified!=candidate)tail=verified;
                    Verification=check.Status;
                }catch(Exception ex){token.ThrowIfCancellationRequested();log.Failure("验证中断",ex);Verification="验证中断 · 保留原稿";}
                GeneratedCount=generated;EvalSeconds=elapsed;
            }
            token.ThrowIfCancellationRequested();
            if(tail.Length>0)append(tail);
            answer=(prefix+tail).Trim();
        }
        CheckStage=null;
        var images=new List<string>();foreach(var pic in photos)images.Add(pic.Data);
        buffer.Commit(text,images,answer,Verification);
        return answer;
    }
    public List<CodeCheck.Trial> Trials;
    public string Verification {get;private set;}
    public Action<string> Progress;
    string checkStage;
    public string CheckStage {
        get{return checkStage;}
        private set{
            checkStage=value;
            if(value!=null&&Progress!=null)Progress(value);
        }
    }
    async Task<string> Generate(string text,CancellationToken token,int windowK,string model,string effort,Action<string> append,Picture[] photos,string instruction){
        InputCount=GeneratedCount=0;EvalSeconds=0;
        bool cloud=IsCloud(model);
        if(!cloud&&model!="qwen"&&!Connection.IsCustom(model))throw new ApplicationException("请选择本地或云端模型。");
        effort=Level(model,effort);
        bool thinking=effort!="off";
        if(!cloud&&(windowK<4||windowK>32))throw new ArgumentOutOfRangeException("windowK");
        int available=(cloud&&!Connection.IsCustom(model)?1000000:windowK*1024)-DialogueBuffer.Estimate(text,photos.Length)-DialogueBuffer.Estimate(instruction,0);
        int omitted;
        bool extraction=instruction==CodeCheck.ExtractRule||instruction==CodeCheck.AuditRule;
        omitted=0;
        var prompt=extraction?new List<object>():buffer.Select(available-Math.Min(2048,windowK*128),out omitted);
        if(!extraction)OmittedTurns=omitted;
        var parts=new List<string>();
        foreach(var pic in photos)parts.Add(pic.Data);
        var question=DialogueBuffer.User(text,parts);
        prompt.Add(question);
        var json = new JavaScriptSerializer{MaxJsonLength=80*1024*1024};
        int budget=44*1024*1024;
        for(int i=prompt.Count-1;i>=0;i--){
            budget-=json.Serialize(prompt[i]).Length;
            if(budget>=0)continue;
            if(i==prompt.Count-1)throw new ApplicationException("图片过大，请分开发送。");
            int remove=(i/2+1)*2;
            prompt.RemoveRange(0,remove);OmittedTurns+=remove/2;break;
        }
        if(Connection.IsCustom(model)){
            if(model!=Connection.ActiveId)throw new ApplicationException("请选择原来的供应商和模型");
            var service=Endpoint.Active;
            var timer=System.Diagnostics.Stopwatch.StartNew();
            var output=await service.Send(instruction,prompt,windowK,effort,x=>{Count(null,x);append(x);},token,
                extraction?(Action<string>)null:t=>Count(t,null),extraction?CodeCheck.Schema():null);
            InputCount=service.Input;GeneratedCount=service.Output;EvalSeconds=timer.Elapsed.TotalSeconds;
            return output;
        }
        var requestMessages=new List<object>{new {role="system",content=instruction}};
        foreach(var msg in prompt)requestMessages.Add(cloud?ToCloud(msg,json):msg);
        int tag=windowK==4||windowK==16||windowK==32?windowK:8;
        string localModel=cloud?null:transport==null?await OllamaRuntime.ResolveQwen(tag,token):"qwen3.5:9b-"+tag+"k";
        string purpose=extraction?(instruction==CodeCheck.AuditRule?"复核样例":"摘录样例"):instruction==CodeCheck.Fix?"自动修正":"生成回答";
        var watch=System.Diagnostics.Stopwatch.StartNew();
        log.Add(purpose+" · 发起调用",(cloud?model:localModel)+" · 上文 "+((prompt.Count-1)/2)+" 轮 · 省略 "+OmittedTurns+" 轮");
        string body;
        if(cloud){
            var data=new Dictionary<string,object>{
                {"model",model},{"messages",requestMessages},{"stream",true},{"stream_options",new{include_usage=true}},
                {"thinking",new{type=thinking?"enabled":"disabled"}}
            };
            if(extraction)data["response_format"]=new {type="json_object"};
            if(thinking)data["reasoning_effort"]=effort;
            body=json.Serialize(data);
        }else if(extraction){
            body=json.Serialize(new {model=localModel,keep_alive=OllamaRuntime.KeepAlive,options=new {num_ctx=windowK*1024,temperature=0,num_predict=2048},
                messages=requestMessages,think=false,stream=true,format=CodeCheck.Schema()});
        }else body=json.Serialize(new {model=localModel,keep_alive=OllamaRuntime.KeepAlive,options=new {num_ctx=windowK*1024},messages=requestMessages,think=thinking,stream=true});
        using(var request=new HttpRequestMessage(HttpMethod.Post,cloud?"https://api.deepseek.com/chat/completions":"http://127.0.0.1:11434/api/chat")){
            if(cloud){
                string key=keySource();
                if(String.IsNullOrWhiteSpace(key))throw new ApplicationException("未找到 DeepSeek 密钥。");
                request.Headers.Authorization=new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer",key.Trim());
            }
            request.Content = new StringContent(body, Encoding.UTF8, "application/json");
            using (var response = await (transport??(cloud?Cloud:LocalClient)).SendAsync(request,HttpCompletionOption.ResponseHeadersRead,token))
            {
                log.Add(purpose+" · HTTP "+(int)response.StatusCode,watch.ElapsedMilliseconds+" ms");
                if(!response.IsSuccessStatusCode){
                    int status=(int)response.StatusCode;
                    if(cloud)throw new ApplicationException(status==401?"DeepSeek 密钥无效。":status==402?"DeepSeek 余额不足。":status==429?"DeepSeek 请求过于频繁。":"DeepSeek 云端请求失败："+status);
                    if(status==404)throw new ApplicationException("本机缺少 qwen3.5:9b-"+tag+"k，请检查 Ollama。");
                    throw new ApplicationException(status==400?"本地请求无效或上下文过长，请新建会话或缩短输入。":
                        status==413?"图片过大，请压缩后重试。":status==404?"Ollama 找不到 qwen3.5:9b-"+tag+"k，请检查本地模型。":"本地 Qwen 接口错误："+status);
                }
                var result=new StringBuilder();
                string finish=null;
                using(var trace=!cloud&&thinking?new RunLog.ThinkingTrace(log,purpose):null)
                using(var input=await response.Content.ReadAsStreamAsync())
                using(var cancel=token.Register(()=>input.Dispose()))
                using(var reader=new System.IO.StreamReader(input,Encoding.UTF8)){
                    bool done=false;
                    while(true){
                        string line=await StreamReaderGuard.ReadFrame(reader,token);
                        token.ThrowIfCancellationRequested();
                        if(line==null)break;
                        if(String.IsNullOrWhiteSpace(line))continue;
                        if(cloud){
                            if(line.StartsWith(":"))continue;
                            if(!line.StartsWith("data:"))continue;
                            string raw=line.Substring(5).Trim();
                            if(raw=="[DONE]"){done=true;break;}
                            var chunk=json.Deserialize<CloudFrame>(raw);
                            if(chunk==null||chunk.error!=null)throw new ApplicationException("DeepSeek 生成中断。");
                            if(chunk.usage!=null){InputCount=chunk.usage.prompt_tokens;GeneratedCount=chunk.usage.completion_tokens;}
                            if(chunk.choices!=null&&chunk.choices.Length>0){
                                finish=chunk.choices[0].finish_reason??finish;
                                var part=chunk.choices[0].delta;
                                if(part!=null)Count(part.reasoning_content,part.content);
                                if(part!=null&&!String.IsNullOrEmpty(part.content)){result.Append(part.content);append(part.content);}
                            }
                            continue;
                        }
                        var frame=json.Deserialize<Response>(line);
                        if(frame==null||!String.IsNullOrEmpty(frame.error))throw new ApplicationException("本地生成失败，请检查上下文容量。");
                        var delta=frame.message;
                        if(delta!=null){
                            if(trace!=null)trace.Push(delta.thinking);
                            Count(delta.thinking,delta.content);
                        }
                        if(delta!=null&&!String.IsNullOrEmpty(delta.content)){
                            result.Append(delta.content);append(delta.content);
                        }
                        if(frame.done){
                            finish=frame.done_reason;
                            if(trace!=null)trace.Dispose();
                            if(finish=="length")log.Add(purpose+" · 输出达上限","输出 "+frame.eval_count+" tokens · 正文 "+result.Length+" 字符");
                            InputCount=frame.prompt_eval_count;GeneratedCount=frame.eval_count;EvalSeconds=frame.eval_duration/1e9;
                            done=true;break;
                        }
                    }
                    if(!done)throw new ApplicationException("连接已中断，请重试。");
                }
                token.ThrowIfCancellationRequested();
                if(finish=="length")throw new ApplicationException("回复达到长度上限，已保留已生成的部分。");
                if(finish=="tool_calls"||finish=="content_filter")throw new ApplicationException("未生成完整正文，请调整问题后重试。");
                var answer=result.ToString().Trim();
                if (answer.Length == 0) throw new ApplicationException("本次没有收到正文，试试把问题拆短一点。");

                log.Add(purpose+" · 收到完整回复",watch.ElapsedMilliseconds+" ms · 输入 "+InputCount+" / 输出 "+GeneratedCount+" tokens");
                return answer;
            }
        }
    }
    public class CloudFrame { public Choice[] choices{get;set;} public Usage usage{get;set;} public object error{get;set;} }
    public class Choice {public string finish_reason{get;set;} public Message delta{get;set;} }
    public class Usage {public int prompt_tokens{get;set;} public int completion_tokens{get;set;} }
    public class Response {
        public Message message {get;set;}
        public string error {get;set;}
        public bool done {get;set;} public string done_reason{get;set;}
        public int prompt_eval_count {get;set;}
        public int eval_count {get;set;}
        public long eval_duration {get;set;}
    }
    public class Message { public string thinking {get;set;} public string reasoning_content {get;set;} public string content {get;set;} }
}

