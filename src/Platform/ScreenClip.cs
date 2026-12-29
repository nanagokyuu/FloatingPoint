using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using System.Threading.Tasks;
using Forms=System.Windows.Forms;
using Gdi=System.Drawing;
using Area=System.Drawing.Rectangle;
using Pixel=System.Drawing.Point;

partial class WinHelper {
    const int ClipNow=21,ClipRedraw=22,ClipEscape=23;
    readonly bool[] clipKeys=new bool[2];
    bool escapeOn;
    long clipRevision;
    static Area CenterRegion(Area screen){
        int width=Math.Max(4,screen.Width/2),height=Math.Max(4,screen.Height/2);
        return new Area(screen.X+(screen.Width-width)/2,screen.Y+(screen.Height-height)/2,width,height);
    }
    void FitClip(){

        if(!clipArea.IsEmpty&&!ValidClip(clipArea))clipArea=CenterRegion(Forms.Screen.PrimaryScreen.Bounds);
        if(picker!=null)EndPicker();else RestoreClip();
    }
    FloatWindow clipClose;
    FloatWindow gripWindow;
    Canvas gripLayer;
    Border activeGrip;
    Area gripOrigin;
    Pixel dragStart;
    static Area AdjustRegion(Area original,int x,int y,int dx,int dy,Area bounds){
        if(x==0&&y==0){
            int left=Math.Max(bounds.Left,Math.Min(bounds.Right-original.Width,original.Left+dx));
            int top=Math.Max(bounds.Top,Math.Min(bounds.Bottom-original.Height,original.Top+dy));
            return new Area(left,top,original.Width,original.Height);
        }
        int minW=Math.Min(20,original.Width),minH=Math.Min(20,original.Height);
        return Area.FromLTRB(
            x<0?Math.Max(bounds.Left,Math.Min(original.Right-minW,original.Left+dx)):original.Left,
            y<0?Math.Max(bounds.Top,Math.Min(original.Bottom-minH,original.Top+dy)):original.Top,
            x>0?Math.Min(bounds.Right,Math.Max(original.Left+minW,original.Right+dx)):original.Right,
            y>0?Math.Min(bounds.Bottom,Math.Max(original.Top+minH,original.Bottom+dy)):original.Bottom);
    }
    void MoveGrip(int x,int y){
        var pos=Forms.Cursor.Position;
        var next=AdjustRegion(gripOrigin,x,y,pos.X-dragStart.X,pos.Y-dragStart.Y,Forms.SystemInformation.VirtualScreen);
        if(next==clipArea||!ValidClip(next))return;
        clipArea=next;Mark(clipArea,true);PositionGrips();
    }
    void FinishGrip(){
        var g=activeGrip;activeGrip=null;
        if(g!=null&&g.IsMouseCaptured)g.ReleaseMouseCapture();
        if(!clipArea.IsEmpty&&!quitting){Mark(clipArea,false);ShowClipClose();ClipTip();}
    }
    Border CreateClipGrip(int x,int y){
        bool move=x==0&&y==0;
        var visual=new Border{Width=move?30:7,Height=move?5:7,CornerRadius=new CornerRadius(move?3:2),
            Background=ColorOf("#A4494949"),BorderBrush=ColorOf("#DBFFFFFF"),BorderThickness=new Thickness(1)};
        var g=new Border{Width=move?38:13,Height=move?14:13,Child=visual,Background=ColorOf("#01808080"),
            Cursor=move?Cursors.SizeAll:x==0?Cursors.SizeNS:y==0?Cursors.SizeWE:x==y?Cursors.SizeNWSE:Cursors.SizeNESW};
        System.Windows.Automation.AutomationProperties.SetName(g,move?"移动选区":"调整选区");
        g.MouseEnter+=delegate{visual.Background=ColorOf("#F0252525");};
        g.MouseLeave+=delegate{visual.Background=ColorOf("#A4494949");};
        g.MouseLeftButtonDown+=(o,e)=>{
            e.Handled=true;if(takingClip||activeGrip!=null||!g.CaptureMouse())return;
            gripOrigin=clipArea;dragStart=Forms.Cursor.Position;activeGrip=g;
            if(clipClose!=null)clipClose.Hide();
        };
        g.MouseMove+=(o,e)=>{if(g==activeGrip&&g.IsMouseCaptured)MoveGrip(x,y);};
        g.MouseLeftButtonUp+=(o,e)=>{if(g!=activeGrip)return;e.Handled=true;MoveGrip(x,y);FinishGrip();};
        g.LostMouseCapture+=delegate{if(g==activeGrip)FinishGrip();};
        return g;
    }
    void PositionGrips(){
        if(clipArea.IsEmpty||takingClip||picker!=null||quitting)return;
        if(gripWindow==null){
            gripWindow=new FloatWindow("浮点 · 调整选区",10,10);
            gripLayer=new Canvas{Background=Brushes.Transparent};
            gripWindow.Content=gripLayer;
            for(int y=-1;y<=1;y++)for(int x=-1;x<=1;x++)gripLayer.Children.Add(CreateClipGrip(x,y));
        }
        double s=FloatWindow.ScaleAtPoint(new Pixel(clipArea.Left+clipArea.Width/2,clipArea.Top+clipArea.Height/2));
        const double pad=24;
        int padPx=(int)Math.Round(pad*s);
        var bounds=Forms.SystemInformation.VirtualScreen;
        gripWindow.SetPhysicalBounds(clipArea.Left-padPx,clipArea.Top-padPx,clipArea.Width+2*padPx,clipArea.Height+2*padPx);
        double ws=gripWindow.WindowScale;
        double w=clipArea.Width/ws,h=clipArea.Height/ws;
        double padDip=padPx/ws;
        for(int y=-1;y<=1;y++)for(int x=-1;x<=1;x++){
            var g=(Border)gripLayer.Children[(y+1)*3+x+1];
            bool move=x==0&&y==0;
            bool omit=!move&&((x==0&&w<34)||(y==0&&h<34));
            g.Visibility=omit&&activeGrip!=g?Visibility.Hidden:Visibility.Visible;
            double px=padDip+(x+1)*w/2,py=padDip+(y+1)*h/2;
            if(move){
                py=clipArea.Top-bounds.Top>=21*ws?padDip-12:clipArea.Bottom+21*ws<=bounds.Bottom?padDip+h+12:padDip+16;
            }
            Canvas.SetLeft(g,px-g.Width/2);Canvas.SetTop(g,py-g.Height/2);
        }
        if(!gripWindow.IsVisible)gripWindow.Show();
    }
    void HideGrips(){
        var g=activeGrip;activeGrip=null;
        if(g!=null&&g.IsMouseCaptured)g.ReleaseMouseCapture();
        if(gripWindow!=null)gripWindow.Hide();
    }
    void HideClipClose(){
        HideGrips();
        keys.ClipEscapeNeeded=false;
        if(escapeOn){UnregisterHotKey(petHandle,ClipEscape);escapeOn=false;}
        if(clipClose!=null)clipClose.Hide();
    }
    static Pixel ClosePosition(Area r,Area screen,int width,int height){
        int x=Math.Max(screen.Left,Math.Min(r.Right-width,screen.Right-width));
        int y=Math.Max(screen.Top,Math.Min(r.Top,screen.Bottom-height));
        int gap=(int)Math.Ceiling(22*D);
        if(r.Top-height-gap>=screen.Top)return new Pixel(x,r.Top-height-gap);
        if(r.Top-height-8>=screen.Top&&r.Width>width*3)return new Pixel(x,r.Top-height-8);
        if(r.Right+width+8<=screen.Right)return new Pixel(r.Right+8,y);
        if(r.Left-width-8>=screen.Left)return new Pixel(r.Left-width-8,y);
        if(r.Bottom+height+gap<=screen.Bottom)return new Pixel(x,r.Bottom+gap);
        if(r.Bottom+height+8<=screen.Bottom)return new Pixel(x,r.Bottom+8);
        return new Pixel(x,y);
    }
    // Native layered windows pass through alpha-zero pixels. Keep the whole hit
    // rectangle nonzero and make the circular decoration input-transparent.
    static Border ImageAction(string path,string name,Action action,int size){
        var icon=new System.Windows.Shapes.Path{Data=Geometry.Parse(path),Stroke=Brushes.White,StrokeThickness=2,
            StrokeLineJoin=PenLineJoin.Round,StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round,
            HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center,IsHitTestVisible=false};
        var face=new Border{Child=icon,CornerRadius=new CornerRadius(size/2.0),IsHitTestVisible=false,
            Background=ColorOf("#ED303030"),BorderBrush=ColorOf("#ECFFFFFF"),BorderThickness=new Thickness(1.2)};
        var hit=new Border{Child=face,Width=size,Height=size,Cursor=Cursors.Hand,Background=ColorOf("#01808080")};
        bool pressed=false;
        hit.MouseEnter+=delegate{face.Background=ColorOf("#FF111111");};
        hit.MouseLeave+=delegate{face.Background=ColorOf("#ED303030");};
        hit.PreviewMouseLeftButtonDown+=(o,e)=>{
            e.Handled=true;
            pressed=hit.CaptureMouse();
        };
        hit.LostMouseCapture+=delegate{pressed=false;};
        hit.PreviewMouseLeftButtonUp+=(o,e)=>{
            e.Handled=true;
            var pos=e.GetPosition(hit);
            bool accept=pressed&&hit.IsVisible&&pos.X>=0&&pos.Y>=0&&pos.X<hit.ActualWidth&&pos.Y<hit.ActualHeight;
            pressed=false;
            if(hit.IsMouseCaptured)hit.ReleaseMouseCapture();
            if(accept)action();
        };
        System.Windows.Automation.AutomationProperties.SetName(hit,name);
        return hit;
    }
    static Border ClipAction(string path,string name,Action action){return ImageAction(path,name,action,26);}
    void ShowClipClose(){
        if(quitting||picker!=null||clipArea.IsEmpty||takingClip)return;
        PositionGrips();
        if(!escapeOn)escapeOn=petHandle!=IntPtr.Zero&&RegisterHotKey(petHandle,ClipEscape,0x4000,0x1B);
        keys.ClipEscapeNeeded=true;
        if(clipClose==null){
            clipClose=new FloatWindow("浮点 · 截图",58,26);
            var buttons=new StackPanel{Orientation=Orientation.Horizontal};
            var ok=ClipAction("M 1,7 L 5,11 L 14,2","确认截图",TakeClip);
            ok.Margin=new Thickness(0,0,6,0);buttons.Children.Add(ok);
            buttons.Children.Add(ClipAction("M 2,2 L 12,12 M 12,2 L 2,12","关闭选区",ClearClip));
            clipClose.Content=buttons;
        }
        var bounds=Forms.Screen.FromPoint(new Pixel(clipArea.Right-1,clipArea.Top)).Bounds;
        double cs=FloatWindow.ScaleAtPoint(new Pixel(clipArea.Right-1,clipArea.Top));
        int cw=(int)Math.Ceiling(58*cs),ch=(int)Math.Ceiling(26*cs);
        var pos=ClosePosition(clipArea,bounds,cw,ch);
#if FLOAT_TEST
        pos=new Pixel(-11000,-11000);
#endif
        clipClose.SetPhysicalBounds(pos.X,pos.Y,cw,ch);
        if(!clipClose.IsVisible)clipClose.Show();
        clipClose.Raise();
    }
    Area clipArea;
    FloatWindow picker;
    FloatWindow outline;
    OutlineVisual outlineVisual;
    bool movingClip,takingClip;
    Pixel originPixel;
    Border clipButton;
    [DllImport("user32.dll",EntryPoint="GetWindowLongW")] static extern int ClipStyle(IntPtr h,int index);
    [DllImport("user32.dll",EntryPoint="SetWindowLongW")] static extern int SetClipStyle(IntPtr h,int index,int value);
    [DllImport("dwmapi.dll")] static extern int DwmFlush();
    static Area NormalizeClip(Pixel a,Pixel b){
        return Area.FromLTRB(Math.Min(a.X,b.X),Math.Min(a.Y,b.Y),Math.Max(a.X,b.X),Math.Max(a.Y,b.Y));
    }
    static bool ValidClip(Area r){
#if FLOAT_TEST
        if(r==new Area(-12000,-12000,160,120))return true;
#endif
        return r.Width>=4&&r.Height>=4&&(long)r.Width*r.Height<=48000000&&Forms.SystemInformation.VirtualScreen.Contains(r);
    }
    sealed class OutlineVisual:FrameworkElement {
        public double Unit=1;
        public bool Preview,Flash;
        protected override void OnRender(DrawingContext dc){
            double u=Unit,w=ActualWidth,h=ActualHeight;
            if(w<6*u||h<6*u)return;
            var frame=new Rect(1.5*u,1.5*u,w-3*u,h-3*u);
            var light=new Pen(ColorOf(Flash?"#EFFFFFFF":"#88FFFFFF"),u);
            var dark=new Pen(ColorOf(Preview||Flash?"#D3333333":"#89515151"),u);
            light.DashStyle=new DashStyle(new double[]{4,4},4);
            dark.DashStyle=new DashStyle(new double[]{4,4},0);
            dc.DrawRectangle(null,light,frame);dc.DrawRectangle(null,dark,frame);
            var end=new Pen(ColorOf(Flash?"#FF151515":"#AB575757"),u);
            double len=Math.Min(7*u,Math.Min(frame.Width,frame.Height)/2);
            foreach(int dx in new[]{1,-1})foreach(int dy in new[]{1,-1}){
                var p=new Point(dx==1?frame.Left:frame.Right,dy==1?frame.Top:frame.Bottom);
                dc.DrawLine(end,p,new Point(p.X+dx*len,p.Y));
                dc.DrawLine(end,p,new Point(p.X,p.Y+dy*len));
            }
        }
    }
    void Mark(Area r,bool preview){
        if(r.Width<2||r.Height<2){if(outline!=null)outline.Hide();return;}
        if(outline==null){
            outline=new FloatWindow("浮点 · 选区",8,8);
            outlineVisual=new OutlineVisual{IsHitTestVisible=false,Unit=1};
            outline.Content=outlineVisual;outline.IsHitTestVisible=false;
            var handle=new WindowInteropHelper(outline).EnsureHandle();
            SetClipStyle(handle,-20,ClipStyle(handle,-20)|0x20);
        }
        outlineVisual.Preview=preview;
        outline.SetPhysicalBounds(r.X-3,r.Y-3,r.Width+6,r.Height+6);
        outlineVisual.Unit=1/outline.WindowScale;
        if(!outline.IsVisible)outline.Show();
        outlineVisual.InvalidateVisual();
    }
    void RestoreClip(){
        if(quitting||picker!=null||takingClip||clipArea.IsEmpty)return;
        if(!ValidClip(clipArea))clipArea=CenterRegion(Forms.Screen.PrimaryScreen.Bounds);
        Mark(clipArea,false);
        outline.Raise();
        ShowClipClose();
        if(gripWindow!=null)gripWindow.Raise();
        if(clipClose!=null)clipClose.Raise();
    }
    void ClearClip(){
        clipRevision++;
        clipArea=Area.Empty;
        HideClipClose();EndPicker();
        if(outline!=null)outline.Hide();
        ClipTip();
    }
    void EndPicker(){
        var w=picker;picker=null;movingClip=false;
        if(w!=null&&escapeOn){UnregisterHotKey(petHandle,ClipEscape);escapeOn=false;}
        if(w!=null){
            if(w.IsMouseCaptured)w.ReleaseMouseCapture();
            if(w.IsVisible)w.Close();
        }
        if(!quitting){Mark(clipArea,false);ShowClipClose();}
    }
    void BeginPicker(){
        if(takingClip||picker!=null||quitting)return;
        HideClipClose();CloseCapacity();StopTyping();
        if(outline!=null)outline.Hide();
        var r=Forms.SystemInformation.VirtualScreen;
        var w=new FloatWindow("浮点 · 手动框选",100,100){
            Cursor=Cursors.Cross,ForceCursor=true};
#if FLOAT_TEST
        w.SetPhysicalBounds(-11000,-11000,60,60);
#else
        w.SetPhysicalBounds(r.Left,r.Top,r.Width,r.Height);
#endif
        escapeOn=petHandle!=IntPtr.Zero&&RegisterHotKey(petHandle,ClipEscape,0x4000,0x1B);
        picker=w;
        var screen=Forms.Screen.FromPoint(Forms.Cursor.Position).WorkingArea;
        // Windows skips alpha-zero pixels in hit testing of layered windows.
        // Cover the entire virtual desktop with the minimum nonzero alpha until release.
        var layer=new Canvas{Background=ColorOf("#01808080")};
        var prompt=new Border{Background=ColorOf("#CF292929"),Padding=new Thickness(12,6,12,6),CornerRadius=new CornerRadius(8),
            Child=new TextBlock{Text="拖动框选   ·   Esc 取消",Foreground=Brushes.White,FontSize=12},IsHitTestVisible=false};
        prompt.Measure(new Size(double.PositiveInfinity,double.PositiveInfinity));
        double ws=w.WindowScale;
        Canvas.SetLeft(prompt,(screen.Left-r.Left+screen.Width/2)/ws-prompt.DesiredSize.Width/2);
        Canvas.SetTop(prompt,(screen.Top-r.Top)/ws+18);
        layer.Children.Add(prompt);w.Content=layer;
        w.PreviewKeyDown+=(o,e)=>{if(e.Key==Key.Escape){e.Handled=true;EndPicker();}};
        w.PreviewMouseRightButtonDown+=(o,e)=>{e.Handled=true;EndPicker();};
        w.PreviewMouseLeftButtonDown+=(o,e)=>{
            e.Handled=true;
            if(picker!=w||movingClip)return;
            originPixel=Forms.Cursor.Position;
            if(!w.CaptureMouse()){EndPicker();return;}
            movingClip=true;prompt.Visibility=Visibility.Collapsed;
        };
        w.PreviewMouseMove+=(o,e)=>{
            if(picker==w&&movingClip)Mark(NormalizeClip(originPixel,Forms.Cursor.Position),true);
        };
        w.PreviewMouseLeftButtonUp+=(o,e)=>{
            if(picker!=w||!movingClip)return;
            e.Handled=true;
            var chosen=NormalizeClip(originPixel,Forms.Cursor.Position);
            if(!ValidClip(chosen)){EndPicker();return;}

            clipArea=chosen;EndPicker();ClipTip();
        };
        w.LostMouseCapture+=delegate{if(picker==w&&movingClip)EndPicker();};
        w.Deactivated+=delegate{if(picker==w)EndPicker();};
        w.Closed+=delegate{if(picker==w){EndPicker();}};
#if FLOAT_TEST
        w.Left=w.Top=-11000;w.Width=w.Height=60;
#endif
        w.Show();w.Raise();
#if !FLOAT_TEST
        Mouse.UpdateCursor();
#endif
    }
    void ClipCommand(int id){
        if(quitting)return;
        if(id==ClipEscape){if(escapeOn){if(picker!=null)EndPicker();else ClearClip();}return;}
        if(takingClip)return;
        if(typeJob!=null)typeJob.Cancel();
        ClearClip();
        if(id==ClipRedraw){BeginPicker();return;}
        StopTyping();CloseCapacity();
        clipArea=CenterRegion(Forms.Screen.FromPoint(Forms.Cursor.Position).Bounds);
        RestoreClip();ClipTip();
    }
    static BitmapSource GrabRegion(Area area){
        using(var bmp=new Gdi.Bitmap(area.Width,area.Height,Gdi.Imaging.PixelFormat.Format24bppRgb)){
            using(var g=Gdi.Graphics.FromImage(bmp))
                g.CopyFromScreen(area.Location,Pixel.Empty,area.Size,Gdi.CopyPixelOperation.SourceCopy);
            var bits=bmp.LockBits(new Area(Pixel.Empty,area.Size),Gdi.Imaging.ImageLockMode.ReadOnly,bmp.PixelFormat);
            try{
                BitmapSource result=BitmapSource.Create(area.Width,area.Height,96,96,PixelFormats.Bgr24,null,bits.Scan0,bits.Stride*area.Height,bits.Stride);
                result.Freeze();return result;
            }finally{bmp.UnlockBits(bits);}
        }
    }
    void ClipResult(string message){
        if(panel.IsVisible&&!menu)Notice(message);
        else if(trayIcon!=null)trayIcon.ShowBalloonTip(2500,"浮点截图",message,Forms.ToolTipIcon.Info);
    }
    async void TakeClip(){
        if(takingClip||!ValidClip(clipArea)||quitting)return;
        // Bring only the selection forward, without toggling chat or entering typing mode.
        RestoreClip();
        takingClip=true;HideGrips();
        if(clipClose!=null&&clipClose.IsVisible)clipClose.Hide();
        long revision=clipRevision;var region=clipArea;
        try{
            await Dispatcher.Yield(DispatcherPriority.Background);
            if(quitting||revision!=clipRevision||clipArea!=region)return;
#if FLOAT_TEST
            var image=BitmapSource.Create(region.Width,region.Height,96,96,PixelFormats.Bgr24,null,
                new byte[region.Width*region.Height*3],region.Width*3);
            bool copied=true;
#else
            DwmFlush();
            var image=GrabRegion(region);
            bool copied=false;
            for(int i=0;i<4&&!copied;i++){
                if(quitting||revision!=clipRevision)return;
                try{Clipboard.SetImage(image);copied=true;}
                catch(ExternalException){}
                if(!copied)await Task.Delay(45);
            }
#endif
            if(quitting||revision!=clipRevision)return;
            if(outlineVisual!=null){
                outlineVisual.Flash=true;outlineVisual.InvalidateVisual();
                var timer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(250)};
                timer.Tick+=delegate{timer.Stop();outlineVisual.Flash=false;outlineVisual.InvalidateVisual();};timer.Start();
            }
            int before=pics.Count;
            Queue(image,true);
            if(!copied)ClipResult(pics.Count>before?"已附图，剪贴板被占用":"附件未添加，剪贴板被占用");
            else if(pics.Count==before)ClipResult("已复制 · 图片过大");
        }catch(Exception ex){RunLog.Error("截图失败",ex);if(!quitting)ClipResult("截图失败，请重新框选");}
        finally{
            takingClip=false;
            // Confirm captures a frame. Only restore controls for the same selection.
            if(!quitting&&revision==clipRevision)RestoreClip();
        }
    }
    void ClipTip(){
        if(clipButton==null)return;
        clipButton.ToolTip="手动截图 · "+ShortcutHint(ClipRedraw)+"\n居中框选 · "+ShortcutHint(ClipNow);
    }
    Border MakeClipButton(){
        clipButton=IconButton("capture","手动截图",()=>ClipCommand(ClipRedraw));
        clipButton.MouseRightButtonUp+=(o,e)=>{e.Handled=true;ClipCommand(ClipNow);};
        System.Windows.Automation.AutomationProperties.SetName(clipButton,"截图");ClipTip();
        return clipButton;
    }
    void SetupClips(Forms.ContextMenuStrip strip){
        var submenu=new Forms.ToolStripMenuItem("截图");
        clipKeys[0]=BindShortcut(ClipNow);
        clipKeys[1]=BindShortcut(ClipRedraw);
        var item1=submenu.DropDownItems.Add("手动截图",null,
            (o,e)=>Dispatcher.BeginInvoke(new Action(()=>ClipCommand(ClipRedraw)),DispatcherPriority.Background));
        var item0=submenu.DropDownItems.Add("居中框选",null,
            (o,e)=>Dispatcher.BeginInvoke(new Action(()=>ClipCommand(ClipNow)),DispatcherPriority.Background));
        submenu.DropDownOpening+=delegate{
            item1.Text="手动截图    "+ShortcutHint(ClipRedraw);
            item0.Text="居中框选    "+ShortcutHint(ClipNow);
        };
        Privacy.Protect(submenu.DropDown);strip.Items.Add(submenu);
    }
    void CleanupClips(){
        if(clipKeys[0])UnregisterHotKey(petHandle,ClipNow);
        if(clipKeys[1])UnregisterHotKey(petHandle,ClipRedraw);

        HideClipClose();EndPicker();if(outline!=null)outline.Close();if(clipClose!=null)clipClose.Close();if(gripWindow!=null)gripWindow.Close();
    }
}



