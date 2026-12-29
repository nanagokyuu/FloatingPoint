using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Screen = System.Windows.Forms.Screen;
using CursorPos = System.Windows.Forms.Cursor;
using Path = System.IO.Path;
using PxRect = System.Drawing.Rectangle;
using PxPoint = System.Drawing.Point;

partial class WinHelper {
    PxPoint? chatPositionPx;
    void Save()
    {
        try{
            Directory.CreateDirectory(folder);
            var r=pet.PhysicalRect();
            AtomicFile.WriteText(Path.Combine(folder,"position.txt"),String.Join(Environment.NewLine,new[]{r.Left.ToString(),r.Top.ToString(),size.ToString()}));
        }catch(IOException){}catch(UnauthorizedAccessException){}
    }
    static double Limit(double x,double a,double b){return Math.Max(a,Math.Min(b,x));}
    static int LimitInt(int x,int a,int b){return Math.Max(a,Math.Min(b,x));}
    PxRect PhysicalWorkArea(){
        var pr=pet.PhysicalRect();
        return Screen.FromPoint(new PxPoint(pr.Left+pr.Width/2,pr.Top+pr.Height/2)).WorkingArea;
    }
    Rect WorkArea()
    {
        var r=PhysicalWorkArea();
        double s=pet.WindowScale;
        return new Rect(r.X/s,r.Y/s,r.Width/s,r.Height/s);
    }
    void Clamp(){
        var pr=pet.PhysicalRect();
        var a=Screen.FromPoint(new PxPoint(pr.Left+pr.Width/2,pr.Top+pr.Height/2)).WorkingArea;
        double s=FloatWindow.ScaleAtPoint(new PxPoint(a.Left+a.Width/2,a.Top+a.Height/2));
        int side=(int)Math.Round(DotBase*sizes[size]*s);
        int x=LimitInt(pr.Left,a.Left,a.Right-side);
        int y=LimitInt(pr.Top,a.Top,a.Bottom-side);
        pet.SetPhysicalBounds(x,y,side,side);
    }
    void Place()
    {
        var target=PanelPhysicalBounds();
#if FLOAT_TEST
        target.Location=new PxPoint(-11000,-11000);
#endif
        panel.SetPhysicalBounds(target.X,target.Y,target.Width,target.Height);
    }
    PxRect PanelPhysicalBounds(){
        bool chat=!menu||subpage!=null||voicePageRoot!=null;
        var pr=pet.PhysicalRect();
        var a=Screen.FromPoint(new PxPoint(pr.Left+pr.Width/2,pr.Top+pr.Height/2)).WorkingArea;
        double s=FloatWindow.ScaleAtPoint(new PxPoint(pr.Left+pr.Width/2,pr.Top+pr.Height/2));
        if(chat&&chatPositionPx.HasValue){
            var pos=chatPositionPx.Value;
            s=FloatWindow.ScaleAtPoint(pos);
            int estW=(int)Math.Round(chatWidth*s),estH=(int)Math.Round(chatHeight*s);
            a=Screen.FromPoint(new PxPoint(pos.X+estW/2,pos.Y+estH/2)).WorkingArea;
            s=FloatWindow.ScaleAtPoint(new PxPoint(a.Left+a.Width/2,a.Top+a.Height/2));
        }
        int w=Math.Min((int)Math.Round((chat?chatWidth:294)*s),a.Width);
        int h=Math.Min((int)Math.Round((chat?chatHeight:270)*s),a.Height);
        int x=pr.Left+pr.Width/2-w/2;
        int y=pr.Top-h+(int)Math.Round(2*s);
        if(chat&&chatPositionPx.HasValue){
            x=chatPositionPx.Value.X;y=chatPositionPx.Value.Y;
        }else if(y<a.Top){
            y=pr.Bottom-(int)Math.Round(2*s);
            if(y+h>a.Bottom){
                y=pr.Top+pr.Height/2-h/2;
                x=pr.Right+w<=a.Right?pr.Right:pr.Left-w;
            }
        }
        return new PxRect(LimitInt(x,a.Left,a.Right-w),LimitInt(y,a.Top,a.Bottom-h),w,h);
    }
    UIElement WithGrips(UIElement root)
    {
        var grid=new Grid();grid.Children.Add(Frame(root));
        for(int x=-1;x<=1;x++)for(int y=-1;y<=1;y++){
            if(x==0&&y==0)continue;
            bool corner=x*y!=0;
            var hit=new Border{Background=Brushes.Transparent,
                HorizontalAlignment=x<0?HorizontalAlignment.Left:x>0?HorizontalAlignment.Right:HorizontalAlignment.Stretch,
                VerticalAlignment=y<0?VerticalAlignment.Top:y>0?VerticalAlignment.Bottom:VerticalAlignment.Stretch,
                Margin=new Thickness(x==0?23:4,y==0?23:4,x==0?23:4,y==0?23:4)};
            if(x!=0)hit.Width=corner&&y<0?12:corner?19:12;
            if(y!=0)hit.Height=y<0?8:corner?19:12;
            if(x==1&&y==1)hit.Child=new System.Windows.Shapes.Path{Data=Geometry.Parse("M 0,7 L 7,0 M 4,8 L 8,4"),
                Stroke=ColorOf("#BDBDBD"),StrokeThickness=1.4};
            Grip(hit,x,y,x==0?Cursors.SizeNS:y==0?Cursors.SizeWE:x==y?Cursors.SizeNWSE:Cursors.SizeNESW);
            grid.Children.Add(hit);
        }
        return grid;
    }
    void Grip(Border target,int x,int y,Cursor cursor)
    {
        target.Cursor=cursor;
        PxRect startRect=PxRect.Empty;
        PxPoint from=PxPoint.Empty;
        target.MouseLeftButtonDown+=(o,e)=>{
            e.Handled=true;from=CursorPos.Position;
            startRect=panel.PhysicalRect();target.CaptureMouse();
        };
        target.MouseMove+=(o,e)=>{
            if(!target.IsMouseCaptured||Mouse.LeftButton!=MouseButtonState.Pressed)return;
            var p=CursorPos.Position;
            LayoutChatPhysical(startRect,x,y,p.X-from.X,p.Y-from.Y);
        };
        target.MouseLeftButtonUp+=(o,e)=>{
            if(!target.IsMouseCaptured)return;
            e.Handled=true;target.ReleaseMouseCapture();
            if(!chatPositionPx.HasValue)return;
            Place();Refresh();
            try{
                Directory.CreateDirectory(folder);
                var r=panel.PhysicalRect();
                AtomicFile.WriteText(Path.Combine(folder,"chat-size.txt"),String.Join(Environment.NewLine,new[]{Math.Round(chatWidth).ToString(),
                    Math.Round(chatHeight).ToString(),r.Left.ToString(),r.Top.ToString()}));
            }catch(IOException){}catch(UnauthorizedAccessException){}
        };
    }
    void LayoutChatPhysical(PxRect r,int x,int y,int dx,int dy)
    {
        var center=new PxPoint(r.Left+r.Width/2+(x==0?dx:0),r.Top+r.Height/2+(y==0?dy:0));
        var bounds=Screen.FromPoint(center).WorkingArea;
        double s=FloatWindow.ScaleAtPoint(center);
        int minW=(int)Math.Round(260*s),minH=(int)Math.Round(200*s);
        int left=r.Left,top=r.Top,right=r.Right,bottom=r.Bottom;
        if(x==0&&y==0){left+=dx;right+=dx;top+=dy;bottom+=dy;}
        if(x<0)left=LimitInt(left+dx,bounds.Left,right-minW);
        if(x>0)right=LimitInt(right+dx,left+minW,bounds.Right);
        if(y<0)top=LimitInt(top+dy,bounds.Top,bottom-minH);
        if(y>0)bottom=LimitInt(bottom+dy,top+minH,bounds.Bottom);
        chatPositionPx=new PxPoint(left,top);
        panel.SetPhysicalBounds(left,top,right-left,bottom-top);
        double ns=panel.WindowScale;
        chatWidth=(right-left)/ns;chatHeight=(bottom-top)/ns;
        Refresh();
    }
}
