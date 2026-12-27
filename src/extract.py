"""Local text extraction only. Never follow links or invoke Office."""
import base64
import sys
from pathlib import Path

def pages(path):
    if path.suffix.lower()=='.pdf':
        from pypdf import PdfReader
        reader=PdfReader(path)
        if reader.is_encrypted and not reader.decrypt(''):
            raise ValueError('请先解除 PDF 密码保护')
        for page in reader.pages:
            yield page.extract_text() or ''
    else:
        import zipfile
        import xml.etree.ElementTree as ET
        w='{http://schemas.openxmlformats.org/wordprocessingml/2006/main}'
        with zipfile.ZipFile(path) as archive:
            if archive.getinfo('word/document.xml').file_size>24000000:
                raise ValueError('Word 正文过大')
            with archive.open('word/document.xml') as f:
                for _,p in ET.iterparse(f):
                    if p.tag==w+'p':
                        yield ''.join((n.text or '') if n.tag==w+'t' else
                            '\n' if n.tag==w+'br' else '\t' if n.tag==w+'tab' else '' for n in p.iter())
                        p.clear()

def main():
    name=Path(base64.b64decode(sys.stdin.buffer.readline()).decode('utf8'))
    chunks=[]
    length=0
    for text in pages(name):
        text=text.strip()
        if not text:continue
        length+=len(text)+1
        if length>65536:raise ValueError('文档过长，请拆分后添加')
        chunks.append(text)
    if not chunks:raise ValueError('没有可提取的文字，扫描件请改用图片')
    print('OK '+base64.b64encode('\n'.join(chunks).encode()).decode('ascii'))

try:main()
except ImportError:print('缺少本地 PDF 解析组件')
except ValueError as e:print(str(e) if str(e).startswith(('请先','Word','没有','文档')) else '文档格式错误')
except Exception:print('无法读取文档，请检查格式或密码')
