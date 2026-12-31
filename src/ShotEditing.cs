using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace Rossi
{
    internal sealed partial class ShotEditor
    {
        ShotMark chosen,editingLabel,redirection;
        int movingTip;
        Point displacement;
        Point? badgeHint;
        Rectangle hintBounds;
        void HideNumberHint()
        {
            if(!badgeHint.HasValue)return;
            badgeHint=null;Invalidate(hintBounds);
        }
        void PreviewNumber()
        {
            if(!ShowTools || tool!=ShotTool.Number || help || gesture!=Gesture.None || !View.Contains(pointer) ||
               Bar.Hit(pointer)!=ShotCommand.None){
                HideNumberHint();return;
            }
            var p=SourceAt(pointer);
            if(Document.At(p,ShotTool.Number,MarkTolerance)!=null){HideNumberHint();return;}
            var center=BadgeCenter(p,thickness);
            if(badgeHint==center)return;
            HideNumberHint();badgeHint=center;
            int pad=(thickness+1)/2+4;
            hintBounds=Rectangle.Inflate(InView(new Rectangle(center.X-pad,center.Y-pad,2*pad,2*pad)),3,3);
            Invalidate(hintBounds);
        }
        void DrawNumberHint(Graphics g)
        {
            if(!badgeHint.HasValue || !ShowTools || tool!=ShotTool.Number || help || gesture!=Gesture.None)return;
            var state=g.Save();
            g.SetClip(Document.Area,CombineMode.Intersect);g.SmoothingMode=SmoothingMode.AntiAlias;
            ShotMark.Badge(g,badgeHint.Value,thickness,ink,Document.NextNumber,true);
            g.Restore(state);
        }
        int MarkTolerance {get{return Math.Min(20,Math.Max(2,(int)(Px(3)/viewScale)));}}
        int FitSize(int size)
        {
            if(tool==ShotTool.Number)
                size=Math.Min(size,Math.Min(Document.Area.Width,Document.Area.Height)-4);
            return ShotBar.LimitSize(tool,size);
        }
        // Keep the full badge and its outline within the real crop, including
        // round corners. Work in source pixels even on a zoomed long image.
        Point BadgeCenter(Point point,int diameter)
        {
            var crop=Document.Area;
            int padding=(diameter+1)/2+Math.Max(2,(int)Math.Ceiling(diameter*.022));
            int x=crop.Width<=2*padding?crop.Width/2+crop.Left:ShotGeometry.Fit(point.X,crop.Left+padding,crop.Right-padding);
            int y=crop.Height<=2*padding?crop.Height/2+crop.Top:ShotGeometry.Fit(point.Y,crop.Top+padding,crop.Bottom-padding);
            int corner=Math.Min(Document.Radius,Math.Min(crop.Width,crop.Height)/2);
            if(corner>padding){
                int cx=ShotGeometry.Fit(x,crop.Left+corner,crop.Right-corner);
                int cy=ShotGeometry.Fit(y,crop.Top+corner,crop.Bottom-corner);
                double dx=x-cx,dy=y-cy,dist=Math.Sqrt(dx*dx+dy*dy);
                int limit=corner-padding;
                if(dist>limit){x=cx+(int)(dx*limit/dist);y=cy+(int)(dy*limit/dist);}
            }
            return new Point(x,y);
        }
        Point RestrictNumber(ShotMark mark,Point delta,int diameter)
        {
            var p=mark.Start;p.Offset(delta);
            p=BadgeCenter(p,diameter);
            return new Point(p.X-mark.Start.X,p.Y-mark.Start.Y);
        }
        bool PickMark(Point p,int clicks)
        {
            if(!selected || !View.Contains(p) || !Document.HasMarks)return false;
            // With a continuous pen or privacy cover each stroke starts a new
            // mark. V picks any object. Single-object tools pick their own.
            if((tool==ShotTool.Pen || tool==ShotTool.Cover) && chosen==null)return false;
            var mark=chosen!=null && Endpoint(chosen,p)!=0?chosen:Document.At(SourceAt(p),tool,MarkTolerance);
            if(mark==null)return false;
            SetTool(mark.Tool);ink=mark.Color;thickness=mark.Width;
            if(mark.Tool==ShotTool.Label && clicks>1){
                EditExistingLabel(mark);return true;
            }
            chosen=mark;displacement=Point.Empty;Capture=true;
            movingTip=Endpoint(mark,p);
            gesture=Gesture.Object;Cursor=Cursors.SizeAll;
            Invalidate();return true;
        }
        int Endpoint(ShotMark mark,Point p)
        {
            if(mark.Tool!=ShotTool.Line && mark.Tool!=ShotTool.Arrow)return 0;
            var q=SourceAt(p);
            double reach=Px(7)/viewScale;
            double a=Distance2(q,mark.Start),b=Distance2(q,mark.End);
            return Math.Min(a,b)>reach*reach?0:a<b?-1:1;
        }
        static double Distance2(Point a,Point b)
        {
            double dx=a.X-b.X,dy=a.Y-b.Y;
            return dx*dx+dy*dy;
        }
        void Redirect(Point p)
        {
            var previous=redirection??chosen;
            var from=SourceAt(anchor);var to=SourceAt(p);
            var fixedEnd=movingTip<0?chosen.End:chosen.Start;
            var handle=movingTip<0?chosen.Start:chosen.End;
            handle.Offset(to.X-from.X,to.Y-from.Y);
            var line=new ShotMark(chosen.Tool,fixedEnd,chosen.Color,chosen.Width);
            line.Continue(handle,(ModifierKeys&Keys.Shift)!=0,Document.Area);
            if(line.End==fixedEnd)return;
            if(movingTip<0)line=new ShotMark(chosen.Tool,line.End,chosen.Color,chosen.Width){End=fixedEnd};
            if(previous.Start==line.Start && previous.End==line.End)return;
            redirection=line;
            int pad=Px(9);
            Invalidate(Rectangle.Inflate(InView(Rectangle.Union(previous.Bounds,line.Bounds)),pad,pad));
        }
        void EditExistingLabel(ShotMark mark)
        {
            chosen=null;editingLabel=mark;
            BeginLabel(pointer);
            labelAnchor=labelOrigin=mark.Start;
            label.Text=mark.Text;
            label.SelectionStart=label.TextLength;
            OnEditText();Invalidate();
        }
        void RestyleMark()
        {
            if(chosen==null || chosen.Color.ToArgb()==ink.ToArgb() && chosen.Width==thickness)return;
            var delta=chosen.Tool==ShotTool.Number?RestrictNumber(chosen,Point.Empty,thickness):Point.Empty;
            var next=chosen.Update(delta,ink,thickness);
            if(chosen.Tool==ShotTool.Label && chosen.Width!=thickness){
                var box=next.ObjectBox;
                var dest=ShotGeometry.Move(box,0,0,Document.Area);
                if(dest!=box)next=next.Update(new Point(dest.Left-box.Left,dest.Top-box.Top),ink,thickness);
            }
            int pad=Px(10);
            if(chosen.Tool==ShotTool.Label)pad+=Math.Max(1,(int)(Math.Max(chosen.Width,next.Width)*.14f*viewScale));
            var dirty=Rectangle.Inflate(InView(Rectangle.Union(chosen.Bounds,next.Bounds)),pad,pad);
            bool undo=Document.CanUndo,redo=Document.CanRedo;
            Document.Replace(chosen,next);chosen=next;
            Invalidate(dirty);
            if(undo!=Document.CanUndo)Invalidate(Bar.Buttons[ShotCommand.Undo]);
            if(redo!=Document.CanRedo)Invalidate(Bar.Buttons[ShotCommand.Redo]);
        }
        Rectangle InView(Rectangle box)
        {
            if(longImage==null)return box;
            return Rectangle.Ceiling(new RectangleF(viewOrigin.X+box.X*viewScale,viewOrigin.Y+box.Y*viewScale,
                box.Width*viewScale,box.Height*viewScale));
        }
        void SlideMark(Point p)
        {
            if(chosen==null)return;
            if(movingTip!=0){Redirect(p);return;}
            var box=chosen.ObjectBox;
            var old=box;old.Offset(displacement);
            var a=SourceAt(anchor);var q=SourceAt(p);
            var dest=ShotGeometry.Move(box,q.X-a.X,q.Y-a.Y,Document.Area);
            displacement=new Point(dest.Left-box.Left,dest.Top-box.Top);
            if(chosen.Tool==ShotTool.Number){
                displacement=RestrictNumber(chosen,displacement,chosen.Width);
                dest=box;dest.Offset(displacement);
            }
            int pad=Px(9);
            Invalidate(Rectangle.Inflate(InView(Rectangle.Union(old,dest)),pad,pad));
        }
        void EndSlide()
        {
            if(redirection!=null && chosen!=null){
                if(redirection.Start!=chosen.Start || redirection.End!=chosen.End){
                    Document.Replace(chosen,redirection);chosen=redirection;
                }
            }
            else if(chosen!=null && displacement!=Point.Empty){
                var next=chosen.Update(displacement,chosen.Color,chosen.Width);
                Document.Replace(chosen,next);chosen=next;
            }
            movingTip=0;redirection=null;displacement=Point.Empty;Invalidate();
        }
        void EndGrip(Graphics g,Point at)
        {
            at.Offset(displacement);
            float x=viewOrigin.X+at.X*viewScale,y=viewOrigin.Y+at.Y*viewScale;
            Glass.Dot(g,ShotUi.Coral,x,y,5*zoom);
            Glass.Dot(g,Color.White,x,y,3.4f*zoom);
        }
        void MarkFocus(Graphics g)
        {
            if(chosen==null || !ShowTools || help)return;
            if(chosen.Tool==ShotTool.Line || chosen.Tool==ShotTool.Arrow){
                var mark=redirection??chosen;
                EndGrip(g,mark.Start);EndGrip(g,mark.End);return;
            }
            var box=chosen.ObjectBox;box.Offset(displacement);
            var r=Rectangle.Inflate(InView(box),Px(4),Px(4));
            using(var outline=new Pen(Color.FromArgb(194,Color.White),Math.Max(2,2*zoom)))
            using(var dash=new Pen(ShotUi.Coral,Math.Max(1,zoom))){
                dash.DashStyle=DashStyle.Dash;
                g.DrawRectangle(outline,r);g.DrawRectangle(dash,r);
            }
        }
        bool MarkKey(Keys key)
        {
            if(chosen==null)return false;
            if(key==Keys.Delete || key==Keys.Back){
                Document.Replace(chosen,null);chosen=null;Invalidate();return true;
            }
            if(key==Keys.Enter && chosen.Tool==ShotTool.Label){EditExistingLabel(chosen);return true;}
            if((key&Keys.Modifiers)!=Keys.None && (key&Keys.Modifiers)!=Keys.Shift)return false;
            var arrow=key&Keys.KeyCode;
            if(arrow<Keys.Left || arrow>Keys.Down)return false;
            int by=(key&Keys.Shift)!=0?10:1;
            var box=chosen.ObjectBox;
            var moved=ShotGeometry.Move(box,arrow==Keys.Left?-by:arrow==Keys.Right?by:0,
                arrow==Keys.Up?-by:arrow==Keys.Down?by:0,Document.Area);
            displacement=new Point(moved.Left-box.Left,moved.Top-box.Top);
            if(chosen.Tool==ShotTool.Number)displacement=RestrictNumber(chosen,displacement,chosen.Width);
            EndSlide();return true;
        }
    }
}
