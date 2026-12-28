using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Collections.Generic;
using System.IO;
namespace Rossi {
    static class ComfortTest {
        static int total,bad;
        static void Check(bool good,string what){
            total++;if(!good)bad++;
            Console.WriteLine((good?"PASS ":"FAIL ")+what);
        }
        static void Copy(Painter p,Pixels q,Scene s,float scale,int[] frame){
            p.Render(q,s,scale);q.G.Flush();
            Marshal.Copy(q.Data,frame,0,frame.Length);
        }
        static int Contact(int[] f,int w,int h,float scale,Pose pose,Rectangle box){
            bool curl=pose==Pose.Nap;
            double unit=(curl?.1289:.1294)*scale;
            int left=(int)Math.Ceiling(96*scale+(box.Left-(curl?569:583))*unit);
            int top=(int)Math.Ceiling(207*scale+(box.Top-(curl?1330:1411))*unit);
            int right=left+(int)(box.Width*unit),bottom=top+(int)(box.Height*unit);
            int low=255;
            for(int y=top;y<bottom;y++)for(int x=left;x<right;x++){
                if(x<0 || x>=w || y<0 || y>=h)return 0;
                int a=(int)((uint)f[y*w+x]>>24);
                if(a<low)low=a;
            }
            return low;
        }
        static void Test(Painter painter,Pose pose,int size){
            bool curl=pose==Pose.Nap;
            double period=curl?ComfortRig.NapTime:ComfortRig.WaitTime;
            int steps=(int)Math.Round(30*period);
            float scale=size*2f/188f;
            int w=(int)Math.Ceiling(Painter.W*scale),h=(int)Math.Ceiling(Painter.H*scale);
            int margin=Math.Min(w,h);
            int minFloor=h,maxFloor=0,closed=255,bright=0,different=0;
            var a=new int[w*h];var b=new int[w*h];var first=new int[w*h];
            Rectangle[] joints=curl?new[]{
                new Rectangle(741,807,72,52),new Rectangle(685,948,73,53),
                new Rectangle(828,853,62,57),new Rectangle(602,1001,65,72)
              }:new[]{
                new Rectangle(547,843,55,62),new Rectangle(705,1021,47,32),
                new Rectangle(603,883,53,64),new Rectangle(531,1158,128,42)
              };
            using(var q=new Pixels(new Size(w,h))){
                for(int j=0;j<=steps;j++){
                    double t=j==steps?period:period*j/steps;
                    Copy(painter,q,new Scene{Pose=pose,Time=t,Now=t},scale,a);
                    if(j==0)Array.Copy(a,first,a.Length);
                    int x0=w,y0=h,x1=0,y1=0;
                    for(int y=0;y<h;y++)for(int x=0;x<w;x++){
                        uint c=(uint)a[y*w+x],alpha=c>>24;
                        if(c>0 && (((c>>16)&255)>alpha || ((c>>8)&255)>alpha || (c&255)>alpha))bright++;
                        if(alpha<12)continue;
                        if(x<x0)x0=x;if(x>x1)x1=x;if(y<y0)y0=y;if(y>y1)y1=y;
                    }
                    if(j>0 && !Same(a,b))different++;
                    int border=Math.Min(Math.Min(x0,y0),Math.Min(w-1-x1,h-1-y1));
                    margin=Math.Min(margin,border);
                    minFloor=Math.Min(minFloor,y1);maxFloor=Math.Max(maxFloor,y1);
                    foreach(var box in joints)closed=Math.Min(closed,Contact(a,w,h,scale,pose,box));
                    var swap=a;a=b;b=swap;
                }
                Console.WriteLine("{0} size={1} dpi=200% layer={2}x{3} samples={4} border={5} min_contact_alpha={6} floor={7}-{8} changed={9} invalid={10}",
                       pose,size,w,h,steps+1,margin,closed,minFloor,maxFloor,different,bright);
                Check(margin>=3 && maxFloor>h*.80,"transparent margins, nonempty frame");
                Check(maxFloor-minFloor==0,"steady floor during movement");
                Check(closed>=241,"four contact regions remain filled");
                Check(Same(first,b),"cycle returns to identical pixels");
                Check(different>steps*.88,"real movement between sampled frames");
                Check(bright==0,"valid premultiplied alpha");
                if(curl)return;
                var fingerprints=new HashSet<ulong>();
                for(int i=0;i<16;i++){
                    double angle=i*Math.PI/8;
                    var s=new Scene{Pose=pose,Time=.03,Now=.03,Continuous=true,
                              EyeX=(float)Math.Sin(angle),EyeY=-(float)Math.Cos(angle)};
                    Copy(painter,q,s,scale,a);
                    ulong f=1469598103934665603UL;
                    for(int k=0;k<a.Length;k++)f=unchecked((f^(uint)a[k])*1099511628211UL);
                    fingerprints.Add(f);
                    s.Pose=Pose.Think;
                    Copy(painter,q,s,scale,b);
                    if(!Same(a,b))throw new Exception("Thinking uses a different hand.");
                }
                Check(fingerprints.Count==16,"16 distinct gazes with the head fixed, Wait and Think agree");
                Copy(painter,q,new Scene{Pose=pose,Time=0,Now=1.18},scale,a);
                Check(!Same(a,first),"lid closes while the head is fixed");
            }
        }
        static bool Same(int[] a,int[] b){for(int i=0;i<a.Length;i++)if(a[i]!=b[i])return false;return true;}
        [STAThread]static int Main(){
            Win.Init();
            using(var painter=new Painter()){
                foreach(int w in new[]{120,221,380}){Test(painter,Pose.Wait,w);Test(painter,Pose.Nap,w);}
            }
            Console.WriteLine("Checks="+total+" failures="+bad);return bad;
        }
    }
}
