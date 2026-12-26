// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.IO;
using System.Linq;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

namespace FileTidy {
    internal static class Protection {
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("sfc.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
        [return:MarshalAs(UnmanagedType.Bool)]
        static extern bool SfcIsFileProtected(IntPtr rpc,string name);

        static readonly string[] ProtectedRoots = new[] {
            Environment.GetFolderPath(Environment.SpecialFolder.Windows), Environment.SystemDirectory,
            Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            Environment.GetEnvironmentVariable("ProgramW6432")
        }.Where(x=>!string.IsNullOrEmpty(x)).Select(x=>x.TrimEnd('\\')).ToArray();
        static readonly Regex OSMembers=new Regex(
            @"(?i)(^|\\)(Windows|Windows\.old|WinSxS|System32|SysWOW64|System Volume Information|"+
            @"Program Files(?: \(x86\))?|WindowsApps|ProgramData|AppData|Recovery|EFI|Boot|\$Recycle\.Bin|"+
            @"MSOCache|SystemResources|Config\.Msi|DriverStore|Windows Kits)(\\|$)",RegexOptions.CultureInvariant);
        static readonly Regex OSNames=new Regex(
            @"(?i)^(?:(?:explorer|winlogon|svchost|taskhostw|lsass|services|spoolsv|dwm|smss|csrss|rundll32|"+
            @"ntoskrnl|logonui|conhost|taskmgr|powershell|cmd|wininit|regedit|msiexec|bootsect|bcdedit|"+
            @"dllhost|winload|sihost|ctfmon|mshta|wscript|cscript|sfc|dism|trustedinstaller|systemsettings|"+
            @"securityhealthservice|msmpeng|runtimebroker)\.exe|ntuser(?:\..*)?|bootmgr|desktop\.ini|"+
            @"thumbs\.db|hiberfil\.sys|pagefile\.sys|swapfile\.sys|boot\.ini|ntldr|bcd|bootstat\.dat|"+
            @".+\.(?:sys|mui|ocx|dll|drv|efi|inf|cat|cpl|msu|cab|mum|wim|esd|winmd|manifest|nls|reg|ini|vxd|sdb|ax|tsp|pnf))$",
            RegexOptions.CultureInvariant);
        internal static bool SystemLocation(string path) {
            if(string.IsNullOrWhiteSpace(path)) return true;
            var normalized=Path.GetFullPath(path).TrimEnd('\\');
            if(normalized.Length<=3||OSMembers.IsMatch(normalized))return true;
            return ProtectedRoots.Any(p=>Native.Same(p,normalized)||normalized.StartsWith(p+"\\",StringComparison.OrdinalIgnoreCase));
        }
        internal static bool Excluded(string full,FileAttributes attr) {
            if((attr&Rules.Protected)!=0 || SystemLocation(Path.GetDirectoryName(full)) || OSNames.IsMatch(Path.GetFileName(full)))return true;
            if(!Rules.Allowed(Path.GetFileName(full)))return false;
            // Check actual Windows Resource Protection membership, including nonstandard file names.
            if(SfcIsFileProtected(IntPtr.Zero,full))return true;
            if(Path.GetExtension(full).Equals(".exe",StringComparison.OrdinalIgnoreCase)) {
                var info=FileVersionInfo.GetVersionInfo(full);
                if(OSNames.IsMatch(info.OriginalFilename??"") ||
                    Regex.IsMatch(info.ProductName??"",@"(?i)Windows.{0,12}(?:Operating System|操作系统|作業系統)"))
                    return true;
            }
            return false;
        }
        internal static FileStream CheckedRead(Entry row) {
            if(row==null||row.Origin==null||row.Origin.Problem!=null||!Rules.Allowed(row.Name)||
                SystemLocation(row.Origin.Root)|| !Native.Same(Path.Combine(row.Origin.Root,row.Name),row.FullName) ||
                !Native.Same(Native.Root(row.Origin.Path),row.Origin.Root))
                throw new IOException(L.T("来源目录已变更或文件在保护范围内，请重新扫描。","The source folder changed or the file is protected. Scan again."));
            if(!File.Exists(row.FullName)) throw new IOException(L.T("文件已不在原位置，请重新扫描。","The file is no longer in its original location. Scan again."));
            if(Excluded(row.FullName,File.GetAttributes(row.FullName))) throw new IOException(L.T("系统文件或受保护的文件已拦截。请重新扫描。","Access to a system or protected file was blocked. Scan again."));
            var f=new FileStream(row.FullName,FileMode.Open,FileAccess.Read,FileShare.Read,65536,FileOptions.RandomAccess);
            try {
                if(!Native.Same(Native.PhysicalPath(f.SafeFileHandle),row.FullName)||
                    Native.Stamp(f.SafeFileHandle)!=row.Identity||f.Length!=row.Bytes)
                    throw new IOException(L.T("文件已被更换或修改，请先重新扫描。","The file was replaced or modified. Scan again."));
                if(!row.IsProgram&&f.Length>=2) {
                    bool program=f.ReadByte()==77&&f.ReadByte()==90;
                    f.Position=0;
                    if(program) throw new IOException(L.T("内容疑似可执行文件，与扩展名不符，已停止处理。","The contents look executable and do not match the extension. Processing stopped."));
                }
                return f;
            }catch{f.Dispose();throw;}
        }
    }
}
