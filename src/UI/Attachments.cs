using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

partial class WinHelper {
    readonly List<LocalDocument> documents=new List<LocalDocument>();
    bool importing;
    int draftVersion;
    bool HasAttachments{get{return attached.Count>0||documents.Count>0||pics.Count>0;}}
    const string Images="*.png;*.jpg;*.jpeg;*.bmp;*.gif;*.webp;*.tif;*.tiff";
    const string TextFiles="*.txt;*.md;*.csv;*.tsv;*.log;*.json;*.yaml;*.yml;*.xml;*.html;*.css;*.js;*.jsx;*.ts;*.tsx;*.py;*.java;*.kt;*.cpp;*.h;*.cs;*.c;*.go;*.rs;*.sql;*.sh;*.ps1;*.vue;*.php;*.rb;*.swift";
    Border AttachmentMenu(){
        var items=new StackPanel{Width=136};
        items.Children.Add(ToolboxItem("本地文件","M1,5 V4 Q1,2 3,2 H7 L9,5 H15 Q17,5 17,7 V14 Q17,16 15,16 H3 Q1,16 1,14 Z M1,8 H17","",PickLocal));
        items.Children.Add(ToolboxItem("选择录音",paths["audio"],"",PickRecordings));
        foreach(Border item in items.Children){
            item.Height=34;
            var line=(DockPanel)item.Child;line.HorizontalAlignment=HorizontalAlignment.Stretch;
            ((Border)line.Children[0]).Margin=new Thickness(0,0,10,0);
        }
        return new Border{Child=items,Padding=new Thickness(5),CornerRadius=new CornerRadius(12),
            Background=paper,BorderBrush=Hairline,BorderThickness=new Thickness(1)};
    }
    void OpenAttachments(){
        if(pending!=null||importing)return;
        CloseCapacity();StopTyping();
        var card=AttachmentMenu();
        capacityPopup=new Popup{PlacementTarget=audioAttach,Placement=PlacementMode.Top,HorizontalOffset=-120,
            VerticalOffset=-5,StaysOpen=false,AllowsTransparency=true,Focusable=false,Child=card};
        Reveal(card,0,-4);Privacy.Open(capacityPopup);
    }
    async void PickLocal(){
        CloseCapacity();StopTyping();
        if(importing||pending!=null)return;
        var picker=new Microsoft.Win32.OpenFileDialog{Multiselect=true,CheckFileExists=true,Title="本地文件",
            Filter="支持的文件|"+Images+";*.pdf;*.docx;"+TextFiles+"|图片|"+Images+"|PDF 和 Word|*.pdf;*.docx|文本和代码|"+TextFiles+"|所有文件|*.*"};
        try{
            int version=draftVersion;
            if(picker.ShowDialog(panel)==true&&version==draftVersion&&!menu&&panel.IsVisible)
                await ImportLocal(picker.FileNames);
        }catch(Exception){Notice("无法打开文件，请重试");}
    }
    async Task ImportLocal(string[] files){
        if(importing||pending!=null)return;
        int version=draftVersion;
        importing=true;Refresh();
        string error=null;
        try{
            foreach(var path in files){
                if(version!=draftVersion||quitting)return;
                try{
                    string ext=Path.GetExtension(path).ToLowerInvariant();
                    if((";"+Images+";").Contains(";*"+ext+";")){
                        int count=pics.Count;
                        FilesPicked(new[]{path});
                        if(count==pics.Count)error="无法添加图片，请检查大小和格式";
                        continue;
                    }
                    if(documents.Count>=6)throw new ApplicationException("一次最多添加 6 份文档");
                    ShowProgress("正在读取 "+Path.GetFileName(path));
                    var doc=await Task.Run(()=>LocalDocument.Read(path));
                    if(version!=draftVersion||quitting)return;
                    if(documents.Exists(d=>d.name==doc.name&&d.text==doc.text))continue;
                    int length=doc.text.Length;
                    foreach(var d in documents)length+=d.text.Length;
                    if(length>65536)throw new ApplicationException("附件文字过长，请分批添加");
                    documents.Add(doc);DrawChips();
                }catch(ApplicationException e){RunLog.Error("附件解析失败",e);error=e.Message;}
                catch(Exception ex){RunLog.Error("附件读取失败",ex);error="无法读取 "+Path.GetFileName(path);}
            }
        }finally{
            importing=false;
            if(version==draftVersion&&!quitting){
                ShowProgress("");
                if(error!=null&&!menu&&panel.IsVisible)Notice(error);
                if(!panel.IsVisible||menu)SaveDraft();
            }
            Refresh();
        }
    }
    void AddDocumentChip(LocalDocument doc){
        var line=new DockPanel();
        var remove=IconButton("close","移除 "+doc.name,()=>{
            documents.Remove(doc);DrawChips();if(current!=null&&current.documentDraft!=null)SaveDraft();
        });
        Add(line,remove,Dock.Right);
        var stack=new StackPanel{Cursor=Cursors.Hand,Margin=new Thickness(3,1,2,1)};
        var name=Label(doc.name,12,Ink,true);name.TextWrapping=TextWrapping.NoWrap;
        name.TextTrimming=TextTrimming.CharacterEllipsis;name.ToolTip=doc.name;
        var sample=Label(doc.text.Replace('\n',' ').Replace('\r',' '),12);
        sample.TextWrapping=TextWrapping.NoWrap;sample.Foreground=ChatInk;sample.TextTrimming=TextTrimming.CharacterEllipsis;
        stack.Children.Add(name);stack.Children.Add(sample);
        stack.MouseLeftButtonUp+=(o,e)=>{
            bool expand=sample.TextWrapping==TextWrapping.NoWrap;
            sample.TextWrapping=expand?TextWrapping.Wrap:TextWrapping.NoWrap;
            sample.Text=expand?doc.text:doc.text.Replace('\n',' ').Replace('\r',' ');
        };
        line.Children.Add(stack);
        chips.Children.Add(new Border{Child=line,Background=ColorOf("#10666666"),BorderBrush=Hairline,BorderThickness=new Thickness(1),
            CornerRadius=new CornerRadius(9),Padding=new Thickness(7,4,2,4),Margin=new Thickness(0,2,0,2)});
    }
}
