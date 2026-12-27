using System;
using System.IO;
using System.Text;
using System.Windows.Forms;
using System.Drawing;
using System.Security.Cryptography;
using System.Web.Script.Serialization;
using System.Threading;
using System.Collections.Generic;
using System.Threading.Tasks;

static class Connection {
    static string FileName {get{return Path.Combine(Endpoint.Root,"connection.bin");}}
    static readonly JavaScriptSerializer json=new JavaScriptSerializer();
    public static bool Start(){
        try{
            var e=json.Deserialize<Endpoint>(Encoding.UTF8.GetString(ProtectedData.Unprotect(File.ReadAllBytes(FileName),null,DataProtectionScope.CurrentUser)));
            e.Address();Endpoint.Active=e;return true;
        }catch{return Edit();}
    }
    internal static void Save(Endpoint e){
        Directory.CreateDirectory(Endpoint.Root);
        var tmp=FileName+".tmp";
        File.WriteAllBytes(tmp,ProtectedData.Protect(Encoding.UTF8.GetBytes(json.Serialize(e)),null,DataProtectionScope.CurrentUser));
        if(File.Exists(FileName))File.Replace(tmp,FileName,null);else File.Move(tmp,FileName);
    }
    internal static async Task<string[]> Probe(string name,CancellationToken token){
        try{return await new Endpoint{Protocol=name,Url=Endpoint.Defaults[name]}.ListModels(token);}
        catch{return new string[0];}
    }
    static void CheckKey(Endpoint old,Endpoint e){
        if(old!=null&&!String.IsNullOrEmpty(e.Key)&&old.Key==e.Key&&
           old.BaseAddress().GetLeftPart(UriPartial.Authority)!=e.BaseAddress().GetLeftPart(UriPartial.Authority))
            throw new ApplicationException("切换服务请先更换密钥");
    }
    public static bool Edit(){
        using(var f=new Form{Text="浮点   /   模型连接",Font=new Font("Microsoft YaHei UI",10),BackColor=Color.White,
            StartPosition=FormStartPosition.CenterScreen,FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,MinimizeBox=false,TopMost=true}){
            f.ClientSize=new Size(454,482);
            f.HandleCreated+=delegate{Privacy.Hide(f.Handle);};
            var old=Endpoint.Active;
            var title=new Label{Text="连接你的模型",Font=new Font(f.Font.FontFamily,17,FontStyle.Bold),AutoSize=true,Left=24,Top=20};
            f.Controls.Add(title);
            var proto=new ComboBox{Name="protocol",DropDownStyle=ComboBoxStyle.DropDownList};
            foreach(var name in Endpoint.Defaults.Keys)proto.Items.Add(name);
            var url=new TextBox();var key=new TextBox{UseSystemPasswordChar=true};var model=new ComboBox{Name="model",DropDownStyle=ComboBoxStyle.DropDown};
            var fields=new Control[]{proto,url,key,model};
            var names=new[]{"服务商 / 协议","API URL","API Key","模型 ID"};
            for(int i=0;i<4;i++){
                f.Controls.Add(new Label{Text=names[i],AutoSize=true,Left=26,Top=70+i*64});
                fields[i].SetBounds(28,94+i*64,398,30);f.Controls.Add(fields[i]);
            }
            var scan=new Button{Name="scan",Text="获取模型",Left=330,Top=284,Width=96,Height=30};
            model.Width=294;f.Controls.Add(scan);
            var tip=new Label{Left=111,Top=262,Width=316,Height=22,ForeColor=Color.DimGray,TextAlign=ContentAlignment.MiddleRight};
            f.Controls.Add(tip);
            int revision=0;
            bool applying=false;
            Action<string[]> fill=ids=>{
                string previous=model.Text;
                model.Items.Clear();model.Items.AddRange(ids);
                model.Text=previous.Length==0&&ids.Length>0?ids[0]:previous;
                tip.Text=ids.Length==0?"暂无模型，可手填":ids.Length+" 个模型";
            };
            Func<Endpoint> current=()=>new Endpoint{Protocol=proto.Text,Url=url.Text.Trim(),Key=key.Text.Trim(),Model=model.Text.Trim(),TestCode=old!=null&&old.TestCode};
            Action<bool> detect=async first=>{
                int ticket=++revision;
                scan.Enabled=false;tip.Text="检测中…";
                try{
                    using(var timeout=new CancellationTokenSource(first?3500:12000)){
                        if(first){
                            var both=await Task.WhenAll(Probe("Ollama",timeout.Token),Probe("LM Studio",timeout.Token));
                            if(f.IsDisposed||ticket!=revision)return;
                            if(both[0].Length==0&&both[1].Length>0){
                                if(model.Text.Length>0)return;
                                applying=true;proto.SelectedItem="LM Studio";applying=false;
                                fill(both[1]);
                            }else{
                                fill(both[0]);
                                tip.Text=both[0].Length==0?"未发现本机模型，可选云端":
                                    "Ollama "+both[0].Length+(both[1].Length>0?"   ·   LM Studio "+both[1].Length:" 个模型");
                            }
                        }else{
                            var e=current();CheckKey(old,e);
                            var ids=await e.ListModels(timeout.Token);
                            if(!f.IsDisposed&&ticket==revision)fill(ids);
                        }
                    }
                }catch(Exception ex){
                    if(!f.IsDisposed&&ticket==revision)tip.Text=ex is ApplicationException?ex.Message:"请检查服务或手填模型";
                }finally{if(!f.IsDisposed&&ticket==revision)scan.Enabled=true;}
            };
            scan.Click+=delegate{detect(false);};
            EventHandler changed=delegate{
                if(applying)return;
                revision++;scan.Enabled=true;tip.Text="";model.Items.Clear();
            };
            url.TextChanged+=changed;key.TextChanged+=changed;
            proto.SelectedIndexChanged+=delegate{
                if(!applying)revision++;
                url.Text=Endpoint.Defaults[proto.Text];
                key.Clear();model.Text="";model.Items.Clear();tip.Text="";scan.Enabled=true;
                if(!applying&&f.Visible&&(proto.Text=="Ollama"||proto.Text=="LM Studio"))detect(false);
            };
            proto.SelectedItem=old==null?"Ollama":old.Protocol;
            if(old!=null){url.Text=old.Url;key.Text=old.Key;model.Text=old.Model;}
            f.Shown+=delegate{
                if(old==null)detect(true);
                else if((proto.Text=="Ollama"||proto.Text=="LM Studio")&&old.BaseAddress().IsLoopback)detect(false);
            };
            var pack=new CheckBox{Text=SpeechPack.Installed?"离线转写已安装":"下载离线转写包  ·  1.63 GB（可选）",AutoSize=true,Left=28,Top=328,Enabled=!SpeechPack.Installed,Checked=SpeechPack.Installed};
            f.Controls.Add(pack);
            var info=new Label{Text="测试会发送一条简短请求，可能产生费用。",Left=25,Top=364,Width=404,Height=46,ForeColor=Color.DimGray};
            var go=new Button{Text="测试并保存",Left=28,Top=418,Width=398,Height=42,FlatStyle=FlatStyle.Flat,BackColor=Color.FromArgb(36,42,54),ForeColor=Color.White};
            f.Controls.AddRange(new Control[]{info,go});
            var stop=new CancellationTokenSource();
            f.FormClosing+=delegate{stop.Cancel();};
            go.Click+=async delegate{
                var e=current();
                try{
                    CheckKey(old,e);
                    revision++;scan.Enabled=false;tip.Text="";
                    foreach(var c in fields)c.Enabled=false;
                    go.Enabled=false;info.Text="连接中…";
                    using(var cts=CancellationTokenSource.CreateLinkedTokenSource(stop.Token)){
                        cts.CancelAfter(TimeSpan.FromSeconds(60));
                        await e.Send("Reply OK.",new List<object>{new{role="user",content="ping"}},16,"off",delegate{},cts.Token);
                    }
                    if(stop.IsCancellationRequested)return;
                    Save(e);
                    Endpoint.Active=e;
                    if(pack.Checked&&!SpeechPack.Installed)SpeechDownload.Show(true);
                    f.DialogResult=DialogResult.OK;
                }catch(Exception ex){
                    if(stop.IsCancellationRequested)return;
                    info.Text=ex is ApplicationException?ex.Message:"连接或保存失败，请检查网络和配置。";
                    foreach(var c in fields)c.Enabled=true;
                    go.Enabled=scan.Enabled=true;
                }
            };
            f.AcceptButton=go;
            return f.ShowDialog()==DialogResult.OK;
        }
    }
}
