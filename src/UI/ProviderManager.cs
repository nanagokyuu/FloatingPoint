using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

static partial class Connection {
    internal static void Manage(){
        var win=new Window{
            Title="浮点 · 模型管理",
            Width=720,Height=480,MinWidth=560,MinHeight=380,
            WindowStartupLocation=WindowStartupLocation.CenterScreen,
            Background=Brushes.White,FontFamily=new FontFamily("Microsoft YaHei UI"),FontSize=13,
            Topmost=true,ResizeMode=ResizeMode.CanResize
        };
        Privacy.Protect(win);

        var root=new DockPanel{Margin=new Thickness(18)};
        var top=new DockPanel{Margin=new Thickness(0,0,0,12)};
        var addBtn=DialogButton("＋ 添加供应商",true);
        DockPanel.SetDock(addBtn,Dock.Right);
        top.Children.Add(addBtn);
        top.Children.Add(new TextBlock{Text="模型管理",FontSize=20,FontWeight=FontWeights.Bold,VerticalAlignment=VerticalAlignment.Center});
        DockPanel.SetDock(top,Dock.Top);
        root.Children.Add(top);

        var bottom=new DockPanel{Margin=new Thickness(0,12,0,0)};
        var editBtn=DialogButton("编辑");editBtn.Margin=new Thickness(0,0,8,0);
        var removeBtn=DialogButton("删除");removeBtn.Margin=new Thickness(0,0,12,0);
        var preferBtn=DialogButton("设为启动默认模型");
        var statusText=new TextBlock{Text="★ 表示下次启动默认模型",Foreground=new SolidColorBrush(Color.FromRgb(95,103,115)),VerticalAlignment=VerticalAlignment.Center,TextTrimming=TextTrimming.CharacterEllipsis};
        DockPanel.SetDock(editBtn,Dock.Left);
        DockPanel.SetDock(removeBtn,Dock.Left);
        DockPanel.SetDock(preferBtn,Dock.Right);
        bottom.Children.Add(editBtn);bottom.Children.Add(removeBtn);bottom.Children.Add(preferBtn);bottom.Children.Add(statusText);
        DockPanel.SetDock(bottom,Dock.Bottom);
        root.Children.Add(bottom);

        var body=new Grid();
        body.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star)});
        body.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(12)});
        body.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1.4,GridUnitType.Star)});
        body.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});
        body.RowDefinitions.Add(new RowDefinition{Height=new GridLength(1,GridUnitType.Star)});

        var leftHead=new TextBlock{Text="供应商",FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,0,0,6)};
        var rightHead=new TextBlock{Text="已选模型",FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,0,0,6),TextTrimming=TextTrimming.CharacterEllipsis};
        Grid.SetRow(leftHead,0);Grid.SetColumn(leftHead,0);body.Children.Add(leftHead);
        Grid.SetRow(rightHead,0);Grid.SetColumn(rightHead,2);body.Children.Add(rightHead);

        var left=new ListBox{BorderBrush=new SolidColorBrush(Color.FromRgb(206,212,220)),BorderThickness=new Thickness(1),Background=new SolidColorBrush(Color.FromRgb(248,249,250))};
        var right=new ListBox{BorderBrush=new SolidColorBrush(Color.FromRgb(206,212,220)),BorderThickness=new Thickness(1),Background=new SolidColorBrush(Color.FromRgb(248,249,250))};
        Grid.SetRow(left,1);Grid.SetColumn(left,0);body.Children.Add(left);
        Grid.SetRow(right,1);Grid.SetColumn(right,2);body.Children.Add(right);
        root.Children.Add(body);
        win.Content=root;

        Func<Endpoint> selected=()=>left.SelectedIndex<0||left.SelectedIndex>=groups.Count?null:groups[left.SelectedIndex];
        Action refresh=()=>{
            var p=selected();
            if(p==null)return;
            string host="";
            try{host=new Uri(p.Url).Host;}catch{}
            bool hasLocal=p.Models.Exists(m=>p.LocalModel(m)),hasRemote=p.Models.Exists(m=>!p.LocalModel(m));
            string tag=hasLocal&&hasRemote?"本地 / 云端":hasLocal?"本地":"云端";
            rightHead.Text=tag+" · "+p.Models.Count+" 个模型  ("+p.EffectiveProtocol+" · "+host+")";
            right.Items.Clear();
            foreach(string id in p.Models)right.Items.Add((p==DefaultProvider&&p.Preferred==id?"★  ":"     ")+id);
            right.SelectedIndex=p.Models.IndexOf(p.Preferred);
            removeBtn.IsEnabled=groups.Count>0;
        };
        Action<int> reload=i=>{
            left.Items.Clear();
            foreach(var p in groups)left.Items.Add((p==DefaultProvider?"★  ":"     ")+p.Caption);
            if(groups.Count>0)left.SelectedIndex=Math.Max(0,Math.Min(i,groups.Count-1));
            editBtn.IsEnabled=left.Items.Count>0;
            if(!editBtn.IsEnabled){
                removeBtn.IsEnabled=preferBtn.IsEnabled=false;
                right.Items.Clear();
                statusText.Text="请点击右上角添加供应商";
                rightHead.Text="已选模型";
            }else refresh();
        };
        left.SelectionChanged+=delegate{refresh();};
        right.SelectionChanged+=delegate{
            var p=selected();
            preferBtn.IsEnabled=p!=null&&right.SelectedIndex>=0&&
                (p!=DefaultProvider||p.Models[right.SelectedIndex]!=p.Preferred);
        };
        editBtn.Click+=delegate{int i=left.SelectedIndex;if(Edit(false,selected()))reload(i);};
        addBtn.Click+=delegate{if(Edit(true))reload(groups.Count-1);};
        removeBtn.Click+=delegate{
            var p=selected();
            if(p==null)return;
            if(MessageBox.Show(win,"删除此供应商及所选模型？聊天记录会保留。","浮点",MessageBoxButton.YesNo,MessageBoxImage.Question)==MessageBoxResult.Yes){
                try{Remove(p);reload(0);}catch{statusText.Text="删除失败";}
            }
        };
        preferBtn.Click+=delegate{
            var p=selected();if(p==null||right.SelectedIndex<0)return;
            try{SetDefault(p,p.Models[right.SelectedIndex]);reload(0);statusText.Text="已设为启动默认模型";}
            catch{statusText.Text="保存失败";}
        };
        reload(groups.IndexOf(Endpoint.Active));
        win.ShowDialog();
    }
}

partial class WinHelper {
    bool EditSpeechConfig(){
        var cfg=SpeechApi.Active??new SpeechConfig{Model="whisper-1",Language="zh"};
        var win=new Window{
            Title="浮点 · 语音转写 API 设置",
            Width=440,SizeToContent=SizeToContent.Height,
            WindowStartupLocation=WindowStartupLocation.CenterScreen,
            Background=Brushes.White,FontFamily=new FontFamily("Microsoft YaHei UI"),FontSize=13,
            Topmost=true,ResizeMode=ResizeMode.NoResize
        };
        Privacy.Protect(win);
        var stack=new StackPanel{Margin=new Thickness(18)};
        stack.Children.Add(new TextBlock{Text="语音转写接口（OpenAI 兼容）",FontSize=16,FontWeight=FontWeights.Bold,Margin=new Thickness(0,0,0,8)});
        stack.Children.Add(new TextBlock{Text="留空地址时将自动复用当前 OpenAI 兼容供应商的 /audio/transcriptions；支持本地 faster-whisper-server 或云端 Groq/OpenAI，超过 24 MB 自动分段上传。",Foreground=new SolidColorBrush(Color.FromRgb(95,103,115)),TextWrapping=TextWrapping.Wrap,FontSize=11.5,Margin=new Thickness(0,0,0,10)});

        stack.Children.Add(new TextBlock{Text="转写 API URL（可选）",FontSize=12,Margin=new Thickness(0,0,0,3)});
        var urlBox=new TextBox{Text=cfg.Url??"",Padding=new Thickness(6,5,6,5),Margin=new Thickness(0,0,0,8)};
        stack.Children.Add(urlBox);

        stack.Children.Add(new TextBlock{Text="API Key（本地服务可留空）",FontSize=12,Margin=new Thickness(0,0,0,3)});
        var keyBox=new PasswordBox{Password=cfg.Key??"",Padding=new Thickness(6,5,6,5),Margin=new Thickness(0,0,0,8)};
        stack.Children.Add(keyBox);

        var row=new Grid{Margin=new Thickness(0,0,0,8)};
        row.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1.4,GridUnitType.Star)});
        row.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(10)});
        row.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star)});
        var mStack=new StackPanel();
        mStack.Children.Add(new TextBlock{Text="模型 ID",FontSize=12,Margin=new Thickness(0,0,0,3)});
        var modelBox=new TextBox{Text=String.IsNullOrWhiteSpace(cfg.Model)?"whisper-1":cfg.Model,Padding=new Thickness(6,5,6,5)};
        mStack.Children.Add(modelBox);
        Grid.SetColumn(mStack,0);row.Children.Add(mStack);

        var lStack=new StackPanel();
        lStack.Children.Add(new TextBlock{Text="语言代码（可选）",FontSize=12,Margin=new Thickness(0,0,0,3)});
        var langBox=new TextBox{Text=cfg.Language??"zh",Padding=new Thickness(6,5,6,5)};
        lStack.Children.Add(langBox);
        Grid.SetColumn(lStack,2);row.Children.Add(lStack);
        stack.Children.Add(row);

        var httpCheck=new CheckBox{Content="允许非 HTTPS 自定义地址",IsChecked=cfg.AllowHttp,FontSize=12,Margin=new Thickness(0,0,0,10)};
        stack.Children.Add(httpCheck);

        var bar=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right};
        var cancel=new Button{Content="取消",Padding=new Thickness(14,6,14,6),Margin=new Thickness(0,0,8,0),Cursor=Cursors.Hand};
        var save=new Button{Content="保存",Padding=new Thickness(16,6,16,6),Background=new SolidColorBrush(Color.FromRgb(36,42,54)),Foreground=Brushes.White,BorderThickness=new Thickness(0),Cursor=Cursors.Hand};
        cancel.Click+=delegate{win.DialogResult=false;};
        save.Click+=delegate{
            SpeechApi.Save(new SpeechConfig{
                Url=urlBox.Text.Trim(),Key=keyBox.Password.Trim(),
                Model=String.IsNullOrWhiteSpace(modelBox.Text)?"whisper-1":modelBox.Text.Trim(),
                Language=langBox.Text.Trim(),AllowHttp=httpCheck.IsChecked==true
            });
            win.DialogResult=true;
        };
        bar.Children.Add(cancel);bar.Children.Add(save);
        stack.Children.Add(bar);
        win.Content=stack;
        return win.ShowDialog()==true;
    }
}
