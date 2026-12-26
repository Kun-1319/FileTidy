// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace FileTidy {
    internal sealed partial class Dashboard {
        static string[] Headers => L.En ? new[]{"","Name","Location","Date modified","Size","Destination"} : new[]{"","名称","位置","修改日期","大小","整理到"};
        static string HeaderTip(int index) => L.T("按"+Headers[index]+"排序","Sort by "+Headers[index].ToLowerInvariant());
        readonly Dictionary<int,Button> columnButtons=new Dictionary<int,Button>();
        static readonly int[] SortColumns={3,3,4,1,1,4,2,2,5,5};
        static readonly string[] ViewGlyphs={"\uE7F8","\uE896","\uE722","\uE7F4","\uEB9F"};
        readonly Dictionary<int,TextBlock> columnLabels=new Dictionary<int,TextBlock>();
        bool resizing;
        Entry FocusedRow { get {return Table.SelectedItem as Entry;} }

        RadioButton NavItem(string label,string icon,string group,List<TextBlock> numbers,string tip) {
            bool page=group=="page";
            var dock=new DockPanel{LastChildFill=true};
            var count=new TextBlock{VerticalAlignment=VerticalAlignment.Center,Foreground=Brush("#686868"),FontSize=12,
                FontWeight=FontWeights.Normal,Margin=new Thickness(5,0,0,0)};
            if(numbers!=null)numbers.Add(count);
            {
                DockPanel.SetDock(count,Dock.Right);dock.Children.Add(count);
                FrameworkElement pic;
                if(group=="category"&&icon=="folder")pic=new Border {Width=8,Height=8,CornerRadius=new CornerRadius(2),
                    VerticalAlignment=VerticalAlignment.Center,Background=Brush("#B4C4BC"),Margin=new Thickness(4,0,15,0)};
                else if(icon=="folder")pic=new Image {Source=NativeIcons.Folder(),Width=16,Height=16};
                else pic=new TextBlock{Text=icon,FontFamily=(FontFamily)Win.Resources["icons"],FontSize=16,
                    Foreground=Brush("#454545"),Width=16,VerticalAlignment=VerticalAlignment.Center};
                if(pic is TextBlock tb&&page){tb.ClearValue(TextBlock.ForegroundProperty);tb.FontSize=16;}
                if(!(pic is Border))pic.Margin=new Thickness(0,0,11,0);dock.Children.Add(pic);
            }
            var title=new TextBlock {Text=label,VerticalAlignment=VerticalAlignment.Center,TextTrimming=TextTrimming.CharacterEllipsis};
            dock.Children.Add(title);
            var b=new RadioButton{Style=(Style)Win.Resources[page?"page":"nav"],Content=dock,
                GroupName=group,ToolTip=tip,Tag=label};
            System.Windows.Automation.AutomationProperties.SetName(b,label);
            return b;
        }
        void PopulateCategories(List<Entry> scope) {
            var categories=El<StackPanel>("Categories");
            categories.Children.Clear();
            var types=scope.GroupBy(x=>x.Category).OrderByDescending(g=>g.Sum(e=>e.Bytes)).Select(g=>g.Key).ToList();
            if(filter!=null&&!types.Contains(filter))types.Add(filter);
            types.Insert(0,null);
            foreach(var kind in types) {
                var group=kind==null?scope:scope.Where(x=>x.Category==kind).ToList();
                var count=new List<TextBlock>();
                string name=kind==null?L.T("全部分类","All categories"):kind.Title;
                string size=Rules.Size(group.Sum(e=>e.Bytes));
                var rb=NavItem(name,kind==null?"\uE8A9":"folder","category",count,name+"   "+group.Count+L.T(" 个项目   ",group.Count==1?" item   ":" items   ")+size);
                rb.IsChecked=filter==kind;rb.Height=31;
                count[0].Text=size;
                rb.Checked+=(s,e)=>{
                    if(filter==kind||filling||busy)return;
                    filter=kind;FilterChanged();
                };
                categories.Children.Add(rb);
            }
        }
        void PrepareExplorer() {
            for(int i=1;i<Table.Columns.Count;i++) {
                int index=i;
                var label=new TextBlock {Text=Headers[i],Margin=new Thickness(0),VerticalAlignment=VerticalAlignment.Center,
                    HorizontalAlignment=i==4?HorizontalAlignment.Right:HorizontalAlignment.Left};
                columnLabels[i]=label;
                var btn=new Button {Content=label,HorizontalContentAlignment=HorizontalAlignment.Stretch,Padding=new Thickness(0),
                    Height=21,ToolTip=HeaderTip(i),BorderThickness=new Thickness(0),Focusable=false,
                    Margin=new Thickness(i==1?10:13,0,12,0)};
                // Keep the left edge of each heading aligned with its column.
                var area=new Grid{Background=Brush("#00FFFFFF")};
                btn.HorizontalAlignment=i==4?HorizontalAlignment.Right:HorizontalAlignment.Left;
                columnButtons[index]=btn;
                btn.Click+=(s,e)=>SortColumn(index);
                area.Children.Add(btn);
                area.MouseLeftButtonUp+=(s,e)=>{if(Ancestor<ButtonBase>(e.OriginalSource as DependencyObject)==null)SortColumn(index);};
                Table.Columns[index].Header=area;
            }
            var search=El<TextBox>("Search");
            search.GotKeyboardFocus+=(s,e)=>Show("SearchUnderline",true);
            search.LostKeyboardFocus+=(s,e)=>Show("SearchUnderline",false);
            Btn("OpenSelected").Click+=(s,e)=>OpenRow(FocusedRow);
            Btn("SummarySelected").Click+=(s,e)=>RequestBrief(FocusedRow);
            Btn("LocateSelected").Click+=(s,e)=>{if(FocusedRow!=null)Locate(FocusedRow);};
            Table.SelectionChanged+=(s,e)=>UpdateFocused();
            Table.PreviewMouseLeftButtonDown+=(s,e)=>{
                if(busy)return;
                var src=e.OriginalSource as DependencyObject;
                if(Ancestor<ButtonBase>(src)!=null||Ancestor<ScrollBar>(src)!=null)return;
                if(!(Ancestor<DataGridRow>(src)?.Item is Entry row))return;
                Table.Focus(); ExplicitFocus=row;Table.SelectedItem=row; e.Handled=true;
                if(e.ClickCount==2)OpenRow(row);
                else if(CurrentBrief!=null&&CurrentBrief.File!=row)RequestBrief(row);
            };
            Table.PreviewKeyDown+=(s,e)=>{
                if(busy||Ancestor<ButtonBase>(e.OriginalSource as DependencyObject)!=null)return;
                if(e.Key==Key.Space&&FocusedRow!=null){FocusedRow.Selected=!FocusedRow.Selected;e.Handled=true;}
                if(e.Key==Key.Enter&&FocusedRow!=null){OpenRow(FocusedRow);e.Handled=true;}
                if(e.Key==Key.Up||e.Key==Key.Down) {
                    int target=Table.SelectedIndex+(e.Key==Key.Up?-1:1);
                    if(target>=0&&target<Visible.Count){
                        ExplicitFocus=Visible[target];Table.SelectedItem=Visible[target];Table.ScrollIntoView(Visible[target]);
                        if(CurrentBrief!=null)RequestBrief(Visible[target]);
                    }
                    e.Handled=true;
                }
            };
            Table.PreviewMouseRightButtonDown+=(s,e)=>{
                var row=Ancestor<DataGridRow>(e.OriginalSource as DependencyObject);
                if(!(row?.Item is Entry item))return;
                ExplicitFocus=item;Table.SelectedItem=item;e.Handled=true;
                var menu=new ContextMenu {PlacementTarget=row,Placement=PlacementMode.MousePoint,FontFamily=Win.FontFamily,FontSize=13};
                Action<string,Action> add=(name,fn)=>{
                    var m=new MenuItem {Header=name,Padding=new Thickness(7,5,16,5)};
                    m.Click+=(sender,args)=>fn();menu.Items.Add(m);
                };
                add(item.OpenLabel,()=>OpenRow(item));
                add(L.T("简介与建议","Preview & advice"),()=>RequestBrief(item));
                add(L.T("在文件夹中显示","Show in folder"),()=>Locate(item));
                menu.Items.Add(new Separator());
                add(L.T("查看整理路径","View destination"),()=>ShowDetail(item));
                add(item.Selected?L.T("取消勾选","Uncheck file"):L.T("勾选此文件","Check file"),()=>item.Selected=!item.Selected);
                menu.Items.Add(new Separator());
                add(L.T("删除此文件…","Delete this file…"),()=>ConfirmRecycle(item));
                Theme.StyleMenu(menu);menu.IsOpen=true;
            };
            Win.SizeChanged+=(s,e)=>ResizePanes();
            Win.PreviewKeyDown+=(s,e)=>{
                if(busy||El<Border>("Curtain").Visibility==Visibility.Visible)return;
                if(e.Key==Key.F1){Help();e.Handled=true;}
                if(e.Key==Key.System&&e.SystemKey==Key.P&&Page!=4){
                    if(CurrentBrief!=null)HideBrief();else RequestBrief(FocusedRow);
                    e.Handled=true;
                }
            };
            UpdateFocused();
        }
        void OpenRow(Entry row) {
            if(row==null||busy)return;
            ExplicitFocus=row;Table.SelectedItem=row;
            if(row.IsProgram) RequestBrief(row);
            else if(Rules.CanLaunch(row.Name)) OpenOriginal(row);
            else Locate(row);
        }
        void RequestBrief(Entry item) {
            if(item==null||busy)return;
            ExplicitFocus=item;Table.SelectedItem=item;
            PreviewWork=Describe(item);
            if(PreviewWork.IsFaulted)Dialog(L.T("无法显示简介","Preview unavailable"),L.T("请重新扫描后再试。","Scan again and retry."));
        }
        void UpdateFocused(){
            var row=FocusedRow;
            Btn("OpenSelected").IsEnabled=Btn("SummarySelected").IsEnabled=Btn("LocateSelected").IsEnabled=row!=null;
            Text("OpenText").Text=row?.OpenLabel??L.T("打开原文件","Open file");
            Btn("OpenSelected").ToolTip=row?.OpenHint??L.T("选择一个文件后打开","Select a file to open it.");
        }
        void SortColumn(int column) {
            int[] asc={0,3,6,1,5,8},desc={0,4,7,0,2,9};
            Order=Order==asc[column]?desc[column]:Order==desc[column]?asc[column]:
                column==4||column==3?desc[column]:asc[column];
            RenderList();
        }
        void SortHeaders(){
            bool down=Order==0||Order==2||Order==4||Order==7||Order==9;
            foreach(var item in columnLabels) {
                columnButtons[item.Key].ToolTip=HeaderTip(item.Key);
                item.Value.Text=Headers[item.Key]+(SortColumns[Order]==item.Key?(down?"   ↓":"   ↑"):"");
                item.Value.Foreground=Brush(SortColumns[Order]==item.Key?"#333333":"#606060");
            }
            Btn("Sort").ToolTip=orders[Order];
        }
        void ResizePanes() {
            double w=El<Grid>("Screen").ActualWidth;
            if(w<=0)return;
            bool preview=CurrentBrief!=null;
            Show("Navigation",!preview||w>=1130);
            bool compact=w<(L.En?1090:1040);
            Show("SortArrow",!compact);
            foreach(var part in new[]{"Locate","Sort","Reassign","Open","Summary"}) {
                bool small=part=="Open"?w<954:part=="Summary"?w<875:compact;
                Show(part=="Open"?"OpenText":part+"Label",!small);
                Text(part+"Icon").Margin=new Thickness(0,0,small?0:8,0);
            }
            El<Border>("SearchShell").Width=w<890?190:257;
            El<Border>("Navigation").Width=w<920?166:208;
            Show("CountHeader",Page!=4&&w>=850);
            El<Border>("BriefCurtain").Width=w<1040?309:352;
        }
        void ResizeColumns() {
            double w=Table.ActualWidth;
            if(w<64||resizing)return;
            resizing=true;
            try{
                bool dates=w>=792,origin=w>=600,target=w>=472;
                Table.Columns[2].Visibility=origin?Visibility.Visible:Visibility.Collapsed;
                Table.Columns[3].Visibility=dates?Visibility.Visible:Visibility.Collapsed;
                Table.Columns[5].Visibility=target?Visibility.Visible:Visibility.Collapsed;
                int locationWidth=L.En&&w>=820?162:102;
                if(origin)Table.Columns[2].Width=new DataGridLength(locationWidth);
                double left=Math.Floor(w)-41-104-(dates?155:0)-(origin?locationWidth:0)-SystemParameters.VerticalScrollBarWidth-2;
                double final=target?Math.Min(218,Math.Max(124,Math.Floor(left*.31))):0;
                Table.Columns[1].Width=new DataGridLength(Math.Max(137,left-final));
                if(target)Table.Columns[5].Width=new DataGridLength(final);
            }finally{resizing=false;}
        }
        void Fade(string element) {
            var v=El<FrameworkElement>(element);
            if(!v.IsLoaded||!SystemParameters.ClientAreaAnimation||SystemParameters.HighContrast)return;
            v.BeginAnimation(UIElement.OpacityProperty,new DoubleAnimation(.55,1.0,TimeSpan.FromMilliseconds(105)){FillBehavior=FillBehavior.Stop});
        }
    }
}
