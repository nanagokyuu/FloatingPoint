using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Net.Http;
using System.Web.Script.Serialization;
using Map=System.Collections.Generic.Dictionary<string,object>;

sealed class Endpoint {
    public string Protocol,Url,Key,Model;
    public bool TestCode;
    public static Endpoint Active;
    #if FLOAT_TEST
    public static readonly string Root=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString());
#else
    public static readonly string Root=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"FloatingPoint.Public");
 #endif
    static readonly HttpClient client=new HttpClient(new HttpClientHandler{AllowAutoRedirect=false}){Timeout=TimeSpan.FromMinutes(6)};
    public Uri Address(){
        Uri u;
        if(String.IsNullOrWhiteSpace(Model)||!Uri.TryCreate(Url,UriKind.Absolute,out u)||u.UserInfo!=""||u.Query!=""||u.Fragment!=""||
           (u.Scheme!="https"&&!(u.Scheme=="http"&&u.IsLoopback)))throw new ApplicationException("请填写模型和 HTTPS 地址，本机可用 HTTP。");
        string path=u.AbsolutePath.TrimEnd('/');
        string suffix;
        switch(Protocol){
            case "OpenAI":suffix="/chat/completions";break;
            case "Anthropic":suffix="/messages";break;
            case "Gemini":
                if(!System.Text.RegularExpressions.Regex.IsMatch(Model,@"^[\w.-]+$"))throw new ApplicationException("请填写 Gemini 模型 ID。");
                suffix="/models/"+Model+":streamGenerateContent";break;
            case "Ollama":suffix="/chat";break;
            default:throw new ApplicationException("请选择协议");
        }
        if(path==""&&u.Host!="api.deepseek.com")path=Protocol=="Ollama"?"/api":Protocol=="Gemini"?"/v1beta":"/v1";
        if(!path.EndsWith(suffix,StringComparison.Ordinal))path+=suffix;
        return new Uri(u.GetLeftPart(UriPartial.Authority)+path+(Protocol=="Gemini"?"?alt=sse":""));
    }
    static object Get(object obj,params string[] keys){
        foreach(var k in keys){
            var d=obj as Map;
            var a=obj as object[];
            if(k=="0"&&a!=null&&a.Length>0)obj=a[0];
            else if(d==null||!d.TryGetValue(k,out obj))return null;
        }
        return obj;
    }
    [ScriptIgnore] public int Input {get;private set;}
    [ScriptIgnore] public int Output {get;private set;}
    public async Task<string> Send(string system,List<object> history,int k,string effort,Action<string> emit,CancellationToken token){
        var json=new JavaScriptSerializer{MaxJsonLength=80000000};
        bool gem=Protocol=="Gemini",ant=Protocol=="Anthropic",oll=Protocol=="Ollama";
        var messages=new List<object>();
        if(!gem&&!ant)messages.Add(new{role="system",content=system});
        foreach(var raw in history){
            if(oll){messages.Add(raw);continue;}
            var row=json.DeserializeObject(json.Serialize(raw));
            string role=(string)Get(row,"role"),text=(string)Get(row,"content");
            var parts=new List<object>();
            var imgs=Get(row,"images") as object[];
            if(imgs!=null)foreach(string data in imgs){
                string mime=data.StartsWith("/9j/")?"image/jpeg":"image/png";
                if(gem)parts.Add(new{inline_data=new{mime_type=mime,data}});
                else if(ant)parts.Add(new{type="image",source=new{type="base64",media_type=mime,data}});
                else parts.Add(new{type="image_url",image_url=new{url="data:"+mime+";base64,"+data}});
            }
            if(gem){
                if(!String.IsNullOrEmpty(text))parts.Add(new{text});
                messages.Add(new{role=role=="assistant"?"model":role,parts});
            }else if(parts.Count==0)messages.Add(new{role,content=text});
            else{
                if(!String.IsNullOrEmpty(text))parts.Add(new{type="text",text});
                messages.Add(new{role,content=parts});
            }
        }
        var body=new Map{{"model",Model},{"messages",messages},{"stream",true}};
        if(gem)body=new Map{{"system_instruction",new{parts=new[]{new{text=system}}}},{"contents",messages}};
        if(ant){body["system"]=system;body["max_tokens"]=4096;}
        if(oll){body["options"]=new{num_ctx=k*1024};if(effort!="auto")body["think"]=effort!="off";}
        if(!gem&&!ant&&!oll&&effort!="auto")body["reasoning_effort"]=effort;
        Input=Output=0;
        using(var req=new HttpRequestMessage(HttpMethod.Post,Address())){
            if(ant)req.Headers.Add("anthropic-version","2023-06-01");
            if(!String.IsNullOrEmpty(Key))req.Headers.Add(ant?"x-api-key":gem?"x-goog-api-key":"Authorization",(ant||gem?"":"Bearer ")+Key);
            req.Content=new StringContent(json.Serialize(body),Encoding.UTF8,"application/json");
            using(var res=await client.SendAsync(req,HttpCompletionOption.ResponseHeadersRead,token)){
                if(!res.IsSuccessStatusCode)throw new ApplicationException("HTTP "+(int)res.StatusCode+" · 请核对协议、地址、密钥和模型");
                var answer=new StringBuilder();
                using(var stream=await res.Content.ReadAsStreamAsync())
                using(token.Register(stream.Dispose))
                using(var reader=new StreamReader(stream)){
                    while(true){
                        token.ThrowIfCancellationRequested();
                        var line=await StreamReaderGuard.ReadFrame(reader,token);
                        if(line==null)break;
                        if(line.StartsWith("data:"))line=line.Substring(5).Trim();
                        if(line=="[DONE]")break;
                        if(!line.StartsWith("{"))continue;
                        var row=json.DeserializeObject(line);
                        if(Get(row,"error")!=null)throw new ApplicationException("模型返回错误，请检查配置。");
                        var usage=Get(row,"usage")??Get(row,"message","usage")??Get(row,"usageMetadata")??row;
                        Input=Convert.ToInt32(Get(usage,"prompt_tokens")??Get(usage,"input_tokens")??Get(usage,"promptTokenCount")??Get(usage,"prompt_eval_count")??Input);
                        Output=Convert.ToInt32(Get(usage,"completion_tokens")??Get(usage,"output_tokens")??Get(usage,"candidatesTokenCount")??Get(usage,"eval_count")??Output);
                        string piece="";
                        if(gem){
                            var blocks=Get(row,"candidates","0","content","parts") as object[];
                            if(blocks!=null)foreach(var part in blocks)if(!Object.Equals(Get(part,"thought"),true))piece+=Get(part,"text") as string;
                        }else if(ant)piece=Get(row,"delta","text") as string;
                        else if(oll)piece=Get(row,"message","content") as string;
                        else piece=(Get(row,"choices","0","delta","content")??Get(row,"choices","0","message","content")) as string;
                        if(!String.IsNullOrEmpty(piece)){answer.Append(piece);emit(piece);}
                        if(answer.Length>2000000)throw new ApplicationException("回复过长");
                        if(Object.Equals(Get(row,"done"),true)||Object.Equals(Get(row,"type"),"message_stop"))break;
                    }
                }
                token.ThrowIfCancellationRequested();
                if(answer.Length==0)throw new ApplicationException("没有收到正文，请核对模型与协议。");
                return answer.ToString();
            }
        }
    }
}
