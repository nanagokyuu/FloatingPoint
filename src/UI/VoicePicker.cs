using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Controls.Primitives;

partial class WinHelper{
    public sealed class VoicePart { public string title{get;set;} public int length{get;set;} public bool document{get;set;} }
    readonly List<string> attached=new List<string>();
    readonly HashSet<string> expandedCards=new HashSet<string>();
    StackPanel chips,choices;
    Border audioAttach;
    TextBlock choiceStatus;
    List<string> chosen;
    static string AudioDuration(FileInfo f){return VoiceTime((int)Math.Round(f.Length/32000.0));}
    string AudioText(string name){
        if(String.IsNullOrEmpty(name)||name.IndexOfAny(Path.GetInvalidFileNameChars())>=0||Path.GetFileName(name)!=name||!name.EndsWith(".wav",StringComparison.OrdinalIgnoreCase))return "";
        string path=Path.Combine(RecordingDir,name),txt=Path.ChangeExtension(path,".txt");
        if(!File.Exists(path)||!File.Exists(txt))return "";
        return File.ReadAllText(txt,Encoding.UTF8).Trim();
    }
    static UIElement WaveIcon(){
        return new System.Windows.Shapes.Path{Data=Geometry.Parse("M1,6 V10 M4,3 V13 M7,1 V15 M10,4 V12 M13,6 V10"),
            Stroke=SystemInk,StrokeThickness=1.6,StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round,
            HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};
    }
    Border MakeAudioAttach(){
        audioAttach=IconButton("paperclip","添加附件",OpenAttachments);
        audioAttach.Width=27;audioAttach.Height=27;return audioAttach;
    }
    Border RecordingCard(){
        chosen=new List<string>(attached);
        var root=new DockPanel{Width=260};
        var heading=new StackPanel{Orientation=Orientation.Horizontal};
        heading.Children.Add(Label("选择录音",13,Ink,true));
        choiceStatus=Label("",11);choiceStatus.Margin=new Thickness(8,0,0,0);choiceStatus.Opacity=.8;
        heading.Children.Add(choiceStatus);
        var done=Button("确定",CommitVoices,true);done.Height=27;
        Add(root,Row(done,heading),Dock.Top);
        heading.Margin=new Thickness(1,0,0,5);
        choices=new StackPanel();
        root.Children.Add(new ScrollViewer{Content=choices,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,MaxHeight=230,Focusable=false});
        var card=new Border{Child=root,Background=paper,CornerRadius=new CornerRadius(12),Padding=new Thickness(10),BorderBrush=ColorOf("#40555555"),BorderThickness=new Thickness(1)};
        return card;
    }
    void PickRecordings(){
        if(pending!=null)return;
        CloseCapacity();StopTyping();
        var card=RecordingCard();
        capacityPopup=new Popup{PlacementTarget=audioAttach,Placement=PlacementMode.Top,HorizontalOffset=-220,VerticalOffset=-4,StaysOpen=false,AllowsTransparency=true,Focusable=false,Child=card};
        var opened=capacityPopup;
        capacityPopup.Closed+=delegate{
            if(opened==capacityPopup){choices=null;choiceStatus=null;chosen=null;}
            StopPlayback();
        };
        Reveal(card,0,-4);Privacy.Open(capacityPopup);RefreshChoices();
    }
    void CommitVoices(){
        attached.Clear();attached.AddRange(chosen);CloseCapacity();DrawChips();Refresh();
    }
    void RefreshChoices(){
        if(choices==null||chosen==null)return;
        choices.Children.Clear();choiceStatus.Text="已选 "+chosen.Count;
        try{
            var files=Directory.Exists(RecordingDir)?new DirectoryInfo(RecordingDir).GetFiles("*.wav"):new FileInfo[0];
            Array.Sort(files,(a,b)=>b.LastWriteTimeUtc.CompareTo(a.LastWriteTimeUtc));
            if(files.Length==0)choices.Children.Add(Label("暂无录音",12));
            foreach(var f in files){
                string name=f.Name,path=f.FullName,text=AudioText(name);
                bool selected=chosen.Contains(name),ready=text.Length>0;
                var entry=new Border{Padding=new Thickness(0,6,2,6),BorderThickness=new Thickness(0,0,0,1),BorderBrush=ColorOf("#30555555")};
                var play=Button(playingFile==path?"■":"▶",()=>PlayFile(path));play.Width=27;play.Padding=new Thickness(0);play.ToolTip="试听";
                var lines=new StackPanel();
                var nameLine=Label(RecordingTitle(f)+"   "+AudioDuration(f),11,Ink,true);
                lines.Children.Add(nameLine);
                bool wait=runningFile==path||voiceJobs.Contains(path);
                var sample=Label(ready?text.Replace('\n',' ').Replace('\r',' '):wait?"转写中…":"点击转文字",12);
                sample.TextWrapping=TextWrapping.NoWrap;sample.TextTrimming=TextTrimming.CharacterEllipsis;sample.Foreground=ChatInk;
                lines.Children.Add(sample);
                var mark=Label(selected?"✓":ready?"○":"",15,Ink,true);mark.Width=20;mark.TextAlignment=TextAlignment.Center;
                var target=new Border{Child=Row(mark,lines),Cursor=Cursors.Hand,Background=Brushes.Transparent};
                target.MouseLeftButtonUp+=(o,e)=>{
                    e.Handled=true;
                    if(!ready){if(!wait)EnqueueVoice(path);return;}
                    if(!chosen.Remove(name))chosen.Add(name);
                    mark.Text=chosen.Contains(name)?"✓":"○";choiceStatus.Text="已选 "+chosen.Count;
                };
                var layout=new DockPanel();Add(layout,play,Dock.Left);layout.Children.Add(target);entry.Child=layout;choices.Children.Add(entry);
            }
        }catch{choiceStatus.Text="录音读取失败";}
    }
    void DrawChips(){
        if(chips==null)return;
        chips.Children.Clear();
        foreach(var name in attached.ToArray()){
            string text;
            try{text=AudioText(name);}catch{text="";}
            if(text.Length==0){attached.Remove(name);continue;}
            var file=new FileInfo(Path.Combine(RecordingDir,name));
            var lines=new StackPanel{Margin=new Thickness(6,0,3,0)};
            var title=Label(RecordingTitle(file)+"   "+AudioDuration(file),11,Ink,true);
            var preview=Label(text,12);preview.Foreground=ChatInk;preview.TextTrimming=TextTrimming.CharacterEllipsis;
            Action redraw=()=>{preview.TextWrapping=expandedCards.Contains(name)?TextWrapping.Wrap:TextWrapping.NoWrap;};
            redraw();lines.Children.Add(title);lines.Children.Add(preview);lines.Cursor=Cursors.Hand;
            lines.MouseLeftButtonUp+=delegate{if(!expandedCards.Add(name))expandedCards.Remove(name);redraw();};
            var remove=Button("×",()=>{attached.Remove(name);expandedCards.Remove(name);DrawChips();});remove.Width=22;remove.Height=23;remove.Padding=new Thickness(0);
            var layout=new DockPanel();Add(layout,WaveIcon(),Dock.Left);Add(layout,remove,Dock.Right);layout.Children.Add(lines);
            chips.Children.Add(new Border{Child=layout,Background=ColorOf("#10666666"),BorderBrush=ColorOf("#30555555"),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(8),Padding=new Thickness(7,4,3,4),Margin=new Thickness(0,2,0,2)});
        }
        foreach(var doc in documents)AddDocumentChip(doc);
        chips.Visibility=documents.Count==0&&attached.Count==0?Visibility.Collapsed:Visibility.Visible;
    }
    string ComposeVoice(string draft,out VoicePart[] parts){
        var items=new List<VoicePart>();var body=new StringBuilder(draft);
        foreach(var name in attached){
            string text=AudioText(name);
            if(text.Length==0)throw new IOException();
            var file=new FileInfo(Path.Combine(RecordingDir,name));
            items.Add(new VoicePart{title=RecordingTitle(file)+" · "+AudioDuration(file),length=text.Length});
            if(body.Length>0)body.Append("\n\n");
            body.Append(text);
        }
        foreach(var doc in documents){
            string content=doc.name+"\n"+doc.text;
            if(body.Length>0)body.Append("\n\n");
            body.Append(content);
            items.Add(new VoicePart{title=doc.name,length=content.Length,document=true});
        }
        parts=items.Count==0?null:items.ToArray();
        return body.ToString();
    }
}
