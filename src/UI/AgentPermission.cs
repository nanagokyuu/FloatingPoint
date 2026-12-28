using System;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Input;

partial class WinHelper {
    bool fullAccess,confirmingAccess;
    Border decisionAllow,decisionDeny;
    long decisionId;
    Action<bool> answerDecision;
    Border AccessButton(){
        Border b=null;
        b=CompactButton(fullAccess?"完全访问":NativeAgent?"工作区":"询问",()=>OpenOptions(b,AccessMenu()),fullAccess);
        b.ToolTip=fullAccess?"完全访问 · 仅当前会话":NativeAgent?"工作区权限 · 越权请求需确认":"执行命令前询问";
        var row=(DockPanel)b.Child;
        var icon=new System.Windows.Shapes.Path{Data=Geometry.Parse(fullAccess?
            "M3,6 V4 A3,3 0 0 1 9,4 M2,6 H11 V14 H2 Z M6.5,9 V11":
            "M6.5,1 L12,3 V7 Q12,11 6.5,14 Q1,11 1,7 V3 Z M4,7 L6,9 L9,5.5"),
            Stroke=controlInk,StrokeThickness=1.3,StrokeLineJoin=PenLineJoin.Round,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,4,0)};
        DockPanel.SetDock(icon,Dock.Left);row.Children.Insert(0,icon);
        System.Windows.Automation.AutomationProperties.SetName(b,(string)b.ToolTip);
        return b;
    }
    Border AccessMenu(){
        var list=new StackPanel{Width=132};
        list.Children.Add(MenuChoice(NativeAgent?"工作区权限":"逐次确认",()=>ChooseAccess(false),!fullAccess));
        list.Children.Add(MenuChoice("完全访问",()=>ChooseAccess(true),fullAccess));
        return new Border{Child=list,Padding=new Thickness(6),CornerRadius=new CornerRadius(11),Background=paper,BorderThickness=new Thickness(1),BorderBrush=rim};
    }
    void ChooseAccess(bool enable){
        CloseCapacity();
        if(!AgentMode||pending!=null||enable==fullAccess)return;
        if(!enable){if(confirmingAccess)CloseDecision();SetAccess(false);return;}
        confirmingAccess=true;
        ShowDecision("开启完全访问？","仅当前 Agent 会话。Agent 可在工作区外读写文件、执行命令，命令输出会发给模型，不再逐次确认。新会话恢复默认权限。","确认开启","取消",allow=>{
            confirmingAccess=false;
            if(allow&&AgentMode&&pending==null)SetAccess(true);
        });
    }
    void SetAccess(bool value){
        DisconnectAgent();
        fullAccess=value;
        DrawSelectors();Refresh();
    }
    void CloseDecision(){
        decisionId++;confirmingAccess=false;
        if(agentPermission!=null){
            agentPermission.Visibility=Visibility.Collapsed;
            agentPermission.Child=null;
        }
        answerDecision=null;decisionAllow=decisionDeny=null;
    }
    void ShowDecision(string title,string details,string positive,string negative,Action<bool> finish){
        StopTyping();CloseCapacity();
        long id=++decisionId;
        var fg=Light(ChatInk.Color)?Colors.White:Color.FromRgb(34,37,42);
        var bg=Light(fg)?Color.FromRgb(38,40,43):Color.FromRgb(249,249,249);
        var ink=new SolidColorBrush(fg);
        var card=new Border{Padding=new Thickness(11,9,11,9),CornerRadius=new CornerRadius(14),BorderThickness=new Thickness(1),
            Background=new SolidColorBrush(bg),BorderBrush=ColorOf("#55777777"),VerticalAlignment=VerticalAlignment.Bottom};
        var body=new DockPanel();
        var heading=Label(title,13,Ink,true);heading.Foreground=ink;heading.Margin=new Thickness(1,0,1,5);
        Add(body,heading,Dock.Top);
        Action<bool> choose=answerDecision=allow=>{
            if(decisionId!=id)return;
            CloseDecision();finish(allow);
        };
        decisionAllow=Button(positive,()=>choose(true),true);
        decisionDeny=Button(negative,()=>choose(false));
        decisionAllow.Background=ink;
        ((TextBlock)decisionAllow.Child).Foreground=new SolidColorBrush(bg);
        ((TextBlock)decisionDeny.Child).Foreground=ink;
        decisionDeny.BorderBrush=ColorOf("#66808080");decisionDeny.BorderThickness=new Thickness(1);
        decisionDeny.Margin=new Thickness(7,0,0,0);decisionDeny.Width=66;
        decisionAllow.Height=decisionDeny.Height=30;
        var actions=Row(decisionDeny,decisionAllow);actions.Margin=new Thickness(0,7,0,0);
        Add(body,actions,Dock.Bottom);
        var text=Label(details,12);text.Foreground=ink;text.Opacity=.88;
        body.Children.Add(new ScrollViewer{Content=text,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,Focusable=false});
        card.Child=body;
        Action position=()=>{
            double height=Math.Max(140,chatPages.ActualHeight);
            double reserve=Math.Min(composer.ActualHeight+6,Math.Max(0,height-150));
            card.MaxHeight=Math.Min(268,height-reserve);
            card.Margin=new Thickness(0,0,0,reserve);
        };
        SizeChangedEventHandler sizeChanged=delegate{position();};
        card.Loaded+=delegate{chatPages.SizeChanged+=sizeChanged;composer.SizeChanged+=sizeChanged;position();};
        card.Unloaded+=delegate{chatPages.SizeChanged-=sizeChanged;composer.SizeChanged-=sizeChanged;};
        position();agentPermission.Child=card;agentPermission.Visibility=Visibility.Visible;
        Reveal(card);panel.Raise();
    }
    async Task<bool> AskAgentPermission(string details,CancellationToken cancel){
        if(quitting||!AgentMode||cancel.IsCancellationRequested)return false;
        if(!panel.IsVisible||menu)Chat();
        var choice=new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        ShowDecision(NativeAgent?"DSH 请求授权":"Agent 请求授权",details,"仅允许本次","拒绝",allow=>choice.TrySetResult(allow));
        long id=decisionId;
        ShowProgress("");UpdateAction("等待授权");
        using(cancel.Register(()=>choice.TrySetResult(false))){
            try{
                bool accepted=await choice.Task;
                if(!quitting&&!cancel.IsCancellationRequested){
                    string next=accepted?"已允许本次，继续执行":"已拒绝，等待 Agent 回复";
                    ShowProgress(next);UpdateAction(next);
                }
                return accepted&&!cancel.IsCancellationRequested;
            }finally{if(decisionId==id)CloseDecision();}
        }
    }
}
