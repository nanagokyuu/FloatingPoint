using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;

// Windows display affinity is best effort. Never change another process's windows.
static class Privacy {
    const uint Exclude=0x11,Black=1;
    static readonly uint pid=(uint)Process.GetCurrentProcess().Id;
    static readonly Callback events=OnWindow;
    static readonly Enumerator scan=CheckWindow;
    static IntPtr watcher;
    static bool tooltipHandler;
    delegate void Callback(IntPtr hook,uint ev,IntPtr hwnd,int obj,int child,uint thread,uint time);
    delegate bool Enumerator(IntPtr h,IntPtr state);
    [DllImport("user32.dll")]static extern bool SetWindowDisplayAffinity(IntPtr h,uint value);
    [DllImport("user32.dll")]static extern bool GetWindowDisplayAffinity(IntPtr h,out uint value);
    [DllImport("user32.dll")]static extern IntPtr GetAncestor(IntPtr h,uint flags);
    [DllImport("user32.dll")]static extern uint GetWindowThreadProcessId(IntPtr h,out uint process);
    [DllImport("user32.dll")]static extern IntPtr SetWinEventHook(uint min,uint max,IntPtr module,Callback cb,uint process,uint thread,uint flags);
    [DllImport("user32.dll")]static extern bool UnhookWinEvent(IntPtr hook);
    [DllImport("user32.dll")]static extern bool EnumWindows(Enumerator cb,IntPtr state);
    [DllImport("user32.dll")]static extern bool IsWindowVisible(IntPtr h);

    static bool Own(IntPtr h){
        uint owner;
        return h!=IntPtr.Zero&&GetWindowThreadProcessId(h,out owner)!=0&&owner==pid&&GetAncestor(h,2)==h;
    }
    internal static uint Affinity(IntPtr h){
        uint value;return GetWindowDisplayAffinity(h,out value)?value:0;
    }
    public static bool Hide(IntPtr h){
        if(!Own(h))return false;
        if(Affinity(h)==Exclude)return true;
        if(SetWindowDisplayAffinity(h,Exclude))return true;
        return Affinity(h)==Black||SetWindowDisplayAffinity(h,Black);
    }
    public static bool IsHidden(IntPtr h){return Affinity(h)!=0;}
    static void ApplySource(System.Windows.Media.Visual visual){
        var source=PresentationSource.FromVisual(visual) as HwndSource;
        if(source!=null&&!source.IsDisposed)Hide(source.Handle);
    }
    public static void Open(Popup popup){
        // Hold only the first paint until the popup has its own HWND.
        // Show normally even when display affinity is unavailable.
        var content=popup.Child;
        var shell=new Border{Opacity=0};
        popup.Child=null;shell.Child=content;popup.Child=shell;
        PresentationSource.AddSourceChangedHandler(shell,(o,e)=>{
            var h=e.NewSource as HwndSource;
            if(h!=null&&!h.IsDisposed)Hide(h.Handle);
        });
        popup.Opened+=delegate{try{ApplySource(shell);}finally{shell.Opacity=1;}};
        popup.Closed+=delegate{shell.Opacity=0;};
        popup.IsOpen=true;
    }
    public static void Protect(Window window){
        window.SourceInitialized+=delegate{Hide(new WindowInteropHelper(window).Handle);};
    }
    public static void Protect(System.Windows.Forms.ToolStripDropDown menu){
        menu.HandleCreated+=delegate{Hide(menu.Handle);};
        menu.Opening+=delegate{Hide(menu.Handle);};
        if(menu.IsHandleCreated)Hide(menu.Handle);
    }
    static void OnWindow(IntPtr hook,uint ev,IntPtr hwnd,int obj,int child,uint thread,uint time){
        if(obj==0&&child==0&&(ev==0x8000||ev==0x8002))Hide(hwnd);
    }
    static bool CheckWindow(IntPtr h,IntPtr ignored){
        if(IsWindowVisible(h))Hide(h);
        return true;
    }
    public static void Recheck(){
        EnumWindows(scan,IntPtr.Zero);
    }
    public static void Watch(){
        if(!tooltipHandler){
            EventManager.RegisterClassHandler(typeof(ToolTip),ToolTip.OpenedEvent,
                new RoutedEventHandler((o,e)=>ApplySource((ToolTip)o)),true);
            tooltipHandler=true;
        }
        if(watcher==IntPtr.Zero)watcher=SetWinEventHook(0x8000,0x8002,IntPtr.Zero,events,pid,0,0);
        Recheck();
    }
    public static void Stop(){
        if(watcher!=IntPtr.Zero){UnhookWinEvent(watcher);watcher=IntPtr.Zero;}
    }
#if FLOAT_TEST
    internal static bool SimulateLoss(IntPtr h){return Own(h)&&SetWindowDisplayAffinity(h,0);}
#endif
}
