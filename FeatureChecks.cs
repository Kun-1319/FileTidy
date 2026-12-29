// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;

namespace FileTidy {
    internal static partial class Tests {
        static bool Rejected(Action fn) {
            try { fn();return false; }
            catch(ArgumentException){return true;}
            catch(IOException){return true;}
            catch(InvalidDataException){return true;}
        }
        static void Features() {
            string temp=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,@".artifacts\checks",Guid.NewGuid().ToString("N"));
            var dir=Directory.CreateDirectory(Path.Combine(temp,"source")).FullName;
            var inner=Directory.CreateDirectory(Path.Combine(dir,"nested")).FullName;
            var defaults=new List<Source>{new Source("Desktop",inner){Key="desktop"}};
            var store=new SettingsStore(Path.Combine(temp,"data","settings.json"));
            var journal=new Journals(Path.Combine(temp,"history"));
            var prefs=store.Load();
            Assert(L.En&&prefs.Language=="en"&&!store.Invalid&&!File.Exists(store.FileName)&&prefs.Disabled.Count==0,"first run defaults to English without writing");
            L.En=false;
            var folder=FolderPolicy.Add("\""+dir+"\\\"",prefs.Folders,defaults);
            Assert(Native.Same(dir,folder),"pasted Explorer path normalized to local folder");
            prefs.Disabled=Preferences.Keys.ToList();
            prefs.Folders.Add(folder);
            Assert(Rejected(()=>FolderPolicy.Add(dir,prefs.Folders,defaults)),"reject duplicate user folder");
            Assert(Rejected(()=>FolderPolicy.Add(inner,prefs.Folders,defaults)),"reject duplicate disabled default");
            foreach(var path in new[]{@"\\example.invalid\share",Path.GetPathRoot(dir),@"C:relative",@"..\demo",Path.Combine(dir,"..","other"),Path.Combine(dir,Rules.Home,"test"),Path.Combine(dir,"missing"),Environment.SystemDirectory,Path.Combine(dir,"ProgramData")})
                Assert(Rejected(()=>FolderPolicy.Resolve(path)),"invalid, protected or offline path blocked");
            Assert(prefs.Sources(defaults).Count==1&&prefs.Sources(defaults)[0].Custom,"default source opt-out");
            string doc=Path.Combine(folder,"Lecture1.PDF");
            File.WriteAllText(doc,"Sample lecture");
            File.WriteAllText(Path.Combine(folder,"Other.pdf"),"Other");
            File.WriteAllText(Path.Combine(folder,"desktop.ini"),"system");
            File.WriteAllText(Path.Combine(inner,"Nested.pdf"),"Nested");
            var first=Inventory.Read(prefs.Sources(defaults));
            Assert(first.Rows.Count==2&&first.Sources.Single().ProtectedCount==1,"only regular top-level files in custom folder");
            var r=new UserRule{Name="Lectures",Contains="LECTURE",Extensions=".pdf，docx",CategoryId="custom",Folder="Class notes"};
            var second=new UserRule{Name="PDF",Extensions="pdf",CategoryId="math"};
            prefs.Rules.AddRange(new[]{r,second});
            var book=new RuleBook(prefs.Rules);
            var data=Inventory.Read(prefs.Sources(defaults),book);
            var lecture=data.Rows.Single(x=>x.Name=="Lecture1.PDF");
            Assert(lecture.Category.Subpath=="Class notes"&&lecture.Reason.Contains("Lectures")&&lecture.Target==Path.Combine(dir,Rules.Home,"Class notes",lecture.Name),"first match and custom destination");
            Assert(data.Rows.Single(x=>x.Name=="Other.pdf").Category==Rules.MathStudy,"combined conditions and fallback to next rule");
            r.Enabled=false;
            Assert(new RuleBook(prefs.Rules).Classify(lecture)==Rules.MathStudy&&book.Classify(lecture)==lecture.Category,"disabled rule does not change previous snapshot");
            r.Enabled=true;
            foreach(string dest in new[]{"..",@"..\other",@"C:\outside","CON","COM1.txt","Windows","Folder.","已整理","AppData",".. ","a/b","a:b"})
                Assert(Rejected(()=>new RuleBook(new[]{new UserRule{Contains="1",CategoryId="custom",Folder=dest}})),"unsafe folder blocked");
            Assert(Rejected(()=>new RuleBook(new[]{new UserRule{CategoryId="doc"}})),"empty rule is not a catch-all");
            Assert(Rejected(()=>new RuleBook(new[]{new UserRule{Extensions="pdf,sys",CategoryId="doc"}})),"rules cannot enable protected file types");
            Assert(RuleBook.FromId("custom:Li4")==null&&RuleBook.FromId("custom:$$$$")==null,"reject forged category ID");
            prefs.Language="zh";store.Save(prefs);
            Assert(store.Load().Language=="zh"&&!store.Invalid,"saved Chinese takes priority over the English default");
            prefs.Language="en";prefs.Theme="dark";store.Save(prefs);
            var again=store.Load();
            Assert(!store.Invalid&&again.Language=="en"&&again.Theme=="dark"&&again.Folders.SequenceEqual(prefs.Folders)&&again.Rules.Count==2&&again.Disabled.Count==4,"atomic preference round-trip");
            var config=File.ReadAllText(store.FileName);
            Assert(Rejected(()=>SettingsStore.Decode(config.Replace("\"Enabled\":true","\"Other\":1,\"Enabled\":true"))),"unknown rule fields refused");
            var batch=new Mover(journal,data.Sources).Apply(new List<Entry>{lecture});
            Assert(batch.Items.Single().CanUndo&&File.Exists(lecture.Target)&&!File.Exists(doc),"custom directory move after explicit selection");
            again.Folders.Clear();again.Rules.Clear();store.Save(again);
            var disabled=Inventory.Read(store.Load().Sources(defaults));
            Assert(!disabled.Sources.Any()&&!disabled.Rows.Any()&&File.Exists(lecture.Target),"removing last folder preserves all files");
            new Mover(journal,disabled.Sources).Undo(batch);
            Assert(batch.Items[0].CanUndo&&!File.Exists(doc)&&File.Exists(lecture.Target),"removed source cannot be used via history");
            again.Folders.Add(folder);store.Save(again);
            var restored=Inventory.Read(store.Load().Sources(defaults));
            L.En=true;
            new Mover(journal,restored.Sources).Undo(journal.Load().Single());
            Assert(File.ReadAllText(doc)=="Sample lecture"&&!File.Exists(lecture.Target),"restore after folder re-enabled, rule removed and language switched");
            L.En=false;
            File.WriteAllText(store.FileName,"{\"Version\":9999}");
            var fallback=store.Load();
            Assert(fallback.Language=="en"&&!fallback.Sources(defaults).Any()&&store.Invalid&&File.ReadAllText(store.FileName).Contains("9999"),"bad settings use English, fail closed and remain intact");
            store.Save(prefs);
            Assert(Directory.GetFiles(Path.GetDirectoryName(store.FileName),"*.bak").Length==1&&!store.Invalid,"incompatible settings backed up on explicit save");
            SettingsChecks(temp,dir,defaults,store);
        }

        static void SettingsChecks(string temp,string dir,List<Source> defaults,SettingsStore store) {
            var app=new Application();
            var languageStore=new SettingsStore(Path.Combine(temp,"language","settings.json"));
            Theme.Set("light");L.En=true;
            var initial=new SettingsDialog(languageStore.Load(),languageStore,2,defaults);
            var language=initial.El<ComboBox>("Language");
            Assert(initial.Win.Title=="Settings"&&(string)language.SelectedItem=="English","new settings display English");
            language.SelectedItem="简体中文";
            Assert(initial.Prepare()&&initial.Draft.Language=="zh","Simplified Chinese remains selectable");
            languageStore.Save(initial.Draft);
            var options=languageStore.Load();
            Assert(options.Language=="zh"&&!languageStore.Invalid,"Chinese selected in settings survives reload");
            languageStore.Save(new Preferences());
            Assert(languageStore.Load().Language=="en"&&!languageStore.Invalid,"resetting all preferences restores English");
            L.En=false;
            var editor=new SettingsDialog(options,store,0,defaults);
            Assert((string)editor.El<ComboBox>("Language").SelectedItem=="简体中文","saved Chinese is selected when reopening settings");
            Action<SettingsDialog,string> click=(w,n)=>{
                var btn=w.El<Button>(n);btn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent,btn));
            };
            Func<SettingsDialog,string,int,DockPanel> row=(w,n,i)=>(DockPanel)((Border)w.El<StackPanel>(n).Children[i]).Child;
            Func<SettingsDialog,string,int,int,Button> action=(w,n,i,j)=>
                (Button)row(w,n,i).Children.OfType<StackPanel>().First().Children[j];
            Action<Button> press=b=>b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent,b));
            var check=row(editor,"DefaultRows",0).Children.OfType<CheckBox>().Single();
            check.IsChecked=false;check.RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent,check));
            Assert(editor.Draft.Disabled.Contains("desktop")&&options.Disabled.Count==0,"checkbox mutates only a draft");
            click(editor,"ResetDefaults");
            Assert(editor.Draft.Disabled.Count==0&&editor.Draft.Language=="zh","enabling default folders preserves the language");
            var input=editor.El<TextBox>("PathInput");
            input.Text=Environment.SystemDirectory;click(editor,"AddFolder");
            Assert(editor.Draft.Folders.Count==0&&editor.El<TextBlock>("Error").Visibility==Visibility.Visible,"protected folder rejected in settings");
            input.Text=dir;click(editor,"AddFolder");
            Assert(editor.Draft.Folders.Count==1&&input.Text.Length==0,"add a folder from pasted path");
            press(action(editor,"CustomRows",0,0));
            Assert(editor.Draft.Folders.Count==0&&File.Exists(Path.Combine(dir,"Lecture1.PDF")),"remove button only changes settings");
            input.Text=dir;
            editor.El<RadioButton>("RulesTab").IsChecked=true;
            click(editor,"NewRule");click(editor,"ApplyRule");
            Assert(editor.El<TextBlock>("Error").Visibility==Visibility.Visible&&editor.Draft.Rules.Count==0,"empty condition error remains editable");
            editor.El<TextBox>("RuleName").Text="Lectures";
            editor.El<TextBox>("Extensions").Text="pdf";
            editor.El<TextBox>("Keyword").Text="lecture";
            editor.El<TextBox>("RuleFolder").Text="Course notes";
            click(editor,"ApplyRule");
            Assert(editor.Draft.Rules.Single().Folder=="Course notes","new rule form");
            click(editor,"NewRule");editor.El<TextBox>("Extensions").Text="docx";editor.El<ComboBox>("Target").SelectedIndex=4;
            click(editor,"ApplyRule");press(action(editor,"RuleRows",1,0));
            Assert(editor.Draft.Rules[0].CategoryId=="doc","rule order changed by arrow");
            press(action(editor,"RuleRows",0,2));editor.El<TextBox>("Extensions").Text="txt";click(editor,"ApplyRule");
            Assert(editor.Draft.Rules[0].Extensions=="txt","edit and validate rule");
            press(action(editor,"RuleRows",0,3));Assert(editor.Draft.Rules.Single().Name=="Lectures","remove single rule");
            editor.El<RadioButton>("AppearanceTab").IsChecked=true;
            editor.El<ComboBox>("Language").SelectedItem="English";editor.El<ComboBox>("ColorMode").SelectedIndex=2;
            Assert(editor.Prepare()&&editor.Draft.Folders.Single()==dir&&editor.Draft.Language=="en"&&editor.Draft.Theme=="dark","apply pending path, language and theme together");
            Assert(options.Language=="zh"&&options.Rules.Count==0&&options.Folders.Count==0,"cancel leaves original intact");
            var dashboard=new Dashboard(new Journals(Path.Combine(temp,"logs")),editor.Draft,store);
            var inv=Inventory.Read(editor.Draft.Sources(new List<Source>()),dashboard.Book);
            dashboard.Load(inv);
            Assert(Theme.Dark&&L.En&&dashboard.Win.Title=="FileTidy"&&dashboard.El<Button>("Settings").ToolTip.ToString()=="Settings","English and dark theme loaded");
            var doc=inv.Rows.Single(x=>x.Name=="Lecture1.PDF");
            doc.Selected=true;dashboard.Reassign(Rules.Archive);
            Assert(doc.Category==Rules.Archive,"manual category can override rule");
            dashboard.Reassign(null);
            Assert(doc.Category.Title=="Course notes"&&doc.Reason.Contains("Custom rule"),"restore automatic category re-applies user rules");
            var empty=new Dashboard(new Journals(Path.Combine(temp,"logs")),new Preferences{Language="zh",Disabled=Preferences.Keys.ToList()});
            empty.Load(new Inventory(new List<Source>()));
            Assert(empty.Visible.Count==0&&empty.El<TextBlock>("EmptyText").Text.Contains("+")&&empty.El<Button>("ManageFolders").IsEnabled,"zero folders keeps settings accessible");
            PreviewSettings(temp,click);
        }
        static void PreviewSettings(string temp,Action<SettingsDialog,string> click) {
            var store=new SettingsStore(Path.Combine(temp,"demo-settings.json"));
            var folders=new List<Source>{
                new Source("下载",@"X:\Demo\Downloads"){Key="downloads"},
                new Source("系统截图",@"X:\Demo\Pictures\Screenshots",true){Key="screenshots"},
                new Source("桌面",@"X:\Demo\Desktop"){Key="desktop"},
                new Source("联想截图",@"X:\Demo\Pictures\Captures",true){Key="lenovo"}
            };
            var p=new Preferences{Language="zh",Theme="light",Folders=new List<string>{@"X:\Demo\Coursework"},Disabled=new List<string>{"lenovo"}};
            L.En=false;Theme.Set(p.Theme);
            p.Rules.Add(new UserRule{Name="课程讲义",Extensions="pdf, docx",Contains="讲义",CategoryId="custom",Folder="课堂资料"});
            p.Rules.Add(new UserRule{Name="期末复习",Extensions="pdf",Contains="复习",CategoryId="custom",Folder="期末复习"});
            p.Rules.Add(new UserRule{Name="实验录屏",Extensions="mp4",CategoryId="media",Enabled=false});
            var zh=new SettingsDialog(p,store,0,folders);
            Snapshot(zh.Win,"folders",728,616);
            zh.El<RadioButton>("RulesTab").IsChecked=true;
            Snapshot(zh.Win,"rules",728,616);
            click(zh,"NewRule");zh.El<TextBox>("Extensions").Text="pdf";
            zh.El<TextBox>("Keyword").Text="lecture";zh.El<TextBox>("RuleFolder").Text="Course notes";
            Snapshot(zh.Win,"rule-editor",728,616);
            zh.El<RadioButton>("FoldersTab").IsChecked=true;
            zh.El<TextBox>("PathInput").Text=@"X:\Demo\Long path\Research Documents\Assignments\Week 12\Reference\Notes and slides\Lesson 1";
            Snapshot(zh.Win,"long-path",593,425);
            p.Language="en";p.Theme="dark";p.Rules.Clear();
            p.Rules.Add(new UserRule{Name="Course notes",Extensions="pdf, docx",Contains="lecture",CategoryId="custom",Folder="Course notes"});
            var ui=new Dashboard(new Journals(Path.Combine(temp,"demolog")),p,store);
            var en=new SettingsDialog(p,store,0,folders);
            Snapshot(en.Win,"folders-en",728,616);
            en.El<RadioButton>("RulesTab").IsChecked=true;click(en,"NewRule");
            Snapshot(en.Win,"rule-editor-en",604,450);
            en.El<RadioButton>("AppearanceTab").IsChecked=true;
            Snapshot(en.Win,"appearance",728,616);
            var inv=new Inventory(p.Sources(folders));
            foreach(var f in inv.Sources)f.Root=f.Path;
            string[] names={"Lecture 07 - Data structures.pdf","Screenshot 2026-12-18 140714.png","Notes from seminar.docx","Winter trip.jpg","Reading list.xlsx","Calculus exercises.pdf","Lecture 06 - Arrays.docx","Reference books.zip","Listening practice.mp3","Orientation.pdf","Tutorial.mp4","Assignment 1.docx","Project outline.txt","City walk.jpg","Lecture 05 - Functions.pdf","Reading notes.pdf","Lecture 04 - Loops.pdf","Summer photos.zip"};
            int k=0;
            foreach(string name in names) {
                var source=inv.Sources[name.StartsWith("Lecture")?3:k==1?1:k%4==2?2:0];
                var e=new Entry{Origin=source,FullName=Path.Combine(source.Root,name),Name=name,Modified=new DateTime(2026,12,24,16,42,0).AddDays(-k*5).AddMinutes(-k*87),Bytes=(long)(7701+k*2337)*105+(k==10?147000000:0)};
                e.Category=ui.Book.Classify(e);e.Target=Path.Combine(e.Folder,e.Name);inv.Rows.Add(e);k++;
            }
            ui.Load(inv);
            Snapshot(ui,"dark-en",1216,752);
            Snapshot(ui,"narrow-dark-en",926,515);
            Assert(ui.El<TextBlock>("ReportCount").Text.Contains("files")&&ui.El<StackPanel>("Categories").Children.Count>1,"English main window with custom category");
            Assert(en.Win.Title=="Settings"&&en.El<Button>("Save").Content.ToString()=="Save"&&en.El<RadioButton>("RulesTab").Content.ToString()=="Rules","English settings labels");
            Assert(ui.El<StackPanel>("Places").Children.Count==5&&ui.Visible.Count==names.Length,"custom sources integrated with standard locations");
            var label=(RadioButton)ui.El<StackPanel>("Places").Children[4];label.IsChecked=true;
            Assert(ui.Visible.Count==4&&ui.Visible.All(x=>x.Category.Title=="Course notes"),"custom folder navigation and rule preview");
            ui.PresentBrief(new Brief {File=ui.Visible[0], Verdict="Keep this file",Reason="No verified copy was found in the selected folders.",Overview="PDF document, 12 pages.",ExcerptLabel="First page",Excerpt="Lecture 07\nData structures and algorithms"});
            Snapshot(ui,"brief-en",1216,752);
            ui.HideBrief();ui.GoTo(4).GetAwaiter().GetResult();
            Snapshot(ui,"history-en",948,582);
            Assert(!ui.El<Button>("Undo").IsEnabled&&ui.El<TextBlock>("LogNote").Text.StartsWith("Undo"),"empty English history respects disabled undo");
            Theme.Set("light");L.En=false;
        }
    }
}
