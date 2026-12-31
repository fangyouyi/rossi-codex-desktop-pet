using System;
using System.Collections.Generic;
using System.Drawing;

namespace Rossi
{
    [Flags] internal enum Edge { None=0, Left=1, Top=2, Right=4, Bottom=8, Move=16 }

    // Capture, editing and rendering use physical pixels throughout. Only
    // pointer and UI layout cross the local / virtual desktop boundary.
    internal static class ShotGeometry
    {
        internal static int Fit(int n,int min,int max){return Math.Max(min,Math.Min(max,n));}
        internal static Point Limit(Point p,Rectangle r)
        {
            return new Point(Fit(p.X,r.Left,r.Right-1),Fit(p.Y,r.Top,r.Bottom-1));
        }
        internal static Rectangle Drag(Point a,Point b,Rectangle limits,bool square)
        {
            int x=Fit(b.X,limits.Left,limits.Right),y=Fit(b.Y,limits.Top,limits.Bottom);
            if(square){
                int length=Math.Min(Math.Abs(x-a.X),Math.Abs(y-a.Y));
                x=a.X+Math.Sign(x-a.X)*length;y=a.Y+Math.Sign(y-a.Y)*length;
            }
            return Rectangle.FromLTRB(Math.Min(a.X,x),Math.Min(a.Y,y),Math.Max(a.X,x),Math.Max(a.Y,y));
        }
        internal static Point SnapLine(Point a,Point b)
        {
            double dx=b.X-a.X,dy=b.Y-a.Y;
            double angle=Math.Round(Math.Atan2(dy,dx)*4/Math.PI)*Math.PI/4;
            double length=dx*Math.Cos(angle)+dy*Math.Sin(angle);
            return new Point(a.X+(int)Math.Round(length*Math.Cos(angle)),a.Y+(int)Math.Round(length*Math.Sin(angle)));
        }
        internal static Rectangle Move(Rectangle area,int dx,int dy,Rectangle limits)
        {
            area.X=Fit(area.Left+dx,limits.Left,limits.Right-area.Width);
            area.Y=Fit(area.Top+dy,limits.Top,limits.Bottom-area.Height);
            return area;
        }
        internal static Edge Hit(Rectangle r,Point p,int distance)
        {
            if(!Rectangle.Inflate(r,distance,distance).Contains(p))return Edge.None;
            var edge=Edge.None;
            int l=Math.Abs(r.Left-p.X),t=Math.Abs(r.Top-p.Y),right=Math.Abs(r.Right-p.X),bottom=Math.Abs(r.Bottom-p.Y);
            if(Math.Min(l,right)<=distance)edge|=l<right?Edge.Left:Edge.Right;
            if(Math.Min(t,bottom)<=distance)edge|=t<bottom?Edge.Top:Edge.Bottom;
            return edge==Edge.None?Edge.Move:edge;
        }
        internal static Rectangle Resize(Rectangle r,Edge edge,int dx,int dy,Rectangle limits)
        {
            int l=r.Left,t=r.Top,x=r.Right,y=r.Bottom;
            if((edge&Edge.Left)!=0)l=Fit(l+dx,limits.Left,x-1);
            if((edge&Edge.Right)!=0)x=Fit(x+dx,l+1,limits.Right);
            if((edge&Edge.Top)!=0)t=Fit(t+dy,limits.Top,y-1);
            if((edge&Edge.Bottom)!=0)y=Fit(y+dy,t+1,limits.Bottom);
            return Rectangle.FromLTRB(l,t,x,y);
        }
        internal static Rectangle Window(Point p,IList<Rectangle> windows,IList<Rectangle> monitors)
        {
            foreach(var r in windows)if(r.Contains(p))return r;
            foreach(var r in monitors)if(r.Contains(p))return r;
            return Rectangle.Empty;
        }
        internal static Rectangle Dock(Rectangle r,Size size,Rectangle monitor,int gap)
        {
            int x=Fit(r.Right-size.Width,monitor.Left+gap,monitor.Right-size.Width-gap);
            int y=r.Bottom+gap;
            if(y+size.Height>monitor.Bottom-gap){
                y=r.Top-gap-size.Height;
                if(y<monitor.Top+gap)y=monitor.Bottom-size.Height-gap;
            }
            return new Rectangle(x,y,size.Width,size.Height);
        }
    }
}
