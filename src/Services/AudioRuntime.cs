using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using NAudio.CoreAudioApi;
using NAudio.Wave;

sealed class VoiceCapture : IDisposable {
    static readonly Guid SubTypeFloat=new Guid("00000003-0000-0010-8000-00aa00389b71");
    static readonly Guid SubTypePcm=new Guid("00000001-0000-0010-8000-00aa00389b71");
    readonly object ioGate=new object();
    WasapiCapture device;
    FileStream stream;
    WaveFileWriter writer;
    readonly TaskCompletionSource<long> stopped=new TaskCompletionSource<long>(TaskCreationOptions.RunContinuationsAsynchronously);
    bool closing,resample,disposed;
    WaveFormat sourceFormat;
    double sampleCursor;
    public Task<long> Done {get{return stopped.Task;}}

    internal static bool IsFloatFormat(WaveFormat fmt){
        if(fmt.Encoding==WaveFormatEncoding.IeeeFloat)return true;
        var ext=fmt as WaveFormatExtensible;
        return ext!=null&&ext.SubFormat==SubTypeFloat;
    }
    internal static bool IsPcmFormat(WaveFormat fmt){
        if(fmt.Encoding==WaveFormatEncoding.Pcm)return true;
        var ext=fmt as WaveFormatExtensible;
        return ext!=null&&ext.SubFormat==SubTypePcm;
    }

    public void Start(string partPath,bool microphone=false){
        var target=new WaveFormat(16000,16,1);
        stream=new FileStream(partPath,FileMode.Create,FileAccess.Write,FileShare.None,16384);
        writer=new WaveFileWriter(stream,target);
        try{
            device=microphone?new WasapiCapture():new WasapiLoopbackCapture();
            device.WaveFormat=target;
            BindAndStart();
        }catch(UnauthorizedAccessException){
            Dispose();
            throw new ApplicationException("麦克风访问被拒绝，请在 Windows 隐私设置中允许桌面应用访问麦克风。");
        }catch{
            if(device!=null){try{device.Dispose();}catch{}device=null;}
            try{
                device=microphone?new WasapiCapture():new WasapiLoopbackCapture();
                sourceFormat=device.WaveFormat;
                resample=true;
                BindAndStart();
            }catch(UnauthorizedAccessException){
                Dispose();
                throw new ApplicationException("麦克风访问被拒绝，请在 Windows 隐私设置中允许桌面应用访问麦克风。");
            }
        }
    }
    void BindAndStart(){
        device.DataAvailable+=(s,e)=>{
            if(e.BytesRecorded<=0)return;
            lock(ioGate){
                if(disposed||writer==null)return;
                if(!resample)writer.Write(e.Buffer,0,e.BytesRecorded);
                else WriteResampledLocked(e.Buffer,e.BytesRecorded);
            }
        };
        device.RecordingStopped+=(s,e)=>{
            try{
                long size=0;
                lock(ioGate){
                    if(writer!=null){writer.Flush();size=stream.Length;writer.Dispose();writer=null;stream=null;}
                    else if(stream!=null){size=stream.Length;stream.Dispose();stream=null;}
                }
                if(e.Exception!=null)stopped.TrySetException(e.Exception);
                else stopped.TrySetResult(size);
            }catch(Exception err){stopped.TrySetException(err);}
        };
        device.StartRecording();
    }
    internal static byte[] ResampleTo16kMono(byte[] buf,int count,WaveFormat fmt,ref double cursor){
        int channels=Math.Max(1,fmt.Channels);
        int bps=fmt.BitsPerSample/8;
        int frameBytes=channels*bps;
        if(frameBytes<=0)return new byte[0];
        int frames=count/frameBytes;
        if(frames<=0)return new byte[0];
        bool isFloat=IsFloatFormat(fmt)&&bps==4;
        bool isPcm=IsPcmFormat(fmt);
        if(!isFloat&&!isPcm)return new byte[0];
        var mono=new float[frames];
        for(int i=0;i<frames;i++){
            float sum=0;
            int offset=i*frameBytes;
            for(int c=0;c<channels;c++){
                int p=offset+c*bps;
                if(isFloat)sum+=BitConverter.ToSingle(buf,p);
                else if(bps==2)sum+=BitConverter.ToInt16(buf,p)/32768f;
                else if(bps==3){
                    int v=buf[p]|(buf[p+1]<<8)|((sbyte)buf[p+2]<<16);
                    sum+=v/8388608f;
                }else if(bps==4)sum+=BitConverter.ToInt32(buf,p)/2147483648f;
            }
            mono[i]=sum/channels;
        }
        double step=fmt.SampleRate/16000.0;
        var outBytes=new byte[(int)Math.Ceiling(frames/step+2)*2];
        int pos=0;
        while(cursor<frames){
            int i0=(int)cursor;
            int i1=Math.Min(i0+1,frames-1);
            float frac=(float)(cursor-i0);
            float sample=mono[i0]+(mono[i1]-mono[i0])*frac;
            int pcm=(int)Math.Round(Math.Max(-1f,Math.Min(1f,sample))*32767f);
            outBytes[pos++]=(byte)(pcm&0xFF);
            outBytes[pos++]=(byte)((pcm>>8)&0xFF);
            cursor+=step;
        }
        cursor-=frames;
        if(pos==outBytes.Length)return outBytes;
        var trimmed=new byte[pos];
        Buffer.BlockCopy(outBytes,0,trimmed,0,pos);
        return trimmed;
    }
    void WriteResampledLocked(byte[] buf,int count){
        var pcm=ResampleTo16kMono(buf,count,sourceFormat,ref sampleCursor);
        if(pcm.Length>0)writer.Write(pcm,0,pcm.Length);
    }
    public void Stop(){
        if(!closing&&device!=null){closing=true;try{device.StopRecording();}catch{}}
    }
    public void Dispose(){
        lock(ioGate){disposed=true;}
        if(device!=null){try{device.Dispose();}catch{}device=null;}
        lock(ioGate){
            if(writer!=null){try{writer.Dispose();}catch{}writer=null;stream=null;}
            else if(stream!=null){try{stream.Dispose();}catch{}stream=null;}
        }
    }
}

sealed class SpeechConfig {
    public string Url {get;set;}
    public string Key {get;set;}
    public string Model {get;set;}
    public string Language {get;set;}
    public bool AllowHttp {get;set;}
}

static class SpeechApi {
    static string ConfigPath { get { return Path.Combine(AppPaths.ProvidersDir,"speech.bin"); } }
    static readonly JavaScriptSerializer json=new JavaScriptSerializer();
    static readonly HttpClient remoteClient=new HttpClient(new HttpClientHandler{AllowAutoRedirect=false}){Timeout=TimeSpan.FromMinutes(4)};
    static readonly HttpClient localClient=new HttpClient(new HttpClientHandler{AllowAutoRedirect=false,UseProxy=false}){Timeout=TimeSpan.FromMinutes(4)};
    internal static SpeechConfig Active=Load();

    internal static SpeechConfig Load(){
        try{
            if(!File.Exists(ConfigPath))return new SpeechConfig{Model="whisper-1",Language="zh"};
            string raw=Encoding.UTF8.GetString(ProtectedData.Unprotect(File.ReadAllBytes(ConfigPath),null,DataProtectionScope.CurrentUser));
            return json.Deserialize<SpeechConfig>(raw)??new SpeechConfig{Model="whisper-1",Language="zh"};
        }catch{return new SpeechConfig{Model="whisper-1",Language="zh"};}
    }
    internal static void Save(SpeechConfig cfg){
        AppPaths.EnsureSensitiveDirectory(AppPaths.ProvidersDir);
        byte[] data=ProtectedData.Protect(Encoding.UTF8.GetBytes(json.Serialize(cfg)),null,DataProtectionScope.CurrentUser);
        AtomicFile.Write(ConfigPath,data);
        Active=cfg;
    }
    internal static bool IsConfigured {
        get {
            if(Active!=null&&!String.IsNullOrWhiteSpace(Active.Url))return true;
            return Endpoint.Active!=null&&Endpoint.Active.EffectiveProtocol=="OpenAI";
        }
    }
    static byte[] BuildWavHeader(int pcmLength,int sampleRate,short channels,short bitsPerSample){
        using(var ms=new MemoryStream(44))
        using(var bw=new BinaryWriter(ms)){
            bw.Write(Encoding.ASCII.GetBytes("RIFF"));
            bw.Write(36+pcmLength);
            bw.Write(Encoding.ASCII.GetBytes("WAVE"));
            bw.Write(Encoding.ASCII.GetBytes("fmt "));
            bw.Write(16);
            bw.Write((short)1);
            bw.Write(channels);
            bw.Write(sampleRate);
            bw.Write(sampleRate*channels*(bitsPerSample/8));
            bw.Write((short)(channels*(bitsPerSample/8)));
            bw.Write(bitsPerSample);
            bw.Write(Encoding.ASCII.GetBytes("data"));
            bw.Write(pcmLength);
            return ms.ToArray();
        }
    }
    // Split large WAV recordings (>23 MB) into valid sub-25MB WAV chunks without requiring FFmpeg.
    internal static List<byte[]> SplitWavForUpload(byte[] wav,int maxChunkBytes=23040000){
        var chunks=new List<byte[]>();
        if(wav==null||wav.Length<=maxChunkBytes){
            if(wav!=null&&wav.Length>0)chunks.Add(wav);
            return chunks;
        }
        int sampleRate=16000;short channels=1,bits=16;
        int dataOffset=44,dataLen=Math.Max(0,wav.Length-44);
        if(wav.Length>=44&&Encoding.ASCII.GetString(wav,0,4)=="RIFF"&&Encoding.ASCII.GetString(wav,8,4)=="WAVE"){
            channels=BitConverter.ToInt16(wav,22);
            sampleRate=BitConverter.ToInt32(wav,24);
            bits=BitConverter.ToInt16(wav,34);
            int pos=12;
            while(pos+8<=wav.Length){
                string id=Encoding.ASCII.GetString(wav,pos,4);
                int sz=BitConverter.ToInt32(wav,pos+4);
                if(id=="data"){dataOffset=pos+8;dataLen=Math.Min(sz,wav.Length-dataOffset);break;}
                pos+=8+Math.Max(0,sz);
            }
        }
        int align=Math.Max(2,channels*(bits/8));
        int step=Math.Max(align,(maxChunkBytes-44)/align*align);
        for(int off=0;off<dataLen;off+=step){
            int take=Math.Min(step,dataLen-off);
            var hdr=BuildWavHeader(take,sampleRate,channels,bits);
            var part=new byte[44+take];
            Buffer.BlockCopy(hdr,0,part,0,44);
            Buffer.BlockCopy(wav,dataOffset+off,part,44,take);
            chunks.Add(part);
        }
        return chunks;
    }

    static Uri ResolveEndpoint(out string key,out string model,out string lang){
        var cfg=Active;
        string url=cfg!=null?cfg.Url:null;
        key=cfg!=null?cfg.Key:null;
        model=cfg!=null&&!String.IsNullOrWhiteSpace(cfg.Model)?cfg.Model.Trim():"whisper-1";
        lang=cfg!=null?cfg.Language:null;
        bool allowHttp=cfg!=null&&cfg.AllowHttp;
        if(String.IsNullOrWhiteSpace(url)&&Endpoint.Active!=null&&Endpoint.Active.EffectiveProtocol=="OpenAI"){
            var b=new UriBuilder(Endpoint.Active.BaseAddress());
            b.Path=b.Path.TrimEnd('/')+"/audio/transcriptions";
            url=b.Uri.AbsoluteUri;
            key=Endpoint.Active.Key;
            allowHttp=Endpoint.Active.AllowHttp;
        }
        Uri uri;
        if(String.IsNullOrWhiteSpace(url)||!Uri.TryCreate(url.Trim(),UriKind.Absolute,out uri))
            throw new ApplicationException("请先配置语音转写接口（兼容 OpenAI /v1/audio/transcriptions）");
        if(uri.Scheme!="https"&&!(uri.Scheme=="http"&&(Endpoint.IsPrivateOrLocalHost(uri)||allowHttp)))
            throw new ApplicationException("转写接口远程地址请使用 HTTPS");
        var ub=new UriBuilder(uri);
        if(!ub.Path.TrimEnd('/').EndsWith("/audio/transcriptions",StringComparison.OrdinalIgnoreCase))
            ub.Path=ub.Path.TrimEnd('/')+"/audio/transcriptions";
        if((uri.Scheme=="https"&&uri.Port==443)||(uri.Scheme=="http"&&uri.Port==80))ub.Port=-1;
        return ub.Uri;
    }

    internal static async Task<string> TranscribeFile(string path,CancellationToken ct,HttpClient testClient=null){
        string key,model,lang;
        var uri=ResolveEndpoint(out key,out model,out lang);
        byte[] wav=await Task.Run(()=>File.ReadAllBytes(path),ct);
        var chunks=SplitWavForUpload(wav);
        var sb=new StringBuilder();
        var http=testClient??(Endpoint.IsPrivateOrLocalHost(uri)?localClient:remoteClient);
        for(int i=0;i<chunks.Count;i++){
            ct.ThrowIfCancellationRequested();
            using(var form=new MultipartFormDataContent()){
                var fileContent=new ByteArrayContent(chunks[i]);
                fileContent.Headers.ContentType=new MediaTypeHeaderValue("audio/wav");
                form.Add(fileContent,"file","part"+i+".wav");
                form.Add(new StringContent(model),"model");
                if(!String.IsNullOrWhiteSpace(lang))form.Add(new StringContent(lang.Trim()),"language");
                using(var req=new HttpRequestMessage(HttpMethod.Post,uri){Content=form}){
                    if(!String.IsNullOrWhiteSpace(key))req.Headers.Add("Authorization","Bearer "+key.Trim());
                    using(var res=await http.SendAsync(req,ct)){
                        string body=await res.Content.ReadAsStringAsync();
                        if(!res.IsSuccessStatusCode)throw new ApplicationException("转写失败 · HTTP "+(int)res.StatusCode);
                        string text=body.Trim();
                        if(text.StartsWith("{")){
                            var map=json.DeserializeObject(text) as Dictionary<string,object>;
                            if(map!=null&&map.ContainsKey("text"))text=(map["text"] as string??"").Trim();
                        }
                        if(text.Length>0){
                            if(sb.Length>0)sb.Append('\n');
                            sb.Append(text);
                        }
                    }
                }
            }
        }
        return sb.ToString();
    }
}
