// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Markup;
using Microsoft.Win32;

namespace FileTidy {
    internal static class Theme {
        internal static bool Dark { get; private set; }

        internal static void Set(string value) {
            string mode=(value??"system").Trim().ToLowerInvariant();
            Dark=mode=="dark";
            if(mode!="system")return;
            try {
                using(var key=Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize",false)) {
                    Dark=key!=null && Convert.ToInt32(key.GetValue("AppsUseLightTheme",1),CultureInfo.InvariantCulture)==0;
                }
            } catch(Exception) { Dark=false; }
        }

        // Legacy XAML brush tokens map to achromatic surfaces. The navigation lens
        // handles its own spectral highlights separately, in a narrow perimeter band.
        static readonly Dictionary<string,string> Day=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase) {
            {"#0067C0","#141414"},{"#005A9E","#1A1A1A"},{"#EAF3FC","#EBEBEB"},
            {"#F2F5F8","#F6F6F6"},{"#DFEDFB","#E5E5E5"},{"#ECF5F0","#EEEEEE"},
            {"#EEF3F0","#F6F6F6"},{"#CBE7DC","#CCCCCC"},{"#B4C4BC","#949494"},
            {"#B42330","#161616"},{"#B32835","#161616"},{"#FFF6F5","#FDFDFD"},
            {"#F1CBCC","#BCBCBC"},{"#FFFEFF","#FFFFFF"},{"#925800","#191919"},{"#8C5400","#191919"}
        };
        static readonly Dictionary<string,string> Night=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase) {
            {"White","#151515"},{"Black","#FFFFFF"},{"#FFFFFF","#1D1D1D"},{"#FDFDFD","#191919"},
            {"#FAFAFA","#1D1D1D"},{"#F6F6F6","#1B1B1B"},{"#F5F5F5","#141414"},{"#F3F3F3","#262626"},
            {"#F2F5F8","#272727"},{"#EFEFEF","#282828"},{"#E9E9E9","#303030"},{"#E7E7E7","#343434"},
            {"#EAEAEA","#343434"},{"#E8E8E8","#303030"},{"#E6E6E6","#333333"},{"#E4E4E4","#393939"},
            {"#E2E2E2","#363636"},{"#E1E1E1","#393939"},{"#CECECE","#505050"},{"#CDCDCD","#4D4D4D"},
            {"#C9C9C9","#515151"},{"#BCBCBC","#5A5A5A"},{"#999999","#909090"},{"#707070","#ADADAD"},
            {"#686868","#B6B6B6"},{"#666666","#BABABA"},{"#616161","#C0C0C0"},{"#606060","#C0C0C0"},
            {"#555555","#C5C5C5"},{"#515151","#D1D1D1"},{"#4E4E4E","#CCCCCC"},{"#4D4D4D","#D0D0D0"},
            {"#4C4C4C","#D0D0D0"},{"#474747","#D4D4D4"},{"#464646","#D5D5D5"},{"#454545","#D6D6D6"},
            {"#3F3F3F","#DFDFDF"},{"#353535","#E3E3E3"},{"#333333","#E6E6E6"},{"#252525","#F1F1F1"},
            {"#242424","#EFEFEF"},{"#202020","#F2F2F2"},{"#1B1B1B","#F6F6F6"},{"#141414","#FFFFFF"},
            {"#EAF3FC","#303030"},{"#DFEDFB","#363636"},{"#0067C0","#F4F4F4"},{"#005A9E","#F2F2F2"},
            {"#8C5400","#D7D7D7"},{"#925800","#F7F7F7"},{"#0E000000","#18FFFFFF"},{"#1A000000","#2BFFFFFF"},
            {"#26000000","#69000000"},{"#44000000","#88000000"},{"#ECF5F0","#303030"},
            {"#B42330","#F6F6F6"},{"#B32835","#F3F3F3"},{"#FFF6F5","#282828"},{"#FFFEFF","#101010"},
            {"#F1CBCC","#666666"},{"#B4C4BC","#919191"},{"#EEF3F0","#282828"},{"#CBE7DC","#4C4C4C"},
            {"#DBFFFFFF","#DA161616"},{"#F9FFFFFF","#F9151515"},{"#75FFFFFF","#58202020"},
            {"#95FFFFFF","#84181818"},{"#45FFFFFF","#38222222"},{"#80FFFFFF","#352C2C2C"},
            {"#16000000","#20FFFFFF"},{"#CDFFFFFF","#62202020"},{"#64FFFFFF","#44222222"},
            {"#33000000","#38FFFFFF"},{"#EEFFFFFF","#ED1C1C1C"},{"#08FFFFFF","#06000000"}
        };
        internal static string Color(string hex) {
            if(string.IsNullOrWhiteSpace(hex))return hex;
            return (Dark?Night:Day).TryGetValue(hex,out string mapped)?mapped:hex;
        }

        internal static string Xaml(string source) {
            if(string.IsNullOrEmpty(source))return source;
            // Adapt brush literals only. Preserve glyph resources, bindings and user-facing text.
            var adapted=Regex.Replace(source,
                @"(?<attr>[\w.]+)\s*=\s*(?<q>[""'])(?<v>#[0-9a-fA-F]{6,8}|White|Black)\k<q>", m=>{
                    var attr=m.Groups["attr"].Value;var val=m.Groups["v"].Value;
                    if(attr!="Value"&&attr!="Color"&&!attr.EndsWith("Brush")&&!attr.EndsWith("Foreground")&&
                            !attr.EndsWith("Background")&&attr!="Stroke"&&attr!="Fill")return m.Value;
                    bool onAccent=Dark&&val=="White"&&(attr=="Stroke"||attr=="Value"&&
                        Regex.IsMatch(source.Substring(Math.Max(0,m.Index-50),Math.Min(50,m.Index)),@"Property\s*=\s*[""']Foreground[""']\s*$"));
                    return attr+"=\""+(onAccent?"#101010":Color(val))+"\"";
                });
            var resources=Regex.Match(adapted,@"<(?:Window|UserControl|Page|Grid|Border)\.Resources\s*>");
            if(!Dark) {
                var scroll=ScrollStyles.Replace("#505050","#D7D7D7").Replace("#CACACA","#A7A7A7");
                return resources.Success?adapted.Insert(resources.Index+resources.Length,scroll):adapted;
            }
            if(resources.Success) return adapted.Insert(resources.Index+resources.Length,Controls);
            var root=Regex.Match(adapted,@"<(?<type>Window|UserControl|Page)\b[^>]*>");
            if(!root.Success||root.Value.EndsWith("/>"))return adapted;
            var name=root.Groups["type"].Value+".Resources";
            return adapted.Insert(root.Index+root.Length,"<"+name+">"+Controls+"</"+name+">");
        }

        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("dwmapi.dll")]
        static extern int DwmSetWindowAttribute(IntPtr hwnd,int attribute,ref int value,int size);

        internal static void Attach(Window window) {
            if(window==null)return;
            int enabled=Dark?1:0;
            Action apply=()=>{
                try {
                    var handle=new WindowInteropHelper(window).Handle;
                    if(handle!=IntPtr.Zero&&DwmSetWindowAttribute(handle,20,ref enabled,4)!=0)
                        DwmSetWindowAttribute(handle,19,ref enabled,4);
                }catch(DllNotFoundException){}catch(EntryPointNotFoundException){}
            };
            if(new WindowInteropHelper(window).Handle==IntPtr.Zero)window.SourceInitialized+=(s,e)=>apply();
            else apply();
        }

        internal static void StyleMenu(ContextMenu menu) {
            if(menu==null)return;
            var styles=(ResourceDictionary)XamlReader.Parse(
                "<ResourceDictionary xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'>"+
                (Dark?MenuStyles:MenuStyles.Replace("#F5F5F5","#181818").Replace("#2C2C2C","#FAFAFA").Replace("#505050","#D8D8D8").Replace("#525252","#DBDBDB").Replace("#414141","#EAEAEA"))+ScrollStyles+"</ResourceDictionary>");
            menu.Resources.MergedDictionaries.Add(styles);
            menu.Style=(Style)styles[typeof(ContextMenu)];
        }

        const string ScrollStyles=@"
<Style TargetType='ScrollBar'>
  <Setter Property='Width' Value='11'/>
  <Setter Property='Background' Value='Transparent'/>
  <Setter Property='Template'><Setter.Value>
    <ControlTemplate TargetType='ScrollBar'>
      <Grid Background='{TemplateBinding Background}'>
        <Track x:Name='PART_Track' IsDirectionReversed='True'>
          <Track.DecreaseRepeatButton><RepeatButton x:Name='less' Focusable='False' Opacity='0' Command='ScrollBar.PageUpCommand'/></Track.DecreaseRepeatButton>
          <Track.Thumb>
            <Thumb x:Name='slider' Background='#505050' MinHeight='12' MinWidth='10'>
              <Thumb.Template><ControlTemplate TargetType='Thumb'><Border Background='{TemplateBinding Background}' CornerRadius='3' Margin='3,2' Width='4' HorizontalAlignment='Center'/></ControlTemplate></Thumb.Template>
            </Thumb>
          </Track.Thumb>
          <Track.IncreaseRepeatButton><RepeatButton x:Name='more' Focusable='False' Opacity='0' Command='ScrollBar.PageDownCommand'/></Track.IncreaseRepeatButton>
        </Track>
      </Grid>
      <ControlTemplate.Triggers>
        <Trigger Property='Orientation' Value='Horizontal'>
          <Setter TargetName='PART_Track' Property='IsDirectionReversed' Value='False'/>
          <Setter TargetName='less' Property='Command' Value='ScrollBar.PageLeftCommand'/>
          <Setter TargetName='more' Property='Command' Value='ScrollBar.PageRightCommand'/>
        </Trigger>
        <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='slider' Property='Background' Value='#CACACA'/></Trigger>
      </ControlTemplate.Triggers>
    </ControlTemplate>
  </Setter.Value></Setter>
  <Style.Triggers><Trigger Property='Orientation' Value='Horizontal'><Setter Property='Width' Value='Auto'/><Setter Property='Height' Value='13'/></Trigger></Style.Triggers>
</Style>";

        const string Controls=ScrollStyles+@"
<Style TargetType='TextBox'>
  <Setter Property='Foreground' Value='#F4F4F4'/><Setter Property='Background' Value='#303030'/>
  <Setter Property='CaretBrush' Value='#FFFFFF'/><Setter Property='SelectionBrush' Value='#727272'/>
  <Setter Property='BorderBrush' Value='#666666'/>
  <Setter Property='Template'><Setter.Value>
    <ControlTemplate TargetType='TextBox'>
      <Border CornerRadius='3' Background='{TemplateBinding Background}' BorderBrush='{TemplateBinding BorderBrush}' BorderThickness='{TemplateBinding BorderThickness}'>
        <ScrollViewer x:Name='PART_ContentHost' Margin='{TemplateBinding Padding}'/>
      </Border>
    </ControlTemplate>
  </Setter.Value></Setter>
</Style>
<Style TargetType='ComboBoxItem'>
  <Setter Property='Foreground' Value='#F4F4F4'/>
  <Setter Property='Template'><Setter.Value>
    <ControlTemplate TargetType='ComboBoxItem'>
      <Border x:Name='item' Padding='9,6' Background='Transparent' CornerRadius='3'><ContentPresenter/></Border>
      <ControlTemplate.Triggers>
        <Trigger Property='IsSelected' Value='True'><Setter TargetName='item' Property='Background' Value='#404040'/></Trigger>
        <Trigger Property='IsHighlighted' Value='True'><Setter TargetName='item' Property='Background' Value='#434343'/></Trigger>
      </ControlTemplate.Triggers>
    </ControlTemplate>
  </Setter.Value></Setter>
</Style>
<Style TargetType='ComboBox'>
  <Setter Property='Foreground' Value='#F4F4F4'/><Setter Property='Background' Value='#323232'/>
  <Setter Property='Template'><Setter.Value>
    <ControlTemplate TargetType='ComboBox'>
      <Grid>
        <ToggleButton x:Name='t' Focusable='False' Background='{TemplateBinding Background}' ClickMode='Press'
          IsChecked='{Binding IsDropDownOpen,RelativeSource={RelativeSource TemplatedParent},Mode=TwoWay}'>
          <ToggleButton.Template><ControlTemplate TargetType='ToggleButton'>
            <Border CornerRadius='4' BorderThickness='1' BorderBrush='#575757' Background='{TemplateBinding Background}'>
              <Path HorizontalAlignment='Right' VerticalAlignment='Center' Margin='0,0,11,0' Data='M0,0 L4,4 L8,0' Stroke='#F4F4F4' StrokeThickness='1.25'/>
            </Border>
          </ControlTemplate></ToggleButton.Template>
        </ToggleButton>
        <ContentPresenter IsHitTestVisible='False' Content='{TemplateBinding SelectionBoxItem}' ContentTemplate='{TemplateBinding SelectionBoxItemTemplate}'
          Margin='10,0,30,0' VerticalAlignment='Center' RecognizesAccessKey='False'/>
        <Popup x:Name='PART_Popup' Focusable='False' Placement='Bottom' AllowsTransparency='True' IsOpen='{TemplateBinding IsDropDownOpen}'>
          <Border BorderThickness='1' BorderBrush='#585858' CornerRadius='4' Padding='4' Background='#2D2D2D'
            MinWidth='{TemplateBinding ActualWidth}' MaxHeight='{TemplateBinding MaxDropDownHeight}'>
            <ScrollViewer VerticalScrollBarVisibility='Auto' CanContentScroll='True'><ItemsPresenter/></ScrollViewer>
          </Border>
        </Popup>
      </Grid>
      <ControlTemplate.Triggers>
        <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='t' Property='Background' Value='#414141'/></Trigger>
      </ControlTemplate.Triggers>
    </ControlTemplate>
  </Setter.Value></Setter>
</Style>";
        const string MenuStyles=@"
<Style TargetType='ContextMenu'>
  <Setter Property='Foreground' Value='#F5F5F5'/><Setter Property='Background' Value='#2C2C2C'/>
  <Setter Property='Template'><Setter.Value>
    <ControlTemplate TargetType='ContextMenu'>
      <Border BorderBrush='#505050' BorderThickness='1' Padding='4' Background='{TemplateBinding Background}' CornerRadius='12'>
        <ScrollViewer CanContentScroll='True' VerticalScrollBarVisibility='Auto'><ItemsPresenter/></ScrollViewer>
      </Border>
    </ControlTemplate>
  </Setter.Value></Setter>
</Style>
<Style TargetType='MenuItem'>
  <Setter Property='Foreground' Value='#F5F5F5'/><Setter Property='MinHeight' Value='30'/>
  <Setter Property='Template'><Setter.Value>
    <ControlTemplate TargetType='MenuItem'>
      <Border x:Name='row' Background='Transparent' CornerRadius='3' Padding='7,5,14,5'>
        <Grid>
          <Grid.ColumnDefinitions><ColumnDefinition Width='23'/><ColumnDefinition/></Grid.ColumnDefinitions>
          <Path x:Name='check' Data='M0,5 L4,9 L12,1' Visibility='Hidden' Stroke='#F5F5F5' StrokeThickness='1.6' VerticalAlignment='Center'/>
          <ContentPresenter Grid.Column='1' ContentSource='Header' VerticalAlignment='Center' RecognizesAccessKey='True'/>
        </Grid>
      </Border>
      <ControlTemplate.Triggers>
        <Trigger Property='IsChecked' Value='True'><Setter TargetName='check' Property='Visibility' Value='Visible'/></Trigger>
        <Trigger Property='IsHighlighted' Value='True'><Setter TargetName='row' Property='Background' Value='#414141'/></Trigger>
        <Trigger Property='IsEnabled' Value='False'><Setter TargetName='row' Property='Opacity' Value='.54'/></Trigger>
      </ControlTemplate.Triggers>
    </ControlTemplate>
  </Setter.Value></Setter>
</Style>
<Style TargetType='Separator'>
  <Setter Property='Template'><Setter.Value>
    <ControlTemplate TargetType='Separator'><Border Height='1' Margin='5,4' Background='#525252'/></ControlTemplate>
  </Setter.Value></Setter>
</Style>";
    }
}
