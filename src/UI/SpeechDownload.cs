using System;
using System.Drawing;
using System.Windows.Forms;
using System.Threading;
using System.Threading.Tasks;

static class SpeechDownload {
    static Form active;
    public static bool Show(bool start=false){
        if(SpeechPack.Installed)return true;
        if(active!=null){active.Activate();return false;}
        using(var f=new Form{Text="浮点   /   离线转写",Font=new Font("Microsoft YaHei UI",10),BackColor=Color.White,
            StartPosition=FormStartPosition.CenterScreen,FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,MinimizeBox=false,TopMost=true})
        using(var timer=new System.Windows.Forms.Timer{Interval=150}){
            active=f;
            f.ClientSize=new Size(400,210);
            f.HandleCreated+=delegate{Privacy.Hide(f.Handle);};
            var heading=new Label{Text="Whisper Medium",Font=new Font(f.Font.FontFamily,15,FontStyle.Bold),Left=20,Top=16,AutoSize=true};
            var label=new Label{Text="下载约 1.63 GB，请预留 2.5 GB 空间。\n跳过后仍可录音和回放。",Left=21,Top=61,Width=364,Height=52};
            var bar=new ProgressBar{Left=24,Top=118,Width=350,Height=6};
            var skip=new Button{Text="暂不安装",Left=134,Top=148,Width=115,Height=38};
            var go=new Button{Text="下载并安装",Left=258,Top=148,Width=116,Height=38};
            f.Controls.AddRange(new Control[]{heading,label,bar,skip,go});
            CancellationTokenSource stop=null;
            Task job=null;
            f.FormClosing+=(o,e)=>{if(job!=null){stop.Cancel();label.Text="正在暂停…";e.Cancel=true;}};
            skip.Click+=delegate{f.Close();};
            go.Click+=delegate{
                if(job!=null)return;
                stop=new CancellationTokenSource();
                go.Enabled=false;skip.Text="暂停并关闭";
                job=Task.Run(()=>SpeechPack.Install(stop.Token));timer.Start();
            };
            timer.Tick+=delegate{
                label.Text=SpeechPack.Status;bar.Value=SpeechPack.Percent;
                if(!job.IsCompleted)return;
                timer.Stop();
                var error=job.Exception;
                bool cancelled=stop.IsCancellationRequested||job.IsCanceled;
                job=null;stop.Dispose();
                if(cancelled){f.Close();return;}
                if(error==null){f.DialogResult=DialogResult.OK;return;}
                label.Text="安装未完成，请检查网络和磁盘空间。\n已保留下载进度。";
                go.Enabled=true;go.Text="重试";skip.Text="关闭";
            };
            if(start)f.Shown+=delegate{go.PerformClick();};
            try{return f.ShowDialog()==DialogResult.OK;}
            finally{active=null;}
        }
    }
}
