using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

// Adaptive high-DPI WPF panel for selecting multiple models under a provider.
sealed class ModelPicker : Border {
    readonly ComboBox primary;
    readonly TextBox alias=new TextBox{MaxLength=48,Padding=new Thickness(6,4,6,4)};
    readonly TextBox query=new TextBox{Padding=new Thickness(6,4,6,4)};
    readonly TextBox manual=new TextBox{Padding=new Thickness(6,4,6,4)};
    readonly ListBox list=new ListBox{BorderThickness=new Thickness(1),BorderBrush=new SolidColorBrush(Color.FromRgb(210,215,222)),Background=Brushes.White};
    readonly TextBlock count=new TextBlock{Foreground=new SolidColorBrush(Color.FromRgb(95,103,115)),FontSize=12,HorizontalAlignment=HorizontalAlignment.Right,VerticalAlignment=VerticalAlignment.Center};
    readonly List<string> catalog=new List<string>();
    readonly HashSet<string> chosen=new HashSet<string>(StringComparer.Ordinal);
    bool drawing;
    public string ProviderName { get { return alias.Text.Trim(); } }

    static Button FlatButton(string text,Action click){
        var b=new Button{
            Content=text,Padding=new Thickness(8,4,8,4),Cursor=Cursors.Hand,FontSize=12,
            Background=Brushes.White,BorderBrush=new SolidColorBrush(Color.FromRgb(200,206,214)),BorderThickness=new Thickness(1)
        };
        b.Click+=delegate{click();};
        return b;
    }

    public ModelPicker(ComboBox model){
        primary=model;
        Background=new SolidColorBrush(Color.FromRgb(246,247,249));
        BorderBrush=new SolidColorBrush(Color.FromRgb(225,229,235));
        BorderThickness=new Thickness(1);
        CornerRadius=new CornerRadius(10);
        Padding=new Thickness(12);

        var grid=new Grid();
        grid.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});
        grid.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});
        grid.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});
        grid.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});
        grid.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});
        grid.RowDefinitions.Add(new RowDefinition{Height=new GridLength(1,GridUnitType.Star)});
        grid.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});
        grid.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});

        var l1=new TextBlock{Text="供应商名称（可选）",Foreground=new SolidColorBrush(Color.FromRgb(95,103,115)),FontSize=12,Margin=new Thickness(0,0,0,4)};
        Grid.SetRow(l1,0);grid.Children.Add(l1);
        alias.Margin=new Thickness(0,0,0,10);
        Grid.SetRow(alias,1);grid.Children.Add(alias);

        var searchHead=new DockPanel{Margin=new Thickness(0,0,0,4)};
        DockPanel.SetDock(count,Dock.Right);
        searchHead.Children.Add(count);
        searchHead.Children.Add(new TextBlock{Text="搜索并勾选模型",Foreground=new SolidColorBrush(Color.FromRgb(95,103,115)),FontSize=12});
        Grid.SetRow(searchHead,2);grid.Children.Add(searchHead);

        query.Margin=new Thickness(0,0,0,6);
        Grid.SetRow(query,3);grid.Children.Add(query);

        var actions=new WrapPanel{Margin=new Thickness(0,0,0,6)};
        var allBtn=FlatButton("全选",()=>Batch(true));allBtn.Margin=new Thickness(0,0,6,0);
        var noneBtn=FlatButton("取消全选",()=>Batch(false));noneBtn.Margin=new Thickness(0,0,6,0);
        var prefBtn=FlatButton("设为首选",()=>{
            var cb=list.SelectedItem as CheckBox;
            string id=cb==null?null:cb.Tag as string;
            if(id!=null)Include(id,true);
        });
        actions.Children.Add(allBtn);actions.Children.Add(noneBtn);actions.Children.Add(prefBtn);
        Grid.SetRow(actions,4);grid.Children.Add(actions);

        list.MinHeight=160;
        list.Margin=new Thickness(0,0,0,10);
        Grid.SetRow(list,5);grid.Children.Add(list);

        var l2=new TextBlock{Text="手动添加模型 ID（支持 provider/model 格式）",Foreground=new SolidColorBrush(Color.FromRgb(95,103,115)),FontSize=12,Margin=new Thickness(0,0,0,4)};
        Grid.SetRow(l2,6);grid.Children.Add(l2);

        var manualRow=new DockPanel();
        var addBtn=FlatButton("添加",()=>Include(manual.Text.Trim(),false));
        addBtn.Margin=new Thickness(6,0,0,0);
        DockPanel.SetDock(addBtn,Dock.Right);
        manualRow.Children.Add(addBtn);
        manualRow.Children.Add(manual);
        Grid.SetRow(manualRow,7);grid.Children.Add(manualRow);

        Child=grid;

        query.TextChanged+=delegate{Render();};
        manual.KeyDown+=(o,e)=>{if(e.Key==Key.Enter){e.Handled=true;Include(manual.Text.Trim(),false);}};
        primary.AddHandler(System.Windows.Controls.Primitives.TextBoxBase.TextChangedEvent,new TextChangedEventHandler((o,e)=>{
            if(drawing)return;
            string id=(primary.Text??"").Trim();
            if(catalog.Contains(id)&&chosen.Add(id))Render();
            else UpdateCount();
        }));
        UpdateCount();
    }

    void UpdateCount(){
        string p=(primary.Text??"").Trim();
        count.Text="已选 "+(chosen.Count+(p!=""&&!chosen.Contains(p)?1:0));
    }
    public void Restore(Endpoint e){
        alias.Text=e.Label??"";
        foreach(var id in e.Models)chosen.Add(id);
        Fill(e.Models.ToArray());
    }
    public void Reset(){
        chosen.Clear();catalog.Clear();manual.Clear();query.Clear();Render();
    }
    public void ClearDiscovered(){catalog.RemoveAll(id=>!chosen.Contains(id));Render();}
    public void Fill(string[] ids){
        string current=(primary.Text??"").Trim();
        if(current.Length>0)chosen.Add(current);
        var merged=catalog.Where(chosen.Contains).Concat(ids).Concat(chosen).Distinct(StringComparer.Ordinal).ToArray();
        catalog.Clear();catalog.AddRange(merged);
        drawing=true;
        try{
            primary.Items.Clear();
            foreach(var m in merged)primary.Items.Add(m);
            primary.Text=current;
        }finally{drawing=false;}
        Render();
    }
    void Render(){
        drawing=true;
        try{
            list.Items.Clear();
            string term=query.Text.Trim();
            foreach(var id in catalog){
                if(term.Length>0&&id.IndexOf(term,StringComparison.OrdinalIgnoreCase)<0)continue;
                string modelId=id;
                var cb=new CheckBox{
                    Content=modelId,Tag=modelId,IsChecked=chosen.Contains(modelId),
                    Margin=new Thickness(2,3,2,3),FontSize=12.5
                };
                cb.Checked+=delegate{
                    if(drawing)return;
                    chosen.Add(modelId);
                    if(String.IsNullOrWhiteSpace(primary.Text))primary.Text=modelId;
                    UpdateCount();
                };
                cb.Unchecked+=delegate{
                    if(drawing)return;
                    chosen.Remove(modelId);
                    if(primary.Text==modelId)primary.Text=catalog.FirstOrDefault(chosen.Contains)??"";
                    UpdateCount();
                };
                list.Items.Add(cb);
            }
            UpdateCount();
        }finally{drawing=false;}
    }
    void Batch(bool check){
        foreach(CheckBox cb in list.Items){
            string id=cb.Tag as string;
            if(id==null)continue;
            if(check)chosen.Add(id);else chosen.Remove(id);
        }
        if(!chosen.Contains(primary.Text))primary.Text=catalog.FirstOrDefault(chosen.Contains)??"";
        Render();
    }
    void Include(string id,bool prefer){
        if(id.Length==0)return;
        if(!catalog.Contains(id)){catalog.Add(id);primary.Items.Add(id);}
        chosen.Add(id);
        if(prefer||String.IsNullOrWhiteSpace(primary.Text))primary.Text=id;
        if(!prefer){manual.Clear();query.Clear();}
        Render();
    }
    public List<string> Selected(string id){
        return new[]{id}.Concat(catalog.Where(chosen.Contains)).Distinct(StringComparer.Ordinal).ToList();
    }
}
