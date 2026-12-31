using System;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace Rossi
{
    // The same silhouette follows a conversation from the strip to its card
    // and the settings panel. No change in state is conveyed by color alone.
    internal static class ConversationMark
    {
        internal static Color Label(Entry e,bool dark)
        {
            if(e.Historical)return Ink.Sub(dark);
            switch(e.Mode){
                case ActionKind.Waiting:return dark?Color.FromArgb(255,163,154):Color.FromArgb(161,39,35);
                case ActionKind.Failed:return dark?Color.FromArgb(255,193,113):Color.FromArgb(139,66,5);
                case ActionKind.Finished:return dark?Color.FromArgb(124,230,183):Color.FromArgb(4,104,73);
                default:return Ink.Text(dark);
            }
        }

        static Color Tint(Entry e,bool dark)
        {
            if(!e.Historical){
                switch(e.Mode){
                    case ActionKind.Waiting:return Color.FromArgb(236,65,60);
                    case ActionKind.Failed:return Color.FromArgb(247,145,25);
                    case ActionKind.Finished:return Color.FromArgb(12,175,119);
                }
            }
            return dark?Color.FromArgb(140,140,139):Color.White;
        }

        internal static void Draw(Graphics g,NativeLenses lenses,Entry e,bool dark,float x,float y,float size,float alpha)
        {
            float left=x-size/2,top=y-size/2,radius=size*.36f;
            Color tint=Tint(e,dark);
            var box=new RectangleF(left,top,size,size);
            using(var outline=Glass.Rounded(box,radius))
            using(var wash=new LinearGradientBrush(box,Ink.Alpha(tint,alpha*(dark?.28f:.25f)),
                Ink.Alpha(tint,alpha*(dark?.54f:.52f)),65f))g.FillPath(wash,outline);
            lenses.Plate(g,dark,LensKind.Selected,left,top,size,size,radius,opacity:alpha*(dark?.86f:.62f));
            Color ink=Ink.Alpha(dark && !e.Historical?Color.White:Label(e,dark),alpha);
            float side=size>28?23:19;
            if(e.Historical){Ink.Icon(g,"history",x,y,ink,side);return;}
            if(e.Mode==ActionKind.Waiting && e.Approval){Ink.Icon(g,"shield",x,y,ink,side);return;}
            var state=g.Save();
            g.TranslateTransform(x,y);g.ScaleTransform(side/20,side/20);
            using(var p=new Pen(ink,1.9f)){
                p.StartCap=p.EndCap=LineCap.Round;p.LineJoin=LineJoin.Round;
                switch(e.Mode){
                    case ActionKind.Waiting:
                        p.Width=2.5f;
                        g.DrawBezier(p,-4.4f,-3.9f,-3.5f,-9.1f,4.6f,-8.6f,4.6f,-3.6f);
                        g.DrawBezier(p,4.6f,-3.6f,4.6f,-.4f,0,-.5f,0,2.4f);
                        Glass.Dot(g,ink,0,6.8f,1.55f);
                        break;
                    case ActionKind.Finished:
                        using(var path=Glass.Rounded(new RectangleF(-8,-6,16,12),2.2f))g.DrawPath(p,path);
                        g.DrawLines(p,new[]{new PointF(-7.4f,-4.6f),new PointF(0,1.1f),new PointF(7.4f,-4.6f)});
                        break;
                    case ActionKind.Failed:
                        g.DrawPolygon(p,new[]{new PointF(0,-8),new PointF(8.4f,7),new PointF(-8.4f,7)});
                        g.DrawLine(p,0,-2.1f,0,1);
                        Glass.Dot(g,ink,0,4,1);
                        break;
                    case ActionKind.Reviewing:Magnifier(g,ink,0,0);break;
                    case ActionKind.Working:Wave(g,ink,0,0,0);break;
                    default:Ink.Icon(g,"history",0,0,ink,19);break;
                }
            }
            g.Restore(state);
        }

        internal static void Magnifier(Graphics g,Color ink,float x,float y)
        {
            using(var p=new Pen(ink,1.9f))g.DrawEllipse(p,x-7,y-7,11,11);
            Ink.Line(g,ink,2.6f,x+3,y+3,x+7,y+7);
        }

        // At rest the shape still reads as a waveform, including in eco mode.
        internal static void Wave(Graphics g,Color ink,float x,float y,float phase)
        {
            using(var p=new Pen(ink,2.55f)){
                p.StartCap=p.EndCap=LineCap.Round;
                for(int i=-2;i<=2;i++){
                    float extent=i==0?6.6f:Math.Abs(i)==1?4.1f:1.6f;
                    if(phase!=0)extent*=1+.18f*(float)Math.Sin(phase-i*1.35f);
                    g.DrawLine(p,x+i*4,y-extent,x+i*4,y+extent);
                }
            }
        }
    }
}
