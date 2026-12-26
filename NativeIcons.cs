// SPDX-License-Identifier: GPL-3.0-only
using System.Collections.Concurrent;
using System.Windows;
using System.Windows.Media;

namespace FileTidy {
    // Vector originals in a 24-unit square. The icon pipeline never reads the file or its thumbnail.
    internal static class NativeIcons {
        enum Symbol {
            File, Folder, Document, Image, Archive, Pdf, Video, Audio, Code, Package,
            Spreadsheet, Presentation, Book, Markdown, Diagram, Disc
        }
        static readonly ConcurrentDictionary<int,ImageSource> Cache=new ConcurrentDictionary<int,ImageSource>();

        internal static ImageSource FileType(string extension,bool large=false) {
            return Get(Classify((extension??"").Trim().TrimStart('.').ToLowerInvariant()),large);
        }
        internal static ImageSource Folder(bool large=false) {return Get(Symbol.Folder,large);}

        static Symbol Classify(string ext) {
            switch(ext) {
                case "bmp":case "jpg":case "jpeg":case "jpe":case "jfif":case "png":case "webp":
                case "avif":case "heif":case "heic":case "gif":case "svg":case "tif":case "tiff":
                    return Symbol.Image;
                case "zip":case "7z":case "rar":case "tar":case "gz":case "tgz":case "xz":
                case "zst":case "bz2":case "cab":case "bz":case "zipx": return Symbol.Archive;
                case "pdf":return Symbol.Pdf;
                case "mp4":case "avi":case "mov":case "webm":case "mkv":case "m4v":case "wmv":
                case "mpg":case "mpeg":case "flv":return Symbol.Video;
                case "mp3":case "aac":case "m4a":case "wma":case "ogg":case "opus":case "wav":
                case "flac":case "aiff":case "alac":return Symbol.Audio;
                case "exe":case "msi":case "msix":case "msixbundle":case "appx":case "appxbundle":
                case "apk":case "dmg":case "deb":case "rpm":case "pkg":return Symbol.Package;
                case "iso":case "img":return Symbol.Disc;
                case "c":case "cs":case "cpp":case "h":case "hpp":case "py":case "js":case "ts":
                case "html":case "css":case "java":case "xml":case "json":case "rs":case "go":return Symbol.Code;
                case "xls":case "xlsx":case "ods":case "csv":case "et":case "numbers":return Symbol.Spreadsheet;
                case "ppt":case "pptx":case "odp":case "dps":case "key":return Symbol.Presentation;
                case "epub":case "mobi":case "chm":case "azw3":return Symbol.Book;
                case "xmind":return Symbol.Diagram;
                case "md":case "markdown":return Symbol.Markdown;
                case "doc":case "docx":case "rtf":case "txt":case "odt":case "wps":case "pages":return Symbol.Document;
                default:return Symbol.File;
            }
        }

        static ImageSource Get(Symbol symbol,bool large) {
            // Use a single snapshot for both the lookup key and the drawing.
            bool dark=Theme.Dark;
            int key=((int)symbol<<2)|(dark?2:0)|(large?1:0);
            ImageSource found;
            if(Cache.TryGetValue(key,out found))return found;
            return Cache.GetOrAdd(key,Draw(symbol,large,dark));
        }

        const string Sheet="M6.5,2 H14.3 L20,7.7 V19.5 Q20,22 17.5,22 H6.5 Q4,22 4,19.5 V4.5 Q4,2 6.5,2 Z";
        const string Fold="M14,2.5 V6.4 Q14,8 15.6,8 H19.5";
        const string Frame="M5,3.5 H19 Q22,3.5 22,6.5 V17.5 Q22,20.5 19,20.5 H5 Q2,20.5 2,17.5 V6.5 Q2,3.5 5,3.5 Z";
        static ImageSource Draw(Symbol symbol,bool large,bool dark) {
            var tone=dark?(byte)237:(byte)50;
            var ink=new SolidColorBrush(Color.FromRgb(tone,tone,tone));
            var stroke=new Pen(ink,large?1.45:1.7){StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round,LineJoin=PenLineJoin.Round};
            var drawing=new DrawingGroup();
            using(var c=drawing.Open()) {
                c.DrawRectangle(Brushes.Transparent,null,new Rect(0,0,24,24));
                void Line(string path) { c.DrawGeometry(null,stroke,Geometry.Parse(path)); }
                void Solid(string path) { c.DrawGeometry(ink,null,Geometry.Parse(path)); }
                void Dot(double x,double y,double radius) { c.DrawEllipse(ink,null,new Point(x,y),radius,radius); }
                switch(symbol) {
                    case Symbol.Folder:
                        Line("M2,6.2 Q2,4 4.4,4 H8.2 Q9.4,4 10.2,4.9 L12.2,7 H19.7 Q22,7 22,9.3 V17.7 Q22,20 19.7,20 H4.3 Q2,20 2,17.7 Z M2.4,10 H21.5");
                        break;
                    case Symbol.Image:
                        Line(Frame);
                        Dot(7.4,8.8,1.65);
                        Line("M2.6,17.3 L7.1,13 Q8,12.2 8.9,13 L11.3,15.2 L16.1,10 Q17,9 18,10 L21.7,13.7");
                        break;
                    case Symbol.Archive:
                        Line("M6,2.5 H18 Q20.5,2.5 20.5,5 V19 Q20.5,21.5 18,21.5 H6 Q3.5,21.5 3.5,19 V5 Q3.5,2.5 6,2.5 Z");
                        Solid("M9,3 H12 V5 H9 Z M12,5 H15 V7 H12 Z M9,7 H12 V9 H9 Z M12,9 H15 V11 H12 Z M9,11 H12 V13 H9 Z");
                        Line("M10.3,13.4 H13.7 L14.5,17 Q14.8,18.3 13.5,18.3 H10.5 Q9.2,18.3 9.5,17 Z");
                        break;
                    case Symbol.Pdf:
                        // Custom letter paths keep the PDF inscription independent of installed fonts.
                        Line("M4,10 V4.3 Q4,2 6.3,2 H14.5 L20,7.5 V10 "+Fold);
                        Line("M2.5,21 V13.5 H4.7 C8.1,13.5 8.1,18.1 4.7,18.1 H2.5 M10,13.5 H11.5 C15.9,13.5 15.9,21 11.5,21 H10 Z M17.8,21 V13.5 H22 M17.8,17.3 H21");
                        break;
                    case Symbol.Video:
                        Line(Frame);
                        Solid("M9.5,8.2 Q9.5,7.2 10.4,7.8 L16.4,11.5 Q17.2,12 16.4,12.5 L10.4,16.2 Q9.5,16.8 9.5,15.8 Z");
                        break;
                    case Symbol.Audio:
                        Line("M8.5,18 V5.6 L20,3.1 V15.5 M8.5,9.6 L20,7.1");
                        c.DrawEllipse(ink,null,new Point(5.8,18.4),3.5,2.8);
                        c.DrawEllipse(ink,null,new Point(17.3,15.9),3.5,2.8);
                        break;
                    case Symbol.Code:
                        Line("M7,6.8 L1.9,12 7,17.2 M17,6.8 L22.1,12 17,17.2 M14.35,3.9 L9.65,20.1");
                        break;
                    case Symbol.Package:
                        Line("M12,2 L21.2,6.9 V17 L12,22 2.8,17 V6.9 Z M3,7 L12,12 21,7 M12,12 V21.6 M7.3,4.6 L16.6,9.45 V13.1");
                        break;
                    case Symbol.Spreadsheet:
                        Line(Frame);
                        Line("M2.5,9 H21.5 M2.5,14.7 H21.5 M8.5,9 V20 M15.3,9 V20");
                        break;
                    case Symbol.Presentation:
                        Line("M2,3.5 H22 M4,4 V15.5 H20 V4 M12,15.5 V18 L7.5,21.5 M12,18 L16.5,21.5 M7,12 L10.5,8.5 13,11 16.7,7.3");
                        break;
                    case Symbol.Book:
                        Line("M12,6 C9,4 5.8,3.8 2,4.5 V19 C6,18.3 9.2,18.5 12,20.3 C14.8,18.5 18,18.3 22,19 V4.5 C18.2,3.8 15,4 12,6 Z M12,6 V20");
                        break;
                    case Symbol.Markdown:
                        Line(Frame);
                        Line("M5.5,15.7 V8.3 L8.7,12.7 11.9,8.3 V15.7 M17,8.3 V15.6 M14.7,13.1 L17,15.7 19.3,13.1");
                        break;
                    case Symbol.Diagram:
                        Line("M4,12 H11 V5 H20 M11,12 V19 H20");
                        Dot(4,12,2.7);Dot(19.5,5,2.6);Dot(19.5,19,2.6);
                        break;
                    case Symbol.Disc:
                        c.DrawEllipse(null,stroke,new Point(12,12),9.7,9.7);
                        c.DrawEllipse(null,stroke,new Point(12,12),2.6,2.6);
                        Line("M5.9,11 Q6.8,7 10.7,6");
                        break;
                    case Symbol.Document:
                        Line(Sheet+" "+Fold);
                        Line("M7.8,11.4 H16.2 M7.8,14.8 H16.2 M7.8,18.2 H13");
                        break;
                    default:
                        Line(Sheet+" "+Fold);
                        break;
                }
            }
            var image=new DrawingImage(drawing);
            image.Freeze();
            return image;
        }
    }
}
