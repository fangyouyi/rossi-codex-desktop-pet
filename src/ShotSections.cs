using System;
using System.Collections.Generic;
using System.Drawing;

namespace Rossi
{
    internal sealed partial class ShotFrame
    {
        // Split at separators that run all the way across their parent. A
        // sidebar often begins below a header, so make a second pass inside
        // the chosen half. A stack of parallel rules belongs to a list.
        bool Divider(Rectangle pane,bool vertical,int at)
        {
            int begin=vertical?pane.Top:pane.Left;
            int size=vertical?pane.Height:pane.Width;
            int inset=Math.Min(3,size/29);
            if(vertical){
                if(!Boundary(at,begin+inset,true) || !Boundary(at,begin+size-1-inset,true))return false;
            }else if(!Boundary(begin+inset,at,false) || !Boundary(begin+size-1-inset,at,false))return false;
            return Supported(vertical,at,begin,begin+size);
        }
        int[] Cuts(Rectangle pane,bool vertical)
        {
            int begin=vertical?pane.Left:pane.Top,limit=vertical?pane.Right:pane.Bottom;
            var result=new List<int>(4){begin};
            for(int at=begin+23;at<limit-22;at++){
                if(!Divider(pane,vertical,at))continue;
                if(at-result[result.Count-1]>8)result.Add(at);
                if(result.Count>7)return null;
            }
            if(result.Count==1)return null;
            if(!vertical && result.Count>3){
                for(int i=3;i<result.Count;i++){
                    int step=result[i]-result[i-1];
                    if(step>=15 && Math.Abs(result[i-1]-result[i-2]-step)<=step/9+1)return null;
                }
            }
            result.Add(limit);return result.ToArray();
        }
        Rectangle[] Split(Rectangle pane)
        {
            if(pane.Width<114 || pane.Height<75)return null;
            var cuts=Cuts(pane,false);
            bool vertical=cuts==null;
            if(vertical)cuts=Cuts(pane,true);
            if(cuts==null)return null;
            var parts=new Rectangle[cuts.Length-1];
            for(int k=0;k<parts.Length;k++){
                parts[k]=vertical?Rectangle.FromLTRB(cuts[k],pane.Top,cuts[k+1],pane.Bottom):
                    Rectangle.FromLTRB(pane.Left,cuts[k],pane.Right,cuts[k+1]);
            }
            return parts;
        }
        // A selected file can have a solid fill with two full-width
        // edges. Do not split its list into three panels if those edges
        // match exactly one row in a repeated icon/label layout.
        Bands HighlightedRow(Rectangle pane,Rectangle[] parts)
        {
            if(parts==null || parts.Length>3 || parts[0].Width!=pane.Width ||
               pane.Width<140 || pane.Width>1100 || pane.Height<100 || pane.Height>6400)return null;
            Bands rows=null;
            foreach(var part in parts){
                if(part.Height<18 || part.Height>98 || part.Height*4>pane.Height)continue;
                if(rows==null)rows=FindGaps(pane);
                if(rows==null)break;
                for(int i=1;i<rows.Limits.Length;i++)
                    if(Math.Abs(part.Top-rows.Limits[i-1])<=3 &&
                       Math.Abs(part.Bottom-rows.Limits[i])<=3)return rows;
            }
            return null;
        }
        Rectangle Section(Rectangle root,Point p,Lines layout,List<Rectangle> ancestors)
        {
            var pane=root;
            for(int depth=0;depth<7;depth++){
                Rectangle[] parts;
                if(!layout.Splits.TryGetValue(pane,out parts)){
                    if(layout.Splits.Count>=64)break;
                    parts=Split(pane);
                    var rows=HighlightedRow(pane,parts);
                    if(rows!=null){layout.Groups.Add(rows);parts=null;}
                    layout.Splits.Add(pane,parts);
                }
                if(parts==null)break;
                // Preserve intermediate work areas. Suppress a near-identical
                // parent which only removes a single thin title/status strip.
                if(pane!=root && !(pane.Width==root.Width && pane.Height*7>=root.Height*6))ancestors.Add(pane);
                foreach(var r in parts)if(r.Contains(p)){pane=r;break;}
            }
            return pane;
        }

        struct Side
        {
            internal int At,Start,End;
            internal bool Fits(int low,int high)
            {
                int cap1=Start-low,cap2=high-End;
                int limit=Math.Min(72,(high-low)/3+3);
                return cap1>=-4 && cap1<=limit && cap2>=-4 && cap2<=limit &&
                       Math.Abs(cap1-cap2)<=Math.Max(11,Math.Min(cap1,cap2)/2);
            }
        }
        bool TrackEdge(bool vertical,int edge,int t)
        {
            if(vertical)return Boundary(edge,t,true) || Boundary(edge-1,t,true) || Boundary(edge+1,t,true);
            return Boundary(t,edge,false) || Boundary(t,edge-1,false) || Boundary(t,edge+1,false);
        }
        List<Side> Sides(Rectangle pane,Point p,List<int> edges,bool vertical)
        {
            int middle=vertical?p.Y:p.X;
            int a=vertical?pane.Top:pane.Left,b=vertical?pane.Bottom:pane.Right;
            int max=vertical?Size.Width:Size.Height;
            var sides=new List<Side>(edges.Count);
            foreach(int edge in edges){
                if(edge<2 || edge>=max-1 || edge<=(vertical?pane.Left:pane.Top) ||
                    edge>=(vertical?pane.Right:pane.Bottom))continue;
                int start=middle;
                if(!TrackEdge(vertical,edge,start)){
                    int k;
                    for(k=1;k<=36;k++){
                        if(middle-k>=a && TrackEdge(vertical,edge,middle-k)){start=middle-k;break;}
                        if(middle+k<b && TrackEdge(vertical,edge,middle+k)){start=middle+k;break;}
                    }
                    if(k>36)continue;
                }
                int lo=start,hi=start;
                for(int j=start-1;j>=a && lo-j<=2;j--)if(TrackEdge(vertical,edge,j))lo=j;
                for(int j=start+1;j<b && j-hi<=2;j++)if(TrackEdge(vertical,edge,j))hi=j;
                if(hi-lo>=10)sides.Add(new Side{At=edge,Start=lo,End=hi+1});
            }
            return sides;
        }
        // Match the ends of four actual line segments. This rejects a box
        // formed from different cards across a narrow gutter or several rows.
        List<Rectangle> Cards(Rectangle pane,Point p,List<int> up=null,List<int> down=null)
        {
            var left=Sides(pane,p,Fences(pane,p,true,-1),true);
            var right=Sides(pane,p,Fences(pane,p,true,1),true);
            if(up==null)up=Fences(pane,p,false,-1);
            if(down==null)down=Fences(pane,p,false,1);
            var top=Sides(pane,p,up,false);var bottom=Sides(pane,p,down,false);
            var hits=new List<Rectangle>(3);
            foreach(var l in left)foreach(var r in right){
                if(r.At-l.At<24)continue;
                foreach(var t in top){
                    if(!t.Fits(l.At,r.At))continue;
                    foreach(var b in bottom){
                        if(b.At-t.At<18 || !b.Fits(l.At,r.At) || !l.Fits(t.At,b.At) || !r.Fits(t.At,b.At))continue;
                        int vertical=2*(b.At-t.At)-(l.End-l.Start)-(r.End-r.Start);
                        int horizontal=2*(r.At-l.At)-(t.End-t.Start)-(b.End-b.Start);
                        if(Math.Abs(vertical-horizontal)>40)continue;
                        hits.Add(Rectangle.FromLTRB(l.At,t.At,r.At,b.At));
                    }
                }
            }
            RoundedButtons(pane,p,up,down,hits);
            // A second shadow contour and the near edge of the next tile
            // are not useful extra wheel stops for the same item.
            hits.Sort((a,b)=>((long)a.Width*a.Height).CompareTo((long)b.Width*b.Height));
            for(int i=0;i<hits.Count;i++)for(int j=hits.Count-1;j>i;j--){
                var a=hits[i];var b=hits[j];
                if(Math.Abs(a.Left-b.Left)<=7 && Math.Abs(a.Right-b.Right)<=7 &&
                   Math.Abs(a.Top-b.Top)<=a.Height/4 && Math.Abs(a.Bottom-b.Bottom)<=a.Height/4)
                    hits.RemoveAt(j);
            }
            return hits;
        }
        // Labels and avatars retain the row as the default. An independently
        // enclosed action inside the row is a better first hit. Probe the
        // short axis first so movement along a plain list stays inexpensive.
        internal Rectangle RowAction(Rectangle row,Point p)
        {
            row=Rectangle.Intersect(row,new Rectangle(Point.Empty,Size));
            if(scan==IntPtr.Zero || row.Height<21 || row.Width<48 || !row.Contains(p))return Rectangle.Empty;
            int reach=Math.Min(720,Math.Max(200,row.Height*7));
            var area=Rectangle.Intersect(row,new Rectangle(p.X-reach,row.Y,2*reach+1,row.Height));
            var up=Fences(area,p,false,-1);
            if(up.Count<2)return Rectangle.Empty;
            var down=Fences(area,p,false,1);
            if(down.Count<2)return Rectangle.Empty;
            foreach(var box in Cards(area,p,up,down)){
                if(box.Width*2>=box.Height*3 && box.Width*5<=row.Width*4 && box.Height>=18)
                    return box;
            }
            return Rectangle.Empty;
        }
    }
}
