using System;
using System.Drawing;
using System.Collections.Generic;
namespace Rossi {
    internal sealed partial class ComfortRig{
        const double Tau=Math.PI*2;
        readonly Sprite floor,hug,face,ear;
        readonly Sprite readFoot,readHeel,readTail,readDress,readHead,readEar,readTouch,readCover;
        readonly BookEyes reader;
        static float Sin(double phase){return (float)Math.Sin(Tau*phase);}
        static float Ease(double t){float f=(float)Math.Max(0,Math.Min(t,1));return f*f*(3-2*f);}
        static float Rise(double t,double begin,double reach,double settle,double finish){
            return Ease((t-begin)/(reach-begin))*(1-Ease((t-settle)/(finish-settle)));
        }
        // Transform a child pivot with its parent while keeping each cutout rigid.
        struct Part {
            internal float x,y,a,size;
            readonly float px,py;
            internal Part(float X,float Y,float scale,float angle,float cx,float cy){
                x=X;y=Y;a=angle;px=cx;py=cy;size=scale;
            }
            internal Part At(float u,float v,float turn=0,float dx=0,float dy=0){
                double radians=a*Math.PI/180,co=Math.Cos(radians),si=Math.Sin(radians);
                double xx=u-px+dx,yy=v-py+dy;
                return new Part(x+(float)(size*(co*xx-si*yy)),y+(float)(size*(si*xx+co*yy)),size,a+turn,u,v);
            }
            internal void Draw(Graphics g,Sprite cell,int l,int t){cell.At(g,x,y,px-l,py-t,size,a);}
        }
        internal ComfortRig(Dictionary<string,Sprite> art){
            floor=art["nestFloor"];hug=art["nestHug"];face=art["nestHead"];ear=art["nestEar"];
            readFoot=art["readFoot"];readHeel=art["readHeel"];readTail=art["readTail"];
            readDress=art["readDress"];readHead=art["readHead"];readEar=art["readEar"];
            readTouch=art["readTouch"];readCover=art["readCover"];
            reader=new BookEyes(readHead,art["readBlink"]);
        }
        internal const double WaitTime=5.6;
        const float ReadingScale=.1294f;
        // Eye line of the new tilted head, relative to the anchored boot.
        internal Point BookEyeAt(Point floorPt,float scale){
            return new Point(floorPt.X+(int)Math.Round(65*ReadingScale*scale),
                          floorPt.Y-(int)Math.Round(686*ReadingScale*scale));
        }
        internal void Read(Graphics g,Scene s){
            double u=s.Time/WaitTime%1;
            float breathe=.5f+.5f*Sin(u*2-.25);
            float question=Rise(u,.08,.209,.332,.514);
            float down=Rise(u,.549,.704,.805,.968);
            float kick=Rise(u,.112,.235,.245,.381)-.28f*Rise(u,.344,.402,.421,.493);
            float listen=Rise(u,.24,.278,.293,.347)-.31f*Rise(u,.329,.368,.383,.423);
            float ex=s.Continuous?s.EyeX:.32f*down-.12f*question;
            float ey=s.Continuous?s.EyeY:.93f*down-.20f*question;
            float gx=s.Continuous?s.GazeX:ex,gy=s.Continuous?s.GazeY:ey;
            var rest=new Part(0,Painter.Boot,ReadingScale,0,583,1411);
            var torso=rest.At(564,1186,.35f*Sin(u-.025)+.12f*gx,.6f*Sin(u),.3f-4.3f*breathe);
            // The neck pivots exactly at the fingertip. Only a small turn is
            // needed because the approved drawing is already inquisitive.
            var head=torso.At(575,862,1.44f*gx+.40f*gy-1.22f*question+.62f*down+.23f*Sin(u-.12),.57f*gx,.77f*gy);
            rest.At(512,1196,-.61f-1.67f*Sin(u*2-.19)-1.86f*question).Draw(g,readTail,192,1093);
            rest.At(592,1252,-6.57f*kick-1.78f*Sin(u-.167)).Draw(g,readHeel,563,1150);
            rest.Draw(g,readFoot,120,934);
            torso.Draw(g,readDress,334,804);
            head.At(731,309,1.82f*listen).Draw(g,readEar,553,0);
            if(Sprite.Active!=null)
                reader.Draw(Sprite.Active,head.x,head.y,head.size,head.a,ex,ey,HeadRig.Lid(s.Now));
            else head.Draw(g,readHead,118,0);
            torso.Draw(g,readTouch,490,832);
            torso.Draw(g,readCover,622,865);
            if(Sprite.Active!=null)Sprite.Active.Flush();
        }
        internal const double NapTime=4.6;
        internal void Nest(Graphics g,Scene s){
            // The lower hand, the upper hand, and the fluff between them share
            // a single contact frame. Head tilt is anchored at the cheek.
            double u=(s.Time/NapTime)%1;
            float fill=.5f+.5f*Sin(u-.25),breath=fill*fill*(3-2*fill);
            float pressure=.5f+.5f*Sin(u-.32);
            float twitch=-2.15f*Rise(u,.64,.697,.699,.762)+.53f*Rise(u,.74,.781,.785,.854);
            var basePose=new Part(0,Painter.Boot,.1289f,0,569,1330);
            var arms=basePose.At(487,1172,.34f-.69f*breath,1.4f*Sin(u-.14),1.1f-5.1f*breath);
            var head=arms.At(767,825,.41f-.84f*pressure,-.52f*breath,1.3f-2.0f*pressure);
            basePose.Draw(g,floor,40,955);
            arms.Draw(g,hug,358,718);
            head.At(422,342,twitch).Draw(g,ear,300,0);
            head.Draw(g,face,205,0);
            if(Sprite.Active!=null)Sprite.Active.Flush();
        }
    }
}