using System;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Windows.Forms;
class Installer {
    [STAThread] static int Main(string[] args){
        var dir=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Programs","FloatingPoint");
        bool test=args.Length==1&&args[0]=="--verify";
        if(test)dir=Path.Combine(Path.GetTempPath(),"FloatInstall-"+Guid.NewGuid().ToString("N"));
        else if(MessageBox.Show("安装浮点到当前账户并创建桌面快捷方式？\n请先退出已运行的通用版。","浮点",MessageBoxButtons.OKCancel)!=DialogResult.OK)return 1;
        try{
            using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("app.zip"))
            using(var zip=new ZipArchive(stream,ZipArchiveMode.Read)){
                foreach(var file in zip.Entries){
                    string dst=Path.GetFullPath(Path.Combine(dir,file.FullName));
                    if(!dst.StartsWith(dir+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))throw new IOException();
                    if(file.Name.Length==0)continue;
                    Directory.CreateDirectory(Path.GetDirectoryName(dst));
                    file.ExtractToFile(dst,true);
                }
            }
            string app=Path.Combine(dir,"浮点.exe");
            if(!File.Exists(app)||!File.Exists(Path.Combine(dir,"native","WebView2Loader.dll")))throw new IOException();
            if(test){Directory.Delete(dir,true);return 0;}
            dynamic shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
            dynamic link=shell.CreateShortcut(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),"浮点 · 通用版.lnk"));
            link.TargetPath=app;link.WorkingDirectory=dir;link.Save();
            if(MessageBox.Show("安装完成，立即打开？","浮点",MessageBoxButtons.YesNo)==DialogResult.Yes)System.Diagnostics.Process.Start(app);
            return 0;
        }catch(Exception ex){if(!test)MessageBox.Show(ex.Message,"安装失败");return 2;}
    }
}
