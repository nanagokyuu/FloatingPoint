using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

internal sealed class ProviderPreset {
    public string Name,Protocol,DefaultUrl,Hint;
    public bool IsLocal;
}

sealed partial class Endpoint {
    internal static readonly string[] CanonicalProtocols={
        "OpenAI",
        "OpenAI Responses",
        "Anthropic",
        "Gemini",
        "Ollama"
    };
    // Local engines first, followed by major cloud gateways (including Vercel AI Gateway).
    internal static readonly ProviderPreset[] Presets={
        new ProviderPreset{Name="Ollama",Protocol="Ollama",DefaultUrl="http://127.0.0.1:11434/api",IsLocal=true,Hint="本机或局域网 Ollama"},
        new ProviderPreset{Name="LM Studio",Protocol="OpenAI",DefaultUrl="http://127.0.0.1:1234/v1",IsLocal=true,Hint="本机 LM Studio Chat Completions 接口"},
        new ProviderPreset{Name="LM Studio (Responses)",Protocol="OpenAI Responses",DefaultUrl="http://127.0.0.1:1234/v1",IsLocal=true,Hint="本机 LM Studio Responses 接口（原生支持 reasoning.effort 精准开关思考）"},
        new ProviderPreset{Name="llama.cpp",Protocol="OpenAI",DefaultUrl="http://127.0.0.1:8080/v1",IsLocal=true,Hint="llama-server OpenAI 兼容接口"},
        new ProviderPreset{Name="Strata",Protocol="OpenAI",DefaultUrl="http://127.0.0.1:8080/v1",IsLocal=true,Hint="Strata 本地 MoE 引擎（OpenAI 接口）"},
        new ProviderPreset{Name="Strata (Anthropic)",Protocol="Anthropic",DefaultUrl="http://127.0.0.1:8080/v1",IsLocal=true,Hint="Strata Anthropic 兼容接口"},
        new ProviderPreset{Name="vLLM / SGLang",Protocol="OpenAI",DefaultUrl="http://127.0.0.1:8000/v1",IsLocal=true,Hint="本机或内网 vLLM / SGLang"},
        new ProviderPreset{Name="Vercel AI Gateway",Protocol="OpenAI",DefaultUrl="https://ai-gateway.vercel.sh/v1",IsLocal=false,Hint="统一网关，模型格式 provider/model"},
        new ProviderPreset{Name="OpenRouter",Protocol="OpenAI",DefaultUrl="https://openrouter.ai/api/v1",IsLocal=false,Hint="多模型聚合网关"},
        new ProviderPreset{Name="OpenAI",Protocol="OpenAI",DefaultUrl="https://api.openai.com/v1",IsLocal=false,Hint="OpenAI Chat Completions"},
        new ProviderPreset{Name="OpenAI Responses",Protocol="OpenAI Responses",DefaultUrl="https://api.openai.com/v1",IsLocal=false,Hint="OpenAI Responses API"},
        new ProviderPreset{Name="Anthropic",Protocol="Anthropic",DefaultUrl="https://api.anthropic.com/v1",IsLocal=false,Hint="Anthropic Messages"},
        new ProviderPreset{Name="Gemini",Protocol="Gemini",DefaultUrl="https://generativelanguage.googleapis.com/v1beta",IsLocal=false,Hint="Google Gemini 原生"},
        new ProviderPreset{Name="DeepSeek",Protocol="OpenAI",DefaultUrl="https://api.deepseek.com/v1",IsLocal=false,Hint="DeepSeek API"},
        new ProviderPreset{Name="Azure OpenAI",Protocol="OpenAI",DefaultUrl="https://<resource>.openai.azure.com/openai/deployments/<deployment>/chat/completions?api-version=2024-10-21",IsLocal=false,Hint="使用自定义 Header: api-key"},
        new ProviderPreset{Name="阿里云百炼",Protocol="OpenAI",DefaultUrl="https://dashscope.aliyuncs.com/compatible-mode/v1",IsLocal=false,Hint="DashScope OpenAI 兼容"},
        new ProviderPreset{Name="硅基流动",Protocol="OpenAI",DefaultUrl="https://api.siliconflow.cn/v1",IsLocal=false,Hint="SiliconFlow"},
        new ProviderPreset{Name="Groq",Protocol="OpenAI",DefaultUrl="https://api.groq.com/openai/v1",IsLocal=false,Hint="Groq 高速推理"},
        new ProviderPreset{Name="自定义网关",Protocol="OpenAI",DefaultUrl="",IsLocal=false,Hint="任意 OpenAI / 兼容地址"}
    };
    // Backwards-compatible map for legacy callers & tests.
    internal static readonly Dictionary<string,string> Defaults=BuildDefaults();
    static Dictionary<string,string> BuildDefaults(){
        var d=new Dictionary<string,string>(StringComparer.Ordinal);
        foreach(var p in Presets)d[p.Name]=p.DefaultUrl;
        d["Sub2API · Responses"]="";
        d["Sub2API · Chat Completions"]="";
        d["Mistral"]="https://api.mistral.ai/v1";
        d["自定义 · OpenAI 兼容"]="";
        return d;
    }
    internal static string CanonicalProtocol(string protocol){
        if(String.IsNullOrWhiteSpace(protocol))return "OpenAI";
        switch(protocol){
            case "Ollama":return "Ollama";
            case "Anthropic":case "Strata (Anthropic)":return "Anthropic";
            case "Gemini":return "Gemini";
            case "OpenAI Responses":case "LM Studio (Responses)":case "Sub2API · Responses":return "OpenAI Responses";
            default:return "OpenAI";
        }
    }
    internal string EffectiveProtocol { get { return CanonicalProtocol(Protocol); } }
    bool Responses { get { return EffectiveProtocol=="OpenAI Responses"; } }

    // RFC1918 LAN, loopback, IPv6 ULA/link-local, and .local hostnames.
    // Strictly excludes 169.254.0.0/16 (cloud metadata 169.254.169.254).
    internal static bool IsPrivateOrLocalHost(Uri uri){
        if(uri==null)return false;
        if(uri.IsLoopback)return true;
        string host=uri.Host??"";
        if(host.EndsWith(".local",StringComparison.OrdinalIgnoreCase)||host.Equals("localhost",StringComparison.OrdinalIgnoreCase))return true;
        IPAddress ip;
        if(!IPAddress.TryParse(host,out ip))return false;
        if(ip.IsIPv4MappedToIPv6)ip=ip.MapToIPv4();
        if(IPAddress.IsLoopback(ip))return true;
        if(ip.AddressFamily==AddressFamily.InterNetwork){
            byte[] b=ip.GetAddressBytes();
            if(b[0]==10)return true;
            if(b[0]==172&&b[1]>=16&&b[1]<=31)return true;
            if(b[0]==192&&b[1]==168)return true;
            if(b[0]==169&&b[1]==254)return false; // Explicitly block link-local / cloud metadata
            return false;
        }
        if(ip.AddressFamily==AddressFamily.InterNetworkV6){
            byte[] b=ip.GetAddressBytes();
            if((b[0]&0xFE)==0xFC)return true; // fc00::/7 ULA
            if(b[0]==0xFE&&(b[1]&0xC0)==0x80)return true; // fe80::/10
        }
        return false;
    }

    static readonly object httpGate=new object();
    static readonly Dictionary<string,HttpClient> httpPool=new Dictionary<string,HttpClient>(StringComparer.OrdinalIgnoreCase);
    internal HttpClient ClientFor(Uri uri){
#if FLOAT_TEST
        if(TestClient!=null)return TestClient;
#endif
        string mode=(ProxyMode??"").Trim().ToLowerInvariant();
        if(mode=="direct"||(mode==""&&IsPrivateOrLocalHost(uri)))return local;
        if(mode=="custom"&&!String.IsNullOrWhiteSpace(ProxyUrl)){
            string key="custom|"+ProxyUrl.Trim();
            lock(httpGate){
                HttpClient cached;
                if(httpPool.TryGetValue(key,out cached))return cached;
                Uri proxyUri;
                if(!Uri.TryCreate(ProxyUrl.Trim(),UriKind.Absolute,out proxyUri)||(proxyUri.Scheme!="http"&&proxyUri.Scheme!="https"))
                    throw new ApplicationException("自定义代理地址无效，请填写 http:// 或 https:// 地址。");
                var handler=new HttpClientHandler{AllowAutoRedirect=false,UseProxy=true,Proxy=new WebProxy(proxyUri)};
                cached=new HttpClient(handler){Timeout=TimeSpan.FromMinutes(6)};
                httpPool[key]=cached;
                return cached;
            }
        }
        return client;
    }

    static string MergeQuery(string existingQuery,params KeyValuePair<string,string>[] extra){
        var list=new List<KeyValuePair<string,string>>();
        var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if(!String.IsNullOrEmpty(existingQuery)){
            string q=existingQuery.TrimStart('?');
            foreach(string part in q.Split(new[]{'&'},StringSplitOptions.RemoveEmptyEntries)){
                int eq=part.IndexOf('=');
                string k=eq>=0?part.Substring(0,eq):part;
                string v=eq>=0?part.Substring(eq+1):"";
                list.Add(new KeyValuePair<string,string>(k,v));
                seen.Add(k);
            }
        }
        if(extra!=null){
            foreach(var kv in extra){
                if(seen.Contains(kv.Key))continue;
                list.Add(new KeyValuePair<string,string>(Uri.EscapeDataString(kv.Key),Uri.EscapeDataString(kv.Value)));
            }
        }
        if(list.Count==0)return "";
        var sb=new StringBuilder();
        for(int i=0;i<list.Count;i++){
            if(i>0)sb.Append('&');
            sb.Append(list[i].Key);
            if(list[i].Value.Length>0||existingQuery.Contains(list[i].Key+"="))sb.Append('=').Append(list[i].Value);
        }
        return sb.ToString();
    }

    internal static string SafeUriText(Uri uri){
        if(uri==null)return "";
        return uri.GetLeftPart(UriPartial.Path);
    }

    internal Uri BaseAddress(){
        Uri uri;
        if(!Uri.TryCreate((Url??"").Trim(),UriKind.Absolute,out uri)||uri.UserInfo!=""||uri.Fragment!="")
            throw new ApplicationException("请填写有效的 API 地址。");
        bool httpOk=uri.Scheme=="https"||(uri.Scheme=="http"&&(IsPrivateOrLocalHost(uri)||AllowHttp));
        if(!httpOk)throw new ApplicationException("远程地址请使用 HTTPS（局域网/本机可直接 HTTP，或勾选允许非 HTTPS）。");
        string proto=EffectiveProtocol;
        string path=uri.AbsolutePath.TrimEnd('/');
        if(proto=="Gemini")path=Regex.Replace(path,@"/models/[^/]+:(streamGenerateContent|generateContent)$","");
        if(path.EndsWith("/responses",StringComparison.OrdinalIgnoreCase)&&!Responses)
            throw new ApplicationException("地址指向 /responses，请切换到 OpenAI Responses 协议。");
        if(path.EndsWith("/chat/completions",StringComparison.OrdinalIgnoreCase)&&(Responses||proto=="Ollama"||proto=="Anthropic"||proto=="Gemini"))
            throw new ApplicationException("地址指向 /chat/completions，请切换到 OpenAI 协议。");
        if(path.EndsWith("/messages",StringComparison.OrdinalIgnoreCase)&&proto!="Anthropic")
            throw new ApplicationException("地址指向 /messages，请切换到 Anthropic 协议。");
        string end=Responses?"/responses":proto=="Ollama"?"/chat":proto=="Anthropic"?"/messages":"/chat/completions";
        foreach(string part in new[]{end,proto=="Ollama"?"/tags":"/models"}){
            if(path.EndsWith(part,StringComparison.OrdinalIgnoreCase)){path=path.Substring(0,path.Length-part.Length);break;}
        }
        if(Protocol!=null&&Protocol.StartsWith("Sub2API",StringComparison.Ordinal)&&!path.EndsWith("/v1",StringComparison.OrdinalIgnoreCase))path+="/v1";
        if(path=="")path=proto=="Ollama"?"/api":proto=="Gemini"?"/v1beta":"/v1";
        if((path=="/openai"&&uri.Host=="api.groq.com")||(path=="/api"&&uri.Host=="openrouter.ai")||
           (path=="/anthropic"&&proto=="Anthropic")||path=="/compatible-mode")path+="/v1";
        var b=new UriBuilder(uri){Path=path,Fragment=""};
        if((uri.Scheme=="https"&&uri.Port==443)||(uri.Scheme=="http"&&uri.Port==80))b.Port=-1;
        return b.Uri;
    }

    public Uri Address(){
        if(String.IsNullOrWhiteSpace(Model))throw new ApplicationException("请选择或填写模型 ID。");
        var root=BaseAddress();
        string proto=EffectiveProtocol;
        var b=new UriBuilder(root);
        if((root.Scheme=="https"&&root.Port==443)||(root.Scheme=="http"&&root.Port==80))b.Port=-1;
        string path=b.Path.TrimEnd('/');
        if(proto=="Gemini"){
            if(!Regex.IsMatch(Model,@"^[\w.-]+$"))throw new ApplicationException("请填写 Gemini 模型 ID（不含 models/ 前缀）。");
            b.Path=path+"/models/"+Model+":streamGenerateContent";
            b.Query=MergeQuery(root.Query,new KeyValuePair<string,string>("alt","sse"));
            return b.Uri;
        }
        string suffix=Responses?"/responses":proto=="Ollama"?"/chat":proto=="Anthropic"?"/messages":"/chat/completions";
        if(!path.EndsWith(suffix,StringComparison.OrdinalIgnoreCase))b.Path=path+suffix;
        b.Query=root.Query.TrimStart('?');
        return b.Uri;
    }

    static readonly HashSet<string> restrictedHeaders=new HashSet<string>(StringComparer.OrdinalIgnoreCase){
        "Host","Content-Type","Content-Length","Transfer-Encoding","Connection","Expect","Upgrade"
    };
    internal static List<KeyValuePair<string,string>> ParseCustomHeaders(string raw){
        var list=new List<KeyValuePair<string,string>>();
        if(String.IsNullOrWhiteSpace(raw))return list;
        foreach(string rawLine in raw.Split('\n')){
            string line=rawLine.EndsWith("\r",StringComparison.Ordinal)?rawLine.Substring(0,rawLine.Length-1):rawLine;
            if(line.IndexOf('\r')>=0)
                throw new ApplicationException("自定义 Header 不能包含裸回车符 (CR)");
            string t=line.Trim();
            if(t.Length==0||t.StartsWith("#"))continue;
            int colon=t.IndexOf(':');
            if(colon<=0)throw new ApplicationException("自定义 Header 格式错误，请使用 Name: Value");
            string name=t.Substring(0,colon).Trim();
            string val=t.Substring(colon+1).Trim();
            if(!Regex.IsMatch(name,@"^[!#$%&'*+\-.^_`|~0-9A-Za-z]+$"))
                throw new ApplicationException("自定义 Header 名称包含非法字符："+name);
            for(int i=0;i<val.Length;i++){
                char ch=val[i];
                if((ch<0x20&&ch!='\t')||ch==0x7F)
                    throw new ApplicationException("自定义 Header 值不能包含控制字符");
            }
            if(restrictedHeaders.Contains(name))
                throw new ApplicationException("不允许覆盖受保护的传输头："+name);
            list.Add(new KeyValuePair<string,string>(name,val));
        }
        return list;
    }

    void Authenticate(HttpRequestMessage request){
        string proto=EffectiveProtocol;
        bool ant=proto=="Anthropic",gem=proto=="Gemini";
        var custom=ParseCustomHeaders(CustomHeaders);
        bool hasAuthOverride=false,hasAntVersion=false;
        foreach(var kv in custom){
            if(kv.Key.Equals("Authorization",StringComparison.OrdinalIgnoreCase)||
               kv.Key.Equals("x-api-key",StringComparison.OrdinalIgnoreCase)||
               kv.Key.Equals("x-goog-api-key",StringComparison.OrdinalIgnoreCase)||
               kv.Key.Equals("api-key",StringComparison.OrdinalIgnoreCase))hasAuthOverride=true;
            if(kv.Key.Equals("anthropic-version",StringComparison.OrdinalIgnoreCase))hasAntVersion=true;
        }
        if(ant&&!hasAntVersion)request.Headers.Add("anthropic-version","2023-06-01");
        if(!hasAuthOverride&&!String.IsNullOrEmpty(Key))
            request.Headers.Add(ant?"x-api-key":gem?"x-goog-api-key":"Authorization",(ant||gem?"":"Bearer ")+Key);
        foreach(var kv in custom){
            request.Headers.Remove(kv.Key);
            request.Headers.Add(kv.Key,kv.Value);
        }
    }

    internal static string CapabilityLabel(string protocol,string id,object payload){
        var labels=new List<string>();
        if(CanonicalProtocol(protocol)=="Ollama"){
            var caps=Get(payload,"capabilities") as object[];
            if(caps==null)return "";
            if(Array.IndexOf(caps,"completion")>=0)labels.Add("文本");
            if(Array.IndexOf(caps,"vision")>=0)labels.Add("识图");
            if(Array.IndexOf(caps,"thinking")>=0)labels.Add("思考");
            if(Array.IndexOf(caps,"embedding")>=0)labels.Add("向量");
        }else{
            foreach(var item in Get(payload,"models") as object[]??new object[0]){
                if(!Object.Equals(Get(item,"key"),id)&&!Object.Equals(Get(item,"id"),id))continue;
                if(Object.Equals(Get(item,"type"),"llm"))labels.Add("文本");
                if(Object.Equals(Get(item,"capabilities","vision"),true))labels.Add("识图");
                if(Object.Equals(Get(item,"capabilities","reasoning"),true))labels.Add("思考");
                break;
            }
        }
        return String.Join(" · ",labels);
    }

    internal async Task<string> DescribeLocal(CancellationToken token){
        var root=BaseAddress();
        bool oll=EffectiveProtocol=="Ollama";
        bool studio=!oll&&(EffectiveProtocol=="OpenAI"||EffectiveProtocol=="OpenAI Responses")&&root.AbsolutePath.TrimEnd('/')=="/v1"&&(Protocol=="LM Studio"||Protocol=="LM Studio (Responses)"||root.Port==1234);
        if(!LocalService||String.IsNullOrWhiteSpace(Model)||(!oll&&!studio))return "";
        var json=new JavaScriptSerializer{MaxJsonLength=4194304};
        var uri=oll?new Uri(root.AbsoluteUri.TrimEnd('/')+"/show"):new Uri(root.GetLeftPart(UriPartial.Authority)+"/api/v1/models");
        using(var req=new HttpRequestMessage(oll?HttpMethod.Post:HttpMethod.Get,uri)){
            Authenticate(req);
            if(oll)req.Content=new StringContent(json.Serialize(new{model=Model}),Encoding.UTF8,"application/json");
            using(var res=await ClientFor(uri).SendAsync(req,token).ConfigureAwait(false)){
                if(!res.IsSuccessStatusCode)return "";
                var payload=json.DeserializeObject(await res.Content.ReadAsStringAsync().ConfigureAwait(false));
                return CapabilityLabel(oll?"Ollama":"LM Studio",Model,payload);
            }
        }
    }

    internal static Task<string[]> DetectOllama(string address,CancellationToken token){
        var e=new Endpoint{Protocol="Ollama",Url=address};
        if(!IsPrivateOrLocalHost(e.BaseAddress()))throw new ApplicationException("自动检测仅支持本机或局域网地址");
        return e.ListModels(token);
    }

    internal sealed class LocalDiscovery {
        public string Name,Protocol,Url;
        public string[] Models;
    }
    internal static async Task<LocalDiscovery[]> DiscoverLocalEngines(CancellationToken token){
        var targets=new[]{
            new{Name="Ollama",Protocol="Ollama",Url="http://127.0.0.1:11434/api"},
            new{Name="LM Studio",Protocol="OpenAI",Url="http://127.0.0.1:1234/v1"},
            new{Name="llama.cpp / Strata",Protocol="OpenAI",Url="http://127.0.0.1:8080/v1"},
            new{Name="vLLM / SGLang",Protocol="OpenAI",Url="http://127.0.0.1:8000/v1"}
        };
        var tasks=new Task<LocalDiscovery>[targets.Length];
        for(int i=0;i<targets.Length;i++){
            var t=targets[i];
            tasks[i]=Task.Run(async ()=>{
                try{
                    using(var cts=CancellationTokenSource.CreateLinkedTokenSource(token)){
                        cts.CancelAfter(1800);
                        var ep=new Endpoint{Protocol=t.Protocol,Url=t.Url};
                        var models=await ep.ListModels(cts.Token).ConfigureAwait(false);
                        if(models.Length>0)return new LocalDiscovery{Name=t.Name,Protocol=t.Protocol,Url=t.Url,Models=models};
                    }
                }catch{}
                return null;
            },token);
        }
        var results=await Task.WhenAll(tasks).ConfigureAwait(false);
        var found=new List<LocalDiscovery>();
        foreach(var r in results)if(r!=null)found.Add(r);
        return found.ToArray();
    }

    internal async Task<string[]> ListModels(CancellationToken token){
        var root=BaseAddress();
        string proto=EffectiveProtocol;
        bool gem=proto=="Gemini",ant=proto=="Anthropic",oll=proto=="Ollama";
        var ids=new List<string>();
        var seen=new HashSet<string>(StringComparer.Ordinal);
        string page="";
        var json=new JavaScriptSerializer{MaxJsonLength=16777216};
        var http=ClientFor(root);
        for(int i=0;i<20;i++){
            var b=new UriBuilder(root);
            if((root.Scheme=="https"&&root.Port==443)||(root.Scheme=="http"&&root.Port==80))b.Port=-1;
            b.Path=b.Path.TrimEnd('/')+(oll?"/tags":"/models");
            var extra=new List<KeyValuePair<string,string>>();
            if(gem){extra.Add(new KeyValuePair<string,string>("pageSize","500"));if(page!="")extra.Add(new KeyValuePair<string,string>("pageToken",page));}
            else if(ant){extra.Add(new KeyValuePair<string,string>("limit","100"));if(page!="")extra.Add(new KeyValuePair<string,string>("after_id",page));}
            b.Query=MergeQuery(root.Query,extra.ToArray());
            using(var req=new HttpRequestMessage(HttpMethod.Get,b.Uri)){
                Authenticate(req);
                using(var res=await http.SendAsync(req,token)){
                    int code=(int)res.StatusCode;
                    if(!res.IsSuccessStatusCode)throw new ApplicationException(code==401||code==403?"请核对 API Key 或自定义 Header":
                        code==404||code==405?"接口未提供模型列表，请手填模型 ID":"获取失败 · HTTP "+code);
                    var payload=json.DeserializeObject(await res.Content.ReadAsStringAsync());
                    var models=(Get(payload,"data")??Get(payload,"models")??payload) as object[];
                    if(models==null)throw new ApplicationException("无法读取列表，请手填");
                    foreach(var item in models){
                        if(gem){
                            var methods=Get(item,"supportedGenerationMethods") as object[];
                            if(methods!=null&&Array.IndexOf(methods,"generateContent")<0)continue;
                        }
                        string id=item as string;
                        if(id==null)foreach(var field in oll?new[]{"name","model"}:new[]{"id","slug","name","model"}){
                            id=Get(item,field) as string;if(!String.IsNullOrWhiteSpace(id))break;
                        }
                        if(String.IsNullOrWhiteSpace(id))continue;
                        if(gem&&id.StartsWith("models/"))id=id.Substring(7);
                        if(id.Length>0&&seen.Add(id))ids.Add(id);
                    }
                    string next=gem?Get(payload,"nextPageToken") as string:
                        ant&&Object.Equals(Get(payload,"has_more"),true)?Get(payload,"last_id") as string:null;
                    if(String.IsNullOrEmpty(next)||next==page)break;
                    page=next;
                }
            }
        }
        return ids.ToArray();
    }
}
