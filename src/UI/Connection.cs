using System;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Security.Cryptography;
using System.Web.Script.Serialization;
using System.Threading;
using System.Collections.Generic;
using System.Threading.Tasks;
using Drawing = System.Drawing;
using DrawingImaging = System.Drawing.Imaging;

static partial class Connection {
    static string FileName {get{return Path.Combine(Endpoint.Root,"connection.bin");}}
    static readonly JavaScriptSerializer json=new JavaScriptSerializer();

    internal static string LoadDefault(){
        if(!File.Exists(FileName))return "";
        try{Endpoint.Active=LoadSaved();return ActiveId;}
        catch(Exception ex){RunLog.Error("模型管理配置读取失败",ex);return "";}
    }
    internal static string ActiveId {get{return Endpoint.Active==null?"":"custom/"+Endpoint.Active.ProviderId+"/"+Endpoint.Active.Model;}}
    internal static bool IsCustom(string id){return id!=null&&id.StartsWith("custom/",StringComparison.Ordinal);}
    internal static string ModelName(string id){
        var parts=id.Split(new[]{'/'},3);
        return parts.Length==3?parts[2]:"未配置";
    }
    internal static bool RestoreModel(string id){
        var parts=id.Split(new[]{'/'},3);if(parts.Length!=3)return false;
        foreach(var p in groups)if(p.ProviderId==parts[1]&&p.Models.Contains(parts[2])){
            Activate(p,parts[2]);return true;
        }
        return false;
    }
    internal static async Task<string[]> Probe(string name,CancellationToken token){
        try{
            string url=Endpoint.Defaults.ContainsKey(name)?Endpoint.Defaults[name]:"";
            return await new Endpoint{Protocol=Endpoint.CanonicalProtocol(name),Url=url}.ListModels(token);
        }catch{return new string[0];}
    }
    static void CheckKey(Endpoint old,Endpoint e){
        if(old!=null&&!String.IsNullOrEmpty(e.Key)&&old.Key==e.Key&&
           old.BaseAddress().GetLeftPart(UriPartial.Authority)!=e.BaseAddress().GetLeftPart(UriPartial.Authority))
            throw new ApplicationException("切换服务地址请先更换密钥或清空密钥。");
    }
    internal static async Task<bool> TestVision(Endpoint e,CancellationToken token){
        string digits=new Random().Next(100000,1000000).ToString();
        string data;
        using(var image=new Drawing.Bitmap(640,200))
        using(var g=Drawing.Graphics.FromImage(image))
        using(var font=new Drawing.Font("Arial",112,Drawing.FontStyle.Bold,Drawing.GraphicsUnit.Pixel))
        using(var ms=new MemoryStream()){
            g.Clear(Drawing.Color.White);
            g.DrawString(digits,font,Drawing.Brushes.Black,82,32);
            image.Save(ms,DrawingImaging.ImageFormat.Png);
            ms.Position=0;data=new Picture(Picture.Read(ms)).Data;
        }
        var question=DialogueBuffer.User("Read the number in this image. Return only the digits.",new List<string>{data});
        var answer=await e.Send("Read the attached image.",new List<object>{question},16,"off",delegate{},token);
        return System.Text.RegularExpressions.Regex.IsMatch(answer,@"(?<!\d)"+digits+@"(?!\d)");
    }

    static Button DialogButton(string text,bool primary=false){
        return new Button{
            Content=text,Padding=new Thickness(12,7,12,7),Cursor=Cursors.Hand,FontSize=13,
            Background=primary?new SolidColorBrush(Color.FromRgb(36,42,54)):Brushes.White,
            Foreground=primary?Brushes.White:new SolidColorBrush(Color.FromRgb(36,42,54)),
            BorderBrush=new SolidColorBrush(Color.FromRgb(196,202,210)),
            BorderThickness=new Thickness(primary?0:1)
        };
    }

    // Adaptive Per-Monitor DPI-aware WPF dialog replacing legacy fixed-pixel WinForms form.
    public static bool Edit(bool additional=false,Endpoint editing=null,bool? cloud=null){
        var old=additional?null:editing??Endpoint.Active;
        string headingText=old!=null?"编辑供应商":cloud==true?"配置云端模型":cloud==false?"配置本地模型":"连接本地或云端模型";
        var win=new Window{
            Title="浮点 · "+headingText,
            Width=820,Height=640,MinWidth=680,MinHeight=520,
            WindowStartupLocation=WindowStartupLocation.CenterScreen,
            Background=Brushes.White,FontFamily=new FontFamily("Microsoft YaHei UI"),FontSize=13,
            Topmost=true,ResizeMode=ResizeMode.CanResize
        };
        Privacy.Protect(win);

        var root=new Grid{Margin=new Thickness(18)};
        root.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1.15,GridUnitType.Star)});
        root.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(14)});
        root.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1.0,GridUnitType.Star)});

        var leftScroll=new ScrollViewer{VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};
        var left=new StackPanel();
        leftScroll.Content=left;
        Grid.SetColumn(leftScroll,0);root.Children.Add(leftScroll);

        left.Children.Add(new TextBlock{Text=headingText,FontSize=20,FontWeight=FontWeights.Bold,Margin=new Thickness(0,0,0,10)});

        Func<string,TextBlock> fieldLabel=t=>new TextBlock{Text=t,Foreground=new SolidColorBrush(Color.FromRgb(75,83,96)),FontSize=12,Margin=new Thickness(0,6,0,3)};

        // Row 1: Preset template + Canonical Protocol
        var presetGrid=new Grid();
        presetGrid.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1.2,GridUnitType.Star)});
        presetGrid.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(10)});
        presetGrid.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star)});

        var presetStack=new StackPanel();
        presetStack.Children.Add(fieldLabel("快速预设（本地优先）"));
        var presetBox=new ComboBox{Padding=new Thickness(6,5,6,5)};
        foreach(var p in Endpoint.Presets)presetBox.Items.Add(p.Name);
        presetStack.Children.Add(presetBox);
        Grid.SetColumn(presetStack,0);presetGrid.Children.Add(presetStack);

        var protoStack=new StackPanel();
        protoStack.Children.Add(fieldLabel("标准协议"));
        var protoBox=new ComboBox{Padding=new Thickness(6,5,6,5)};
        foreach(var k in Endpoint.CanonicalProtocols)protoBox.Items.Add(k);
        protoStack.Children.Add(protoBox);
        Grid.SetColumn(protoStack,2);presetGrid.Children.Add(protoStack);
        left.Children.Add(presetGrid);

        var urlHead=new DockPanel{Margin=new Thickness(0,6,0,3)};
        var relayCheck=new CheckBox{
            Content="本机/局域网代理转发至云端",FontSize=11.5,Visibility=Visibility.Collapsed,
            VerticalAlignment=VerticalAlignment.Center,
            ToolTip="使用本机 OneAPI / LiteLLM / 反代转发云端模型时勾选：归类为云端且不发送 keep_alive/ttl"
        };
        DockPanel.SetDock(relayCheck,Dock.Right);
        urlHead.Children.Add(relayCheck);
        urlHead.Children.Add(new TextBlock{Text="API URL（支持局域网 HTTP、自定义端口与 ?query）",Foreground=new SolidColorBrush(Color.FromRgb(75,83,96)),FontSize=12});
        left.Children.Add(urlHead);
        var urlBox=new TextBox{Padding=new Thickness(6,5,6,5)};
        left.Children.Add(urlBox);

        left.Children.Add(fieldLabel("API Key（本地免鉴权服务可留空）"));
        var keyBox=new PasswordBox{Padding=new Thickness(6,5,6,5)};
        left.Children.Add(keyBox);

        var modelHead=new DockPanel{Margin=new Thickness(0,6,0,3)};
        var tipText=new TextBlock{Foreground=new SolidColorBrush(Color.FromRgb(105,112,125)),FontSize=11.5,HorizontalAlignment=HorizontalAlignment.Right};
        DockPanel.SetDock(tipText,Dock.Right);
        modelHead.Children.Add(tipText);
        modelHead.Children.Add(new TextBlock{Text="首选模型 ID",Foreground=new SolidColorBrush(Color.FromRgb(75,83,96)),FontSize=12});
        left.Children.Add(modelHead);

        var modelRow=new DockPanel();
        var scanBtn=DialogButton("获取模型");scanBtn.Padding=new Thickness(10,5,10,5);scanBtn.Margin=new Thickness(6,0,0,0);
        var discoverBtn=DialogButton("本机扫描");discoverBtn.Padding=new Thickness(10,5,10,5);discoverBtn.Margin=new Thickness(6,0,0,0);
        discoverBtn.ToolTip="并行扫描 Ollama(11434) / LM Studio(1234) / llama.cpp & Strata(8080) / vLLM(8000)";
        var modelBox=new ComboBox{IsEditable=true,Padding=new Thickness(6,5,6,5)};
        DockPanel.SetDock(discoverBtn,Dock.Right);
        DockPanel.SetDock(scanBtn,Dock.Right);
        modelRow.Children.Add(discoverBtn);modelRow.Children.Add(scanBtn);modelRow.Children.Add(modelBox);
        left.Children.Add(modelRow);
        var capText=new TextBlock{Foreground=new SolidColorBrush(Color.FromRgb(95,103,115)),FontSize=11.5,Margin=new Thickness(2,4,0,0),TextTrimming=TextTrimming.CharacterEllipsis};
        left.Children.Add(capText);

        // Advanced compatibility expander
        var advPanel=new StackPanel{Margin=new Thickness(4,6,4,4)};
        var allowHttpCheck=new CheckBox{Content="允许自定义非 HTTPS 地址（局域网/本机已默认允许）",Margin=new Thickness(0,2,0,6),FontSize=12};
        var autoOllamaCheck=new CheckBox{Content="本机 Ollama / LM Studio 未启动时自动降权拉起（默认关闭）",Margin=new Thickness(0,0,0,8),FontSize=12};
        advPanel.Children.Add(allowHttpCheck);
        advPanel.Children.Add(autoOllamaCheck);

        var proxyGrid=new Grid{Margin=new Thickness(0,0,0,6)};
        proxyGrid.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(130)});
        proxyGrid.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(8)});
        proxyGrid.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star)});
        var proxyModeBox=new ComboBox{Padding=new Thickness(5,4,5,4)};
        proxyModeBox.Items.Add("跟随系统（私网直连）");
        proxyModeBox.Items.Add("强制直连（无代理）");
        proxyModeBox.Items.Add("自定义 HTTP 代理");
        proxyModeBox.SelectedIndex=0;
        var proxyUrlBox=new TextBox{Padding=new Thickness(6,4,6,4),IsEnabled=false,ToolTip="例如 http://127.0.0.1:7890"};
        proxyModeBox.SelectionChanged+=delegate{proxyUrlBox.IsEnabled=proxyModeBox.SelectedIndex==2;};
        Grid.SetColumn(proxyModeBox,0);proxyGrid.Children.Add(proxyModeBox);
        Grid.SetColumn(proxyUrlBox,2);proxyGrid.Children.Add(proxyUrlBox);
        advPanel.Children.Add(new TextBlock{Text="网络代理",Foreground=new SolidColorBrush(Color.FromRgb(75,83,96)),FontSize=12,Margin=new Thickness(0,0,0,3)});
        advPanel.Children.Add(proxyGrid);

        advPanel.Children.Add(new TextBlock{Text="自定义 HTTP Headers（每行 Name: Value，如 Azure 的 api-key: xxx）",Foreground=new SolidColorBrush(Color.FromRgb(75,83,96)),FontSize=12,Margin=new Thickness(0,2,0,3)});
        var headersBox=new TextBox{AcceptsReturn=true,Height=58,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Padding=new Thickness(6,4,6,4),FontFamily=new FontFamily("Consolas"),FontSize=12};
        advPanel.Children.Add(headersBox);

        var expander=new Expander{
            Header="高级兼容设置（代理 / 自定义 Header / 非 HTTPS / Ollama 自启）",
            Content=advPanel,Margin=new Thickness(0,10,0,6),FontSize=12.5
        };
        left.Children.Add(expander);

        var infoText=new TextBlock{
            Text="支持直接保存配置；「测试连接」与「测试识图」按需手动触发（云端可能计费）。",
            Foreground=new SolidColorBrush(Color.FromRgb(95,103,115)),TextWrapping=TextWrapping.Wrap,
            FontSize=12,Margin=new Thickness(0,6,0,10),MinHeight=32
        };
        left.Children.Add(infoText);

        // Decoupled action buttons: Test Vision | Test Chat | Save Directly
        var btnBar=new Grid();
        btnBar.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star)});
        btnBar.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(8)});
        btnBar.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star)});
        btnBar.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(8)});
        btnBar.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1.25,GridUnitType.Star)});
        var visionBtn=DialogButton("测试识图");
        var testBtn=DialogButton("测试连接");
        var saveBtn=DialogButton("保存配置",true);
        Grid.SetColumn(visionBtn,0);btnBar.Children.Add(visionBtn);
        Grid.SetColumn(testBtn,2);btnBar.Children.Add(testBtn);
        Grid.SetColumn(saveBtn,4);btnBar.Children.Add(saveBtn);
        left.Children.Add(btnBar);

        var chooser=new ModelPicker(modelBox);
        Grid.SetColumn(chooser,2);root.Children.Add(chooser);
        win.Content=root;

        bool applying=false;
        int revision=0,inspectId=0;
        var stop=new CancellationTokenSource();
        win.Closed+=delegate{stop.Cancel();};

        Func<string> selectedProxyMode=()=>proxyModeBox.SelectedIndex==1?"direct":proxyModeBox.SelectedIndex==2?"custom":"";
        Func<Endpoint> buildEndpoint=()=>new Endpoint{
            Protocol=(protoBox.SelectedItem as string)??"OpenAI",
            Url=(urlBox.Text??"").Trim(),
            Key=(keyBox.Password??"").Trim(),
            Model=(modelBox.Text??"").Trim(),
            CustomHeaders=(headersBox.Text??"").Trim(),
            ProxyMode=selectedProxyMode(),
            ProxyUrl=(proxyUrlBox.Text??"").Trim(),
            AllowHttp=allowHttpCheck.IsChecked==true,
            AutoStartLocal=autoOllamaCheck.IsChecked==true,
            CloudRelay=relayCheck.IsChecked==true
        };

        Action inspectLocal=async delegate{
            int reqId=++inspectId;
            capText.Text="";
            if(String.IsNullOrWhiteSpace(modelBox.Text))return;
            var e=buildEndpoint();
            try{
                if(!e.LocalService){capText.Text="云端 · 能力以服务商实际支持为准";return;}
                var rootUri=e.BaseAddress();
                bool probeable=e.EffectiveProtocol=="Ollama"||(e.EffectiveProtocol=="OpenAI"&&rootUri.AbsolutePath.TrimEnd('/')=="/v1"&&rootUri.Port==1234);
                if(!probeable){capText.Text="本机/局域网 · 能力由本地引擎管理";return;}
                await Task.Delay(300);
                if(reqId!=inspectId||stop.IsCancellationRequested)return;
                using(var cts=CancellationTokenSource.CreateLinkedTokenSource(stop.Token)){
                    cts.CancelAfter(3500);
                    string caps=await e.DescribeLocal(cts.Token);
                    if(reqId==inspectId&&!stop.IsCancellationRequested)
                        capText.Text="本机 · "+(caps.Length>0?caps:"能力待测试");
                }
            }catch{
                if(reqId==inspectId&&!stop.IsCancellationRequested)capText.Text="能力待测试";
            }
        };

        Action syncRelayVisibility=()=>{
            Uri u;
            bool isLocalHost=Uri.TryCreate((urlBox.Text??"").Trim(),UriKind.Absolute,out u)&&Endpoint.IsPrivateOrLocalHost(u);
            relayCheck.Visibility=isLocalHost?Visibility.Visible:Visibility.Collapsed;
            if(!isLocalHost)relayCheck.IsChecked=false;
        };
        urlBox.TextChanged+=delegate{syncRelayVisibility();if(!applying)inspectLocal();};
        relayCheck.Checked+=delegate{if(!applying)inspectLocal();};
        relayCheck.Unchecked+=delegate{if(!applying)inspectLocal();};
        modelBox.AddHandler(System.Windows.Controls.Primitives.TextBoxBase.TextChangedEvent,new TextChangedEventHandler((s,ev)=>{if(!applying)inspectLocal();}));
        modelBox.SelectionChanged+=delegate{if(!applying)inspectLocal();};

        Action<string[]> fillModels=ids=>{
            string prev=(modelBox.Text??"").Trim();
            modelBox.Items.Clear();
            foreach(var id in ids)modelBox.Items.Add(id);
            modelBox.Text=prev.Length==0&&ids.Length>0?ids[0]:prev;
            chooser.Fill(ids);
            tipText.Text=ids.Length==0?"未发现模型，可手填":ids.Length+" 个模型";
            inspectLocal();
        };

        Action<bool> setBusy=busy=>{
            presetBox.IsEnabled=protoBox.IsEnabled=urlBox.IsEnabled=keyBox.IsEnabled=modelBox.IsEnabled=relayCheck.IsEnabled=!busy;
            scanBtn.IsEnabled=discoverBtn.IsEnabled=visionBtn.IsEnabled=testBtn.IsEnabled=saveBtn.IsEnabled=!busy;
            chooser.IsEnabled=!busy;
        };

        Action runScan=async delegate{
            int ticket=++revision;
            scanBtn.IsEnabled=discoverBtn.IsEnabled=false;
            tipText.Text="获取模型中…";
            try{
                var e=buildEndpoint();
                CheckKey(old,e);
                using(var cts=CancellationTokenSource.CreateLinkedTokenSource(stop.Token)){
                    cts.CancelAfter(TimeSpan.FromSeconds(15));
                    var rootUri=e.BaseAddress();
                    bool isStudio=e.EffectiveProtocol!="Ollama"&&!e.CloudRelay&&rootUri.IsLoopback&&(e.Protocol=="LM Studio"||e.Protocol=="LM Studio (Responses)"||rootUri.Port==1234);
                    if((e.EffectiveProtocol=="Ollama"||isStudio)&&e.AutoStartLocal)await OllamaRuntime.Ensure(rootUri,cts.Token,isStudio);
                    var ids=await e.ListModels(cts.Token);
                    if(ticket==revision&&!stop.IsCancellationRequested)fillModels(ids);
                }
            }catch(Exception ex){
                if(ticket==revision&&!stop.IsCancellationRequested)
                    tipText.Text=ex is ApplicationException?ex.Message:"无法拉取列表，可直接手填模型 ID";
            }finally{
                if(ticket==revision&&!stop.IsCancellationRequested)scanBtn.IsEnabled=discoverBtn.IsEnabled=true;
            }
        };

        Action runDiscover=async delegate{
            int ticket=++revision;
            scanBtn.IsEnabled=discoverBtn.IsEnabled=false;
            tipText.Text="扫描本机推理引擎…";
            try{
                var found=await Endpoint.DiscoverLocalEngines(stop.Token);
                if(ticket!=revision||stop.IsCancellationRequested)return;
                if(found.Length==0){
                    tipText.Text="未检测到本机运行中的引擎，可手动填地址或选云端";
                    return;
                }
                var first=found[0];
                applying=true;
                try{
                    protoBox.SelectedItem=first.Protocol;
                    urlBox.Text=first.Url;
                }finally{applying=false;}
                fillModels(first.Models);
                var names=new List<string>();
                foreach(var d in found)names.Add(d.Name+"("+d.Models.Length+")");
                tipText.Text="发现："+String.Join(" · ",names);
            }catch{
                if(ticket==revision&&!stop.IsCancellationRequested)tipText.Text="本机扫描未发现服务";
            }finally{
                if(ticket==revision&&!stop.IsCancellationRequested)scanBtn.IsEnabled=discoverBtn.IsEnabled=true;
            }
        };

        presetBox.SelectionChanged+=delegate{
            if(applying||presetBox.SelectedIndex<0)return;
            var p=Endpoint.Presets[presetBox.SelectedIndex];
            applying=true;
            try{
                protoBox.SelectedItem=p.Protocol;
                urlBox.Text=p.DefaultUrl;
                relayCheck.IsChecked=false;
                syncRelayVisibility();
                keyBox.Clear();modelBox.Text="";modelBox.Items.Clear();chooser.Reset();
                infoText.Text=p.Hint+"（可直接保存或点「获取模型」/「测试连接」）";
                tipText.Text="";capText.Text="";
            }finally{applying=false;}
            if(p.IsLocal&&win.IsLoaded)runScan();
        };

        scanBtn.Click+=delegate{runScan();};
        discoverBtn.Click+=delegate{runDiscover();};

        Action<bool> runTest=async isVision=>{
            try{
                var e=buildEndpoint();
                CheckKey(old,e);
                e.Address();
                Endpoint.ParseCustomHeaders(e.CustomHeaders);
                setBusy(true);
                infoText.Text=isVision?"正在测试识图能力…":"正在发送测试请求…";
                using(var cts=CancellationTokenSource.CreateLinkedTokenSource(stop.Token)){
                    cts.CancelAfter(TimeSpan.FromSeconds(60));
                    if(isVision){
                        bool ok=await TestVision(e,cts.Token);
                        if(!stop.IsCancellationRequested)
                            infoText.Text=ok?"识图测试通过 · 正确识别了随机数字":"模型未能正确读出测试图数字，请确认模型支持视觉输入。";
                    }else{
                        await e.Send("Reply OK.",new List<object>{new ChatMessage{role="user",content="ping"}},16,"off",delegate{},cts.Token);
                        if(!stop.IsCancellationRequested)
                            infoText.Text="连接测试通过（输入 "+e.Input+" / 输出 "+e.Output+" tokens）。点击「保存配置」生效。";
                    }
                }
            }catch(Exception ex){
                if(!stop.IsCancellationRequested)
                    infoText.Text=ex is ApplicationException?ex.Message:"连接失败："+ex.Message;
            }finally{
                if(!stop.IsCancellationRequested)setBusy(false);
            }
        };
        testBtn.Click+=delegate{runTest(false);};
        visionBtn.Click+=delegate{runTest(true);};

        saveBtn.Click+=delegate{
            try{
                var e=buildEndpoint();
                CheckKey(old,e);
                e.Address();
                Endpoint.ParseCustomHeaders(e.CustomHeaders);
                if(cloud.HasValue&&e.LocalService==cloud.Value)
                    throw new ApplicationException(cloud.Value?"请填写云端地址，或勾选「本机/局域网代理转发至云端」。":"请使用本机/局域网地址并选择本地模型。");
                e.Models=chooser.Selected(e.Model);
                e.Label=chooser.ProviderName;
                StoreProfile(e,old);
                win.DialogResult=true;
            }catch(Exception ex){
                infoText.Text=ex is ApplicationException?ex.Message:"保存失败："+ex.Message;
            }
        };

        // Populate initial state
        applying=true;
        try{
            if(old!=null){
                protoBox.SelectedItem=old.EffectiveProtocol;
                urlBox.Text=old.Url??"";
                keyBox.Password=old.Key??"";
                modelBox.Text=old.Preferred??old.Model??"";
                headersBox.Text=old.CustomHeaders??"";
                allowHttpCheck.IsChecked=old.AllowHttp;
                autoOllamaCheck.IsChecked=old.AutoStartLocal;
                relayCheck.IsChecked=old.CloudRelay;
                syncRelayVisibility();
                proxyModeBox.SelectedIndex=old.ProxyMode=="direct"?1:old.ProxyMode=="custom"?2:0;
                proxyUrlBox.Text=old.ProxyUrl??"";
                if(!String.IsNullOrWhiteSpace(old.CustomHeaders)||!String.IsNullOrWhiteSpace(old.ProxyMode)||old.AllowHttp||old.AutoStartLocal)
                    expander.IsExpanded=true;
                chooser.Restore(old);
            }else{
                int defaultIdx=0;
                if(cloud==true){
                    for(int i=0;i<Endpoint.Presets.Length;i++)if(!Endpoint.Presets[i].IsLocal){defaultIdx=i;break;}
                }
                presetBox.SelectedIndex=defaultIdx;
                protoBox.SelectedItem=Endpoint.Presets[defaultIdx].Protocol;
                urlBox.Text=Endpoint.Presets[defaultIdx].DefaultUrl;
                syncRelayVisibility();
            }
        }finally{applying=false;}

        win.Loaded+=delegate{
            if(old==null){if(cloud!=true)runDiscover();}
            else if(old.LocalService)runScan();
            inspectLocal();
        };
        return win.ShowDialog()==true;
    }
}
