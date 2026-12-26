// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.IO;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Threading.Tasks;

namespace FileTidy {
    internal sealed partial class Dashboard {
        internal Brief CurrentBrief;
        internal Action<ProcessStartInfo> Launch=info=>{Process.Start(info);};
        internal Task PreviewWork=Task.CompletedTask;

        void WireDetails() {
            Table.AddHandler(Button.ClickEvent,new RoutedEventHandler((o,e)=>{
                var button=e.OriginalSource as Button;
                if(button==null||!(button.DataContext is Entry row)||busy)return;
                if((string)button.Tag=="FileSummary") {e.Handled=true;RequestBrief(row);}
                if((string)button.Tag=="OpenOriginal") {
                    e.Handled=true;OpenRow(row);
                }
            }));
            Btn("CloseBrief").Click+=(s,e)=>HideBrief();
            Btn("LocateKeeper").Click+=(s,e)=>{
                if(CurrentBrief!=null&&CurrentBrief.Extra&&CurrentBrief.Reference!=null)Locate(CurrentBrief.Reference);
            };
            Btn("LocateBrief").Click+=(s,e)=>{if(CurrentBrief!=null)Locate(CurrentBrief.File);};
            Btn("OpenBrief").Click+=(s,e)=>{if(CurrentBrief!=null)OpenOriginal(CurrentBrief.File);};
            Table.SizeChanged+=(s,e)=>ResizeColumns();
            El<Grid>("Browse").SizeChanged+=(s,e)=>ResizePanes();
        }
        void Locate(Entry row) {
            try {
                using(var locked=Protection.CheckedRead(row)) Reveal(row.FullName);
            } catch(Exception ex) {Dialog(L.T("文件位置无法核验","Unable to verify the file location"),ex.Message);}
        }
        internal void OpenOriginal(Entry row) {
            try {
                if(row.IsProgram||!Rules.CanLaunch(row.Name))throw new IOException(L.T("出于安全考虑，此文件只支持查看属性或打开所在目录。","For safety, you can only view properties or show this file in its folder."));
                using(var held=Protection.CheckedRead(row)) {
                    var info=new ProcessStartInfo {FileName=row.FullName,UseShellExecute=true,Verb="open",
                        WorkingDirectory=Environment.SystemDirectory,ErrorDialog=false};
                    if(row.Ext=="C"||row.Ext=="MD"||row.Ext=="TXT") {
                        info.FileName=Path.Combine(Environment.SystemDirectory,"notepad.exe");
                        info.Arguments="\""+row.FullName+"\"";info.UseShellExecute=false;info.Verb="";
                    }
                    Launch(info);
                }
            }catch(Exception ex) {
                Dialog(L.T("无法打开原文件","Unable to open the file"),ex.Message+L.T("\n\n文件变动后请重新扫描。如果缺少关联应用，可在资源管理器中选择打开方式。","\n\nIf the file changed, scan again. If no app is associated with it, choose Open with in File Explorer."));
            }
        }
        internal async Task Describe(Entry row) {
            if(busy)return;
            SetBusy(L.T("正在本机读取内容并核对副本…","Reading the file and checking for duplicates locally…"));
            try{
                var items=new List<Entry>(Scan.Rows);
                var result=await Task.Run(()=>Summary.Build(row,items));
                SetBusy(null);PresentBrief(result);
            }catch(Exception ex) {
                SetBusy(null);Dialog(L.T("暂时无法查看简介","Preview unavailable"),ex.GetBaseException().Message+L.T("\n\n请确认文件仍在原处，重新扫描后再试。","\n\nVerify that the file is still in its original location, then scan again."));
            }
        }
        internal void PresentBrief(Brief result) {
            CurrentBrief=result;
            var file=result.File;
            ExplicitFocus=file;
            Table.SelectedItem=file;
            El<Image>("BriefIcon").Source=NativeIcons.FileType(Path.GetExtension(file.Name),true);
            Text("BriefFilename").Text=file.Name;Text("BriefFilename").ToolTip=file.Name;
            Text("BriefMeta").Text=file.Ext+"    "+file.SizeText+"    "+file.DateText;
            Text("BriefPath").Text=file.FullName;Text("BriefPath").ToolTip=file.FullName;
            Text("Verdict").Text=result.Verdict;
            Text("Reason").Text=result.Reason;
            Text("Keeper").Text=result.Keeper;
            Show("Keeper",!string.IsNullOrWhiteSpace(result.Keeper));
            Show("LocateKeeper",result.Extra&&result.Reference!=null);
            var caution=result.Extra||result.Restricted;
            Text("VerdictIcon").Text=caution?"\uE7BA":"\uE946";
            Text("VerdictIcon").Foreground=Brush(caution?"#925800":"#0067C0");
            Text("Overview").Text=result.Overview;
            Text("ExcerptLabel").Text=result.ExcerptLabel;
            Text("Excerpt").Text=result.Excerpt;
            Show("ExcerptPanel",!string.IsNullOrWhiteSpace(result.Excerpt));
            Show("ImagePanel",result.Preview!=null);
            El<Image>("Thumbnail").Source=result.Preview;

            Show("OpenBrief",Rules.CanLaunch(file.Name)&&!file.IsProgram);
            Show("BriefCurtain",true);
            ResizePanes();Fade("BriefCurtain");
            El<ScrollViewer>("BriefScroll").ScrollToHome();
            if(!Table.IsKeyboardFocusWithin)Btn("CloseBrief").Focus();
        }
        internal void HideBrief() {
            CurrentBrief=null;
            Show("BriefCurtain",false);
            El<Grid>("Screen").IsEnabled=!busy;
            ResizePanes();El<Image>("BriefIcon").Source=null;
            El<Image>("Thumbnail").Source=null;
            foreach(string id in new[]{"BriefFilename","BriefMeta","BriefPath","Verdict","Reason","Keeper","Overview","ExcerptLabel","Excerpt"})Text(id).Text="";
            Text("BriefFilename").ToolTip=null;Text("BriefPath").ToolTip=null;
        }
    }
}
