// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;

namespace FileTidy {
    internal static class FolderPolicy {
        // Check the textual form before probing the filesystem. Never resolve a relative path,
        // UNC path, drive root, or a path through a junction supplied in the settings file.
        internal static string Normalize(string input) {
            string raw=(input??"").Trim();
            if(raw.Length>=2 && raw[0]=='"' && raw[raw.Length-1]=='"') raw=raw.Substring(1,raw.Length-2);
            raw=raw.Replace('/','\\').TrimEnd('\\');
            if(raw.Length<4 || raw.Length>1024 || raw[1]!=':' || raw[2]!='\\' ||
               !(raw[0]>='A'&&raw[0]<='Z'||raw[0]>='a'&&raw[0]<='z'))
                throw new ArgumentException(L.T("请选择本机固定磁盘里的文件夹，不能使用磁盘根目录或网络路径。","Choose a folder on a local fixed drive. Drive roots and network paths are not supported."));
            var parts=raw.Substring(3).Split('\\');
            if(parts.Any(p=>p.Length==0 || p.TrimEnd(' ','.')!=p || p.IndexOfAny(Path.GetInvalidFileNameChars())>=0))
                throw new ArgumentException(L.T("请填写完整的文件夹路径。","Enter the full folder path."));
            if(parts.Any(p=>Native.Same(p,Rules.Home)))
                throw new ArgumentException(L.T("请不要重复扫描「已整理」及其子目录。","The output folder and its subfolders cannot be scanned."));
            var full=Path.GetFullPath(raw);
            if(Protection.SystemLocation(full)) throw new IOException(ContentText.Get("受保护的系统位置，不扫描"));
            return full;
        }
        internal static string Resolve(string input) {
            var full=Normalize(input);
            var current=Path.GetPathRoot(full);
            if(new DriveInfo(current).DriveType!=DriveType.Fixed)
                throw new IOException(ContentText.Get("仅支持本机固定磁盘上的目录"));
            foreach(var part in full.Substring(3).Split('\\')) {
                current=Path.Combine(current,part);
                if(!Directory.Exists(current)) throw new DirectoryNotFoundException(ContentText.Get("未找到此位置"));
                var attr=File.GetAttributes(current);
                if((attr&FileAttributes.ReparsePoint)!=0)throw new IOException(ContentText.Get("已拦截目录链接"));
                if((attr&(FileAttributes.System|FileAttributes.Hidden|FileAttributes.Offline))!=0)
                    throw new IOException(L.T("不扫描系统、隐藏或离线目录。","System, hidden and offline folders cannot be scanned."));
            }
            var root=Native.Root(full);
            if(!Native.Same(root,full)||Protection.SystemLocation(root))
                throw new IOException(ContentText.Get("目录位置已变化"));
            return root;
        }
        internal static string Add(string input,IEnumerable<string> added,IEnumerable<Source> defaults) {
            var root=Resolve(input);
            foreach(var s in defaults) {
                string actual=s.Path;
                if(Native.Same(root,actual))throw new ArgumentException(L.T("此目录已在默认位置中，请直接勾选。","This folder is already in the default list. Enable it there."));
                try { if(!string.IsNullOrEmpty(s.Path) && s.Path.Length>3 && s.Path[1]==':' &&
                         new DriveInfo(s.Path.Substring(0,1)).DriveType==DriveType.Fixed)actual=Native.Root(s.Path); }
                catch (Exception) {continue;}
                if(Native.Same(root,actual))throw new ArgumentException(L.T("此目录已在默认位置中，请直接勾选。","This folder is already in the default list. Enable it there."));
            }
            if(added.Any(p=>Native.Same(p,root)))throw new ArgumentException(ContentText.Get("与其他位置重复"));
            return root;
        }
    }

    public sealed class Preferences {
        public int Version {get;set;}=1;
        public string Language {get;set;}=L.DefaultLanguage;
        public string Theme {get;set;}="system";
        public List<string> Disabled {get;set;}=new List<string>();
        public List<string> Folders {get;set;}=new List<string>();
        public List<UserRule> Rules {get;set;}=new List<UserRule>();
        internal static readonly string[] Keys={"downloads","screenshots","desktop","lenovo"};
        internal List<Source> Sources(List<Source> defaults=null) {
            var result=(defaults??Source.DefaultLocations()).Where(x=>!Disabled.Contains(x.Key)).ToList();
            foreach(var path in Folders) {
                var name=Path.GetFileName(path);
                if(Folders.Count(p=>Native.Same(Path.GetFileName(p),name))>1)name+="  ·  "+Path.GetDirectoryName(path);
                result.Add(new Source(name,path){Custom=true});
            }
            return result;
        }
        internal Preferences Copy() {return SettingsStore.Decode(new JavaScriptSerializer().Serialize(this));}
        internal void Validate() {
            if(Version!=1 || (Language!="zh" && Language!="en") ||
               (Theme!="system" && Theme!="light" && Theme!="dark") ||
               Disabled==null || Disabled.Any(x=>!Keys.Contains(x)) || Disabled.Distinct().Count()!=Disabled.Count ||
               Folders==null || Folders.Count>128 || Folders.Any(p=>p==null || FolderPolicy.Normalize(p)!=p) ||
               Folders.Distinct(StringComparer.OrdinalIgnoreCase).Count()!=Folders.Count ||
               Rules==null || Rules.Count>128)
                throw new InvalidDataException(L.T("设置格式无效。最多支持 128 个自定义目录和 128 条规则。","Invalid settings. Up to 128 custom folders and 128 rules are supported."));
            new RuleBook(Rules);
        }
    }

    internal sealed class SettingsStore {
        internal readonly string FileName;
        internal bool Invalid {get;private set;}
        const int Limit=1024*1024;
        internal SettingsStore(string path=null) {
            FileName=path??Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"FileTidy","settings.json");
        }
        static void CheckKeys(Dictionary<string,object> map,params string[] allowed) {
            if(map==null || map.Count!=allowed.Length || allowed.Any(key=>!map.ContainsKey(key)))
                throw new InvalidDataException(L.T("设置字段与当前版本不兼容。","The settings format is incompatible with this version."));
        }
        internal static Preferences Decode(string input) {
            var json=new JavaScriptSerializer{MaxJsonLength=Limit,RecursionLimit=10};
            var map=json.DeserializeObject(input) as Dictionary<string,object>;
            CheckKeys(map,"Version","Language","Theme","Disabled","Folders","Rules");
            if(!(map["Version"] is int) || !(map["Language"] is string) || !(map["Theme"] is string)
               || !(map["Disabled"] is object[] d) || d.Any(x=>!(x is string))
               || !(map["Folders"] is object[] f) || f.Any(x=>!(x is string))
               || !(map["Rules"] is object[] rules)) throw new InvalidDataException();
            foreach(var item in rules) {
                var rule=item as Dictionary<string,object>;
                CheckKeys(rule,"Enabled","Name","Extensions","Contains","CategoryId","Folder");
                if(!(rule["Enabled"] is bool)||rule.Any(kv=>kv.Key!="Enabled"&&!(kv.Value is string)))
                    throw new InvalidDataException();
            }
            var result=json.ConvertToType<Preferences>(map);
            result.Validate();
            return result;
        }
        internal Preferences Load() {
            Invalid=false;
            if(!File.Exists(FileName))return new Preferences();
            try {
                var info=new FileInfo(FileName);
                if(info.Length>Limit||(info.Attributes&FileAttributes.ReparsePoint)!=0)throw new InvalidDataException();
                return Decode(File.ReadAllText(FileName,new UTF8Encoding(false,true)));
            } catch(Exception) {
                // Fail closed. Do not unexpectedly enable sources or overwrite a newer configuration.
                Invalid=true;
                return new Preferences {Disabled=Preferences.Keys.ToList()};
            }
        }
        internal void Save(Preferences data) {
            data.Validate();
            var buffer=Encoding.UTF8.GetBytes(new JavaScriptSerializer().Serialize(data));
            if(buffer.Length>Limit)throw new IOException(L.T("设置文件过大。","Settings file is too large."));
            var dir=Directory.CreateDirectory(Path.GetDirectoryName(FileName));
            if((dir.Attributes&FileAttributes.ReparsePoint)!=0 ||
               (File.Exists(FileName)&&(File.GetAttributes(FileName)&FileAttributes.ReparsePoint)!=0))
                throw new IOException(ContentText.Get("已拦截目录链接"));
            var temp=Path.Combine(dir.FullName,Guid.NewGuid().ToString("N")+".tmp");
            using(var stream=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None)) {
                stream.Write(buffer,0,buffer.Length);stream.Flush(true);
            }
            if(File.Exists(FileName))File.Replace(temp,FileName,Invalid?FileName+"."+Guid.NewGuid().ToString("N")+".bak":null);
            else File.Move(temp,FileName);
            Invalid=false;
        }
    }
}
