using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

partial class WinHelper {
    Action finishTransition;
    void FinishTransition(){
        var end=finishTransition;finishTransition=null;
        if(end!=null)end();
    }
    static void OpenShell(FrameworkElement shell){
        if(!SystemParameters.ClientAreaAnimation)return;
        var scale=new ScaleTransform(1,1);
        shell.RenderTransformOrigin=new Point(.5,.5);shell.RenderTransform=scale;
        var grow=new DoubleAnimation(.945,1,TimeSpan.FromMilliseconds(205)){
            EasingFunction=new CubicEase{EasingMode=EasingMode.EaseOut},FillBehavior=FillBehavior.Stop};
        scale.BeginAnimation(ScaleTransform.ScaleXProperty,grow);
        scale.BeginAnimation(ScaleTransform.ScaleYProperty,grow);
    }
    void SwitchPage(Grid host,FrameworkElement previous,FrameworkElement next,int direction){
        FinishTransition();
        next.Visibility=Visibility.Visible;next.IsHitTestVisible=true;
        previous.IsHitTestVisible=false;
        Action end=()=>{
            previous.BeginAnimation(UIElement.OpacityProperty,null);
            previous.RenderTransform=Transform.Identity;
            if(previous==chatPageRoot)previous.Visibility=Visibility.Hidden;
            else host.Children.Remove(previous);
            previous.IsHitTestVisible=true;
            next.BeginAnimation(UIElement.OpacityProperty,null);next.RenderTransform=Transform.Identity;
        };
        if(!panel.IsVisible||!SystemParameters.ClientAreaAnimation){end();return;}
        finishTransition=end;
        var away=new TranslateTransform();var enter=new TranslateTransform();
        previous.RenderTransform=away;next.RenderTransform=enter;
        Panel.SetZIndex(previous,0);Panel.SetZIndex(next,1);
        var ease=new CubicEase{EasingMode=EasingMode.EaseOut};
        var duration=TimeSpan.FromMilliseconds(200);
        away.BeginAnimation(TranslateTransform.XProperty,new DoubleAnimation(0,-12*direction,duration){EasingFunction=ease});
        enter.BeginAnimation(TranslateTransform.XProperty,new DoubleAnimation(next==chatPageRoot?0:22*direction,0,duration){EasingFunction=ease});
        previous.BeginAnimation(UIElement.OpacityProperty,new DoubleAnimation(1,0,TimeSpan.FromMilliseconds(102)));
        var fade=new DoubleAnimation(0,1,duration){EasingFunction=new QuadraticEase{EasingMode=EasingMode.EaseOut}};
        fade.Completed+=delegate{if(finishTransition==end)FinishTransition();};
        next.BeginAnimation(UIElement.OpacityProperty,fade);
    }
    // Animate content only. Keep click targets, window position and size stable.
    static void Reveal(FrameworkElement content,double dx=0,double dy=4){
        if(!SystemParameters.ClientAreaAnimation)return;
        var duration=TimeSpan.FromMilliseconds(155);
        var ease=new CubicEase{EasingMode=EasingMode.EaseOut};
        var slide=new TranslateTransform();
        content.RenderTransform=slide;
        var axis=dx==0?TranslateTransform.YProperty:TranslateTransform.XProperty;
        slide.BeginAnimation(axis,new DoubleAnimation(dx==0?dy:dx,0,duration){EasingFunction=ease,FillBehavior=FillBehavior.Stop});
        content.BeginAnimation(UIElement.OpacityProperty,new DoubleAnimation(.34,1,duration){EasingFunction=ease,FillBehavior=FillBehavior.Stop});
    }
}
