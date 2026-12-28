using System;
using System.IO;
using System.Text;
using System.Runtime.InteropServices;

// librime 1.19, x64 ABI. All calls and the sole session live on the WPF dispatcher.
sealed class Pinyin : IDisposable {
    const string Dll="rime.dll";
    [StructLayout(LayoutKind.Sequential)]
    struct Traits {
        public int size;
        public IntPtr shared,user,name,code,version,app,modules;
        public int severity;
        public IntPtr logs,build,stage;
    }
    [StructLayout(LayoutKind.Sequential)]
    struct Context {
        public int size;
        public int padding,length,cursor,start,end;
        public IntPtr text;
        public int pageSize,page,last,highlight,count;
        public IntPtr items,selectKeys,preview,labels;
    }
    [StructLayout(LayoutKind.Sequential)]
    struct Commit { public int size; public IntPtr text; }
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
    static extern IntPtr LoadLibraryEx(string path,IntPtr file,uint flags);
    [DllImport(Dll)] static extern void RimeSetup(ref Traits t);
    [DllImport(Dll)] static extern void RimeInitialize(ref Traits t);
    [DllImport(Dll)] static extern void RimeFinalize();
    [DllImport(Dll)] static extern IntPtr RimeCreateSession();
    [DllImport(Dll)] static extern int RimeDestroySession(IntPtr id);
    [DllImport(Dll)] static extern int RimeSelectSchema(IntPtr id,string schema);
    [DllImport(Dll)] static extern int RimeProcessKey(IntPtr id,int key,int mask);
    [DllImport(Dll)] static extern void RimeClearComposition(IntPtr id);
    [DllImport(Dll)] static extern int RimeGetContext(IntPtr id,ref Context c);
    [DllImport(Dll)] static extern int RimeFreeContext(ref Context c);
    [DllImport(Dll)] static extern int RimeGetCommit(IntPtr id,ref Commit c);
    [DllImport(Dll)] static extern int RimeFreeCommit(ref Commit c);

    static IntPtr Native(string s){
        byte[] a=Encoding.UTF8.GetBytes(s+"\0");
        var p=Marshal.AllocHGlobal(a.Length);Marshal.Copy(a,0,p,a.Length);return p;
    }
    static string Read(IntPtr p){
        if(p==IntPtr.Zero)return "";
        int n=0;
        while(Marshal.ReadByte(p,n)!=0)n++;
        var a=new byte[n];Marshal.Copy(p,a,0,n);
        return Encoding.UTF8.GetString(a);
    }
    IntPtr id;
    bool initialized;
    public string Preedit="";
    public string[] Choices=new string[0];
    public int Page,Highlight;
    public bool Last;
    public void Start(string folder){
        string shared=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"native","Pinyin");
        string user=Path.Combine(folder,"Pinyin");
        Directory.CreateDirectory(user);
        if(!File.Exists(Path.Combine(shared,"build","pinyin_simp.table.bin"))||
           LoadLibraryEx(Path.Combine(shared,Dll),IntPtr.Zero,0x900)==IntPtr.Zero)
            throw new IOException("拼音组件不可用");
        var t=new Traits{size=Marshal.SizeOf(typeof(Traits))-4,shared=Native(shared),user=Native(user),
            app=Native("rime.float"),severity=3,logs=Native("")};
        try{
            RimeSetup(ref t);RimeInitialize(ref t);initialized=true;
            id=RimeCreateSession();
            if(id==IntPtr.Zero||RimeSelectSchema(id,"pinyin_simp")==0)throw new IOException("拼音方案不可用");
        }finally{
            Marshal.FreeHGlobal(t.shared);Marshal.FreeHGlobal(t.user);
            Marshal.FreeHGlobal(t.app);Marshal.FreeHGlobal(t.logs);
        }
    }
    public bool Process(int key,out string result){
        bool ok=RimeProcessKey(id,key,0)!=0;
        result="";
        var commit=new Commit{size=Marshal.SizeOf(typeof(Commit))-4};
        if(RimeGetCommit(id,ref commit)!=0){
            try{result=Read(commit.text);}finally{RimeFreeCommit(ref commit);}
        }
        var c=new Context{size=Marshal.SizeOf(typeof(Context))-4};
        Preedit="";Choices=new string[0];
        if(RimeGetContext(id,ref c)!=0){
            try{
                Preedit=Read(c.text);Page=c.page;Highlight=c.highlight;Last=c.last!=0;
                Choices=new string[Math.Min(c.count,5)];
                for(int i=0;i<Choices.Length;i++)Choices[i]=Read(Marshal.ReadIntPtr(c.items,i*3*IntPtr.Size));
            }finally{RimeFreeContext(ref c);}
        }
        return ok||result.Length>0;
    }
    public void Clear(){
        if(id!=IntPtr.Zero)RimeClearComposition(id);
        Preedit="";Choices=new string[0];
    }
    public void Dispose(){
        if(id!=IntPtr.Zero){RimeDestroySession(id);id=IntPtr.Zero;}
        if(initialized){RimeFinalize();initialized=false;}
    }
}
