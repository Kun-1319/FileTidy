// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Runtime.InteropServices.WindowsRuntime;
using Windows.Data.Pdf;
using Windows.Globalization;
using Windows.Media.Ocr;
using Windows.Storage;
using Windows.Storage.Streams;
using WImg=Windows.Graphics.Imaging;

namespace FileTidy {
    // Rendering and OCR use Windows components on the local machine. Preview data stays in memory.
    internal static class WinPreview {
        internal static async Task Fill(Brief b,FileStream file,bool pdf) {
            file.Position=0;
            using(var source=file.AsRandomAccessStream()) {
                if(pdf) {
                    var doc=await PdfDocument.LoadFromStreamAsync(source);
                    if(doc.PageCount==0) {b.Overview=L.T("此 PDF 没有可显示的页面。","This PDF has no pages to display.");return;}
                    b.Overview=L.T("PDF 文档，共 "+doc.PageCount+" 页。下面显示第一页。","PDF. Showing page 1 of "+doc.PageCount+".");
                    using(var page=doc.GetPage(0))
                    using(var buf=new InMemoryRandomAccessStream()) {
                        var size=page.Size;
                        if(!(size.Width>0&&size.Height>0))return;
                        double factor=1450.0/Math.Max(size.Width,size.Height);
                        var opts=new PdfPageRenderOptions{DestinationWidth=(uint)Math.Max(1,size.Width*factor),
                            DestinationHeight=(uint)Math.Max(1,size.Height*factor)};
                        await page.RenderToStreamAsync(buf,opts);
                        buf.Seek(0);
                        await Decode(b,buf,true);
                    }
                }else await Decode(b,source,false);
            }
        }
        static async Task Decode(Brief b,IRandomAccessStream source,bool pdf) {
            var decoder=await WImg.BitmapDecoder.CreateAsync(source);
            uint w=decoder.OrientedPixelWidth,h=decoder.OrientedPixelHeight;
            if(!pdf)b.Overview=w+" × "+h+L.T(" 像素的"+(w>h?"横向":w<h?"纵向":"方形")+"图片。"," pixels, "+(w>h?"landscape":w<h?"portrait":"square")+" image.");
            if(w==0||h==0||w*(ulong)h>60000000UL) {
                b.Overview+=L.T(" 图像尺寸超出预览限制。"," Image dimensions exceed the preview limit.");return;
            }
            double k=Math.Min(1,1450.0/Math.Max(w,h));
            var transform=new WImg.BitmapTransform { ScaledWidth=(uint)Math.Max(1,decoder.PixelWidth*k),
                ScaledHeight=(uint)Math.Max(1,decoder.PixelHeight*k),InterpolationMode=WImg.BitmapInterpolationMode.Fant };
            using(var image=await decoder.GetSoftwareBitmapAsync(WImg.BitmapPixelFormat.Bgra8,
                WImg.BitmapAlphaMode.Premultiplied,transform,WImg.ExifOrientationMode.RespectExifOrientation,
                WImg.ColorManagementMode.DoNotColorManage)) {
                int iw=image.PixelWidth,ih=image.PixelHeight;
                var pixels=new byte[iw*ih*4];image.CopyToBuffer(pixels.AsBuffer());
                var bmp=BitmapSource.Create(iw,ih,96,96,PixelFormats.Pbgra32,null,pixels,iw*4);
                bmp.Freeze();b.Preview=bmp;
                b.ExcerptLabel=pdf?L.T("首页文字识别","First-page OCR"):L.T("图片文字识别","Image OCR");
                try {
                    var lang=OcrEngine.AvailableRecognizerLanguages.FirstOrDefault(l=>l.LanguageTag.StartsWith("zh",StringComparison.OrdinalIgnoreCase));
                    var ocr=lang==null?OcrEngine.TryCreateFromUserProfileLanguages():OcrEngine.TryCreateFromLanguage(lang);
                    if(ocr==null) {b.Excerpt=L.T("当前系统没有可用的文字识别语言，请查看缩略图。","No OCR language is installed. See the thumbnail.");return;}
                    var recognized=await ocr.RecognizeAsync(image);
                    var s=string.Join("\n",recognized.Lines.Take(18).Select(x=>x.Text));
                    s=System.Text.RegularExpressions.Regex.Replace(s,@"(?<=[\u3400-\u9FFF])\x20+(?=[\u3400-\u9FFF])","");
                    b.Excerpt=string.IsNullOrWhiteSpace(s)?L.T("没有识别到清晰的文字，请查看图像。","No legible text detected. See the image."):Summary.Clean(s,630);
                    if(!string.IsNullOrWhiteSpace(s))b.Overview+=L.T(" 识别到的开头为「"+Summary.Line(s,55)+"」。"," Detected text begins with “"+Summary.Line(s,55)+"”.");
                }catch(Exception) {b.Excerpt=L.T("本机文字识别不可用，请查看缩略图。","Local OCR is unavailable. See the thumbnail.");}
            }
        }
        internal static async Task Metadata(Brief b,string path) {
            var file=await StorageFile.GetFileFromPathAsync(path);
            var ext=Path.GetExtension(path).ToLowerInvariant();
            if(".mp4 .mkv .avi .wmv .mov .webm .flv .m4v".Split(' ').Contains(ext)) {
                var p=await file.Properties.GetVideoPropertiesAsync();
                b.Overview=L.T("视频文件。","Video. ")+(p.Width>0?p.Width+" × "+p.Height+L.T(" 像素。"," pixels. "):"")+
                    (p.Duration.TotalSeconds>0?L.T("时长 ","Duration ")+p.Duration.ToString(@"hh\:mm\:ss")+L.T("。","."):"");
                b.Excerpt=Summary.Clean(p.Title,210);
            } else if(".mp3 .flac .wav .aac .ogg .opus .wma .m4a".Split(' ').Contains(ext)) {
                var p=await file.Properties.GetMusicPropertiesAsync();
                b.Overview=L.T("音频文件。","Audio. ")+(p.Duration.TotalSeconds>0?L.T("时长 ","Duration ")+p.Duration.ToString(@"hh\:mm\:ss")+L.T("。","."):"");
                b.Excerpt=Summary.Clean(string.Join("  ",new[]{p.Title,p.Artist,p.Album}.Where(t=>!string.IsNullOrWhiteSpace(t))),260);
            } else {
                var p=await file.Properties.GetDocumentPropertiesAsync();
                b.Overview=ext.TrimStart('.').ToUpperInvariant()+L.T(" 文档。此格式仅显示系统提供的文档属性。"," document. Only Windows file properties are available for this format.");
                b.Excerpt=Summary.Clean(string.Join("\n",new[]{p.Title,p.Comment}.Where(t=>!string.IsNullOrWhiteSpace(t))),300);
            }
            b.ExcerptLabel=L.T("文件属性","File properties");
            if(string.IsNullOrWhiteSpace(b.Excerpt))b.Excerpt=L.T("未找到可显示的标题或说明。可打开原文件核对内容。","No title or description is available. Open the file to check its contents.");
        }
    }
}
