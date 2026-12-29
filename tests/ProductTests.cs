using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using NAudio.Wave;

partial class WinHelper { void RunProductTests(){ Shutdown(); } }

class ProductTests {
    static int passed;
    static void Check(bool ok,string label){
        if(!ok)throw new Exception("FAILED: "+label);
        passed++;
        Console.WriteLine("OK "+label);
    }

    sealed class MockHandler : HttpMessageHandler {
        readonly Func<HttpRequestMessage,string,HttpResponseMessage> respond;
        public int Calls;
        public MockHandler(Func<HttpRequestMessage,string,HttpResponseMessage> fn){respond=fn;}
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage req,CancellationToken ct){
            Calls++;
            string body=req.Content==null?"":await req.Content.ReadAsStringAsync();
            return respond(req,body);
        }
    }

    static HttpResponseMessage Sse(string payload,HttpStatusCode code=HttpStatusCode.OK){
        var res=new HttpResponseMessage(code);
        res.Content=new StringContent(payload+"\n",Encoding.UTF8,"text/event-stream");
        return res;
    }

    static void TestClrAndSecurity(){
        Bootstrap.EnableModernTls();
        Check(ServicePointManager.SecurityProtocol!=SecurityProtocolType.Ssl3,"TLS modern protocol enabled");
        Check(LocalChat.CodeVerifyEnabled==false,"CodeVerifyEnabled default OFF");

        // AppPaths sensitive directory protection
        string sensitive=Path.Combine(AppPaths.Root,"sec-test");
        AppPaths.EnsureSensitiveDirectory(sensitive);
        Check(Directory.Exists(sensitive),"AppPaths.EnsureSensitiveDirectory");

        // StartupTask ACL check rejects user-writable temp dir
        Check(!StartupTask.IsDirectoryProtected(Path.GetTempPath()),"StartupTask blocks user-writable dir");
        string prog=Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        if(Directory.Exists(prog))Check(StartupTask.IsDirectoryProtected(prog),"StartupTask accepts Program Files ACL");

        // KeyHook.Start()/Stop() must not deadlock and must complete well under the 3s timeout
        var hook=new KeyHook();
        try{
            for(int i=0;i<3;i++){
                var sw=System.Diagnostics.Stopwatch.StartNew();
                bool started=hook.Start();
                sw.Stop();
                Check(started&&sw.ElapsedMilliseconds<1000,"KeyHook.Start() succeeds without deadlock ("+sw.ElapsedMilliseconds+"ms, round "+(i+1)+")");
                Check(hook.Start(),"KeyHook.Start() re-entrant while active");
                hook.Stop();
                Thread.Sleep(30);
            }
        }finally{hook.Stop();}
    }

    static void TestUrlAndNetworkPolicy(){
        // Private / LAN host detection & cloud metadata exclusion
        Check(Endpoint.IsPrivateOrLocalHost(new Uri("http://127.0.0.1:8080/v1")),"loopback is local");
        Check(Endpoint.IsPrivateOrLocalHost(new Uri("http://192.168.1.50:8080/v1")),"RFC1918 192.168 is local");
        Check(Endpoint.IsPrivateOrLocalHost(new Uri("http://10.0.0.5:11434/api")),"RFC1918 10.x is local");
        Check(Endpoint.IsPrivateOrLocalHost(new Uri("http://172.16.8.1:8000/v1")),"RFC1918 172.16 is local");
        Check(Endpoint.IsPrivateOrLocalHost(new Uri("http://gpu-box.local:8080/v1")),".local is local");
        Check(!Endpoint.IsPrivateOrLocalHost(new Uri("http://169.254.169.254/latest/meta-data")),"cloud metadata 169.254 excluded");
        Check(!Endpoint.IsPrivateOrLocalHost(new Uri("https://ai-gateway.vercel.sh/v1")),"public host not local");

        // Azure OpenAI with ?api-version= query preserved cleanly
        var azure=new Endpoint{
            Protocol="OpenAI",
            Url="https://myres.openai.azure.com/openai/deployments/gpt4o/chat/completions?api-version=2024-10-21",
            Model="gpt4o",
            CustomHeaders="api-key: azure-secret-123"
        };
        var azUri=azure.Address();
        Check(azUri.AbsolutePath=="/openai/deployments/gpt4o/chat/completions"&&azUri.Query=="?api-version=2024-10-21","Azure URL path+query preserved");

        // Vercel AI Gateway with provider/model slash ID
        var vercel=new Endpoint{Protocol="OpenAI",Url="https://ai-gateway.vercel.sh/v1",Key="vck_123",Model="anthropic/claude-sonnet-4"};
        Check(vercel.Address().AbsoluteUri=="https://ai-gateway.vercel.sh/v1/chat/completions","Vercel AI Gateway address");
        Check(Connection.ModelName("custom/p1/anthropic/claude-sonnet-4")=="anthropic/claude-sonnet-4","slash model ID preserved");

        // llama.cpp / Strata LAN HTTP allowed without AllowHttp flag
        var strata=new Endpoint{Protocol="OpenAI",Url="http://192.168.1.99:8080/v1",Model="qwen-flash-next"};
        Check(strata.Address().AbsoluteUri=="http://192.168.1.99:8080/v1/chat/completions"&&strata.LocalService,"Strata LAN HTTP allowed");

        // Strata Anthropic endpoint on localhost:8080
        var strataAnt=new Endpoint{Protocol="Anthropic",Url="http://127.0.0.1:8080/v1",Model="qwen-flash-next"};
        Check(strataAnt.Address().AbsoluteUri=="http://127.0.0.1:8080/v1/messages","Strata Anthropic address");

        // Gemini query merge (no double ??)
        var gem=new Endpoint{Protocol="Gemini",Url="https://generativelanguage.googleapis.com/v1beta?foo=1",Model="gemini-2.5-pro"};
        var gemUri=gem.Address();
        Check(gemUri.Query.Contains("foo=1")&&gemUri.Query.Contains("alt=sse")&&gemUri.Query.IndexOf('?',1)<0,"Gemini query merge no double ?");

        // Custom header CR/CTL injection & restricted header validation
        bool rejectedCrlf=false;
        try{Endpoint.ParseCustomHeaders("X-Test: a\rEvil: b");}catch(ApplicationException){rejectedCrlf=true;}
        Check(rejectedCrlf,"Header bare CR injection rejected");
        bool rejectedCtl=false;
        try{Endpoint.ParseCustomHeaders("X-Test: a\0b");}catch(ApplicationException){rejectedCtl=true;}
        Check(rejectedCtl,"Header CTL char rejected");
        bool rejectedHost=false;
        try{Endpoint.ParseCustomHeaders("Host: evil.com");}catch(ApplicationException){rejectedHost=true;}
        Check(rejectedHost,"Restricted Host header rejected");
        var validHeaders=Endpoint.ParseCustomHeaders("api-key: abc\nX-Title: FloatingPoint");
        Check(validHeaders.Count==2&&validHeaders[0].Key=="api-key","Custom headers parsed");
    }

    static async Task TestAllFiveProtocolsAndThinking(){
        // 1. OpenAI Chat + reasoning_content + usage + custom header override
        var h1=new MockHandler((req,body)=>{
            Check(req.Headers.Contains("X-Custom")&&!req.Headers.Contains("Authorization"),"Custom api-key overrides Bearer");
            Check(body.Contains("\"stream_options\"")&&body.Contains("image_url"),"OpenAI payload");
            return Sse("data: {\"choices\":[{\"delta\":{\"reasoning_content\":\"plan\"}}]}\n\ndata: {\"choices\":[{\"delta\":{\"content\":\"OK\"}}]}\n\ndata: {\"usage\":{\"prompt_tokens\":10,\"completion_tokens\":4}}\n\ndata: [DONE]");
        });
        var e1=new Endpoint{Protocol="OpenAI",Url="https://api.example.com/v1",Key="ignored",Model="demo",CustomHeaders="api-key: custom-k\nX-Custom: 1",TestClient=new HttpClient(h1)};
        var t1=new StringBuilder();
        string r1=await e1.Send("sys",new List<object>{DialogueBuffer.User("hi",new List<string>{"AAAA"})},16,"off",delegate{},CancellationToken.None,x=>t1.Append(x));
        Check(r1=="OK"&&t1.ToString()=="plan"&&e1.Input==10&&e1.Output==4,"OpenAI Chat + thinking + usage");

        // 2. OpenAI Responses API
        var h2=new MockHandler((req,body)=>{
            Check(req.RequestUri.AbsolutePath.EndsWith("/responses")&&body.Contains("\"input_image\""),"Responses payload");
            return Sse("data: {\"type\":\"response.reasoning_summary_text.delta\",\"delta\":\"think\"}\n\ndata: {\"type\":\"response.output_text.delta\",\"delta\":\"YES\"}\n\ndata: {\"type\":\"response.completed\",\"response\":{\"usage\":{\"input_tokens\":8,\"output_tokens\":3}}}");
        });
        var e2=new Endpoint{Protocol="OpenAI Responses",Url="https://api.openai.com/v1",Key="k",Model="gpt-5",TestClient=new HttpClient(h2)};
        var t2=new StringBuilder();
        string r2=await e2.Send("sys",new List<object>{DialogueBuffer.User("hi",new List<string>{"AAAA"})},16,"medium",delegate{},CancellationToken.None,x=>t2.Append(x));
        Check(r2=="YES"&&t2.ToString()=="think"&&e2.Input==8&&e2.Output==3,"OpenAI Responses + thinking + usage");

        // 3. Anthropic Extended Thinking: max_tokens > budget_tokens strictly enforced
        var h3=new MockHandler((req,body)=>{
            var map=new JavaScriptSerializer().DeserializeObject(body) as Dictionary<string,object>;
            int maxTok=Convert.ToInt32(map["max_tokens"]);
            var th=map["thinking"] as Dictionary<string,object>;
            int budget=Convert.ToInt32(th["budget_tokens"]);
            Check(maxTok>budget&&budget>=1024&&!map.ContainsKey("temperature"),"Anthropic max_tokens > budget_tokens");
            return Sse("data: {\"delta\":{\"type\":\"thinking_delta\",\"thinking\":\"ponder\"}}\n\ndata: {\"delta\":{\"type\":\"text_delta\",\"text\":\"CLAUDE\"}}\n\ndata: {\"type\":\"message_stop\"}");
        });
        var e3=new Endpoint{Protocol="Anthropic",Url="https://api.anthropic.com/v1",Key="k",Model="claude-3-7-sonnet-20250219",TestClient=new HttpClient(h3)};
        var t3=new StringBuilder();
        string r3=await e3.Send("sys",new List<object>{DialogueBuffer.User("hi",null)},16,"high",delegate{},CancellationToken.None,x=>t3.Append(x));
        Check(r3=="CLAUDE"&&t3.ToString()=="ponder","Anthropic Extended Thinking");

        // 4. Gemini thinkingConfig + includeThoughts:true + responseMimeType merged
        var h4=new MockHandler((req,body)=>{
            Check(body.Contains("\"includeThoughts\":true")&&body.Contains("\"thinkingBudget\"")&&body.Contains("\"responseMimeType\""),"Gemini generationConfig merged");
            return Sse("data: {\"candidates\":[{\"content\":{\"parts\":[{\"text\":\"gem-think\",\"thought\":true},{\"text\":\"{\\\"samples\\\":[]}\"}]}}]}");
        });
        var e4=new Endpoint{Protocol="Gemini",Url="https://generativelanguage.googleapis.com/v1beta",Key="k",Model="gemini-2.5-pro",TestClient=new HttpClient(h4)};
        var t4=new StringBuilder();
        string r4=await e4.Send("sys",new List<object>{DialogueBuffer.User("hi",null)},16,"low",delegate{},CancellationToken.None,x=>t4.Append(x),CodeCheck.Schema());
        Check(r4=="{\"samples\":[]}"&&t4.ToString()=="gem-think","Gemini thinkingConfig + schema merge");

        // 5. Ollama native + lowercase ChatMessage serialization
        var h5=new MockHandler((req,body)=>{
            Check(body.Contains("\"role\":\"user\"")&&body.Contains("\"content\":\"hi\"")&&body.Contains("\"keep_alive\""),"Ollama lowercase schema + keep_alive");
            return Sse("{\"message\":{\"thinking\":\"oll\",\"content\":\"LOCAL\"},\"done\":true,\"prompt_eval_count\":7,\"eval_count\":2}");
        });
        var e5=new Endpoint{Protocol="Ollama",Url="http://127.0.0.1:11434/api",Model="qwen3:8b",TestClient=new HttpClient(h5)};
        var t5=new StringBuilder();
        string r5=await e5.Send("sys",new List<object>{DialogueBuffer.User("hi",null)},16,"on",delegate{},CancellationToken.None,x=>t5.Append(x));
        Check(r5=="LOCAL"&&t5.ToString()=="oll"&&e5.Input==7&&e5.Output==2,"Ollama native + thinking");

        // 6. DeepSeek does NOT send conflicting reasoning_effort alongside thinking
        var hDs=new MockHandler((req,body)=>{
            Check(body.Contains("\"thinking\"")&&!body.Contains("\"reasoning_effort\""),"DeepSeek no reasoning_effort conflict");
            return Sse("data: {\"choices\":[{\"delta\":{\"content\":\"DS\"}}]}\n\ndata: [DONE]");
        });
        var eDs=new Endpoint{Protocol="OpenAI",Url="https://api.deepseek.com/v1",Key="k",Model="deepseek-chat",TestClient=new HttpClient(hDs)};
        Check(await eDs.Send("sys",new List<object>{DialogueBuffer.User("hi",null)},16,"high",delegate{},CancellationToken.None)=="DS","DeepSeek thinking payload");

        // 7. Inline <think>...</think> splitter (llama.cpp / Strata without server-side reasoning parser)
        var hThink=new MockHandler((req,body)=>Sse(
            "data: {\"choices\":[{\"delta\":{\"content\":\"<thi\"}}]}\n\n"+
            "data: {\"choices\":[{\"delta\":{\"content\":\"nk>step 1\"}}]}\n\n"+
            "data: {\"choices\":[{\"delta\":{\"content\":\"</thi\"}}]}\n\n"+
            "data: {\"choices\":[{\"delta\":{\"content\":\"nk>\\nFinal Answer\"}}]}\n\ndata: [DONE]"));
        var eThink=new Endpoint{Protocol="OpenAI",Url="http://127.0.0.1:8080/v1",Model="qwen3-gguf",TestClient=new HttpClient(hThink)};
        var tInline=new StringBuilder();
        string rInline=await eThink.Send("sys",new List<object>{DialogueBuffer.User("hi",null)},16,"on",delegate{},CancellationToken.None,x=>tInline.Append(x));
        Check(rInline=="Final Answer"&&tInline.ToString()=="step 1","Inline <think> tag stream splitter");
    }

    static async Task TestRetryAndRedirectSafety(){
        // 1. Non-param 400 (context_length) must NOT retry or poison cache!
        var hNoRetry=new MockHandler((req,body)=>new HttpResponseMessage(HttpStatusCode.BadRequest){
            Content=new StringContent("{\"error\":{\"message\":\"context_length_exceeded\"}}",Encoding.UTF8,"application/json")
        });
        var eNoRetry=new Endpoint{ProviderId="p-nopoison",Protocol="OpenAI",Url="https://api.example.com/v1",Key="k",Model="m1",TestClient=new HttpClient(hNoRetry)};
        bool threw=false;
        try{await eNoRetry.Send("sys",new List<object>{DialogueBuffer.User("hi",null)},16,"off",delegate{},CancellationToken.None);}
        catch(ApplicationException ex){threw=ex.Message.Contains("上下文");}
        Check(threw&&hNoRetry.Calls==1,"Non-param 400 fails immediately without retry");

        // 2. Explicit stream_options 400 retries once and caches only after 2xx
        var hRetry=new MockHandler((req,body)=>{
            if(body.Contains("stream_options"))
                return new HttpResponseMessage(HttpStatusCode.BadRequest){Content=new StringContent("{\"error\":{\"message\":\"unknown parameter stream_options\"}}",Encoding.UTF8,"application/json")};
            return Sse("data: {\"choices\":[{\"delta\":{\"content\":\"OK\"}}]}\n\ndata: [DONE]");
        });
        var eRetry=new Endpoint{ProviderId="p-retry",Protocol="OpenAI",Url="https://api.example.com/v1",Key="k",Model="m2",TestClient=new HttpClient(hRetry)};
        Check(await eRetry.Send("sys",new List<object>{DialogueBuffer.User("hi",null)},16,"off",delegate{},CancellationToken.None)=="OK"&&hRetry.Calls==2,"stream_options 400 retry");
        // Second call uses cached unsupported flag -> only 1 call!
        Check(await eRetry.Send("sys",new List<object>{DialogueBuffer.User("hi",null)},16,"off",delegate{},CancellationToken.None)=="OK"&&hRetry.Calls==3,"stream_options cached after 2xx");

        // 3. Cross-origin 307 redirect MUST be rejected (prevents key leakage)
        var hRedir=new MockHandler((req,body)=>{
            var r=new HttpResponseMessage((HttpStatusCode)307);
            r.Headers.Location=new Uri("https://evil.other.com/v1/chat/completions");
            return r;
        });
        var eRedir=new Endpoint{Protocol="OpenAI",Url="https://api.example.com/v1",Key="secret",Model="m",TestClient=new HttpClient(hRedir)};
        bool blocked=false;
        try{await eRedir.Send("sys",new List<object>{DialogueBuffer.User("hi",null)},16,"off",delegate{},CancellationToken.None);}
        catch(ApplicationException ex){blocked=ex.Message.Contains("跨源重定向");}
        Check(blocked,"Cross-origin 307 redirect blocked");

        // 4. Universal thinking=off enforcement across local & cloud engines + mode-isolated downgrade
        // 4a. Local LM Studio / llama.cpp / Strata sends both chat_template_kwargs.enable_thinking=false & reasoning_effort=none
        var hLocalOff=new MockHandler((req,body)=>{
            Check(body.Contains("\"enable_thinking\":false")&&body.Contains("\"reasoning_effort\":\"none\""),"Local OpenAI off overrides both knobs");
            return Sse("data: {\"choices\":[{\"delta\":{\"content\":\"FAST\"}}]}\n\ndata: [DONE]");
        });
        var eLocalOff=new Endpoint{ProviderId="p-lms-off",Protocol="OpenAI",Url="http://127.0.0.1:1234/v1",Model="qwen3-30b",TestClient=new HttpClient(hLocalOff)};
        Check(await eLocalOff.Send("sys",new List<object>{DialogueBuffer.User("hi",null)},16,"off",delegate{},CancellationToken.None)=="FAST","LM Studio / llama.cpp explicit thinking off");

        // 4b. Strict local engine rejecting chat_template_kwargs retries keeping reasoning_effort=none and caches only chat_template_kwargs:off
        var hStrictLocal=new MockHandler((req,body)=>{
            if(body.Contains("chat_template_kwargs"))
                return new HttpResponseMessage(HttpStatusCode.BadRequest){Content=new StringContent("{\"error\":{\"message\":\"unknown field chat_template_kwargs\"}}",Encoding.UTF8,"application/json")};
            Check(body.Contains("\"reasoning_effort\":\"none\""),"Strict local keeps reasoning_effort=none after stripping chat_template_kwargs");
            return Sse("data: {\"choices\":[{\"delta\":{\"content\":\"OK\"}}]}\n\ndata: [DONE]");
        });
        var eStrictLocal=new Endpoint{ProviderId="p-strict-local",Protocol="OpenAI",Url="http://127.0.0.1:1234/v1",Model="gpt-oss",TestClient=new HttpClient(hStrictLocal)};
        Check(await eStrictLocal.Send("sys",new List<object>{DialogueBuffer.User("hi",null)},16,"off",delegate{},CancellationToken.None)=="OK"&&hStrictLocal.Calls==2,"Strict local strips chat_template_kwargs once");
        Check(await eStrictLocal.Send("sys",new List<object>{DialogueBuffer.User("hi",null)},16,"off",delegate{},CancellationToken.None)=="OK"&&hStrictLocal.Calls==3,"Strict local caches chat_template_kwargs:off");

        // 4c. LM Studio / OpenAI Responses explicit reasoning.effort=none
        var hRespOff=new MockHandler((req,body)=>{
            Check(body.Contains("\"reasoning\":{\"effort\":\"none\"}"),"Responses API explicit reasoning.effort=none");
            return Sse("data: {\"type\":\"response.output_text.delta\",\"delta\":\"R\"}");
        });
        var eRespOff=new Endpoint{ProviderId="p-resp-off",Protocol="LM Studio (Responses)",Url="http://127.0.0.1:1234/v1",Model="qwen3",TestClient=new HttpClient(hRespOff)};
        Check(await eRespOff.Send("sys",new List<object>{DialogueBuffer.User("hi",null)},16,"off",delegate{},CancellationToken.None)=="R","LM Studio Responses thinking off");

        // 4d. DashScope / SiliconFlow explicit enable_thinking=false/true
        MockHandler hDash=null;
        hDash=new MockHandler((req,body)=>{
            bool expectOff=hDash.Calls==1;
            Check(body.Contains(expectOff?"\"enable_thinking\":false":"\"enable_thinking\":true"),"DashScope enable_thinking toggle");
            return Sse("data: {\"choices\":[{\"delta\":{\"content\":\"Q\"}}]}\n\ndata: [DONE]");
        });
        var eDash=new Endpoint{ProviderId="p-dash",Protocol="OpenAI",Url="https://dashscope.aliyuncs.com/compatible-mode/v1",Key="k",Model="qwen3-max",TestClient=new HttpClient(hDash)};
        Check(await eDash.Send("sys",new List<object>{DialogueBuffer.User("hi",null)},16,"off",delegate{},CancellationToken.None)=="Q","DashScope thinking off");
        Check(await eDash.Send("sys",new List<object>{DialogueBuffer.User("hi",null)},16,"high",delegate{},CancellationToken.None)=="Q","DashScope thinking on");

        // 4e. Vercel AI Gateway / OpenRouter explicit reasoning={enabled:false,effort:none}
        var hVercelOff=new MockHandler((req,body)=>{
            Check(body.Contains("\"enabled\":false")&&body.Contains("\"effort\":\"none\""),"Vercel AI Gateway explicit reasoning off");
            return Sse("data: {\"choices\":[{\"delta\":{\"content\":\"V\"}}]}\n\ndata: [DONE]");
        });
        var eVercelOff=new Endpoint{ProviderId="p-vercel-off",Protocol="OpenAI",Url="https://ai-gateway.vercel.sh/v1",Key="k",Model="anthropic/claude-sonnet-4",TestClient=new HttpClient(hVercelOff)};
        Check(await eVercelOff.Send("sys",new List<object>{DialogueBuffer.User("hi",null)},16,"off",delegate{},CancellationToken.None)=="V","Vercel AI Gateway thinking off");

        // 4f. Anthropic / Strata Anthropic explicit thinking.type=disabled
        var hAntOff=new MockHandler((req,body)=>{
            Check(body.Contains("\"thinking\":{\"type\":\"disabled\"}"),"Anthropic explicit thinking disabled");
            return Sse("data: {\"delta\":{\"type\":\"text_delta\",\"text\":\"A\"}}\n\ndata: {\"type\":\"message_stop\"}");
        });
        var eAntOff=new Endpoint{ProviderId="p-ant-off",Protocol="Anthropic",Url="http://127.0.0.1:8080/v1",Model="qwen3",TestClient=new HttpClient(hAntOff)};
        Check(await eAntOff.Send("sys",new List<object>{DialogueBuffer.User("hi",null)},16,"off",delegate{},CancellationToken.None)=="A","Anthropic / Strata Anthropic thinking off");

        // 4g. Gemini thinkingBudget=0 on off; if Gemini Pro rejects budget=0, cache ONLY thinkingConfig:off so high STILL works!
        var hGemIso=new MockHandler((req,body)=>{
            if(body.Contains("\"thinkingBudget\":0"))
                return new HttpResponseMessage(HttpStatusCode.BadRequest){Content=new StringContent("{\"error\":{\"message\":\"Thinking budget cannot be 0 for this model\"}}",Encoding.UTF8,"application/json")};
            return Sse("data: {\"candidates\":[{\"content\":{\"parts\":[{\"text\":\"G\"}]}}]}");
        });
        var eGemIso=new Endpoint{ProviderId="p-gem-iso",Protocol="Gemini",Url="https://generativelanguage.googleapis.com/v1beta",Key="k",Model="gemini-2.5-pro",TestClient=new HttpClient(hGemIso)};
        Check(await eGemIso.Send("sys",new List<object>{DialogueBuffer.User("hi",null)},16,"off",delegate{},CancellationToken.None)=="G"&&hGemIso.Calls==2,"Gemini Pro rejects budget=0 and retries cleanly");
        // Verify mode-isolation: high MUST still send thinkingConfig with includeThoughts!
        bool highHadThinking=false;
        var hGemHigh=new MockHandler((req,body)=>{
            highHadThinking=body.Contains("\"thinkingBudget\":12288")&&body.Contains("\"includeThoughts\":true");
            return Sse("data: {\"candidates\":[{\"content\":{\"parts\":[{\"text\":\"GH\"}]}}]}");
        });
        eGemIso.TestClient=new HttpClient(hGemHigh);
        Check(await eGemIso.Send("sys",new List<object>{DialogueBuffer.User("hi",null)},16,"high",delegate{},CancellationToken.None)=="GH"&&highHadThinking,"Gemini thinkingConfig:off cache does NOT poison high mode");
    }

    static void TestNativeDocxAudioAndStore(){
        // 1. Native .docx parser (zero Python, skips instrText/delText, supports FileShare.ReadWrite)
        string docx=Path.Combine(AppPaths.Root,"sample.docx");
        Directory.CreateDirectory(AppPaths.Root);
        using(var fs=File.Create(docx))
        using(var zip=new ZipArchive(fs,ZipArchiveMode.Create)){
            var entry=zip.CreateEntry("word/document.xml");
            using(var sw=new StreamWriter(entry.Open(),new UTF8Encoding(false))){
                sw.Write("<?xml version=\"1.0\" encoding=\"UTF-8\"?>"+
                    "<w:document xmlns:w=\"http://schemas.openxmlformats.org/wordprocessingml/2006/main\"><w:body>"+
                    "<w:p><w:r><w:t>项目说明</w:t><w:tab/><w:t>第二列</w:t></w:r><w:r><w:instrText>HYPERLINK</w:instrText><w:delText>已删文字</w:delText></w:r></w:p>"+
                    "<w:p><w:r><w:t>表格正文</w:t></w:r></w:p>"+
                    "</w:body></w:document>");
            }
        }
        // Hold write-shared lock simulating Microsoft Word keeping file open!
        using(var wordLock=new FileStream(docx,FileMode.Open,FileAccess.ReadWrite,FileShare.ReadWrite)){
            var doc=LocalDocument.Read(docx);
            Check(doc.text.Contains("项目说明")&&doc.text.Contains("表格正文")&&!doc.text.Contains("HYPERLINK")&&!doc.text.Contains("已删文字"),"Native .docx parser (Word lock + skips instrText/delText)");
        }

        // 2. WASAPI WaveFormatExtensible 48kHz stereo float -> 16kHz mono 16-bit PCM resampler
        var fmt=WaveFormat.CreateIeeeFloatWaveFormat(48000,2);
        var src=new byte[4800*2*4]; // 0.1s of 48kHz stereo float
        for(int i=0;i<4800;i++){
            float v=(float)Math.Sin(2*Math.PI*440*i/48000.0)*0.5f;
            byte[] b=BitConverter.GetBytes(v);
            Buffer.BlockCopy(b,0,src,i*8,4);
            Buffer.BlockCopy(b,0,src,i*8+4,4);
        }
        double cur=0;
        var outPcm=VoiceCapture.ResampleTo16kMono(src,src.Length,fmt,ref cur);
        Check(outPcm.Length==1600*2,"WASAPI 48kHz stereo float -> 16kHz mono PCM resampler");

        // 3. SpeechApi WAV chunking (>maxChunkBytes splits into valid RIFF WAV parts)
        var bigWav=new byte[44+10000];
        Encoding.ASCII.GetBytes("RIFF").CopyTo(bigWav,0);
        BitConverter.GetBytes(36+10000).CopyTo(bigWav,4);
        Encoding.ASCII.GetBytes("WAVE").CopyTo(bigWav,8);
        Encoding.ASCII.GetBytes("fmt ").CopyTo(bigWav,12);
        BitConverter.GetBytes(16).CopyTo(bigWav,16);
        BitConverter.GetBytes((short)1).CopyTo(bigWav,20);
        BitConverter.GetBytes((short)1).CopyTo(bigWav,22);
        BitConverter.GetBytes(16000).CopyTo(bigWav,24);
        BitConverter.GetBytes(32000).CopyTo(bigWav,28);
        BitConverter.GetBytes((short)2).CopyTo(bigWav,32);
        BitConverter.GetBytes((short)16).CopyTo(bigWav,34);
        Encoding.ASCII.GetBytes("data").CopyTo(bigWav,36);
        BitConverter.GetBytes(10000).CopyTo(bigWav,40);
        var chunks=SpeechApi.SplitWavForUpload(bigWav,4044);
        Check(chunks.Count==3&&Encoding.ASCII.GetString(chunks[0],0,4)=="RIFF"&&Encoding.ASCII.GetString(chunks[2],8,4)=="WAVE","SpeechApi WAV chunking");

        // 4. CodeCheck fenced JSON & anti-fabrication
        string prob="输入\n1 2\n输出\n3\n";
        var plan=CodeCheck.Samples(prob,"python","```json\n{\"samples\":[{\"input\":[\"1 2\"],\"output\":[\"3\"]}]}\n```");
        Check(plan!=null&&plan.tests.Length==1&&plan.tests[0][0]=="1 2"&&plan.tests[0][1]=="3","CodeCheck fenced JSON");
        Check(CodeCheck.Samples(prob,"python","{\"samples\":[{\"input\":[\"9 9\"],\"output\":[\"18\"]}]}")==null,"CodeCheck rejects fabricated samples");

        // 5. ConversationStore index + delete + Picture.FromEncoded
        var store=new ConversationStore(AppPaths.ConversationsDir);
        var conv=new WinHelper.Conversation{id=Guid.NewGuid().ToString(),title="本地模型测试",model="custom/p1/qwen3",windowK=16,time=DateTime.UtcNow};
        conv.rows.Add(new WinHelper.Imported{mine=true,text="你好 Strata"});
        store.Save(conv);
        int failed;
        var list=store.ListSummaries(out failed);
        Check(failed==0&&list.Count==1&&list[0].search.Contains("Strata"),"ConversationStore index.bin");
        Check(store.Delete(conv.id)&&store.ListSummaries(out failed).Count==0,"ConversationStore delete");

        const string png1x1="iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNk+A8AAQUBAScY42YAAAAASUVORK5CYII=";
        var pic=Picture.FromEncoded(png1x1);
        Check(pic.Data==png1x1&&pic.Preview.PixelWidth==1,"Picture.FromEncoded lossless");

        // 6. NativeJob sandboxed execution
        string cmdExe=Path.Combine(Environment.SystemDirectory,"cmd.exe");
        string tmpDir=Path.Combine(Path.GetTempPath(),"FloatJobTest-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tmpDir);
        try{
            NativeJob.AllowLowWrites(tmpDir);
            using(var job=new NativeJob()){
                var r=job.Execute(cmdExe,"/c echo 579",tmpDir,"",5000,CancellationToken.None);
                Check(r.exit==0&&r.stdout.Contains("579"),"NativeJob Low-Integrity execution");
            }
        }finally{try{Directory.Delete(tmpDir,true);}catch{}}

        // 7. GenerationMeter thinking -> answering transition
        var meter=new GenerationMeter(false);
        meter.Observe("plan",true);
        string detail;
        Check(meter.Status(null,0,0,out detail).Contains("思考中"),"GenerationMeter thinking state");
        meter.Observe("answer",false);
        Check(meter.Status(null,0,0,out detail).Contains("回答中"),"GenerationMeter answer state");

        // 8. Legacy connection.bin + multi-provider ModelCatalog + Local/Cloud memory + CloudRelay + CapabilityLabel
        var mixed=new Endpoint{Protocol="Ollama",Url="http://127.0.0.1:11434/api",Model="qwen3:8b"};
        Check(mixed.LocalModel("qwen3:8b")&&!mixed.LocalModel("qwen3:cloud"),"Ollama mixed local/:cloud routing");

        var ep1=new Endpoint{Protocol="Ollama",Url="http://127.0.0.1:11434/api",Model="qwen3:8b",Models=new List<string>{"qwen3:8b","deepseek-r1:14b"}};
        var ep2=new Endpoint{Protocol="OpenAI",Url="https://ai-gateway.vercel.sh/v1",Key="vck_test",Model="anthropic/claude-sonnet-4",Models=new List<string>{"anthropic/claude-sonnet-4","openai/gpt-5"},CustomHeaders="X-Env: dev",ProxyMode="direct"};
        var epRelay=new Endpoint{Protocol="OpenAI",Url="http://127.0.0.1:1234/v1",Model="proxy-claude",CloudRelay=true};
        Connection.StoreProfile(ep1,null);
        Connection.StoreProfile(ep2,null);
        Connection.StoreProfile(epRelay,null);
        Check(Connection.Groups.Count==3&&Connection.LoadDefault().Contains("qwen3:8b"),"ModelCatalog save & reload");
        var relayBody=new Dictionary<string,object>();
        epRelay.ApplyLifetime(relayBody);
        Check(!epRelay.LocalService&&relayBody.Count==0,"CloudRelay disables LocalService and ttl/keep_alive");

        // Independent Local/Cloud quick-switch memory & startup default isolation
        Connection.Remember(Connection.Groups[0],"deepseek-r1:14b");
        Connection.Remember(Connection.Groups[1],"openai/gpt-5");
        Connection.SetDefault(Connection.Groups[1],"anthropic/claude-sonnet-4");
        Check(Connection.LoadDefault().EndsWith("anthropic/claude-sonnet-4"),"ModelCatalog SetDefault with slash model");
        string rememberedLocal,rememberedCloud;
        var locGroup=Connection.Recent(false,out rememberedLocal);
        var cldGroup=Connection.Recent(true,out rememberedCloud);
        Check(locGroup!=null&&rememberedLocal=="deepseek-r1:14b","RecentLocal survives reload independently");
        Check(cldGroup!=null&&rememberedCloud=="openai/gpt-5","RecentCloud survives reload independently");
        // Removing remembered cloud provider falls back to remaining cloud relay, and removing all cloud never falls back to local
        Connection.Remove(Connection.Groups[0]); // Groups[0] is now Vercel after SetDefault
        var nextCloud=Connection.Recent(true,out rememberedCloud);
        Check(nextCloud!=null&&nextCloud.CloudRelay&&rememberedCloud=="proxy-claude","Deleted cloud purges RecentCloud and selects remaining cloud");
        Connection.Remove(nextCloud);
        Check(Connection.Recent(true,out rememberedCloud)==null,"No cloud fallback to local");
        // CapabilityLabel for Ollama and LM Studio
        var js=new JavaScriptSerializer();
        string ollCaps=Endpoint.CapabilityLabel("Ollama","qwen3:8b",js.DeserializeObject("{\"capabilities\":[\"completion\",\"vision\",\"thinking\"]}"));
        Check(ollCaps=="文本 · 识图 · 思考","Ollama CapabilityLabel parsing");
        string lmsCaps=Endpoint.CapabilityLabel("LM Studio","qwen3",js.DeserializeObject("{\"models\":[{\"key\":\"qwen3\",\"type\":\"llm\",\"capabilities\":{\"vision\":true,\"reasoning\":true}}]}"));
        Check(lmsCaps=="文本 · 识图 · 思考","LM Studio CapabilityLabel parsing");
    }

    static async Task TestUpstreamRegressions(){
        // 1. Bootstrap InitialTint fallback & saved color
        string bootDir=Path.Combine(AppPaths.Root,"boot-test-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(bootDir);
        try{
            Check(Bootstrap.InitialTint(bootDir)==unchecked((int)0xff4285F4),"Bootstrap InitialTint fallback color");
            File.WriteAllText(Path.Combine(bootDir,"colors.txt"),"#5B866E\n#01FFFFFF");
            Check(Bootstrap.InitialTint(bootDir)==unchecked((int)0xff5b866e),"Bootstrap InitialTint saved color");
        }finally{try{Directory.Delete(bootDir,true);}catch{}}

        // 2. RunLog encryption at rest, redaction, ThinkingTrace chunk-boundary redaction, and 9-day expiry
        RunLog.Initialize(AppPaths.Root);
        RunLog.Clear();
        var log=new RunLog();
        log.Add("异常测试","Authorization: Bearer fake-secret-123");
        var entry=RunLog.Recent().Find(x=>x.key==log.id);
        Check(entry!=null&&!RunLog.Read(entry)[0].Contains("fake-secret"),"RunLog redacts Bearer token");
        string logPath=Path.Combine(AppPaths.Root,"RunLogs",log.id+".flog");
        Check(File.Exists(logPath)&&!File.ReadAllText(logPath).Contains("异常测试"),"RunLog encrypted at rest");
        var traceLog=new RunLog();
        using(var trace=new RunLog.ThinkingTrace(traceLog,"测试")){
            trace.Push(new string('a',3200)+"\nAuthorization: Bear");
            trace.Push("er secret-test-123\nend-of-stream");
        }
        var traceLines=String.Join("",RunLog.Read(RunLog.Recent().Find(x=>x.key==traceLog.id)));
        Check(traceLines.Contains(new string('a',3200))&&traceLines.Contains("end-of-stream")&&!traceLines.Contains("secret-test-123"),"RunLog ThinkingTrace long trace + split-chunk redaction");
        File.SetLastWriteTimeUtc(logPath,DateTime.UtcNow.AddDays(-9));
        Check(RunLog.Recent().Find(x=>x.key==log.id)==null,"RunLog 9-day expiry");

        // 3. CodeCheck full boundary, repair, trace & missing-tool regression suite
        string candidate="```python\nprint(int(input())*2)\n```";
        string plan="输入样例\n2\n\n输出样例\n4";
        string sample="{\"samples\":[{\"input\":[\"2\"],\"output\":[\"4\"]}]}";
        var ok=CodeCheck.Samples("随便说点什么\r\n2\r\n结果\r\n4\r\n说明","python",sample);
        Check(ok!=null&&ok.tests.Length==1&&ok.tests[0][0]=="2","CodeCheck verbatim data only");
        Check(CodeCheck.Samples("2 \n4","c",sample)==null,"CodeCheck spaces preserved");
        Check(CodeCheck.Samples("2\n40","c",sample)==null,"CodeCheck rejects partial line");
        Check(CodeCheck.Samples("2\n5","java",sample)==null,"CodeCheck rejects invented result");
        Check(CodeCheck.Samples("4\n2","java",sample)==null,"CodeCheck rejects reversed order");
        Check(CodeCheck.Samples("2\n4","c","invalid")==null,"CodeCheck bad json");
        var multi=CodeCheck.Samples("a\r\n b\r\nc\r\n2\r\n4","c","{\"samples\":[{\"input\":[\"a\",\" b\"],\"output\":[\"c\"]},{\"input\":[\"2\"],\"output\":[\"4\"]}]}");
        Check(multi!=null&&multi.tests.Length==2&&multi.tests[0][0]=="a\r\n b","CodeCheck exact CRLF multiple samples");
        var noInput=CodeCheck.Samples("无需输入\n输出示例\n中文","java","{\"samples\":[{\"input\":[],\"output\":[\"中文\"]}]}");
        Check(noInput!=null&&noInput.tests[0][0]==""&&noInput.tests[0][1]=="中文","CodeCheck empty stdin");
        Check(CodeCheck.Candidate("你好")==null&&CodeCheck.Candidate(candidate)==candidate,"CodeCheck routes code only");

        var tool=new CodeCheck{Extract=audit=>Task.FromResult(sample)};
        int runCount=0;
        tool.Run=(p,code,ct)=>{
            if(p.tests.Length==0)return Task.FromResult(new CodeCheck.Report{results=new string[0]});
            return Task.FromResult(new CodeCheck.Report{results=new[]{++runCount==1?"6":"4\n"}});
        };
        string repaired=await tool.Verify(plan,candidate.Replace("*2","*3"),err=>Task.FromResult(candidate),CancellationToken.None);
        Check(repaired==candidate&&runCount==2&&tool.Status.Contains("通过 1"),"CodeCheck automatic repair");
        var repairEntry=RunLog.Recent().Find(x=>x.key==tool.Log.id);
        Check(repairEntry!=null&&repairEntry.state=="通过","CodeCheck RunLog summary follows latest retry");
        string repairTrace=String.Join("|",RunLog.Read(repairEntry));
        Check(repairTrace.Contains("第 1 轮 · 用例 1 · 不匹配")&&repairTrace.Contains("第 2 轮 · 用例 1 · 通过")&&!repairTrace.Contains("print(int"),"CodeCheck repair trace omits raw code");

        var uncertain=new CodeCheck{Extract=audit=>Task.FromResult(audit?"{}":sample)};
        uncertain.Run=(p,code,ct)=>Task.FromResult(new CodeCheck.Report{results=p.tests.Length==0?new string[0]:new[]{"9"}});
        int fixAttempts=0;
        await uncertain.Verify(plan,candidate,e=>{fixAttempts++;return Task.FromResult(candidate);},CancellationToken.None);
        Check(fixAttempts==0&&uncertain.Status.Contains("待确认"),"CodeCheck disputed example never drives repair");

        tool.Run=(p,code,ct)=>Task.FromResult<CodeCheck.Report>(null);
        await tool.Verify(plan,candidate,m=>Task.FromResult(""),CancellationToken.None);
        Check(tool.Status.StartsWith("样例未测"),"CodeCheck runner unavailable");

        // LocalCompiler missing-tool diagnostics across all 4 languages
        var missingTool=new CodeCheck{Run=(pl,code,ct)=>LocalCompiler.Check(pl,code,ct,new RunLog(),null,t=>null)};
        foreach(var lang in new[]{"java","c","cpp","python"}){
            await missingTool.Verify("empty","```"+lang+"\nabc\n```",m=>Task.FromResult(""),CancellationToken.None);
            Check(missingTool.Status.StartsWith("样例未测")&&missingTool.Status.Contains("未找到"),"LocalCompiler missing "+lang);
        }

        // 4. NativeJob sandbox limits: bounded 64 KiB stdout & hard timeout termination
        string cmdExe=Path.Combine(Environment.SystemDirectory,"cmd.exe");
        string limDir=Path.Combine(Path.GetTempPath(),"FloatLimTest-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(limDir);
        try{
            NativeJob.AllowLowWrites(limDir);
            using(var job=new NativeJob()){
                var flood=job.Execute(cmdExe,"/c for /L %i in (1,1,4000) do @echo AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA",limDir,"",5000,CancellationToken.None);
                Check(flood.limit!=null&&flood.limit.Contains("输出超过")&&flood.stdout.Length<=65536,"NativeJob 64 KiB stdout bound");
            }
            using(var job=new NativeJob()){
                var slow=job.Execute(cmdExe,"/c ping -n 10 127.0.0.1 >nul",limDir,"",300,CancellationToken.None);
                Check(slow.limit!=null&&slow.limit.Contains("超时"),"NativeJob timeout enforcement");
            }
        }finally{try{Directory.Delete(limDir,true);}catch{}}

        // 5. TypeProfile & ClipboardTyper regression suite
        var tp=new TypeProfile();
        tp.Load(new[]{"cpm=3000","keys=1","human=1","code=1"});
        Check(tp.speed==3000&&tp.keys&&tp.code&&tp.human,"TypeProfile load");
        var tp2=new TypeProfile();
        tp2.Load(tp.Serialize().Split('\n'));
        Check(tp2.Serialize()==tp.Serialize(),"TypeProfile serialize roundtrip");
        Check(tp.Prepare("```java\r\n  class A {}\r\n```")=="class A {}","TypeProfile Java code formatting");
        Check(tp.Prepare("```python\nif True:\n    pass\n```").Contains("    pass"),"TypeProfile Python indentation preserved");
        tp.code=false;tp.speed=6000;tp.human=false;
        Check(tp.Prepare("  A\r\n  B")=="  A\n  B","TypeProfile preserves normal indentation");
        Check(ClipboardTyper.Encode("P",false,IntPtr.Zero,false)[0].flags==4,"ClipboardTyper text mode uppercase P");
        Check(ClipboardTyper.Encode("😀",false,IntPtr.Zero,false).Length==4,"ClipboardTyper UTF-16 surrogate pair");
        var typed=new StringBuilder();
        string playRes=await Task.Run(()=>ClipboardTyper.Play("中P😀",tp,CancellationToken.None,()=>true,x=>{typed.Append(x);return true;},n=>{}));
        Check(playRes=="已完成"&&typed.ToString()=="中P😀","ClipboardTyper Play output");
        int emitted=0;
        playRes=await Task.Run(()=>ClipboardTyper.Play("abc",tp,CancellationToken.None,()=>emitted==0,x=>{emitted++;return true;},n=>{}));
        Check(playRes=="已停止"&&emitted==1,"ClipboardTyper stops on focus change");
        using(var cancelled=new CancellationTokenSource()){
            cancelled.Cancel();
            Check(ClipboardTyper.Play("a",tp,cancelled.Token,()=>true,x=>{emitted++;return true;},n=>{})=="已停止"&&emitted==1,"ClipboardTyper respects pre-cancelled token");
        }

        // 6. DialogueBuffer & ConversationStore atomic replacement & history isolation
        var buf=new DialogueBuffer();
        buf.Restore(new[]{
            new WinHelper.Imported{mine=true,text="a"},
            new WinHelper.Imported{text="ok"},
            new WinHelper.Imported{mine=true,text="u"},
            new WinHelper.Imported{text="part",incomplete=true}
        });
        int omitted;
        Check(buf.Count==1&&buf.Select(200,out omitted).Count==2,"DialogueBuffer excludes incomplete turn");
        Check(buf.Select(1,out omitted).Count==0&&omitted==1,"DialogueBuffer trims pair on low budget");
        Check(buf.Select(200,out omitted).Count==2,"DialogueBuffer trim is reversible");
        var legacyConv=new WinHelper.Conversation{oneShot=true};
        legacyConv.rows.Add(new WinHelper.Imported{mine=true,text="before"});
        Check(legacyConv.ContextRows().Count==0,"Conversation legacy oneShot isolation");
        legacyConv.rows.Add(new WinHelper.Imported{mine=true,text="after"});
        Check(legacyConv.ContextRows().Count==1&&legacyConv.ContextRows()[0].text=="after","Conversation new context row");
        var store=new ConversationStore(AppPaths.ConversationsDir);
        var atomicConv=new WinHelper.Conversation{id=Guid.NewGuid().ToString(),title="before"};
        store.Save(atomicConv);atomicConv.title="after";store.Save(atomicConv);
        Check(store.Read(store.FileFor(atomicConv.id)).title=="after","ConversationStore atomic replacement");
        Check(Directory.GetFiles(AppPaths.ConversationsDir,"*.tmp").Length==0,"ConversationStore zero leftover .tmp files");
        store.Delete(atomicConv.id);

        // 7. OllamaRuntime concurrency deduplication & loopback policy
        int starts=0;
        Func<CancellationToken,Task<bool>> chk=t=>Task.FromResult(starts>0);
        Func<CancellationToken,Task> launch=t=>{starts++;return Task.FromResult(0);};
        await Task.WhenAll(OllamaRuntime.StartOnce(chk,launch,CancellationToken.None),OllamaRuntime.StartOnce(chk,launch,CancellationToken.None));
        Check(starts==1,"OllamaRuntime StartOnce deduplicates concurrent calls");
        Check(!OllamaRuntime.Managed(new Uri("https://example.org/api"))&&OllamaRuntime.Managed(new Uri("http://127.0.0.1:11434/api")),"OllamaRuntime Managed loopback only");
    }

    [STAThread] static int Main(){
        try{
            ChatLibraries.Init();
            TestClrAndSecurity();
            TestUrlAndNetworkPolicy();
            TestAllFiveProtocolsAndThinking().GetAwaiter().GetResult();
            TestRetryAndRedirectSafety().GetAwaiter().GetResult();
            TestNativeDocxAudioAndStore();
            TestUpstreamRegressions().GetAwaiter().GetResult();
            Console.WriteLine("ALL "+passed+" TESTS PASSED");
            return 0;
        }catch(Exception ex){
            Console.Error.WriteLine("TEST ERROR: "+ex.GetType().FullName+": "+ex.Message);
            Console.Error.WriteLine(ex.StackTrace);
            return 1;
        }
    }
}
