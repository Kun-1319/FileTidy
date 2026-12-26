// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace FileTidy {
    // Windows SDK: ShObjIdl_core.h and shellapi.h. One Shell operation per file.
    // Never retry with a different API or a less restrictive flag set.
    internal static class RecycleBin {
        const uint FOF_SILENT=0x0004, FOF_FILESONLY=0x0080, FOF_NOERRORUI=0x0400,
            FOF_NORECURSION=0x1000, FOF_NO_CONNECTED_ELEMENTS=0x2000,
            FOF_WANTNUKEWARNING=0x4000, FOFX_RECYCLEONDELETE=0x00080000, FOFX_EARLYFAILURE=0x00100000;
        // Never silently answer yes to a permanent-deletion prompt.
        const uint Options=FOFX_RECYCLEONDELETE|FOF_WANTNUKEWARNING|FOF_SILENT|FOF_FILESONLY|
            FOF_NOERRORUI|FOFX_EARLYFAILURE|FOF_NORECURSION|FOF_NO_CONNECTED_ELEMENTS;
        static readonly Guid CLSID_FileOperation=new Guid("3AD05575-8857-4850-9277-11B85BDB8E09");

        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("shell32.dll",ExactSpelling=true,CharSet=CharSet.Unicode)]
        internal static extern int SHCreateItemFromParsingName(string path,IntPtr bind,ref Guid iid,
            [MarshalAs(UnmanagedType.Interface)]out IRecycleShellItem item);

        internal static void Send(Entry row) {
            if(Thread.CurrentThread.GetApartmentState()!=ApartmentState.STA)
                throw new IOException(L.T("回收站操作需要 STA 线程。","The Recycle Bin requires an STA thread."));
            if(Environment.OSVersion.Platform!=PlatformID.Win32NT || Environment.OSVersion.Version<new Version(6,2))
                throw new IOException(L.T("当前系统不支持此回收站操作。","This system does not support this Recycle Bin operation."));
            if(row==null||row.Origin==null||string.IsNullOrWhiteSpace(row.Identity))
                throw new IOException(L.T("文件信息不完整，请重新扫描。","Incomplete file information. Scan again."));
            // Capture the original selection before the Shell pumps window messages.
            var source=new Source(row.Origin.Label,row.Origin.Path,row.Origin.Shots) {
                Root=row.Origin.Root,Problem=row.Origin.Problem
            };
            var target=new Entry{Origin=source,Name=row.Name,FullName=row.FullName,Bytes=row.Bytes,Identity=row.Identity};
            try {
                using(var check=Protection.CheckedRead(target)) {}
                using(var root=Native.Folder(source.Root,true))
                using(var file=Native.CreateFile(target.FullName,0,(uint)(FileShare.Read|FileShare.Delete),
                        IntPtr.Zero,3,0x00200000,IntPtr.Zero)) {
                    if(file.IsInvalid||!Native.Same(Native.PhysicalPath(root),source.Root)||
                       !Native.Same(Native.PhysicalPath(file),target.FullName)||Native.Stamp(file)!=target.Identity)
                        throw new IOException(L.T("文件或位置已变化，操作已停止。","The file or folder changed. Operation stopped."));
                    Perform(target,file);
                }
            }catch(IOException){throw;}
            catch(Exception ex) {
                throw new IOException(L.T("Windows 无法确认回收结果，请检查原位置和回收站。","Windows could not confirm recycling. Check the original location and Recycle Bin.")+
                    " (0x"+ex.HResult.ToString("X8")+")",ex);
            }
        }
        static void RequireSuccess(int hr) {
            if(hr!=0)throw new IOException(L.T("Windows 未确认回收操作成功。","Windows did not confirm a successful recycle operation.")+
                " (0x"+hr.ToString("X8")+")");
        }
        static void Perform(Entry row,SafeFileHandle file) {
            IRecycleShellItem item=null;
            IFileOperation op=null;
            var sink=new RecycleGuard(row,file);
            uint cookie=0;bool attached=false;
            try {
                Guid iid=typeof(IRecycleShellItem).GUID;
                RequireSuccess(SHCreateItemFromParsingName(row.FullName,IntPtr.Zero,ref iid,out item));
                if(!sink.Matches(item))
                    throw new IOException(L.T("系统返回的文件路径与所选文件不符。","Windows returned a different path for the selected file."));
                op=(IFileOperation)Activator.CreateInstance(Type.GetTypeFromCLSID(CLSID_FileOperation,true));
                RequireSuccess(op.SetOperationFlags(Options));
                // A global sink also sees any unexpected secondary items. Do not register it twice.
                RequireSuccess(op.Advise(sink,out cookie));
                attached=true;
                RequireSuccess(op.DeleteItem(item,IntPtr.Zero));
                int result=op.PerformOperations();
                int status=op.GetAnyOperationsAborted(out bool aborted);
                if(sink.Error!=null)throw new IOException(sink.Error);
                RequireSuccess(result);
                RequireSuccess(status);
                if(aborted)throw new IOException(L.T("回收操作被取消或中止。","Recycling was canceled or aborted."));
                if(!sink.Confirmed||File.Exists(row.FullName)||Directory.Exists(row.FullName))
                    throw new IOException(L.T("未能确认文件已移入回收站，请检查原位置和回收站。","Recycling was not confirmed. Check the original location and Recycle Bin."));
            }finally {
                try {if(attached)op.Unadvise(cookie);}
                finally {
                    if(op!=null&&Marshal.IsComObject(op))Marshal.ReleaseComObject(op);
                    if(item!=null&&Marshal.IsComObject(item))Marshal.ReleaseComObject(item);
                    GC.KeepAlive(sink);
                }
            }
        }

        // Preserve the exact IUnknown vtable order, including unused slots.
        [ComImport,Guid("947AAB5F-0A5C-4C13-B4D6-4BF7836FC9F8"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IFileOperation {
            [PreserveSig]int Advise([MarshalAs(UnmanagedType.Interface)]IRecycleProgressSink sink,out uint cookie);
            [PreserveSig]int Unadvise(uint cookie);
            [PreserveSig]int SetOperationFlags(uint flags);
            [PreserveSig]int SetProgressMessage(IntPtr message);
            [PreserveSig]int SetProgressDialog(IntPtr dialog);
            [PreserveSig]int SetProperties(IntPtr properties);
            [PreserveSig]int SetOwnerWindow(IntPtr window);
            [PreserveSig]int ApplyPropertiesToItem(IntPtr item);
            [PreserveSig]int ApplyPropertiesToItems(IntPtr items);
            [PreserveSig]int RenameItem(IntPtr item,IntPtr name,IntPtr sink);
            [PreserveSig]int RenameItems(IntPtr items,IntPtr name);
            [PreserveSig]int MoveItem(IntPtr item,IntPtr folder,IntPtr name,IntPtr sink);
            [PreserveSig]int MoveItems(IntPtr items,IntPtr folder);
            [PreserveSig]int CopyItem(IntPtr item,IntPtr folder,IntPtr name,IntPtr sink);
            [PreserveSig]int CopyItems(IntPtr items,IntPtr folder);
            [PreserveSig]int DeleteItem([MarshalAs(UnmanagedType.Interface)]IRecycleShellItem item,IntPtr sink);
            [PreserveSig]int DeleteItems(IntPtr items);
            [PreserveSig]int NewItem(IntPtr folder,uint attr,IntPtr name,IntPtr template,IntPtr sink);
            [PreserveSig]int PerformOperations();
            [PreserveSig]int GetAnyOperationsAborted([MarshalAs(UnmanagedType.Bool)]out bool aborted);
        }
    }

    [ComImport,Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IRecycleShellItem {
        [PreserveSig]int BindToHandler(IntPtr context,ref Guid handler,ref Guid iid,out IntPtr result);
        [PreserveSig]int GetParent(out IntPtr parent);
        [PreserveSig]int GetDisplayName(uint display,[MarshalAs(UnmanagedType.LPWStr)]out string name);
        [PreserveSig]int GetAttributes(uint mask,out uint attrs);
        [PreserveSig]int Compare(IntPtr other,uint hint,out int order);
    }

    // IFileOperationProgressSink. Non-delete arguments are opaque and never dereferenced.
    [ComVisible(true),Guid("04B0F1A7-9490-44BC-96E1-4296A31252E2"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IRecycleProgressSink {
        [PreserveSig]int StartOperations();
        [PreserveSig]int FinishOperations(int result);
        [PreserveSig]int PreRenameItem(uint flags,IntPtr item,IntPtr name);
        [PreserveSig]int PostRenameItem(uint flags,IntPtr item,IntPtr name,int result,IntPtr created);
        [PreserveSig]int PreMoveItem(uint flags,IntPtr item,IntPtr folder,IntPtr name);
        [PreserveSig]int PostMoveItem(uint flags,IntPtr item,IntPtr folder,IntPtr name,int result,IntPtr created);
        [PreserveSig]int PreCopyItem(uint flags,IntPtr item,IntPtr folder,IntPtr name);
        [PreserveSig]int PostCopyItem(uint flags,IntPtr item,IntPtr folder,IntPtr name,int result,IntPtr created);
        [PreserveSig]int PreDeleteItem(uint flags,[MarshalAs(UnmanagedType.Interface)]IRecycleShellItem item);
        [PreserveSig]int PostDeleteItem(uint flags,[MarshalAs(UnmanagedType.Interface)]IRecycleShellItem item,int result,IntPtr created);
        [PreserveSig]int PreNewItem(uint flags,IntPtr folder,IntPtr name);
        [PreserveSig]int PostNewItem(uint flags,IntPtr folder,IntPtr name,IntPtr template,uint attr,int result,IntPtr created);
        [PreserveSig]int UpdateProgress(uint total,uint current);
        [PreserveSig]int ResetTimer();
        [PreserveSig]int PauseTimer();
        [PreserveSig]int ResumeTimer();
    }

    [ComVisible(true),ClassInterface(ClassInterfaceType.None)]
    public sealed class RecycleGuard : IRecycleProgressSink {
        const uint TSF_DELETE_RECYCLE_IF_POSSIBLE=0x80, SIGDN_FILESYSPATH=0x80058000;
        const int E_ABORT=unchecked((int)0x80004004);
        readonly Entry target;
        readonly SafeFileHandle handle;
        int pre,post;
        bool verified,received;
        internal string Error {get;private set;}
        internal bool Confirmed => Error==null&&verified&&received&&pre==1&&post==1;
        internal RecycleGuard(Entry target,SafeFileHandle handle){this.target=target;this.handle=handle;}
        internal bool Matches(IRecycleShellItem item) {
            return item!=null&&item.GetDisplayName(SIGDN_FILESYSPATH,out string path)==0&&
                string.Equals(path,target.FullName,StringComparison.Ordinal);
        }
        int Deny(string reason=null) {
            if(Error==null)Error=reason??L.T("检测到非预期操作，已阻止。","An unexpected operation was blocked.");
            return E_ABORT;
        }
        public int PreDeleteItem(uint flags,IRecycleShellItem item) {
            try {
                if(Error!=null||Interlocked.Increment(ref pre)!=1||post!=0)return Deny();
                if((flags&TSF_DELETE_RECYCLE_IF_POSSIBLE)==0)
                    return Deny(L.T("系统无法使用回收站，已阻止永久删除。","The Recycle Bin is unavailable. Permanent deletion was blocked."));
                if(!Matches(item))return Deny(L.T("文件路径不匹配，已中止。","File path mismatch. Operation stopped."));
                using(var current=Protection.CheckedRead(target)) {
                    if(!Native.Same(Native.PhysicalPath(handle),target.FullName)||Native.Stamp(handle)!=target.Identity)
                        return Deny(L.T("文件标识已变化，请重新扫描。","File identity changed. Scan again."));
                }
                verified=true;
                return 0;
            }catch(Exception ex){return Deny(L.T("回收前核验失败。","Pre-recycle verification failed.")+" "+ex.Message);}
        }
        public int PostDeleteItem(uint flags,IRecycleShellItem item,int result,IntPtr created) {
            if(Error!=null||!verified||Interlocked.Increment(ref post)!=1)return Deny();
            // The Shell documents a null newly-created item for a non-recycled deletion.
            // A successful recycle of a file can report COPYENGINE_S_DONT_PROCESS_CHILDREN.
            // The non-null destination is required even when the HRESULT is successful.
            if(result<0||created==IntPtr.Zero)
                return Deny(L.T("Windows 未返回有效的回收站项，请检查原位置和回收站。","No confirmed Recycle Bin item was returned. Check both locations.")+
                    " (0x"+result.ToString("X8")+")");
            received=true;
            return 0;
        }
        public int StartOperations()=>0;
        public int FinishOperations(int result)=>result>=0 ? 0 : Deny(L.T("系统未完成回收操作。","Windows did not complete recycling.")+" (0x"+result.ToString("X8")+")");
        public int UpdateProgress(uint total,uint current)=>0;
        public int ResetTimer()=>0;
        public int PauseTimer()=>0;
        public int ResumeTimer()=>0;
        public int PreRenameItem(uint flags,IntPtr item,IntPtr name)=>Deny();
        public int PostRenameItem(uint flags,IntPtr item,IntPtr name,int result,IntPtr created)=>Deny();
        public int PreMoveItem(uint flags,IntPtr item,IntPtr folder,IntPtr name)=>Deny();
        public int PostMoveItem(uint flags,IntPtr item,IntPtr folder,IntPtr name,int result,IntPtr created)=>Deny();
        public int PreCopyItem(uint flags,IntPtr item,IntPtr folder,IntPtr name)=>Deny();
        public int PostCopyItem(uint flags,IntPtr item,IntPtr folder,IntPtr name,int result,IntPtr created)=>Deny();
        public int PreNewItem(uint flags,IntPtr folder,IntPtr name)=>Deny();
        public int PostNewItem(uint flags,IntPtr folder,IntPtr name,IntPtr template,uint attr,int result,IntPtr created)=>Deny();
    }
}
