using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

static partial class Connection {
    // The first provider and its preferred model define the startup selection.
    static List<Endpoint> groups=new List<Endpoint>();
    internal static IList<Endpoint> Groups {get{return groups.AsReadOnly();}}
    internal static Endpoint DefaultProvider {get{return groups.Count==0?null:groups[0];}}
    sealed class Profiles {public List<Endpoint> Saved {get;set;}}
    static bool SameProvider(Endpoint a,Endpoint b){
        return a.Protocol==b.Protocol&&a.BaseAddress()==b.BaseAddress()&&
            (a.Key??"")== (b.Key??"")&&a.TestCode==b.TestCode;
    }
    static void Normalize(Endpoint e){
        e.Address();
        e.Preferred=e.Model;
        e.Models=new[]{e.Model}.Concat(e.Models??new List<string>()).Where(m=>!String.IsNullOrWhiteSpace(m))
            .Select(m=>m.Trim()).Distinct(StringComparer.Ordinal).ToList();
    }
    static Endpoint LoadSaved(){
        string raw=Encoding.UTF8.GetString(ProtectedData.Unprotect(File.ReadAllBytes(FileName),null,DataProtectionScope.CurrentUser));
        var saved=json.Deserialize<Profiles>(raw).Saved??new List<Endpoint>();
        saved.Insert(0,json.Deserialize<Endpoint>(raw));
        var result=new List<Endpoint>();
        foreach(var e in saved){
            Normalize(e);
            if(String.IsNullOrEmpty(e.ProviderId))throw new InvalidDataException();
            var found=result.Find(x=>SameProvider(x,e));
            if(found==null)result.Add(e);
            else found.Models=found.Models.Concat(e.Models).Distinct(StringComparer.Ordinal).ToList();
        }
        groups=result;
        return result[0];
    }
    static Endpoint Snapshot(Endpoint e){
        return new Endpoint{ProviderId=e.ProviderId,Label=e.Label,Protocol=e.Protocol,Url=e.Url,Key=e.Key,TestCode=e.TestCode,Model=e.Preferred,Models=e.Models};
    }
    static void Persist(List<Endpoint> next){
        if(next.Count==0)throw new ApplicationException("请先添加另一个供应商。");
        var root=Snapshot(next[0]);
        var raw=json.Serialize(new{root.ProviderId,root.Protocol,root.Url,root.Key,root.Model,root.Models,root.Label,root.TestCode,
            Saved=next.Skip(1).Select(Snapshot).ToArray()});
        Directory.CreateDirectory(Endpoint.Root);
        AtomicFile.Write(FileName,ProtectedData.Protect(Encoding.UTF8.GetBytes(raw),null,DataProtectionScope.CurrentUser));
        groups=next;
    }
    internal static void StoreProfile(Endpoint e,Endpoint original){
        Normalize(e);
        e.ProviderId=original!=null&&SameProvider(original,e)?original.ProviderId:Guid.NewGuid().ToString("N");
        var next=new List<Endpoint>(groups);
        int idx=original==null?-1:next.IndexOf(original);
        if(original!=null&&idx<0)throw new ApplicationException("连接已更改，请重新打开。");
        if(next.Any(x=>x!=original&&SameProvider(x,e)))throw new ApplicationException("这个连接已存在，请在原供应商内勾选模型。");
        if(idx<0)next.Add(e);else next[idx]=e;
        Persist(next);
        if(Endpoint.Active==null||Endpoint.Active==original)Endpoint.Active=e;
    }
    internal static void Save(Endpoint e){
        if(!groups.Contains(e))throw new InvalidOperationException();
        Persist(new List<Endpoint>(groups));
    }
    internal static void SetDefault(Endpoint e,string model){
        if(!groups.Contains(e)||!e.Models.Contains(model))throw new InvalidOperationException();
        var next=new List<Endpoint>(groups);
        next.Remove(e);next.Insert(0,e);
        string last=e.Preferred;
        e.Preferred=model;
        try{Persist(next);}catch{e.Preferred=last;throw;}
    }
    internal static void Remove(Endpoint e){
        var next=new List<Endpoint>(groups);
        if(!next.Remove(e))throw new InvalidOperationException();
        if(next.Count==0){File.Delete(FileName);groups=next;Endpoint.Active=null;return;}
        Persist(next);
        if(Endpoint.Active==e)Activate(groups[0],groups[0].Preferred);
    }
    internal static void Activate(Endpoint e,string model){
        if(!groups.Contains(e)||!e.Models.Contains(model))throw new InvalidOperationException();
        var prior=e.Model;
        try{e.Model=model;e.Address();}
        catch{e.Model=prior;throw;}
        Endpoint.Active=e;
    }
}
