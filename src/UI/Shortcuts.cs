using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

partial class WinHelper {
    static readonly int[] ShortcutIds={HotkeyId,VoiceKey,ClipRedraw,ClipNow,TypeToggle};
    static readonly string[] ShortcutTitles={"聊天","录音控制条","手动截图","居中框选","模拟打字"};
    const string DefaultLetters="YVJKP";
    static int DefaultChord(int i){return (int)(ShortcutModifiers&7)*256+DefaultLetters[i];}
    static int[] InitialChords(){
        var values=new int[ShortcutIds.Length];
        for(int i=0;i<values.Length;i++)values[i]=DefaultChord(i);
        return values;
    }
    volatile int[] chords=InitialChords();
    Border chatDismiss;
    string ShortcutFile {get{return Path.Combine(folder,"shortcuts.txt");}}
    static bool ValidChord(int chord){
        if(chord==0)return true;
        int mods=chord>>8,key=chord&255;
        return mods>=0&&mods<=7&&((key>=112&&key<=122)||
            ((mods&3)!=0&&(key>=65&&key<=90||key>=48&&key<=57||key==32)));
    }
    static string KeyName(int key){
        return key==32?"空格":key>=112?"F"+(key-111):((char)key).ToString();
    }
    static string ChordName(int chord){
        if(chord==0)return "已关闭";
        int mods=chord>>8;
        return ((mods&2)!=0?"Ctrl+":"")+((mods&1)!=0?"Alt+":"")+((mods&4)!=0?"Shift+":"")+KeyName(chord&255);
    }
    string Shortcut(int id){return ChordName(chords[Array.IndexOf(ShortcutIds,id)]);}
    void LoadShortcuts(){
        try{
            if(!File.Exists(ShortcutFile))return;
            var rows=File.ReadAllLines(ShortcutFile);
            var values=InitialChords();
            if(rows.Length!=values.Length)return;
            for(int i=0;i<values.Length;i++){
                int v;
                if(!Int32.TryParse(rows[i],out v)||!ValidChord(v)||(v!=0&&Array.IndexOf(values,v,0,i)>=0))return;
                values[i]=v;
            }
            chords=values;
        }catch(Exception ex){RunLog.Error("快捷键读取失败",ex);}
    }
    bool Bound(int id){
        switch(id){
            case HotkeyId:return hotkeyOn;
            case VoiceKey:return voiceKeyOn;
            case ClipRedraw:return clipKeys[1];
            case ClipNow:return clipKeys[0];
            default:return typeBound;
        }
    }
    void SetBound(int id,bool value){
        switch(id){
            case HotkeyId:hotkeyOn=value;break;
            case VoiceKey:voiceKeyOn=value;break;
            case ClipRedraw:clipKeys[1]=value;break;
            case ClipNow:clipKeys[0]=value;break;
            case TypeToggle:typeBound=value;break;
        }
    }
    bool BindChord(int id,int chord){
        return petHandle!=IntPtr.Zero&&chord!=0&&RegisterHotKey(petHandle,id,0x4000u|(uint)(chord>>8),(uint)(chord&255));
    }
    bool BindShortcut(int id){return BindChord(id,chords[Array.IndexOf(ShortcutIds,id)]);}
    string ShortcutHint(int id){
        string label=Shortcut(id);
        return Bound(id)||chords[Array.IndexOf(ShortcutIds,id)]==0?label:label+" · 占用";
    }
    string ChangeShortcut(int i,int next){
        if(!ValidChord(next))return "请选 Ctrl 或 Alt";
        if(typeJob!=null&&ShortcutIds[i]==TypeToggle)return "请先停止打字";
        int other=Array.IndexOf(chords,next);
        if(next!=0&&other>=0&&other!=i)return ShortcutTitles[other]+" 已使用";
        int id=ShortcutIds[i],old=chords[i];
        bool was=Bound(id);
        if(next==old&&was)return null;
        if(was&&!UnregisterHotKey(petHandle,id))return "请重试";
        if(next!=0&&!BindChord(id,next)){
            SetBound(id,was&&BindChord(id,old));
            return was&&!Bound(id)?"恢复失败，请重试":"按键已被占用";
        }
        var values=(int[])chords.Clone();values[i]=next;
        try{
            Directory.CreateDirectory(folder);
            AtomicFile.WriteText(ShortcutFile,String.Join("\n",values));
        }catch(Exception ex){
            if(next!=0)UnregisterHotKey(petHandle,id);
            SetBound(id,was&&BindChord(id,old));RunLog.Error("快捷键保存失败",ex);
            return "保存失败";
        }
        SetBound(id,next!=0);chords=values;
        ClipTip();UpdateTypeStatus();
        if(chatDismiss!=null)chatDismiss.ToolTip="收起 · "+Shortcut(HotkeyId);
        return null;
    }
    void ShortcutsPage(){
        var root=ToolboxPage("快捷键",OtherPage);
        for(int n=0;n<ShortcutIds.Length;n++){
            int i=n;
            var b=Button("",()=>EditShortcut(i));b.Height=33;b.Padding=new Thickness(7,0,7,0);
            var row=new DockPanel();
            Add(row,Label(ShortcutHint(ShortcutIds[i])+"  ›",12,Ink,true),Dock.Right);
            row.Children.Add(Label(ShortcutTitles[i],13));b.Child=row;
            System.Windows.Automation.AutomationProperties.SetName(b,ShortcutTitles[i]+" "+ChordName(chords[i]));
            root.Children.Add(b);
        }
        ShowMenuPage(root);
    }
    void EditShortcut(int index){
        var root=ToolboxPage(ShortcutTitles[index],ShortcutsPage);
        int draft=chords[index];
        var status=Label("",12,Ink,true);status.Height=21;status.Margin=new Thickness(6,0,0,0);root.Children.Add(status);
        var mods=new UniformGrid{Rows=1};var pad=new UniformGrid{Columns=12,Rows=4,Margin=new Thickness(0,3,0,3)};
        var actions=new UniformGrid{Rows=1};
        root.Children.Add(mods);root.Children.Add(pad);root.Children.Add(actions);
        var updates=new System.Collections.Generic.List<Action>();
        Action paint=()=>{status.Text=ChordName(draft);foreach(var refresh in updates)refresh();};
        Action<string,int,int> add=(caption,flag,key)=>{
            var b=Button(caption,()=>{
                if(draft==0)draft=DefaultChord(index);
                draft=flag>0?draft^(flag<<8):(draft&0xff00)|key;
                paint();
            });
            b.Margin=new Thickness(1);b.Padding=new Thickness(0);b.Height=flag>0?22:20;b.CornerRadius=new CornerRadius(5);
            var label=(TextBlock)b.Child;label.FontSize=caption.Length>2&&flag==0?10:11;
            label.TextWrapping=TextWrapping.NoWrap;
            if(key==32){
                b.ToolTip="空格";
                label.Text="␣";label.FontFamily=new FontFamily("Segoe UI Symbol");label.FontSize=13;
            }
            updates.Add(()=>{
                bool selected=draft!=0&&(flag>0?((draft>>8)&flag)!=0:(draft&255)==key);
                b.Background=selected?Hairline:Brushes.Transparent;
                label.FontWeight=selected?FontWeights.Bold:FontWeights.Normal;
                label.Opacity=selected?1:.78;
            });
            (flag>0?mods:pad).Children.Add(b);
        };
        add("Ctrl",2,0);add("Alt",1,0);add("Shift",4,0);
        foreach(char k in "ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789")add(k.ToString(),0,k);
        for(int k=112;k<=122;k++)add(KeyName(k),0,k);
        add("空格",0,32);
        Action<string,Action> action=(text,run)=>{
            var b=Button(text,run,text=="确认");b.Height=25;b.Padding=new Thickness(0);
            ((TextBlock)b.Child).FontSize=12;actions.Children.Add(b);
        };
        action("默认",()=>{draft=DefaultChord(index);paint();});
        action("禁用",()=>{draft=0;paint();});
        action("确认",()=>{string error=ChangeShortcut(index,draft);if(error==null)ShortcutsPage();else status.Text=error;});
        paint();ShowMenuPage(root);
    }
}
