using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

partial class WinHelper {
    static bool SkipLaunch(string dir){return Bootstrap.SkipLaunch(dir);}
    bool SaveLaunchChoice(bool skip){
        try{
            Directory.CreateDirectory(folder);
            AtomicFile.WriteText(Path.Combine(folder,"skip-launch.txt"),skip?"1":"0");
            return true;
        }catch(IOException){}catch(UnauthorizedAccessException){}
        return false;
    }
    void OtherPage(){
        var page=ToolboxPage("其他");
        page.Children.Add(ToolboxItem("模型管理","M9,1 L17,5 L9,9 L1,5 Z M1,9 L9,13 L17,9 M1,13 L9,17 L17,13","›",ManageProviders));
        bool skip=SkipLaunch(folder);
        var rail=new Border{Width=36,Height=21,CornerRadius=new CornerRadius(11),BorderThickness=new Thickness(1),BorderBrush=controlInk};
        var knob=new Border{Width=13,Height=13,Margin=new Thickness(3),CornerRadius=new CornerRadius(7)};
        rail.Child=knob;
        var warning=Label("",12);warning.Margin=new Thickness(9,0,0,0);
        Action paint=()=>{
            rail.Background=skip?controlInk:Brushes.Transparent;
            knob.Background=skip?(Light(controlInk.Color)?Brushes.Black:Brushes.White):controlInk;
            knob.HorizontalAlignment=skip?HorizontalAlignment.Right:HorizontalAlignment.Left;
            System.Windows.Automation.AutomationProperties.SetName(rail,skip?"已开启":"已关闭");
        };
        var toggle=Button("跳过开场动画",()=>{
            if(!SaveLaunchChoice(!skip)){warning.Text="设置保存失败";return;}
            warning.Text="";skip=!skip;paint();
        });
        toggle.Height=42;toggle.Padding=new Thickness(8,0,8,0);
        toggle.Child=Row(rail,Label("跳过开场动画",13));
        paint();page.Children.Add(toggle);page.Children.Add(warning);
        var code=Button("本机代码验证",()=>{
            if(pending!=null){warning.Text="请等待回复结束";return;}
            var settings=Endpoint.Active;
            settings.TestCode=!settings.TestCode;
            try{Connection.Save(settings);}
            catch{settings.TestCode=!settings.TestCode;warning.Text="设置保存失败";return;}
            OtherPage();
        });
        code.ToolTip="允许在本机编译、运行模型生成的代码，有风险";
        code.Child=Row(Label("本机代码验证",13),Label(Endpoint.Active.TestCode?"开":"关",12,Ink,true));
        page.Children.Add(code);
        page.Children.Add(ToolboxItem("快捷键","M2,3 H16 Q18,3 18,5 V13 Q18,15 16,15 H2 Q0,15 0,13 V5 Q0,3 2,3 Z M4,7 h.2 M9,7 h.2 M14,7 h.2 M5,11 H13","›",ShortcutsPage));
        ShowMenuPage(page);
    }
}
