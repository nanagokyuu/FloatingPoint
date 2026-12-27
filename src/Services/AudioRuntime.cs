using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Threading;
using System.Threading.Tasks;
using System.Diagnostics;
using System.Text;
using System.Reflection;
using NAudio.CoreAudioApi;
using NAudio.Wave;
using System.Media;

sealed class VoiceCapture : IDisposable {
    WasapiCapture device;
    readonly MemoryStream audio=new MemoryStream();
    WaveFileWriter writer;
    readonly TaskCompletionSource<byte[]> stopped=new TaskCompletionSource<byte[]>(TaskCreationOptions.RunContinuationsAsynchronously);
    bool closing;
    public Task<byte[]> Done {get{return stopped.Task;}}
    public void Start(){
        device=new WasapiLoopbackCapture();
        device.WaveFormat=new WaveFormat(16000,16,1);
        writer=new WaveFileWriter(audio,device.WaveFormat);
        device.DataAvailable+=(s,e)=>{if(e.BytesRecorded>0)writer.Write(e.Buffer,0,e.BytesRecorded);};
        device.RecordingStopped+=(s,e)=>{
            try{
                writer.Dispose();writer=null;
                if(e.Exception!=null)stopped.TrySetException(e.Exception);
                else stopped.TrySetResult(audio.ToArray());
            }catch(Exception err){stopped.TrySetException(err);}
        };
        device.StartRecording();
    }
    public void Stop(){if(!closing){closing=true;device.StopRecording();}}
    public void Dispose(){if(device!=null)device.Dispose();if(writer!=null)writer.Dispose();audio.Dispose();}
}
static class VoiceText {
    static Process worker;
    static DateTime idle;
    public static void Warm(bool cpu=false){
        if(worker!=null&&!worker.HasExited)return;
        Release();
        string python=SpeechPack.ExistingPython();
        if(!File.Exists(python))throw new ApplicationException("未找到本地转写环境");
        string script;
        using(var r=new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream("speech.py")))script=r.ReadToEnd();
        var start=new ProcessStartInfo(python,"-I -c \""+script+"\""+(SpeechPack.Installed?" --bundled":cpu?" --cpu":"")){
            CreateNoWindow=true,UseShellExecute=false,RedirectStandardInput=true,RedirectStandardOutput=true,
            RedirectStandardError=true,StandardOutputEncoding=Encoding.UTF8,StandardErrorEncoding=Encoding.UTF8,
            WorkingDirectory=Path.GetDirectoryName(python)};
        worker=Process.Start(start);worker.BeginErrorReadLine();idle=DateTime.UtcNow;
    }
    public static void Cool(){if(worker!=null&&(DateTime.UtcNow-idle).TotalMinutes>=3)Release();}
    public static void Release(){
        var p=worker;worker=null;if(p==null)return;
        try{if(!p.HasExited)p.Kill();}catch{}p.Dispose();
    }
    public static async Task<string> ConvertSpeech(byte[] audio,CancellationToken cancel){
        for(int attempt=0;attempt<2;attempt++){
            cancel.ThrowIfCancellationRequested();
            try{
                Warm(attempt>0);
                var proc=worker;
                using(cancel.Register(()=>{try{if(!proc.HasExited)proc.Kill();}catch{}})){
                    var stream=proc.StandardInput.BaseStream;
                    await stream.WriteAsync(BitConverter.GetBytes(audio.Length),0,4,cancel);
                    await stream.WriteAsync(audio,0,audio.Length,cancel);
                    await stream.FlushAsync(cancel);
                    var line=await proc.StandardOutput.ReadLineAsync();
                    cancel.ThrowIfCancellationRequested();
                    if(line==null||!line.StartsWith("OK "))throw new IOException();
                    idle=DateTime.UtcNow;
                    return Encoding.UTF8.GetString(Convert.FromBase64String(line.Substring(3))).Trim();
                }
            }catch{Release();cancel.ThrowIfCancellationRequested();if(attempt!=0)throw;}
        }
        throw new ApplicationException("离线转写失败");
    }
}
