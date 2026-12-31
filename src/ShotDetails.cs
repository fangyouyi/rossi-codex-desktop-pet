using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.CompilerServices;

namespace Rossi
{
    internal sealed partial class ShotFrame
    {
        // Local ink projections are useful on owner-drawn canvases that
        // publish no individual accessibility elements. Work on the frozen
        // DIB. Nothing is recognised, copied or sent to another process.
        sealed class Passage
        {
            internal Rectangle Pane,Bounds;
            internal readonly List<Rectangle> Lines=new List<Rectangle>(4);
        }
        readonly List<Passage> passages=new List<Passage>();

        // Sample both sides of the pointer. The centre may be inside a solid
        // icon, and the top of a row often contains its divider.
        unsafe bool Paper(Rectangle r,Point p,out int paper)
        {
            int x0=Math.Max(p.X-108,r.Left),x1=Math.Min(p.X+108,r.Right-1);
            int y0=Math.Max(p.Y-48,r.Top),y1=Math.Min(p.Y+48,r.Bottom-1);
            int vote=0;
            paper=0;
            for(int j=0;j<7;j++){
                int* src=(int*)scan+(y0+(y1-y0)*j/6)*Size.Width;
                for(int i=0;i<9;i++){
                    int pixel=src[x0+(x1-x0)*i/8];
                    if(vote==0){paper=pixel;vote=1;}
                    else vote+=Similar(pixel,paper)?1:-1;
                }
            }
            if(vote<5)return false;
            int count=0;
            for(int j=0;j<5;j++){
                int* src=(int*)scan+(y0+(y1-y0)*(j*2+1)/10)*Size.Width;
                for(int i=0;i<7;i++)
                    if(Similar(paper,src[x0+(x1-x0)*(i*2+1)/14]))count++;
            }
            return count>=18;
        }
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        unsafe int FirstInk(int paper,int left,int right,int y)
        {
            int* src=(int*)scan+y*Size.Width;
            for(int x=left;x<right;x++)if(!Similar(src[x],paper))return x;
            return -1;
        }
        unsafe int InkEdge(Rectangle r,int paper,Point at,bool vertical,int step,int gap)
        {
            int edge=vertical?at.Y:at.X;
            int lo=vertical?r.Top:r.Left,hi=vertical?r.Bottom:r.Right;
            int hop=vertical?1:Size.Width;
            int side=vertical?r.Left:r.Top;
            int count=vertical?r.Width:r.Height;
            for(int i=edge+step;i>=lo && i<hi && Math.Abs(i-edge)<=gap;i+=step){
                int* pixel=(int*)scan+(vertical?i*Size.Width+side:side*Size.Width+i);
                for(int j=0;j<count;j++,pixel+=hop){
                    if(Similar(*pixel,paper))continue;
                    edge=i;break;
                }
            }
            return edge;
        }
        unsafe bool Dense(Rectangle r,int paper)
        {
            int ink=0;
            for(int j=0;j<10;j++){
                int* row=(int*)scan+(r.Top+r.Height*(2*j+1)/20)*Size.Width;
                for(int i=0;i<10;i++)
                    if(!Similar(paper,row[r.Left+r.Width*(2*i+1)/20]))ink++;
            }
            return ink>=58;
        }
        Rectangle InkLine(Rectangle area,Point hit,int paper)
        {
            // Measure the vertical band locally first. An avatar or an icon
            // in an adjacent column can be considerably taller than the text.
            var probe=Rectangle.Intersect(area,new Rectangle(hit.X-12,hit.Y-104,25,209));
            int top=InkEdge(probe,paper,hit,true,-1,3),bottom=InkEdge(probe,paper,hit,true,1,3)+1;
            int h=bottom-top;
            if(h<4 || h>102)return Rectangle.Empty;
            var band=Rectangle.Intersect(area,new Rectangle(hit.X-1780,top,3561,h));
            // Icons can sit just a few pixels from their captions. Require a
            // dense two-dimensional patch before using the narrower gutter.
            if(h>=10){
                int a=InkEdge(band,paper,hit,false,-1,3),b=InkEdge(band,paper,hit,false,1,3)+1;
                var icon=Rectangle.FromLTRB(a,top,b,bottom);
                bool corner=h>=26 && (b-a)*4>=h*3 && (b-a)*4<=h*5 &&
                    (a-area.Left<h || area.Right-b<h) && (top-area.Top<h || area.Bottom-bottom<h);
                if(corner && (a==area.Left || b==area.Right)){
                    // At the rounded edge of a card the shadow can merge
                    // into a circular button. Measure its middle again.
                    var middle=Rectangle.Inflate(band,0,-h/5);
                    var compact=Rectangle.FromLTRB(InkEdge(middle,paper,hit,false,-1,3),top,
                        InkEdge(middle,paper,hit,false,1,3)+1,bottom);
                    if(compact.Width*4>=3*h && compact.Width<icon.Width)icon=compact;
                }
                if(corner || (b-a)*3>=h*2 && (b-a)*2<=h*3 && Dense(icon,paper))
                    return Rectangle.Intersect(area,Rectangle.Inflate(icon,1,1));
            }
            int gap=Math.Min(36,Math.Max(7,h*4/5));
            int left=InkEdge(band,paper,hit,false,-1,gap),right=InkEdge(band,paper,hit,false,1,gap)+1;
            if(right-left<6 || left==band.Left && band.Left>area.Left || right==band.Right && band.Right<area.Right)
                return Rectangle.Empty;
            // Include ascenders, punctuation, diacritics and the top and
            // bottom of a rounded icon even if the pointer is near its edge.
            var stripe=Rectangle.FromLTRB(left,probe.Top,right,probe.Bottom);
            top=InkEdge(stripe,paper,new Point(hit.X,top),true,-1,3);
            bottom=InkEdge(stripe,paper,new Point(hit.X,bottom-1),true,1,3)+1;
            if(bottom-top<6 || bottom-top>102)return Rectangle.Empty;
            var ink=Rectangle.FromLTRB(left,top,right,bottom);
            int margin=Math.Max(2,Math.Min(5,ink.Height/7));
            return Rectangle.Intersect(area,Rectangle.Inflate(ink,margin,margin));
        }
        Rectangle NearbyLine(Rectangle area,int paper,Rectangle prev,int step)
        {
            int h=prev.Height;
            int extent=Math.Min(60,h*5/4);
            int from=step<0?prev.Top:prev.Bottom-1;
            int end=Math.Min(prev.Right,prev.Left+Math.Min(260,prev.Width*2/3));
            for(int k=1;k<=extent;k++){
                int y=from+k*step;
                if(y<area.Top || y>=area.Bottom)break;
                int x=FirstInk(paper,prev.Left,end,y);
                if(x<0)continue;
                var r=InkLine(area,new Point(x,y),paper);
                if(r.Height*2<h || r.Height*2>h*3 || r.Width<h || r.IntersectsWith(prev) ||
                   Math.Abs(r.Left-prev.Left)>h*2 && Math.Abs(r.Right-prev.Right)>h*2)return Rectangle.Empty;
                return r;
            }
            return Rectangle.Empty;
        }
        bool ExtendLines(Rectangle area,int paper,Rectangle first,Passage block,int step)
        {
            var prev=first;
            int pitch=0;
            for(;;){
                var line=NearbyLine(area,paper,prev,step);
                if(line.IsEmpty)return true;
                int distance=Math.Abs(line.Y-prev.Y);
                if(pitch!=0 && Math.Abs(distance-pitch)>Math.Max(5,pitch/3))return true;
                if(block.Lines.Count>=10 || Math.Abs(line.Y-first.Y)>560)return false;
                block.Lines.Add(line);
                block.Bounds=Rectangle.Union(block.Bounds,line);
                prev=line;
                pitch=distance;
            }
        }

        // For ordinary rows we only need the line, and only on an explicit
        // downward step. For large blank surfaces try to group a few aligned
        // lines, never a crop arbitrarily cut out of a long article.
        internal Rectangle InkAt(Rectangle pane,Point p,bool group,out Rectangle line)
        {
            line=Rectangle.Empty;
            if(scan==IntPtr.Zero || pane.Width<15 || pane.Height<13 || !pane.Contains(p) ||
               !new Rectangle(Point.Empty,Size).Contains(pane))return Rectangle.Empty;
            for(int i=passages.Count-1;i>=0;i--){
                var cached=passages[i];
                if(cached.Pane!=pane)continue;
                if(!cached.Bounds.IsEmpty && !cached.Bounds.Contains(p))continue;
                foreach(var r in cached.Lines){
                    if(!r.Contains(p))continue;
                    line=r;return cached.Bounds;
                }
                if(!cached.Bounds.IsEmpty)return cached.Bounds;
            }
            var area=Rectangle.Inflate(pane,-2,-2);
            if(!area.Contains(p))return Rectangle.Empty;
            int paper;
            if(!Paper(area,p,out paper))return Rectangle.Empty;
            var seed=Rectangle.Intersect(area,new Rectangle(p.X-7,p.Y-6,15,13));
            int distance=Int32.MaxValue;
            var hit=Point.Empty;
            for(int y=seed.Top;y<seed.Bottom;y++){
                int left=seed.Left;
                while(left<seed.Right){
                    int x=FirstInk(paper,left,seed.Right,y);
                    if(x<0)break;
                    int d=Math.Abs(p.Y-y)+Math.Abs(p.X-x);
                    if(d<distance){distance=d;hit=new Point(x,y);}
                    left=x+1;
                    if(x>=p.X)break;
                }
            }
            if(distance==Int32.MaxValue)return Rectangle.Empty;
            line=InkLine(area,hit,paper);
            if(!line.Contains(p)){line=Rectangle.Empty;return Rectangle.Empty;}
            if(!group || line.Height<11 || line.Height>82 || line.Width<line.Height*2)return Rectangle.Empty;
            var block=new Passage{Pane=pane,Bounds=line};
            block.Lines.Add(line);
            bool shortBlock=ExtendLines(area,paper,line,block,-1) && ExtendLines(area,paper,line,block,1);
            if(!shortBlock || block.Lines.Count==1)block.Bounds=Rectangle.Empty;
            if(passages.Count==48)passages.RemoveAt(0);
            passages.Add(block);
            return block.Bounds;
        }
    }
}
