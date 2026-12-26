// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.IO;
using System.Linq;
using System.IO.Compression;
using System.Collections.Generic;
using System.Text;
using System.Windows;
using System.Windows.Media;
using System.Windows.Controls;
using System.Windows.Threading;
using System.Threading.Tasks;

namespace FileTidy {
    internal static partial class Tests {
        static void AddZip(string path,params string[] pieces) {
            using(var f=File.Create(path))using(var z=new ZipArchive(f,ZipArchiveMode.Create,false,Encoding.UTF8)) {
                for(int i=0;i<pieces.Length;i+=2)
                    using(var w=new StreamWriter(z.CreateEntry(pieces[i]).Open(),Encoding.UTF8))w.Write(pieces[i+1]);
            }
        }
        static void SamplePdf(string path) {
            string text="BT /F1 22 Tf 36 330 Td (Study notes) Tj ET";
            var objects=new[]{"<< /Type /Catalog /Pages 2 0 R >>","<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
                "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 300 410] /Resources << /Font << /F1 4 0 R >> >> /Contents 5 0 R >>",
                "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>","<< /Length "+text.Length+" >>\nstream\n"+text+"\nendstream"};
            var pdf=new StringBuilder("%PDF-1.4\n");var offsets=new List<int>();
            foreach(var obj in objects) {
                offsets.Add(pdf.Length);pdf.Append(offsets.Count+" 0 obj\n"+obj+"\nendobj\n");
            }
            int start=pdf.Length;
            pdf.Append("xref\n0 6\n0000000000 65535 f \n");
            foreach(var x in offsets)pdf.Append(x.ToString("D10")+" 00000 n \n");
            pdf.Append("trailer\n<< /Size 6 /Root 1 0 R >>\nstartxref\n"+start+"\n%%EOF\n");
            File.WriteAllText(path,pdf.ToString(),Encoding.ASCII);
        }
        static IEnumerable<T> FindVisuals<T>(DependencyObject parent) where T:DependencyObject {
            for(int i=0;i<VisualTreeHelper.GetChildrenCount(parent);i++) {
                var child=VisualTreeHelper.GetChild(parent,i);
                if(child is T t)yield return t;
                foreach(var nested in FindVisuals<T>(child))yield return nested;
            }
        }
        static void Wait(Task work) {
            var frame=new DispatcherFrame();
            var dispatcher=Dispatcher.CurrentDispatcher;
            work.ContinueWith(t=>{dispatcher.BeginInvoke(new Action(()=>frame.Continue=false));});
            Dispatcher.PushFrame(frame);
            work.GetAwaiter().GetResult();
        }
        static void BriefTests() {
            var app=new Application();
            System.Threading.SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));
            string sandbox=Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,@".artifacts\checks",Guid.NewGuid().ToString("N")));
            string folder=Path.Combine(sandbox,"下载"); Directory.CreateDirectory(folder);
            Func<string,string> path=n=>Path.Combine(folder,n);
            File.WriteAllText(path("复习.md"),"# 高数复习\n本周先复习函数和极限。",Encoding.UTF8);
            File.Copy(path("复习.md"),path("复习 (1).md"));
            File.WriteAllText(path("练习.txt"),"练习与思考",Encoding.GetEncoding(936));
            File.WriteAllText(path("工具.exe"),"Not executable");
            File.WriteAllText(path("svchost.exe"),"test");
            File.WriteAllText(path("script.js"),"test");
            File.WriteAllText(path("test.dll"),"test");
            File.WriteAllText(path("support.sys"),"test");
            File.WriteAllText(path("other.txt"),"flags");
            File.SetAttributes(path("other.txt"),FileAttributes.System);
            File.WriteAllText(path("readonly.txt"),"user reserved");
            File.SetAttributes(path("readonly.txt"),FileAttributes.ReadOnly);
            File.WriteAllText(path("file.unknown"),"ignored");
            AddZip(path("课程资料.zip"),"笔记/课程介绍.txt","check","01/练习.docx","contents","资料/示例图.png","data","练习/作业.pdf","demo");
            File.Copy(path("课程资料.zip"),path("课程资料 (1).zip"));
            AddZip(path("课程说明.docx"),"word/document.xml","<w:document xmlns:w=\"urn:word\"><w:body><w:p><w:r><w:t>课堂笔记</w:t></w:r></w:p></w:body></w:document>");
            AddZip(path("质量检查.xlsx"),"xl/workbook.xml","<workbook><sheets><sheet name=\"检查清单\" /></sheets></workbook>","xl/sharedStrings.xml","<sst><si><t>项目名称</t></si></sst>");
            AddZip(path("样本.pptx"),"ppt/slides/slide1.xml","<slide><p><t>第一张幻灯片</t></p></slide>");
            SamplePdf(path("资料.pdf"));
            using(var pic=new System.Drawing.Bitmap(900,480))using(var g=System.Drawing.Graphics.FromImage(pic))
            using(var font=new System.Drawing.Font("Microsoft YaHei UI",34)){
                g.Clear(System.Drawing.Color.White);g.DrawString("学习计划  |  Study notes",font,System.Drawing.Brushes.Black,32,68);
                g.DrawString("01    高数练习",font,System.Drawing.Brushes.Black,32,180);
                pic.Save(path("截图 2026-12-25.png"),System.Drawing.Imaging.ImageFormat.Png);
            }
            File.WriteAllText(path("保护检查.txt"),"changed attributes");
            var sources=new List<Source>{new Source("下载",folder)};
            var inventory=Inventory.Read(sources);
            var rows=inventory.Rows;
            Assert(sources[0].Failed==0&&sources[0].ProtectedCount>=5&&!rows.Any(e=>e.Name=="other.txt"||e.Name=="readonly.txt"||e.Name=="svchost.exe"||e.Name=="file.unknown"||e.Name=="script.js"),"OS members, protected attributes and unknown formats excluded");
            Assert(Protection.SystemLocation(Environment.SystemDirectory)&&Protection.SystemLocation(Path.Combine(folder,"Windows","System32"))&&Protection.SystemLocation(@"X:\Demo\WindowsApps\app"),"reject OS roots including relocated folders");
            Func<string,Entry> find=n=>rows.Single(x=>x.Name==n);
            Func<string,Brief> summarize=n=>Task.Run(()=>Summary.Build(find(n),rows)).GetAwaiter().GetResult();
            var md=summarize("复习.md");
            var md2=summarize("复习 (1).md");
            Assert(!md.Extra&&md2.Extra&&md2.Keeper.Contains("复习.md")&&md2.Excerpt.Contains("函数"),"one canonical keep recommendation for same content");
            Assert(summarize("练习.txt").Excerpt.Contains("练习与思考"),"legacy Chinese text");
            var archive=summarize("课程资料 (1).zip");
            Assert(archive.Extra&&archive.Excerpt.Contains("练习.docx")&&!Directory.Exists(path("01")),"ZIP contents and advice without extraction");
            Assert(summarize("课程说明.docx").Excerpt.Contains("课堂笔记"),"DOCX body");
            Assert(summarize("质量检查.xlsx").Excerpt.Contains("项目名称"),"XLSX cells");
            Assert(summarize("样本.pptx").Excerpt.Contains("第一张"),"PPTX slides");
            var exe=summarize("工具.exe");
            Assert(exe.Restricted&&!exe.Extra&&!Rules.CanLaunch("工具.exe"),"program gets properties only");
            var shot=summarize("截图 2026-12-25.png");
            if(shot.Preview==null) {
                using(var f=File.OpenRead(path("截图 2026-12-25.png")))Task.Run(()=>WinPreview.Fill(shot,f,false)).GetAwaiter().GetResult();
            }
            Console.WriteLine("sample OCR: "+shot.Excerpt);
            Assert(shot.Preview!=null&&shot.Preview.IsFrozen,"local image preview");
            var doc=summarize("资料.pdf");
            if(doc.Preview==null) {
                using(var f=File.OpenRead(path("资料.pdf")))Task.Run(()=>WinPreview.Fill(doc,f,true)).GetAwaiter().GetResult();
            }
            Assert(L.En&&doc.Preview!=null&&doc.Overview.Contains("page 1 of 1."),"English PDF cover and page count");
            L.En=false;
            var zhDoc=new Brief{File=doc.File};
            using(var f=File.OpenRead(path("资料.pdf")))Task.Run(()=>WinPreview.Fill(zhDoc,f,true)).GetAwaiter().GetResult();
            Assert(zhDoc.Preview!=null&&zhDoc.Overview.Contains("1 页"),"Chinese PDF cover and page count");
            var ui=new Dashboard(new Journals(Path.Combine(sandbox,"log")),new Preferences{Language="zh",Theme="light"});ui.Load(inventory);
            Snapshot(ui,"actions",1090,690);
            ui.PresentBrief(archive);Snapshot(ui,"summary",1120,720);ui.HideBrief();
            ui.PresentBrief(shot);Snapshot(ui,"picture",952,586);ui.HideBrief();
            ui.PresentBrief(doc);Snapshot(ui,"pdf",1090,700);ui.HideBrief();
            ui.PresentBrief(exe);
            Assert(!ui.El<Button>("OpenBrief").IsVisible&&ui.El<Button>("OpenBrief").Visibility==Visibility.Collapsed,"no launch action for executable");
            ui.HideBrief();
            ui.El<TextBox>("Search").Text="课程说明";
            Snapshot(ui,"one",1090,690);
            var buttons=FindVisuals<Button>(ui.Table).Where(b=>b.DataContext==find("课程说明.docx")).ToArray();
            Action<string> click=tag=>buttons.First(x=>(string)x.Tag==tag).RaiseEvent(new RoutedEventArgs(Button.ClickEvent,buttons.First(x=>(string)x.Tag==tag)));
            int launches=0;
            ui.Launch=psi=>{
                Assert(psi.FileName==path("课程说明.docx")&&psi.UseShellExecute&&psi.Verb=="open","open passes exact original path to handler");launches++;
            };
            click("OpenOriginal");
            Assert(launches==1&&!find("课程说明.docx").Selected,"open does not select or move the file");
            click("FileSummary"); Wait(ui.PreviewWork);
            Assert(ui.CurrentBrief!=null&&ui.CurrentBrief.Excerpt.Contains("课堂笔记"),"row button opens matching content");
            ui.HideBrief();
            var openCommand=ui.El<Button>("OpenSelected");
            openCommand.RaiseEvent(new RoutedEventArgs(Button.ClickEvent,openCommand));
            Assert(launches==2&&!ui.Visible.Any(x=>x.Selected),"permanent toolbar opens focused original without checking");
            var inspectCommand=ui.El<Button>("SummarySelected");
            inspectCommand.RaiseEvent(new RoutedEventArgs(Button.ClickEvent,inspectCommand));
            Wait(ui.PreviewWork);
            Assert(ui.CurrentBrief!=null&&ui.CurrentBrief.Excerpt.Contains("课堂笔记"),"toolbar opens the matching preview panel");ui.HideBrief();
            File.SetAttributes(path("保护检查.txt"),FileAttributes.System);
            ui.OpenOriginal(find("保护检查.txt")); ui.CloseDialog(false);
            ui.OpenOriginal(find("工具.exe"));ui.CloseDialog(false);
            Assert(launches==2,"re-check system flag and block executable launch");
            var batch=new Mover(ui.Shelf,sources).Apply(new List<Entry>{find("保护检查.txt")});
            Assert(batch.Items.Single().State=="failed"&&File.Exists(path("保护检查.txt")),"system flag added after scan blocks organization");
            File.AppendAllText(path("复习.md"),"changed");
            Assert(!summarize("复习 (1).md").Extra,"stale keeper no longer supports removal advice");
            var before=inventory.Rows.Count;
            var revised=Inventory.Read(sources);
            Assert(revised.Rows.Count==before-1&&!revised.Rows.Any(e=>e.Name=="保护检查.txt"),"rescan removes file that became protected");
        }
    }
}
