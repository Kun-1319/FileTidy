// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace FileTidy {
    internal sealed class RecycleReport {
        internal int Sent;
        internal readonly List<string> Failures=new List<string>();
    }

    internal static class Recycling {
        internal static Source Copy(Source src) {
            return new Source(src.Label,src.Path,src.Shots){Key=src.Key,Custom=src.Custom,Root=src.Root,Problem=src.Problem};
        }
        internal static Entry Snapshot(Entry file) {
            return new Entry{Origin=Copy(file.Origin),Name=file.Name,FullName=file.FullName,
                Bytes=file.Bytes,Identity=file.Identity,Modified=file.Modified};
        }
        static void Check(Entry row,List<Source> sources) {
            var src=row.Origin;
            if(src.Problem!=null||string.IsNullOrWhiteSpace(src.Root)||string.IsNullOrEmpty(row.Identity)||
               !sources.Any(s=>s.Problem==null&&s.Custom==src.Custom&&Native.Same(s.Root,src.Root)&&Native.Same(s.Path,src.Path))||
               (src.Custom&&!Native.Same(FolderPolicy.Resolve(src.Path),src.Root))||
               Native.Same(Assembly.GetExecutingAssembly().Location,row.FullName))
                throw new IOException(L.T("文件不在有效的扫描目录中。","File is outside the current scan."));
            // Release the read-only validation handle before the shell attempts a move.
            using(var stream=Protection.CheckedRead(row)) {}
        }
        // Retain item-level results. A shell failure must never trigger a different deletion strategy.
        internal static Task<RecycleReport> Run(List<Entry> files,List<Source> sources,Action<Entry> send) {
            var ready=new TaskCompletionSource<RecycleReport>(TaskCreationOptions.RunContinuationsAsynchronously);
            var worker=new Thread(()=>{
                try {
                    var report=new RecycleReport();
                    var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    foreach(var file in files) {
                        try {
                            if(!seen.Add(file.FullName))throw new IOException(L.T("重复的路径。","Repeated path."));
                            Check(file,sources);send(file);report.Sent++;
                        } catch(Exception ex) {
                            report.Failures.Add(file.FullName+"\n"+ex.Message);
                        }
                    }
                    ready.SetResult(report);
                }catch(Exception ex){ready.SetException(ex);}
            }) {IsBackground=true,Name="FileTidy Recycle Bin"};
            worker.SetApartmentState(ApartmentState.STA);
            worker.Start();
            return ready.Task;
        }
    }

    internal sealed partial class Dashboard {
        Entry focus;
        internal Entry ExplicitFocus {
            get=>focus;
            set { if(value==focus)return;if(focus!=null)focus.Marked=false;focus=value;if(value!=null)value.Marked=true; }
        }
        internal Action<Entry> SendToRecycle=RecycleBin.Send;
        internal Task RecycleWork=Task.CompletedTask;

        void WireRecycle() {
            Btn("DeleteFiles").Click+=(s,e)=>ConfirmRecycle();
            Table.PreviewKeyDown+=(s,e)=>{
                if(e.Key!=Key.Delete||Keyboard.Modifiers!=ModifierKeys.None||busy||Page==4)return;
                if(El<Border>("Curtain").Visibility==Visibility.Visible)return;
                e.Handled=true;ConfirmRecycle();
            };
        }
        void ResetRecycleDialog() {
            Show("RecycleSymbol",false);Show("RecyclePreview",false);
            El<ItemsControl>("RecycleList").ItemsSource=null;
            Text("RecycleNotice").Text="";
            Btn("ConfirmDialog").Style=(Style)Win.Resources["primary"];
        }
        internal void ConfirmRecycle(Entry only=null) {
            if(busy||Scan==null||Page==4||El<Border>("Curtain").Visibility==Visibility.Visible)return;
            var selection=Visible.Where(x=>only!=null?x==only:x.Selected).ToList();
            // The programmatic first-row focus after a scan is not a deletion request.
            if(only==null&&selection.Count==0&&ExplicitFocus!=null&&FocusedRow==ExplicitFocus&&Visible.Contains(ExplicitFocus))
                selection.Add(ExplicitFocus);
            if(selection.Count==0) {
                Dialog(L.T("选择要删除的文件","Select files to delete"),L.T("请单击一行文件，或勾选多个文件，再点击「删除文件」。","Click a file or check multiple files, then choose Delete files."));
                return;
            }
            var scanned=new HashSet<Entry>(Scan.Rows);
            if(selection.Any(x=>!scanned.Contains(x)||!Scan.Sources.Contains(x.Origin)))return;
            var files=selection.Select(Recycling.Snapshot).ToList();
            var roots=Scan.Sources.Select(Recycling.Copy).ToList();
            int n=files.Count;
            string size=Rules.Size(files.Sum(x=>x.Bytes));
            string title=L.T("将 "+n+" 个文件移入回收站？","Move "+FileCount(n)+" to the Recycle Bin?");
            string body=L.T("请核对以下文件和原路径，共 "+size+"。","Review the files and full paths below. Total size "+size+".");
            string foot=L.T("需要恢复时，请在 Windows 回收站中选择「还原」。无法核验的文件会跳过。","Use Restore in the Windows Recycle Bin to recover files. Unverified files are skipped.");
            if(files.Any(x=>x.IsProgram))
                body+=L.T("\n这只会移除所选安装包或程序文件，不会卸载已安装的应用。","\nRemoving an installer or program file does not uninstall an application.");
            var groups=Scan.Rows.Where(x=>x.Group!=0).GroupBy(x=>x.Group).ToDictionary(g=>g.Key,g=>g.Count());
            if(selection.Where(x=>x.Group!=0).GroupBy(x=>x.Group).Any(g=>g.Count()==groups[g.Key]))
                body+=L.T("\n注意，所选文件包含某组的全部已知副本。","\nYour selection includes every known copy in a duplicate group.");
            Dialog(title,body,L.T("移入回收站","Move to Recycle Bin"),()=>{RecycleWork=RunRecycle(files,roots);});
            Show("RecycleSymbol",true);Show("RecyclePreview",true);
            Text("RecycleNotice").Text=foot;
            El<ItemsControl>("RecycleList").ItemsSource=files;
            Btn("ConfirmDialog").Style=(Style)Win.Resources["confirmRecycle"];
            Btn("CancelDialog").Focus();
        }
        async Task RunRecycle(List<Entry> files,List<Source> roots) {
            if(CurrentBrief!=null)HideBrief();
            SetBusy(L.T("正在核验文件并移入回收站…","Verifying files and moving them to the Recycle Bin…"));
            RecycleReport report=null;
            try {
                report=await Recycling.Run(files,roots,SendToRecycle);
                string search=El<TextBox>("Search").Text;
                var kind=filter;int order=Order;
                bool duplicates=Page==1;
                var fresh=await Task.Run(()=>{
                    var data=Inventory.Read(roots,Book);
                    if(duplicates)data.Compare();return data;
                });
                Load(fresh);
                filling=true;filter=kind;Order=order;El<TextBox>("Search").Text=search;filling=false;
                RenderList();
                SetBusy(null);
                int n=report.Sent;
                string body=L.T("已移入 Windows 回收站 "+n+" 个文件。","Moved "+FileCount(n)+" to the Windows Recycle Bin.");
                if(n>0)body+=L.T("需要恢复时，请在回收站中选择「还原」。"," To recover a file, choose Restore in the Recycle Bin.");
                if(report.Failures.Count>0)
                    body+=L.T("\n\n以下文件未确认回收，请核对原位置和回收站。\n\n","\n\nUnconfirmed items. Check the original paths and the Recycle Bin.\n\n")+string.Join("\n\n",report.Failures);
                Dialog(report.Failures.Count==0?L.T("已移入回收站","Moved to Recycle Bin"):L.T("回收结果","Recycle results"),body);
            } catch(Exception ex) {
                filling=false;SetBusy(null);
                Dialog(L.T("请核对回收结果","Check recycling results"),
                    (report==null?"":L.T("已确认移入回收站 "+report.Sent+" 个文件。\n","Confirmed "+FileCount(report.Sent)+" recycled.\n"))+
                    ex.Message+L.T("\n请重新扫描，并检查原目录和 Windows 回收站。","\nScan again and check the original folders and the Windows Recycle Bin."));
            }
        }
    }
}
