// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace FileTidy {
    public sealed class UserRule {
        public bool Enabled { get; set; } = true;
        public string Name { get; set; } = "";
        public string Extensions { get; set; } = "";
        public string Contains { get; set; } = "";
        public string CategoryId { get; set; } = "";
        public string Folder { get; set; } = "";
    }

    // Snapshot the editable rules. A later edit cannot change a scan in progress.
    internal sealed class RuleBook {
        sealed class MatchRule {
            internal string Name, Keyword;
            internal HashSet<string> Extensions;
            internal Kind Target;
        }
        readonly List<MatchRule> active = new List<MatchRule>();
        internal Kind[] Categories { get; }

        const string Prefix = "custom:";
        const int MaxFolder = 64;
        static readonly UTF8Encoding StrictUtf8 = new UTF8Encoding(false, true);
        static readonly Regex UnsafeText = new Regex(@"[\p{Cc}\p{Cf}\p{Cs}\p{Zl}\p{Zp}]");
        static readonly Regex SimpleName = new Regex(@"\A[\p{L}\p{Nd}\p{M} _()（）【】&+.,，·-]+\z");
        static readonly Regex Device = new Regex(
            @"\A(?:CON|PRN|AUX|NUL|CLOCK\$|CONIN\$|CONOUT\$|COM[0-9]|LPT[0-9]) *(\.|\z)",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        static readonly HashSet<string> Reserved = new HashSet<string>(new[] {
            "Windows","Windows.old","WinSxS","System32","SysWOW64","System Volume Information",
            "Program Files","Program Files (x86)","WindowsApps","ProgramData","AppData","Recovery",
            "EFI","Boot","$Recycle.Bin","MSOCache","SystemResources","Config.Msi","DriverStore",
            "Windows Kits","desktop.ini","Thumbs.db","已整理","学习资料","截图","压缩包","安装包",
            "图片","文档","音视频","信息安全","高等数学","C 语言","C语言","英语","待分类",
            "Organized","Study","Study Materials","Screenshots","Archives","Installers","Pictures",
            "Images","Documents","Media","Information Security","Calculus","C Programming","English",
            "Uncategorized","Other","All categories","全部分类"
        }, StringComparer.OrdinalIgnoreCase);

        static bool ValidFolder(string folder) {
            if (string.IsNullOrWhiteSpace(folder) || folder.Length > MaxFolder ||
                !SimpleName.IsMatch(folder) || folder != folder.Trim() || folder[0] == '.' ||
                folder.EndsWith(".",StringComparison.Ordinal) || folder.Contains("..")) return false;
            string normalized = folder.Normalize(NormalizationForm.FormKC);
            if (!SimpleName.IsMatch(normalized) || Device.IsMatch(normalized) ||
                Reserved.Contains(normalized) || string.Equals(normalized,Rules.Home,StringComparison.OrdinalIgnoreCase))
                return false;
            foreach (var kind in Rules.All) {
                if (string.Equals(normalized,kind.Title,StringComparison.OrdinalIgnoreCase) ||
                    kind.Subpath.Split('\\','/').Contains(normalized,StringComparer.OrdinalIgnoreCase)) return false;
            }
            return true;
        }
        static string Encode(string folder) {
            return Prefix + Convert.ToBase64String(StrictUtf8.GetBytes(folder)).TrimEnd('=').Replace('+','-').Replace('/','_');
        }
        static Kind BuiltIn(string id) { return Rules.All.FirstOrDefault(k=>k.Id==id); }

        // A journal must remain usable after its originating rule is removed. Accept only
        // canonical, strictly decoded IDs and revalidate the single directory component.
        internal static Kind FromId(string id) {
            if (string.IsNullOrEmpty(id) || id.Length > Prefix.Length + MaxFolder*4) return null;
            if (!id.StartsWith(Prefix,StringComparison.Ordinal)) return BuiltIn(id);
            var raw = id.Substring(Prefix.Length);
            if (raw.Length==0 || raw.Length%4==1 || !Regex.IsMatch(raw,@"\A[A-Za-z0-9_-]+\z")) return null;
            try {
                var data = Convert.FromBase64String(raw.Replace('-','+').Replace('_','/') + new string('=',(4-raw.Length%4)%4));
                string folder = StrictUtf8.GetString(data);
                if (!ValidFolder(folder) || Encode(folder)!=id) return null;
                return new Kind(id,folder,folder);
            } catch (FormatException) {return null;}
              catch (ArgumentException) {return null;}
        }
        static ArgumentException Invalid(int index,string zh,string en) {
            return new ArgumentException(L.T("规则 "+index+"，"+zh,"Rule "+index+". "+en));
        }
        static HashSet<string> ParseExtensions(string value,int index) {
            var list = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var token in Regex.Split(value,@"[\p{Zs},，;；、]+")) {
                if (token.Length==0) continue;
                if (!Regex.IsMatch(token,@"\A\.?[A-Za-z0-9]{1,24}\z"))
                    throw Invalid(index,"扩展名格式不正确，请使用 pdf, docx 或 .pdf .docx。","Use file extensions such as pdf, docx or .pdf .docx.");
                string ext = token[0]=='.' ? token : "."+token;
                if (!Rules.Allowed("sample"+ext))
                    throw Invalid(index,"不支持或已保护的扩展名 "+ext+"。","Unsupported or protected extension "+ext+".");
                list.Add(ext);
            }
            if (list.Count==0 && value.Trim().Length!=0)
                throw Invalid(index,"请填写有效的扩展名。","Enter a valid extension.");
            return list;
        }
        internal RuleBook(IEnumerable<UserRule> rules) {
            var all = new List<Kind>(Rules.All);
            var folders = new Dictionary<string,Kind>(StringComparer.OrdinalIgnoreCase);
            int index=0;
            foreach (var r in rules ?? Enumerable.Empty<UserRule>()) {
                ++index;
                if (r==null) throw Invalid(index,"规则不能为空。","A rule cannot be null.");
                string name=r.Name??"", exts=r.Extensions??"", keyword=r.Contains??"", folder=r.Folder??"";
                if (new[]{name,exts,keyword,folder,r.CategoryId??""}.Any(x=>UnsafeText.IsMatch(x)))
                    throw Invalid(index,"字段含有控制字符或不可见字符。","Control or invisible characters are not allowed.");
                name=name.Trim(); keyword=keyword.Trim();
                var extensions=ParseExtensions(exts,index);
                if (extensions.Count==0 && keyword.Length==0)
                    throw Invalid(index,"请填写扩展名或文件名关键词。","Enter an extension or a filename keyword.");
                Kind target;
                if (r.CategoryId=="custom") {
                    if (!ValidFolder(folder))
                        throw Invalid(index,"请输入 1 至 64 个字符的单层文件夹名，不可使用路径或保留名称。",
                            "Enter a single folder name of 1 to 64 characters. Paths and reserved names are not allowed.");
                    string key=folder.Normalize(NormalizationForm.FormKC);
                    if (!folders.TryGetValue(key,out target)) {
                        target=new Kind(Encode(folder),folder,folder);
                        folders.Add(key,target);all.Add(target);
                    }
                } else {
                    target=BuiltIn(r.CategoryId);
                    if (target==null) throw Invalid(index,"目标分类不存在。","Unknown destination category.");
                    if (folder.Length!=0) throw Invalid(index,"内置分类不能另填目录。","Built-in categories cannot override the folder.");
                }
                if (r.Enabled) active.Add(new MatchRule {
                    Name=name.Length>0?name:L.T("规则 ","Rule ")+index,
                    Keyword=keyword, Extensions=extensions, Target=target
                });
            }
            Categories=all.ToArray();
        }
        internal Kind Classify(Entry entry) {
            var fallback=Rules.Classify(entry);
            string ext=Path.GetExtension(entry.Name);
            foreach (var rule in active) {
                if (rule.Extensions.Count>0 && !rule.Extensions.Contains(ext)) continue;
                if (rule.Keyword.Length>0 && entry.Name.IndexOf(rule.Keyword,StringComparison.OrdinalIgnoreCase)<0) continue;
                entry.Reason=L.T("自定义规则 · ","Custom rule · ")+rule.Name;
                return rule.Target;
            }
            return fallback;
        }
    }
}
