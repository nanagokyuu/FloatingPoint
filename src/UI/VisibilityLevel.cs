using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;


partial class WinHelper {
    int visibilityLevel=50;
    static readonly SolidColorBrush Hairline=new SolidColorBrush();
    readonly SolidColorBrush paper=new SolidColorBrush(),rim=new SolidColorBrush(),activeRim=new SolidColorBrush();
    readonly SolidColorBrush controlInk=new SolidColorBrush();
    // Keep the original per-layer preferences as the midpoint. Fade surfaces first.
    double Curve(double low,double normal,double high,double power){
        double x=(visibilityLevel-50)/50.0;
        if(x<0)return low+(normal-low)*Math.Pow(1+x,power);
        return normal+(high-normal)*x*x*(3-2*x);
    }
    static bool Light(Color c){return Brightness(c)>142;}
    static Color Shade(string hex){return ((SolidColorBrush)ColorOf(hex)).Color;}
    static Color AlphaColor(Color color,double alpha){
        color.A=(byte)Math.Round(Limit(alpha,0,255));return color;
    }
    static double Brightness(Color c){return .299*c.R+.587*c.G+.114*c.B;}
    static Color Mix(Color c,Color target,double amount){
        return Color.FromArgb(c.A,(byte)Math.Round(c.R+(target.R-c.R)*amount),
            (byte)Math.Round(c.G+(target.G-c.G)*amount),(byte)Math.Round(c.B+(target.B-c.B)*amount));
    }
    Color TextTone(string value,double floor){
        Color c=Shade(value),bg=Shade(chatColor);
        // Transparent glass reveals an unknown desktop. Use a two-sided neutral tone
        // at the low end, then progressively restore the chosen hue.
        if(visibilityLevel<50){
            double fade=Curve(1,0,0,1.6);
            var neutral=Color.FromRgb(124,126,129);
            var low=Mix(c,neutral,.88);
            // Interpolate premultiplied color to avoid a mid-drag contrast spike.
            double a=Math.Max(floor,c.A);
            double opacity=c.A+(a-c.A)*fade;
            return AlphaColor(Mix(c,low,a*fade/Math.Max(1,opacity)),opacity);
        }
        // Keep the original tint at the midpoint; prevent pale-on-pale at full glass.
        double contrast=Math.Abs(Brightness(bg)-Brightness(c));
        double boost=Curve(0,0,1,1)*(Light(bg)==Light(c)?1:Limit((165-contrast)/95,0,1));
        return AlphaColor(Mix(c,Light(bg)?Colors.Black:Colors.White,boost),Curve(0,c.A,255,1));
    }
    void UpdateVisibility(){
        var chat=TextTone(chatTextColor,222);
        var ui=TextTone(systemTextColor,190);
        ChatInk.Color=chat;SystemInk.Color=ui;
        controlInk.Color=AlphaColor(ui,Math.Max(215,(int)ui.A));
        Color bg=Shade(chatColor);
        // One alpha step keeps empty areas of a layered window clickable.
        paper.Color=AlphaColor(bg,Curve(1,Math.Max(1,(int)bg.A),255,2.15));
        var edge=Light(ui)?Colors.White:Color.FromRgb(85,85,85);
        Hairline.Color=AlphaColor(edge,Curve(12,57,114,1.7));
        rim.Color=AlphaColor(edge,Curve(26,69,142,1.45));
        activeRim.Color=AlphaColor(edge,Curve(74,131,202,1.3));
        if(voiceBadge!=null){
            var badge=voiceBadge.Content as Border;
            if(badge!=null)badge.Background=BadgeBrush();
        }
    }
    Brush BadgeBrush(){return new SolidColorBrush(AlphaColor(Color.FromRgb(41,41,41),Curve(166,235,255,1.8)));}
    void SetVisibilityLevel(int value){
        value=Math.Max(0,Math.Min(100,value));
        if(value==visibilityLevel)return;
        visibilityLevel=value;ApplyColors();
    }
    FrameworkElement VisibilityBar(){
        var row=new DockPanel{Height=28,Margin=new Thickness(8,0,9,0)};
        var track=new Grid{Background=Brushes.Transparent,Cursor=Cursors.Hand};
        System.Windows.Automation.AutomationProperties.SetName(track,"显性程度");
        var fill=new Border{Background=controlInk,Height=3,CornerRadius=new CornerRadius(2),
            HorizontalAlignment=HorizontalAlignment.Left,Margin=new Thickness(6,0,0,0)};
        var thumb=new Border{Width=12,Height=12,CornerRadius=new CornerRadius(6),Background=controlInk,
            BorderThickness=new Thickness(1),HorizontalAlignment=HorizontalAlignment.Left};
        track.Children.Add(new Border{Height=3,CornerRadius=new CornerRadius(2),Background=controlInk,Opacity=.23,Margin=new Thickness(6,0,6,0)});
        track.Children.Add(fill);track.Children.Add(thumb);
        Action sync=()=>{
            double pos=Math.Max(0,track.ActualWidth-12)*visibilityLevel/100.0;
            fill.Width=pos;thumb.Margin=new Thickness(pos,0,0,0);
            thumb.BorderBrush=Light(controlInk.Color)?Brushes.Black:Brushes.White;
            track.ToolTip=visibilityLevel+"% · 双击复位";
        };
        foreach(int level in new[]{0,100}){
            var end=IconButton(level==0?"eyeOff":"eye",level==0?"隐 · 0%":"显 · 100%",
                ()=>{SetVisibilityLevel(level);sync();SaveColors();});
            end.Height=end.Width=27;
            var glyph=(System.Windows.Shapes.Path)end.Child;
            glyph.Stroke=controlInk;
            end.Child=null;
            end.Child=new Viewbox{Width=16,Height=16,Child=new Canvas{Width=18,Height=18,Children={glyph}},IsHitTestVisible=false};
            Add(row,end,level==0?Dock.Left:Dock.Right);
        }
        row.Children.Add(track);
        Action<MouseEventArgs> move=e=>{
            double f=(e.GetPosition(track).X-6)/Math.Max(1,track.ActualWidth-12);
            int n=(int)Math.Round(Limit(f,0,1)*100);
            SetVisibilityLevel(Math.Abs(n-50)<=1?50:n);sync();
        };
        track.SizeChanged+=delegate{sync();};
        track.MouseLeftButtonDown+=(o,e)=>{
            e.Handled=true;
            if(e.ClickCount==2){SetVisibilityLevel(50);sync();SaveColors();return;}
            track.CaptureMouse();move(e);
        };
        track.MouseMove+=(o,e)=>{if(track.IsMouseCaptured&&e.LeftButton==MouseButtonState.Pressed)move(e);};
        track.MouseLeftButtonUp+=(o,e)=>{e.Handled=true;if(track.IsMouseCaptured)track.ReleaseMouseCapture();};
        track.LostMouseCapture+=delegate{SaveColors();};
        return row;
    }
}
