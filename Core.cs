// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32.SafeHandles;

namespace FileTidy
{
    internal static class Native
    {
        [DllImport("shell32.dll", CharSet=CharSet.Unicode)]
        private static extern int SHGetKnownFolderPath(ref Guid id, uint flags, IntPtr token, out IntPtr path);
        [DllImport("kernel32.dll", CharSet=CharSet.Unicode, SetLastError=true)]
        internal static extern SafeFileHandle CreateFile(string name, uint access, uint share, IntPtr sa,
                                                       uint disposition, uint flags, IntPtr template);
        [DllImport("kernel32.dll", CharSet=CharSet.Unicode, SetLastError=true)]
        private static extern uint GetFinalPathNameByHandle(SafeFileHandle handle, StringBuilder value, uint size, uint flags);
        [DllImport("kernel32.dll", SetLastError=true)]
        private static extern bool GetFileInformationByHandle(SafeFileHandle handle, out Info info);
        [StructLayout(LayoutKind.Sequential)]
        private struct Info {
            public uint Attr, CreatedLo, CreatedHi, AccessLo, AccessHi, WriteLo, WriteHi, Vol, SizeHi, SizeLo, Links, IdHi, IdLo;
        }
        internal static string Known(string id, string fallback) {
            Guid g = new Guid(id);
            IntPtr p = IntPtr.Zero;
            try {
                if (SHGetKnownFolderPath(ref g, 0x4000, IntPtr.Zero, out p) == 0)
                    return Marshal.PtrToStringUni(p) ?? fallback;
                return fallback;
            } finally { if (p != IntPtr.Zero) Marshal.FreeCoTaskMem(p); }
        }
        internal static string PhysicalPath(SafeFileHandle handle) {
            var text = new StringBuilder(32768);
            uint n = GetFinalPathNameByHandle(handle,text,(uint)text.Capacity,0);
            if (n==0 || n>=text.Capacity) throw new IOException(ContentText.Get("无法核验实际路径"));
            string path = text.ToString();
            if (path.StartsWith(@"\\?\",StringComparison.Ordinal)) path=path.Substring(4);
            if (path.Length<4 || path[1]!=':' || path[2]!='\\' ||
                new DriveInfo(path.Substring(0,1)).DriveType!=DriveType.Fixed)
                throw new IOException(ContentText.Get("仅支持本机固定磁盘上的目录"));
            return Path.GetFullPath(path).TrimEnd('\\');
        }
        internal static SafeFileHandle Folder(string path, bool pin=false) {
            var handle = CreateFile(path,0, pin?3u:7u,IntPtr.Zero,3,0x02000000,IntPtr.Zero);
            if(handle.IsInvalid) { handle.Dispose(); throw new IOException(ContentText.Get("无法打开目录")); }
            return handle;
        }
        internal static string Root(string path) {
            using(var h=Folder(path)) return PhysicalPath(h);
        }
        internal static bool Same(string a, string b) { return string.Equals(a,b,StringComparison.OrdinalIgnoreCase); }
        internal static string Stamp(SafeFileHandle h) {
            Info i;
            if(!GetFileInformationByHandle(h,out i)) throw new IOException(ContentText.Get("无法核验文件标识"));
            if ((((FileAttributes)i.Attr)&Rules.Protected)!=0 || i.Links!=1) throw new IOException(ContentText.Get("已保护特殊文件或硬链接"));
            return string.Format(CultureInfo.InvariantCulture,"{0:X8}{1:X8}{2:X8}-{3:X8}{4:X8}-{5:X8}{6:X8}-{7:X8}{8:X8}",
                    i.Vol,i.IdHi,i.IdLo,i.CreatedHi,i.CreatedLo,i.WriteHi,i.WriteLo,i.SizeHi,i.SizeLo);
        }
        internal static string Inspect(string path) {
            using(var h=CreateFile(path,0,7,IntPtr.Zero,3,0x00200000,IntPtr.Zero)) {
                if(h.IsInvalid) throw new IOException(ContentText.Get("无法读取文件标识"));
                return Stamp(h);
            }
        }
    }

    // Physical paths, category ids and saved records never depend on the display language.
    internal static class ContentText {
        internal static string Get(string value) {
            switch(value) {
                case "下载": case "Downloads": return L.T("下载","Downloads");
                case "系统截图": case "Windows screenshots": return L.T("系统截图","Windows screenshots");
                case "桌面": case "Desktop": return L.T("桌面","Desktop");
                case "联想截图": case "Lenovo screenshots": return L.T("联想截图","Lenovo screenshots");
                case "截图": case "Screenshots": return L.T("截图","Screenshots");
                case "压缩包": case "Archives": return L.T("压缩包","Archives");
                case "安装包": case "Installers": return L.T("安装包","Installers");
                case "图片": case "Images": return L.T("图片","Images");
                case "文档": case "Documents": return L.T("文档","Documents");
                case "音视频": case "Media": return L.T("音视频","Media");
                case "信息安全": case "Information security": return L.T("信息安全","Information security");
                case "高等数学": case "Calculus": return L.T("高等数学","Calculus");
                case "C 语言": case "C programming": return L.T("C 语言","C programming");
                case "英语": case "English": return L.T("英语","English");
                case "待分类": case "Unclassified": return L.T("待分类","Unclassified");
                case "手动指定": case "Manual override": return L.T("手动指定","Manual override");
                case "文件名日期": case "Date in filename": return L.T("文件名日期","Date in filename");
                case "修改日期": case "Date modified": return L.T("修改日期","Date modified");
                case "按文件类型": case "File type": return L.T("按文件类型","File type");
                case "C 源文件": case "C source file": return L.T("C 源文件","C source file");
                case "学科关键词": case "Subject keywords": return L.T("学科关键词","Subject keywords");
                case "请核对用途": case "Check the file’s purpose": return L.T("请核对用途","Check the file’s purpose");
                case "无法核验实际路径": case "Could not verify the physical path.": return L.T("无法核验实际路径","Could not verify the physical path.");
                case "仅支持本机固定磁盘上的目录": case "Only folders on local fixed drives are supported.": return L.T("仅支持本机固定磁盘上的目录","Only folders on local fixed drives are supported.");
                case "无法打开目录": case "Could not open the folder.": return L.T("无法打开目录","Could not open the folder.");
                case "无法核验文件标识": case "Could not verify the file ID.": return L.T("无法核验文件标识","Could not verify the file ID.");
                case "已保护特殊文件或硬链接": case "Skipped a protected file or hard link.": return L.T("已保护特殊文件或硬链接","Skipped a protected file or hard link.");
                case "无法读取文件标识": case "Could not read the file ID.": return L.T("无法读取文件标识","Could not read the file ID.");
                case "未找到此位置": case "Location not found.": return L.T("未找到此位置","Location not found.");
                case "受保护的系统位置，不扫描": case "Protected system folder. Skipped.": return L.T("受保护的系统位置，不扫描","Protected system folder. Skipped.");
                case "与其他位置重复": case "This location is already listed.": return L.T("与其他位置重复","This location is already listed.");
                case "目标位置重名文件过多": case "Too many files with the same name at the destination.": return L.T("目标位置重名文件过多","Too many files with the same name at the destination.");
                case "文件已变化": case "File changed.": return L.T("文件已变化","File changed.");
                case "上次操作中断，撤销时核验": case "Interrupted. The file will be verified before undo.": return L.T("上次操作中断，撤销时核验","Interrupted. The file will be verified before undo.");
                case "记录编号不合法": case "Invalid record ID.": return L.T("记录编号不合法","Invalid record ID.");
                case "记录路径异常": case "Invalid history path.": return L.T("记录路径异常","Invalid history path.");
                case "本批文件过多，请分批整理": case "Too many files. Use smaller batches.": return L.T("本批文件过多，请分批整理","Too many files. Use smaller batches.");
                case "请先勾选文件": case "Select files first.": return L.T("请先勾选文件","Select files first.");
                case "来源目录已变化": case "The source folder has changed.": return L.T("来源目录已变化","The source folder has changed.");
                case "系统位置受保护": case "Protected system location.": return L.T("系统位置受保护","Protected system location.");
                case "原路径不符合规则": case "The original path is not allowed.": return L.T("原路径不符合规则","The original path is not allowed.");
                case "记录中的分类有误": case "Invalid category in the history record.": return L.T("记录中的分类有误","Invalid category in the history record.");
                case "目标目录超出范围": case "Destination outside the allowed folder.": return L.T("目标目录超出范围","Destination outside the allowed folder.");
                case "目标名称与记录不符": case "The destination name does not match the record.": return L.T("目标名称与记录不符","The destination name does not match the record.");
                case "已拦截目录链接": case "Folder link blocked.": return L.T("已拦截目录链接","Folder link blocked.");
                case "目录位置已变化": case "Folder location changed.": return L.T("目录位置已变化","Folder location changed.");
                case "原位置已被占用，未覆盖": case "Original location occupied. Nothing was overwritten.": return L.T("原位置已被占用，未覆盖","Original location occupied. Nothing was overwritten.");
                case "预览后出现重名，请刷新": case "Name conflict since preview. Scan again.": return L.T("预览后出现重名，请刷新","Name conflict since preview. Scan again.");
                case "找不到文件，请刷新": case "File not found. Scan again.": return L.T("找不到文件，请刷新","File not found. Scan again.");
                case "检测到受保护文件或系统位置，已跳过": case "Skipped a protected file or system location.": return L.T("检测到受保护文件或系统位置，已跳过","Skipped a protected file or system location.");
                case "文件已变化，保留原位": case "File changed. Left in place.": return L.T("文件已变化，保留原位","File changed. Left in place.");
                default: return value;
            }
        }
    }

    public sealed class Source {
        string originalLabel;
        public string Label { get {return Custom?originalLabel:ContentText.Get(originalLabel);} set {originalLabel=value;} }
        internal bool Custom;
        internal string Key;
        public string Path { get; set; }
        public string Root { get; set; }
        public bool Shots { get; set; }
        public int Ignored { get; set; }
        public int Shortcuts { get; set; }
        public int ProtectedCount { get; set; }
        public int Failed { get; set; }
        string problem;
        public string Problem { get {return ContentText.Get(problem);} set {problem=value;} }
        public Source(string label,string path,bool shots=false) { Label=label; Path=path; Shots=shots; }
        internal static List<Source> DefaultLocations() {
            var pics=Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);
            var home=Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            var locations = new List<Source>{
                new Source("下载", Native.Known("374DE290-123F-4565-9164-39C4925E467B",System.IO.Path.Combine(home,"Downloads"))){Key="downloads"},
                new Source("系统截图",Native.Known("B7BEDE81-DF94-4682-A7D8-57A52620B86F",System.IO.Path.Combine(pics,"Screenshots")),true){Key="screenshots"},
                new Source("桌面", Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory)){Key="desktop"}
            };
            if (!string.IsNullOrEmpty(pics)) locations.Add(new Source("联想截图",System.IO.Path.Combine(pics,"联想截图"),true){Key="lenovo"});
            return locations;
        }
    }
    public sealed class Kind
    {
        public readonly string Id, Subpath;
        readonly string originalTitle;
        public string Title {get {return Id.StartsWith("custom:",StringComparison.Ordinal)?originalTitle:ContentText.Get(originalTitle);}}
        public Kind(string id,string title,string subpath) {
            Id=id; originalTitle=title; Subpath=subpath;
        }
        public override string ToString() {return Title;}
    }
    public sealed class Entry : INotifyPropertyChanged {
        public event PropertyChangedEventHandler PropertyChanged;
        bool selected;
        bool marked;
        public bool Marked {
            get {return marked;}
            internal set {if(marked==value)return;marked=value;PropertyChanged?.Invoke(this,new PropertyChangedEventArgs("Marked"));}
        }
        public bool Selected {
            get {return selected;} set {if(selected==value)return; selected=value;
                PropertyChanged?.Invoke(this,new PropertyChangedEventArgs("Selected"));}
        }
        public Source Origin {get;set;}
        public string FullName {get;set;}
        public string Name {get;set;}
        public long Bytes {get;set;}
        public DateTime Modified {get;set;}
        public string Identity {get;set;}
        public Kind Category {get;set;}
        string reason;
        public string Reason {get {return ContentText.Get(reason);}set{reason=value;}}
        public string Month {get;set;}
        public string Target {get;set;}
        public int Group {get;set;}
        public bool ShowGroup {get;set;}
        public bool IsOld { get {return Modified<=DateTime.Now.AddDays(-90);} }
        public bool IsLarge { get {return Bytes>=100L*1024*1024;} }
        public string DateText {get {return Modified.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture);} }
        public string DateTimeText {get {return Modified.ToString("yyyy/M/d  HH:mm",CultureInfo.InvariantCulture);} }
        public System.Windows.Media.ImageSource SmallIcon {get {return NativeIcons.FileType(Path.GetExtension(Name));}}
        public string GroupPrefix {get {return ShowGroup&&Group>0?L.T("第 "+Group+" 组    ","Group "+Group+"    "):"";}}
        public string CategoryHint {get {return (IsProgram?L.T("程序文件，只查看属性，不直接运行","Program file. Properties only. Launching is disabled."):Reason)+"\n"+Target;}}
        public string SizeText {get {return Rules.Size(Bytes);} }
        public string Ext {get {
            var s=Path.GetExtension(Name).TrimStart('.').ToUpperInvariant();
            return s.Length==0 ? "FILE" : s.Substring(0,Math.Min(4,s.Length)); }}
        public bool IsProgram {get {return Rules.IsProgram(Name);} }
        public string OpenLabel {get{return IsProgram?L.T("文件属性","Properties"):Rules.CanLaunch(Name)?L.T("打开原文件","Open file"):L.T("文件位置","Show in folder");} }
        public string OpenHint {get{return IsProgram?L.T("安装包或程序文件。仅显示属性，不执行程序","Show properties without running the program or installer."):Rules.CanLaunch(Name)?L.T("使用本机应用打开原文件","Open the original file with a local app."):L.T("仅在资源管理器中定位","Show the file in Explorer.");} }
        public string Destination {
            get { return (L.En ? (Category.Subpath.Contains("\\")?"Study\\":"")+Category.Title : Category.Subpath)+(Category==Rules.Shot ? @"\"+Month : "")+
                (Target!=null&&!Native.Same(Path.GetFileName(Target),Name) ? L.T("  (重名)","  (renamed)") : ""); }
        }
        public string PathHint {get {return FullName+"\n→  "+Target;} }
        public string Folder {get {return Path.Combine(Origin.Root,Rules.Home, Category.Subpath,
            Category==Rules.Shot ? Month : "");}}
    }
    internal static class Rules {
        internal const string Home="已整理";
        internal const FileAttributes Protected=FileAttributes.Hidden|FileAttributes.System|FileAttributes.ReparsePoint|
                FileAttributes.Offline|FileAttributes.Directory|FileAttributes.ReadOnly|FileAttributes.Temporary|
                (FileAttributes)0x00400000|(FileAttributes)0x00040000;
        internal static readonly Kind
            Shot=new Kind("shot","截图","截图"),
            Archive=new Kind("pack","压缩包","压缩包"),
            Setup=new Kind("setup","安装包","安装包"),
            Image=new Kind("image","图片","图片"),
            Doc=new Kind("doc","文档","文档"),
            Media=new Kind("media","音视频","音视频"),
            Sec=new Kind("sec","信息安全",@"学习资料\信息安全"),
            MathStudy=new Kind("math","高等数学",@"学习资料\高等数学"),
            CStudy=new Kind("c","C 语言",@"学习资料\C语言"),
            English=new Kind("en","英语",@"学习资料\英语"),
            Other=new Kind("other","待分类","待分类");
        internal static readonly Kind[] All={Shot,Archive,Setup,Image,Doc,Media,Sec,MathStudy,CStudy,English,Other};
        static HashSet<string> Set(string list) {return new HashSet<string>(list.Split(' '),StringComparer.OrdinalIgnoreCase);}
        static readonly HashSet<string>
            skip=Set(".lnk .url .webloc .website .appref-ms .pif .ini .sys .dll .drv .reg .swp .swo .part .crdownload .opdownload .download .partial .aria2 .tmp .temp .filepart .lock .dmp .log .key .pem .pfx .p12 .kdbx .env .cfg .config .cache .laccdb .vhd .vhdx .vmdk .vmx .db .sqlite .dat .bat .cmd .ps1 .psm1 .vbs .wsf .scr .js .bak .winmd .bin .tsc .torrent .jar"),
            shots=Set(".bmp .jpg .jpeg .png .gif .webp .heif .heic .avif .tiff .tif .jpe .jfif .svg"),
            archives=Set(".zip .7z .rar .tar .gz .bz2 .xz .tgz .zst"),
            setup=Set(".exe .msi .msix .msixbundle .appx .appxbundle .apk .iso .dmg .deb .rpm"),
            docs=Set(".pdf .doc .docx .ppt .pptx .xls .xlsx .csv .odt .ods .odp .rtf .txt .md .epub .mobi .wps .et .dps .chm .xmind .pages"),
            media=Set(".mkv .mp4 .webm .mov .avi .wmv .flv .m4v .mp3 .wav .wma .m4a .flac .aac .ogg .opus");
        static readonly Regex day=new Regex(
            @"(?<!\d)(?<year>20\d\d)(?:[\-_.年 ](?<month>1[0-2]|0?[1-9])[\-_.月 ](?<date>3[01]|[12]\d|0?[1-9])日?|"+
            @"(?<month>0[1-9]|1[0-2])(?<date>0[1-9]|[12]\d|3[01]))(?=(?:\d{6})?(?:\D|$))",RegexOptions.CultureInvariant);
        internal static bool IsProgram(string name) {return setup.Contains(Path.GetExtension(name));}
        internal static bool CanLaunch(string name) {
            var ext=Path.GetExtension(name);
            return (shots.Contains(ext)&&!ext.Equals(".svg",StringComparison.OrdinalIgnoreCase))||
                media.Contains(ext)||archives.Contains(ext)||(docs.Contains(ext)&&!ext.Equals(".chm",StringComparison.OrdinalIgnoreCase))||
                ext.Equals(".c",StringComparison.OrdinalIgnoreCase);
        }
        internal static bool Allowed(string name) {
            if(string.IsNullOrWhiteSpace(name)||name.StartsWith(".")||name.StartsWith("~")||
                name.TrimEnd(' ','.')!=name||name.IndexOfAny(Path.GetInvalidFileNameChars())>=0||
                name.IndexOf('\u202E')!=-1||name.IndexOf('\u202D')!=-1) return false;
            string ext=Path.GetExtension(name);
            return (CanLaunch(name)||IsProgram(name)||ext.Equals(".svg",StringComparison.OrdinalIgnoreCase)) &&
                !skip.Contains(ext) && !Regex.IsMatch(name,@"(?i)\.part\d+\.rar$|\.filepart\.|\.7z\.\d+$|\.zip\.\d+$|\.z\d\d$");
        }
        internal static string Size(long bytes) {
            int idx=0; double value=bytes; string[] unit={"B","KB","MB","GB","TB","PB"};
            while(value>=1024&&idx<unit.Length-1){value/=1024;idx++;}
            return value.ToString(idx==0?"0":value<10?"0.##":"0.#",CultureInfo.InvariantCulture)+" "+unit[idx];
        }
        internal static Kind Classify(Entry entry) {
            var name=entry.Name;
            var ext=Path.GetExtension(name);
            var stem=Path.GetFileNameWithoutExtension(name);
            DateTime when=entry.Modified;
            var m=day.Match(stem);
            bool named=false;
            if(m.Success) {
                DateTime parsed;
                string iso=m.Groups["year"].Value+"-"+m.Groups["month"].Value.PadLeft(2,'0')+"-"+m.Groups["date"].Value.PadLeft(2,'0');
                if(DateTime.TryParseExact(iso,"yyyy-MM-dd",CultureInfo.InvariantCulture,DateTimeStyles.None,out parsed)
                    &&parsed<=DateTime.Today.AddDays(2)) {when=parsed; named=true;}
            }
            entry.Month=when.ToString("yyyy-MM",CultureInfo.InvariantCulture);
            if(shots.Contains(ext) && (entry.Origin.Shots||Regex.IsMatch(stem,@"(?i)截图|屏幕快照|截屏|screenshot|screen[ _-]?(cap|shot)|snipaste"))) {
                entry.Reason=named?"文件名日期":"修改日期";
                return Shot;
            }
            entry.Reason="按文件类型";
            if(setup.Contains(ext)) return Setup;
            if(ext.Equals(".c",StringComparison.OrdinalIgnoreCase)) {entry.Reason="C 源文件";return CStudy;}
            if(docs.Contains(ext)||archives.Contains(ext)||shots.Contains(ext)||media.Contains(ext)) {
                entry.Reason="学科关键词";
                if(Regex.IsMatch(stem,@"(?i)信息安全|网络安全|网安|计算机网络|(?<![a-z])(?:ctf|cybersecurity|wireshark)(?![a-z])"))return Sec;
                if(Regex.IsMatch(stem,@"(?i)高数|高等数学|微积分|定积分|不定积分|导数|极限计算|calculus"))return MathStudy;
                if(Regex.IsMatch(stem,@"(?i)(?<![a-z])c\s*(语言|程序设计|程序编程|编程|programming)"))return CStudy;
                if(Regex.IsMatch(stem,@"(?i)英语|单词|雅思|托福|四级听力|六级听力|english|cet[- _]?[46]|ielts|toefl"))return English;
            }
            entry.Reason="按文件类型";
            if(archives.Contains(ext))return Archive;
            if(shots.Contains(ext))return Image;
            if(docs.Contains(ext))return Doc;
            if(media.Contains(ext))return Media;
            entry.Reason="请核对用途";
            return Other;
        }
    }
}
