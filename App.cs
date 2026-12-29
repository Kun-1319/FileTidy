// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Threading.Tasks;
using System.Threading;
using System.Text;
using System.Globalization;
using System.ComponentModel;

[assembly: AssemblyTitle("FileTidy")]
[assembly: AssemblyProduct("FileTidy")]
[assembly: AssemblyVersion("1.7.0.0")]
[assembly: System.Runtime.Versioning.TargetFramework(".NETFramework,Version=v4.8")]

namespace FileTidy
{
    internal sealed class App {
        [STAThread]
        static void Main() {
            bool owner;
            using(var mutex=new Mutex(true,@"Local\FileTidy.82e2f7038f67430f8cafaacf8bf267b0",out owner)) {
                var store=new SettingsStore();
                var prefs=store.Load();
                L.En=prefs.Language=="en";
                if(!owner){MessageBox.Show(L.T("文件整理助手已经打开，请从任务栏切换到现有窗口。","FileTidy is already open. Switch to its window on the taskbar."),L.T("文件整理助手","FileTidy"));return;}
                try {
                    var app=new Application();
                    var ui=new Dashboard(new Journals(),prefs,store);
                    ui.Win.Loaded+=async(s,e)=>{
                        await ui.ScanAsync();
                        if(store.Invalid)ui.BadSettings();
                    };
                    app.Run(ui.Win);
                }catch(Exception ex) {MessageBox.Show(L.T("请重新打开文件整理助手。\n","Please restart FileTidy.\n")+ex.GetBaseException().Message,L.T("文件整理助手","FileTidy"));}
            }
        }
    }

    internal sealed partial class Dashboard {
        internal readonly Window Win;
        internal readonly LiquidBar Bar;
        internal readonly DataGrid Table;
        internal readonly CheckBox All;
        internal readonly Journals Shelf;
        internal Inventory Scan;
        internal List<Entry> Visible=new List<Entry>();
        internal int Page;
        internal int Place;
        int Order;
        Kind filter;
        bool filling,busy,bulk;
        Action confirmation;
        readonly List<TextBlock> sourceNumbers=new List<TextBlock>();
        string[] titles => L.En ? new[]{"All files","Duplicates","Large files","Unchanged","History"} : new[]{"全部文件","重复文件","大文件","久未修改","整理记录"};
        string[] orders => L.En ? new[]{"Newest first","Oldest first","Largest first","Name A–Z","Name Z–A","Smallest first","Location A–Z","Location Z–A","Destination A–Z","Destination Z–A"} : new[]{"最近修改","最早修改","大小从大到小","名称升序","名称降序","大小从小到大","位置升序","位置降序","整理目录升序","整理目录降序"};

        internal T El<T>(string name) where T:class {
            return Win.FindName(name) as T ?? throw new InvalidOperationException(L.T("找不到 ","Cannot find ")+name);
        }
        TextBlock Text(string name) {return El<TextBlock>(name);}
        Button Btn(string name) {return El<Button>(name);}
        void Show(string name, bool visible) {El<UIElement>(name).Visibility=visible?Visibility.Visible:Visibility.Collapsed;}
        static SolidColorBrush Brush(string value) {
            var brush=new SolidColorBrush((Color)ColorConverter.ConvertFromString(Theme.Color(value)));brush.Freeze();return brush;
        }
        internal readonly Preferences Options;
        internal readonly RuleBook Book;
        readonly SettingsStore store;
        static readonly Lazy<System.Windows.Media.Imaging.BitmapFrame> Logo=
            new Lazy<System.Windows.Media.Imaging.BitmapFrame>(()=>{
                using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("FileTidy.ico")) {
                    var ico=new System.Windows.Media.Imaging.IconBitmapDecoder(stream,
                        System.Windows.Media.Imaging.BitmapCreateOptions.PreservePixelFormat,
                        System.Windows.Media.Imaging.BitmapCacheOption.OnLoad);
                    var image=ico.Frames.First(f=>f.PixelWidth==128);
                    image.Freeze();return image;
                }
            });
        internal static Window CreateWindow(string resource) {
            using(var reader=new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream(resource),Encoding.UTF8)) {
                var window=(Window)XamlReader.Parse(Theme.Xaml(L.Xaml(reader.ReadToEnd())));
                window.Icon=Logo.Value;
                if(window.FindName("BrandIcon") is Image mark)mark.Source=Logo.Value;
                Theme.Attach(window);
                return window;
            }
        }
        internal Dashboard(Journals shelf, Preferences settings=null, SettingsStore storage=null) {
            Shelf=shelf; store=storage??new SettingsStore();
            Options=settings??new Preferences {Theme="light"};
            L.En=Options.Language=="en";Theme.Set(Options.Theme);
            Book=new RuleBook(Options.Rules);
            Win=CreateWindow("ui.xaml");
            Rect work=SystemParameters.WorkArea;
            Win.MinWidth=Math.Min(Win.MinWidth,work.Width);
            Win.MinHeight=Math.Min(Win.MinHeight,work.Height);
            Win.Width=Math.Min(Win.Width,Math.Max(Win.MinWidth,work.Width-32));
            Win.Height=Math.Min(Win.Height,Math.Max(Win.MinHeight,work.Height-26));
            if (work.Width<944 || work.Height<558) Win.WindowState=WindowState.Maximized;
            Table=El<DataGrid>("Files");
            All=(CheckBox)Table.Columns[0].Header;
            All.Click+=(s,e)=>Select(All.IsChecked==true);
            PrepareExplorer();
            WireSidebar();
            WireDetails();
            WireRecycle();
            El<DataGrid>("Log").PreviewMouseRightButtonDown+=(s,e)=>{
                var row=Ancestor<DataGridRow>(e.OriginalSource as DependencyObject);
                if(row!=null&&row.Item is Operation item) {
                    e.Handled=true;
                    var current=item.State=="back"||item.State=="failed"?item.Original:item.Final;
                    string body=item.DisplayState+L.T("\n\n原位置\n","\n\nOriginal location\n")+item.Original+L.T("\n\n整理后位置\n","\n\nDestination\n")+item.Final;
                    if(Scan.Sources.Any(src=>src.Root!=null && Native.Same(src.Root,item.Root)) &&
                        !string.IsNullOrEmpty(current)&&current.StartsWith(item.Root+"\\",StringComparison.OrdinalIgnoreCase)
                        &&Path.IsPathRooted(current)&&Path.GetFullPath(current)==current&&File.Exists(current))
                        Dialog(L.T("整理记录","History"),body,L.T("在文件夹中显示","Show in folder"),()=>Reveal(current));
                    else Dialog(L.T("整理记录","History"),body);
                }
            };
            RefreshPageLabels();
            Bar=new LiquidBar(El<Grid>("DockHost"),El<Grid>("Screen"),titles,index=>{
                if(!busy&&!filling&&Scan!=null&&El<Border>("Curtain").Visibility!=Visibility.Visible)
                    ((RadioButton)El<StackPanel>("Pages").Children[index]).IsChecked=true;
            });
            Win.Deactivated+=(s,e)=>Bar.Cancel();
            var search=El<TextBox>("Search");
            search.TextChanged+=(s,e)=>{
                Show("Placeholder",search.Text.Length==0);Show("ClearSearch",search.Text.Length>0);
                if(!filling&&Scan!=null)FilterChanged();
            };
            Btn("ClearSearch").Click+=(s,e)=>search.Clear();
            Btn("Refresh").Click+=async(s,e)=>await ScanAsync();
            Btn("Settings").Click+=(s,e)=>EditSettings(0);
            Btn("ManageFolders").Click+=(s,e)=>EditSettings(0);
            Btn("Help").Click+=(s,e)=>Help();
            Btn("GitHubStar").Click+=(s,e)=>VisitRepository();
            Btn("Go").Click+=(s,e)=>ConfirmMove();
            Btn("Undo").Click+=(s,e)=>ConfirmUndo();
            Btn("ClearChecks").Click+=(s,e)=>Select(false);
            Btn("ConfirmDialog").Click+=(s,e)=>CloseDialog(true);
            Btn("CancelDialog").Click+=(s,e)=>CloseDialog(false);
            Btn("Sort").Click+=(s,e)=>Menu(Btn("Sort"),orders.ToList(),Order,index=>{Order=index;RenderList();});
            Btn("Reassign").Click+=(s,e)=>{
                var options=Book.Categories.Select(k=>k.Title).ToList(); options.Add(L.T("恢复自动分类","Restore automatic category"));
                Menu(Btn("Reassign"),options,-1,idx=>Reassign(idx==Book.Categories.Length?null:Book.Categories[idx]));
            };
            El<ComboBox>("Batches").SelectionChanged+=(s,e)=>ShowBatch();
            Win.PreviewKeyDown+=async(s,e)=>{
                if(e.Key==Key.Escape&&Bar.Tracking) {Bar.Cancel();e.Handled=true;return;}
                if(busy){e.Handled=true;return;}
                if(El<Border>("Curtain").Visibility==Visibility.Visible) {
                    if(e.Key==Key.Escape){CloseDialog(false);e.Handled=true;}return;
                }
                if(El<Border>("BriefCurtain").Visibility==Visibility.Visible) {
                    if(e.Key==Key.Escape){HideBrief();e.Handled=true;return;}
                }
                if(e.Key==Key.B&&Keyboard.Modifiers==ModifierKeys.Control){e.Handled=true;ToggleSidebar();return;}
                if(e.Key==Key.OemComma&&Keyboard.Modifiers==ModifierKeys.Control){e.Handled=true;EditSettings(0);return;}
                if(e.Key==Key.F5){e.Handled=true;await ScanAsync();return;}
                if(Keyboard.Modifiers==ModifierKeys.Control&&Page!=4) {
                    if(e.Key==Key.F){search.Focus();search.SelectAll();e.Handled=true;}
                    else if(e.Key==Key.A&&!search.IsKeyboardFocusWithin){Select(true);e.Handled=true;}
                }
            };
            Win.Closing+=(s,e)=>{if(busy)e.Cancel=true;};
        }
        void RefreshPageLabels() {
            bool previous=filling;
            var tabs=El<StackPanel>("Pages");
            tabs.Children.Clear();
            filling=true;
            var tips=L.En ? new[]{"Browse files in all locations","Compare files of the same size locally","Files of at least 100 MB","Files unchanged for at least 90 days","Review and undo batches"} : new[]{"查看各来源的可整理文件","按文件大小筛查，再在本机核对内容","文件大小至少 100 MB","修改时间距今至少 90 天","查看和撤销本机整理记录"};
            for(int i=0;i<titles.Length;i++){
                int slot=i;
                var button=new RadioButton {GroupName="page",Style=(Style)Win.Resources["page"],Content=titles[i],Width=115.2,Height=76};
                System.Windows.Automation.AutomationProperties.SetName(button,titles[i]);
                System.Windows.Automation.AutomationProperties.SetHelpText(button,tips[i]);
                button.Checked+=async(s,e)=>{if(!filling) await GoTo(slot);};
                El<StackPanel>("Pages").Children.Add(button); button.IsChecked=(i==Page);
            }
            filling=previous;
        }
        static T Ancestor<T>(DependencyObject obj) where T:DependencyObject {
            while(obj!=null) {
                if(obj is T t)return t;
                obj=obj is Visual?VisualTreeHelper.GetParent(obj):LogicalTreeHelper.GetParent(obj);
            }
            return null;
        }
        void Menu(Button anchor,List<string> options,int current,Action<int> callback) {
            var menu=new ContextMenu {PlacementTarget=anchor,Placement=PlacementMode.Bottom,MinWidth=anchor.ActualWidth,
                FontFamily=Win.FontFamily,FontSize=13,MaxHeight=430};
            for(int i=0;i<options.Count;i++) {
                int j=i;var item=new MenuItem{Header=options[i],IsChecked=i==current,Padding=new Thickness(7,5,13,5)};
                item.Click+=(s,e)=>callback(j);
                menu.Items.Add(item);
            }
            Theme.StyleMenu(menu);menu.IsOpen=true;
        }
        void SetBusy(string message) {
            busy=message!=null;
            Text("BusyMessage").Text=message??"";
            Show("Busy",busy);
            El<Grid>("Screen").IsEnabled=!busy&&El<Border>("Curtain").Visibility!=Visibility.Visible;
        }
        void Dialog(string title,string text,string confirm=null,Action yes=null) {
            ResetRecycleDialog();
            Text("DialogTitle").Text=title; Text("DialogText").Text=text;
            Btn("ConfirmDialog").Content=confirm??L.T("确定","OK");
            Btn("CancelDialog").Content=L.T("取消","Cancel");
            confirmation=yes;
            Show("CancelDialog",yes!=null);Show("Curtain",true);
            El<ScrollViewer>("DialogScroll").ScrollToHome();
            El<Grid>("Screen").IsEnabled=false;
            Fade("Curtain");
            if(yes==null)Btn("ConfirmDialog").Focus();else Btn("CancelDialog").Focus();
        }
        internal void CloseDialog(bool yes) {
            Action action=confirmation;
            confirmation=null;Show("Curtain",false);ResetRecycleDialog();El<Grid>("Screen").IsEnabled=!busy;
            if(yes&&action!=null) action();
        }
        void Reveal(string filename) {
            try {
                if(!File.Exists(filename)||filename.Contains("\"")) throw new IOException(L.T("文件已不在原位置，请重新扫描。","The file is no longer in its original location. Scan again."));
                var explorer=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),"explorer.exe");
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(explorer,"/select,\""+filename+"\"") { UseShellExecute=false });
            }catch(Exception ex){Dialog(L.T("无法定位文件","Unable to locate the file"),ex.Message);}
        }
        void ShowDetail(Entry row) {
            Dialog(L.T("文件详情","File details"),row.Name+L.T("\n\n当前位置\n","\n\nCurrent location\n")+row.FullName+L.T("\n\n确认整理后将移动到\n","\n\nDestination after confirmation\n")+row.Target+
                "\n\n"+row.SizeText+"    ·    "+row.Modified.ToString("yyyy-MM-dd HH:mm:ss")+
                "    ·    "+row.Reason+(row.Group>0?L.T("\n\n与第 "+row.Group+" 组的其他文件内容相同。","\n\nContents match the other files in group "+row.Group+"."):""),L.T("在文件夹中显示","Show in folder"),()=>Reveal(row.FullName));
        }
        internal void BadSettings() {
            Dialog(L.T("无法读取设置","Unable to read settings"),L.T("为保护原有设置，已暂停扫描。可以检查以下文件，或在设置中重新选择目录。保存新设置时会保留原文件的备份。","Scanning is paused. Check the file below or choose your folders again in Settings. The original file will be backed up when you save.")+"\n\n"+store.FileName,L.T("打开设置","Open settings"),()=>EditSettings(0));
        }
        void EditSettings(int tab) {
            if(busy)return;
            try {
                var editor=new SettingsDialog(Options,store,tab);
                editor.Win.Owner=Win;
                if(editor.Win.ShowDialog()!=true)return;
                if(CurrentBrief!=null)HideBrief();
                var next=new Dashboard(Shelf,editor.Draft,store);
                var bounds=Win.RestoreBounds;
                if(!bounds.IsEmpty) {
                    next.Win.WindowStartupLocation=WindowStartupLocation.Manual;
                    next.Win.Left=bounds.Left;next.Win.Top=bounds.Top;
                    next.Win.Width=bounds.Width;next.Win.Height=bounds.Height;
                }
                next.preferMini=preferMini;
                next.Win.WindowState=Win.WindowState;
                next.Win.Loaded+=async(s,e)=>await next.ScanAsync();
                next.Win.Show();Application.Current.MainWindow=next.Win;
                Win.Close();
            } catch(Exception ex) {
                L.En=Options.Language=="en";Theme.Set(Options.Theme);
                Dialog(L.T("设置未能生效","Could not apply settings"),ex.GetBaseException().Message);
            }
        }
        internal const string RepositoryUrl="https://github.com/Kun-1319/FileTidy";
        // No GitHub API, tracking parameters or file paths. Starring stays in the browser.
        internal Action<string> OpenProjectLink=url=>{
            using(var browser=System.Diagnostics.Process.Start(
                new System.Diagnostics.ProcessStartInfo(url){UseShellExecute=true})) { }
        };
        void VisitRepository() {
            try {OpenProjectLink(RepositoryUrl);}
            catch(Exception e) when(e is Win32Exception||e is InvalidOperationException||e is System.Security.SecurityException) {
                Dialog(L.T("无法打开浏览器","Couldn't open a browser"),
                    L.T("请在浏览器中打开以下地址，然后点击右上角的 Star。","Open this address in your browser and click Star at the top right.")+"\n\n"+RepositoryUrl);
            }
        }
        void Help() {
            var info=new StringBuilder();
            info.AppendLine(L.T("底栏的透镜会跟随指针或手指。只在点击或松手时切换页面，移出底栏松手可取消。","The lens follows your pointer or finger. Click or release to change views. Release outside the bar to cancel."));
            info.AppendLine();
            info.AppendLine(L.T("「打开原文件」会调用本机应用。「简介与建议」会提取可读内容，在本机重新核对副本。程序文件只显示属性，不会运行。","Open file uses a local app. Preview & advice extracts readable content and rechecks duplicates on this computer. Programs only show their properties and will not run."));
            info.AppendLine(L.T("\n系统文件已过滤。系统位置、Windows 保护文件、系统组件、隐藏及只读文件不会进入整理列表。无法核验的文件会跳过。删除文件前会再次核验。","\nSystem locations, Windows protected files, system components, hidden files and read-only files are excluded. Files that cannot be verified are skipped. Files are checked again before recycling."));
            info.AppendLine(L.T("\n删除文件：先单击一行，或勾选多项，再点「删除文件」。有勾选时只处理勾选项。右键可以单独删除此文件。确认后交给 Windows 回收站，恢复请在回收站中选择「还原」。删除安装包不会卸载应用。","\nTo remove files, select one row or check several, then click Delete files. Checked files take priority. Right-click to delete just one file. Confirm the list and use Restore in the Windows Recycle Bin if needed. Removing an installer does not uninstall an app."));
            info.AppendLine(L.T("\n只有逐字节确认另一份文件一致，且当前项不属于保留项时，才会提示可以考虑删除。仅检查当前扫描的来源目录。需要保留的备份请自行判断。","\nRemoval is suggested only for an extra copy verified byte for byte against a file marked to keep. Only scanned locations are checked. Decide which backups you need before removing anything."));
            info.AppendLine();
            info.AppendLine(L.T("单击选中一行，双击打开原文件。按 Alt + P 查看简介，按 Esc 关闭。右键选择「查看整理路径」。勾选文件或按空格键将其加入整理清单，点击「调整分类」更改目标。切换筛选会清空勾选，重新扫描会重置分类。","Click a row to select it or double-click to open. Press Alt + P for the preview and Esc to close it. Right-click and choose View destination to check paths. Check a file or press Space to include it in the batch. Use Change category to adjust its destination. Changing filters clears checkmarks. Rescanning resets categories."));
            info.AppendLine(L.T("\n确认后，文件将移入所在目录下的「已整理」。截图优先取文件名日期，否则取修改日期。预览时重名会加序号，预览后出现冲突则跳过。","\nAfter confirmation, files move into the 已整理 subfolder in their current location. Screenshots use the date in the filename or the modified date. Duplicate names found during preview receive a number. Later conflicts are skipped."));
            info.AppendLine(L.T("\n按 Ctrl + , 打开设置。可以管理目录、按优先顺序设置自定义规则、更改语言和外观。移除目录不会移动文件。撤销前请重新启用该目录。","\nUse Ctrl + , for folders, rule priority, language and theme. Removing a folder leaves its files alone. Re-enable it before undoing a move. Built-in destinations retain their Chinese folder names in both languages."));
            info.AppendLine(L.T("\n仅扫描以下目录的第一层。快捷方式、临时文件、部分程序组件、隐藏文件及系统文件会保留原位。","\nOnly the top level of each folder is scanned. Shortcuts, temporary files, some program components, hidden files and system files stay in place."));
            if(Scan!=null) foreach(var s in Scan.Sources) {
                info.AppendLine("\n"+s.Label+"   ·   "+(s.Root??s.Path));
                info.AppendLine(s.Problem??L.T("保留 "+s.Ignored+" 项，其中系统或受保护项 "+s.ProtectedCount+" 个，无法核验 "+s.Failed+" 项","Skipped "+s.Ignored+", including "+s.ProtectedCount+" system or protected items. Unverified: "+s.Failed+"."));
            }
            info.AppendLine(L.T("\n大文件指至少 100 MB 的文件。久未修改指 90 天内未更新，不代表未使用。「重复文件」页会在本机比较同大小文件的 SHA-256。不会自动清理副本。","\nLarge files are at least 100 MB. Unchanged files have not been modified in 90 days and may still be in use. Duplicates compares the SHA-256 hashes of files of the same size locally. FileTidy never removes copies automatically."));
            info.AppendLine(L.T("\n整理记录保存在\n","\nHistory is stored in\n")+Shelf.DataPath+L.T("\n保留记录才可撤销。撤销不清除空目录。文件被编辑或原位置被占用时会跳过。","\nKeep these records to allow undo. Undo leaves empty folders in place. Edited files and occupied original paths are skipped."));
            info.AppendLine(L.T("\nCtrl + B 侧栏    ·    Ctrl + F 搜索    ·    Ctrl + A 全选列表    ·    F5 重新扫描","\nCtrl + B Sidebar    ·    Ctrl + F Search    ·    Ctrl + A Check all    ·    F5 Rescan"));
            info.AppendLine(L.T("\nFileTidy 1.7.0   ·   GPL-3.0-only\n本程序按现状提供，不附带担保。","\nFileTidy 1.7.0   ·   GPL-3.0-only\nThis program is provided as is, without warranty."));
            Dialog(L.T("使用说明","Help"),info.ToString(),L.T("查看许可证","View license"),()=>{
                using(var r=new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream("LICENSE"),Encoding.UTF8))
                    Dialog("GNU GPL 3.0",r.ReadToEnd(),L.T("关闭","Close"));
            });
            Btn("CancelDialog").Content=L.T("关闭","Close");
        }
        internal async Task ScanAsync() {
            if(busy)return;
            if(CurrentBrief!=null)HideBrief();
            SetBusy(L.T("正在读取来源目录…","Scanning folders…"));
            try {
                var result=await Task.Run(()=>{
                    var list=Inventory.Read(Options.Sources(),Book);
                    foreach(var t in list.Rows.Take(32).Select(x=>Path.GetExtension(x.Name)).Distinct())NativeIcons.FileType(t);
                    NativeIcons.Folder();return list;
                });
                if(Page==1) {SetBusy(L.T("正在本机核对同大小文件…","Comparing files of the same size locally…"));await Task.Run(()=>result.Compare());}
                Load(result);
                SetBusy(null);
            } catch(Exception ex) {SetBusy(null);Dialog(L.T("扫描未完成","Scan incomplete"),ex.Message);}
        }
        internal void Load(Inventory data) {
            filling=true;
            Scan=data;
            foreach(var x in Scan.Rows)x.PropertyChanged+=RowChanged;
            var places=El<StackPanel>("Places");places.Children.Clear();sourceNumbers.Clear();
            El<StackPanel>("QuickPlaces").Children.Clear();highlighted=-1;
            if(Place>Scan.Sources.Count)Place=0;
            for(int i=0;i<=Scan.Sources.Count;i++) {
                int slot=i;
                var s=i==0?null:Scan.Sources[i-1];
                string label=s==null?L.T("全部位置","All locations"):s.Label;
                string icon=s==null?ViewGlyphs[0]:s.Custom?"folder":ViewGlyphs[s.Key==null?i%ViewGlyphs.Length:Array.IndexOf(Preferences.Keys,s.Key)+1];
                var rb=NavItem(label,icon,"location",sourceNumbers,
                    s==null?L.T("显示全部来源","Show all locations"):(s.Root??s.Path)+"\n"+(s.Problem??L.T("保留 "+s.Ignored+" 项，无法核验 "+s.Failed+" 项",s.Ignored+" skipped, "+s.Failed+" unverified")));
                rb.Height=PlacePitch-4;rb.Margin=new Thickness(0,2,0,2);
                AddShortcut(rb,label,icon,i);
                rb.Checked+=(sender,e)=>{if(!filling){Place=slot; ResetFilter(); RenderList();}};
                places.Children.Add(rb);rb.IsChecked=(Place==i);
            }
            filling=false;ResetFilter();
            DisplayPage();
        }
        internal async Task GoTo(int page) {
            if(busy||Scan==null)return;
            if(CurrentBrief!=null)HideBrief();
            Page=page; Place=0;Bar.SetPage(page);
            filling=true;
            ((RadioButton)El<StackPanel>("Places").Children[0]).IsChecked=true;
            ((RadioButton)El<StackPanel>("Pages").Children[Page]).IsChecked=true;
            filling=false;
            ResetFilter();
            if(Page==1&&!Scan.Compared) {
                SetBusy(L.T("正在本机核对同大小文件…","Comparing files of the same size locally…"));
                try{await Task.Run(()=>Scan.Compare());}
                catch(Exception ex){SetBusy(null);Dialog(L.T("比对未完成","Comparison incomplete"),ex.Message);return;}
                SetBusy(null);
            }
            DisplayPage();
        }
        void DisplayPage() {
            Bar.SetPage(Page);
            Text("PageTitle").Text=titles[Page];
            Show("CountHeader",Page!=4);Show("SourceNavigation",Page!=4);Show("QuickSources",Page!=4);
            Show("PlacesScroll",Page!=4);Show("QuickScroll",Page!=4);
            Show("HistoryInfo",Page==4);Show("QuickBack",Page==4);
            Show("Browse",Page!=4);Show("History",Page==4);
            Show("SearchShell",Page!=4);Show("Sort",Page!=4);
            Show("FileCommands",Page!=4); Show("HistoryCommands",Page==4);
            Show("FileStatus",Page!=4);Show("LogNote",Page==4);
            ResizePanes();
            if(Page==4) {
                for(int j=0;j<sourceNumbers.Count;j++)sourceNumbers[j].Text="";
                try {
                    var items=Shelf.Load().ToList();
                    var box=El<ComboBox>("Batches");box.ItemsSource=items;
                    box.SelectedIndex=items.Count==0?-1:0;
                    ShowBatch();
                } catch(Exception ex){Dialog(L.T("无法读取记录","Unable to load history"),ex.Message);}
            } else RenderList();
            Fade("PageTitle");
        }
        void ResetFilter() {
            filling=true;El<TextBox>("Search").Clear();filter=null;
            Order=Page==2?2:Page==3?1:0;
            filling=false;Select(false);
        }
        IEnumerable<Entry> Active() {
            switch(Page) {
                case 1:return Scan.Rows.Where(x=>x.Group>0);
                case 2:return Scan.Rows.Where(x=>x.IsLarge);
                case 3:return Scan.Rows.Where(x=>x.IsOld);
                default:return Scan.Rows;
            }
        }
        IEnumerable<Entry> Base() {
            var rows=Active();
            return Place==0?rows:rows.Where(x=>x.Origin==Scan.Sources[Place-1]);
        }
        void FilterChanged() {Select(false);RenderList();}
        void RowChanged(object sender,PropertyChangedEventArgs e){if(!bulk&&e.PropertyName=="Selected")UpdateChecks();}
        internal void Select(bool value) {
            bulk=true;
            foreach(var x in Visible)x.Selected=value;
            bulk=false;UpdateChecks();
        }
        void UpdateChecks() {
            var items=Visible.Where(x=>x.Selected).ToList();
            bool any=items.Count>0;
            All.IsChecked=!any?false:items.Count==Visible.Count?true:(bool?)null;
            All.IsEnabled=Visible.Count>0;
            Btn("Go").IsEnabled=Btn("Reassign").IsEnabled=any;
            Btn("DeleteFiles").IsEnabled=Visible.Count!=0;
            Text("DeleteLabel").Text=L.T("删除文件","Delete files")+(any?" ("+items.Count+")":"");
            Show("ClearChecks",any);
            Text("SelectedInfo").Text=L.T("已勾选 "+items.Count+" 项",items.Count+" checked")+(any?"   "+Rules.Size(items.Sum(x=>x.Bytes)):"");
            Text("GoText").Text=L.T("整理已选","Organize");
        }
        internal void Reassign(Kind next) {
            var items=Visible.Where(x=>x.Selected).ToList();
            try {
                foreach(var x in items) {
                    x.Category=next??Book.Classify(x);
                    if(next!=null)x.Reason=L.T("手动指定","Manual override");
                    x.Target=Inventory.Suggest(x);
                }
                if(filter!=null)filter=null;
                RenderList();
            } catch(Exception ex){Dialog(L.T("分类未完成，请重新扫描","Could not apply the category. Scan again."),ex.Message);}
        }
        void RenderList() {
            if(Scan==null||Page==4)return;
            PositionHighlight();
            ExplicitFocus=null;
            var active=Active().ToList();
            for(int i=0;i<sourceNumbers.Count;i++) {
                int j=i;
                sourceNumbers[i].Text=(i==0?active.Count:active.Count(x=>x.Origin==Scan.Sources[j-1])).ToString();
            }
            var prior=FocusedRow;
            if(CurrentBrief!=null)HideBrief();
            string search=El<TextBox>("Search").Text.Trim();
            var scope=Base().Where(x=>search.Length==0||x.Name.IndexOf(search,StringComparison.OrdinalIgnoreCase)>=0).ToList();
            PopulateCategories(scope);
            var filtered=scope.Where(x=>filter==null||x.Category==filter);
            Func<Entry,int> group=x=>Page==1?x.Group:0;
            var rows=filtered.OrderBy(group);
            switch(Order) {
                case 0: rows=rows.ThenByDescending(x=>x.Modified);break;
                case 1: rows=rows.ThenBy(x=>x.Modified);break;
                case 2: rows=rows.ThenByDescending(x=>x.Bytes);break;
                case 4: rows=rows.ThenByDescending(x=>x.Name,StringComparer.CurrentCultureIgnoreCase);break;
                case 5: rows=rows.ThenBy(x=>x.Bytes);break;
                case 6: rows=rows.ThenBy(x=>x.Origin.Label);break;
                case 7: rows=rows.ThenByDescending(x=>x.Origin.Label);break;
                case 8: rows=rows.ThenBy(x=>x.Destination);break;
                case 9: rows=rows.ThenByDescending(x=>x.Destination);break;
            }
            Visible=rows.ThenBy(x=>x.Name,StringComparer.CurrentCultureIgnoreCase).ToList();
            foreach(var row in Visible)row.ShowGroup=Page==1;
            Table.ItemsSource=null;
            Table.ItemsSource=Visible;
            SortHeaders();
            if(Visible.Count>0) {
                Table.SelectedItem=prior!=null&&Visible.Contains(prior)?prior:Visible[0];
                Table.ScrollIntoView(Table.SelectedItem);
            }
            UpdateFocused();
            Show("Empty",Visible.Count==0);
            Text("EmptyText").Text=Visible.Count!=0?"":Scan.Sources.Count==0?L.T("点击侧栏的 + 添加扫描目录","Use + in the sidebar to add a folder."):filter!=null||search.Length!=0?L.T("未找到匹配文件，试试其他筛选条件","No matches. Try a different filter."):
                Page==1?L.T("此范围内未发现重复文件","No duplicates found here."):Page==2?L.T("没有达到 100 MB 的文件","No files are 100 MB or larger."):Page==3?L.T("没有超过 90 天未修改的文件","All files were modified within the last 90 days."):L.T("此位置暂无可整理文件","No files to organize here.");
            UpdateChecks();RenderUsage();
        }
        static string FileCount(int count) => count+(count==1?" file":" files");
        void RenderUsage() {
            long total=Visible.Sum(x=>x.Bytes);
            Text("TotalSize").Text=Rules.Size(total);
            Text("ReportCount").Text=L.T("共 "+Visible.Count+" 个文件",FileCount(Visible.Count));
            string note="";
            if(Page==1) {
                var groups=Visible.GroupBy(x=>x.Group).ToList();
                long copies=groups.Sum(g=>g.First().Bytes*(g.Count()-1L));
                note=L.T(groups.Count+" 组   ·   列表内额外副本 ",groups.Count+(groups.Count==1?" group":" groups")+"   ·   Extra copies ")+Rules.Size(copies);
                if(Scan.CompareErrors>0)note+="   ·   "+Scan.CompareErrors+L.T(" 项未核验"," unverified");
            } else if(Place!=0&&Scan.Sources[Place-1].Root!=null) {
                try {
                    var drive=new DriveInfo(Path.GetPathRoot(Scan.Sources[Place-1].Root));
                    note=drive.Name.Substring(0,1)+L.T(" 盘可用 ",":  ")+Rules.Size(drive.AvailableFreeSpace)+L.T(" / "," free of ")+Rules.Size(drive.TotalSize);
                }catch(Exception){}
            } else if(Page==0) {
                int large=Visible.Count(x=>x.IsLarge),old=Visible.Count(x=>x.IsOld);
                note=L.T("大文件 "+large+" 项    ·    90 天未修改 "+old+" 项","Large: "+large+"    ·    Unchanged for 90 days: "+old);
            }
            if(Scan.Sources.Any(x=>x.Failed>0||x.Problem!=null))note=L.T("部分文件未读取，请查看使用说明","Some files were skipped. See Help.");
            Text("ReportNote").Text=note;
        }
        void ShowBatch() {
            var batch=El<ComboBox>("Batches").SelectedItem as Batch;
            Show("EmptyLog",batch==null);
            El<DataGrid>("Log").ItemsSource=batch?.Items;
            Btn("Undo").IsEnabled=batch!=null&&batch.Items.Any(x=>x.CanUndo);
            Text("LogNote").Text=Shelf.Damaged==0?L.T("撤销时跳过已修改的文件和被占用的原位置。","Undo skips changed files and occupied original locations."):L.T("部分记录损坏，已跳过 "+Shelf.Damaged+" 批。","Damaged batches skipped: "+Shelf.Damaged+".");
            Text("LogNote").ToolTip=Shelf.DataPath;
        }
        internal void ConfirmMove() {
            var items=Visible.Where(x=>x.Selected).ToList();
            if(items.Count==0)return;
            var lines=items.GroupBy(x=>x.Folder).Select(g=>g.Key+"   ·   "+L.T(g.Count()+" 项",FileCount(g.Count())));
            string size=Rules.Size(items.Sum(x=>x.Bytes));
            string msg=L.T("将移动 "+items.Count+" 个文件（"+size+"），目标如下。\n\n",FileCount(items.Count)+" ("+size+") will move to the following locations.\n\n")+
              string.Join("\n",lines)+L.T("\n\n同一磁盘内归档不会释放空间。不会覆盖已有文件，可在「整理记录」中撤销。","\n\nMoving files on the same drive will not free up space. Existing files will not be overwritten. You can undo this batch in History.");
            int renames=items.Count(x=>!Native.Same(x.Name,Path.GetFileName(x.Target)));
            if(renames>0)msg+="\n"+L.T(renames+" 项因重名追加了序号。","Numbered filenames to avoid conflicts: "+renames+".");
            if(items.Any(x=>x.IsProgram||x.Category==Rules.Setup||x.Category==Rules.Other||x.Ext=="C"))
                msg+=L.T("\n包含安装包、源代码或待分类文件时，请先确认没有程序依赖原路径。","\nFor installers, source code or unclassified files, check that no program depends on the original paths.");
            Dialog(L.T("确认整理这 "+items.Count+" 个文件？","Organize "+FileCount(items.Count)+"?"),msg,L.T("确认移动","Move files"),async()=>await MoveAsync(items,null));
        }
        internal void ConfirmUndo() {
            var batch=El<ComboBox>("Batches").SelectedItem as Batch;
            if(batch==null||!batch.Items.Any(x=>x.CanUndo))return;
            int n=batch.Items.Count(x=>x.CanUndo);
            Dialog(L.T("撤销此批次？","Undo this batch?"),batch.Created+L.T("  整理记录\n\n将尝试还原 "+n+
                " 个文件。原位置已有文件，或整理后文件已修改时会跳过。已创建的空目录会保留。","  History\n\nFileTidy will try to restore "+FileCount(n)+". Edited files and occupied original paths will be skipped. Empty folders will remain."),L.T("确认撤销","Undo batch"),async()=>await MoveAsync(null,batch));
        }
        async Task MoveAsync(List<Entry> entries,Batch batch) {
            bool undo=batch!=null;
            SetBusy(undo?L.T("正在核验并还原文件…","Verifying and restoring files…"):L.T("正在记录原路径并整理文件…","Recording original paths and organizing files…"));
            string id=batch?.Id;
            try {
                var mover=new Mover(Shelf,Scan.Sources);
                if(!undo)batch=await Task.Run(()=>mover.Apply(entries));
                else await Task.Run(()=>mover.Undo(batch));
                id=batch.Id;
                var data=await Task.Run(()=>Inventory.Read(Options.Sources(),Book));
                Page=4;Place=0;filling=true;
                ((RadioButton)El<StackPanel>("Pages").Children[Page]).IsChecked=true;
                Load(data);
                var box=El<ComboBox>("Batches");
                box.SelectedItem=box.Items.OfType<Batch>().FirstOrDefault(x=>x.Id==id);
                int missed=batch.Items.Count(x=>undo?x.CanUndo:x.State=="failed");
                int done=batch.Items.Count(x=>x.State==(undo?"back":"done"));
                SetBusy(null);
                Dialog(undo?L.T("撤销结果","Undo results"):L.T("整理结果","Organization results"),L.T("本批次"+(undo?"已还原 ":"已移动 ")+done+" 项，"+(undo?"仍待还原 ":"跳过 ")+missed+" 项。",
                    (undo?"Restored ":"Moved ")+done+", "+(undo?"still pending ":"skipped ")+missed+".")+"\n\n"+(missed>0?L.T("请在记录中查看每个文件的状态。","Check History for each file’s status."):L.T("可在「整理记录」中查看本批次的原位置和目标位置。","History shows the original and destination paths for this batch.")));
            } catch(Exception ex) {
                SetBusy(null);
                Dialog(L.T("操作未能完整执行","Operation incomplete"),ex.Message+L.T("\n\n请重新扫描，并在「整理记录」中检查本批次。","\n\nScan again and check this batch in History."));
            }
        }
    }
}
