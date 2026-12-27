import io,os,sys,struct,wave
from pathlib import Path
os.environ['HF_HUB_OFFLINE']='1'
import subprocess
gpu=False
handles=[]
try:
    dlls=list((Path(sys.executable).parent/'Lib/site-packages/nvidia').glob('*/bin'))
    handles=[os.add_dll_directory(str(d)) for d in dlls]
    os.environ['PATH']=os.pathsep.join([str(d) for d in dlls]+[os.environ['PATH']])
    free=subprocess.check_output(['nvidia-smi.exe','--query-gpu=memory.free','--format=csv,noheader,nounits'],creationflags=subprocess.CREATE_NO_WINDOW,timeout=3)
    gpu=int(free.splitlines()[0])>=3000 and '--cpu' not in sys.argv
except Exception: pass
import numpy as np
from faster_whisper import WhisperModel
class ReusableModel(WhisperModel):
    cache=None
    def detect_language(self,*args,**kw):
        x=kw.get('features')
        if x is not None and x.shape[-1]>1:kw['features']=x[...,:-1]
        return super().detect_language(*args,**kw)
    def encode(self,features):
        if self.cache is not None:
            old,result=self.cache
            self.cache=None
            if np.array_equal(old,features):return result
        result=super().encode(features)
        self.cache=(features.copy(),result)
        return result
    def recognize(self,raw):
        try:
            with wave.open(io.BytesIO(raw),'rb') as wav:
                if (wav.getframerate(),wav.getnchannels(),wav.getsampwidth())!=(16000,1,2):
                    raise ValueError('expected 16 kHz mono PCM')
                pcm=np.frombuffer(wav.readframes(wav.getnframes()),dtype='<i2').astype(np.float32)/32768
            segments,info=self.transcribe(pcm,beam_size=2,vad_filter=True,condition_on_previous_text=False)
            return ''.join(s.text for s in segments).strip()
        finally:
            self.cache=None
base=Path.home()/'.cache/huggingface/hub/models--Systran--faster-whisper-medium/snapshots'
path=Path(sys.executable).parent.parent/'model' if '--bundled' in sys.argv else next(d for d in base.iterdir() if (d/'model.bin').is_file())
def load(gpu):
    return ReusableModel(str(path),device='cuda' if gpu else 'cpu',compute_type='int8_float16' if gpu else 'int8',cpu_threads=6,local_files_only=True)
if '--bundled' in sys.argv:gpu=False
try:model=load(gpu)
except Exception:
    gpu=False
    model=load(False)
print('cuda' if gpu else 'cpu',file=sys.stderr,flush=True)
while True:
    h=sys.stdin.buffer.read(4)
    if len(h)!=4:break
    size=struct.unpack('<I',h)[0]
    if not 0<size<=64000000:break
    raw=sys.stdin.buffer.read(size)
    if len(raw)!=size:break
    try:
        import base64
        print('OK '+base64.b64encode(model.recognize(raw).encode('utf8')).decode('ascii'),flush=True)
    except Exception as e:
        print(str(e)[:140],file=sys.stderr,flush=True)
        print('ERROR',flush=True)
    finally:
        del raw

