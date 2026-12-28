using System;
using System.Drawing;
using System.Collections.Generic;
namespace Rossi
{
    // Both chains are measured in the native cel's coordinate system. Locate
    // the hand from the elbow and the fingertip from the palm, not the screen.
    internal sealed class TypingRig
    {
        // One sentence, with brief same-hand runs, a pause to read, and pickup.
        internal const double Period=7.4;
        static readonly double[] NearKeys={.106,.424,.752,1.08,1.673,2.012,2.38,2.73,3.345,3.704,4.009,4.332,4.722,5.286,5.63,5.981};
        static readonly double[] FarKeys={.274,.591,1.228,1.524,1.82,2.534,2.889,3.190,3.536,4.168,4.516,5.126,5.486,5.799,6.14,7.337};
        static readonly float[] Accent={1,.83f,.96f,.76f,.91f,1,.82f,.91f};
        static float Ramp(double x){
            if(x<=0)return 0;if(x>=1)return 1;
            return (float)(x*x*(3-2*x));
        }
        // Settle on the key, release, then raise the knuckles a moment before
        // the next strike. Arm travel leads hand rotation by a few frames.
        static float Stroke(double t,double[] keys){
            double cycle=(t+Period)%Period;
            for(int i=0;i<keys.Length;i++){
                double d=cycle-keys[i];if(d>Period/2)d-=Period;if(d<-Period/2)d+=Period;
                if(d<-.109 || d>=.169)continue;
                return Ramp((d+.109)/.108)*(1-Ramp((d-.032)/.137))*Accent[(i+(keys==NearKeys?0:3))%Accent.Length];
            }
            return 0;
        }
        readonly Sprite nearArm,nearHand,nearTip,farArm,farHand,farTip,screen,cuff;
        internal TypingRig(Dictionary<string,Sprite> art){
            cuff=art["lapCuff"];
            nearArm=art["lapNearArm"];nearHand=art["lapNearHand"];nearTip=art["lapNearTip"];
            farArm=art["lapFarArm"];farHand=art["lapFarHand"];farTip=art["lapFarTip"];screen=art["lapScreen"];
        }
        static PointF Next(PointF p,float a,float dx,float dy){
            double rad=a*Math.PI/180;float c=(float)Math.Cos(rad),s=(float)Math.Sin(rad);
            return new PointF(p.X+c*dx-s*dy,p.Y+c*dy+s*dx);
        }
        internal struct Chain{
            internal PointF Elbow,Wrist,Joint,Key;
            internal float Lift,Roll,Fold;
        }
        internal static Chain Sample(double t,bool far){
            double tau=t*2*Math.PI/Period;
            float sway=far?(float)Math.Sin(4*tau+.45):(float)(.60*Math.Sin(3*tau+.8)+.4*Math.Sin(6*tau));
            double[] keys=far?FarKeys:NearKeys;
            float activity=Painter.TypingStrength(t),tap=Stroke(t,keys)*activity;
            float follow=Stroke(t-.016,keys)*activity,reach=Stroke(t+.033,keys)*activity;
            float prep=Stroke(t+.114,keys)*activity;
            float release=1-activity;
            Chain c=new Chain();
            if(!far){
                c.Elbow=new PointF(523+sway*2.55f,994-.75f*sway);
                c.Lift=-4.6f+4.29f*reach+.68f*tap-.61f*prep+.43f*sway+3.85f*release;
                c.Roll=-9.1f+9.14f*tap+1.04f*reach-1.53f*prep+.22f*sway+7.95f*release;
                c.Fold=c.Roll-4.3f+5.93f*follow-1.23f*prep+4.1f*release;
                c.Wrist=Next(c.Elbow,c.Lift,74,20);
                c.Joint=Next(c.Wrist,c.Roll,42,4);
                c.Key=Next(c.Joint,c.Fold,10,19);
            }else{
                c.Elbow=new PointF(668+sway*1.34f,982-.73f*sway);
                c.Lift=-7.55f+7.46f*reach+1.38f*tap-1.8f*prep+.35f*sway+6.72f*release;
                c.Roll=-12.85f+12.51f*tap+1.18f*reach-1.19f*prep+.3f*sway+11.82f*release;
                c.Fold=c.Roll-4.85f+6.2f*follow-1.41f*prep+4.76f*release;
                c.Wrist=Next(c.Elbow,c.Lift,29,13);
                c.Joint=Next(c.Wrist,c.Roll,21,5);
                c.Key=Next(c.Joint,c.Fold,5,20);
            }
            return c;
        }
        internal void Draw(Graphics g,double t,float size,float x,float y){
            var f=Sample(t,true);
            farArm.At(g,x+f.Elbow.X*size,y+f.Elbow.Y*size,18,34,size,f.Lift);
            farHand.At(g,x+f.Wrist.X*size,y+f.Wrist.Y*size,14,25,size,f.Roll);
            cuff.At(g,x+(f.Wrist.X-5)*size,y+(f.Wrist.Y-1)*size,18,30,.98f*size,f.Lift+5);
            farTip.At(g,x+f.Joint.X*size,y+f.Joint.Y*size,21,18,size,f.Fold);
            screen.At(g,x+711*size,y+891*size,0,0,size,0);
            var n=Sample(t,false);
            nearArm.At(g,x+n.Elbow.X*size,y+n.Elbow.Y*size,31,34,size,n.Lift);
            nearHand.At(g,x+n.Wrist.X*size,y+n.Wrist.Y*size,22,27,size,n.Roll);
            nearTip.At(g,x+n.Joint.X*size,y+n.Joint.Y*size,23,21,size,n.Fold);
        }
    }
}