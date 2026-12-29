using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Net.Http;
using System.Web.Script.Serialization;
using Map=System.Collections.Generic.Dictionary<string,object>;

sealed partial class Endpoint {
    public string Protocol,Url,Key,Model;
    public string CustomHeaders {get;set;}
    public string ProxyMode {get;set;}
    public string ProxyUrl {get;set;}
    public bool AllowHttp {get;set;}
    public bool AutoStartLocal {get;set;}
    public bool CloudRelay {get;set;}
#if FLOAT_TEST
    internal HttpClient TestClient;
#endif
    internal bool CloudTag { get{return IsCloudTagged(Model);} }
    internal static bool IsCloudTagged(string id){
        string s=id??"";
        return s.EndsWith(":cloud",StringComparison.OrdinalIgnoreCase)||s.EndsWith("-cloud",StringComparison.OrdinalIgnoreCase);
    }
    internal bool LocalModel(string id){
        try{return !CloudRelay&&IsPrivateOrLocalHost(BaseAddress())&&!IsCloudTagged(id);}
        catch{return false;}
    }
    internal bool LocalService { get{return LocalModel(Model);} }
    internal void ApplyLifetime(Map body){
        if(!LocalService)return;
        if(EffectiveProtocol=="Ollama")body["keep_alive"]=OllamaRuntime.KeepAlive;
        if(Protocol=="LM Studio"||(BaseAddress().Port==1234&&EffectiveProtocol=="OpenAI"))body["ttl"]=600;
    }
    public string ProviderId {get;set;}
    public List<string> Models {get;set;}
    public string Label {get;set;}
    internal string Preferred;
    internal string Caption {
        get{
            if(!String.IsNullOrWhiteSpace(Label))return Label;
            try{return Protocol+" · "+new Uri(Url).Host;}catch{return Protocol??"未命名";}
        }
    }
    public static Endpoint Active;
    public static string Root { get { return AppPaths.ProvidersDir; } }

    static readonly HttpClient client=new HttpClient(new HttpClientHandler{AllowAutoRedirect=false}){Timeout=TimeSpan.FromMinutes(6)};
    static readonly HttpClient local=new HttpClient(new HttpClientHandler{AllowAutoRedirect=false,UseProxy=false}){Timeout=TimeSpan.FromMinutes(6)};
    static object Get(object obj,params string[] keys){
        foreach(var k in keys){
            var d=obj as Map;
            var a=obj as object[];
            if(k=="0"&&a!=null&&a.Length>0)obj=a[0];
            else if(d==null||!d.TryGetValue(k,out obj))return null;
        }
        return obj;
    }

    static string CleanErrorDetail(JavaScriptSerializer json,string raw){
        if(String.IsNullOrWhiteSpace(raw))return "";
        string text=raw.Trim();
        try{
            var doc=json.DeserializeObject(text);
            string msg=(Get(doc,"error","message")??Get(doc,"error","type")??Get(doc,"message")??Get(doc,"error")) as string;
            if(!String.IsNullOrWhiteSpace(msg))text=msg.Trim();
        }catch{}
        text=RunLog.Clean(text).Replace('\r',' ').Replace('\n',' ').Trim();
        return text.Length>120?text.Substring(0,120)+"…":text;
    }

    internal ApplicationException Failure(int code,string detail,bool image){
        string d=(detail??"").ToLowerInvariant();
        string reason=code==401||code==403?"检查密钥、自定义 Header 或分组权限":
            code==413||d.Contains("image too large")?"请求过大，请缩小图片或分批发":
            code==429?"请求限流或额度不足":
            code==402?"账户余额不足":
            code==404||code==405?"核对接口路径与模型 ID":
            d.Contains("context_length")||d.Contains("context size")||d.Contains("maximum context")?"上下文超出限制，请新建会话或调小容量":
            d.Contains("unsupported_image")||d.Contains("does not support image")||d.Contains("not support vision")?"模型不支持图片，请切换视觉模型":
            d.Contains("invalid_image")||d.Contains("decode image")?"图片解码失败，请换 PNG 或 JPEG":
            d.Contains("reasoning_effort")||d.Contains("does not support thinking")?"模型拒绝思考参数":
            code>=500?"上游服务异常，请检查服务日志":
            image?"图片请求失败，请核对协议并测试识图":"请求未通过，请核对接口与模型";
        string brief=CleanErrorDetail(new JavaScriptSerializer(),detail);
        string suffix=brief.Length>0&&!reason.Contains(brief)?"（"+brief+"）":"";
        return new ApplicationException(EffectiveProtocol+" · "+(code>0?"HTTP "+code:"流式错误")+" · "+reason+suffix);
    }

    static bool IsNonParamError(string detailLower){
        foreach(string kw in new[]{
            "context_length","context size","maximum context","too many tokens",
            "unsupported_image","does not support image","not support vision","invalid_image","decode image",
            "quota","balance","insufficient","billing","not_found","does not exist","model not found",
            "invalid_api_key","unauthorized","permission","policy","content_filter","safety"
        })if(detailLower.Contains(kw))return true;
        return false;
    }

    static bool LegacyClaude3(string model){
        if(String.IsNullOrEmpty(model))return false;
        return model.StartsWith("claude-3-opus",StringComparison.OrdinalIgnoreCase)||
               model.StartsWith("claude-3-sonnet",StringComparison.OrdinalIgnoreCase)||
               model.StartsWith("claude-3-haiku",StringComparison.OrdinalIgnoreCase);
    }

    static int ThinkingBudget(string effort){
        switch(effort){
            case "low":return 2048;
            case "medium":return 6144;
            case "high":return 12288;
            case "max":return 20480;
            case "on":return 4096;
            default:return 0;
        }
    }

    // Stream splitter for local engines (llama.cpp / Strata / vLLM) emitting inline <think>...</think> tags.
    internal sealed class ThinkTagSplitter {
        const string Open="<think>",Close="</think>";
        readonly Action<string> onThought,onAnswer;
        readonly StringBuilder buf=new StringBuilder();
        bool inThink,startedContent;
        public ThinkTagSplitter(Action<string> thought,Action<string> answer){onThought=thought;onAnswer=answer;}
        public void Push(string chunk){
            if(String.IsNullOrEmpty(chunk))return;
            if(startedContent&&!inThink){if(onAnswer!=null)onAnswer(chunk);return;}
            buf.Append(chunk);
            Drain(false);
        }
        public void Flush(){Drain(true);}
        void Drain(bool final){
            while(buf.Length>0){
                string s=buf.ToString();
                if(!inThink){
                    int lead=0;
                    while(lead<s.Length&&Char.IsWhiteSpace(s[lead]))lead++;
                    if(!startedContent&&lead==s.Length){if(final){buf.Clear();if(onAnswer!=null)onAnswer(s);}return;}
                    if(!startedContent&&s.Length-lead<Open.Length&&Open.StartsWith(s.Substring(lead),StringComparison.OrdinalIgnoreCase)){
                        if(!final)return;
                    }
                    if(!startedContent&&s.Length-lead>=Open.Length&&s.Substring(lead,Open.Length).Equals(Open,StringComparison.OrdinalIgnoreCase)){
                        inThink=true;
                        buf.Remove(0,lead+Open.Length);
                        continue;
                    }
                    startedContent=true;
                    buf.Clear();
                    if(onAnswer!=null)onAnswer(s);
                    return;
                }else{
                    int idx=s.IndexOf(Close,StringComparison.OrdinalIgnoreCase);
                    if(idx>=0){
                        if(idx>0&&onThought!=null)onThought(s.Substring(0,idx));
                        buf.Remove(0,idx+Close.Length);
                        inThink=false;
                        // Trim leading newlines directly following </think>
                        while(buf.Length>0&&(buf[0]=='\r'||buf[0]=='\n'))buf.Remove(0,1);
                        continue;
                    }
                    if(final){
                        buf.Clear();
                        if(onThought!=null)onThought(s);
                        return;
                    }
                    int keep=Math.Min(s.Length,Close.Length-1);
                    int emitLen=s.Length-keep;
                    if(emitLen>0){
                        if(onThought!=null)onThought(s.Substring(0,emitLen));
                        buf.Remove(0,emitLen);
                    }
                    return;
                }
            }
        }
    }

    [ScriptIgnore] public int Input {get;private set;}
    [ScriptIgnore] public int Output {get;private set;}
    static readonly object compatGate=new object();
    static readonly Dictionary<string,HashSet<string>> unsupportedByKey=new Dictionary<string,HashSet<string>>(StringComparer.OrdinalIgnoreCase);

    internal static string CompatFlag(string field,bool isOff){
        if(!isOff)return field;
        switch(field){
            case "thinkingConfig":case "thinking":case "reasoning_effort":
            case "reasoning":case "chat_template_kwargs":case "enable_thinking":case "think":
                return field+":off";
            default:return field;
        }
    }
    static bool IsUnsupported(string key,string field){
        lock(compatGate){
            HashSet<string> set;
            return unsupportedByKey.TryGetValue(key,out set)&&set.Contains(field);
        }
    }
    static void MarkUnsupported(string key,IEnumerable<string> fields){
        lock(compatGate){
            HashSet<string> set;
            if(!unsupportedByKey.TryGetValue(key,out set))unsupportedByKey[key]=set=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach(string f in fields)set.Add(f);
        }
    }

    public async Task<string> Send(string system,List<object> history,int k,string effort,Action<string> emit,CancellationToken token,Action<string> onThought=null,object schema=null){
        var json=new JavaScriptSerializer{MaxJsonLength=80000000};
        string proto=EffectiveProtocol;
        bool gem=proto=="Gemini",ant=proto=="Anthropic",oll=proto=="Ollama",resp=Responses;
        bool chat=!gem&&!ant&&!oll&&!resp;
        var baseUri=BaseAddress();
        var targetUri=Address();
        string compatKey=(ProviderId??baseUri.Authority)+"|"+Model;

        bool vision=false;
        var messages=new List<object>();
        if(!gem&&!ant&&!resp)messages.Add(new ChatMessage{role="system",content=system});
        foreach(var raw in history){
            string role,text;
            string[] imgs=null;
            var typed=raw as ChatMessage;
            if(typed!=null){
                role=typed.role;text=typed.content;
                var withImg=typed as ChatImageMessage;
                if(withImg!=null)imgs=withImg.images;
            }else{
                var row=json.DeserializeObject(json.Serialize(raw));
                role=(string)Get(row,"role");text=(string)Get(row,"content");
                var arr=Get(row,"images") as object[];
                if(arr!=null){
                    imgs=new string[arr.Length];
                    for(int i=0;i<arr.Length;i++)imgs[i]=arr[i] as string;
                }
            }
            if(oll){
                if(imgs!=null&&imgs.Length>0)vision=true;
                messages.Add(typed??raw);
                continue;
            }
            var parts=new List<object>();
            if(imgs!=null&&imgs.Length>0)vision=true;
            if(imgs!=null)foreach(string data in imgs){
                if(String.IsNullOrEmpty(data))continue;
                string mime=data.StartsWith("/9j/")?"image/jpeg":"image/png";
                if(resp)parts.Add(new{type="input_image",image_url="data:"+mime+";base64,"+data});
                else if(gem)parts.Add(new{inline_data=new{mime_type=mime,data}});
                else if(ant)parts.Add(new{type="image",source=new{type="base64",media_type=mime,data}});
                else parts.Add(new{type="image_url",image_url=new{url="data:"+mime+";base64,"+data}});
            }
            if(gem){
                if(!String.IsNullOrEmpty(text))parts.Add(new{text});
                messages.Add(new{role=role=="assistant"?"model":role,parts});
            }else if(parts.Count==0)messages.Add(new ChatMessage{role=role,content=text});
            else{
                if(!String.IsNullOrEmpty(text))parts.Insert(0,new{type=resp?"input_text":"text",text});
                messages.Add(new{role,content=parts});
            }
        }

        bool isStudio=!oll&&!CloudRelay&&baseUri.IsLoopback&&(Protocol=="LM Studio"||Protocol=="LM Studio (Responses)"||baseUri.Port==1234);
        if((oll||isStudio)&&AutoStartLocal&&baseUri.IsLoopback&&!CloudRelay){
#if FLOAT_TEST
            if(TestClient==null)
#endif
            await OllamaRuntime.Ensure(baseUri,token,isStudio);
        }

        bool enabled=effort!="auto"&&effort!="off"&&!String.IsNullOrEmpty(effort);
        bool isOff=!enabled;
        string eff=effort=="on"?"medium":effort;

        var body=new Map{{"model",Model},{"messages",messages},{"stream",true}};
        if(gem){
            body=new Map{{"system_instruction",new{parts=new[]{new{text=system}}}},{"contents",messages}};
            var genCfg=new Map();
            if(schema!=null&&!IsUnsupported(compatKey,"generationConfig"))genCfg["responseMimeType"]="application/json";
            int budget=ThinkingBudget(effort);
            if(enabled&&budget>0&&!IsUnsupported(compatKey,"thinkingConfig")){
                genCfg["thinkingConfig"]=new Map{{"thinkingBudget",budget},{"includeThoughts",true}};
            }else if(isOff&&!IsUnsupported(compatKey,CompatFlag("thinkingConfig",true))){
                genCfg["thinkingConfig"]=new Map{{"thinkingBudget",0}};
            }
            if(genCfg.Count>0)body["generationConfig"]=genCfg;
        }
        if(ant){
            body["system"]=system;
            int baseOut=LegacyClaude3(Model)?4096:8192;
            int budget=ThinkingBudget(effort);
            if(enabled&&budget>=1024&&!LegacyClaude3(Model)&&!IsUnsupported(compatKey,"thinking")){
                body["thinking"]=new Map{{"type","enabled"},{"budget_tokens",budget}};
                body["max_tokens"]=budget+baseOut; // Strictly max_tokens > budget_tokens
            }else{
                body["max_tokens"]=baseOut;
                if(isOff&&!LegacyClaude3(Model)&&!IsUnsupported(compatKey,CompatFlag("thinking",true)))
                    body["thinking"]=new Map{{"type","disabled"}};
            }
        }
        ApplyLifetime(body);
        if(oll){
            body["options"]=schema==null?(object)new{num_ctx=k*1024}:new{num_ctx=k*1024,temperature=0,num_predict=2048};
            if(!IsUnsupported(compatKey,CompatFlag("think",isOff)))body["think"]=enabled;
            if(schema!=null&&!IsUnsupported(compatKey,"format"))body["format"]=schema;
        }
        if(resp){
            body=new Map{{"model",Model},{"input",messages},{"instructions",system},{"stream",true},{"store",false}};
            if(!IsUnsupported(compatKey,CompatFlag("reasoning",isOff)))
                body["reasoning"]=new{effort=enabled?eff:"none"};
        }else if(chat){
            string host=targetUri.Host??"";
            bool isDeepSeek=host.Equals("api.deepseek.com",StringComparison.OrdinalIgnoreCase)||
                Model.StartsWith("deepseek-v4",StringComparison.OrdinalIgnoreCase);
            bool isDashOrSilicon=host.IndexOf("dashscope.aliyuncs.com",StringComparison.OrdinalIgnoreCase)>=0||
                host.IndexOf("siliconflow.cn",StringComparison.OrdinalIgnoreCase)>=0;
            bool isUnifiedGateway=host.IndexOf("ai-gateway.vercel.sh",StringComparison.OrdinalIgnoreCase)>=0||
                host.IndexOf("openrouter.ai",StringComparison.OrdinalIgnoreCase)>=0;

            if(isDeepSeek){
                if(!IsUnsupported(compatKey,CompatFlag("thinking",isOff)))body["thinking"]=new{type=enabled?"enabled":"disabled"};
            }else if(isDashOrSilicon){
                if(!IsUnsupported(compatKey,CompatFlag("enable_thinking",isOff)))body["enable_thinking"]=enabled;
            }else if(isUnifiedGateway){
                if(!IsUnsupported(compatKey,CompatFlag("reasoning",isOff)))
                    body["reasoning"]=enabled?(object)new{enabled=true,effort=eff}:new{enabled=false,effort="none"};
            }else if(LocalService){
                // Local OpenAI engines (LM Studio, llama.cpp, Strata, vLLM, SGLang):
                // Explicitly override server UI/template thinking defaults via both standard knobs.
                if(!IsUnsupported(compatKey,CompatFlag("chat_template_kwargs",isOff)))
                    body["chat_template_kwargs"]=new Map{{"enable_thinking",enabled}};
                if(!IsUnsupported(compatKey,CompatFlag("reasoning_effort",isOff)))
                    body["reasoning_effort"]=enabled?eff:"none";
            }else{
                // Generic OpenAI-compatible cloud APIs & local CloudRelay proxies.
                if(!IsUnsupported(compatKey,CompatFlag("reasoning_effort",isOff)))
                    body["reasoning_effort"]=enabled?eff:"none";
            }
            if(schema!=null&&!IsUnsupported(compatKey,"response_format"))body["response_format"]=new{type="json_object"};
            if(!IsUnsupported(compatKey,"stream_options"))body["stream_options"]=new{include_usage=true};
        }
        foreach(string f in new[]{"stream_options","response_format","generationConfig","format","ttl","keep_alive","think","thinking","reasoning_effort","reasoning","chat_template_kwargs","enable_thinking"}){
            if(IsUnsupported(compatKey,CompatFlag(f,isOff)))body.Remove(f);
        }

        var strippedThisCall=new List<string>();
        bool opaqueTried=false;
        var http=ClientFor(targetUri);

        for(int attempt=0;attempt<6;attempt++){
            Input=Output=0;
            var currentUri=targetUri;
            HttpResponseMessage res=null;
            try{
                for(int hop=0;hop<3;hop++){
                    var req=new HttpRequestMessage(HttpMethod.Post,currentUri);
                    try{
                        Authenticate(req);
                        req.Content=new StringContent(json.Serialize(body),Encoding.UTF8,"application/json");
                        req.Headers.ExpectContinue=false;
                        if(!oll)req.Headers.Accept.ParseAdd("text/event-stream");
                        res=await http.SendAsync(req,HttpCompletionOption.ResponseHeadersRead,token);
                    }finally{req.Dispose();}
                    int sc=(int)res.StatusCode;
                    if((sc==307||sc==308)&&hop<2&&res.Headers.Location!=null){
                        var next=res.Headers.Location.IsAbsoluteUri?res.Headers.Location:new Uri(currentUri,res.Headers.Location);
                        bool sameOrigin=String.Equals(next.Scheme,currentUri.Scheme,StringComparison.OrdinalIgnoreCase)&&
                            String.Equals(next.Host,currentUri.Host,StringComparison.OrdinalIgnoreCase)&&next.Port==currentUri.Port;
                        res.Dispose();res=null;
                        if(!sameOrigin)throw new ApplicationException("拒绝跨源重定向："+SafeUriText(next));
                        currentUri=next;
                        continue;
                    }
                    break;
                }
                if(!res.IsSuccessStatusCode){
                    string detail="";
                    using(var fail=await res.Content.ReadAsStreamAsync())
                    using(token.Register(()=>{try{fail.Dispose();}catch{}}))
                    using(var reader=new StreamReader(fail)){
                        var brief=new char[4096];
                        try{detail=new string(brief,0,await reader.ReadAsync(brief,0,brief.Length));}catch(IOException){}
                    }
                    int status=(int)res.StatusCode;
                    string lower=detail.ToLowerInvariant();
                    string rejected=null;
                    if((status==400||status==422)&&!IsNonParamError(lower)){
                        foreach(string field in new[]{"stream_options","response_format","thinkingConfig","generationConfig","format","ttl","keep_alive","chat_template_kwargs","enable_thinking","reasoning_effort","reasoning","thinking","think"}){
                            bool present=field=="thinkingConfig"
                                ?(body.ContainsKey("generationConfig")&&((Map)body["generationConfig"]).ContainsKey("thinkingConfig"))
                                :body.ContainsKey(field);
                            if(!present)continue;
                            if(field=="think"&&enabled)continue;
                            if(lower.Contains(field.ToLowerInvariant())||
                               (field=="stream_options"&&lower.Contains("include_usage"))||
                               (field=="generationConfig"&&lower.Contains("responsemimetype"))||
                               (field=="thinkingConfig"&&(lower.Contains("thinkingbudget")||lower.Contains("thinking_budget")||lower.Contains("thinking budget")||lower.Contains("budget")))||
                               (field=="chat_template_kwargs"&&(lower.Contains("chat_template")||lower.Contains("enable_thinking")))||
                               (field=="enable_thinking"&&lower.Contains("thinking"))||
                               (field=="reasoning_effort"&&(lower.Contains("reasoning effort")||(isOff&&lower.Contains("reasoning")&&lower.Contains("none"))))||
                               (field=="thinking"&&lower.Contains("budget_tokens"))){
                                rejected=field;break;
                            }
                        }
                        // Opaque 400 fallback: strip optional telemetry or proactive thinking-off overrides safely.
                        if(rejected==null&&!opaqueTried){
                            var fallbacks=isOff
                                ?new[]{"chat_template_kwargs","enable_thinking","reasoning_effort","reasoning","thinking","thinkingConfig","stream_options","ttl","keep_alive"}
                                :new[]{"stream_options","ttl","keep_alive"};
                            foreach(string opt in fallbacks){
                                bool present=opt=="thinkingConfig"
                                    ?(body.ContainsKey("generationConfig")&&((Map)body["generationConfig"]).ContainsKey("thinkingConfig"))
                                    :body.ContainsKey(opt);
                                if(present){rejected=opt;if(opt=="stream_options"||opt=="ttl"||opt=="keep_alive")opaqueTried=true;break;}
                            }
                        }
                    }
                    if(rejected==null)throw Failure(status,detail,vision);
                    if(rejected=="thinkingConfig"){
                        var gc=body["generationConfig"] as Map;
                        if(gc!=null){gc.Remove("thinkingConfig");if(gc.Count==0)body.Remove("generationConfig");}
                    }else{
                        body.Remove(rejected);
                        if(ant&&rejected=="thinking")body["max_tokens"]=LegacyClaude3(Model)?4096:8192;
                    }
                    strippedThisCall.Add(CompatFlag(rejected,isOff));
                    continue;
                }

                // Only commit stripped params to cache after receiving a 2xx success!
                if(strippedThisCall.Count>0)MarkUnsupported(compatKey,strippedThisCall);

                bool complete=!oll;
                var answer=new StringBuilder();
                var splitter=schema==null?new ThinkTagSplitter(onThought,p=>{answer.Append(p);if(emit!=null)emit(p);}):null;
                using(var stream=await res.Content.ReadAsStreamAsync())
                using(token.Register(()=>{try{stream.Dispose();}catch{}}))
                using(var reader=new StreamReader(stream)){
                    while(true){
                        token.ThrowIfCancellationRequested();
                        var line=await StreamReaderGuard.ReadFrame(reader,token);
                        if(line==null)break;
                        if(line.StartsWith("data:"))line=line.Substring(5).Trim();
                        if(line=="[DONE]")break;
                        if(!line.StartsWith("{"))continue;
                        var row=json.DeserializeObject(line);
                        string kind=Get(row,"type") as string;
                        if(Get(row,"error")!=null||kind=="response.failed"||kind=="error"||kind=="response.incomplete")
                            throw Failure(0,line,vision);
                        var usage=Get(row,"response","usage")??Get(row,"usage")??Get(row,"message","usage")??Get(row,"usageMetadata")??row;
                        Input=Convert.ToInt32(Get(usage,"prompt_tokens")??Get(usage,"input_tokens")??Get(usage,"promptTokenCount")??Get(usage,"prompt_eval_count")??Input);
                        Output=Convert.ToInt32(Get(usage,"completion_tokens")??Get(usage,"output_tokens")??Get(usage,"candidatesTokenCount")??Get(usage,"eval_count")??Output);
                        string piece="",thought=null;
                        if(kind=="response.reasoning_summary_text.delta")thought=Get(row,"delta") as string;
                        else if(ant){
                            string dt=Get(row,"delta","type") as string;
                            if(dt=="thinking_delta")thought=Get(row,"delta","thinking") as string;
                        }
                        else if(oll)thought=Get(row,"message","thinking") as string;
                        else if(chat)thought=(Get(row,"choices","0","delta","reasoning_content")??Get(row,"choices","0","delta","reasoning")??Get(row,"choices","0","message","reasoning_content")) as string;
                        if(!String.IsNullOrEmpty(thought)&&onThought!=null)onThought(thought);
                        if(resp){
                            if(kind=="response.output_text.delta"||kind=="response.refusal.delta")piece=Get(row,"delta") as string;
                            else if(answer.Length==0&&(kind=="response.completed"||Get(row,"output")!=null)){
                                var output=(Get(row,"response","output")??Get(row,"output")) as object[];
                                if(output!=null)foreach(var message in output){
                                    var blocks=Get(message,"content") as object[];
                                    if(blocks!=null)foreach(var part in blocks)if(Object.Equals(Get(part,"type"),"output_text"))piece+=Get(part,"text") as string;
                                }
                            }
                        }else if(gem){
                            var blocks=Get(row,"candidates","0","content","parts") as object[];
                            if(blocks!=null)foreach(var part in blocks){
                                var fragment=Get(part,"text") as string;
                                if(String.IsNullOrEmpty(fragment))continue;
                                if(!Object.Equals(Get(part,"thought"),true))piece+=fragment;
                                else if(onThought!=null)onThought(fragment);
                            }
                        }else if(ant)piece=Get(row,"delta","text") as string;
                        else if(oll)piece=Get(row,"message","content") as string;
                        else piece=(Get(row,"choices","0","delta","content")??Get(row,"choices","0","message","content")) as string;
                        if(!String.IsNullOrEmpty(piece)){
                            if(splitter!=null)splitter.Push(piece);
                            else{answer.Append(piece);if(emit!=null)emit(piece);}
                        }
                        if(answer.Length>2000000)throw new ApplicationException("回复过长");
                        if(oll&&Object.Equals(Get(row,"done"),true)){
                            if(Object.Equals(Get(row,"done_reason"),"length"))throw new ApplicationException("回复达到长度上限，已保留已生成的部分。");
                            complete=true;
                        }
                        if(kind=="response.completed"||Object.Equals(Get(row,"done"),true)||Object.Equals(Get(row,"type"),"message_stop"))break;
                    }
                }
                if(splitter!=null)splitter.Flush();
                token.ThrowIfCancellationRequested();
                if(!complete)throw new ApplicationException("本地回复中断，请检查模型服务。");
                if(answer.Length==0)throw new ApplicationException("没有收到正文，请核对模型与协议。");
                return answer.ToString();
            }finally{if(res!=null)res.Dispose();}
        }
        throw Failure(400,"参数降级重试耗尽",vision);
    }
}
