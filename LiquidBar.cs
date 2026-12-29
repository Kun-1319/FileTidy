// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Diagnostics;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace FileTidy {
    // The bar has a crisp, translucent optical surface. We rasterize the underlying
    // drawing and glyphs once per size/theme change. Only the travelling ellipse is
    // resampled while the pointer moves. No screenshot of the desktop is involved.
    internal sealed class LiquidBar : FrameworkElement {
        const int Slots=5, Scale=2;
        const double Pad=6;
        readonly Grid host,screen;
        readonly string[] names;
        readonly bool dark;
        readonly Action<int> activate;
        readonly Stopwatch clock=Stopwatch.StartNew();
        readonly Geometry[] symbols;
        readonly Typeface face=new Typeface(new FontFamily("Segoe UI Variable Text, Segoe UI, Microsoft YaHei UI"),
            FontStyles.Normal,FontWeights.Medium,FontStretches.Normal);
        internal readonly LensMotion Motion=new LensMotion();
        double previousTime;
        TimeSpan lastFrame=TimeSpan.MinValue;
        bool subscribed,mouseDown,runSetup,inside;
        int active;
        TouchDevice finger;
        DrawingGroup faceLayer;
        byte[] iconCoverage;
        int[] ground,output;
        readonly Pen[] shadow=new Pen[4];
        int stride,rows,lw,lh;
        WriteableBitmap optic;
        internal double Position => Motion.X;
        internal bool Tracking=>inside||mouseDown||finger!=null;
        internal double RadiusX => Math.Min(Diameter*.5*Motion.WidthScale,Math.Min(Position,ActualWidth-Position)-2.4);
        internal double RadiusY => ThicknessY*.5*Motion.HeightScale;
        internal double SlotWidth => (ActualWidth-Pad*2)/Slots;
        internal double Center(int index)=>Pad+(index+.5)*SlotWidth;
        internal double Diameter => lw/(double)Scale;
        internal double ThicknessY => lh/(double)Scale;
        internal int SelectedIndex=>active;

        internal LiquidBar(Grid host,Grid screen,string[] names,Action<int> activate) {
            this.host=host;this.screen=screen;this.names=names;this.activate=activate;dark=Theme.Dark;
            IsHitTestVisible=false;
            // Cache the fixed brushes, pens and icon strokes for the whole window lifetime.
            for(int i=0;i<shadow.Length;i++) {
                shadow[i]=new Pen(Backdrop.Ink(0,16-i*2),1.25);
                shadow[i].Freeze();
            }
            symbols=new[]{
                Geometry.Parse("M2.3,7.5 V6 Q2.3,4.2 4.3,4.2 H9.2 L12.1,7 H19.4 Q21.7,7 21.7,9 V18.3 Q21.7,20.3 19.7,20.3 H4.3 Q2.3,20.3 2.3,18.3 Z M2.5,9.8 H21.3"),
                Geometry.Parse("M9.5,7.5 H18.9 Q21,7.5 21,9.6 V19 Q21,21 19,21 H9.5 Q7.4,21 7.4,19 V9.6 Q7.4,7.5 9.5,7.5 Z M4.3,16.3 Q2.8,15.9 2.8,14.2 V5 Q2.8,2.8 5,2.8 H14.4 Q16.1,2.8 16.6,4.5"),
                Geometry.Parse("M3,13 L5.5,5.5 Q5.9,4 7.4,4 H16.6 Q18.1,4 18.5,5.5 L21,13 M5,12 H19 Q21.5,12 21.5,14.5 V17 Q21.5,19.5 19,19.5 H5 Q2.5,19.5 2.5,17 V14.5 Q2.5,12 5,12 Z M16.1,15.8 H16.3 M18.7,15.8 H18.9"),
                Geometry.Parse("M21,12 A9,9 0 1 1 3,12 A9,9 0 1 1 21,12 Z M12,6.7 V12.3 L15.3,14.4"),
                Geometry.Parse("M3.3,4.4 V9.3 H8 M3.6,9.1 A8.9,8.9 0 1 1 3.6,15 M12,7.5 V12.1 L15.7,14.1")
            };
            foreach(var g in symbols)g.Freeze();
            host.Children.Insert(0,this);
            screen.SizeChanged+=(s,e)=>QueueSetup();
            host.SizeChanged+=(s,e)=>QueueSetup();
            Loaded+=(s,e)=>QueueSetup();
            Unloaded+=(s,e)=>{Cancel();Stop();};
            host.IsEnabledChanged+=(s,e)=>{if(!host.IsEnabled)Cancel();};
            host.PreviewMouseMove+=(s,e)=>{
                if(e.StylusDevice!=null||finger!=null||!host.IsEnabled)return;
                var p=e.GetPosition(host);Track(p.X,p.Y,mouseDown);};
            host.PreviewMouseLeftButtonDown+=(s,e)=>{
                if(e.StylusDevice!=null||finger!=null||!host.IsEnabled)return;
                e.Handled=true;mouseDown=true;Mouse.Capture(host,CaptureMode.SubTree);
                var p=e.GetPosition(host);Track(p.X,p.Y,true);};
            host.PreviewMouseLeftButtonUp+=(s,e)=>{
                if(!mouseDown||e.StylusDevice!=null)return;
                e.Handled=true;var p=e.GetPosition(host);mouseDown=false;
                if(Mouse.Captured==host)Mouse.Capture(null);
                Release(p.X,p.Y);};
            host.LostMouseCapture+=(s,e)=>{if(mouseDown&&Mouse.Captured!=host)Cancel();};
            host.MouseLeave+=(s,e)=>{if(!mouseDown&&finger==null)Cancel();};
            host.PreviewTouchDown+=(s,e)=>{
                e.Handled=true;if(finger!=null||mouseDown||!host.IsEnabled)return;
                if(!e.TouchDevice.Capture(host))return;
                finger=e.TouchDevice;var p=e.GetTouchPoint(host).Position;Track(p.X,p.Y,true);};
            host.PreviewTouchMove+=(s,e)=>{
                e.Handled=true;if(e.TouchDevice!=finger)return;
                var p=e.GetTouchPoint(host).Position;Track(p.X,p.Y,true);};
            host.PreviewTouchUp+=(s,e)=>{
                e.Handled=true;if(e.TouchDevice!=finger)return;
                var p=e.GetTouchPoint(host).Position;finger=null;e.TouchDevice.Capture(null);
                Release(p.X,p.Y);};
            host.LostTouchCapture+=(s,e)=>{if(finger==e.TouchDevice)Cancel();};
            host.PreviewKeyDown+=(s,e)=>{if(e.Key==Key.Escape){Cancel();e.Handled=true;}};
            host.GotKeyboardFocus+=(s,e)=>InvalidateVisual();
            host.LostKeyboardFocus+=(s,e)=>InvalidateVisual();
        }
        void QueueSetup() {
            if(runSetup)return;
            runSetup=true;
            Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded,new Action(()=>{
                runSetup=false;
                if(ActualWidth<60||ActualHeight<20||screen.ActualWidth<60)return;
                Build();
            }));
        }
        static double Limit(double x,double min,double max)=>x<min?min:(x>max?max:x);
        internal void SetPage(int index) {
            active=index;
            if(finger==null&&!mouseDown)Rest();
            if(!IsLoaded){Snap();}else Animate();
        }
        internal void Track(double px,double py,bool held) {
            if(!host.IsEnabled||SlotWidth<=0)return;
            inside=true;
            double aim=Limit(.78*px/ActualWidth+.22*py/ActualHeight,0,1);
            Motion.Target(px,held?1:.32,aim,true);
            Animate();
        }
        internal void Release(double px,double py) {
            if(!host.IsEnabled||px<0||px>ActualWidth||py<0||py>ActualHeight) {Cancel();return;}
            int index=(int)Limit(Math.Floor((px-Pad)/SlotWidth),0,Slots-1);
            inside=false;
            if(index!=active)activate(index);
            Rest();Animate();
        }
        internal void Cancel() {
            inside=false;mouseDown=false;
            if(Mouse.Captured==host)Mouse.Capture(null);
            var t=finger;finger=null;if(t!=null&&t.Captured==host)t.Capture(null);
            Rest();Animate();
        }
        void Rest() {
            Motion.Target(Center(active),0,(active+.5)/Slots,false);
        }
        void Animate() {
            if(!IsLoaded||!SystemParameters.ClientAreaAnimation){Snap();return;}
            if(subscribed)return;
            lastFrame=TimeSpan.MinValue;
            previousTime=clock.Elapsed.TotalSeconds;
            subscribed=true;CompositionTarget.Rendering+=Tick;
        }
        void Stop() {
            if(!subscribed)return;
            CompositionTarget.Rendering-=Tick;subscribed=false;
        }
        void Tick(object sender,EventArgs e) {
            // Rendering may be raised more than once for a single presentation.
            if(e is RenderingEventArgs frame) {
                if(lastFrame==frame.RenderingTime)return;
                lastFrame=frame.RenderingTime;
            }
            double now=clock.Elapsed.TotalSeconds;
            Advance(now-previousTime);previousTime=now;
        }
        internal void Advance(double seconds) {
            if(Motion.Step(seconds))Stop();
            Project();InvalidateVisual();
        }
        internal void Snap() {
            Stop();Motion.Snap();Project();InvalidateVisual();
        }

        static Brush Reflection(int color,int a,int b) {
            var brush=new LinearGradientBrush(Backdrop.Gray(color,a),Backdrop.Gray(color,b),90);
            brush.Freeze();return brush;
        }
        void DrawCapsule(DrawingContext dc) {
            double w=ActualWidth,h=ActualHeight;
            var size=new Rect(.8,.8,w-1.6,h-1.6);
            for(int i=8;i>=1;i--) {
                var edge=new Rect(.8,1.8+i*.48,w-1.6,h-1.6);edge.Inflate(i*.56,i*.51);
                dc.DrawRoundedRectangle(null,new Pen(Backdrop.Ink(0,11),1.6),edge,h*.5,h*.5);
            }
            // Both workspaces share the same dark wallpaper below the file surface.
            dc.DrawRoundedRectangle(Reflection(0,26,51),new Pen(Backdrop.Ink(0,54),1.4),size,h*.5,h*.5);
            size.Inflate(-.7,-.7);
            dc.DrawRoundedRectangle(Reflection(255,24,5),new Pen(Reflection(255,141,56),1.2),size,h*.5,h*.5);
            var rim=new Rect(3,3,w-6,h-6);
            dc.DrawRoundedRectangle(null,new Pen(Reflection(255,15,4),1.1),rim,h*.5,h*.5);
            DrawLabels(dc,false);
        }
        void DrawLabels(DrawingContext dc,bool iconsOnly) {
            double h=ActualHeight;
            var fg=Backdrop.Ink(255);
            var pen=new Pen(fg,1.7) {StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round,LineJoin=PenLineJoin.Round};
            pen.Freeze();
            for(int i=0;i<Slots;i++) {
                double mid=Center(i);
                double y=h*.5-23;
                dc.PushTransform(new TranslateTransform(mid-12,y));
                dc.DrawGeometry(null,pen,symbols[i]);dc.Pop();
                if(iconsOnly)continue;
                var ft=new FormattedText(names[i],CultureInfo.CurrentUICulture,FlowDirection.LeftToRight,
                    face,L.En?12.1:12.5,fg,Scale);
                ft.TextAlignment=TextAlignment.Center;ft.MaxTextWidth=SlotWidth-5;
                ft.MaxLineCount=1;ft.Trimming=TextTrimming.CharacterEllipsis;
                dc.DrawText(ft,new Point(mid-ft.MaxTextWidth/2,y+26));
            }
        }

        void Build() {
            var drawing=Backdrop.Create(screen.ActualWidth,screen.ActualHeight,dark);
            var bg=new DrawingBrush(drawing){Stretch=Stretch.Fill};
            bg.Freeze();screen.Background=bg;
            var pos=TranslatePoint(new Point(),screen);
            faceLayer=new DrawingGroup();
            using(var dc=faceLayer.Open())DrawCapsule(dc);
            faceLayer.Freeze();
            var visual=new DrawingVisual();
            RenderOptions.SetEdgeMode(visual,EdgeMode.Unspecified);
            TextOptions.SetTextRenderingMode(visual,TextRenderingMode.Grayscale);
            TextOptions.SetTextFormattingMode(visual,TextFormattingMode.Ideal);
            using(var dc=visual.RenderOpen()) {
                dc.PushTransform(new ScaleTransform(Scale,Scale));
                dc.PushTransform(new TranslateTransform(-pos.X,-pos.Y));
                dc.DrawDrawing(drawing);dc.Pop();dc.DrawDrawing(faceLayer);dc.Pop();
            }
            stride=(int)Math.Ceiling(ActualWidth*Scale);rows=(int)Math.Ceiling(ActualHeight*Scale);
            var surface=new RenderTargetBitmap(stride,rows,96,96,PixelFormats.Pbgra32);
            surface.Render(visual);
            // Keep all three channels of the opaque artwork. The old single-byte
            // field would turn blue or purple wallpaper gray inside the lens.
            ground=new int[stride*rows];surface.CopyPixels(ground,stride*4,0);
            // A second, transparent layer records only the icon strokes. The
            // background, text and glass never contribute to chromatic separation.
            using(var dc=visual.RenderOpen()) {
                dc.PushTransform(new ScaleTransform(Scale,Scale));
                DrawLabels(dc,true);dc.Pop();
            }
            var pixels=new int[ground.Length];
            surface.Clear();surface.Render(visual);surface.CopyPixels(pixels,stride*4,0);
            iconCoverage=new byte[pixels.Length];
            for(int i=0;i<pixels.Length;i++)iconCoverage[i]=(byte)((uint)pixels[i]>>24);
            lw=(int)Math.Floor(SlotWidth*Scale);
            lh=(int)Math.Floor((ActualHeight-10)*Scale);
            output=new int[lw*lh];
            optic=new WriteableBitmap(lw,lh,96,96,PixelFormats.Pbgra32,null);
            Field();
            if(!Tracking||Motion.X<=0) Motion.Configure(Center(0),Center(Slots-1),Center(active),(active+.5)/Slots);
            Snap();
        }

        // The static part of inverse ray tracing is evaluated only at layout time.
        // X and Y are texel coordinates relative to the lens center.
        struct Sample {
            public float X,Y,DX,DY,U,V,NX,NY;
            public float Occlusion,Alpha,Edge,Glint;
        }
        Sample[] samples;
        static double Band(double offset,double width) {
            double z=offset/width;return Math.Exp(-z*z);
        }
        static double Refraction(double angle,double index) =>
            Math.Tan(angle-Math.Asin(Math.Sin(angle)/index));
        void Field() {
            samples=new Sample[lw*lh];
            double rx=lw*.5,ry=lh*.5;
            for(int j=0;j<lh;j++)for(int i=0;i<lw;i++) {
                double dx=i+.5-rx,dy=j+.5-ry,u=dx/rx,v=dy/ry,r=Math.Sqrt(u*u+v*v);
                if(r>=1)continue;
                // The gradient of the ellipse gives its normal. Keep the polished
                // lip the same thickness along both long and short axes.
                double nx=u/rx,ny=v/ry,len=Math.Max(.000001,Math.Sqrt(nx*nx+ny*ny));
                nx/=len;ny/=len;
                double edge=(1-r)*r/(len*Scale);
                if(r<.5)edge=ry/Scale*(1-r);
                double ratio=.89+.053*r*r+.057*Band(edge,2.0);
                double angle=1.19*Band(edge-3.05,2.04);
                // Snell's law for a curved bevel over a nearly flat back surface.
                // At the return of the bevel the sample order reverses briefly.
                double thickness=6.7*Scale;
                double shift=thickness*Refraction(angle,1.503);
                // A soft contact shadow and two localized reflections reveal
                // the bevel. Their contrast comes from the image under the lens.
                samples[j*lw+i]=new Sample {
                    X=(float)(dx*ratio-nx*shift),Y=(float)(dy*ratio-ny*shift),
                    DX=(float)dx,DY=(float)dy,U=(float)u,V=(float)v,
                    NX=(float)nx,NY=(float)ny,
                    Alpha=(float)Limit(edge*Scale+.07,0,1),
                    Occlusion=(float)Band(edge-2.65,1.95),
                    Edge=(float)Band(edge-.78,.69),
                    Glint=(float)Band(edge-1.53,1.36)
                };
            }
        }
        static int ByteValue(double value)=>value<0?0:value>255?255:(int)(value+.5);
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
        double At(byte[] plane,double fx,double fy) {
            if(fx<0)fx=0;else if(fx>=stride-1)fx=stride-1.001;
            if(fy<0)fy=0;else if(fy>=rows-1)fy=rows-1.001;
            int i=(int)fx,j=(int)fy,p=j*stride+i;
            double dx=fx-i,dy=fy-j;
            double top=plane[p]+(plane[p+1]-plane[p])*dx;
            p+=stride;
            double low=plane[p]+(plane[p+1]-plane[p])*dx;
            return top+(low-top)*dy;
        }
        // All channels of the glass use the same bilinear footprint, including at
        // the bevel. Dispersion is added separately from the icon mask below.
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
        void SampleColor(double x,double y,out double red,out double green,out double blue) {
            if(x<0)x=0;else if(x>=stride-1)x=stride-1.001;
            if(y<0)y=0;else if(y>=rows-1)y=rows-1.001;
            int i=(int)x,j=(int)y,p=j*stride+i;
            int a=ground[p],b=ground[p+1],c=ground[p+stride],d=ground[p+stride+1];
            double u=x-i,v=y-j,wa=(1-u)*(1-v),wb=u*(1-v),wc=(1-u)*v,wd=u*v;
            red=((a>>16)&255)*wa+((b>>16)&255)*wb+((c>>16)&255)*wc+((d>>16)&255)*wd;
            green=((a>>8)&255)*wa+((b>>8)&255)*wb+((c>>8)&255)*wc+((d>>8)&255)*wd;
            blue=(a&255)*wa+(b&255)*wb+(c&255)*wc+(d&255)*wd;
        }
        internal void Project(bool dispersion=true) {
            if(optic==null||samples==null)return;
            double mid=Position*Scale-.5,cy=ActualHeight*Scale*.5-.5;
            double force=Motion.Pressure,flow=Motion.Direction,strain=Motion.Stretch;
            double sx=2*RadiusX/Diameter,sy=2*RadiusY/ThicknessY;
            double push=.032*force,ca=Math.Cos(Motion.Phase),sa=Math.Sin(Motion.Phase);
            double reflectivity=.41+.12*force+.13*strain;
            double separation=Scale*(.39+.09*strain);
            for(int i=0;i<output.Length;i++) {
                ref Sample s=ref samples[i];
                if(s.Alpha==0)continue;
                // Perspective shifts the focal plane towards the leading edge.
                // The view through the center preserves the wallpaper color.
                double perspective=1/(1+.036*flow*s.U);
                double px=mid+((s.X-push*s.DX)*sx+flow*s.V*1.65)*perspective;
                double py=cy+(s.Y-push*s.DY)*sy*perspective;
                SampleColor(px,py,out double red,out double green,out double blue);
                if(s.Occlusion>.0001||s.Edge>.0001) {
                    double h=ca*s.NX+sa*s.NY;
                    double beam=h*h;beam*=beam;beam*=beam;
                    double facing=.5-.5*s.NY;
                    double shade=s.Occlusion*(.075+.085*(1-facing)+.026*flow*s.NX);
                    double spec=s.Edge*(.11+.36*facing+.22*beam)+
                        s.Glint*reflectivity*beam*(.86+.14*h);
                    double transmission=(1-shade)*(1-spec),highlight=255*spec;
                    red=red*transmission+highlight;
                    green=green*transmission+highlight;
                    blue=blue*transmission+highlight;
                }
                int alpha=(int)(255*s.Alpha+.5);
                double contact=.70*s.Edge+.30*s.Glint;
                if(dispersion&&contact>.024&&s.V<.05) {
                    // Only a change in icon coverage across this refracted ray
                    // can split its channels. A uniform field stays neutral.
                    double dx=s.NX*separation,dy=s.NY*separation;
                    // At the point of entry the incident ray still coincides
                    // with the original stroke. The displaced image alone
                    // cannot trigger a fringe before physical contact.
                    double ix=mid+s.DX*sx,iy=cy+s.DY*sy;
                    double ink=At(iconCoverage,ix,iy);
                    double redInk=At(iconCoverage,ix+dx,iy+dy);
                    double blueInk=At(iconCoverage,ix-dx,iy-dy);
                    double gain=.13*contact;
                    red+=gain*(redInk-ink);
                    blue+=gain*(blueInk-ink);
                }
                int r=(ByteValue(red)*alpha+127)/255;
                int g=(ByteValue(green)*alpha+127)/255;
                int b=(ByteValue(blue)*alpha+127)/255;
                output[i]=(alpha<<24)|(r<<16)|(g<<8)|b;
            }
            optic.WritePixels(new Int32Rect(0,0,lw,lh),output,lw*4,0);
        }
        protected override void OnRender(DrawingContext dc) {
            if(faceLayer==null||optic==null)return;
            dc.DrawDrawing(faceLayer);
            double rx=RadiusX,ry=RadiusY,yy=ActualHeight*.5;
            for(int i=shadow.Length;i>0;--i)
                dc.DrawEllipse(null,shadow[i-1],new Point(Position-Motion.Direction*.7,yy+i*.37),rx+i*.55,ry+i*.44);
            dc.DrawImage(optic,new Rect(Position-rx,yy-ry,2*rx,2*ry));
            if(host.IsKeyboardFocusWithin&&Keyboard.FocusedElement is RadioButton rb&&KeyboardNavigation.GetIsTabStop(rb))
                dc.DrawEllipse(null,new Pen(Backdrop.Ink(249,190),1.35),new Point(Center(active),yy),Diameter/2+2,ThicknessY/2+2);
        }
    }
}
