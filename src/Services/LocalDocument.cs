using System;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Threading;
using System.Reflection;
using System.Xml;

public sealed class LocalDocument {
    public string name,text;
    const string WordNs="http://schemas.openxmlformats.org/wordprocessingml/2006/main";

    sealed class BoundedStream : Stream {
        readonly Stream inner;
        readonly long limit;
        long total;
        public BoundedStream(Stream s,long maxBytes){inner=s;limit=maxBytes;}
        public override bool CanRead {get{return true;}}
        public override bool CanSeek {get{return false;}}
        public override bool CanWrite {get{return false;}}
        public override long Length {get{throw new NotSupportedException();}}
        public override long Position {get{return total;} set{throw new NotSupportedException();}}
        public override void Flush(){}
        public override long Seek(long offset,SeekOrigin origin){throw new NotSupportedException();}
        public override void SetLength(long value){throw new NotSupportedException();}
        public override void Write(byte[] buffer,int offset,int count){throw new NotSupportedException();}
        public override int Read(byte[] buffer,int offset,int count){
            int n=inner.Read(buffer,offset,count);
            total+=n;
            if(total>limit)throw new ApplicationException("Word 正文过大，请拆分后添加");
            return n;
        }
    }

    internal static string ReadDocxNative(string path){
        try{
            using(var fs=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite))
            using(var zip=new ZipArchive(fs,ZipArchiveMode.Read)){
                var entry=zip.GetEntry("word/document.xml");
                if(entry==null)throw new ApplicationException("Word 文件格式无效");
                if(entry.Length>24000000)throw new ApplicationException("Word 正文过大，请拆分后添加");
                var sb=new StringBuilder();
                var para=new StringBuilder();
                var settings=new XmlReaderSettings{
                    DtdProcessing=DtdProcessing.Prohibit,
                    XmlResolver=null,
                    IgnoreComments=true,
                    IgnoreProcessingInstructions=true,
                    MaxCharactersInDocument=24000000
                };
                using(var raw=entry.Open())
                using(var bounded=new BoundedStream(raw,24000000))
                using(var xr=XmlReader.Create(bounded,settings)){
                    while(xr.Read()){
                        if(xr.NodeType==XmlNodeType.Element&&xr.NamespaceURI==WordNs){
                            string local=xr.LocalName;
                            if(local=="instrText"||local=="delText"){
                                xr.Skip();
                                continue;
                            }
                            if(local=="t"){
                                string val=xr.ReadElementContentAsString();
                                if(!String.IsNullOrEmpty(val))para.Append(val);
                                continue;
                            }
                            if(local=="br"||local=="cr")para.Append('\n');
                            else if(local=="tab")para.Append('\t');
                        }else if(xr.NodeType==XmlNodeType.EndElement&&xr.NamespaceURI==WordNs&&xr.LocalName=="p"){
                            string line=para.ToString().Trim();
                            para.Clear();
                            if(line.Length>0){
                                if(sb.Length>0)sb.Append('\n');
                                sb.Append(line);
                                if(sb.Length>65536)throw new ApplicationException("文档过长，请拆分后添加");
                            }
                        }
                    }
                }
                string tail=para.ToString().Trim();
                if(tail.Length>0){
                    if(sb.Length>0)sb.Append('\n');
                    sb.Append(tail);
                }
                if(sb.Length==0)throw new ApplicationException("没有可提取的文字，扫描件请改用图片");
                if(sb.Length>65536)throw new ApplicationException("文档过长，请拆分后添加");
                return sb.ToString();
            }
        }catch(ApplicationException){throw;}
        catch(InvalidDataException){throw new ApplicationException("Word 文件损坏或不是有效的 .docx");}
        catch(XmlException){throw new ApplicationException("Word 正文 XML 解析失败");}
    }

    internal static LocalDocument Read(string path){
        var file=new FileInfo(path);
        string ext=file.Extension.ToLowerInvariant();
        bool rich=ext==".pdf"||ext==".docx";
        if(ext==".doc")throw new ApplicationException("请将旧版 Word 另存为 .docx");
        if(file.Length>(rich?20971520:524288))throw new ApplicationException("文件过大，请拆分后添加");
        string body;
        if(ext==".docx")body=ReadDocxNative(file.FullName);
        else if(ext==".pdf")body=ExtractPdfSandboxed(file.FullName);
        else{
            byte[] bytes;
            using(var fs=new FileStream(file.FullName,FileMode.Open,FileAccess.Read,FileShare.ReadWrite))
            using(var ms=new MemoryStream()){fs.CopyTo(ms);bytes=ms.ToArray();}
            try{
                using(var r=new StreamReader(new MemoryStream(bytes),new UTF8Encoding(false,true),true))body=r.ReadToEnd();
            }catch(DecoderFallbackException){
                body=Encoding.GetEncoding(936,EncoderFallback.ExceptionFallback,DecoderFallback.ExceptionFallback).GetString(bytes);
            }
            foreach(char c in body)if(Char.IsControl(c)&&!Char.IsWhiteSpace(c))throw new ApplicationException("请选择文本或代码文件");
        }
        if(String.IsNullOrWhiteSpace(body))throw new ApplicationException("文件没有可读取的文字");
        if(body.Length>65536)throw new ApplicationException("文件过长，请拆分后添加");
        return new LocalDocument{name=file.Name,text=body};
    }

    // Run external Python PDF extraction inside Low-Integrity NativeJob so untrusted PDFs never run as Admin.
    static string ExtractPdfSandboxed(string path){
        string python=LocalCompiler.Find("python");
        if(String.IsNullOrEmpty(python)||!File.Exists(python))throw new ApplicationException("解析 PDF 需要本机安装 Python 与 pypdf（.docx 与文本无需 Python）");
        string dir=Path.Combine(Path.GetTempPath(),"FloatPdf-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try{
            NativeJob.AllowLowWrites(dir);
            string copy=Path.Combine(dir,"input.pdf");
            using(var src=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite))
            using(var dst=new FileStream(copy,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                src.CopyTo(dst);
            string script;
            using(var r=new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream("extract.py")))script=r.ReadToEnd();
            string run="import base64;exec(base64.b64decode('"+Convert.ToBase64String(Encoding.UTF8.GetBytes(script))+"'))";
            string stdin=Convert.ToBase64String(Encoding.UTF8.GetBytes(copy))+"\n";
            using(var job=new NativeJob()){
                var res=job.Execute(python,"-I -X utf8 -c \""+run+"\"",dir,stdin,25000,CancellationToken.None);
                if(res.limit!=null)throw new ApplicationException("读取超时或输出过大，请拆分后添加");
                string reply=(res.stdout??"").Trim();
                if(!reply.StartsWith("OK ")){
                    if(!String.IsNullOrWhiteSpace(res.stderr))new RunLog().Add("PDF 解析 stderr",res.stderr);
                    throw new ApplicationException(reply.Length>0&&reply.Length<80?reply:"PDF 解析失败，请确认已安装 pypdf");
                }
                return Encoding.UTF8.GetString(Convert.FromBase64String(reply.Substring(3)));
            }
        }finally{
            try{if(Directory.Exists(dir))Directory.Delete(dir,true);}catch{}
        }
    }
}
