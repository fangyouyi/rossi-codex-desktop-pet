using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.CompilerServices;

namespace Rossi
{
    internal sealed partial class ShotFrame
    {
        // Probe the frozen DIB while the pointer moves. Use short
        // cross-sections to ignore isolated letters, then verify the four
        // full sides. No pixel buffer, OCR, or background screen capture.
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        unsafe bool Boundary(int x,int y,bool vertical)
        {
            byte* a=(byte*)scan+(y*Size.Width+x)*4;
            byte* b=a-(vertical?4:Size.Width*4);
            // Most neighbours on a document background are identical.
            if(*(uint*)a==*(uint*)b)return false;
            int r=a[2]-b[2],g=a[1]-b[1],blue=a[0]-b[0];
            if((uint)(r+6)>12 || (uint)(g+6)>12 || (uint)(blue+6)>12)return true;
            // A subtle UI edge can fall across two pixels with antialiasing.
            // Require agreement along a side before accepting the gradient.
            return Math.Abs(r)+Math.Abs(g)+Math.Abs(blue)>=10;
        }
        unsafe int EdgeRun(bool vertical,int edge,int middle,int lo,int hi)
        {
            int run=0,best=0,inside=0,outside=0,flatA=0,flatB=0;
            // Look both ways from the pointer. Near a rounded corner the
            // straight segment may be entirely on one side of the pointer.
            int reach=vertical?30:45;
            // Every possible five-sample run includes one of these adjacent
            // pairs. Skip texture and empty space without scanning all 31.
            bool possible=false;
            int orthogonal=vertical?Size.Width:1,across=vertical?1:Size.Width;
            for(int t=middle-reach+3;t<=middle+reach && t<hi;t+=12){
                if(t-3<lo)continue;
                int x=vertical?edge:t,y=vertical?t:edge;
                if(!Boundary(x,y,vertical))continue;
                int* here=(int*)scan+y*Size.Width+x;
                int* before=here-3*orthogonal;
                if(Similar(here[0],before[0]) || Similar(here[-across],before[-across])){
                    possible=true;break;
                }
            }
            if(!possible)return 0;
            for(int d=-reach;d<=reach;d+=3){
                int t=middle+d;
                if(t<lo || t>=hi)continue;
                int x=vertical?edge:t,y=vertical?t:edge;
                if(!Boundary(x,y,vertical)){run=flatA=flatB=0;continue;}
                int* here=(int*)scan+y*Size.Width+x;
                int a=here[0],b=here[vertical?-1:-Size.Width];
                bool sameA=Similar(a,inside),sameB=Similar(b,outside);
                if(!sameA || !sameB)run=0;
                flatA=sameA?flatA+1:1;
                flatB=sameB?flatB+1:1;
                inside=a;outside=b;
                // A photo or a canvas may have only one uniform side.
                best=Math.Max(best,Math.Max(++run,Math.Max(flatA,flatB)-3));
            }
            return best;
        }
        List<int> Fences(Rectangle bounds,Point at,bool vertical,int step)
        {
            int center=vertical?at.X:at.Y,orthogonal=vertical?at.Y:at.X;
            int end=vertical?(step<0?bounds.Left:bounds.Right):(step<0?bounds.Top:bounds.Bottom);
            int lo=vertical?bounds.Top:bounds.Left,hi=vertical?bounds.Bottom:bounds.Right;
            uint[] mask=(vertical?bounds.Width:bounds.Height)>=300 && ++edgeProbes>4?
                EdgeMask(vertical,orthogonal):null;
            var lines=new List<int>(9);
            var shortRuns=new List<int>(8);
            int first=-1,last=-1,strength=0,best=-1,previous=-1;
            for(int i=center+(step>0?1:0);i!=end && lines.Count<8;i+=step){
                if(Math.Abs(end-i)<=3)break;
                if(mask!=null && (mask[i>>5]&(1u<<(i&31)))==0)continue;
                int span=EdgeRun(vertical,i,orthogonal,lo,hi);
                if(span<5)continue;
                if(first>=0 && Math.Abs(last-i)>2){
                    (strength>=9?lines:shortRuns).Add(Math.Abs(last-first)==2 && previous==first?best:(first+last)/2);
                    first=-1;
                }
                // A two-pixel anti-aliased separator can have a flat
                // centre. Only nominate a boundary that actually exists.
                if(first<0){first=i;strength=0;}
                if(span>strength || span==strength && i<best){best=i;strength=span;}
                previous=last;last=i;
            }
            if(first>=0 && lines.Count<8)
                (strength>=9?lines:shortRuns).Add(Math.Abs(last-first)==2 && previous==first?best:(first+last)/2);
            // Short text strokes must never exhaust the candidate budget
            // before genuine enclosing panels have been considered.
            foreach(int i in shortRuns){if(lines.Count>=8)break;lines.Add(i);}
            lines.Sort((a,b)=>step*(a-b));
            lines.Add(end);return lines;
        }
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static bool Similar(int a,int b)
        {
            if(a==b)return true;
            int x=(a&255)-(b&255);
            if((uint)(x+32)>64)return false;
            int y=((a>>8)&255)-((b>>8)&255);
            if((uint)(y+32)>64)return false;
            return Math.Abs(x)+Math.Abs(y)+Math.Abs(((a>>16)&255)-((b>>16)&255))<=32;
        }
        unsafe bool Supported(bool vertical,int edge,int a,int b)
        {
            int hits=0,first=0,last=0,quiet=0,inside=0,outside=0;
            int needed=b-a<110?10:12;
            for(int i=0;i<15;i++){
                int t=a+(b-a)*(i+1)/16;
                int x=vertical?edge:t,y=vertical?t:edge;
                if(Boundary(x,y,vertical)){
                    int* here=(int*)scan+y*Size.Width+x;
                    int current=here[0],other=here[vertical?-1:-Size.Width];
                    if(hits!=0 && (Similar(current,inside) || Similar(other,outside)))quiet++;
                    inside=current;outside=other;hits++;
                    if(i<3)first++;if(i>=12)last++;
                }
                if(i+1-hits>15-needed)return false;
            }
            // A short rounded edge can lose samples to its corners.
            int ends=b-a<110?1:2;
            if(hits<needed || first<ends || last<ends || quiet<needed-3)return false;
            // Break the sampling period. Repeated glyphs or ruled paper can
            // line up at all 15 evenly spaced points without forming an edge.
            if(b-a>=64){
                int gaps=0;
                for(int j=0;j<6;j++){
                    int start=a+(b-a)*(37+31*j+j*j)/256-4;
                    for(int t=start;t<start+9;t++){
                        if(!(vertical?Boundary(edge,t,true):Boundary(t,edge,false)) && ++gaps>9)return false;
                    }
                }
            }
            return true;
        }
        bool Pair(int x,int t,int b)
        {
            return Boundary(x,t,false) && Boundary(x,b,false);
        }
        int EndOfCap(int start,int direction,int length,int y,Rectangle limits)
        {
            for(int i=0;i<=length;i++){
                int x=start+i*direction;
                if(x<=limits.Left || x>=limits.Right)break;
                if(Boundary(x,y,true) && (Boundary(x,y-1,true) || Boundary(x,y+1,true)))return x;
            }
            return -1;
        }
        bool FollowsCurve(Rectangle box,int radius)
        {
            int misses=0;
            for(int i=1;i<16;i++){
                int v=box.Height*i/16,y=box.Top+v;
                int dy=Math.Max(0,radius-Math.Min(v,box.Height-v));
                int dx=radius-(int)Math.Round(Math.Sqrt(radius*radius-dy*dy));
                int left=box.Left+dx,right=box.Right-dx;
                bool okLeft=false,okRight=false;
                for(int j=-1;j<=1;j++){
                    okLeft|=Boundary(left+j,y,true);
                    okRight|=Boundary(right+j,y,true);
                }
                if((!okLeft || !okRight) && ++misses>2)return false;
            }
            return true;
        }
        // Capsule buttons have almost no vertical edge. Locate two parallel
        // horizontal runs, measure the ends on the centre line and require
        // both arcs to agree on one radius. No search outside the window.
        void RoundedButtons(Rectangle area,Point at,List<int> top,List<int> bottom,List<Rectangle> matches)
        {
            foreach(int t in top)foreach(int b in bottom){
                int h=b-t,half=h/2;
                if(t<=area.Top || b>=area.Bottom || h<18 || h>210)continue;
                bool known=false;
                foreach(var item in matches)
                    if(item.Top==t && item.Bottom==b){known=true;break;}
                if(known)continue;
                int x=at.X;
                if(!Pair(x,t,b)){
                    if(x+half<area.Right && Pair(x+half,t,b))x+=half;
                    else if(x-half>=area.Left && Pair(x-half,t,b))x-=half;
                    else continue;
                }
                int l=x,r=x;
                while(l>area.Left && Pair(l-1,t,b))l--;
                while(r<area.Right && Pair(r,t,b))r++;
                if(r-l<Math.Max(14,h*2/3) || l<=area.Left || r>=area.Right)continue;
                int left=EndOfCap(l,-1,half,t+half,area);
                int right=EndOfCap(r,1,half,t+half,area);
                if(left<area.Left+2 || right<0 || right>=area.Right-1 || right-left<Math.Max(h,24))continue;
                int a=l-left,c=right-r;
                if(a<1 || c<1 || Math.Abs(a-c)>3)continue;
                var box=Rectangle.FromLTRB(left,t,right,b);
                if(!box.Contains(at))continue;
                int estimate=(a+c)/2;
                int end=Math.Min(half,estimate+(int)Math.Ceiling(Math.Sqrt(h))+2);
                for(int radius=Math.Max(2,estimate-1);radius<=end;radius++){
                    if(FollowsCurve(box,radius)){matches.Add(box);break;}
                }
            }
        }
        // A side touching the window must really reach that edge. A long
        // list inside a narrow gutter can otherwise win most sample votes
        // for many imaginary panels that include the blank margin.
        bool Reaches(Rectangle area,int l,int t,int r,int b)
        {
            const int dx=3,dy=3;
            if(l==area.Left && (t!=area.Top && !Boundary(l+dx,t,false) ||
                b!=area.Bottom && !Boundary(l+dx,b,false)))return false;
            if(r==area.Right && (t!=area.Top && !Boundary(r-1-dx,t,false) ||
                b!=area.Bottom && !Boundary(r-1-dx,b,false)))return false;
            if(t==area.Top && (l!=area.Left && !Boundary(l,t+dy,true) ||
                r!=area.Right && !Boundary(r,t+dy,true)))return false;
            if(b==area.Bottom && (l!=area.Left && !Boundary(l,b-1-dy,true) ||
                r!=area.Right && !Boundary(r,b-1-dy,true)))return false;
            return true;
        }
        internal List<Rectangle> Panels(Rectangle area,Point at)
        {
            var result=new List<Rectangle>();
            area=Rectangle.Intersect(area,new Rectangle(Point.Empty,Size));
            if(scan==IntPtr.Zero || !area.Contains(at) || area.Width<24 || area.Height<18)return result;
            var left=Fences(area,at,true,-1);var right=Fences(area,at,true,1);
            var top=Fences(area,at,false,-1);var bottom=Fences(area,at,false,1);
            foreach(int l in left)foreach(int r in right){
                if(r-l<24)continue;
                foreach(int t in top)foreach(int b in bottom){
                    if(b-t<18)continue;
                    int sides=(l>area.Left?1:0)+(r<area.Right?1:0)+(t>area.Top?1:0)+(b<area.Bottom?1:0);
                    if(sides==0 || sides<4 && !Reaches(area,l,t,r,b))continue;
                    if(l>area.Left && !Supported(true,l,t,b) || r<area.Right && !Supported(true,r,t,b) ||
                       t>area.Top && !Supported(false,t,l,r) || b<area.Bottom && !Supported(false,b,l,r))continue;
                    // An enclosed control often casts enough edge votes for
                    // a spurious rectangle extending to the window boundary.
                    // Keep the fully validated one in that case.
                    if(sides<4){
                        bool extended=false;
                        foreach(var inner in result){
                            if((l==inner.Left && l!=area.Left || r==inner.Right && r!=area.Right ||
                                t==inner.Top && t!=area.Top || b==inner.Bottom && b!=area.Bottom) &&
                                l<=inner.Left && r>=inner.Right && t<=inner.Top && b>=inner.Bottom){
                                extended=true;break;
                            }
                        }
                        if(extended)continue;
                    }
                    result.Add(Rectangle.FromLTRB(l,t,r,b));
                    if(result.Count==32)return result;
                }
            }
            RoundedButtons(area,at,top,bottom,result);
            return result;
        }
    }
}
