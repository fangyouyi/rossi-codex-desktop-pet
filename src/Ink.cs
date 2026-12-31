using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;

namespace Rossi
{
    internal static class Ink
    {
        internal static Color Alpha(Color c,float opacity){return Color.FromArgb(Math.Max(0,Math.Min(255,(int)Math.Round(c.A*opacity))),c);}
        internal static Color Text(bool dark){return dark?Color.FromArgb(248,248,247):Color.FromArgb(38,38,38);}
        internal static Color Sub(bool dark){return dark?Color.FromArgb(208,208,207):Color.FromArgb(92,92,90);}
        internal static Color Signal(bool dark){return dark?Color.FromArgb(255,129,122):Color.FromArgb(211,59,51);}
        internal static void Line(Graphics g,Color ink,float weight,float x,float y,float endX,float endY)
        {
            using(var p=new Pen(ink,weight)){p.StartCap=p.EndCap=LineCap.Round;g.DrawLine(p,x,y,endX,endY);}
        }
        internal static void Icon(Graphics g,string name,float x,float y,Color ink,float size)
        {
            var before=g.Save();
            g.TranslateTransform(x,y);g.ScaleTransform(size/20f,size/20f);
            g.SmoothingMode=SmoothingMode.AntiAlias;
            using(var p=new Pen(ink,1.66f))
            {
                p.StartCap=p.EndCap=LineCap.Round;p.LineJoin=LineJoin.Round;
                switch(name){
                    case "camera":
                        g.DrawLines(p,new[]{new Point(-8,-3),new Point(-5,-3),new Point(-3,-6),new Point(3,-6),new Point(5,-3),new Point(8,-3),new Point(8,6),new Point(-8,6),new Point(-8,-3)});
                        g.DrawEllipse(p,-3,-1.8f,6,6);break;
                    case "pin":case "pinned":
                        g.RotateTransform(name=="pin"?36:0);
                        var ps=new[]{new PointF(-4,-7),new PointF(4,-7),new PointF(3,-6),new PointF(3,-1),new PointF(6,2),new PointF(-6,2),new PointF(-3,-1),new PointF(-3,-6)};
                        if(name=="pinned")using(var b=new SolidBrush(ink))g.FillPolygon(b,ps);
                        g.DrawPolygon(p,ps);g.DrawLine(p,0,2,0,8);break;
                    case "close":g.DrawLine(p,-5,-5,5,5);g.DrawLine(p,-5,5,5,-5);break;
                    case "plus":g.DrawLine(p,-6,0,6,0);g.DrawLine(p,0,-6,0,6);break;
                    case "minus":g.DrawLine(p,-5,0,5,0);break;
                    case "upRight":g.DrawLine(p,-5,5,5,-5);g.DrawLine(p,-4,-5,5,-5);g.DrawLine(p,5,-5,5,4);break;
                    case "next":case "back":
                        if(name=="back")g.ScaleTransform(-1,1);
                        g.DrawLines(p,new[]{new Point(-2,-5),new Point(3,0),new Point(-2,5)});break;
                    case "sun":
                        g.DrawEllipse(p,-4,-4,8,8);
                        for(int i=0;i<8;i++){g.DrawLine(p,0,-6.5f,0,-8.3f);g.RotateTransform(45);}break;
                    case "moon":
                        using(var path=new GraphicsPath()){
                            path.AddBezier(-1,-7,-12,-5,-7,10,3,7);path.AddBezier(3,7,6,6,7,4,7,2);
                            path.AddBezier(7,2,1,4,-3,-2,-1,-7);g.DrawPath(p,path);
                        }break;
                    case "eye": case "hide":
                        g.DrawBezier(p,-8,0,-4,-7,4,-7,8,0);g.DrawBezier(p,-8,0,-4,7,4,7,8,0);
                        g.DrawEllipse(p,-2.3f,-2.3f,4.6f,4.6f);
                        if(name=="hide")g.DrawLine(p,-7,-7,7,7);break;
                    case "reply":
                        g.DrawLines(p,new[]{new Point(-3,-6),new Point(-8,-1),new Point(-3,4)});
                        g.DrawBezier(p,-8,-1,3,-1,6,-1,7,6);break;
                    case "jump":case "chat":
                        g.DrawArc(p,-7,-6.5f,14,12,143,305);
                        g.DrawLines(p,new[]{new PointF(-5.5f,3.2f),new PointF(-6.5f,7),new PointF(.5f,5.6f)});
                        for(int i=-1;i<2;i++)Glass.Dot(g,ink,i*3.15f,-.5f,.96f);break;
                    case "shield":
                        g.DrawLines(p,new[]{new Point(0,-8),new Point(7,-5),new Point(6,2),new Point(4,5),new Point(0,8),new Point(-4,5),new Point(-6,2),new Point(-7,-5),new Point(0,-8)});
                        g.DrawLines(p,new[]{new Point(-3,0),new Point(-1,2),new Point(3,-2)});break;
                    case "clock":g.DrawEllipse(p,-7,-7,14,14);g.DrawLine(p,0,-4,0,0);g.DrawLine(p,0,0,3,2);break;
                    case "history":
                        g.DrawArc(p,-7,-7,14,14,202,302);g.DrawLine(p,-7,-7,-7,-2);g.DrawLine(p,-7,-2,-3,-2);
                        g.DrawLine(p,0,-3,0,0);g.DrawLine(p,0,0,3,2);break;
                    case "locate":
                        g.DrawEllipse(p,-6,-6,12,12);Glass.Dot(g,ink,0,0,2);
                        for(int i=0;i<4;i++){g.DrawLine(p,0,-5,0,-8);g.RotateTransform(90);}break;
                    case "pointer":
                        g.DrawPolygon(p,new[]{new Point(-6,-8),new Point(7,-1),new Point(2,1),new Point(6,6),new Point(3,8),new Point(-1,3),new Point(-4,7)});break;
                    case "exit":g.DrawArc(p,-7,-6,14,14,-57,294);g.DrawLine(p,0,-8,0,0);break;
                    case "stack":
                        g.DrawPolygon(p,new[]{new Point(-8,-2),new Point(0,-6),new Point(8,-2),new Point(0,2)});
                        g.DrawLines(p,new[]{new Point(-8,2),new Point(0,6),new Point(8,2)});break;
                    case "terminal":
                        g.DrawLines(p,new[]{new Point(-7,-5),new Point(-2,0),new Point(-7,5)});
                        g.DrawLine(p,1,5,7,5);break;
                    case "tick":g.DrawLines(p,new[]{new Point(-6,0),new Point(-2,4),new Point(6,-5)});break;
                    case "stand":
                        Glass.Dot(g,ink,0,-6.6f,1.85f);
                        g.DrawLine(p,0,-2.6f,0,2);
                        g.DrawLine(p,-6,-4.5f,0,-2);g.DrawLine(p,0,-2,6,-4.5f);
                        g.DrawLine(p,0,1,-3.4f,7);g.DrawLine(p,0,1,3.4f,7);break;
                    case "focus":
                        g.DrawArc(p,-6.5f,-5.5f,13,13,-90,360);
                        g.DrawLine(p,0,-2,0,1);g.DrawLine(p,0,1,3,-1);g.DrawLine(p,-2,-8,2,-8);break;
                    case "pause":
                        g.DrawLine(p,-3,-5,-3,5);g.DrawLine(p,3,-5,3,5);break;
                    case "play":
                        using(var b=new SolidBrush(ink))g.FillPolygon(b,new[]{new Point(-4,-6),new Point(6,0),new Point(-4,6)});break;
                    case "file":
                        g.DrawPolygon(p,new[]{new Point(-5,-7),new Point(1,-7),new Point(6,-2),new Point(6,7),new Point(-5,7)});
                        g.DrawLine(p,1,-7,1,-2);g.DrawLine(p,1,-2,6,-2);g.DrawLine(p,-2,2,3,2);break;
                    case "gear":
                        g.DrawEllipse(p,-5.6f,-5.6f,11.2f,11.2f);g.DrawEllipse(p,-1.7f,-1.7f,3.4f,3.4f);
                        for(int i=0;i<8;i++){g.DrawLine(p,0,-5.8f,0,-7.6f);g.RotateTransform(45);}break;
                }
            }
            g.Restore(before);
        }
    }
}
