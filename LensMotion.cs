// SPDX-License-Identifier: GPL-3.0-only
using System;

namespace FileTidy {
    // Positions are DIPs, all times are in seconds. Each spring uses the closed
    // form of the damped oscillator. There is no tick count or fixed refresh rate.
    internal sealed class LensMotion {
        struct Spring {
            internal double Value, Rate;
            internal void Reset(double value) {Value=value;Rate=0;}
            internal void Step(double target,double omega,double damping,double seconds) {
                double delta=Value-target, alpha=omega*damping;
                double beta=omega*Math.Sqrt(1-damping*damping);
                double envelope=Math.Exp(-alpha*seconds);
                double c=envelope*Math.Cos(beta*seconds), s=envelope*Math.Sin(beta*seconds)/beta;
                Value=target+delta*c+(Rate+alpha*delta)*s;
                Rate=Rate*c-(alpha*Rate+omega*omega*delta)*s;
            }
            internal bool Quiet(double target,double epsilon) =>
                Math.Abs(Value-target)<epsilon&&Math.Abs(Rate)<24*epsilon;
        }
        Spring center,shape,slope,pressure,light;
        double left,right,destination,force,aim;
        bool following;
        internal double X=>center.Value;
        internal double Velocity=>center.Rate;
        internal double Pressure=>pressure.Value;
        internal double Direction=>slope.Value;
        internal double Stretch=>shape.Value;
        internal double Light=>light.Value;
        internal double WidthScale=>1+Stretch*.093+Pressure*.017;
        internal double HeightScale=>1-Stretch*.052+Pressure*.026;
        internal double Phase=>Light*4.15-1.16+Direction*.83;
        internal void Configure(double first,double last,double initial,double focus) {
            left=first;right=last;
            Target(initial,0,focus,false);Snap();
        }
        internal void Target(double x,double weight,double focus,bool tracking) {
            destination=Math.Min(right,Math.Max(left,x));
            if(following&&!tracking) {
                // Carry momentum into the settling spring without crossing a second tab.
                double max=36*(Math.Abs(destination-X)+5);
                center.Rate=Math.Min(max,Math.Max(-max,center.Rate));
            }
            following=tracking;force=weight;aim=focus;
        }
        internal void Snap() {
            center.Reset(destination);pressure.Reset(force);light.Reset(aim);
            slope.Reset(0);shape.Reset(0);
        }
        internal bool Step(double seconds) {
            if(seconds<=0)return false;
            if(seconds>.32) {Snap();return true;}
            // Subdivide long display intervals only for the springs driven by
            // velocity. 30/60/120 Hz displays then see the same deformations.
            int count=Math.Min(80,(int)Math.Ceiling(seconds*240-1e-9));
            if(count<1)count=1;
            double dt=seconds/count;
            for(int i=0;i<count;i++) {
                center.Step(destination,following?(force>.5?88:68):35,following?.89:.785,dt);
                if(X<left-1.85)center.Reset(left-1.85);
                if(X>right+1.85)center.Reset(right+1.85);
                double velocity=center.Rate, v2=velocity*velocity;
                double elongation=v2/(v2+900*900);
                double direction=velocity/Math.Sqrt(v2+940*940);
                shape.Step(elongation,55,.695,dt);
                slope.Step(direction,63,.84,dt);
            }
            pressure.Step(force,40,.77,seconds);
            light.Step(aim,43,.86,seconds);
            if(center.Quiet(destination,.045)&&shape.Quiet(0,.002)&&slope.Quiet(0,.002)&&
                pressure.Quiet(force,.002)&&light.Quiet(aim,.001)) {
                Snap();return true;
            }
            return false;
        }
    }
}
