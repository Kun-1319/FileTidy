// SPDX-License-Identifier: GPL-3.0-only
using System.Windows;
using System.Windows.Media;

namespace FileTidy {
    // Shared by the glass sidebar and the bottom lens. Only the dimensions of
    // the window affect the artwork. No desktop capture or network is needed.
    internal static class Backdrop {
        internal static Color Gray(int level,int opacity=255) {
            byte c=(byte)level;
            return Color.FromArgb((byte)opacity,c,c,c);
        }
        internal static SolidColorBrush Ink(int level,int opacity=255) {
            var b=new SolidColorBrush(Gray(level,opacity));b.Freeze();return b;
        }
        static Color Tint(int rgb,byte opacity=255) =>
            Color.FromArgb(opacity,(byte)(rgb>>16),(byte)(rgb>>8),(byte)rgb);
        internal static DrawingGroup Create(double w,double h,bool night) {
            var scene=new DrawingGroup();
            var frame=new Rect(0,0,w,h);
            double k=System.Math.Min(1.75,System.Math.Max(.72,h/752));
            using(var dc=scene.Open()) {
                var sky=new LinearGradientBrush { StartPoint=new Point(.04,0),EndPoint=new Point(.63,1) };
                sky.GradientStops.Add(new GradientStop(Tint(0x433269),0));
                sky.GradientStops.Add(new GradientStop(Tint(0x24183F),.41));
                sky.GradientStops.Add(new GradientStop(Tint(0x130D28),.79));
                sky.GradientStops.Add(new GradientStop(Tint(0x211437),1));
                dc.DrawRectangle(sky,null,frame);
                dc.PushClip(new RectangleGeometry(frame));
                // Large diffused light sources, plus discrete out-of-focus
                // highlights at the edges. Gradient stops are in sRGB.
                void Light(double x,double y,double r,int rgb,byte opacity,bool disc=false) {
                    var paint=new RadialGradientBrush();
                    void Stop(double position,double amplitude) {
                        paint.GradientStops.Add(new GradientStop(Tint(rgb,(byte)(opacity*amplitude)),position));
                    }
                    Stop(0,1);
                    if(disc) { Stop(.48,.95);Stop(.66,.81);Stop(.77,.46);Stop(.89,.09); }
                    else { Stop(.26,.78);Stop(.54,.36);Stop(.77,.093); }
                    Stop(1,0);
                    dc.DrawEllipse(paint,null,new Point(x,y),r*k,r*k);
                }
                Light(95,-14,425,0x9179FF,203);
                Light(228,h*.4,342,0x6046A8,126);
                Light(6,h*.65,260,0x49244F,158);
                Light(0,h*.85,224,0xCE675B,85);
                Light(w*.55,-80,388,0x512988,152);
                Light(w-30,8,268,0xE39B74,118);
                Light(w-35,h*.5,390,0x753F94,110);
                Light(w-180,h+80,395,0x795CCA,140);
                Light(w*.42,h,254,0x69388C,89);
                Light(-8,h*.07,124,0xF7B9C2,76,true);
                Light(125,h*.02,87,0xE5DBFF,45,true);
                Light(269,h*.23,97,0xBB96FA,58,true);
                Light(12,h*.38,55,0xEAC9FF,37,true);
                Light(6,h*.69,97,0xD297BA,60,true);
                Light(-14,h*.84,85,0xFFD189,75,true);
                Light(133,h*.89,108,0xA65E89,64,true);
                Light(198,h+55,147,0xB481F4,44,true);
                Light(w*.37,h+42,101,0xD682A7,49,true);
                Light(w*.59,h-62,143,0x9B65E7,57,true);
                Light(w*.74,h+11,68,0xF5C6CB,42,true);
                Light(w-116,h-36,122,0xD487C0,51,true);
                Light(w+2,h-133,92,0xFFB787,81,true);
                Light(w-32,2,119,0xFFD389,64,true);
                Light(w*.74,1,80,0xD9A8FF,47,true);
                Light(w*.42,-51,118,0xBE7BD1,57,true);
                if(night)dc.DrawRectangle(new SolidColorBrush(Tint(0x0B0621,44)),null,frame);
                dc.Pop();
            }
            scene.Freeze();return scene;
        }
    }
}
