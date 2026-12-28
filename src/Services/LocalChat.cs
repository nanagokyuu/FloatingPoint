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
    public const string Qwen="qwen",Flash="deepseek-flash";
    public static bool Builtin(string id){return id==Qwen||id==Flash;}
    public static bool IsCloud(string id){return id==Flash||(id!=Qwen&&Endpoint.Active.Protocol!="Ollama");}
    public static string ModelLabel(string id){return id==Qwen?"Qwen 9B":id==Flash?"Flash 4.1":Endpoint.Active.Model;}
    static readonly Dictionary<int,Endpoint> qwen=new Dictionary<int,Endpoint>();
    static async Task<Endpoint> Resolve(string id,int k,CancellationToken token){
        if(id==Flash){
            var key=Environment.GetEnvironmentVariable("DEEPSEEK_API_KEY");
            if(String.IsNullOrWhiteSpace(key))key=Environment.GetEnvironmentVariable("DEEPSEEK_API_KEY",EnvironmentVariableTarget.User);
            if(String.IsNullOrWhiteSpace(key))foreach(var e in Connection.Groups)
                if(e.Protocol=="DeepSeek"&&e.BaseAddress().GetLeftPart(UriPartial.Authority)=="https://api.deepseek.com"&&!String.IsNullOrWhiteSpace(e.Key)){key=e.Key;break;}
            if(String.IsNullOrWhiteSpace(key))throw new ApplicationException("请在模型管理添加官方 DeepSeek 连接，或设置 DEEPSEEK_API_KEY。");
            return new Endpoint{Protocol="DeepSeek",Url="https://api.deepseek.com/v1",Model=Flash,Key=key};
        }
        if(id!=Qwen)return Endpoint.Active;
        Endpoint selected;
        if(qwen.TryGetValue(k,out selected))return selected;
        var target=new Endpoint{Protocol="Ollama",Url="http://127.0.0.1:11434/api"};
        var ids=await target.ListModels(token);
        foreach(var tag in new[]{"qwen3.5:9b-"+k+"k","qwen3.5:9b","qwen3.5:9b-16k","qwen3.5:9b-8k","qwen3.5:9b-32k","qwen3.5:9b-4k"})
            if(Array.IndexOf(ids,tag)>=0){target.Model=tag;qwen[k]=target;return target;}
        throw new ApplicationException("未找到 Qwen 3.5 9B。请在 Ollama 下载模型，或从菜单选择已安装的模型。");
    }
    public static string Level(string id,string effort){return String.IsNullOrEmpty(effort)||effort=="auto"?"off":effort;}
    public List<object> History(int budget,out int omitted){return buffer.Select(budget,out omitted);}
    public void Record(string text,List<string> photos,string reply){buffer.Commit(text,photos,reply);}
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
            if(!Endpoint.Active.TestCode){append(chunk);return;}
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
            if(candidate!=null&&Endpoint.Active.TestCode){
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
        int available=(model==Flash?1000000:windowK*1024)-DialogueBuffer.Estimate(text,photos.Length)-DialogueBuffer.Estimate(instruction,0);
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
            var msg=prompt[i] as ChatMessage;
            budget-=msg==null?json.Serialize(prompt[i]).Length:json.Serialize(msg.content).Length+64;
            var withPhotos=msg as ChatImageMessage;
            if(withPhotos!=null)foreach(var image in withPhotos.images)budget-=image.Length+128;
            if(budget>=0)continue;
            if(i==prompt.Count-1)throw new ApplicationException("图片过大，请分开发送。");
            int remove=(i/2+1)*2;
            prompt.RemoveRange(0,remove);OmittedTurns+=remove/2;break;
        }
        var watch=System.Diagnostics.Stopwatch.StartNew();
        var endpoint=await Resolve(model,windowK,token);
        string result;
        using(var trace=endpoint.Protocol=="Ollama"&&effort=="on"&&!extraction?new RunLog.ThinkingTrace(log,"生成回答"):null)
        result=await endpoint.Send(instruction,prompt,windowK,effort,x=>{Count(null,x);append(x);},token,
            extraction?(Action<string>)null:t=>{Count(t,null);if(trace!=null)trace.Push(t);},extraction?CodeCheck.Schema():null);
        EvalSeconds=watch.Elapsed.TotalSeconds;
        InputCount=endpoint.Input;GeneratedCount=endpoint.Output;
        return result;
    }
}
