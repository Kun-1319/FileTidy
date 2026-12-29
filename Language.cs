// SPDX-License-Identifier: GPL-3.0-only
using System.Collections.Generic;
using System.Security;
using System.Text.RegularExpressions;

namespace FileTidy {
    internal static class L {
        internal const string DefaultLanguage="en";
        internal static bool En=DefaultLanguage=="en";
        internal static string T(string zh,string en) { return En?en:zh; }

        static readonly Dictionary<string,string> Strings=new Dictionary<string,string> {
            {"本地工作区","Local workspace"},
            {"收起侧栏 (Ctrl+B)","Collapse sidebar (Ctrl+B)"},
            {"展开侧栏 (Ctrl+B)","Expand sidebar (Ctrl+B)"},
            {"去 GitHub 点星","Star on GitHub"},
            {"用浏览器打开 FileTidy 项目，可在右上角点击 Star","Open FileTidy in your browser. Click Star at the top right of the repository."},
            {"全部文件","All files"},
            {"删除文件","Delete files"},
            {"删除勾选的文件或当前选中的文件，确认后移入回收站","Move checked files, or the selected row, to the Recycle Bin after confirmation"},
            {"文件整理助手","FileTidy"},
            {"搜索文件名或扩展名","Search by name or extension"},
            {"搜索 (Ctrl+F)","Search (Ctrl+F)"},
            {"搜索文件","Search files"},
            {"清空搜索","Clear search"},
            {"选择排序方式","Choose sort order"},
            {"排序","Sort"},
            {"设置","Settings"},
            {"使用说明 (F1)","Help (F1)"},
            {"使用说明","Help"},
            {"重新扫描当前目录 (F5)","Rescan folders (F5)"},
            {"重新扫描","Rescan"},
            {"打开当前文件 (Enter)","Open the selected file (Enter)"},
            {"打开原文件","Open file"},
            {"查看当前文件的内容和保留建议 (Alt+P)","Preview the file and see what to keep (Alt+P)"},
            {"简介与建议","Preview & advice"},
            {"在资源管理器中显示","Show in File Explorer"},
            {"定位","Locate"},
            {"更改已勾选文件的归档目录","Change the destination for checked files"},
            {"调整分类","Category"},
            {"核对勾选项和移动目标","Review checked files and their destinations"},
            {"整理已选","Organize"},
            {"整理批次","Batch"},
            {"撤销此批次","Undo batch"},
            {"位置","Locations"},
            {"管理扫描文件夹","Manage scanned folders"},
            {"分类","Categories"},
            {"占用空间","Size"},
            {"文件列表","Files"},
            {"勾选当前列表 (Ctrl+A)","Check all files in this view (Ctrl+A)"},
            {"勾选当前列表","Check all files in this view"},
            {"加入或移出整理清单","Include or exclude this file"},
            {"关闭 (Esc)","Close (Esc)"},
            {"关闭简介","Close preview"},
            {"定位保留项","Locate the copy to keep"},
            {"文件内容","Contents"},
            {"在文件夹中显示","Show in folder"},
            {"原位置","Original location"},
            {"整理后的位置","Destination"},
            {"结果","Result"},
            {"没有整理记录","No history yet"},
            {"已过滤系统文件","System files excluded"},
            {"取消勾选","Uncheck all"},
            {"确定","OK"},
            {"取消","Cancel"},
            {"扫描目录","Folders"},
            {"分类规则","Rules"},
            {"语言与外观 / Language","Language and theme"},
            {"默认位置","Default folders"},
            {"全部启用","Enable all"},
            {"自定义目录","Custom folders"},
            {"选择文件夹…","Browse…"},
            {"添加","Add"},
            {"文件夹路径","Folder path"},
            {"也可以在这里粘贴文件夹路径","Or paste a folder path here"},
            {"只扫描每个目录的第一层，跳过系统文件和「已整理」目录。移除目录会停止扫描，文件保留原位。需要撤销时请先重新添加原目录。","Only the top level is scanned. System files and output folders are skipped. Removing a folder leaves its files in place. Add it back before undoing a move."},
            {"自定义分类规则","Custom rules"},
            {"新建规则","New rule"},
            {"按从上到下的顺序应用第一条匹配的规则。没有匹配时使用内置分类。","The first matching rule wins. If none match, built-in categories apply."},
            {"目前使用内置分类","Using built-in categories"},
            {"例如，把文件名含「讲义」的 PDF 归入「课程讲义」。","Try sending PDF files with “lecture” in their names to a folder called “Course notes”."},
            {"勾选或取消勾选即可启用或停用规则。更改规则不会移动已整理的文件。","Check a rule to enable it. Editing a rule leaves previously organized files in place."},
            {"规则名称（可选）","Rule name (optional)"},
            {"规则名称","Rule name"},
            {"扩展名（例如 pdf, docx）","Extensions (e.g. pdf, docx)"},
            {"扩展名","Extensions"},
            {"文件名包含","Filename contains"},
            {"至少填一项。两项都填时须同时满足，不区分大小写。","Enter one or both conditions. Both must match when specified. Case is ignored."},
            {"整理到","Destination"},
            {"文件夹名称（仅一级）","Folder name (one level only)"},
            {"文件夹名称","Folder name"},
            {"放弃编辑","Discard edit"},
            {"完成编辑","Done"},
            {"显示偏好","Display preferences"},
            {"界面语言","Language"},
            {"颜色模式","Theme"},
            {"保存后立即生效。跟随系统会在启动或保存设置时读取 Windows 的应用模式。","Changes take effect on save. System mode reads your Windows app theme on launch and when you save."},
            {"切换语言只改变界面，内置归档文件夹沿用中文名称，整理记录仍可撤销。","The interface language does not rename folders. Built-in paths keep their Chinese names and existing moves can still be undone."},
            {"保存设置","Save"},
            {"保存会重新扫描并清空勾选和手动分类，不会移动文件。","Saving rescans and clears checks and manual choices. No files are moved."},
            {"正在扫描","Scanning…"}
        };

        // Translate complete UI attributes only. Paths, bindings, identifiers and data stay untouched.
        static readonly Regex Literal=new Regex(
            @"(?<key>\b(?:Title|Text|Header|Content|ToolTip|AutomationProperties\.Name)\s*=\s*)(?<quote>[""'])(?<text>[^""'<>\r\n]+)\k<quote>",
            RegexOptions.CultureInvariant);
        internal static string Xaml(string input) {
            if(!En||string.IsNullOrEmpty(input))return input;
            return Literal.Replace(input,m=>{
                string translated;
                if(!Strings.TryGetValue(m.Groups["text"].Value,out translated))return m.Value;
                string q=m.Groups["quote"].Value;
                return m.Groups["key"].Value+q+SecurityElement.Escape(translated)+q;
            });
        }
    }
}
