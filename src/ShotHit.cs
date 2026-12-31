using System;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace Rossi
{
    internal sealed partial class ShotMark
    {
        Rectangle LabelBounds
        {
            get{
                if(extent.IsEmpty && !string.IsNullOrEmpty(Text)){
                    using(var g=Graphics.FromHwnd(IntPtr.Zero))
                    using(var face=new Font("Microsoft YaHei UI",FontSize(Width),FontStyle.Bold,GraphicsUnit.Pixel))
                    using(var format=StringFormat.GenericTypographic){
                        var size=Size.Ceiling(g.MeasureString(Text,face,PointF.Empty,format));
                        extent=new Rectangle(Start,size);
                    }
                }
                return extent;
            }
        }
        internal ShotMark Update(Point movement,Color color,int size,string text=null)
        {
            var first=Start;first.Offset(movement);
            var next=new ShotMark(Tool,first,color,size){Number=Number,Text=text??Text};
            next.End=End;next.End.Offset(movement);
            if(points!=null){
                for(int j=1;j<points.Count;j++){
                    var p=points[j];p.Offset(movement);next.points.Add(p);
                }
                next.extent=extent;next.extent.Offset(movement);
            }
            return next;
        }
        internal Rectangle ObjectBox{
            get{
                if(Tool==ShotTool.Label)return LabelBounds;
                if(Tool==ShotTool.Number){
                    int r=Math.Max(6,(Width+1)/2);
                    return new Rectangle(Start.X-r,Start.Y-r,r*2,r*2);
                }
                if(Tool==ShotTool.Cover)return Rectangle.FromLTRB(Math.Min(Start.X,End.X),Math.Min(Start.Y,End.Y),
                    Math.Max(Start.X,End.X)+1,Math.Max(Start.Y,End.Y)+1);
                if(Tool==ShotTool.Arrow){
                    var pts=ArrowShape(Start,End,Width);
                    if(pts!=null)using(var path=new GraphicsPath()){path.AddPolygon(pts);return Rectangle.Ceiling(path.GetBounds());}
                }
                return Bounds;
            }
        }
        internal bool Contains(Point p,int tolerance)
        {
            if(!Rectangle.Inflate(Bounds,tolerance,tolerance).Contains(p))return false;
            if(Tool==ShotTool.Label || Tool==ShotTool.Cover)return Rectangle.Inflate(ObjectBox,tolerance,tolerance).Contains(p);
            if(Tool==ShotTool.Number){
                double x=p.X-Start.X,y=p.Y-Start.Y,r=Width/2.0+tolerance;
                return x*x+y*y<=r*r;
            }
            using(var path=new GraphicsPath())
            using(var pen=new Pen(Color.Black,Width+tolerance*2)){
                var r=Rectangle.FromLTRB(Math.Min(Start.X,End.X),Math.Min(Start.Y,End.Y),
                    Math.Max(Start.X,End.X),Math.Max(Start.Y,End.Y));
                switch(Tool){
                    case ShotTool.Ellipse:if(r.Width<1 || r.Height<1)return false;path.AddEllipse(r);break;
                    case ShotTool.Box:path.AddRectangle(r);break;
                    case ShotTool.Arrow:
                        var shape=ArrowShape(Start,End,Width);
                        if(shape==null)return false;
                        path.AddPolygon(shape);if(path.IsVisible(p))return true;break;
                    case ShotTool.Pen:
                        if(points.Count==1)return true;
                        if(stroke==null)stroke=points.ToArray();
                        path.AddLines(stroke);break;
                    default:path.AddLine(Start,End);break;
                }
                pen.StartCap=pen.EndCap=LineCap.Round;
                return path.IsOutlineVisible(p,pen);
            }
        }
    }
}
