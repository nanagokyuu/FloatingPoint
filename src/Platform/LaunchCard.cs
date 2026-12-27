using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Threading;


// The transparent startup surface has its own message pump so loading WPF cannot stall it.
sealed class LaunchCard {
    internal enum Stage { Starting, Desktop, Shortcuts, Preferences, Input, Drawing, Ready }
    static readonly float[] stops={.06f,.25f,.44f,.63f,.78f,.92f,1f};
    internal volatile Stage Current;
    internal volatile bool finished,shown,cancelled;
    internal int tint=Color.FromArgb(66,133,244).ToArgb();
    Point destination;
    float diameter;
    Action landed;
    internal void Begin(){
        var thread=new Thread(Run){IsBackground=true,Name="Float.Launch"};
        thread.SetApartmentState(ApartmentState.STA);thread.Start();
    }
    void Run(){
        try{
            if(cancelled)return;
            using(var card=new Card(this))card.RenderFrames();
        }catch(Exception ex){Trace.WriteLine(ex.Message);}
        finally{
            finished=true;
            var done=landed;
            if(done!=null)done();
        }
    }
    internal void Complete(Point point,float size,Action done){
        destination=point;diameter=size;landed=done;Current=Stage.Ready;
        if(finished&&done!=null)done();
    }
    const double Duration=1010;
    static float Ease(double x){x=Math.Max(0,Math.Min(1,x));return (float)(x*x*(3-2*x));}
    internal static Point Center(Point start,Point end,double ms){
        double t=Ease((ms-165)/790);
        double dx=(double)end.X-start.X,dy=(double)end.Y-start.Y;
        double bend=Math.Min(Math.Sqrt(dx*dx+dy*dy)*.115,148);
        return new Point((int)Math.Round(start.X+dx*t),(int)Math.Round(start.Y+dy*t-4*bend*t*(1-t)));
    }
    static Pen RoundPen(Color c,float width){
        return new Pen(c,width){StartCap=LineCap.Round,EndCap=LineCap.Round,LineJoin=LineJoin.Round};
    }
    static void Paint(Graphics g,Point center,float scale,Color tint,float target,float progress,double flight,double time){
        var state=g.Save();
        g.SmoothingMode=SmoothingMode.AntiAlias;
        g.TranslateTransform(center.X,center.Y);g.ScaleTransform(scale,scale);
        float t=Ease((flight-165)/790);
        float light=Ease(flight/150)*(1-Ease((flight-560)/450));
        float width=82+(target-82)*t+4*light*(1-t);
        float opacity=1-Ease((flight-875)/135);
        float radius=(82+19*light)*(1-.72f*t);
        using(var ring=new GraphicsPath()){
            ring.AddEllipse(-radius,-radius,2*radius,2*radius);
            using(var glow=new PathGradientBrush(ring)){
                glow.InterpolationColors=new ColorBlend{
                    Positions=new float[]{0,.32f,.68f,1},
                    Colors=new[]{Color.FromArgb(0,tint),Color.FromArgb((int)(opacity*(32+76*light+14*Math.Sin(time*.0035))),tint),
                        Color.FromArgb((int)(opacity*(34+140*light)),Color.White),Color.FromArgb((int)(opacity*(70+170*light)),Color.White)}};
                g.FillPath(glow,ring);
            }
        }
        var disk=new RectangleF(-width/2,-width/2,width,width);
        using(var edge=RoundPen(Color.FromArgb((int)(150+100*light),Color.White),1.2f+light))
        using(var fill=new SolidBrush(tint)){
            g.FillEllipse(fill,disk);g.DrawEllipse(edge,disk);
        }
        float bar=1-Ease(flight/154);
        if(bar>0){
            using(var baseLine=RoundPen(Color.FromArgb((int)(130*bar),Color.White),5))
            using(var track=RoundPen(Color.FromArgb((int)(78*bar),34,38,37),3.4f))
            using(var ink=RoundPen(Color.FromArgb((int)(255*bar),tint),3.4f)){
                g.DrawLine(baseLine,-64,64,64,64);g.DrawLine(track,-64,64,64,64);
                g.DrawLine(ink,-64,64,-64+128*progress,64);
            }
        }
        g.Restore(state);
    }

    sealed class Card:IDisposable {
        [StructLayout(LayoutKind.Sequential)]
        struct Bounds{public int left,top,right,bottom;}
        [StructLayout(LayoutKind.Sequential)]
        struct MonitorInfo{public int bytes;public Bounds bounds,work;public uint flags;}
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern IntPtr CreateWindowEx(int ex,string cls,string title,uint style,int x,int y,int width,int height,IntPtr parent,IntPtr menu,IntPtr instance,IntPtr data);
        [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h,int mode);
        [DllImport("user32.dll")] static extern bool DestroyWindow(IntPtr h);
        [DllImport("user32.dll")] static extern bool GetCursorPos(out Point position);
        [DllImport("user32.dll")] static extern IntPtr MonitorFromPoint(Point position,uint flags);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern bool GetMonitorInfo(IntPtr monitor,ref MonitorInfo info);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern bool SystemParametersInfo(uint action,uint param,out int value,uint flags);
        [DllImport("user32.dll")] static extern bool TranslateMessage(ref Message m);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern IntPtr DispatchMessage(ref Message m);
        readonly IntPtr handle;
        [StructLayout(LayoutKind.Sequential,Pack=1)]
        struct Blend{public byte operation,flags,alpha,format;}
        [DllImport("user32.dll")]static extern bool UpdateLayeredWindow(IntPtr hwnd,IntPtr dst,ref Point at,ref Size size,IntPtr src,ref Point zero,int key,ref Blend blend,int flags);
        [DllImport("gdi32.dll")]static extern IntPtr CreateCompatibleDC(IntPtr dc);
        [DllImport("gdi32.dll")]static extern bool DeleteDC(IntPtr dc);
        [DllImport("gdi32.dll")]static extern IntPtr SelectObject(IntPtr dc,IntPtr obj);
        [DllImport("gdi32.dll")]static extern bool DeleteObject(IntPtr obj);
        readonly LaunchCard owner;
        readonly Stopwatch clock=Stopwatch.StartNew();
        [StructLayout(LayoutKind.Sequential)]
        struct BitmapInfo{
            public uint header; public int width,height; public ushort planes,depth;
            public uint compression,bytes; public int xppm,yppm; public uint used,important,table;
        }
        [StructLayout(LayoutKind.Sequential)]
        struct Message{public IntPtr hwnd;public uint id;public IntPtr wp,lp;public uint time;public Point point;public uint reserved;}
        [DllImport("gdi32.dll")]static extern IntPtr CreateDIBSection(IntPtr dc,ref BitmapInfo info,uint usage,out IntPtr bits,IntPtr section,uint offset);
        [DllImport("dwmapi.dll")]static extern int DwmFlush();
        [DllImport("user32.dll")]static extern bool PeekMessage(out Message message,IntPtr window,uint first,uint last,uint remove);
        readonly IntPtr dib,previous;
        readonly Graphics canvas;
        bool released;
        double lastFrame;
        readonly bool animate;
        readonly Bitmap layer;
        readonly IntPtr memory;
        readonly Point origin;
        readonly float scale;
        float progress=.06f;
        double completed=-1;
        public Card(LaunchCard state){
            owner=state;
            int effects;
            animate=!SystemParametersInfo(0x1042,0,out effects,0)||effects!=0;
            using(var g=Graphics.FromHwnd(IntPtr.Zero))scale=g.DpiX/96f;
            int side=(int)Math.Ceiling(210*scale);
            // One top-down, premultiplied surface shared by GDI+ and the compositor.
            memory=CreateCompatibleDC(IntPtr.Zero);
            var info=new BitmapInfo{header=40,width=side,height=-side,planes=1,depth=32};
            IntPtr bits;
            dib=CreateDIBSection(memory,ref info,0,out bits,IntPtr.Zero,0);
            if(dib==IntPtr.Zero||memory==IntPtr.Zero){
                if(dib!=IntPtr.Zero)DeleteObject(dib);
                if(memory!=IntPtr.Zero)DeleteDC(memory);
                throw new InvalidOperationException("无法创建启动画布");
            }
            previous=SelectObject(memory,dib);
            layer=new Bitmap(side,side,side*4,PixelFormat.Format32bppPArgb,bits);
            canvas=Graphics.FromImage(layer);
            Point cursor;GetCursorPos(out cursor);
            var monitor=new MonitorInfo{bytes=Marshal.SizeOf(typeof(MonitorInfo))};
            if(GetMonitorInfo(MonitorFromPoint(cursor,2),ref monitor)){
                origin=new Point((monitor.work.left+monitor.work.right)/2,(monitor.work.top+monitor.work.bottom)/2);
            }else origin=cursor;
#if FLOAT_TEST
            origin=new Point(-11000,-11000);
#endif
            handle=CreateWindowEx(0x08000000|0x80|0x20|0x80000|8,"STATIC","浮点",0x80000000,
                origin.X-side/2,origin.Y-side/2,side,side,IntPtr.Zero,IntPtr.Zero,IntPtr.Zero,IntPtr.Zero);
        }
        public void RenderFrames(){
            if(handle==IntPtr.Zero||owner.cancelled)return;
            Privacy.Hide(handle);
            clock.Restart();
            // Populate the layered surface before showing it. No empty first frame.
            if(!Advance())return;
            Message m;
            while(!owner.cancelled){
                while(PeekMessage(out m,IntPtr.Zero,0,0,1)){
                    if(m.id==0x12||m.id==0x10)return;
                    TranslateMessage(ref m);DispatchMessage(ref m);
                }
                double start=clock.Elapsed.TotalMilliseconds;
                if(DwmFlush()!=0||clock.Elapsed.TotalMilliseconds-start<1)Thread.Sleep(4);
                if(!Advance())return;
            }
        }
        bool Advance(){
            double ms=clock.Elapsed.TotalMilliseconds;
            var stage=owner.Current;
            if(stage==Stage.Ready&&completed<0)completed=Math.Max(ms,280);
            double flight=completed<0?-1:ms-completed;
            if(owner.cancelled||flight>=Duration||(!animate&&completed>=0&&owner.shown))return false;
            double dt=Math.Max(0,ms-lastFrame);lastFrame=ms;
            progress+=(stops[(int)stage]-progress)*(float)(1-Math.Exp(-dt/(completed<0?76:24)));
            var center=completed<0?origin:Center(origin,owner.destination,flight);
            int half=layer.Width/2;
            canvas.Clear(Color.Transparent);
            LaunchCard.Paint(canvas,new Point(half,half),scale,Color.FromArgb(owner.tint),owner.diameter/scale,progress,flight,animate?ms:0);
            canvas.Flush(FlushIntention.Sync);
            var at=new Point(center.X-half,center.Y-half);var zero=Point.Empty;var size=layer.Size;
            var blend=new Blend{alpha=(byte)(255*(1-Ease((flight-940)/70))),format=1};
            bool ok=UpdateLayeredWindow(handle,IntPtr.Zero,ref at,ref size,memory,ref zero,0,ref blend,2);
            if(!ok)return false;
            if(!owner.shown)ShowWindow(handle,4); // SW_SHOWNOACTIVATE
            owner.shown=true;
            return true;
        }
        public void Dispose(){
            if(released)return;
            released=true;
            if(handle!=IntPtr.Zero)DestroyWindow(handle);
            canvas.Dispose();layer.Dispose();
            SelectObject(memory,previous);DeleteObject(dib);DeleteDC(memory);
        }
    }
#if FLOAT_TEST
    internal static void Preview(){
        var a=new Point(248,150);var b=new Point(435,270);
        for(int i=0;i<110;i++){
            using(var bitmap=new Bitmap(496,320)){
                using(var g=Graphics.FromImage(bitmap)){
                    g.Clear(Color.FromArgb(240,241,239));
                    double ms=i*1000.0/60,flight=ms-640;
                    var dest=Center(a,b,flight);
                    Paint(g,dest,1,Color.FromArgb(66,133,244),18,Math.Min(1,.08f+(float)ms/690),flight,ms);
                }
                bitmap.Save("launch"+i.ToString("D2")+".png",ImageFormat.Png);
                if(i==24)bitmap.Save("startup.png",ImageFormat.Png);
            }
        }
    }
#endif
}


