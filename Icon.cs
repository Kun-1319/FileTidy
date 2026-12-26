// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Xml.Linq;

// Builds the standard Windows icon sizes from the bundled paths and gradients.
// FileTidy.svg uses a 128-unit viewBox. No external SVG renderer is required.
internal static class IconMaker {
    static SolidColorBrush Ink(string hex) => new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
    static string Key(XElement e,string key)=>(string)e.Attribute(key);
    static double Num(XElement e,string key)=>double.Parse(Key(e,key),CultureInfo.InvariantCulture);
    static DrawingGroup Read(string file) {
        var drawings=new DrawingGroup();
        var root=XElement.Load(file);
        XNamespace ns=root.Name.Namespace;
        var defs=new Dictionary<string,Brush>();
        foreach(var e in root.Descendants(ns+"linearGradient")) {
            var g=new LinearGradientBrush{StartPoint=new Point(),EndPoint=new Point(Num(e,"x2"),Num(e,"y2"))};
            foreach(var stop in e.Elements())g.GradientStops.Add(new GradientStop(Ink(Key(stop,"stop-color")).Color,Num(stop,"offset")));
            defs["url(#"+Key(e,"id")+")"]=g;
        }
        Brush Paint(string a)=>a==null||a=="none"?null:defs.ContainsKey(a)?defs[a]:Ink(a);
        using(var dc=drawings.Open())foreach(var e in root.Elements(ns+"path")) {
            var stroke=Paint(Key(e,"stroke"));
            Pen pen=stroke==null?null:new Pen(stroke,Num(e,"stroke-width")){StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round,LineJoin=PenLineJoin.Round};
            dc.DrawGeometry(Paint(Key(e,"fill")),pen,Geometry.Parse(Key(e,"d")));
        }
        drawings.Freeze();return drawings;
    }
    static BitmapSource Raster(DrawingGroup mark,int size) {
        int factor=size>128?4:8,w=size*factor;
        var v=new DrawingVisual();
        using(var dc=v.RenderOpen()) {dc.PushTransform(new ScaleTransform(w/128.0,w/128.0));dc.DrawDrawing(mark);dc.Pop();}
        var frame=new RenderTargetBitmap(w,w,96,96,PixelFormats.Pbgra32);frame.Render(v);
        byte[] sub=new byte[w*w*4],pixels=new byte[size*size*4];frame.CopyPixels(sub,w*4,0);
        for(int y=0;y<size;y++)for(int x=0;x<size;x++)for(int c=0;c<4;c++) {
            int sum=0;
            for(int j=0;j<factor;j++)for(int i=0;i<factor;i++)sum+=sub[((y*factor+j)*w+x*factor+i)*4+c];
            pixels[(y*size+x)*4+c]=(byte)((sum+factor*factor/2)/(factor*factor));
        }
        var result=BitmapSource.Create(size,size,96,96,PixelFormats.Pbgra32,null,pixels,size*4);result.Freeze();
        return result;
    }
    static byte[] Png(BitmapSource data) {
        using(var m=new MemoryStream()) {
            var writer=new PngBitmapEncoder();writer.Frames.Add(BitmapFrame.Create(data));writer.Save(m);return m.ToArray();
        }
    }
    static void Icon(string name,DrawingGroup mark) {
        int[] sizes={16,20,24,28,32,36,40,48,56,64,72,80,96,128,192,256};
        var data=sizes.Select(s=>Png(Raster(mark,s))).ToArray();
        using(var w=new BinaryWriter(File.Create(name+".ico"))) {
            w.Write((short)0);w.Write((short)1);w.Write((short)sizes.Length);
            int offset=6+sizes.Length*16;
            for(int i=0;i<sizes.Length;i++){
                w.Write((byte)(sizes[i]&255));w.Write((byte)(sizes[i]&255));
                w.Write((short)0);w.Write((short)1);w.Write((short)32);
                w.Write(data[i].Length);w.Write(offset);offset+=data[i].Length;
            }
            foreach(var bytes in data)w.Write(bytes);
        }
        using(var f=File.OpenRead(name+".ico")) {
            var ico=new IconBitmapDecoder(f,BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.OnLoad);
            if(!sizes.SequenceEqual(ico.Frames.Select(a=>a.PixelWidth)))throw new InvalidDataException(name);
        }
    }
    [STAThread]
    static void Main() {
        Icon("folder",Read("FileTidy.svg"));
    }
}
