// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Media.Imaging;
using System.Xml;
using System.Xml.Linq;

namespace FileTidy {
    internal sealed class Brief {
        internal Entry File;
        internal string Overview="",ExcerptLabel=L.T("内容摘录","Excerpt"),Excerpt="",Verdict="",Reason="",Keeper="";
        internal BitmapSource Preview;
        internal bool Extra;
        internal bool Restricted;
        internal Entry Reference;
    }
    internal static class Summary {
        internal static string Clean(string text,int budget) {
            if(string.IsNullOrEmpty(text))return "";
            var s=Regex.Replace(text,@"[\x00-\x08\x0B\x0C\x0E-\x1F\u202a-\u202e\u2066-\u2069]","").Replace("\r\n","\n").Replace('\r','\n');
            s=Regex.Replace(s,@"[ \t]+"," ");
            s=Regex.Replace(s,@"\n[\s]*\n","\n").Trim();
            if(s.Length<=budget)return s;
            return s.Substring(0,char.IsHighSurrogate(s[budget-1])?budget-1:budget)+"…";
        }
        internal static string Line(string text,int n) {
            return Clean((text??"").Replace("\r"," ").Replace("\n"," "),n);
        }
        static int CopyScore(string file) {
            return Regex.IsMatch(Path.GetFileNameWithoutExtension(file),@"(?i)(副本|复制|copy\b|[(（]\d+[)）]$|[-_]\d{1,2}$)")?1:0;
        }
        static bool EqualBytes(Stream a,Stream b) {
            if(a.Length!=b.Length||a.Length==0)return false;
            a.Position=b.Position=0;
            byte[] x=new byte[65536],y=new byte[x.Length];
            while(a.Position<a.Length) {
                int read=a.Read(x,0,x.Length);if(read==0)return false;
                int other=0;
                while(other<read) {int n=b.Read(y,other,read-other);if(n==0)return false;other+=n;}
                for(int i=0;i<read;i++)if(x[i]!=y[i])return false;
            }
            return true;
        }
        static void Advise(Brief b,FileStream input,IList<Entry> rows) {
            var file=b.File;
            b.Verdict=L.T("建议保留","Keep this file");
            if(file.IsProgram) {
                b.Restricted=true;
                b.Verdict=L.T("程序文件 · 请保留核实","Program file · Verify before removal");
                b.Reason=L.T("可能是安装介质，也可能是仍在使用的程序。请先确认用途和重装来源。工具不会启动它，也不建议直接删除。","This may be an installer or a program still in use. Check what it does and how to reinstall it. FileTidy will not run it.");
                return;
            }
            if(file.Bytes==0) {
                b.Reason=L.T("文件为空，可能是占位文件或没有下载完成。未确认来源之前请先保留。","This empty file may be a placeholder or an incomplete download. Keep it until you know its origin.");return;
            }
            var same=new List<Entry>{file};
            int skipped=0;
            var candidates=rows.Where(e=>e.Bytes==file.Bytes&&!Native.Same(e.FullName,file.FullName)).ToList();
            long spent=0;
            foreach(var e in candidates) {
                if(e.IsProgram||spent+e.Bytes>512L*1024*1024||same.Count>100){skipped++;continue;}
                try {
                    using(var other=Protection.CheckedRead(e)) {
                        spent+=e.Bytes;
                        if(EqualBytes(input,other))same.Add(e);
                    }
                }catch(Exception){skipped++;}
            }
            input.Position=0;
            if(same.Count>1) {
                var anchor=same.OrderBy(e=>CopyScore(e.Name)).ThenBy(e=>e.Name.Length)
                    .ThenBy(e=>e.Modified).ThenBy(e=>e.FullName,StringComparer.OrdinalIgnoreCase).First();
                bool mixed=same.Any(e=>!Native.Same(Path.GetExtension(e.Name),Path.GetExtension(file.Name)));
                if(mixed||skipped>0||!Rules.CanLaunch(file.Name)||file.Ext=="C") {
                    b.Reason=mixed?L.T("发现字节相同但扩展名不同的文件，实际用途可能不同。请先核对文件类型。","Identical files have different extensions and may serve different purposes. Check their types first."):
                        L.T("发现相同内容，但文件可能被项目引用，或本次未能核对全部候选。请先保留。","Another copy exists, but a project may depend on this file or some files could not be verified. Keep this copy for now.");
                } else if(anchor==file) {
                    b.Verdict=L.T("建议保留这一份","Keep this copy");
                    b.Reason=L.T("本次扫描有 "+same.Count+" 份文件逐字节一致。按副本标记、名称长度和时间选定这一份作为保留项。先核对另一份的路径。",same.Count+" copies match byte for byte. This copy was chosen by duplicate suffix, name length and date. Verify the other path first.");
                } else {
                    b.Extra=true;b.Verdict=L.T("可考虑删除这一份副本","Consider removing this duplicate");
                    b.Reference=anchor;
                    b.Reason=L.T("已逐字节核对，共 "+same.Count+" 份内容相同。请确认保留项能打开、此处无需备份，且没有项目引用当前路径。",same.Count+" copies match byte for byte. Check that the retained copy opens, this backup is unnecessary and no project relies on this path.");
                }
                b.Keeper=(b.Extra?L.T("建议保留  ·  ","Keep  ·  "):L.T("相同内容  ·  ","Matching file  ·  "))+(anchor==file?same.First(x=>x!=file).FullName:anchor.FullName);
            } else {
                b.Reason=skipped==0?L.T("本次扫描范围内未查到内容相同的副本。","No matching copy was found in the scanned locations."):L.T("部分同大小文件无法核对，不能确认存在可用副本。","Some files of the same size could not be checked. No usable copy was confirmed.");
                if(file.IsOld)b.Reason+=L.T("超过 90 天没修改也不代表不再需要。"," Files unchanged for 90 days may still be needed.");
                else if(file.Category==Rules.Archive)b.Reason+=L.T("解压之前请检查包内资料是否另有备份。"," Check for a backup of the archive contents before extracting.");
                else b.Reason+=L.T("仅凭文件名、日期和大小无法判断是否还有用。"," Name, date and size alone cannot tell you whether a file is still useful.");
            }
        }
        internal static async Task<Brief> Build(Entry file,IList<Entry> rows) {
            var b=new Brief{File=file};
            using(var input=Protection.CheckedRead(file)) {
                Advise(b,input,rows);
                string ext=Path.GetExtension(file.Name).ToLowerInvariant();
                try {
                    if(file.IsProgram)ProgramDetails(b);
                    else if(input.Length==0)b.Overview=L.T("空文件，暂无可预览的内容。","This file is empty.");
                    else if(ext==".txt"||ext==".md"||ext==".csv"||ext==".c") ReadText(b,input,ext);
                    else if(ext==".zip"||ext==".docx"||ext==".pptx"||ext==".xlsx"||ext==".odt"||ext==".ods"||ext==".odp"||ext==".epub")
                        ZipDetails(b,input,ext);
                    else if(".rar .7z .gz .tgz .tar .xz .bz2 .zst".Split(' ').Contains(ext))OtherArchive(b);
                    else if(".jpg .jpeg .jfif .png .webp .heif .heic .avif .bmp .gif .tiff .tif .jpe .pdf".Split(' ').Contains(ext)) {
                        if(input.Length>180L*1024*1024)b.Overview=L.T("文件超出内置图像预览限制，请用本机应用查看。","This file exceeds the preview size limit. Use a local app to view it.");
                        else await WinPreview.Fill(b,input,ext==".pdf");
                    } else await WinPreview.Metadata(b,file.FullName);
                }catch(Exception) {
                    if(string.IsNullOrEmpty(b.Overview))b.Overview=file.Ext+L.T(" 文件。未读到可展示的内容。"," file. No preview is available.");
                    b.ExcerptLabel=L.T("预览说明","Preview unavailable");
                    b.Excerpt=L.T("文件可能加密、格式不受支持或内容超出预览限制。请核实来源后再打开。","The file may be encrypted, unsupported, or too large to preview. Check its source before opening.");
                    if(b.Extra) {
                        b.Extra=false;b.Verdict=L.T("建议先保留","Keep for now");
                        b.Reason=L.T("存在相同的副本，但预览无法完成。先核对是否能正常打开以及是否需要备份。","A copy exists, but the preview failed. Check that it opens and that you do not need another backup.");
                    }
                }
            }
            // The viewer may release its underlying stream while decoding.
            using(var stillCurrent=Protection.CheckedRead(file)) {}
            if(b.Extra&&b.Reference!=null) {
                try { using(var keep=Protection.CheckedRead(b.Reference)){} }
                catch(Exception) {
                    b.Extra=false; b.Verdict=L.T("建议先保留","Keep for now");b.Keeper="";
                    b.Reason=L.T("核对时另一份文件已变化或无法读取，请先重新扫描。","The other file changed or became unreadable. Scan again.");
                }
            }
            return b;
        }
        static void ProgramDetails(Brief b) {
            var i=FileVersionInfo.GetVersionInfo(b.File.FullName);
            b.Overview=b.File.Ext+L.T(" 程序或安装介质。以下来自文件自带的版本资源，不能用来证明来源或安全性。"," program or installer. These version details come from the file and do not establish its origin or safety.");
            b.ExcerptLabel=L.T("本机文件属性","File properties");
            var rows=new[]{L.T("产品名|","Product|")+i.ProductName,L.T("描述|","Description|")+i.FileDescription,L.T("公司|","Company|")+i.CompanyName,L.T("版本|","Version|")+i.FileVersion,
                L.T("原始文件名|","Original filename|")+i.OriginalFilename};
            b.Excerpt=string.Join("\n",rows.Select(x=>x.Split(new[]{'|'},2)).Where(x=>!string.IsNullOrWhiteSpace(x[1])).Select(x=>x[0]+"    "+Line(x[1],90)));
            if(b.Excerpt.Length==0)b.Excerpt=L.T("该文件未提供可读取的版本信息。","No readable version information is available.");
        }
        static void TextOverview(Brief b,string type,string text) {
            b.Excerpt=Clean(text,830);
            var lines=b.Excerpt.Split(new[]{'\r','\n'},StringSplitOptions.RemoveEmptyEntries).Select(x=>x.Trim().TrimStart('#',' ','*','-')).Where(x=>x.Length>1).ToList();
            b.Overview=type+(lines.Count==0?L.T("。未提取到可用文字。",". No readable text found."):L.T("。开头提到「"+Line(lines.First(),68)+"」。",". Starts with “"+Line(lines.First(),68)+"”."));
            b.ExcerptLabel=L.T("正文节选","Excerpt");
        }
        static void ReadText(Brief b,Stream file,string ext) {
            byte[] a=new byte[(int)Math.Min(file.Length,65536)];
            using(var reader=new BinaryReader(file,Encoding.UTF8,true))a=reader.ReadBytes(a.Length);
            bool wide=a.Length>1&&((a[0]==255&&a[1]==254)||(a[0]==254&&a[1]==255));
            if(!wide&&a.Take(2048).Count(x=>x==0)>3)throw new InvalidDataException();
            string content;
            try {
                using(var r=new StreamReader(new MemoryStream(a),new UTF8Encoding(false,true),true))
                    content=r.ReadToEnd();
            }catch(DecoderFallbackException) {content=Encoding.GetEncoding(54936).GetString(a);}
            string kind=ext==".md"?L.T("Markdown 文档","Markdown document"):ext==".csv"?L.T("CSV 表格","CSV table"):ext==".c"?L.T("C 语言源文件","C source file"):L.T("纯文本文档","Plain text file");
            TextOverview(b,kind,content);
        }
        static void ListArchive(Brief b,List<string> names,bool partial) {
            var files=names.Where(x=>!x.EndsWith("/")&&!x.EndsWith("\\")).ToList();
            var groups=files.GroupBy(x=>{
                var m=Regex.Match(x,@"\.([a-zA-Z0-9]{1,8})$");
                return m.Success?m.Groups[1].Value.ToUpperInvariant():L.T("其他","Other");
            }).OrderByDescending(g=>g.Count()).ToList();
            var summary=string.Join(L.T("、",", "),groups.Take(4).Select(g=>L.T(g.Key+" "+g.Count()+" 个",g.Key+" ("+g.Count()+")")));
            b.Overview=b.File.Ext+L.T(" 压缩包，"+(partial?"已查看前 ":"共 ")+files.Count+" 个文件。"+(summary.Length>0?"主要有 "+summary+"。":""),
                " archive. "+(partial?"Showing the first ":"")+files.Count+(files.Count==1?" file.":" files.")+(summary.Length>0?" Most common types include "+summary+".":""));
            if(files.Any(n=>Regex.IsMatch(n,@"(?i)\.(exe|dll|bat|cmd|msi|scr|vbs|js|ps1|lnk|com|jar)$"))) b.Overview+=L.T(" 内含程序或脚本，请先核对来源。"," Contains programs or scripts. Verify the source first.");
            b.ExcerptLabel=L.T("压缩包目录 · 仅读取名称","Archive listing · Names only");
            b.Excerpt=string.Join("\n",files.Take(12).Select(x=>Line(x,100)));
            if(files.Count>12||partial)b.Excerpt+=L.T("\n… 仅显示部分条目","\n… Partial listing");
            if(files.Count==0)b.Excerpt=L.T("目录中没有可列出的普通文件。","No regular files to list.");
        }
        static XDocument Xml(ZipArchiveEntry item) {
            if(item==null||item.Length>6*1024*1024)throw new InvalidDataException();
            var opts=new XmlReaderSettings {DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null,MaxCharactersInDocument=6000000};
            using(var stream=item.Open()) using(var reader=XmlReader.Create(stream,opts))return XDocument.Load(reader);
        }
        static IEnumerable<string> Paragraphs(XDocument doc) {
            return doc.Descendants().Where(e=>e.Name.LocalName=="p")
                .Select(p=>string.Concat(p.Descendants().Where(x=>x.Name.LocalName=="t").Select(x=>x.Value)))
                .Where(t=>!string.IsNullOrWhiteSpace(t)).Take(35);
        }
        static void ZipDetails(Brief b,Stream file,string ext) {
            int n=(int)Math.Min(65557,file.Length);
            var tail=new byte[n];file.Position=file.Length-n;
            using(var rd=new BinaryReader(file,Encoding.UTF8,true))tail=rd.ReadBytes(n);
            int pos=n-22;
            while(pos>=0&&BitConverter.ToUInt32(tail,pos)!=0x06054b50)pos--;
            if(pos<0||BitConverter.ToUInt16(tail,pos+10)>25000||BitConverter.ToUInt32(tail,pos+12)>12582912)throw new InvalidDataException();
            file.Position=0;
            using(var zip=new ZipArchive(file,ZipArchiveMode.Read,true,Encoding.GetEncoding(936))) {
                if(ext==".zip"||ext==".epub") {
                    ListArchive(b,zip.Entries.Select(x=>x.FullName).ToList(),false);
                } else if(ext==".docx") {
                    var doc=Xml(zip.GetEntry("word/document.xml"));
                    TextOverview(b,L.T("Word 文档","Word document"),string.Join("\n",Paragraphs(doc)));
                } else if(ext==".pptx") {
                    var slides=zip.Entries.Where(x=>Regex.IsMatch(x.FullName,@"^ppt/slides/slide\d+\.xml$")).OrderBy(x=>x.Name.Length).ThenBy(x=>x.Name).ToList();
                    TextOverview(b,L.T("共 "+slides.Count+" 页的演示文稿",slides.Count+"-slide presentation"),string.Join("\n",slides.Take(4).Select(x=>Line(string.Join(" ",Paragraphs(Xml(x))),140))));
                } else if(ext==".xlsx") {
                    var sheets=Xml(zip.GetEntry("xl/workbook.xml")).Descendants().Where(x=>x.Name.LocalName=="sheet").Select(x=>(string)x.Attribute("name")).ToArray();
                    b.Overview=L.T("Excel 工作簿，共 "+sheets.Length+" 张工作表。","Excel workbook with "+sheets.Length+(sheets.Length==1?" sheet.":" sheets."));
                    b.ExcerptLabel=L.T("工作表与部分文本","Sheets and sample text");
                    b.Excerpt=L.T("工作表    ","Sheets    ")+Clean(string.Join(L.T("、",", "),sheets),260);
                    var shared=zip.GetEntry("xl/sharedStrings.xml");
                    if(shared!=null&&shared.Length<6000000)b.Excerpt+="\n\n"+Clean(string.Join("  ",Xml(shared).Descendants().Where(x=>x.Name.LocalName=="t").Take(36).Select(x=>x.Value)),380);
                } else {
                    var text=Xml(zip.GetEntry("content.xml")).Descendants().Where(x=>x.Name.LocalName=="p"||x.Name.LocalName=="h").Take(30).Select(x=>x.Value);
                    TextOverview(b,L.T("OpenDocument 文档","OpenDocument file"),string.Join("\n",text));
                }
            }
        }
        static void OtherArchive(Brief b) {
            var names=new List<string>();
            var settings=new ProcessStartInfo {
                FileName=Path.Combine(Environment.SystemDirectory,"tar.exe"),Arguments="-tf \""+b.File.FullName+"\"",
                WorkingDirectory=Environment.SystemDirectory,UseShellExecute=false,CreateNoWindow=true,
                RedirectStandardError=true,RedirectStandardOutput=true,RedirectStandardInput=true,
                StandardOutputEncoding=Encoding.UTF8,WindowStyle=ProcessWindowStyle.Hidden
            };
            // The only operation is a directory listing. No extraction and no password prompt.
            using(var p=new Process{StartInfo=settings}){
                int count=0;
                p.OutputDataReceived+=(s,e)=>{if(e.Data!=null){count++;if(names.Count<5000)names.Add(Line(e.Data,250));}};
                p.ErrorDataReceived+=(s,e)=>{};
                p.Start();p.StandardInput.Close();p.BeginOutputReadLine();p.BeginErrorReadLine();
                if(!p.WaitForExit(4500)){try{p.Kill();}catch(Exception){}throw new TimeoutException();}
                p.WaitForExit();
                if(p.ExitCode!=0&&names.Count==0)throw new InvalidDataException();
                ListArchive(b,names,count>names.Count||p.ExitCode!=0);
            }
        }
    }
}
