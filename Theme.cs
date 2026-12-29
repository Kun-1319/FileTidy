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

        // The white navigation rail stays constant while the file surface follows the theme.
        static readonly Dictionary<string,string> Day=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase) {
            {"#141414","#20142F"},{"#202020","#271E35"},{"#242424","#302440"},{"#252525","#302440"},
            {"#333333","#372946"},{"#353535","#362944"},{"#454545","#493B5C"},{"#474747","#493F5A"},
            {"#515151","#544C61"},{"#555555","#655771"},{"#606060","#695F77"},{"#616161","#695C76"},
            {"#666666","#6B607A"},{"#686868","#6B6478"},{"#707070","#70677F"},{"#925800","#844716"},
            {"#999999","#AEA5BE"},{"#44000000","#6316092E"},{"White","#FFFEFDFF"},{"#0067C0","#6844BE"},
            {"#005A9E","#6238AD"},{"#EAF3FC","#ECE6FD"},{"#F2F5F8","#F1ECFA"},{"#DFEDFB","#E6DCFC"},
            {"#ECF5F0","#F2ECFE"},{"#EEF3F0","#F4EEFE"},{"#CBE7DC","#DAC9F5"},{"#B4C4BC","#9C85CE"},
            {"#B42330","#9E314C"},{"#B32835","#A32D48"},{"#FFF6F5","#FFF3F6"},{"#F1CBCC","#F2CBD6"},
            {"#FFFEFF","#FFFFFF"},{"#8C5400","#93541A"},{"#1B1B1B","#241A38"},{"#3F3F3F","#4B395C"},
            {"#4C4C4C","#534861"},{"#4D4D4D","#4B435A"},{"#CDCDCD","#DAD2E7"},{"#E1E1E1","#E6E0EE"},
            {"#E2E2E2","#E9E1F2"},{"#E8E8E8","#E8E2F1"},{"#E4E4E4","#E3DAF0"},{"#E6E6E6","#EBE5F4"},
            {"#F3F3F3","#ECE8F3"},{"#F5F5F5","#F7F5FB"},{"#FAFAFA","#F2EFF9"},{"#FDFCFAFF","#FAFDFCFF"},
            {"#F2FEFCFF","#F1FEFCFF"}
        };
        static readonly Dictionary<string,string> Night=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase) {
            {"White","#251E37"},{"Black","#FFFFFF"},{"#FFFFFF","#302842"},{"#FDFDFD","#21192F"},
            {"#FAFAFA","#302741"},{"#F6F6F6","#2C243F"},{"#F5F5F5","#221B31"},{"#F3F3F3","#382F49"},
            {"#F2F5F8","#3D3059"},{"#EFEFEF","#383149"},{"#E9E9E9","#413457"},{"#E7E7E7","#443758"},
            {"#EAEAEA","#403556"},{"#E8E8E8","#49395E"},{"#E6E6E6","#473C5E"},{"#E4E4E4","#453A58"},
            {"#E2E2E2","#483B5B"},{"#E1E1E1","#524565"},{"#CECECE","#645778"},{"#CDCDCD","#64547A"},
            {"#C9C9C9","#6D5D82"},{"#BCBCBC","#706086"},{"#999999","#9486AB"},{"#707070","#B8AECA"},
            {"#686868","#C1B4D6"},{"#666666","#BFB4D3"},{"#616161","#BFB7D6"},{"#606060","#C1B6D3"},
            {"#555555","#CFC3DF"},{"#515151","#DDD4EB"},{"#4E4E4E","#CCCCCC"},{"#4D4D4D","#D6CDE2"},
            {"#4C4C4C","#D0D0D0"},{"#474747","#D4D4D4"},{"#464646","#D5D5D5"},{"#454545","#D6D6D6"},
            {"#3F3F3F","#DFDFDF"},{"#353535","#E3E3E3"},{"#333333","#E6E6E6"},{"#252525","#F1F1F1"},
            {"#242424","#EFEFEF"},{"#202020","#F8F5FF"},{"#1B1B1B","#FCF9FF"},{"#141414","#FFFFFF"},
            {"#EAF3FC","#413455"},{"#DFEDFB","#503875"},{"#0067C0","#C9B0FF"},{"#005A9E","#D4BAFF"},
            {"#8C5400","#FFCB88"},{"#925800","#F4CC98"},{"#0E000000","#18FFFFFF"},{"#1A000000","#2BFFFFFF"},
            {"#26000000","#69000000"},{"#44000000","#8D0E071C"},{"#ECF5F0","#3F305A"},{"#B42330","#FFB3C5"},
            {"#B32835","#FFAAC1"},{"#FFF6F5","#482537"},{"#FFFEFF","#101010"},{"#F1CBCC","#78415C"},
            {"#B4C4BC","#919191"},{"#EEF3F0","#342F49"},{"#CBE7DC","#5B5180"},{"#DBFFFFFF","#DA161616"},
            {"#F9FFFFFF","#FD241D36"},{"#75FFFFFF","#58202020"},{"#95FFFFFF","#80291F3B"},{"#45FFFFFF","#38222222"},
            {"#80FFFFFF","#352C2C2C"},{"#16000000","#20FFFFFF"},{"#CDFFFFFF","#86544370"},{"#64FFFFFF","#44222222"},
            {"#33000000","#38FFFFFF"},{"#EEFFFFFF","#ED1C1C1C"},{"#08FFFFFF","#06000000"},{"#FDFCFAFF","#E51B132D"},
            {"#F2FEFCFF","#C51D1530"}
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
                var picker=PickerStyles.Replace("#F4F4F4","#271E35").Replace("#323232","#FFFEFF")
                    .Replace("#575757","#DAD2E7").Replace("#585858","#DAD2E7").Replace("#404040","#E6DCFC")
                    .Replace("#434343","#F2ECFE").Replace("#414141","#F5F0FF").Replace("#2D2D2D","#FFFEFF");
                return resources.Success?adapted.Insert(resources.Index+resources.Length,scroll+picker):adapted;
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
</Style>"+PickerStyles;
        const string PickerStyles=@"<Style TargetType='ComboBoxItem'>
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
            <Border CornerRadius='10' BorderThickness='1' BorderBrush='#575757' Background='{TemplateBinding Background}'>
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
