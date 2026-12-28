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
    async void RunProductTests(){
        int status=1;
        try{
            Directory.CreateDirectory(folder);
            var h=new System.Windows.Interop.WindowInteropHelper(panel).EnsureHandle();
            FloatWindow.Scale=System.Windows.Interop.HwndSource.FromHwnd(h).CompositionTarget.TransformToDevice.M11;
            pet.Left=pet.Top=-11000;pet.Width=pet.Height=24;dot=DesktopMark();pet.Content=dot;pet.Show();
            BuildInput();ApplyColors();Chat();
            OtherPage();panel.UpdateLayout();
            if(activeMenu.DesiredSize.Height>219)throw new Exception("settings clipped "+activeMenu.DesiredSize.Height);
            Chat();
            var first=Endpoint.Active;
            var more=new Endpoint{Protocol="Ollama",Url="http://127.0.0.1:22451",Model="model1",Models=new List<string>{"model1","model2"}};
            Connection.StoreProfile(more,null);
            if(Options(true)==null)throw new Exception("model menu missing");
            PickProvider(more,"model2");
            if(Endpoint.Active.Model!="model2"||Connection.DefaultProvider!=first)throw new Exception("quick model switch");
            PickProvider(first,first.Model);Connection.Remove(more);
            Console.WriteLine("OK settings height and chat model switching");
            for(int i=0;i<120&&!webReady&&webFailure==null;i++)await Task.Delay(100);
            if(!webReady)throw new Exception("WebView "+webFailure);
            SetModel(DshAgent.Id);
            if(!NativeAgent||fullAccess||effort!="high")throw new Exception("DSH mode");
            AddMessage("test",true);current.agentSession="test-session";effort="max";SaveSelection();
            string previous=Store.FileFor(current.id);
            ChooseAccess(true);if(fullAccess||!confirmingAccess)throw new Exception("access confirmation missing");
            answerDecision(false);
            SetModel(LocalChat.Flash);
            if(AgentMode||Capacity!=1000000)throw new Exception("Flash preset");
            OpenConversation(previous);
            if(!NativeAgent||current.agentSession!="test-session"||effort!="max")throw new Exception("DSH restore");
            SetModel(LocalChat.Qwen);
            if(AgentMode||IsCloud||Capacity!=16384)throw new Exception("Qwen preset");
            SetModel("chat");await Task.Delay(250);
            Console.WriteLine("OK DSH mode, consent, resume metadata, Flash and Qwen presets");
            AddMessage("test",true);
            Append("first");Append("-second");await Task.Delay(115);Append("-third");
            await Task.Delay(180);
            string reply=await pane.Inspect("document.querySelector('article:last-of-type').innerText");
            if(!reply.Contains("first-second-third")||messages.Children.Count!=0)throw new Exception("delta "+reply);
            Append("-tail");FinishStream(true);await Task.Delay(160);
            if(!(await pane.Inspect("document.body.innerText")).Contains("first-second-third-tail"))throw new Exception("final update");
            Fallback("test");
            if(messages.Children.Count!=2)throw new Exception("fallback");
            Console.WriteLine("OK WebView2 live chunks, final tail and fallback");status=0;
        }catch(Exception e){Console.WriteLine(e);}
        finally{quitting=true;if(pane!=null)pane.Dispose();Shutdown(status);}
    }
    internal static bool ShortcutChecks(){
        var keys=InitialChords();
        return keys.Length==5&&ChordName(keys[0])=="Ctrl+Alt+Y"&&ChordName(keys[4])=="Ctrl+Alt+P"
            &&ValidChord(0)&&ValidChord(0x775)&&!ValidChord(27)&&!ValidChord('Q')&&ChordName(0x775)=="Ctrl+Alt+Shift+F6";
    }
}
class ProductTests {
    static void Check(bool pass,string label){if(!pass)throw new Exception(label);Console.WriteLine("OK "+label);}
    static async Task Test(string protocol,string path,string auth,string body,string response,string expectedThought=null,int expectedInput=0,int expectedOutput=0){
        var thought=new System.Text.StringBuilder();
        var server=new TcpListener(IPAddress.Loopback,0);
        server.Start();
        try{
            var e=new Endpoint{Model="demo",Key="dummy",Protocol=protocol,Url="http://"+server.LocalEndpoint};
            var token=new CancellationTokenSource(10000).Token;
            string png="iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+jRZkAAAAASUVORK5CYII=";
            var client=e.Send("test",new List<object>{DialogueBuffer.User("ping",new List<string>{png,png})},16,"off",delegate{},token,t=>thought.Append(t));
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
            if(expectedThought!=null)Check(thought.ToString()==expectedThought,protocol+" thinking");
            if(expectedInput>0)Check(e.Input==expectedInput&&e.Output==expectedOutput,protocol+" usage");
        }finally{server.Stop();}
    }
    static async Task TestStreamOptionsFallback(){
        var server=new TcpListener(IPAddress.Loopback,0);
        server.Start();
        try{
            var e=new Endpoint{Model="legacy-proxy",Key="dummy",Protocol="OpenAI",Url="http://"+server.LocalEndpoint};
            var token=new CancellationTokenSource(10000).Token;
            var client=e.Send("test",new List<object>{DialogueBuffer.User("ping",null)},16,"off",delegate{},token);
            int seen=0;
            for(int i=0;i<2;i++){
                using(var socket=await server.AcceptTcpClientAsync()){
                    var stream=socket.GetStream();
                    var reader=new StreamReader(stream);
                    string line;int len=0;
                    while(!String.IsNullOrEmpty(line=await reader.ReadLineAsync()))
                        if(line.StartsWith("Content-Length:"))len=int.Parse(line.Split(':')[1]);
                    var cont=Encoding.ASCII.GetBytes("HTTP/1.1 100 Continue\r\n\r\n");stream.Write(cont,0,cont.Length);
                    var data=new char[len];reader.ReadBlock(data,0,len);
                    string payload=new string(data);
                    seen++;
                    if(i==0){
                        Check(payload.Contains("stream_options"),"stream_options first try");
                        var err=Encoding.ASCII.GetBytes("HTTP/1.1 400 Bad Request\r\nConnection: close\r\n\r\n{\"error\":{\"message\":\"unknown field stream_options\"}}");
                        stream.Write(err,0,err.Length);
                    }else{
                        Check(!payload.Contains("stream_options"),"stream_options fallback");
                        var ok=Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nContent-Type: text/event-stream\r\nConnection: close\r\n\r\ndata: {\"choices\":[{\"delta\":{\"content\":\"OK\"}}]}\n\ndata: [DONE]\n");
                        stream.Write(ok,0,ok.Length);
                    }
                }
            }
            Check(seen==2&&await client=="OK","stream_options retry succeeded");
        }finally{server.Stop();}
    }
    static void TestCodeCheckAndStore(){
        string problem="样例输入\n1 2\n样例输出\n3\n";
        string fenced="```json\n{\"samples\":[{\"input\":[\"1 2\"],\"output\":[\"3\"]}]}\n```";
        var plan=CodeCheck.Samples(problem,"python",fenced);
        Check(plan!=null&&plan.tests.Length==1&&plan.tests[0][0]=="1 2"&&plan.tests[0][1]=="3","CodeCheck fenced JSON samples");
        var fake=CodeCheck.Samples(problem,"python","{\"samples\":[{\"input\":[\"9 9\"],\"output\":[\"18\"]}]}");
        Check(fake==null,"CodeCheck rejects fabricated samples");

        Check(WinHelper.Command("ordinary text")==null,"plain reply");
        Check(WinHelper.Command("```json\n{\"powershell\":\"Get-Date\"}\n```")==null,"Agent does not run code examples");

        // ConversationStore index + delete test
        var store=new ConversationStore(Path.Combine(Endpoint.Root,"conv-test"));
        var c=new WinHelper.Conversation{id=Guid.NewGuid().ToString(),title="测试会话",model="chat",windowK=16,time=DateTime.UtcNow};
        c.rows.Add(new WinHelper.Imported{mine=true,text="你好世界"});
        store.Save(c);
        int failed;
        var list=store.ListSummaries(out failed);
        Check(failed==0&&list.Count==1&&list[0].title=="测试会话"&&list[0].search.Contains("你好世界"),"ConversationStore index");
        c.rows.Add(new WinHelper.Imported{text=new string('X',5000)+"尾部查找"});
        store.Save(c);
        File.WriteAllText(Path.ChangeExtension(store.FileFor(c.id),".summary"),"broken");
        Check(store.ListSummaries(out failed)[0].search.Contains("尾部查找"),"rebuild index and search long text");
        Check(store.Delete(c.id),"ConversationStore delete");
        Check(store.ListSummaries(out failed).Count==0,"ConversationStore empty after delete");

        // Picture.FromEncoded without re-encoding
        const string png1x1="iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNk+A8AAQUBAScY42YAAAAASUVORK5CYII=";
        var pic=Picture.FromEncoded(png1x1);
        Check(pic.Data==png1x1&&pic.Mime=="image/png"&&pic.Preview.PixelWidth==1,"Picture.FromEncoded lossless");

        // GenerationMeter thinking state transition
        var meter=new GenerationMeter(true);
        meter.Observe("thinking step",true);
        string detail;
        string s1=meter.Status(null,0,0,out detail);
        Check(s1.Contains("思考中")&&detail.Contains("思考"),"GenerationMeter thinking state");
        meter.Observe("final answer",false);
        string s2=meter.Status(null,0,0,out detail);
        Check(s2.Contains("回答中"),"GenerationMeter answer state");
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
    static void PreviewManager(System.Windows.Forms.Form f,string name){
        using(var img=new System.Drawing.Bitmap(f.Width,f.Height)){
            f.DrawToBitmap(img,new System.Drawing.Rectangle(0,0,img.Width,img.Height));
            img.Save(Path.Combine(Path.GetTempPath(),"fp-demo-"+name+".png"),System.Drawing.Imaging.ImageFormat.Png);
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
        var first=Endpoint.Active;
        var second=new Endpoint{Protocol="Ollama",Url="http://127.0.0.1:11434/api",Model="second",Models=new List<string>{"second","third","third"}};
        Connection.StoreProfile(second,null);
        Check(Connection.Groups.Count==2&&second.Models.Count==2,"multiple providers and model dedup");
        using(var checkForm=new System.Windows.Forms.Timer{Interval=180}){
            bool manager=false,editor=false;
            checkForm.Tick+=delegate{
                var forms=System.Windows.Forms.Application.OpenForms;
                if(forms.Count==0)return;
                var f=forms[forms.Count-1];
                var providers=f.Controls["providers"] as System.Windows.Forms.ListBox;
                if(providers!=null&&!manager){
                    manager=providers.Items.Count==2;
                    providers.SelectedIndex=1;
                    var choices=(System.Windows.Forms.ListBox)f.Controls["models"];
                    choices.SelectedIndex=1;
                    ((System.Windows.Forms.Button)f.Controls["prefer"]).PerformClick();
                    if(Environment.GetEnvironmentVariable("FLOAT_TEST_PREVIEW")=="1")PreviewManager(f,"provider-list");
                    f.Close();
                }else if(f.Controls["picker"]!=null){
                    var panel=(ModelPicker)f.Controls["picker"];
                    editor=panel.Selected("third").Count==2;
                    if(Environment.GetEnvironmentVariable("FLOAT_TEST_PREVIEW")=="1")PreviewManager(f,"provider-editor");
                    f.Close();
                }
            };
            checkForm.Start();Connection.Manage();Connection.Edit(false,second);
            Check(manager&&editor&&Connection.DefaultProvider==second&&second.Preferred=="third","manage provider and choose default in UI");
        }
        Connection.Activate(second,"second");
        Check(Connection.Start()&&Endpoint.Active.Model=="third","quick switch preserves startup model");
        Connection.Remove(Endpoint.Active);
        Check(Connection.Start()&&Endpoint.Active.Key==first.Key,"remove active and restore alternate provider");
        string file=Path.Combine(Endpoint.Root,"connection.bin");
        var legacy=new{Protocol=first.Protocol,Url=first.Url,Key=first.Key,Model="a",Saved=new[]{new{Protocol=first.Protocol,Url=first.Url,Key=first.Key,Model="b"},new{Protocol=first.Protocol,Url=first.Url,Key="different",Model="c"}}};
        File.WriteAllBytes(file,System.Security.Cryptography.ProtectedData.Protect(Encoding.UTF8.GetBytes(new JavaScriptSerializer().Serialize(legacy)),null,System.Security.Cryptography.DataProtectionScope.CurrentUser));
        Check(Connection.Start()&&Connection.Groups.Count==2&&Endpoint.Active.Models.Count==2,"group legacy models but isolate different keys");
        Connection.Remove(Connection.Groups[1]);
        Connection.StoreProfile(first,Endpoint.Active);
        Check(Connection.Start()&&Endpoint.Active.Model=="demo","edit provider persists");
        using(var primary=new System.Windows.Forms.ComboBox())
        using(var picker=new ModelPicker(primary)){
            primary.Text="alpha";
            picker.Fill(new[]{"alpha","beta-1","beta-2","gamma"});
            picker.Controls["modelSearch"].Text="beta";
            var all=(System.Windows.Forms.Button)picker.Controls["all"];
            all.PerformClick();
            Check(picker.Selected(primary.Text).Count==3,"filtered select all keeps hidden selection");
            picker.Controls["manualId"].Text="custom";
            ((System.Windows.Forms.Button)picker.Controls["add"]).PerformClick();
            Check(picker.Selected(primary.Text).Contains("custom"),"manual model");
            var list=(System.Windows.Forms.CheckedListBox)picker.Controls["choices"];
            list.SelectedItem="beta-2";((System.Windows.Forms.Button)picker.Controls["preferred"]).PerformClick();
            Check(primary.Text=="beta-2","choose primary");
            list.SetItemChecked(list.Items.IndexOf("beta-2"),false);
            Check(primary.Text!="beta-2"&&!picker.Selected(primary.Text).Contains("beta-2"),"uncheck primary");
        }
    }
    static void AudioTest(){
        string path=Path.Combine(Endpoint.Root,"audio.wav");
        using(var capture=new VoiceCapture())capture.TestAudio(path);
        var bytes=File.ReadAllBytes(path);
        Check(bytes.Length>=32044&&bytes.Length<=32128&&BitConverter.ToInt16(bytes,bytes.Length-2)>16000,"streamed WAV and stereo 24-bit resampling");
    }
    [STAThread] static void Main(){
        try{RunAll();}catch(Exception e){
            for(;e!=null;e=e.InnerException)Console.WriteLine(e.GetType().Name+" "+e.Message+" "+e.StackTrace);
            Environment.ExitCode=1;
        }
    }
    static void RunAll(){
        ChatLibraries.Init();
        System.Net.ServicePointManager.SecurityProtocol=System.Net.SecurityProtocolType.Tls12;
        var note=Connection.Handoff(new Endpoint{Protocol="Sub2API · Responses",Url="https://example.org/privatePath/v1?token=secret",Key="secret",Model="demo"},"failed");
        Check(note.Contains("example.org")&&!note.Contains("secret")&&!note.Contains("privatePath"),"redacted handoff");
        Check(WinHelper.ShortcutChecks(),"shortcut defaults and validation");
        TestCodeCheckAndStore();
        TestStreamOptionsFallback().GetAwaiter().GetResult();
        Test("OpenAI","/v1/chat/completions","authorization: bearer dummy","image_url",
            "data: {\"choices\":[{\"delta\":{\"reasoning_content\":\"plan\"}}]}\n\ndata: {\"choices\":[{\"delta\":{\"content\":\"OK\"}}]}\n\ndata: {\"usage\":{\"prompt_tokens\":12,\"completion_tokens\":5}}\n\ndata: [DONE]",
            "plan",12,5).GetAwaiter().GetResult();
        Test("Anthropic","/v1/messages","x-api-key: dummy","media_type",
            "data: {\"delta\":{\"type\":\"thinking_delta\",\"thinking\":\"ponder\"}}\n\ndata: {\"delta\":{\"type\":\"text_delta\",\"text\":\"OK\"}}",
            "ponder").GetAwaiter().GetResult();
        Test("Gemini","/v1beta/models/demo:streamGenerateContent?alt=sse","x-goog-api-key: dummy","inline_data",
            "data: {\"candidates\":[{\"content\":{\"parts\":[{\"text\":\"idea\",\"thought\":true},{\"text\":\"OK\"}]}}]}",
            "idea").GetAwaiter().GetResult();
        Test("Ollama","/api/chat","authorization: bearer dummy","\"think\":false",
            "{\"message\":{\"thinking\":\"hmm\",\"content\":\"OK\"},\"done\":true}",
            "hmm").GetAwaiter().GetResult();
        Check(NativeJob.AgentEnvironment(false).Contains("DSH_PERMISSION_MODE=workspace-write\0"),"DSH defaults to workspace");
        if(Environment.GetEnvironmentVariable("FLOAT_TEST_DSH")=="1"){
            Check(File.Exists(NativeJob.FindDsh()),"DSH path detected");
            string session=null;
            using(var timeout=new CancellationTokenSource(60000)){
                using(var d=new DshAgent(DshAgent.Workspace)){
                    d.Ready=x=>session=x;d.Connect("high",timeout.Token).GetAwaiter().GetResult();
                    Check(!String.IsNullOrEmpty(session),"DSH real handshake Flash");
                }
                using(var d=new DshAgent(DshAgent.Workspace,session)){
                    d.Connect("max",timeout.Token).GetAwaiter().GetResult();
                    Check(true,"DSH real resume and max");
                }
            }
        }
        TestDiscovery();
        LmFirstRun();
        SetupTest();
        SynchronizationContext.SetSynchronizationContext(null);
        if(Environment.GetEnvironmentVariable("FLOAT_TEST_OLLAMA")=="1"){
            var list=Endpoint.DetectOllama("http://127.0.0.1:11434/api",CancellationToken.None).GetAwaiter().GetResult();
            Check(list.Length>0,String.Join(", ",list));
        }
        var visionModel=Environment.GetEnvironmentVariable("FLOAT_TEST_VISION");
        if(!String.IsNullOrEmpty(visionModel)){
            var localAnswer=new LocalChat().Ask("Reply only OK",new CancellationTokenSource(90000).Token,16,LocalChat.Qwen,"off",delegate{}).GetAwaiter().GetResult();
            Check(localAnswer.Trim().Contains("OK"),"real built-in Qwen preset");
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
        if(Environment.GetEnvironmentVariable("FLOAT_TEST_COMPILER")=="1"){
            var plan=new CodeCheck.Plan{lang="python",tests=new[]{new[]{"4","12"}}};
            var run=LocalCompiler.Check(plan,"print(int(input())*3)",CancellationToken.None,new RunLog(),delegate{}).GetAwaiter().GetResult();
            Check(!run.skip&&run.error==null&&run.results[0].Trim()=="12","low integrity Python sample");
        }

        var b=new DialogueBuffer();b.Commit("hello",new List<string>(),"hi");int skip;
        Check(b.Select(1024,out skip).Count==2,"history");
        if(Environment.GetEnvironmentVariable("FLOAT_TEST_WEB")=="1"){
            AudioTest();Environment.ExitCode=new WinHelper().Run();
        }
    }
}
