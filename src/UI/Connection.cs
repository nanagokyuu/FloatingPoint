using System;
using System.IO;
using System.Text;
using System.Windows.Forms;
using System.Drawing;
using System.Security.Cryptography;
using System.Web.Script.Serialization;
using System.Threading;
using System.Collections.Generic;

static class Connection {
    static string FileName {get{return Path.Combine(Endpoint.Root,"connection.bin");}}
    static readonly JavaScriptSerializer json=new JavaScriptSerializer();
    public static bool Start(){
        try{
            var e=json.Deserialize<Endpoint>(Encoding.UTF8.GetString(ProtectedData.Unprotect(File.ReadAllBytes(FileName),null,DataProtectionScope.CurrentUser)));
            e.Address();Endpoint.Active=e;return true;
        }catch{return Edit();}
    }
    public static bool Edit(){
        using(var f=new Form{Text="浮点   /   模型连接",Font=new Font("Microsoft YaHei UI",10),BackColor=Color.White,
            StartPosition=FormStartPosition.CenterScreen,FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,MinimizeBox=false,TopMost=true}){
            f.ClientSize=new Size(454,482);
            f.HandleCreated+=delegate{Privacy.Hide(f.Handle);};
            var old=Endpoint.Active;
            var title=new Label{Text="连接你的模型",Font=new Font(f.Font.FontFamily,17,FontStyle.Bold),AutoSize=true,Left=24,Top=20};
            f.Controls.Add(title);
            var proto=new ComboBox{DropDownStyle=ComboBoxStyle.DropDownList};
            proto.Items.AddRange(new[]{"OpenAI","Anthropic","Gemini","Ollama"});
            var url=new TextBox();var key=new TextBox{UseSystemPasswordChar=true};var model=new TextBox();
            var fields=new Control[]{proto,url,key,model};
            var names=new[]{"接口协议","API URL","API Key","模型 ID"};
            for(int i=0;i<4;i++){
                f.Controls.Add(new Label{Text=names[i],AutoSize=true,Left=26,Top=70+i*64});
                fields[i].SetBounds(28,94+i*64,398,30);f.Controls.Add(fields[i]);
            }
            proto.SelectedIndexChanged+=delegate{
                url.Text=new[]{"https://api.openai.com/v1","https://api.anthropic.com/v1","https://generativelanguage.googleapis.com/v1beta","http://127.0.0.1:11434/api"}[proto.SelectedIndex];
                key.Clear();model.Clear();
            };
            proto.SelectedItem=old==null?"OpenAI":old.Protocol;
            if(old!=null){url.Text=old.Url;key.Text=old.Key;model.Text=old.Model;}
            var verify=new CheckBox{Text="允许在本机编译运行 AI 生成的代码（有风险）",AutoSize=true,Left=28,Top=328,Checked=old!=null&&old.TestCode};
            var info=new Label{Text="测试会发送一条简短请求，可能产生费用。",Left=25,Top=364,Width=404,Height=46,ForeColor=Color.DimGray};
            var go=new Button{Text="测试并保存",Left=28,Top=418,Width=398,Height=42,FlatStyle=FlatStyle.Flat,BackColor=Color.FromArgb(36,42,54),ForeColor=Color.White};
            f.Controls.AddRange(new Control[]{verify,info,go});
            var stop=new CancellationTokenSource();
            f.FormClosing+=delegate{stop.Cancel();};
            go.Click+=async delegate{
                var e=new Endpoint{Protocol=proto.Text,Url=url.Text.Trim(),Key=key.Text.Trim(),Model=model.Text.Trim(),TestCode=verify.Checked};
                try{
                    if(old!=null&&e.Key!=""&&old.Key==e.Key&&old.Address().Authority!=e.Address().Authority)
                        throw new ApplicationException("地址已更换，请更换密钥或先清空密钥。");
                    foreach(var c in fields)c.Enabled=false;
                    verify.Enabled=go.Enabled=false;info.Text="连接中…";
                    using(var cts=CancellationTokenSource.CreateLinkedTokenSource(stop.Token)){
                        cts.CancelAfter(TimeSpan.FromSeconds(60));
                        await e.Send("Reply OK.",new List<object>{new{role="user",content="ping"}},16,"auto",delegate{},cts.Token);
                    }
                    if(stop.IsCancellationRequested)return;
                    Directory.CreateDirectory(Endpoint.Root);
                    var tmp=FileName+".tmp";
                    File.WriteAllBytes(tmp,ProtectedData.Protect(Encoding.UTF8.GetBytes(json.Serialize(e)),null,DataProtectionScope.CurrentUser));
                    if(File.Exists(FileName))File.Replace(tmp,FileName,null);else File.Move(tmp,FileName);
                    Endpoint.Active=e;f.DialogResult=DialogResult.OK;
                }catch(Exception ex){
                    if(stop.IsCancellationRequested)return;
                    info.Text=ex is ApplicationException?ex.Message:"连接或保存失败，请检查网络和配置。";
                    foreach(var c in fields)c.Enabled=true;
                    verify.Enabled=go.Enabled=true;
                }
            };
            f.AcceptButton=go;
            return f.ShowDialog()==DialogResult.OK;
        }
    }
}
