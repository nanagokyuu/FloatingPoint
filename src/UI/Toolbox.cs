using System;

using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;

using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Threading;
using Screen = System.Windows.Forms.Screen;
using CursorPos = System.Windows.Forms.Cursor;
using Path = System.IO.Path;

partial class WinHelper {
    StackPanel toolboxHome;
    StackPanel ToolboxPage(string title=null,Action back=null){
        menu=true;
        var root=new StackPanel();
        if(title==null){
            var top=new DockPanel{Margin=new Thickness(0,0,0,3)};
            var dismiss=IconButton("close","关闭菜单",HidePanel);
            dismiss.Width=dismiss.Height=25;dismiss.HorizontalAlignment=HorizontalAlignment.Right;
            Add(top,dismiss,Dock.Right);top.Children.Add(VisibilityBar());root.Children.Add(top);
            return root;
        }
        var bar=new DockPanel{Height=30,Margin=new Thickness(0,0,0,5)};
        var close=IconButton("close","关闭菜单",HidePanel);close.Width=close.Height=25;
        Add(bar,close,Dock.Right);
        Add(bar,IconButton("back","返回",back??new Action(Menu)),Dock.Left);
        var caption=Label(title,14,Ink,true);caption.Margin=new Thickness(2,0,0,0);
        bar.Children.Add(caption);
        root.Children.Add(new Border{Child=bar,BorderThickness=new Thickness(0,0,0,1),BorderBrush=Hairline,Margin=new Thickness(0,0,0,6)});
        return root;
    }
    Border ToolboxItem(string name,string icon,string hint,Action run){
        var b=Button("",run);
        b.Height=String.IsNullOrEmpty(hint)?36:35;b.Padding=new Thickness(9,0,9,0);
        var line=new DockPanel();
        var glyph=new System.Windows.Shapes.Path{Data=Geometry.Parse(icon),Stroke=SystemInk,StrokeThickness=1.45,
            StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round,StrokeLineJoin=PenLineJoin.Round,
            VerticalAlignment=VerticalAlignment.Center,HorizontalAlignment=HorizontalAlignment.Center};
        bool footer=String.IsNullOrEmpty(hint);
        Add(line,new Border{Width=20,Child=glyph,Margin=new Thickness(0,0,footer?5:10,0)},Dock.Left);
        if(footer)line.HorizontalAlignment=HorizontalAlignment.Center;
        else{
            var right=Label(hint,hint=="›"?17:11);right.Opacity=.80;Add(line,right,Dock.Right);
        }
        var caption=Label(name,13,Ink,!footer);Emphasize(b,caption);line.Children.Add(caption);b.Child=line;
        System.Windows.Automation.AutomationProperties.SetName(b,name);return b;
    }
    Border ChatMenuItem(){
        return ToolboxItem("聊天","M4,2 H14 Q17,2 17,5 V10 Q17,13 14,13 H8 L3,16 V13 Q1,12.5 1,10 V5 Q1,2 4,2 Z M5,6 H13 M5,9 H10",ShortcutHint(HotkeyId),Bring);
    }
    void Menu(){
        StopPlayback();
        var root=ToolboxPage();toolboxHome=root;
        root.Children.Add(ChatMenuItem());
        root.Children.Add(ToolboxItem("外观","M1,3 H6 M10,3 H17 M1,9 H11 M15,9 H17 M1,15 H3 M7,15 H17 M6,1 H10 V5 H6 Z M11,7 H15 V11 H11 Z M3,13 H7 V17 H3 Z","›",AppearancePage));
        root.Children.Add(ToolboxItem("工具","M1,1 H7 V7 H1 Z M11,1 H17 V7 H11 Z M1,11 H7 V17 H1 Z M11,14 H17 M14,11 V17","›",ToolsPage));
        root.Children.Add(ToolboxItem("其他","M2,9 A7,7 0 1 1 16,9 A7,7 0 1 1 2,9 Z M5.5,9 h.2 M9,9 h.2 M12.5,9 h.2","›",OtherPage));
        var footer=new System.Windows.Controls.Primitives.UniformGrid{Rows=1};
        footer.Children.Add(ToolboxItem("收起","M9,1.5 V11 M5,7 L9,11 L13,7 M2,11 V14 Q2,16 4,16 H14 Q16,16 16,14 V11","",MinimizeToTray));
        footer.Children.Add(ToolboxItem("退出","M9,1 V8 M5,3.5 A7,7 0 1 0 13,3.5","",ExitApp));
        root.Children.Add(new Border{Child=footer,Margin=new Thickness(0,5,0,0),Padding=new Thickness(0,3,0,0),BorderThickness=new Thickness(0,1,0,0),BorderBrush=Hairline});
        ShowMenuPage(root);
    }
    void ToolsPage(){
        var root=ToolboxPage("工具");
        root.Children.Add(ChatMenuItem());
        root.Children.Add(ToolboxItem("录音","M1,7 V11 M5,3 V15 M9,1 V17 M13,4 V14 M17,7 V11","›",ToolRecordings));
        root.Children.Add(ToolboxItem("模拟打字","M3,3 H15 Q17,3 17,5 V13 Q17,15 15,15 H3 Q1,15 1,13 V5 Q1,3 3,3 Z M4,7 h.2 M7,7 h.2 M10,7 h.2 M13,7 h.2 M5,11 H13",ShortcutHint(TypeToggle),TypingPage));
        root.Children.Add(ToolboxItem("手动截图",paths["capture"],ShortcutHint(ClipRedraw),()=>{HidePanel();ClipCommand(ClipRedraw);}));
        root.Children.Add(ToolboxItem("居中框选","M2,3 H16 V15 H2 Z M9,1 V6 M9,12 V17 M0,9 H5 M13,9 H18",ShortcutHint(ClipNow),()=>{HidePanel();ClipCommand(ClipNow);}));
        ShowMenuPage(root);
    }
    void AppearancePage(){
        var root=ToolboxPage("外观");
        var row=new System.Windows.Controls.Primitives.UniformGrid{Rows=1,Margin=new Thickness(-2,0,-2,6)};
        for(int i=0;i<sizes.Length;i++){
            int n=i;
            var b=Button(new[]{"迷你","小","中","大"}[n],()=>{
                pet.Left+=pet.Width/2-(DotBase*sizes[n])/2;
                pet.Top+=pet.Height/2-(DotBase*sizes[n])/2;
                size=n;pet.Width=DotBase*sizes[n];pet.Height=DotBase*sizes[n];
                dot.Width=DotMarkBase*sizes[n];dot.Height=DotMarkBase*sizes[n];SetDotTint(dot);Clamp();Save();AppearancePage();
            },size==i);
            b.Margin=new Thickness(2,0,2,0);row.Children.Add(b);
        }
        root.Children.Add(row);
        root.Children.Add(ColorRow("小点",DotPalette,0));
        root.Children.Add(ColorRow("聊天框",GlassPalette,1));
        root.Children.Add(ColorRow("系统文字",TextPalette,2));
        root.Children.Add(ColorRow("聊天文字",TextPalette,3));
        ShowMenuPage(root);
    }
}
