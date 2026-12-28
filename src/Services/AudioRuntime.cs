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
