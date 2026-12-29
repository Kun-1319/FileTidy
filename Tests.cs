// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace FileTidy {
    internal static partial class Tests {
        static void Snapshot(Dashboard dash, string image, int w=1160,int h=740) {
            Snapshot(dash.Win,image,w,h);
        }
        static void Snapshot(Window window, string image, int w,int h) {
            var g=(Grid)window.Content;
            if(g.Background==null)g.Background=window.Background;
            g.Measure(new Size(w,h));g.Arrange(new Rect(0,0,w,h));g.UpdateLayout();
            Dispatcher.CurrentDispatcher.Invoke(DispatcherPriority.ApplicationIdle,new Action(()=>{}));
            g.Measure(new Size(w,h));g.Arrange(new Rect(0,0,w,h));g.UpdateLayout();
            var rtb=new RenderTargetBitmap(w,h,96,96,PixelFormats.Pbgra32);
            rtb.Render(g);
            var encoder=new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(rtb));
            using(var stream=File.Create(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,@".artifacts\checks",image+".png")))encoder.Save(stream);
        }
        static void Render() {
            var zh=new Preferences{Language="zh",Theme="light"};
            L.En=false;
            var app=new Application();
            Directory.CreateDirectory(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,@".artifacts\checks"));
            var sources=new List<Source>{new Source("下载",@"X:\Demo\Downloads"),new Source("系统截图",@"X:\Demo\Pictures\Screenshots",true),new Source("桌面",@"X:\Demo\Desktop"),new Source("联想截图",@"X:\Demo\Pictures\Captures",true)};
            foreach(var s in sources)s.Root=s.Path;
            var inv=new Inventory(sources);
            inv.Compared=true;
            var demo=new[]{"期末复习资料.zip","屏幕截图 2026-12-03 183425.png","高等数学 · 期末练习.pdf","课程笔记.docx","英语阅读练习.pdf","编程工具安装包.exe","学习资料备份.7z","Windows 快捷键.pdf","IMG_0005.jpg","C语言基础练习.doc","笔记备份.zip","信息安全导论.pdf","英语阅读练习 (1).pdf","电子书.epub","常用软件安装包.exe","实验报告.doc","学习资料备份 (2).7z","高数练习.docx"};
            long[] kb={352000,568,1755,221,510,170000,168000,868,530,426,98000,56,510,780,42858,6498,168000,2899};
            for(int i=0;i<demo.Length;i++) {
                var s=sources[i==1?1:i%5==0?2:0];
                var row=new Entry {Origin=s,Name=demo[i],FullName=Path.Combine(s.Root,demo[i]),Bytes=kb[i]*1024,Modified=new DateTime(2026,12,26,17,28,0).AddDays(-i*i).AddMinutes(-((i*131)%570)),
                 Group=i==4||i==12?2:i==6||i==16?1:0};
                row.Category=Rules.Classify(row);
                row.Target=Path.Combine(row.Folder,row.Name);
                inv.Rows.Add(row);
            }
            var ui=new Dashboard(new Journals(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,@".artifacts\checks","emptylog")),zh);
            ui.Load(inv);
            Snapshot(ui,"home",1216,752);
            inv.Rows[5].Selected=true;inv.Rows[14].Selected=true;
            ui.ConfirmRecycle();
            Snapshot(ui,"delete",1216,752);
            ui.CloseDialog(false);ui.Select(false);
            var help=ui.El<Button>("Help");
            help.RaiseEvent(new RoutedEventArgs(Button.ClickEvent,help));
            ui.CloseDialog(true);
            Assert(ui.El<TextBlock>("DialogText").Text.Contains("GNU GENERAL PUBLIC LICENSE"),"full license bundled in application");
            ui.CloseDialog(false);
            Assert(ui.Table.Columns.Count==6&&ui.Table.SelectedIndex==0&&!ui.Visible.Any(x=>x.Selected),"focused row is separate from bulk selection");
            var demoBrief=new Brief{File=inv.Rows[16],Verdict="可考虑删除这一份副本",Extra=true,Reference=inv.Rows[6],
                Keeper="建议保留  ·  "+inv.Rows[6].FullName,
                Reason="已逐字节核对，共 2 份内容相同。请确认保留项能打开、此处无需备份，且没有项目引用当前路径。",
                Overview="7Z 压缩包，共 12 个文件。主要有 PDF 6 个、DOCX 4 个、XLSX 2 个。",
                ExcerptLabel="压缩包目录 · 仅读取名称",Excerpt="课程讲义/第一章.pdf\n课程讲义/第二章.pdf\n练习题/第 1 节.docx\n课程安排.xlsx\n… 仅显示部分条目"};
            ui.GoTo(1).GetAwaiter().GetResult();ui.PresentBrief(demoBrief);
            Snapshot(ui,"inspection",1216,752);
            Assert(ui.Table.SelectedItem==inv.Rows[16]&&ui.CurrentBrief.File==ui.Table.SelectedItem&&ui.El<Grid>("Screen").IsEnabled,"docked panel leaves list accessible");
            ui.HideBrief();ui.GoTo(0).GetAwaiter().GetResult();
            var categories=ui.El<StackPanel>("Categories");
            ((RadioButton)categories.Children[1]).IsChecked=true;
            Assert(ui.Visible.Count>0&&ui.Visible.All(x=>x.Category==ui.Visible[0].Category),"left-side category filters the file list");
            ((RadioButton)categories.Children[0]).IsChecked=true;
            Assert(ui.Visible.Count==inv.Rows.Count,"clear category filter");
            var places=ui.El<StackPanel>("Places");
            ((RadioButton)places.Children[2]).IsChecked=true;
            Assert(ui.Visible.Count==1&&ui.Visible.Single().Origin==sources[1],"source selector uses chosen folder");
            ((RadioButton)places.Children[0]).IsChecked=true;
            Assert(ui.Visible.Count==inv.Rows.Count,"return to all sources");
            var header=(Grid)ui.Table.Columns[4].Header;
            var sizeHeader=header.Children.OfType<Button>().First();
            sizeHeader.RaiseEvent(new RoutedEventArgs(Button.ClickEvent,sizeHeader));
            Assert(ui.Visible[0].Bytes==inv.Rows.Max(x=>x.Bytes),"sort header descending");
            sizeHeader.RaiseEvent(new RoutedEventArgs(Button.ClickEvent,sizeHeader));
            Assert(ui.Visible[0].Bytes==inv.Rows.Min(x=>x.Bytes),"sort header ascending");
            ui.GoTo(0).GetAwaiter().GetResult();
            ui.Visible[0].Selected=true;
            ui.Visible[1].Selected=true;
            Snapshot(ui,"compact",952,586);
            Assert(ui.All.IsChecked==null&&ui.El<Button>("Go").IsEnabled,"selection updates footer and tri-state");
            ui.ConfirmMove();
            Assert(ui.El<Border>("Curtain").Visibility==Visibility.Visible,"confirmation before any changes");
            Snapshot(ui,"confirm",952,586);
            ui.CloseDialog(false);
            ui.El<TextBox>("Search").Text=".zip";
            Assert(ui.Visible.Count==2&&!inv.Rows.Any(e=>e.Selected),"search clears invisible selections");
            ui.Select(true);ui.Reassign(Rules.MathStudy);
            Assert(ui.Visible.All(x=>x.Category==Rules.MathStudy&&x.Target.Contains("高等数学")),"manual choice refreshes destinations");
            ui.GoTo(1).GetAwaiter().GetResult();
            Assert(ui.Visible.Count==4&&ui.Visible[0].Group==ui.Visible[1].Group,"show grouped duplicates");
            Snapshot(ui,"dupes");
            ui.GoTo(2).GetAwaiter().GetResult();
            Assert(ui.Visible.All(x=>x.IsLarge)&&ui.Visible.Count==4,"large-file filter");
            ui.GoTo(3).GetAwaiter().GetResult();
            Assert(ui.Visible.All(x=>x.IsOld),"old file filter");
            ui.GoTo(4).GetAwaiter().GetResult();
            Snapshot(ui,"history");
            Assert(!ui.El<Button>("Undo").IsEnabled,"nothing to undo disabled");
            string sandbox=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,@".artifacts\checks",Guid.NewGuid().ToString("N"));
            string folder=Path.Combine(sandbox,"source");
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder,"练习.pdf"),"demo");
            var data=Inventory.Read(new List<Source>{new Source("样例",folder)});
            var shelf=new Journals(Path.Combine(sandbox,"records"));
            var batch=new Mover(shelf,data.Sources).Apply(data.Rows);
            var history=new Dashboard(shelf,zh);history.Load(data);history.GoTo(4).GetAwaiter().GetResult();
            Snapshot(history,"record");
            Assert(history.El<Button>("Undo").IsEnabled&&history.El<DataGrid>("Log").Items.Count==1,"persisted batch visible in UI");
            history.ConfirmUndo();
            Assert(history.El<Border>("Curtain").Visibility==Visibility.Visible,"confirmation before undo");
            history.CloseDialog(false);
            Assert(File.Exists(batch.Items[0].Final),"cancel undo leaves file unchanged");
        }
        static void Assert(bool value,string label) {
            if(!value) throw new InvalidOperationException(label);
            Console.WriteLine("PASS   "+label);
        }
        static void Smoke() {
            foreach(var example in new[]{"2025-12-03","2025年12月3日","20251203","20251203221254","2025_12_31","2025.12.8","2025-10-19","2025-11-28","2025-1-31","2025-02-29"}) {
                var shot=new Entry{Name="截图 "+example+".png",Origin=new Source("系统截图","",true),Modified=new DateTime(2025,6,25)};
                Rules.Classify(shot);
                string expected=example=="2025-02-29"?"2025-06":example=="2025-1-31"?"2025-01":example.StartsWith("2025-10")?"2025-10":example.StartsWith("2025-11")?"2025-11":"2025-12";
                Assert(shot.Month==expected,"parse date "+example+" -> "+expected);
            }
            var root=Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,".artifacts","checks",Guid.NewGuid().ToString("N")));
            string src=Path.Combine(root,"测试资料");
            string log=Path.Combine(root,"测试日志");
            Directory.CreateDirectory(src);
            string[] files={"Screenshot 2026-09-03 162025.png","屏幕截图 20261128 141201.png","课件.pdf","高数作业.docx","C语言_数组.pptx","test.c","CTF 笔记.md","英语四级.zip","课件副本.pdf","不重复.pdf","工具.exe","保护.lnk","临时.crdownload","缓存.swp","incomplete.zip","incomplete.zip.aria2","~$untouched.docx","脚本.bat","无扩展","桌面.url"};
            for(int i=0;i<files.Length;i++)File.WriteAllText(Path.Combine(src,files[i]),"content "+(i==8?2:i));
            Directory.CreateDirectory(Path.Combine(src,"已整理","文档"));
            string originalTarget=Path.Combine(src,"已整理","文档","课件.pdf");
            File.WriteAllText(originalTarget,"existing file");
            var sources=new List<Source>{new Source("来源",src)};
            var scan=Inventory.Read(sources);
            Func<int,Entry> row=i=>scan.Rows.Single(x=>x.Name==files[i]);
            Assert(scan.Rows.Count==11&&sources[0].Failed==0,"skip incomplete files, scripts, shortcuts and subdirectories");
            Assert(row(0).Month=="2026-09"&&row(1).Month=="2026-11"&&row(0).Category==Rules.Shot,"screenshot dates from names");
            Assert(row(2).Target.EndsWith("课件 (2).pdf"),"pre-existing name suffix");
            Assert(row(3).Category==Rules.MathStudy && row(4).Category==Rules.CStudy && row(5).Category==Rules.CStudy && row(6).Category==Rules.Sec&&row(7).Category==Rules.English,"subject classification");
            scan.Compare();
            Assert(scan.Rows.Count(x=>x.Group!=0)==2&&row(2).Group==row(8).Group&&row(9).Group==0,"same size, different content excluded");
            Assert(!Directory.Exists(log)&&File.ReadAllText(originalTarget)=="existing file","preview and comparison are read-only");
            var blockedLog=Path.Combine(root,"blocked");
            File.WriteAllText(blockedLog,"test");
            bool failed=false;
            try {new Mover(new Journals(blockedLog),sources).Apply(new List<Entry>{row(2)});}
            catch(IOException) {failed=true;}
            Assert(failed&&File.Exists(row(2).FullName)&&!File.Exists(row(2).Target),"no move when record cannot be saved");
            var shelf=new Journals(log);
            var mover=new Mover(shelf,sources);
            var first=mover.Apply(new List<Entry>{row(0),row(2),row(3)});
            foreach(var o in first.Items)if(o.Error!=null) Console.WriteLine(o.Error);
            Assert(first.Items.All(o=>o.State=="done"&&File.Exists(o.Final)&&!File.Exists(o.Original)),"move in several categories");
            Assert(File.ReadAllText(originalTarget)=="existing file","existing file not overwritten");
            var loaded=shelf.Load().Single();
            File.WriteAllText(row(2).FullName,"replacement");
            mover.Undo(loaded);
            Assert(loaded.Items.Count(o=>o.CanUndo)==1&&File.ReadAllText(row(2).FullName)=="replacement"&&File.Exists(row(2).Target),"undo blocked on name conflict");
            File.Move(row(2).FullName,Path.Combine(root,"replacement.pdf"));
            mover.Undo(loaded);
            Assert(loaded.Items.All(o=>o.State=="back"&&File.Exists(o.Original)),"persisted undo and retry");
            File.AppendAllText(row(4).FullName,"changed");
            File.WriteAllText(row(9).Target,"late collision");
            File.Move(row(10).FullName,Path.Combine(root,"external.exe"));
            var blocked=mover.Apply(new List<Entry>{row(4),row(9),row(10)});
            Assert(blocked.Items.All(o=>o.State=="failed")&&File.ReadAllText(row(9).Target)=="late collision","changed, conflicting and missing files skipped");
            var locked=new FileStream(row(7).FullName,FileMode.Open,FileAccess.Read,FileShare.None);
            using(locked) Assert(mover.Apply(new List<Entry>{row(7)}).Items[0].State=="failed","locked files preserved");
            row(6).Target=Path.Combine(root,"escaped.md");
            Assert(mover.Apply(new List<Entry>{row(6)}).Items[0].State=="failed"&&!File.Exists(row(6).Target),"deny out-of-root target");
            var edited=mover.Apply(new List<Entry>{row(5)});
            File.AppendAllText(row(5).Target,"edited after moving");
            mover.Undo(edited);
            Assert(edited.Items[0].CanUndo&&File.Exists(row(5).Target),"post-move edits prevent automatic undo");
            var moved=mover.Apply(new List<Entry>{row(8)});
            moved.Items[0].State="pending";shelf.Save(moved);
            var recovered=shelf.Load().Single(x=>x.Id==moved.Id);
            mover.Undo(recovered);
            Assert(!recovered.Items[0].CanUndo&&File.Exists(row(8).FullName),"interrupted journal recovery");
        }
        [STAThread]
        public static int Main(string[] args) {
            Console.OutputEncoding=new UTF8Encoding(false);
            try {
                if (args.Length==1&&args[0]=="audit") {
                    var data=Inventory.Read(Source.DefaultLocations());
                    Console.WriteLine("Only aggregate results. No files are moved.");
                    foreach(var s in data.Sources) {
                        var part=data.Rows.Where(x=>x.Origin==s).ToList();
                        Console.WriteLine($"{s.Label} n={part.Count} {Rules.Size(part.Sum(x=>x.Bytes))} ignored={s.Ignored} shortcuts={s.Shortcuts} failed={s.Failed} available={s.Problem==null}");
                        foreach(var c in part.GroupBy(x=>x.Category.Title))
                            Console.WriteLine($"  {c.Key} = {c.Count()} {Rules.Size(c.Sum(x=>x.Bytes))}");
                    }
                    foreach(var g in data.Rows.Where(x=>x.Category==Rules.Shot).GroupBy(x=>x.Month))
                        Console.WriteLine($"{g.Key}: {g.Count()}");
                    Console.WriteLine($"n={data.Rows.Count} bytes={data.Rows.Sum(x=>x.Bytes)} big={data.Rows.Count(x=>x.IsLarge)} old={data.Rows.Count(x=>x.IsOld)}");
                    data.Compare();
                    var dup=data.Rows.Where(x=>x.Group>0).GroupBy(x=>x.Group).ToList();
                    Console.WriteLine($"same-content groups={dup.Count} files={dup.Sum(x=>x.Count())} extra copies={Rules.Size(dup.Sum(g=>g.First().Bytes*(g.Count()-1L)))} failures={data.CompareErrors}");
                    return 0;
                }
                if(args.Length==1&&args[0]=="smoke")Smoke();
                if(args.Length==1&&args[0]=="render")Render();
                if(args.Length==1&&args[0]=="brief")BriefTests();
                if(args.Length==1&&args[0]=="features")Features();
                if(args.Length==1&&args[0]=="recycle")RecycleChecks();
                if(args.Length==1&&args[0]=="glass")LiquidChecks();
                return 0;
            } catch(Exception e) {Console.WriteLine(e.ToString());return 1;}
        }
    }
}
