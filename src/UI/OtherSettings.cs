using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

partial class WinHelper {
    static bool SkipLaunch(string dir){return Bootstrap.SkipLaunch(dir);}
    string CodeVerifyFile { get { return Path.Combine(folder,"code-verify.txt"); } }
    void LoadCodeVerifySetting(){
        try{
            LocalChat.CodeVerifyEnabled=File.Exists(CodeVerifyFile)&&File.ReadAllText(CodeVerifyFile).Trim()=="1";
        }catch{LocalChat.CodeVerifyEnabled=false;}
    }
    bool SaveCodeVerifySetting(bool enable){
        try{
            Directory.CreateDirectory(folder);
            AtomicFile.WriteText(CodeVerifyFile,enable?"1":"0");
            LocalChat.CodeVerifyEnabled=enable;
            return true;
        }catch{return false;}
    }
    bool SaveLaunchChoice(bool skip){
        try{
            Directory.CreateDirectory(folder);
            AtomicFile.WriteText(Path.Combine(folder,"skip-launch.txt"),skip?"1":"0");
            return true;
        }catch(IOException){}catch(UnauthorizedAccessException){}
        return false;
    }
    Border ToggleRow(string title,Func<bool> get,Func<bool,bool> set,TextBlock warning,string tip=null){
        bool value=get();
        var rail=new Border{Width=34,Height=20,CornerRadius=new CornerRadius(10),BorderThickness=new Thickness(1),BorderBrush=controlInk};
        var knob=new Border{Width=12,Height=12,Margin=new Thickness(3),CornerRadius=new CornerRadius(6)};
        rail.Child=knob;
        Action paint=()=>{
            rail.Background=value?controlInk:Brushes.Transparent;
            knob.Background=value?(Light(controlInk.Color)?Brushes.Black:Brushes.White):controlInk;
            knob.HorizontalAlignment=value?HorizontalAlignment.Right:HorizontalAlignment.Left;
            System.Windows.Automation.AutomationProperties.SetName(rail,value?"已开启":"已关闭");
        };
        var toggle=Button(title,()=>{
            if(!set(!value))return;
            warning.Text="";value=!value;paint();
        });
        toggle.Height=35;toggle.Padding=new Thickness(8,0,8,0);
        toggle.Child=Row(rail,Label(title,12.5));
        if(!String.IsNullOrEmpty(tip))toggle.ToolTip=tip;
        paint();
        return toggle;
    }
    void OtherPage(){
        var page=ToolboxPage("其他");
        var items=new StackPanel();
        var warning=Label("",11.5);warning.Margin=new Thickness(8,2,4,2);
        if(!AppPaths.IsSameShellUser()){
            var iso=Label("当前为异账户 UAC 提权，数据保存在管理员账户目录。",11);
            iso.Opacity=.82;iso.Margin=new Thickness(8,0,6,4);
            items.Children.Add(iso);
        }
        items.Children.Add(ToolboxItem("模型管理","M9,1 L17,5 L9,9 L1,5 Z M1,9 L9,13 L17,9 M1,13 L9,17 L17,13","›",ManageProviders));
        items.Children.Add(ToolboxItem("快捷键","M2,3 H16 Q18,3 18,5 V13 Q18,15 16,15 H2 Q0,15 0,13 V5 Q0,3 2,3 Z M4,7 h.2 M9,7 h.2 M14,7 h.2 M5,11 H13","›",ShortcutsPage));
        items.Children.Add(ToggleRow("标准焦点输入",()=>standardInput,v=>{
            bool ok=SaveInputMode(v);
            if(!ok)warning.Text="输入模式保存失败";
            return ok;
        },warning,"开启后切换为常规可激活窗口，原生兼容系统输入法与反作弊环境"));
        items.Children.Add(ToggleRow("开机免 UAC 自启",StartupTask.IsEnabled,v=>{
            string err;
            bool ok=StartupTask.SetEnabled(v,out err);
            if(!ok)warning.Text=err??"开机自启设置失败";
            return ok;
        },warning,"通过 Windows 计划任务免 UAC 自启（需安装至 Program Files）"));
        items.Children.Add(ToggleRow("代码自动验证",()=>LocalChat.CodeVerifyEnabled,v=>{
            bool ok=SaveCodeVerifySetting(v);
            if(!ok)warning.Text="设置保存失败";
            return ok;
        },warning,"默认关闭；开启后会在低完整性沙箱中编译运行 AI 生成代码"));
        items.Children.Add(ToggleRow("跳过开场动画",()=>SkipLaunch(folder),v=>{
            bool ok=SaveLaunchChoice(v);
            if(!ok)warning.Text="设置保存失败";
            return ok;
        },warning));
        items.Children.Add(ToolboxItem("运行日志","M3,2 H15 Q16,2 16,3 V15 Q16,16 15,16 H3 Q2,16 2,15 V3 Q2,2 3,2 Z M5,6 H13 M5,9.5 H13 M5,13 H10","›",RunLogsPage));
        var legacy=AppPaths.FindLegacyDataDirs();
        if(legacy.Length>0){
            items.Children.Add(ToolboxItem("导入旧版数据","M9,2 V12 M5,8 L9,12 L13,8 M3,14 H15","›",()=>{
                int total=0;
                foreach(string d in legacy)total+=AppPaths.ImportLegacyData(d);
                model=Connection.LoadDefault();
                warning.Text=total>0?"已导入 "+total+" 项旧版文件":"旧版数据已同步或无需重复导入";
            }));
        }
        items.Children.Add(warning);
        // Wrap in ScrollViewer so items never clip inside the compact 270px toolbox shell.
        page.Children.Add(new ScrollViewer{
            Content=items,MaxHeight=196,
            VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,
            Focusable=false
        });
        ShowMenuPage(page);
    }
    void RunLogsPage(){
        var page=ToolboxPage("运行日志",OtherPage);
        var items=RunLog.Recent();
        var list=new StackPanel();
        if(items.Count==0){
            list.Children.Add(Label("暂无运行日志",12));
        }else{
            var clear=Button("清空日志",()=>{RunLog.Clear();RunLogsPage();});
            clear.Height=26;clear.HorizontalAlignment=HorizontalAlignment.Right;clear.Margin=new Thickness(0,0,2,4);
            ((TextBlock)clear.Child).FontSize=12;
            page.Children.Add(clear);
            foreach(var item in items){
                var currentItem=item;
                string badge=String.IsNullOrEmpty(item.state)?"":" ["+item.state+"]";
                var b=Button("",()=>LogDetailPage(currentItem));
                b.Height=42;b.Padding=new Thickness(6,2,6,2);
                var stack=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
                var line1=Label(item.title+badge,12,Ink,true);
                line1.TextWrapping=TextWrapping.NoWrap;line1.TextTrimming=TextTrimming.CharacterEllipsis;
                var line2=Label(item.stamp+"  #"+item.key.Substring(0,8),11,"#555555");
                stack.Children.Add(line1);stack.Children.Add(line2);
                b.Child=new Border{Child=stack,BorderThickness=new Thickness(0,0,0,1),BorderBrush=Hairline};
                list.Children.Add(b);
            }
        }
        page.Children.Add(new ScrollViewer{Content=list,MaxHeight=185,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,Focusable=false});
        ShowMenuPage(page);
    }
    void LogDetailPage(RunLog.Item item){
        var page=ToolboxPage("日志详情",RunLogsPage);
        var stack=new StackPanel();
        try{
            foreach(var row in RunLog.Read(item)){
                var t=Label(row,11.5);
                t.Margin=new Thickness(2,2,2,6);
                stack.Children.Add(new Border{Child=t,BorderThickness=new Thickness(0,0,0,1),BorderBrush=Hairline});
            }
        }catch{stack.Children.Add(Label("无法读取日志内容",12));}
        page.Children.Add(new ScrollViewer{Content=stack,MaxHeight=195,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,Focusable=false});
        ShowMenuPage(page);
    }
}
