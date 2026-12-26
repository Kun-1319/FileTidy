// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.IO;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using Microsoft.Win32.SafeHandles;

namespace FileTidy
{
    public sealed class Operation {
        public string Root {get;set;}
        public string Original {get;set;}
        public string Final {get;set;}
        public string Category {get;set;}
        public string Month {get;set;}
        public string Fingerprint {get;set;}
        public string State {get;set;}
        public string Error {get;set;}
        [ScriptIgnore] public bool Selected { get {return false;} }
        [ScriptIgnore] public string ShortName {get {return Path.GetFileName(Original);} }
        [ScriptIgnore] public string PathDetail {get {return Original+"\n"+Final;} }
        [ScriptIgnore] public string DisplayState {get {
            if(!string.IsNullOrEmpty(Error))return ContentText.Get(Error);
            switch(State) {
                case "done": return L.T("已整理","Organized");
                case "back": return L.T("已撤销","Undone");
                case "failed": return L.T("未移动","Not moved");
                default:return L.T("需核对","Review needed");
            }
        }}
        [ScriptIgnore] public bool CanUndo {get {return State=="done"||State=="pending"||State=="returning";} }
    }
    public sealed class Batch {
        public string Id {get;set;}
        public string Created {get;set;}
        public List<Operation> Items {get;set;}
        [ScriptIgnore] public string Label {get {
            int available=Items.Count(x=>x.CanUndo);
            return Created+"     ·     "+L.T(available+" 项待撤销 / 共 "+Items.Count+" 项",available+" of "+Items.Count+" can be undone");
        }}
        public override string ToString() {return Label;}
    }
    internal sealed class Journals {
        internal readonly string DataPath;
        internal int Damaged;
        readonly JavaScriptSerializer json=new JavaScriptSerializer {MaxJsonLength=32*1024*1024,RecursionLimit=12};
        internal Journals(string folder=null) {
            DataPath=folder??Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"FileTidy","History");
        }
        internal IEnumerable<Batch> Load() {
            Damaged=0;
            if(!Directory.Exists(DataPath)) return new List<Batch>();
            var all=new List<Batch>();
            foreach(string file in Directory.EnumerateFiles(DataPath,"*.json").OrderByDescending(x=>x)) {
                try {
                    if(new FileInfo(file).Length>json.MaxJsonLength)throw new IOException();
                    var b=json.Deserialize<Batch>(File.ReadAllText(file,Encoding.UTF8));
                    if (b==null || b.Id!=Path.GetFileNameWithoutExtension(file) || !Valid(b.Id) ||
                        b.Items==null || b.Items.Any(x=>x==null||x.Original==null||x.Final==null||x.Fingerprint==null))
                        throw new IOException();
                    foreach(var op in b.Items) {
                        if(op.State=="pending"||op.State=="returning") {
                            // A crash can happen after the filesystem operation and before the final journal update.
                            op.Error="上次操作中断，撤销时核验";
                        }
                    }
                    all.Add(b);
                } catch(Exception) {Damaged++;}
            }
            return all;
        }
        static bool Valid(string id) {return id!=null&&Regex.IsMatch(id,@"\A\d{17}-[a-f0-9]{32}\z");}
        internal void Save(Batch b) {
            if(!Valid(b.Id))throw new IOException(ContentText.Get("记录编号不合法"));
            Directory.CreateDirectory(DataPath);
            if((File.GetAttributes(DataPath)&FileAttributes.ReparsePoint)!=0)throw new IOException(ContentText.Get("记录路径异常"));
            var path=Path.Combine(DataPath,b.Id+".json");
            var temp=Path.Combine(DataPath,b.Id+"-"+Guid.NewGuid().ToString("N")+".tmp");
            var buf=Encoding.UTF8.GetBytes(json.Serialize(b));
            if(buf.Length>json.MaxJsonLength)throw new IOException(ContentText.Get("本批文件过多，请分批整理"));
            using(var f=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None)) {
                f.Write(buf,0,buf.Length);f.Flush(true);
            }
            if(File.Exists(path)) File.Replace(temp,path,null);
            else File.Move(temp,path);
        }
    }
    internal sealed class Mover {
        readonly Journals journal;
        readonly List<Source> sources;
        internal Mover(Journals journal,List<Source> sources) {this.journal=journal;this.sources=sources;}
        internal Batch Apply(List<Entry> entries) {
            if(entries.Count==0)throw new IOException(ContentText.Get("请先勾选文件"));
            var now=DateTime.Now;
            var b=new Batch {
                Id=now.ToString("yyyyMMddHHmmssfff",CultureInfo.InvariantCulture)+"-"+Guid.NewGuid().ToString("N"),
                Created=now.ToString("yyyy-MM-dd  HH:mm:ss",CultureInfo.InvariantCulture),
                Items=entries.Select(e=>new Operation {
                    Root=e.Origin.Root,Original=e.FullName,Final=e.Target,Category=e.Category.Id,
                    Month=e.Month,Fingerprint=e.Identity, State="pending"
                }).ToList()
            };
            journal.Save(b);
            foreach(var op in b.Items) {
                try {Transfer(op,false);op.State="done";}
                catch(Exception ex){op.State="failed"; op.Error=ex.Message;}
            }
            Commit(b);
            return b;
        }
        internal void Undo(Batch b) {
            foreach(var op in b.Items.Where(o=>o.CanUndo))op.State="returning";
            journal.Save(b);
            foreach(var op in b.Items.Where(o=>o.State=="returning")) {
                try {Transfer(op,true); op.State="back"; op.Error=null;}
                catch(Exception ex){op.State="done"; op.Error=ex.Message;}
            }
            Commit(b);
        }
        void Commit(Batch b) {
            try{journal.Save(b);}
            catch(Exception ex) {throw new IOException(L.T("文件操作已结束，记录更新失败。预先保存的记录仍可用于核验和撤销。\n","File operations finished, but the history update failed. The saved record can still be used for verification and undo.\n")+ex.Message);}
        }
        // Accept only one of the known roots and a destination produced by our own category rules.
        void Validate(Operation op) {
            var source=sources.FirstOrDefault(x=>x.Root!=null && Native.Same(x.Root,op.Root) && x.Problem==null);
            if(source==null)throw new IOException(L.T("请在设置中重新启用或添加原目录，再重试。","Enable or re-add the original folder in Settings and retry."));
            if(!Native.Same(source.Custom?FolderPolicy.Resolve(source.Path):Native.Root(source.Path),source.Root))
                throw new IOException(ContentText.Get("来源目录已变化"));
            var name=Path.GetFileName(op.Original);
            if(Protection.SystemLocation(source.Root))throw new IOException(ContentText.Get("系统位置受保护"));
            if(!Rules.Allowed(name)||!Native.Same(Path.Combine(source.Root,name),op.Original))throw new IOException(ContentText.Get("原路径不符合规则"));
            var c=RuleBook.FromId(op.Category);
            if(c==null||op.Month==null||!Regex.IsMatch(op.Month,@"\A\d{4}-(0[1-9]|1[0-2])\z"))
                throw new IOException(ContentText.Get("记录中的分类有误"));
            string expected=Path.Combine(source.Root,Rules.Home,c.Subpath,c==Rules.Shot?op.Month:"");
            if(!Native.Same(Path.GetDirectoryName(op.Final),expected.TrimEnd('\\')))throw new IOException(ContentText.Get("目标目录超出范围"));
            var finalName=Path.GetFileName(op.Final);
            if(!Native.Same(name,finalName)) {
                var suffix=Regex.Match(Path.GetFileNameWithoutExtension(finalName),@" \((\d{1,4})\)$");
                int index;
                if(!suffix.Success||!int.TryParse(suffix.Groups[1].Value,out index)||index<2||
                    !Native.Same(finalName,Inventory.UniqueName(name,index)))throw new IOException(ContentText.Get("目标名称与记录不符"));
            }
        }
        static void Pin(List<SafeFileHandle> locks,string dir) {
            if((File.GetAttributes(dir)&FileAttributes.ReparsePoint)!=0)throw new IOException(ContentText.Get("已拦截目录链接"));
            var handle=Native.Folder(dir,true);locks.Add(handle);
            if(!Native.Same(Native.PhysicalPath(handle),dir))throw new IOException(ContentText.Get("目录位置已变化"));
        }
        void Transfer(Operation op,bool undo) {
            Validate(op);
            var from=undo?op.Final:op.Original;
            var to=undo?op.Original:op.Final;
            var locks=new List<SafeFileHandle>();
            try {
                Pin(locks,op.Root);
                if(undo && File.Exists(to) && !File.Exists(from) && Native.Inspect(to)==op.Fingerprint)return;
                if(File.Exists(to)||Directory.Exists(to))
                    throw new IOException(ContentText.Get(undo?"原位置已被占用，未覆盖":"预览后出现重名，请刷新"));
                if(!File.Exists(from))throw new IOException(ContentText.Get("找不到文件，请刷新"));
                if(Protection.Excluded(from,File.GetAttributes(from))||Protection.SystemLocation(Path.GetDirectoryName(to)))
                    throw new IOException(ContentText.Get("检测到受保护文件或系统位置，已跳过"));
                string cur=op.Root;
                var pieces=Path.GetDirectoryName(op.Final).Substring(op.Root.Length+1).Split('\\');
                if(undo) {
                    foreach(var piece in pieces) {cur=Path.Combine(cur,piece);Pin(locks,cur);}
                }
                // Keep a read handle while renaming. Deny writers and re-check the exact file identity.
                using(var hold=new FileStream(from,FileMode.Open,FileAccess.Read,FileShare.Read|FileShare.Delete)) {
                    if(!Native.Same(Native.PhysicalPath(hold.SafeFileHandle),from)||
                       Native.Stamp(hold.SafeFileHandle)!=op.Fingerprint)throw new IOException(ContentText.Get("文件已变化，保留原位"));
                    if(!undo) {
                        foreach(var piece in pieces) {
                            cur=Path.Combine(cur,piece);
                            if(!Directory.Exists(cur))Directory.CreateDirectory(cur);
                            Pin(locks,cur);
                        }
                    }
                    File.Move(from,to); // same physical root, never replace another file
                }
            } finally {
                for(int i=locks.Count-1;i>=0;i--)locks[i].Dispose();
            }
        }
    }
}
