// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;

namespace FileTidy
{
    internal sealed class Inventory
    {
        internal readonly List<Source> Sources;
        internal readonly List<Entry> Rows=new List<Entry>();
        internal int CompareErrors;
        internal bool Compared;
        internal Inventory(List<Source> sources) { Sources=sources; }
        internal static Inventory Read(List<Source> sources, RuleBook book=null) {
            var result=new Inventory(sources);
            var visited=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var s in sources) {
                s.Ignored=s.Shortcuts=s.Failed=s.ProtectedCount=0; s.Problem=null;s.Root=null;
                try {
                    if (s.Custom) s.Root=FolderPolicy.Resolve(s.Path);
                    else if (string.IsNullOrEmpty(s.Path) || !Directory.Exists(s.Path)) {
                        s.Problem="未找到此位置";continue;
                    } else s.Root=Native.Root(s.Path);
                    if (Protection.SystemLocation(s.Root)) {s.Problem="受保护的系统位置，不扫描";continue;}
                    if(!visited.Add(s.Root)) { s.Problem="与其他位置重复"; continue; }
                    foreach (var f in new DirectoryInfo(s.Root).EnumerateFiles("*",SearchOption.TopDirectoryOnly)) {
                        try {
                            if (Protection.Excluded(f.FullName,f.Attributes)) {
                                s.Ignored++;s.ProtectedCount++;continue;
                            }
                            if ((f.Attributes & Rules.Protected)!=0 || !Rules.Allowed(f.Name) ||
                                Native.Same(f.FullName,System.Reflection.Assembly.GetExecutingAssembly().Location) ||
                                File.Exists(f.FullName+".aria2") || File.Exists(f.FullName+".crdownload")) {
                                s.Ignored++;
                                if (f.Extension.Equals(".lnk",StringComparison.OrdinalIgnoreCase)) s.Shortcuts++;
                                continue;
                            }
                            var row=new Entry {Origin=s,FullName=f.FullName,Name=f.Name,Bytes=f.Length,
                                Modified=f.LastWriteTime, Identity=Native.Inspect(f.FullName)};
                            row.Category=book==null?Rules.Classify(row):book.Classify(row);
                            row.Target=Suggest(row);
                            result.Rows.Add(row);
                        } catch (Exception) {s.Failed++;}
                    }
                } catch (Exception e) {s.Problem=e.Message;}
            }
            return result;
        }
        internal static string Suggest(Entry e) {
            var dir=e.Folder;
            for(int i=1;i<=9999;i++) {
                var file=Path.Combine(dir,UniqueName(e.Name,i));
                if(!File.Exists(file)&&!Directory.Exists(file))return file;
            }
            throw new IOException(ContentText.Get("目标位置重名文件过多"));
        }
        internal static string UniqueName(string name,int i) {
            return i==1 ? name : Path.GetFileNameWithoutExtension(name)+" ("+i+")"+Path.GetExtension(name);
        }
        // Only equal-length candidates are opened. Hashes live in memory for this scan.
        internal void Compare() {
            int n=0; CompareErrors=0;
            var groups=Rows.Where(x=>x.Bytes>0).GroupBy(x=>x.Bytes).Where(g=>g.Count()>1).OrderByDescending(g=>g.Key);
            foreach(var e in Rows)e.Group=0;
            foreach(var group in groups) {
                var map=new Dictionary<string,List<Entry>>(StringComparer.Ordinal);
                foreach(var e in group) {
                    try {
                        string digest;
                        using(var f=Protection.CheckedRead(e))
                        using(var hash=SHA256.Create()) {
                            if(!Native.Same(Native.PhysicalPath(f.SafeFileHandle),e.FullName)||
                               e.Identity!=Native.Stamp(f.SafeFileHandle)) throw new IOException(ContentText.Get("文件已变化"));
                            digest=Convert.ToBase64String(hash.ComputeHash(f));
                        }
                        List<Entry> matches;
                        if(!map.TryGetValue(digest,out matches)) map[digest]=matches=new List<Entry>();
                        matches.Add(e);
                    } catch(Exception) {CompareErrors++;}
                }
                foreach(var same in map.Values.Where(x=>x.Count>1)) {
                    ++n; foreach(var row in same) row.Group=n;
                }
            }
            Compared=true;
        }
    }
}
