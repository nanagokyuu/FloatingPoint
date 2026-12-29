using System;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Interop;
using Forms = System.Windows.Forms;

// Tray icon, global shortcuts, and "close = minimize to tray".
partial class WinHelper
{
    [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr h, int id, uint modifiers, uint vk);
    [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr h, int id);
    const uint ShortcutModifiers=0x4003; // Control + Alt, no key auto-repeat
    const int HotkeyId = 1, WmHotkey = 0x0312;
    Forms.NotifyIcon trayIcon;
    EventWaitHandle wake;            // a second launch sets it: bring the running one back
    volatile bool quitting;
    bool exitWarned, hotkeyOn;
    IntPtr petHandle;

    sealed class NeutralTray : Forms.ProfessionalColorTable {
        public override System.Drawing.Color MenuItemSelected {get{return System.Drawing.Color.WhiteSmoke;}}
        public override System.Drawing.Color MenuItemBorder {get{return System.Drawing.Color.Gainsboro;}}
    }
    void SetupTray(IntPtr handle)
    {
        petHandle = handle;
        HwndSource.FromHwnd(handle).AddHook(HotkeyFilter);
        LoadShortcuts();hotkeyOn=BindShortcut(HotkeyId);
        System.Drawing.Icon icon;
        try { icon = System.Drawing.Icon.ExtractAssociatedIcon(Assembly.GetExecutingAssembly().Location); }
        catch (Exception) { icon = System.Drawing.SystemIcons.Application; }
        var strip = new Forms.ContextMenuStrip{Renderer=new Forms.ToolStripProfessionalRenderer(new NeutralTray()),ShowImageMargin=false};
        var chatItem=strip.Items.Add("打开聊天", null, (o, e) => Bring());
        strip.Items.Add("显示 / 隐藏浮点", null, (o, e) => TogglePet());
        Privacy.Protect(strip);SetupClips(strip);
        voiceKeyOn=BindShortcut(VoiceKey);
        var voiceItem=strip.Items.Add("录音控制条",null,(o,e)=>ToggleVoiceBar());
        var inputModeItem=strip.Items.Add("输入模式：无焦点钩子",null,(o,e)=>{
            SaveInputMode(!standardInput);
            if(panel.IsVisible&&!menu)Notice(standardInput?"已切换为标准焦点输入（原生输入法）":"已切换为无焦点钩子输入");
        });
        strip.Opening+=delegate{
            chatItem.Text="打开聊天    "+ShortcutHint(HotkeyId);
            voiceItem.Text="录音控制条    "+ShortcutHint(VoiceKey);
            inputModeItem.Text=standardInput?"输入模式：标准焦点（点击切无焦点）":"输入模式：无焦点钩子（点击切标准）";
        };
        strip.Items.Add(new Forms.ToolStripSeparator());
        strip.Items.Add("退出", null, (o, e) => ExitApp());
        trayIcon = new Forms.NotifyIcon { Icon = icon, Text = "浮点", ContextMenuStrip = strip, Visible = true };
        trayIcon.MouseClick += (o, e) => { if (e.Button == Forms.MouseButtons.Left) Bring(); };
        if (!hotkeyOn&&chords[0]!=0) trayIcon.ShowBalloonTip(4000, "浮点", Shortcut(HotkeyId)+" 已被占用，可在其他 → 快捷键中修改。", Forms.ToolTipIcon.Info);
        var signal = wake;
        if (signal != null) {
            var t = new Thread(() => {
                try { while (!quitting) { signal.WaitOne(); if (quitting) break; Dispatcher.BeginInvoke(new Action(Bring)); } }
                catch (Exception) { }
            }) { IsBackground = true, Name = "FloatWake" };
            t.Start();
        }
    }

    IntPtr HotkeyFilter(IntPtr h, int msg, IntPtr w, IntPtr l, ref bool handled)
    {
        if(msg==WmHotkey&&TypeCommand(w.ToInt32())){handled=true;return IntPtr.Zero;}
        if(msg==WmHotkey&&w.ToInt32()==VoiceKey){
            handled=true;Dispatcher.BeginInvoke(new Action(ToggleVoiceBar));return IntPtr.Zero;
        }
        if(msg==WmHotkey&&w.ToInt32()>=ClipNow&&w.ToInt32()<=ClipEscape){
            handled=true;int id=w.ToInt32();Dispatcher.BeginInvoke(new Action(()=>ClipCommand(id)));return IntPtr.Zero;
        }
        if (msg == WmHotkey && w.ToInt32() == HotkeyId)
        {
            handled = true;
            ToggleChat();
        }
        return IntPtr.Zero;
    }

    void ToggleVoiceBar(){
        if(quitting)return;
        if(VoiceBusy){
            DrawBadge();PositionVoice();voiceBadge.Raise();return;
        }
        badgeOpen=!(voiceBadge!=null&&voiceBadge.IsVisible&&!voiceBadge.Covered());
        DrawBadge();
    }
    void SummonVoice(){
        if(quitting)return;
        if(picker!=null)EndPicker();
        StopTyping();CloseCapacity();ShowPet();pet.Raise();
        if(voicePageRoot!=null){
            if(!panel.IsVisible){panel.Show();ReloadVoices();}
        }else VoicePage();
        panel.Raise();RestoreClip();
        if(voiceBadge!=null&&voiceBadge.IsVisible)voiceBadge.Raise();
    }
    // Y toggles the whole panel, including subpages and covered windows.
    void ToggleChat(){
        if(quitting)return;
        if(picker!=null)EndPicker();
        if(panel.IsVisible){CloseChat();return;}
        Summon();
    }
    void Summon(){
        ShowPet();pet.Raise();
        if(panel.IsVisible&&!menu){panel.Raise();RestoreClip();}
        else Chat();
        StartTyping();
    }
    // Tray click or a second launch: the dot comes back too.
    void Bring() { Summon(); }
    void ShowPet() { if (!pet.IsVisible) { pet.Show(); pet.Raise(); } }
    void TogglePet() { if (pet.IsVisible) MinimizeToTray(); else ShowPet(); }
    void CloseChat(){HidePanel();ShowPet();pet.Raise();}
    void MinimizeToTray() { if(typeJob!=null)typeJob.Cancel();if(typeBubble!=null)typeBubble.Hide();HidePanel();pet.Hide(); }

    void KeepAlive(object sender, System.ComponentModel.CancelEventArgs e)
    {
        if (quitting) return;
        e.Cancel = true;
        if(sender==panel)CloseChat();else MinimizeToTray();
    }

    void ExitApp()
    {
        if(pending!=null)pending.Cancel();
        if(recording!=null){exitAfterRecording=true;EndVoice(false);return;}
        if (!SaveDraft() && !exitWarned) { exitWarned = true; Notice("对话保存失败，再点一次退出会丢弃未保存的内容。"); return; }
        Save(); quitting = true;
        if (pending != null) pending.Cancel();
        Shutdown();
    }

    protected override void OnSessionEnding(SessionEndingCancelEventArgs e) { quitting = true; base.OnSessionEnding(e); }

    void CleanupTray()
    {
        quitting = true;
        if(voiceKeyOn)UnregisterHotKey(petHandle,VoiceKey);
        CleanupClips();
        if (wake != null) wake.Set();
        if (hotkeyOn) { UnregisterHotKey(petHandle, HotkeyId); hotkeyOn = false; }
        if (trayIcon != null) { trayIcon.Visible = false; trayIcon.Dispose(); trayIcon = null; }
    }
}
