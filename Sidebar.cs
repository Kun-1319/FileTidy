// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace FileTidy {
    internal sealed partial class Dashboard {
        const double FullSidebar=272, MiniSidebar=62, PlacePitch=39;
        bool? preferMini;
        bool mini;
        int highlighted=-1;
        static bool AnimateUI(FrameworkElement target) => target.IsLoaded &&
            SystemParameters.ClientAreaAnimation && !SystemParameters.HighContrast;

        void WireSidebar() {
            Btn("TogglePane").Click+=(s,e)=>ToggleSidebar();
            Btn("ExpandPane").Click+=(s,e)=>ToggleSidebar();
            Btn("EditRules").Click+=(s,e)=>EditSettings(1);
            Btn("Appearance").Click+=(s,e)=>EditSettings(2);
            Btn("QuickFolders").Click+=(s,e)=>EditSettings(0);
            Btn("QuickSettings").Click+=(s,e)=>EditSettings(0);
            Btn("QuickStar").Click+=(s,e)=>VisitRepository();
            Text("HistoryHeading").Text=titles[4];
            Text("HistoryHint").Text=L.T("可以按批次撤销整理。删除的文件请从 Windows 回收站还原。",
                "Undo a batch of moves here. To restore deleted files, open the Windows Recycle Bin.");
            Btn("BackToFiles").Click+=async(s,e)=>await GoTo(0);
            Btn("QuickBack").Click+=async(s,e)=>await GoTo(0);
            Btn("QuickCategory").Click+=(s,e)=>{
                var options=El<StackPanel>("Categories").Children.OfType<RadioButton>().ToList();
                if(options.Count==0)return;
                Menu(Btn("QuickCategory"),options.Select(item=>(string)item.Tag).ToList(),
                    options.FindIndex(item=>item.IsChecked==true),i=>options[i].IsChecked=true);
            };
            El<Grid>("Screen").SizeChanged+=(s,e)=>ResizePanes();
            El<StackPanel>("Places").SizeChanged+=(s,e)=>{
                if(!mini&&Scan!=null&&Page!=4&&El<StackPanel>("Places").Children.Count>Place)PositionHighlight();
            };
        }
        void ToggleSidebar() {
            if(busy||!El<Grid>("Screen").IsEnabled)return;
            var hadFocus=El<Border>("Navigation").IsKeyboardFocusWithin;
            preferMini=!mini;
            ResizePanes(true);
            if(hadFocus)Btn(mini?"ExpandPane":"TogglePane").Focus();
        }

        // Changing the sidebar never rebuilds the file list. Both sets of location
        // controls select the same source, including when previewing an item.
        void FitSidebar(bool collapsed,bool manual) {
            var pane=El<Border>("Navigation");
            double to=collapsed?MiniSidebar:FullSidebar;
            if(mini==collapsed)return;
            mini=collapsed;
            double from=pane.ActualWidth;
            bool animate=manual&&from>0&&AnimateUI(pane);
            pane.BeginAnimation(FrameworkElement.WidthProperty,null);
            pane.Width=to;
            Show("WideSidebar",!mini);
            Show("NarrowSidebar",mini);
            pane.CornerRadius=new CornerRadius(mini?28:24);
            if(Page!=4) {
                var controls=El<StackPanel>(mini?"QuickPlaces":"Places").Children;
                if(Place<controls.Count) {
                    var current=(FrameworkElement)controls[Place];
                    current.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded,new Action(()=>{
                        if(current.IsVisible)current.BringIntoView();
                        if(!mini&&Page!=4&&Scan!=null)PositionHighlight();
                    }));
                }
            }
            if(!animate)return;
            var duration=TimeSpan.FromMilliseconds(245);
            var ease=new CubicEase { EasingMode=EasingMode.EaseOut };
            pane.BeginAnimation(FrameworkElement.WidthProperty,new DoubleAnimation(from,to,duration){
                EasingFunction=ease,FillBehavior=FillBehavior.Stop
            });
            El<Grid>(mini?"NarrowSidebar":"WideSidebar").BeginAnimation(UIElement.OpacityProperty,
                new DoubleAnimation(.15,1,duration){EasingFunction=ease,FillBehavior=FillBehavior.Stop});
        }

        void AddShortcut(RadioButton full,string label,string glyph,int index) {
            var quick=new Button{Style=(Style)Win.Resources["compactTool"],Content=glyph=="folder"?"\uE8B7":glyph,
                ToolTip=label,Tag=index};
            AutomationProperties.SetName(quick,label);
            quick.Click+=(s,e)=>full.IsChecked=true;
            El<StackPanel>("QuickPlaces").Children.Add(quick);
        }

        void PositionHighlight() {
            var path=El<FrameworkElement>("AttachedSelection");
            var transform=(TranslateTransform)path.RenderTransform;
            var rows=El<StackPanel>("Places");
            // Use the arranged offset when available. It accounts for layout rounding
            // at fractional display scales, especially with many custom folders.
            var active=(RadioButton)rows.Children[Place];
            double from=transform.Y, to=active.IsArrangeValid&&active.ActualHeight>0&&rows.IsVisible
                ? active.TranslatePoint(new Point(),rows).Y-active.Margin.Top : Place*PlacePitch;
            if(highlighted==Place&&Math.Abs((double)transform.GetAnimationBaseValue(TranslateTransform.YProperty)-to)<.1)return;
            bool animate=highlighted>=0&&Place!=highlighted&&!mini&&AnimateUI(path);
            transform.BeginAnimation(TranslateTransform.YProperty,null);
            transform.Y=to;
            if(animate)transform.BeginAnimation(TranslateTransform.YProperty,new DoubleAnimation(from,to,TimeSpan.FromMilliseconds(215)){
                EasingFunction=new CubicEase{EasingMode=EasingMode.EaseOut},FillBehavior=FillBehavior.Stop
            });
            highlighted=Place;
            foreach(Button quick in El<StackPanel>("QuickPlaces").Children) {
                bool chosen=(int)quick.Tag==Place;
                quick.Background=chosen?Brush("#FFFCFAFF"):Brushes.Transparent;
                quick.Foreground=Brush(chosen?"#50328D":"#FFFCFAFF");
                AutomationProperties.SetItemStatus(quick,chosen?L.T("已选中","Selected"):"");
            }
        }
        static string CategoryGlyph(Kind kind) {
            switch(kind?.Id) {
                case null: return "\uE8A9";
                case "pack": return "\uF012";
                case "shot": return "\uE722";
                case "setup": return "\uE74C";
                case "image": return "\uEB9F";
                case "doc": return "\uE8A5";
                case "media": return "\uE8D6";
                case "math": return "\uE8EF";
                case "sec": return "\uEA18";
                case "c": return "\uE943";
                case "en": return "\uE774";
                case "other": return "\uE7C3";
                default: return "\uE8B7";
            }
        }
    }
}
