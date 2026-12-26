// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace FileTidy {
    // The Windows shell's folder selector, including the Explorer address bar.
    internal static class FolderPicker {
        [ComImport,Guid("DC1C5A9C-E88A-4DDE-A5A1-60F82A20AEF7")]
        class OpenDialog {}
        [ComImport,Guid("42F85136-DB7E-439C-85F1-E4075D135FC8"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IFileDialog {
            [PreserveSig] int Show(IntPtr owner);
            void SetFileTypes(uint count, IntPtr types);
            void SetFileTypeIndex(uint index);
            void GetFileTypeIndex(out uint index);
            void Advise(IntPtr sink, out uint cookie);
            void Unadvise(uint cookie);
            void SetOptions(uint options);
            void GetOptions(out uint options);
            void SetDefaultFolder(IShellItem item);
            void SetFolder(IShellItem item);
            void GetFolder(out IShellItem item);
            void GetCurrentSelection(out IShellItem item);
            void SetFileName([MarshalAs(UnmanagedType.LPWStr)] string value);
            void GetFileName(out IntPtr name);
            void SetTitle([MarshalAs(UnmanagedType.LPWStr)] string value);
            void SetOkButtonLabel([MarshalAs(UnmanagedType.LPWStr)] string value);
            void SetFileNameLabel([MarshalAs(UnmanagedType.LPWStr)] string value);
            void GetResult(out IShellItem result);
        }
        [ComImport,Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IShellItem {
            void BindToHandler(IntPtr context,ref Guid bhid,ref Guid id,out IntPtr obj);
            void GetParent(out IShellItem parent);
            void GetDisplayName(uint form,out IntPtr text);
        }
        internal static string Pick(Window owner) {
            const uint folders=0x20, localFS=0x40, mustExist=0x800, noChangeDir=8, noRecent=0x02000000;
            var dialog=(IFileDialog)new OpenDialog();
            IShellItem item=null;
            IntPtr name=IntPtr.Zero;
            try {
                dialog.GetOptions(out uint flags);
                dialog.SetOptions(flags|folders|localFS|mustExist|noChangeDir|noRecent);
                dialog.SetTitle(L.T("添加扫描目录","Add a folder to scan"));
                dialog.SetOkButtonLabel(L.T("添加文件夹","Add folder"));
                int result=dialog.Show(new WindowInteropHelper(owner).Handle);
                if(result==unchecked((int)0x800704C7))return null;
                Marshal.ThrowExceptionForHR(result);
                dialog.GetResult(out item);
                item.GetDisplayName(0x80058000,out name); // SIGDN_FILESYSPATH
                return Marshal.PtrToStringUni(name);
            } finally {
                if(name!=IntPtr.Zero)Marshal.FreeCoTaskMem(name);
                if(item!=null)Marshal.ReleaseComObject(item);
                Marshal.ReleaseComObject(dialog);
            }
        }
    }
}
