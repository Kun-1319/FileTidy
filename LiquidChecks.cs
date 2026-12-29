// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Diagnostics;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Controls;
using System.Windows.Threading;

namespace FileTidy {
    internal static partial class Tests {
        static WriteableBitmap ReadNav(Dashboard ui) {
            var canvas=ui.El<Grid>("Screen");var host=ui.El<Grid>("DockHost");
            canvas.UpdateLayout();
            var p=host.TranslatePoint(new Point(),canvas);
            var bounds=new Rect(p.X-34,p.Y-13,656,102);
            var brush=new VisualBrush(canvas){ViewboxUnits=BrushMappingMode.Absolute,Viewbox=bounds,Stretch=Stretch.Fill};
            var v=new DrawingVisual();
            using(var dc=v.RenderOpen())dc.DrawRectangle(brush,null,new Rect(0,0,656,102));
            var r=new RenderTargetBitmap(656,102,96,96,PixelFormats.Pbgra32);r.Render(v);
            return new WriteableBitmap(r);
        }
        static void EnglishGallery(string folder) {
            var sources=new List<Source>{
                new Source("Downloads",@"X:\Demo\Downloads"),
                new Source("Screenshots",@"X:\Demo\Screenshots",true),
                new Source("Desktop",@"X:\Demo\Desktop")
            };
            foreach(var s in sources)s.Root=s.Path;
            var inventory=new Inventory(sources){Compared=true};
            var examples=new[]{"Fall semester.zip","Screenshot 2026-12-03.png","Calculus practice.pdf",
                "Reading list.docx","Lecture archive.7z","Photo editor setup.exe","Campus map.pdf","Notes backup.zip",
                "Study plan.xlsx","Data structures.pdf","Library hours.png","Lecture archive (1).7z",
                "Schedule.docx","Music player setup.exe","Project report.docx","Essay outline.docx"};
            int[] kb={352000,568,1755,221,118530,170000,868,25000,426,9800,410,118530,780,42858,2100,296};
            for(int i=0;i<examples.Length;i++) {
                var source=sources[i==1?1:i%5==0?2:0];
                var name=examples[i];
                var row=new Entry{Origin=source,Name=name,FullName=Path.Combine(source.Root,name),Bytes=kb[i]*1024L,
                    Group=i==4||i==11?1:0,Modified=new DateTime(2026,12,26,17,28,0).AddDays(-i*i).AddMinutes(-((i*131)%570))};
                row.Category=Rules.Classify(row);row.Target=Path.Combine(row.Folder,name);inventory.Rows.Add(row);
            }
            var ui=new Dashboard(new Journals(Path.Combine(folder,"emptylog")),new Preferences{Theme="light"});
            ui.Load(inventory);Snapshot(ui,"files-en",1216,752);
            Assert(ui.Win.Icon!=null&&ui.El<Image>("BrandIcon").Source==ui.Win.Icon,"window and sidebar use the same embedded app icon");
            Assert(L.En&&ui.Win.Title=="FileTidy"&&ui.El<TextBlock>("PageTitle").Text=="All files","fresh preferences open the English dashboard");
            CheckSidebar(ui,inventory);
            inventory.Rows[5].Selected=inventory.Rows[13].Selected=true;
            var star=ui.El<Button>("GitHubStar");
            Assert(star.IsEnabled&&star.ActualWidth>=150&&System.Windows.Automation.AutomationProperties.GetName(star)=="Star on GitHub","visible and accessible Star button");
            int visits=0;string opened=null;
            ui.OpenProjectLink=address=>{visits++;opened=address;};
            star.RaiseEvent(new RoutedEventArgs(Button.ClickEvent,star));
            Assert(visits==1&&opened=="https://github.com/Kun-1319/FileTidy","Star opens only the public repository URL once");
            Assert(ui.Page==0&&inventory.Rows[5].Selected&&inventory.Rows[13].Selected,"Star leaves the file selection and view intact");
            ui.OpenProjectLink=address=>{throw new InvalidOperationException();};
            star.RaiseEvent(new RoutedEventArgs(Button.ClickEvent,star));
            Assert(ui.El<TextBlock>("DialogText").Text.Contains(Dashboard.RepositoryUrl),"browser failure shows a readable project address");
            ui.CloseDialog(false);
            ui.ConfirmRecycle();
            Snapshot(ui,"delete-en",1216,752);
            Assert(ui.El<Button>("ConfirmDialog").Content.ToString()=="Move to Recycle Bin","English confirmation on first launch");
            ui.CloseDialog(false);ui.Select(false);
            ui.GoTo(1).GetAwaiter().GetResult();
            ui.PresentBrief(new Brief{
                File=inventory.Rows[11],Reference=inventory.Rows[4],Extra=true,
                Verdict="Review this extra copy",Keeper="Keep  ·  "+inventory.Rows[4].FullName,
                Reason="Both files match byte for byte. Check that the other copy opens and that no project needs this path.",
                Overview="7Z archive with 12 files, including 6 PDFs, 4 Word documents and 2 spreadsheets.",
                ExcerptLabel="Archive contents",Excerpt="Lectures/Introduction.pdf\nLectures/Chapter 1.pdf\nExercises/Lab 02.docx\nTimetable.xlsx"
            });
            Snapshot(ui,"preview-en",1216,752);
            var preview=ui.CurrentBrief;
            ClickSidebar(ui,"TogglePane");
            Assert(ReferenceEquals(preview,ui.CurrentBrief)&&ui.Page==1,"collapsing keeps the open duplicate preview");
            ClickSidebar(ui,"ExpandPane");
            ui.HideBrief();
            ui.GoTo(4).GetAwaiter().GetResult();
            Assert(ui.El<StackPanel>("HistoryInfo").Visibility==Visibility.Visible,"expanded history has a recovery guide");
            ClickSidebar(ui,"TogglePane");
            ClickSidebar(ui,"QuickBack");
            Assert(ui.Page==0&&ui.Bar.SelectedIndex==0&&ui.Visible.Count==inventory.Rows.Count,"compact history returns to all files");
        }
        static void ClickSidebar(Dashboard ui,string name) {
            var b=ui.El<Button>(name);
            b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent,b));
        }
        static void CheckSidebar(Dashboard ui,Inventory inventory) {
            var side=ui.El<Border>("Navigation");
            double wide=side.ActualWidth;
            var quick=ui.El<StackPanel>("QuickPlaces");
            var sources=ui.El<StackPanel>("Places");
            Assert(quick.Children.Count==sources.Children.Count&&wide>=240,"both sidebar layouts have the same locations");
            var active=ui.El<FrameworkElement>("AttachedSelection");
            var rail=ui.El<Border>("WhiteRail");
            // One logical pixel of overlap is deliberate. At 150% Windows
            // scaling its rounded edge lies two physical pixels under the rail.
            double join=active.TranslatePoint(new Point(active.ActualWidth,0),rail).X;
            Assert(join>=-.01&&join<=2,"white row joins the right rail without a gap");
            ClickSidebar(ui,"TogglePane");
            Snapshot(ui,"compact-en",1216,752);
            Assert(side.ActualWidth<70&&ui.El<Grid>("NarrowSidebar").Visibility==Visibility.Visible,"single icon column after collapse");
            var folder=(Button)quick.Children[1];
            folder.RaiseEvent(new RoutedEventArgs(Button.ClickEvent,folder));
            Assert(ui.Place==1&&ui.Visible.Count>1&&ui.Visible.All(x=>x.Origin==inventory.Sources[0]),"compact shortcut selects its original folder");
            var search=ui.El<TextBox>("Search");
            search.Text="archive";
            var row=ui.Visible.First();
            row.Selected=true;
            ClickSidebar(ui,"ExpandPane");
            Snapshot(ui,"selected-en",1216,752);
            Assert(ui.Place==1&&row.Selected&&ui.Visible.Contains(row)&&search.Text=="archive"&&ui.Page==0,"expanding preserves the folder, search and checks");
            Assert(Math.Abs(active.TranslatePoint(new Point(0,active.ActualHeight/2),sources.Children[1]).Y-((RadioButton)sources.Children[1]).ActualHeight/2)<1.1,
                "highlight follows the current location");
            search.Clear();
            ((RadioButton)sources.Children[0]).IsChecked=true;
            Assert(ui.Visible.Count==inventory.Rows.Count&&!row.Selected,"normal filter changes still clear checks");
            foreach(int width in new[]{926,1030,1100,1216}) {
                ui.Select(true);
                Snapshot(ui,"sidebar-"+width,width,576);
                var left=ui.El<StackPanel>("ItemTools");var right=ui.El<StackPanel>("BatchTools");
                Assert(left.TranslatePoint(new Point(left.ActualWidth,0),right).X<=0,"no toolbar overlap when expanded at "+width);
            }
            ui.Select(false);
            Snapshot(ui,"files-en",1216,752);
        }
        static void CheckMotion(LiquidBar bar) {
            var m=new LensMotion();
            Func<int,double> center=bar.Center;
            Func<int,double[]> run=hz=>{
                m.Configure(center(0),center(4),center(1),.3);
                m.Target(center(3),1,.7,true);
                for(int i=0;i<hz/30;i++)m.Step(1.0/hz);
                return new[]{m.X,m.Stretch,m.Direction,m.Phase};
            };
            var reference=run(120);
            foreach(int hz in new[]{30,60,90,240}) {
                var a=run(hz);
                Assert(Math.Abs(a[0]-reference[0])<.01&&Math.Abs(a[1]-reference[1])<.02&&Math.Abs(a[2]-reference[2])<.02,
                    "spring and shape match 120 Hz at "+hz+" Hz");
            }
            Assert(reference[0]>center(2)&&reference[0]<center(3)&&reference[2]>.42,"touch follows with inertia");
            Assert(m.WidthScale>1.025&&m.WidthScale<1.14&&m.HeightScale<1.01,"fast swipes elongate the glass horizontally");
            m.Configure(center(0),center(4),center(3),.7);
            m.Target(center(1),1,.3,true);
            for(int i=0;i<4;i++)m.Step(1.0/120);
            Assert(m.Direction<-.42&&m.Phase<reference[3]-.5,"direction changes the reflected light");
            for(int i=0;i<120;i++)m.Step(1.0/120);
            Assert(Math.Abs(m.WidthScale-1.017)<.0001&&Math.Abs(m.Velocity)<.01,"stretch relaxes under a stationary finger");
            m.Target(center(2),0,.5,false);
            bool rebound=false;
            for(int i=0;i<120;i++) {
                m.Step(1.0/120);if(m.X>center(2)+.1)rebound=true;
            }
            Assert(rebound&&Math.Abs(m.X-center(2))<.01&&Math.Abs(m.WidthScale-1)<.0001,"cancel rebounds once and settles on the original tab");
            m.Target(center(4),1,.9,true);m.Step(.9);
            Assert(m.X==center(4)&&m.Stretch==0&&m.Velocity==0,"resume after a long stall without a runaway spring");
        }
        static void LiquidChecks() {
            var app=new Application();
            var folder=Directory.CreateDirectory(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,@".artifacts\checks")).FullName;
            var s=new Source("下载",@"X:\Demo\Downloads");s.Root=s.Path;
            var data=new Inventory(new List<Source>{s}){Compared=true};
            for(int i=1;i<=14;i++) {
                var name="Note "+i+".pdf";
                var file=new Entry{Origin=s,Name=name,FullName=Path.Combine(s.Root,name),Bytes=i*1024,Modified=new DateTime(2025,4,1).AddDays(i)};
                file.Category=Rules.Classify(file);file.Target=Path.Combine(file.Folder,name);data.Rows.Add(file);
            }
            var ui=new Dashboard(new Journals(Path.Combine(folder,"emptylog")));
            ui.Load(data);Snapshot(ui,"nav-start",1216,752);
            var bar=ui.Bar;
            Assert(bar.Diameter>1.65*bar.ThicknessY&&bar.ThicknessY>52,"wide elliptical lens");
            Assert(Math.Abs(bar.Position-bar.Center(0))<.1&&bar.SelectedIndex==0,"lens aligned to first target");
            var first=ui.Table.SelectedItem;ui.Visible[0].Selected=true;
            bar.Track(bar.Center(3),30,false);
            Assert(ui.Page==0&&bar.SelectedIndex==0&&ReferenceEquals(first,ui.Table.SelectedItem)&&ui.Visible[0].Selected,"hover preserves page, focused row and checks");
            Assert(Math.Abs(bar.Position-bar.Center(3))<.1,"hover follows horizontally");
            bar.Cancel();
            Assert(Math.Abs(bar.Position-bar.Center(0))<.1&&ui.Page==0,"leave returns to active page without switching");
            bar.Track(bar.Center(0),20,true);bar.Track(bar.Center(4),36,true);
            Assert(ui.Page==0&&ui.Visible.Count==14,"press and drag do not navigate");
            bar.Release(605,35);
            Assert(ui.Page==0&&Math.Abs(bar.Position-bar.Center(0))<.1,"out-of-bounds release cancels");
            bar.Track(bar.Center(2),29,true);bar.Release(bar.Center(3),24);
            Assert(ui.Page==3&&bar.SelectedIndex==3&&ui.Visible.Count==14,"release commits the final target");
            bar.Release(bar.Center(0),33);
            Assert(ui.Page==0&&bar.SelectedIndex==0,"single click activates tab");
            bar.Track(bar.Center(1)-46,32,true);
            Snapshot(ui,"lens-crossing",1216,752);
            InspectContact(ui);
            bar.Cancel();
            CheckMotion(bar);
            var durations=new double[240];
            var sw=new Stopwatch();
            for(int i=0;i<durations.Length;i++) {
                double f=.5-.5*Math.Cos(i*Math.PI/60);
                bar.Motion.Target(bar.Center(0)+bar.SlotWidth*4*f,1,.1+f*.8,true);
                sw.Restart();bar.Advance(1.0/120);sw.Stop();durations[i]=sw.Elapsed.TotalMilliseconds;
            }
            Array.Sort(durations);
            Console.WriteLine("240 lens projections at simulated 120 Hz, median "+durations[120].ToString("0.00")+" ms, p95 "+durations[227].ToString("0.00")+" ms");
            bar.Cancel();
            Assert(ui.Page==0,"continuous motion never selects another tab");
            WriteLensPreview(ui,Path.Combine(folder,"liquid.gif"));
            EnglishGallery(folder);
            var night=new Dashboard(new Journals(Path.Combine(folder,"emptylog")),new Preferences{Theme="dark"});
            night.Load(data);Snapshot(night,"nav-dark",1216,752);
            InspectContact(night);
        }
        static void InspectContact(Dashboard ui) {
            var bar=ui.Bar;
            string theme=Theme.Dark?"dark":"light";
            int colored=0,unrelated=0,peak=0,tinted=0;
            Action inspect=()=>{
                var scan=new int[656*102];ReadNav(ui).CopyPixels(scan,656*4,0);
                // Compare the same rays with the icon split disabled. A purple
                // wallpaper is already chromatic even when the glass is still.
                var baseline=new int[scan.Length];
                try {
                    bar.Project(false);bar.InvalidateVisual();
                    ReadNav(ui).CopyPixels(baseline,656*4,0);
                } finally {bar.Project();bar.InvalidateVisual();}
                for(int y=0;y<102;y++)for(int x=0;x<656;x++) {
                    int c=scan[y*656+x],neutral=baseline[y*656+x];
                    double xx=x+.5-34,yy=y+.5-51;
                    if(Math.Abs(xx-bar.Position)<25&&Math.Abs(yy)<6&&Math.Abs((c&255)-((c>>8)&255))>5)tinted++;
                    int r=((c>>16)&255)-((neutral>>16)&255),g=((c>>8)&255)-((neutral>>8)&255),b=(c&255)-(neutral&255);
                    int delta=Math.Max(r,Math.Max(g,b))-Math.Min(r,Math.Min(g,b));
                    if(delta<3)continue;
                    if(colored==0)Console.WriteLine(theme+" first contact: "+bar.Position.ToString("0.0")+" at "+(x-34)+","+(y-51)+" delta "+delta);
                    colored++;peak=Math.Max(peak,delta);
                    int idx=Math.Min(4,Math.Max(0,(int)((xx-6)/bar.SlotWidth)));
                    double radius=Math.Pow((xx-bar.Position)/bar.RadiusX,2)+Math.Pow(yy/bar.RadiusY,2);
                    if(yy>3||yy< -29||Math.Abs(xx-bar.Center(idx))>22||radius<.65||radius>1.04)unrelated++;
                }
            };
            bar.Cancel();inspect();
            for(int i=1;i<=4;i++){bar.Track(bar.Center(i),38,false);inspect();}
            Assert(tinted>100,theme+" the lens transmits the wallpaper color through its center");
            Assert(colored==0,theme+" no extra color fringe at rest on all five icons");
            for(int i=0;i<4;i++) {
                bar.Track(bar.Center(i)+29,34,true);inspect();
            }
            Assert(colored==0,theme+" background and labels alone have no color fringe");
            for(int j=38;j<=72;j+=2) {
                bar.Track(bar.Center(1)-j,32,true);inspect();
            }
            Console.WriteLine(theme+" contact pixels "+colored+", unrelated "+unrelated+", peak "+peak);
            Assert(colored>5&&peak<=46,theme+" icon crossings have subtle channel separation");
            Assert(unrelated==0,theme+" color is confined to the icon and lens intersection");
            bar.Cancel();
        }
        // WIC may omit frame delays. Attach the looping and timing extensions explicitly.
        static void TimedFrames(byte[] bytes,Stream output) {
            int p=13+((bytes[10]&128)==0?0:3*(1<<((bytes[10]&7)+1)));
            output.Write(bytes,0,p);
            byte[] loop={0x21,0xff,0x0b,78,69,84,83,67,65,80,69,50,46,48,3,1,0,0,0};
            output.Write(loop,0,loop.Length);
            int frame=0;
            while(p<bytes.Length&&bytes[p]!=0x3b) {
                int start=p;bool image=bytes[p]==0x2c;
                if(image) {
                    byte[] tick={0x21,0xf9,4,4,(byte)(frame==0?26:2),0,0,0};
                    output.Write(tick,0,tick.Length);frame++;
                    int flags=bytes[p+9];p+=10+((flags&128)==0?0:3*(1<<((flags&7)+1)))+1;
                } else if(bytes[p]==0x21)p+=2;
                else throw new InvalidDataException("GIF stream");
                while(bytes[p]!=0)p+=bytes[p]+1;
                p++;
                if(image)output.Write(bytes,start,p-start);
            }
            output.WriteByte(0x3b);
        }
        static void WriteLensPreview(Dashboard ui,string dest) {
            var gif=new GifBitmapEncoder();
            // Quantize the actual wallpaper and glass once. A fixed shared
            // palette keeps the static areas from changing color between frames.
            var b=ui.Bar;var palette=new BitmapPalette(ReadNav(ui),256);
            // A real spring trajectory: hover, drag quickly, pause and cancel.
            // Integrate at 100 Hz and store every other display sample for GIF.
            for(int n=0;n<171;n++) {
                for(int sub=0;sub<2;sub++) {
                    double t=(n*2+sub)*.01;
                    double ramp(double a,double length) {
                        double u=Math.Min(1,Math.Max(0,(t-a)/length));
                        return .5-.5*Math.Cos(Math.PI*u);
                    }
                    double f=.50*ramp(.05,1.19)+.50*ramp(1.48,.37)-.29*ramp(2.06,.66);
                    if(t<2.91)b.Motion.Target(b.Center(0)+f*(b.Center(4)-b.Center(0)),t>1.33?1:.32,.1+f*.8,true);
                    else b.Motion.Target(b.Center(0),0,.1,false);
                    b.Advance(.01);
                }
                var indexed=new FormatConvertedBitmap(ReadNav(ui),PixelFormats.Indexed8,palette,0);
                gif.Frames.Add(BitmapFrame.Create(indexed));
            }
            b.Cancel();
            using(var f=new MemoryStream())using(var output=File.Create(dest)) {
                gif.Save(f);TimedFrames(f.ToArray(),output);
            }
        }
    }
}
