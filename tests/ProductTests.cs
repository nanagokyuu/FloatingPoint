using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using System.Text;
using System.Collections.Generic;
using System.Web.Script.Serialization;

partial class WinHelper {
    void RunProductTests(){Shutdown();}
    internal static bool ShortcutChecks(){
        var keys=InitialChords();
        return keys.Length==5&&ChordName(keys[0])=="Ctrl+Alt+Y"&&ChordName(keys[4])=="Ctrl+Alt+P"
            &&ValidChord(0)&&ValidChord(0x775)&&!ValidChord(27)&&!ValidChord('Q')&&ChordName(0x775)=="Ctrl+Alt+Shift+F6";
    }
}
class ProductTests {
    static void Check(bool pass,string label){if(!pass)throw new Exception(label);Console.WriteLine("OK "+label);}
    static async Task Test(string protocol,string path,string auth,string body,string response){
        var server=new TcpListener(IPAddress.Loopback,0);
        server.Start();
        try{
            var e=new Endpoint{Model="demo",Key="dummy",Protocol=protocol,Url="http://"+server.LocalEndpoint};
            var token=new CancellationTokenSource(10000).Token;
            string png="iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+jRZkAAAAASUVORK5CYII=";
            var client=e.Send("test",new List<object>{DialogueBuffer.User("ping",new List<string>{png,png})},16,"off",delegate{},token);
            using(var socket=await server.AcceptTcpClientAsync()){
                var stream=socket.GetStream();
                var reader=new StreamReader(stream);
                string headers="",line;
                int len=0;
                while(!String.IsNullOrEmpty(line=await reader.ReadLineAsync())){
                    headers+=line+"\n";
                    if(line.StartsWith("Content-Length:"))len=int.Parse(line.Split(':')[1]);
                }
                var cont=Encoding.ASCII.GetBytes("HTTP/1.1 100 Continue\r\n\r\n");stream.Write(cont,0,cont.Length);
                var data=new char[len];reader.ReadBlock(data,0,len);
                Check(headers.Contains("POST "+path+" ")&&headers.ToLowerInvariant().Contains(auth)&&new string(data).Contains(body),protocol+" protocol");
                string wire=new string(data);
                Check(wire.Split(new[]{png},StringSplitOptions.None).Length==3,protocol+" two PNG payloads");
                if(protocol.Contains("Responses"))Check(wire.Contains("\"input_image\"")&&wire.Contains("\"image_url\":\"data:image/png;base64,")&&!wire.Contains("\"messages\""),"Responses image shape");
                var bytes=Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nContent-Type: text/event-stream\r\nConnection: close\r\n\r\n"+response+"\n");
                stream.Write(bytes,0,bytes.Length);
            }
            Check(await client=="OK",protocol+" output");
        }finally{server.Stop();}
    }
    static async Task Listing(string protocol,string suffix,string path,string header,string reply,int status=200){
        var server=new TcpListener(IPAddress.Loopback,0);server.Start();
        try{
            var e=new Endpoint{Protocol=protocol,Url="http://"+server.LocalEndpoint+suffix,Key="dummy",Model="demo"};
            var task=e.ListModels(new CancellationTokenSource(5000).Token);
            using(var socket=await server.AcceptTcpClientAsync()){
                var stream=socket.GetStream();var input=new StreamReader(stream);
                string line,headers="";
                while(!String.IsNullOrEmpty(line=await input.ReadLineAsync()))headers+=line+"\n";
                Check(headers.StartsWith("GET "+path+" ")&&headers.ToLowerInvariant().Contains(header),protocol+" model list request");
                var bytes=Encoding.UTF8.GetBytes("HTTP/1.1 "+status+" Response\r\nConnection: close\r\nContent-Type: application/json\r\n\r\n"+reply);
                await stream.WriteAsync(bytes,0,bytes.Length);
            }
            try{
                var ids=await task;
                Check(status==200&&String.Join(",",ids)=="demo",protocol+" normalized IDs");
            }catch(ApplicationException ex){Check(status==401&&ex.Message.Contains("Key")||status==404&&ex.Message.Contains("手填"),"manual fallback "+status);}
        }finally{server.Stop();}
    }
    static void TestDiscovery(){
        string open="{\"data\":[{\"id\":\"demo\"},{\"id\":\"demo\"},null]}";
        Listing("LM Studio","/v1/chat/completions","/v1/models","authorization: bearer dummy",open).GetAwaiter().GetResult();
        Listing("Anthropic","/v1/messages","/v1/models?limit=100","x-api-key: dummy",open).GetAwaiter().GetResult();
        Listing("Ollama","/api/chat","/api/tags","authorization: bearer dummy","{\"models\":[{\"name\":\"demo\"}]}").GetAwaiter().GetResult();
        Listing("Gemini","/v1beta","/v1beta/models?pageSize=500","x-goog-api-key: dummy","{\"models\":[{\"name\":\"models/demo\"},{\"name\":\"models/embed\",\"supportedGenerationMethods\":[\"embedContent\"]}]}").GetAwaiter().GetResult();
        Listing("OpenAI","/prefix/v4","/prefix/v4/models","authorization: bearer dummy","",401).GetAwaiter().GetResult();
        Listing("OpenAI","/v1","/v1/models","authorization: bearer dummy","",404).GetAwaiter().GetResult();
    }
    static void LmFirstRun(){
        string oldLm=Endpoint.Defaults["LM Studio"],oldOllama=Endpoint.Defaults["Ollama"];
        var server=new TcpListener(IPAddress.Loopback,0);server.Start();
        try{
            Endpoint.Defaults["LM Studio"]="http://"+server.LocalEndpoint+"/v1";
            Endpoint.Defaults["Ollama"]="http://127.0.0.1:0/api";
            var worker=Task.Run(async delegate{
                using(var socket=await server.AcceptTcpClientAsync()){
                    var stream=socket.GetStream();var reader=new StreamReader(stream);
                    while(!String.IsNullOrEmpty(await reader.ReadLineAsync())){}
                    var bytes=Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nConnection: close\r\n\r\n{\"data\":[{\"id\":\"lm-demo\"}]}");
                    await stream.WriteAsync(bytes,0,bytes.Length);
                }
            });
            bool success=false;int ticks=0;
            using(var timer=new System.Windows.Forms.Timer{Interval=100}){
                timer.Tick+=delegate{
                    if(System.Windows.Forms.Application.OpenForms.Count==0)return;
                    var f=System.Windows.Forms.Application.OpenForms[0];
                    success=f.Controls["protocol"].Text=="LM Studio"&&f.Controls["model"].Text=="lm-demo";
                    if(success||++ticks>55)f.Close();
                };
                timer.Start();Connection.Edit();
            }
            Check(success&&worker.IsCompleted,"first screen selects LM Studio when Ollama unavailable");
        }finally{
            server.Stop();Endpoint.Defaults["LM Studio"]=oldLm;Endpoint.Defaults["Ollama"]=oldOllama;
        }
    }
    static void SetupTest(){
        var server=new TcpListener(IPAddress.Loopback,0);
        server.Start();
        var worker=Task.Run(async delegate{
            using(var socket=await server.AcceptTcpClientAsync()){
                var stream=socket.GetStream();
                var input=new StreamReader(stream);
                string header;
                int len=0;
                while(!String.IsNullOrEmpty(header=await input.ReadLineAsync()))
                    if(header.StartsWith("Content-Length:"))len=int.Parse(header.Split(':')[1]);
                var data=new char[len];input.ReadBlock(data,0,len);
                var bytes=Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nConnection: close\r\n\r\ndata: {\"choices\":[{\"delta\":{\"content\":\"OK\"}}]}\n\ndata: [DONE]\n");
                stream.Write(bytes,0,bytes.Length);
            }
        });
        int ticks=0;
        using(var timer=new System.Windows.Forms.Timer{Interval=150}){
            timer.Tick+=delegate{
                if(System.Windows.Forms.Application.OpenForms.Count==0)return;
                var f=System.Windows.Forms.Application.OpenForms[0];
                if(++ticks>60){f.Close();return;}
                var protocol=(System.Windows.Forms.ComboBox)f.Controls["protocol"];
                var models=(System.Windows.Forms.ComboBox)f.Controls["model"];
                if(protocol.Text=="OpenAI")return;
                if(Environment.GetEnvironmentVariable("FLOAT_TEST_OLLAMA")=="1"&&models.Items.Count==0)return;
                Check(f.Controls["handoff"].Visible,"copy setup instructions");
                Check(protocol.Text=="Ollama"&&f.Controls["scan"].Visible,"first screen shows Ollama detection");
                if(Environment.GetEnvironmentVariable("FLOAT_TEST_OLLAMA")=="1")
                    Check(models.Items.Count>0&&models.Text.Length>0,"first screen auto-selected "+models.Text+" of "+models.Items.Count);
                protocol.SelectedItem="OpenAI";
                foreach(System.Windows.Forms.Control c in f.Controls)
                    if(c is System.Windows.Forms.CheckBox)Check(c.Text.Contains("转写"),"only optional speech checkbox");
                var fields=new List<System.Windows.Forms.TextBox>();
                foreach(System.Windows.Forms.Control c in f.Controls)if(c is System.Windows.Forms.TextBox)fields.Add((System.Windows.Forms.TextBox)c);
                fields[0].Text="http://"+server.LocalEndpoint;
                fields[1].Text="dummy-test-key";f.Controls["model"].Text="demo";
                f.AcceptButton.PerformClick();
            };
            timer.Start();Check(Connection.Start(),"first setup");
        }
        server.Stop();worker.Wait();
        Endpoint.Active=null;
        Check(Connection.Start()&&Endpoint.Active.Key=="dummy-test-key","encrypted settings reload");
    }
    [STAThread] static void Main(){
        System.Net.ServicePointManager.SecurityProtocol=System.Net.SecurityProtocolType.Tls12;
        var note=Connection.Handoff(new Endpoint{Protocol="Sub2API · Responses",Url="https://example.org/privatePath/v1?token=secret",Key="secret",Model="demo"},"failed");
        Check(note.Contains("example.org")&&!note.Contains("secret")&&!note.Contains("privatePath"),"redacted handoff");
        Check(WinHelper.ShortcutChecks(),"shortcut defaults and validation");
        TestDiscovery();
        LmFirstRun();
        SetupTest();
        if(Environment.GetEnvironmentVariable("FLOAT_TEST_OLLAMA")=="1"){
            var list=Endpoint.DetectOllama("http://127.0.0.1:11434/api",CancellationToken.None).GetAwaiter().GetResult();
            Check(list.Length>0,String.Join(", ",list));
        }
        var visionModel=Environment.GetEnvironmentVariable("FLOAT_TEST_VISION");
        if(!String.IsNullOrEmpty(visionModel)){
            var endpoint=new Endpoint{Model=visionModel,Protocol="Ollama",Url=Endpoint.Defaults["Ollama"]};
            Check(Connection.TestVision(endpoint,new CancellationTokenSource(90000).Token).GetAwaiter().GetResult(),"real vision");
            Environment.SetEnvironmentVariable("FLOAT_PROTOCOL","Ollama");
            Environment.SetEnvironmentVariable("FLOAT_URL",endpoint.Url);
            Environment.SetEnvironmentVariable("FLOAT_MODEL",visionModel);
            Environment.SetEnvironmentVariable("FLOAT_SETUP_KEY",null);
            Check(Connection.ConfigureVision()==12,"preserve other settings");
            File.Move(Path.Combine(Endpoint.Root,"connection.bin"),Path.Combine(Endpoint.Root,"dummy.bak"));
            Check(Connection.ConfigureVision()==0,"automated text and vision setup");
            Check(Connection.Start()&&Endpoint.Active.Model==visionModel,"read back local settings");
        }
        if(Environment.GetEnvironmentVariable("FLOAT_TEST_PACK")=="1"){
            Console.WriteLine("Testing optional speech download");
            Console.WriteLine(Endpoint.Root);
            string cache=Environment.GetEnvironmentVariable("FLOAT_TEST_MODEL");
            if(!String.IsNullOrEmpty(cache)){
                string path=Path.Combine(Endpoint.Root,"Speech-Medium-v1","model");
                Directory.CreateDirectory(path);
                string dst=Path.Combine(path,"model.bin.part");
                File.Copy(cache,dst);
                using(var file=File.OpenWrite(dst))file.SetLength(file.Length-1048576);
            }
            var job=Task.Run(()=>SpeechPack.Install(CancellationToken.None));
            while(!job.IsCompleted){Thread.Sleep(3000);Console.WriteLine(SpeechPack.Status);}
            if(job.IsFaulted){for(Exception ex=job.Exception;ex!=null;ex=ex.InnerException)Console.WriteLine(ex.GetType().Name+" "+ex.Message);Environment.Exit(2);}job.GetAwaiter().GetResult();
            Check(SpeechPack.Installed,"model installed");
            var audio=File.ReadAllBytes(Environment.GetEnvironmentVariable("FLOAT_TEST_WAV"));
            using(var cancel=new CancellationTokenSource(TimeSpan.FromMinutes(2))){
                try{
                    string transcript=VoiceText.ConvertSpeech(audio,cancel.Token).GetAwaiter().GetResult();
                    Check(transcript.Length>0,"transcription "+transcript);
                }finally{VoiceText.Release();}
            }
        }
        Test("Sub2API · Responses","/v1/responses","authorization: bearer dummy","input_image","data: {\"type\":\"response.output_text.delta\",\"delta\":\"OK\"}\n\ndata: {\"type\":\"response.completed\"}").GetAwaiter().GetResult();
        Test("Sub2API · Chat Completions","/v1/chat/completions","authorization: bearer dummy","image_url","data: {\"choices\":[{\"delta\":{\"content\":\"OK\"}}]}\n\ndata: [DONE]").GetAwaiter().GetResult();
        var endpointCheck=new Endpoint{Protocol="OpenAI Responses",Model="demo",Url="https://example.org/v1/responses"};
        Check(endpointCheck.Address().AbsolutePath=="/v1/responses","no repeated path");
        Check(endpointCheck.Failure(413,"private",true).Message.Contains("过大"),"oversized request");
        Check(!endpointCheck.Failure(400,"secret",true).Message.Contains("secret"),"no raw server error");
        Test("LM Studio","/v1/chat/completions","authorization: bearer dummy","image_url","data: {\"choices\":[{\"delta\":{\"content\":\"OK\"}}]}\n\ndata: [DONE]").GetAwaiter().GetResult();
        Test("OpenAI","/v1/chat/completions","authorization: bearer dummy","image_url","data: {\"choices\":[{\"delta\":{\"content\":\"OK\"}}]}\n\ndata: [DONE]").GetAwaiter().GetResult();
        Test("Anthropic","/v1/messages","x-api-key: dummy","media_type","data: {\"delta\":{\"text\":\"OK\"}}").GetAwaiter().GetResult();
        Test("Gemini","/v1beta/models/demo:streamGenerateContent?alt=sse","x-goog-api-key: dummy","inline_data","data: {\"candidates\":[{\"content\":{\"parts\":[{\"text\":\"OK\"}]}}]}").GetAwaiter().GetResult();
        Test("Ollama","/api/chat","authorization: bearer dummy","\"think\":false","{\"message\":{\"content\":\"OK\"},\"done\":true}").GetAwaiter().GetResult();
        Check(WinHelper.Command("ordinary text")==null,"plain reply");
        var cmd=WinHelper.Command("{\"powershell\":\"Write-Output (123+456)\"}");
        Directory.CreateDirectory(Path.Combine(Endpoint.Root,"Workspace"));
        var result=WinHelper.ExecuteTool(cmd,CancellationToken.None);
        Check(result.Contains("579"),"PowerShell "+result);

        var b=new DialogueBuffer();b.Commit("hello",new List<string>(),"hi");int skip;
        Check(b.Select(1024,out skip).Count==2,"history");
    }
}
