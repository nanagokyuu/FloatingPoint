using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

sealed class ModelPicker:Panel {
    readonly ComboBox primary;
    readonly TextBox alias=new TextBox{Name="providerName",MaxLength=48};
    readonly TextBox query=new TextBox{Name="modelSearch"};
    readonly TextBox manual=new TextBox{Name="manualId"};
    readonly CheckedListBox list=new CheckedListBox{Name="choices",CheckOnClick=true,IntegralHeight=false,BorderStyle=BorderStyle.FixedSingle,HorizontalScrollbar=true};
    readonly Label count=new Label{TextAlign=ContentAlignment.MiddleRight};
    readonly List<string> catalog=new List<string>();
    readonly HashSet<string> chosen=new HashSet<string>(StringComparer.Ordinal);
    bool drawing;
    public string ProviderName {get{return alias.Text.Trim();}}
    T Put<T>(T c,int left,int top,int width,int height) where T:Control {
        c.SetBounds(left,top,width,height);Controls.Add(c);return c;
    }
    void Caption(string text,int top){
        Put(new Label{Text=text,ForeColor=Color.DimGray},16,top,205,23);
    }
    Button Small(string name,string text,int x,int y,int width,Action run){
        var b=Put(new Button{Name=name,Text=text,FlatStyle=FlatStyle.Flat,BackColor=Color.White},x,y,width,31);
        b.FlatAppearance.BorderSize=0;
        b.Click+=delegate{run();};
        return b;
    }
    public ModelPicker(ComboBox model){
        primary=model;Name="picker";BackColor=Color.FromArgb(246,247,249);
        SetBounds(446,18,346,505);
        Caption("供应商名称（可选）",9);
        Put(alias,16,34,314,30);
        Caption("搜索模型",76);
        Put(count,180,73,150,24);
        Put(query,16,101,314,30);
        Small("all","全选",12,133,58,()=>Batch(true));
        Small("none","取消全选",74,133,96,()=>Batch(false));
        Small("preferred","设为首选",226,133,108,()=>{
            string id=list.SelectedItem as string;
            if(id!=null)Include(id,true);
        });
        Put(list,16,167,314,247);
        Caption("手动添加模型 ID",429);
        Put(manual,16,455,240,29);
        Small("add","添加",264,453,66,()=>Include(manual.Text.Trim(),false));
        query.TextChanged+=delegate{Render();};
        query.KeyDown+=(o,e)=>{if(e.KeyCode==Keys.Enter)e.SuppressKeyPress=true;};
        manual.KeyDown+=(o,e)=>{if(e.KeyCode==Keys.Enter){e.SuppressKeyPress=true;Include(manual.Text.Trim(),false);}};
        list.ItemCheck+=(o,e)=>{
            if(drawing)return;
            var id=(string)list.Items[e.Index];
            if(e.NewValue==CheckState.Checked){
                chosen.Add(id);
                if(String.IsNullOrWhiteSpace(primary.Text))primary.Text=id;
            }else{
                chosen.Remove(id);
                if(primary.Text==id)primary.Text=catalog.FirstOrDefault(chosen.Contains)??"";
            }
            Count();
        };
        primary.TextChanged+=delegate{
            if(drawing)return;
            string id=primary.Text.Trim();
            if(catalog.Contains(id)&&chosen.Add(id)){
                int i=list.Items.IndexOf(id);
                if(i>=0){drawing=true;try{list.SetItemChecked(i,true);}finally{drawing=false;}}
            }
            Count();
        };
        Count();
    }
    void Count(){count.Text="已选 "+(chosen.Count+(primary.Text.Trim()!=""&&!chosen.Contains(primary.Text.Trim())?1:0));}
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
        string current=primary.Text.Trim();
        if(current.Length>0)chosen.Add(current);
        var merged=catalog.Where(chosen.Contains).Concat(ids).Concat(chosen).Distinct(StringComparer.Ordinal).ToArray();
        catalog.Clear();catalog.AddRange(merged);
        drawing=true;
        try{primary.Items.Clear();primary.Items.AddRange(merged);primary.Text=current;}finally{drawing=false;}
        Render();
    }
    void Render(){
        drawing=true;list.BeginUpdate();
        try{
            list.Items.Clear();
            string term=query.Text.Trim();
            foreach(var id in catalog)if(id.IndexOf(term,StringComparison.OrdinalIgnoreCase)>=0)
                list.Items.Add(id,chosen.Contains(id));
            Count();
        }finally{list.EndUpdate();drawing=false;}
    }
    void Batch(bool check){
        foreach(string id in list.Items)if(check)chosen.Add(id);else chosen.Remove(id);
        if(!chosen.Contains(primary.Text))primary.Text=catalog.FirstOrDefault(chosen.Contains)??"";
        Render();
    }
    void Include(string id,bool prefer){
        if(id.Length==0)return;
        if(!catalog.Contains(id)){catalog.Add(id);primary.Items.Add(id);}
        chosen.Add(id);
        if(prefer||String.IsNullOrWhiteSpace(primary.Text))primary.Text=id;
        if(!prefer){manual.Clear();query.Clear();}
        Render();list.SelectedItem=id;
    }
    public List<string> Selected(string id){
        return new[]{id}.Concat(catalog.Where(chosen.Contains)).Distinct(StringComparer.Ordinal).ToList();
    }
}
