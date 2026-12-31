using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Runtime.InteropServices;

namespace Rossi
{
    internal enum ShotTool { Select, Box, Ellipse, Arrow, Line, Pen, Number, Label, Cover }

    internal sealed partial class ShotMark
    {
        internal readonly ShotTool Tool;
        internal readonly Point Start;
        internal readonly Color Color;
        internal readonly int Width;
        internal Point End;
        internal int Number;
        internal string Text;
        readonly List<Point> points;
        Point[] stroke;
        Rectangle extent;
        internal ShotMark(ShotTool tool,Point start,Color color,int width)
        {
            Tool=tool;Start=End=start;Color=color;Width=width;
            if(tool==ShotTool.Pen){
                points=new List<Point>{start};
                extent=new Rectangle(start,new Size(1,1));
            }
        }
        internal void Continue(Point next,bool constrain,Rectangle limits)
        {
            if(constrain){
                bool line=Tool==ShotTool.Line || Tool==ShotTool.Arrow;
                if(line)next=ShotGeometry.SnapLine(Start,next);
                next=ShotGeometry.Limit(next,limits);
                if(Tool==ShotTool.Box || Tool==ShotTool.Ellipse || line && next.X!=Start.X && next.Y!=Start.Y){
                    int side=Math.Min(Math.Abs(next.X-Start.X),Math.Abs(next.Y-Start.Y));
                    next=new Point(Start.X+side*Math.Sign(next.X-Start.X),Start.Y+side*Math.Sign(next.Y-Start.Y));
                }
            }
            next=ShotGeometry.Limit(next,limits);
            if(points!=null && End!=next){
                points.Add(next);extent=Rectangle.Union(extent,new Rectangle(next,new Size(1,1)));
                stroke=null;
            }
            End=next;
        }
        // A style value is a source-pixel measurement: stroke width, badge
        // diameter, or text em size, depending on the active tool.
        internal static float FontSize(int width){return Math.Max(8,width);}
        internal static Color Contrast(Color color)
        {
            return color.R*299+color.G*587+color.B*114>=158000?Color.FromArgb(25,26,29):Color.White;
        }
        internal static PointF[] ArrowShape(PointF from,PointF to,float width)
        {
            float dx=to.X-from.X,dy=to.Y-from.Y;
            float len=(float)Math.Sqrt(dx*dx+dy*dy);
            if(len<.5f)return null;
            float u=dx/len,v=dy/len;
            float h=Math.Min(len*.52f,width*6.3f+Math.Min(width*3f,len*.045f));
            float wing=h*.48f,neck=h*.16f,tail=Math.Min(neck,Math.Max(.32f,neck*.075f));
            float x=to.X-u*h,y=to.Y-v*h,ax=to.X-u*h*.73f,ay=to.Y-v*h*.73f;
            return new[]{to,new PointF(x-v*wing,y+u*wing),new PointF(ax-v*neck,ay+u*neck),
                new PointF(from.X-v*tail,from.Y+u*tail),new PointF(from.X+v*tail,from.Y-u*tail),
                new PointF(ax+v*neck,ay-u*neck),new PointF(x+v*wing,y-u*wing)};
        }
        internal static void Badge(Graphics g,PointF at,float diameter,Color ink,int number,bool preview=false)
        {
            float r=diameter*.5f;
            var fore=Contrast(ink);
            Glass.Dot(g,preview?Color.FromArgb(172,ink):ink,at.X,at.Y,r);
            using(var outline=new Pen(Color.FromArgb(fore==Color.White?215:92,fore),Math.Max(1,r*.084f)))
                g.DrawEllipse(outline,at.X-r,at.Y-r,diameter,diameter);
            using(var family=new FontFamily("Segoe UI"))
            using(var glyph=new GraphicsPath())
            using(var fmt=StringFormat.GenericTypographic)
            using(var brush=new SolidBrush(fore))
            using(var m=new Matrix()){
                glyph.AddString(number.ToString(),family,(int)FontStyle.Bold,100,Point.Empty,fmt);
                var bounds=glyph.GetBounds();
                float s=Math.Min(diameter*.74f/Math.Max(1,bounds.Width),diameter*.54f/Math.Max(1,bounds.Height));
                m.Translate(at.X,at.Y);m.Scale(s,s);m.Translate(-bounds.X-bounds.Width/2,-bounds.Y-bounds.Height/2);
                glyph.Transform(m);g.FillPath(brush,glyph);
            }
        }
        internal Rectangle Bounds
        {
            get{
                if(Tool==ShotTool.Label)return LabelBounds;
                var r=points!=null?extent:Rectangle.FromLTRB(Math.Min(Start.X,End.X),Math.Min(Start.Y,End.Y),
                                                            Math.Max(Start.X,End.X)+1,Math.Max(Start.Y,End.Y)+1);
                int pad=Tool==ShotTool.Number?Math.Max(6,Width/2)+4:Tool==ShotTool.Arrow?5+Width*5:Width+1;
                return Rectangle.Inflate(r,pad,pad);
            }
        }
        internal void Draw(Graphics g)
        {
            int x=Math.Min(Start.X,End.X),y=Math.Min(Start.Y,End.Y);
            int w=Math.Abs(End.X-Start.X),h=Math.Abs(End.Y-Start.Y);
            using(var p=new Pen(Color,Width))
            using(var b=new SolidBrush(Color)){
                p.LineJoin=LineJoin.Round;p.StartCap=p.EndCap=LineCap.Round;
                switch(Tool){
                    case ShotTool.Box:if(w>0 && h>0)g.DrawRectangle(p,x,y,w,h);break;
                    case ShotTool.Ellipse:if(w>0 && h>0)g.DrawEllipse(p,x,y,w,h);break;
                    case ShotTool.Arrow:
                        var shape=ArrowShape(Start,End,Width);
                        if(shape!=null)g.FillPolygon(b,shape);
                        break;
                    case ShotTool.Line:g.DrawLine(p,Start,End);break;
                    case ShotTool.Pen:
                        if(points.Count<=1)Glass.Dot(g,Color,Start.X,Start.Y,Width*.5f);
                        else{if(stroke==null)stroke=points.ToArray();g.DrawLines(p,stroke);}
                        break;
                    case ShotTool.Number:
                        Badge(g,Start,Math.Max(12,Width),Color,Number);
                        break;
                    case ShotTool.Label:
                        if(!String.IsNullOrEmpty(Text))
                            using(var font=new Font("Microsoft YaHei UI",FontSize(Width),FontStyle.Bold,GraphicsUnit.Pixel))
                            using(var fmt=StringFormat.GenericTypographic)
                                g.DrawString(Text,font,b,Start.X,Start.Y,fmt);
                        break;
                    case ShotTool.Cover:
                        var mode=g.SmoothingMode;
                        g.SmoothingMode=SmoothingMode.None;
                        g.FillRectangle(b,x,y,w+1,h+1);
                        g.SmoothingMode=mode;break;
                }
            }
        }
    }

    internal sealed class ShotDocument
    {
        // The owner of the screen buffer owns Source. Markup is kept as
        // geometry, never a second screen-sized bitmap per undo step.
        internal readonly Bitmap Source;
        internal Rectangle Area;
        internal int Radius;
        readonly List<ShotMark> marks=new List<ShotMark>();
        // Undo records store mark references only; moving an object does
        // not duplicate the desktop bitmap or flatten underlying artwork.
        sealed class Change
        {
            internal int Index;
            internal ShotMark Before,After;
        }
        readonly Stack<Change> undo=new Stack<Change>(),redo=new Stack<Change>();
        internal int NextNumber {get;private set;}
        internal bool HasMarks {get{return marks.Count!=0;}}
        internal bool CanUndo {get{return undo.Count!=0;}}
        internal bool CanRedo {get{return redo.Count!=0;}}
        internal ShotDocument(Bitmap source)
        {
            Source=source;Area=new Rectangle(Point.Empty,source.Size);NextNumber=1;
        }
        internal void Add(ShotMark mark)
        {
            if(mark.Tool==ShotTool.Number)mark.Number=NextNumber;
            Apply(new Change{Index=marks.Count,After=mark});
        }
        internal ShotMark At(Point point,ShotTool tool,int tolerance)
        {
            for(int i=marks.Count-1;i>=0;i--){
                var item=marks[i];
                if((tool==ShotTool.Select || tool==item.Tool) && item.Contains(point,tolerance))return item;
            }
            return null;
        }
        internal void Replace(ShotMark original,ShotMark replacement)
        {
            int i=marks.IndexOf(original);
            if(i>=0 && original!=replacement)Apply(new Change{Index=i,Before=original,After=replacement});
        }
        void Apply(Change change)
        {
            Update(change,true);undo.Push(change);redo.Clear();
        }
        void Update(Change change,bool forward)
        {
            var old=forward?change.Before:change.After;
            var current=forward?change.After:change.Before;
            if(old==null)marks.Insert(change.Index,current);
            else if(current==null)marks.RemoveAt(change.Index);
            else marks[change.Index]=current;
            if(old!=null && old.Tool==ShotTool.Number || current!=null && current.Tool==ShotTool.Number){
                NextNumber=1;
                foreach(var mark in marks)if(mark.Tool==ShotTool.Number)NextNumber=Math.Max(NextNumber,mark.Number+1);
            }
        }
        internal void Undo()
        {
            if(!CanUndo)return;
            var m=undo.Pop();Update(m,false);redo.Push(m);
        }
        internal void Redo()
        {
            if(!CanRedo)return;
            var m=redo.Pop();Update(m,true);undo.Push(m);
        }
        internal void Paint(Graphics g,ShotMark draft,ShotMark hidden=null,Point? move=null)
        {
            if(marks.Count==0 && draft==null)return;
            var state=g.Save();
            g.SetClip(Area,CombineMode.Intersect);
            g.SmoothingMode=SmoothingMode.AntiAlias;
            g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
            foreach(var mark in marks){
                if(mark!=hidden){
                    if(g.IsVisible(mark.Bounds))mark.Draw(g);
                }
                else if(move.HasValue){
                    var layer=g.Save();
                    g.TranslateTransform(move.Value.X,move.Value.Y);mark.Draw(g);g.Restore(layer);
                }
            }
            if(draft!=null && g.IsVisible(draft.Bounds))draft.Draw(g);
            g.Restore(state);
        }
        internal Bitmap Render()
        {
            var b=new Bitmap(Area.Width,Area.Height,PixelFormat.Format32bppArgb);
            try{
                using(var g=Graphics.FromImage(b)){
                    g.CompositingMode=CompositingMode.SourceCopy;
                    g.DrawImageUnscaled(Source,-Area.X,-Area.Y);
                    g.CompositingMode=CompositingMode.SourceOver;
                    g.TranslateTransform(-Area.X,-Area.Y);
                    Paint(g,null);
                }
                if(Radius>0)Round(b,Radius);
                return b;
            }
            catch{b.Dispose();throw;}
        }
        // Only the four corner patches change. Preserve exact interior pixels
        // and clear RGB together with alpha outside the mask.
        internal static unsafe void Round(Bitmap b,int radius)
        {
            int w=b.Width,h=b.Height,r=Math.Min(Math.Min(w,h)/2,radius);
            if(r<1)return;
            var pixels=b.LockBits(new Rectangle(0,0,w,h),ImageLockMode.ReadWrite,PixelFormat.Format32bppArgb);
            try{
                for(int y=0;y<r;y++){
                    double dy=r-y-.5;
                    uint* top=(uint*)((byte*)pixels.Scan0+y*pixels.Stride);
                    uint* bottom=(uint*)((byte*)pixels.Scan0+(h-1-y)*pixels.Stride);
                    for(int x=0;x<r;x++){
                        double dx=r-x-.5;
                        double coverage=r+.5-Math.Sqrt(dx*dx+dy*dy);
                        if(coverage>=1)break;
                        int right=w-1-x;
                        if(coverage<=0)top[x]=top[right]=bottom[x]=bottom[right]=0;
                        else{
                            uint mask=0x00ffffff|((uint)Math.Round(coverage*255)<<24);
                            top[x]&=mask;top[right]&=mask;bottom[x]&=mask;bottom[right]&=mask;
                        }
                    }
                }
            }
            finally{b.UnlockBits(pixels);}
        }
    }
}
