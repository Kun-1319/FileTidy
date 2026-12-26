// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace FileTidy {
    internal sealed class SettingsDialog {
        internal readonly Window Win;
        internal readonly Preferences Draft;
        readonly SettingsStore store;
        readonly List<Source> defaults;
        readonly string[] modes={"system","light","dark"};
        int editIndex=-1;
        bool editing;
        internal T El<T>(string name) where T:class { return (T)Win.FindName(name); }
        TextBox Input(string name) {return El<TextBox>(name);}
        ComboBox Choice(string name) {return El<ComboBox>(name);}
        Button Btn(string name) {return El<Button>(name);}
        void Show(string name,bool on) {El<UIElement>(name).Visibility=on?Visibility.Visible:Visibility.Collapsed;}
        static Brush Paint(string hex) {
            var b=new SolidColorBrush((Color)ColorConverter.ConvertFromString(Theme.Color(hex)));
            b.Freeze();return b;
        }
        void Error(string message=null) {
            El<TextBlock>("Error").Text=message??"";
            Show("Error",!string.IsNullOrEmpty(message));
        }
        internal SettingsDialog(Preferences data,SettingsStore storage,int tab=0,List<Source> locations=null) {
            Draft=data.Copy();store=storage;defaults=locations??Source.DefaultLocations();
            Win=Dashboard.CreateWindow("settings.xaml");
            Rect area=SystemParameters.WorkArea;
            Win.MinWidth=Math.Min(Win.MinWidth,area.Width);Win.MinHeight=Math.Min(Win.MinHeight,area.Height);
            Win.Width=Math.Max(Win.MinWidth,Math.Min(Win.Width,area.Width-20));
            Win.Height=Math.Max(Win.MinHeight,Math.Min(Win.Height,area.Height-20));
            var tabs=new[]{"FoldersTab","RulesTab","AppearanceTab"};
            for(int i=0;i<tabs.Length;i++) {
                int page=i;
                El<RadioButton>(tabs[i]).Checked+=(s,e)=>Page(page);
            }
            Choice("Language").ItemsSource=new[]{"简体中文","English"};
            Choice("Language").SelectedIndex=Draft.Language=="en"?1:0;
            Choice("ColorMode").ItemsSource=new[]{L.T("跟随系统","Use system setting"),L.T("浅色","Light"),L.T("深色","Dark")};
            Choice("ColorMode").SelectedIndex=Array.IndexOf(modes,Draft.Theme);
            Choice("Target").ItemsSource=Rules.All.Select(k=>k.Title).Concat(new[]{L.T("自定义文件夹…","Custom folder…")}).ToArray();
            Choice("Target").SelectionChanged+=(s,e)=>TargetHint();
            Input("RuleFolder").TextChanged+=(s,e)=>TargetHint();
            Btn("BrowseFolder").Click+=(s,e)=>{
                try {var path=FolderPicker.Pick(Win);if(path!=null){Input("PathInput").Text=path;AddFolder();}}
                catch(Exception ex){Error(ex.GetBaseException().Message);}
            };
            Btn("AddFolder").Click+=(s,e)=>AddFolder();
            Input("PathInput").TextChanged+=(s,e)=>{Show("PathHint",Input("PathInput").Text.Length==0);Error();};
            Input("PathInput").KeyDown+=(s,e)=>{if(e.Key==Key.Enter){e.Handled=true;AddFolder();}};
            Btn("ResetDefaults").Click+=(s,e)=>{Draft.Disabled.Clear();Folders();Error();};
            Btn("NewRule").Click+=(s,e)=>Edit(-1);
            Btn("ApplyRule").Click+=(s,e)=>CompleteRule();
            Btn("ExitRule").Click+=(s,e)=>EndEdit();
            Btn("Cancel").Click+=(s,e)=>Win.Close();
            Btn("Save").Click+=(s,e)=>{
                if(!Prepare())return;
                try {store.Save(Draft);Win.DialogResult=true;}
                catch(Exception ex){Error(L.T("未能保存设置。","Settings could not be saved. ")+ex.GetBaseException().Message);}
            };
            Win.KeyDown+=(s,e)=>{
                if(e.Key==Key.Escape) {
                    e.Handled=true;
                    if(editing&&El<RadioButton>("RulesTab").IsChecked==true)EndEdit();else Win.Close();
                }
            };
            Folders();RuleRows();El<RadioButton>(tabs[tab]).IsChecked=true;
        }
        void Page(int index) {
            Show("FolderPage",index==0);Show("RulePage",index==1&&!editing);
            Show("RuleEditor",index==1&&editing);Show("AppearancePage",index==2);
            El<ScrollViewer>("Scroller").ScrollToTop();Error();
        }
        void GoTo(string tab) {
            var button=El<RadioButton>(tab);
            if(button.IsChecked!=true)button.IsChecked=true;
        }
        // Prepare only a private copy. Cancel never persists changes or mutates the dashboard.
        internal bool Prepare() {
            if(!string.IsNullOrWhiteSpace(Input("PathInput").Text)) {
                GoTo("FoldersTab");if(!AddFolder())return false;
            }
            if(editing) {GoTo("RulesTab");if(!CompleteRule())return false;}
            Draft.Language=Choice("Language").SelectedIndex==1?"en":"zh";
            Draft.Theme=modes[Choice("ColorMode").SelectedIndex];
            try {Draft.Validate();Error();return true;}
            catch(Exception ex){Error(ex.Message);return false;}
        }
        Button ActionButton(string title,string hint,Action action,bool enabled=true) {
            var b=new Button{Content=title,ToolTip=hint,Style=(Style)Win.Resources["quiet"],
                IsEnabled=enabled,Margin=new Thickness(1,0,1,0)};
            AutomationProperties.SetName(b,hint);
            b.Click+=(s,e)=>{Error();action();};return b;
        }
        void Row(string container,string title,string detail, bool? active, Action<bool> change,params Button[] actions) {
            var panel=El<StackPanel>(container);
            var dock=new DockPanel{Margin=new Thickness(13,6,10,6),MinHeight=40};
            if(active.HasValue) {
                var toggle=new CheckBox {IsChecked=active,VerticalAlignment=VerticalAlignment.Center,
                    Foreground=Paint("#202020"),Margin=new Thickness(-4,0,7,0),ToolTip=title};
                AutomationProperties.SetName(toggle,title);
                toggle.Click+=(s,e)=>{Error();change(toggle.IsChecked==true);};
                dock.Children.Add(toggle);
            }
            var right=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
            foreach(var button in actions)right.Children.Add(button);
            DockPanel.SetDock(right,Dock.Right);dock.Children.Add(right);
            var left=new StackPanel {VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,8,0),ToolTip=title+"\n"+detail};
            left.Children.Add(new TextBlock{Text=title,FontSize=14,TextTrimming=TextTrimming.CharacterEllipsis,Foreground=Paint("#202020")});
            left.Children.Add(new TextBlock{Text=detail,FontSize=12.5,TextTrimming=TextTrimming.CharacterEllipsis,Foreground=Paint("#616161"),Margin=new Thickness(0,2,0,0)});
            dock.Children.Add(left);
            panel.Children.Add(new Border{Child=dock,BorderBrush=Paint("#E8E8E8"),BorderThickness=new Thickness(0,panel.Children.Count==0?0:1,0,0)});
        }
        bool AddFolder() {
            try {
                if(Draft.Folders.Count>=128)throw new ArgumentException(L.T("最多支持 128 个自定义目录。","Up to 128 custom folders are supported."));
                var path=FolderPolicy.Add(Input("PathInput").Text,Draft.Folders,defaults);
                Draft.Folders.Add(path);Input("PathInput").Clear();Folders();Error();
                El<ScrollViewer>("Scroller").ScrollToEnd();return true;
            } catch(Exception ex) {Error(ex.Message);Input("PathInput").Focus();return false;}
        }
        void Folders() {
            El<StackPanel>("DefaultRows").Children.Clear();
            El<StackPanel>("CustomRows").Children.Clear();
            foreach(var loc in defaults) {
                Row("DefaultRows",loc.Label,loc.Path,!Draft.Disabled.Contains(loc.Key),on=>{
                    Draft.Disabled.Remove(loc.Key);if(!on)Draft.Disabled.Add(loc.Key);
                });
            }
            foreach(var path in Draft.Folders) {
                Row("CustomRows",Path.GetFileName(path),path,null,null,
                    ActionButton(L.T("移除","Remove"),L.T("停止扫描，保留文件","Stop scanning and keep files"),()=>{Draft.Folders.Remove(path);Folders();}));
            }
            Show("CustomFrame",Draft.Folders.Count>0);
        }

        static string Description(UserRule rule) {
            var conditions=new List<string>();
            if(rule.Extensions.Length>0)conditions.Add(rule.Extensions);
            if(rule.Contains.Length>0)conditions.Add(L.T("包含「"+rule.Contains+"」","contains “"+rule.Contains+"”"));
            string target=rule.CategoryId=="custom"?rule.Folder:RuleBook.FromId(rule.CategoryId).Title;
            return string.Join("   +   ",conditions)+"    →    "+target;
        }
        void RuleRows() {
            El<StackPanel>("RuleRows").Children.Clear();
            Show("NoRules",Draft.Rules.Count==0);
            for(int i=0;i<Draft.Rules.Count;i++) {
                int index=i;var rule=Draft.Rules[i];
                string display=string.IsNullOrWhiteSpace(rule.Name)?L.T("规则 ","Rule ")+(index+1):rule.Name;
                Row("RuleRows",display,Description(rule),rule.Enabled,on=>rule.Enabled=on,
                    ActionButton("↑",L.T("上移","Move up"),()=>Shift(index,-1),index>0),
                    ActionButton("↓",L.T("下移","Move down"),()=>Shift(index,1),index<Draft.Rules.Count-1),
                    ActionButton(L.T("编辑","Edit"),L.T("编辑规则","Edit rule"),()=>Edit(index)),
                    ActionButton(L.T("移除","Remove"),L.T("移除规则","Remove rule"),()=>{Draft.Rules.RemoveAt(index);RuleRows();}));
            }
            Btn("NewRule").IsEnabled=Draft.Rules.Count<128;
        }
        void Shift(int index,int step) {
            var rule=Draft.Rules[index];Draft.Rules.RemoveAt(index);
            Draft.Rules.Insert(index+step,rule);RuleRows();
        }
        void Edit(int index) {
            editIndex=index;editing=true;
            var rule=index<0?new UserRule{CategoryId="custom"}:Draft.Rules[index];
            El<TextBlock>("RuleHeading").Text=index<0?L.T("新建规则","New rule"):L.T("编辑规则","Edit rule");
            Input("RuleName").Text=rule.Name;Input("Extensions").Text=rule.Extensions;
            Input("Keyword").Text=rule.Contains;Input("RuleFolder").Text=rule.Folder;
            Choice("Target").SelectedIndex=rule.CategoryId=="custom"?Rules.All.Length:Array.FindIndex(Rules.All,x=>x.Id==rule.CategoryId);
            TargetHint();Page(1);Input("RuleName").Focus();
        }
        void TargetHint() {
            int index=Choice("Target").SelectedIndex;
            if(index<0)return;
            bool custom=index==Rules.All.Length;
            Show("CustomName",custom);
            string name=custom?Input("RuleFolder").Text.Trim():Rules.All[index].Subpath;
            if(custom&&name.Length==0)name=L.T("文件夹名称","Folder name");
            if(!custom&&Rules.All[index]==Rules.Shot)name+=@"\YYYY-MM";
            El<TextBlock>("DestinationHint").Text=L.T("将整理到原目录下的 ","Under each source folder   ·   ")+Rules.Home+@"\"+name;
        }
        void EndEdit() {
            editIndex=-1;editing=false;RuleRows();Page(1);
        }
        bool CompleteRule() {
            try {
                var i=Choice("Target").SelectedIndex;
                if(i<0)throw new ArgumentException(L.T("请选择目标分类。","Choose a destination."));
                var next=new UserRule{
                    Enabled=editIndex<0||Draft.Rules[editIndex].Enabled,
                    Name=Input("RuleName").Text.Trim(),Extensions=Input("Extensions").Text.Trim(),
                    Contains=Input("Keyword").Text.Trim(),
                    CategoryId=i==Rules.All.Length?"custom":Rules.All[i].Id,
                    Folder=i==Rules.All.Length?Input("RuleFolder").Text.Trim():""
                };
                var list=Draft.Rules.ToList();
                if(editIndex<0)list.Add(next);else list[editIndex]=next;
                new RuleBook(list);
                Draft.Rules=list;EndEdit();return true;
            }catch(Exception ex){Error(ex.Message);return false;}
        }
    }
}
