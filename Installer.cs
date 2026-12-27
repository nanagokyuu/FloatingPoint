using System;
using System.IO;
using System.Collections.Generic;
using System.Threading;
using System.IO.Compression;
using System.Reflection;
using System.Windows.Forms;
class Installer {
    [STAThread] static int Main(string[] args){
        var dir=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Programs","FloatingPoint");
        bool test=args.Length==1&&args[0]=="--verify";
        if(test)dir=Path.Combine(Path.GetTempPath(),"FloatInstall-"+Guid.NewGuid().ToString("N"));
        else if(MessageBox.Show("安装浮点到当前账户并创建桌面快捷方式？\n请先退出已运行的通用版。","浮点",MessageBoxButtons.OKCancel)!=DialogResult.OK)return 1;
        var pending=new Dictionary<string,string>();
        var backups=new List<string>();
        var undo=new Stack<Action>();
        bool installed=false;
        try{
            using(var guard=new Mutex(false,@"Local\WinHelper.Public01.Panel")){
                bool owned=test;
                if(!test){
                    try{owned=guard.WaitOne(0);}catch(AbandonedMutexException){owned=true;}
                    if(!owned)throw new IOException("请保存工作并从托盘退出正在运行的浮点通用版。");
                }
                try{
                    using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("app.zip"))
                    using(var zip=new ZipArchive(stream,ZipArchiveMode.Read)){
                        foreach(var file in zip.Entries){
                            var dst=Path.GetFullPath(Path.Combine(dir,file.FullName));
                            if(!dst.StartsWith(dir+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))throw new InvalidDataException();
                            if(file.Name.Length==0)continue;
                            Directory.CreateDirectory(Path.GetDirectoryName(dst));
                            var tmp=dst+"."+Guid.NewGuid().ToString("N")+".new";
                            pending.Add(dst,tmp);
                            file.ExtractToFile(tmp,false);
                            if(new FileInfo(tmp).Length!=file.Length)throw new InvalidDataException(file.Name);
                        }
                    }
                    foreach(string name in new[]{"浮点.exe","native/WebView2Loader.dll","native/Pinyin/rime.dll"}){
                        string file=Path.GetFullPath(Path.Combine(dir,name));
                        if(!pending.ContainsKey(file)||new FileInfo(pending[file]).Length<1024)throw new InvalidDataException(name);
                    }
                    if(test)File.WriteAllText(Path.Combine(dir,"浮点.exe"),"older build");
                    try{
                        foreach(var pair in pending){
                            string target=pair.Key;
                            if(File.Exists(target)){
                                string prior=pair.Value+".old";
                                File.Replace(pair.Value,target,prior);
                                backups.Add(prior);
                                undo.Push(()=>File.Replace(prior,target,null));
                            }else{
                                File.Move(pair.Value,target);
                                undo.Push(()=>File.Delete(target));
                            }
                        }
                        installed=true;
                    }catch{
                        while(undo.Count>0)undo.Pop()();
                        throw;
                    }
                }finally{if(!test)guard.ReleaseMutex();}
            }
            string app=Path.Combine(dir,"浮点.exe");
            if(test)return new FileInfo(app).Length>1024&&backups.Count>0?0:3;
            dynamic shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
            foreach(var folder in new[]{Environment.SpecialFolder.DesktopDirectory,Environment.SpecialFolder.Programs}){
                dynamic link=shell.CreateShortcut(Path.Combine(Environment.GetFolderPath(folder),"浮点 · 通用版.lnk"));
                link.TargetPath=app;link.WorkingDirectory=dir;link.Save();
            }
            if(MessageBox.Show("安装完成，立即打开？","浮点",MessageBoxButtons.YesNo)==DialogResult.Yes)System.Diagnostics.Process.Start(app);
            return 0;
        }catch(Exception ex){if(!test)MessageBox.Show(ex.Message,"安装失败");return 2;}
        finally{
            foreach(var tmp in pending.Values)try{File.Delete(tmp);}catch(IOException){}
            if(installed)foreach(var prior in backups)try{File.Delete(prior);}catch(IOException){}
            if(test&&Directory.Exists(dir))Directory.Delete(dir,true);
        }
    }
}
