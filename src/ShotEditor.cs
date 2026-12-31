using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

namespace Rossi
{
    internal sealed partial class ShotEditor : Form
    {
        enum Gesture { None, Select, Move, Resize, Draw, Button, DragBar, Pan, Object }
        ShotFrame frame;
        readonly ShotDesktop desktop;
        readonly Prefs prefs;
        readonly IShotClipboard clipboard;
        readonly Bitmap portrait;
        readonly Rectangle canvas;
        internal ShotDocument Document {get;private set;}
        internal readonly ShotBar Bar=new ShotBar();
        internal event Action<Bitmap,Point,int> Pinned;
        bool selected,picking,hideBar,copyOnRelease,outputBusy;
        ShotTool tool;
        ShotMark draft;
        Color ink=ShotBar.Swatches[0];
        int thickness=4;
        Gesture gesture;
        Point pointer,anchor;
        Rectangle original;
        Edge edge;
        ShotCommand pressed;
        ShotInput label;
        Bitmap longImage;
        Point viewOrigin;
        float viewScale=1;
        float zoom;
        string notice;
        Timer noticeTime,readDwell;
        bool ShowTools {get{return selected && !hideBar && !picking && !reading && (gesture==Gesture.None ||
                            gesture==Gesture.Button || gesture==Gesture.DragBar || gesture==Gesture.Draw || gesture==Gesture.Object);}}
        int Px(float value){return Math.Max(1,(int)Math.Round(value*zoom));}
        bool HasArea {get{return Document.Area.Width>0 && Document.Area.Height>0;}}
        Rectangle MonitorAt(Point p)
        {
            foreach(var r in desktop.Monitors)if(r.Contains(p))return r;
            return desktop.Monitors[0];
        }
        internal ShotEditor(ShotFrame frozen,ShotDesktop desk,Prefs p,Bitmap head,IShotClipboard destination=null)
            : this(desk,p,head,destination)
        {
            frame=frozen;
            Document=new ShotDocument(frame.Image){Radius=p.ShotRadius};
            Document.Area=ShotGeometry.Window(pointer,desktop.Windows,desktop.Monitors);
        }
        ShotEditor(ShotDesktop desk,Prefs p,Bitmap head,IShotClipboard destination)
        {
            clipboard=destination??NativeShotClipboard.Instance;
            desktop=desk;prefs=p;portrait=head;
            Text="洛茜 · 截图";ShowInTaskbar=false;
            AutoScaleMode=AutoScaleMode.None;StartPosition=FormStartPosition.Manual;
            FormBorderStyle=FormBorderStyle.None;TopMost=true;KeyPreview=true;
            MinimizeBox=MaximizeBox=false;
            SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.Opaque|
                     ControlStyles.ResizeRedraw,true);
            canvas=new Rectangle(Point.Empty,desk.Bounds.Size);
            Bounds=desk.Bounds;
            pointer=ShotGeometry.Limit(new Point(Cursor.Position.X-desk.Bounds.Left,Cursor.Position.Y-desk.Bounds.Top),canvas);
            zoom=ScaleAt(pointer);
            Cursor=Cursors.Cross;
        }
        internal static ShotEditor FromPin(ShotDesktop desk,Prefs prefs,Bitmap head,Bitmap image,int radius)
        {
            var editor=new ShotEditor(desk,prefs,head,null);
            try{
                editor.longImage=(Bitmap)image.Clone();
                editor.Document=new ShotDocument(editor.longImage){Radius=radius};
                editor.FitView(editor.canvas);
                editor.Selected();
                return editor;
            }
            catch{editor.Dispose();throw;}
        }
        protected override CreateParams CreateParams {
            get{var cp=base.CreateParams;cp.ExStyle|=Win.WS_EX_TOOLWINDOW;return cp;}
        }
        protected override bool ShowWithoutActivation {get{return !SystemInformation.VirtualScreen.IntersectsWith(desktop.Bounds);}}
        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            // Show()+Update() can present a full frame before OnShown runs.
            // Resolve the first target once the HWND can accept provider replies.
            if(frame!=null && Document!=null && longImage==null && !selected && !tracking){
                SetHover(pointer,true);
                if(!prefs.Eco)frame.PrepareFirstPaint(Document.Area);
            }
        }
        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            var r=desktop.Bounds;
            Win.SetWindowPos(Handle,Win.Topmost,r.X,r.Y,r.Width,r.Height,ShowWithoutActivation?0x10u:0);
            if(!ShowWithoutActivation)Activate();
            if(!selected && longImage==null && !tracking)SetHover(pointer,true);
        }
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern IntPtr MonitorFromPoint(Point p,uint flags);
        [System.Runtime.InteropServices.DllImport("shcore.dll")]
        static extern int GetDpiForMonitor(IntPtr handle,int type,out uint x,out uint y);
        float ScaleAt(Point p)
        {
            uint x,y;
            var h=MonitorFromPoint(new Point(p.X+desktop.Bounds.X,p.Y+desktop.Bounds.Y),2);
            if(GetDpiForMonitor(h,0,out x,out y)==0)return Math.Max(1,Math.Min(3,x/96f));
            return 1;
        }
        Point SourceAt(Point p)
        {
            if(longImage==null)return p;
            return new Point((int)((p.X-viewOrigin.X)/viewScale),(int)((p.Y-viewOrigin.Y)/viewScale));
        }
        Rectangle View
        {
            get{
                if(longImage==null)return animating && !pointerTween?animatedBox:Document.Area;
                return new Rectangle(viewOrigin,new Size((int)Math.Round(longImage.Width*viewScale),
                    (int)Math.Round(longImage.Height*viewScale)));
            }
        }
        void Adjust(Rectangle next)
        {
            Rectangle last=Document.Area;
            if(last==next)return;
            Document.Area=next;
            DirtyEdges(last,next);
        }
        void DirtyEdges(Rectangle last,Rectangle next)
        {
            var shared=Rectangle.Intersect(last,next);
            int edgePad=tracking && !selected?Px(2)+2:Px(7);
            int inset=Math.Max(edgePad,Document.Radius+2);
            shared.Inflate(-inset,-inset);
            var r=Rectangle.Inflate(Rectangle.Union(last,next),edgePad,edgePad);
            if(!last.IntersectsWith(next)){
                if(last.Width>0 && last.Height>0)Invalidate(Rectangle.Inflate(last,edgePad,edgePad));
                if(next.Width>0 && next.Height>0)Invalidate(Rectangle.Inflate(next,edgePad,edgePad));
            }
            else if(shared.Width<1 || shared.Height<1)Invalidate(r);
            else{
                Invalidate(Rectangle.FromLTRB(r.Left,r.Top,r.Right,shared.Top));
                Invalidate(Rectangle.FromLTRB(r.Left,shared.Bottom,r.Right,r.Bottom));
                Invalidate(Rectangle.FromLTRB(r.Left,shared.Top,shared.Left,shared.Bottom));
                Invalidate(Rectangle.FromLTRB(shared.Right,shared.Top,r.Right,shared.Bottom));
            }
            Invalidate(Rectangle.Inflate(SizeBox(last),3,3));
            Invalidate(Rectangle.Inflate(SizeBox(next),3,3));
        }
        void Selected()
        {
            HideNumberHint();
            EndHover();
            selected=HasArea;hideBar=false;gesture=Gesture.None;
            if(!selected){SetHover(pointer);Invalidate();return;}
            var at=ShotGeometry.Limit(pointer,canvas);
            zoom=ScaleAt(at);
            Bar.SizeBadge=SizeBox(View);
            Bar.Place(View,MonitorAt(at),zoom);Bar.Hot=ShotCommand.None;
            if(tool!=ShotTool.Select){thickness=FitSize(thickness);ShowStyles();}
            Cursor=tool==ShotTool.Select?Cursors.SizeAll:tool==ShotTool.Label?Cursors.IBeam:Cursors.Cross;
            Invalidate();
        }
        void SetTool(ShotTool next)
        {
            HideNumberHint();
            chosen=null;
            tool=next;hideBar=false;picking=false;
            if(prefs.LastShotStyles==null)prefs.LastShotStyles=new ShotStyles();
            prefs.LastShotStyles.Read(tool,zoom,out ink,out thickness);
            thickness=FitSize(thickness);
            ShowStyles();
            if(tool==ShotTool.Number)PreviewNumber();
            Invalidate();
        }
        static Cursor HandleCursor(Edge hit)
        {
            switch(hit){
                case Edge.Left:case Edge.Right:return Cursors.SizeWE;
                case Edge.Top:case Edge.Bottom:return Cursors.SizeNS;
                case Edge.Left|Edge.Top:case Edge.Right|Edge.Bottom:return Cursors.SizeNWSE;
                case Edge.Right|Edge.Top:case Edge.Left|Edge.Bottom:return Cursors.SizeNESW;
                case Edge.Move:return Cursors.SizeAll;
                default:return Cursors.Cross;
            }
        }
        void DirtyBar()
        {
            Invalidate(Rectangle.Inflate(Bar.Bounds,Px(155),Px(66)));
            if(!Bar.PopupBox.IsEmpty)Invalidate(Rectangle.Inflate(Bar.PopupBox,4,4));
            Invalidate(Rectangle.Inflate(Bar.CornerBox,4,4));
        }
        void DirtyCorners(int previous,int current)
        {
            var view=View;
            int pad=Px(7);
            int span=pad+(int)Math.Ceiling(Math.Min(Math.Min(view.Width,view.Height)/2f,
                Math.Max(previous,current)*viewScale));
            if(previous!=current){
                Invalidate(new Rectangle(view.Left-pad,view.Top-pad,span+pad,span+pad));
                Invalidate(new Rectangle(view.Right-span,view.Top-pad,span+pad,span+pad));
                Invalidate(new Rectangle(view.Left-pad,view.Bottom-span,span+pad,span+pad));
                Invalidate(new Rectangle(view.Right-span,view.Bottom-span,span+pad,span+pad));
            }
            Invalidate(Rectangle.Inflate(Bar.CornerBox,4,4));
            if(Bar.Menu==ShotCommand.Round)Invalidate(Rectangle.Inflate(Bar.PopupBox,4,4));
        }
        void HoverRead(bool onButton)
        {
            if(!onButton){if(readDwell!=null)readDwell.Stop();return;}
            if(readDwell==null){
                readDwell=new Timer{Interval=80};
                readDwell.Tick+=(s,e)=>{
                    readDwell.Stop();
                    if(ShowTools && Bar.Hit(pointer)==ShotCommand.Read && !outputBusy)ReaderService.Prepare();
                };
            }
            readDwell.Start();
        }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if(outputBusy || gesture!=Gesture.None)return;
            HideNumberHint();
            if(longImage!=null && !help && !selectingText && (e.Button==MouseButtons.Middle ||
                reading && e.Button==MouseButtons.Left && (ModifierKeys&Keys.Shift)!=0)){
                pointer=ShotGeometry.Limit(e.Location,canvas);
                gesture=Gesture.Pan;Cursor=Cursors.SizeAll;Capture=true;
                return;
            }
            if(e.Button!=MouseButtons.Left)return;
            if(help){pointer=ShotGeometry.Limit(e.Location,canvas);ToggleGuide();return;}
            pointer=anchor=ShotGeometry.Limit(e.Location,canvas);
            if(reading){Focus();StartTextSelection(pointer);return;}
            if(picking){
                picking=false;
                ChangeColor(ColorAt(pointer));
                Invalidate();return;
            }
            if(ShowTools){
                pressed=Bar.Hit(pointer);
                if(pressed!=ShotCommand.None){
                    gesture=pressed==ShotCommand.Move?Gesture.DragBar:Gesture.Button;
                    Capture=true;return;
                }
                if(Bar.Menu==ShotCommand.Round || Bar.Menu==ShotCommand.Measure){ShowStyles();Invalidate();}
            }
            if(label!=null && LabelHit(SourceAt(pointer),e.Clicks>1))return;
            FinishLabel(true);Focus();
            if(PickMark(pointer,e.Clicks))return;
            if(chosen!=null){chosen=null;Invalidate();}
            if(e.Clicks>1 && selected && tool==ShotTool.Select && View.Contains(pointer)){
                copyOnRelease=true;return;
            }
            original=Document.Area;
            edge=longImage!=null?Edge.Move:ShotGeometry.Hit(original,pointer,Px(6));
            if(!selected || edge==Edge.None){
                if(!selected)SetHover(pointer);
                pressArea=selected?ShotGeometry.Window(pointer,desktop.Windows,desktop.Monitors):Document.Area;
                EndHover();
                if(prefs.ShotAutoRead)ReaderService.Prepare();
                gesture=Gesture.Select;
                selected=false;tool=ShotTool.Select;
            }
            else if(edge!=Edge.Move && (tool==ShotTool.Select || !View.Contains(pointer)))gesture=Gesture.Resize;
            else if(tool==ShotTool.Select)gesture=longImage==null?Gesture.Move:Gesture.Pan;
            else{
                Point q=SourceAt(pointer);
                if(!Document.Area.Contains(q))return;
                if(tool==ShotTool.Label){BeginLabel(pointer);return;}
                if(tool==ShotTool.Number)q=BadgeCenter(q,thickness);
                draft=new ShotMark(tool,q,ink,thickness){Number=Document.NextNumber};
                gesture=Gesture.Draw;
                Capture=true;
                if(tool==ShotTool.Number || tool==ShotTool.Pen)Invalidate(Rectangle.Inflate(InView(draft.Bounds),3,3));
                return;
            }
            Capture=true;
            Invalidate();
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if(outputBusy || help)return;
            var last=pointer;
            pointer=ShotGeometry.Limit(e.Location,canvas);
            bool shift=(ModifierKeys&Keys.Shift)!=0;
            if(reading && gesture!=Gesture.Pan){MoveTextSelection(pointer);return;}
            int dx=pointer.X-anchor.X,dy=pointer.Y-anchor.Y;
            switch(gesture){
                case Gesture.Object:SlideMark(pointer);break;
                case Gesture.DragBar:
                    Bar.Move(pointer.X-last.X,pointer.Y-last.Y);Invalidate();return;
                case Gesture.Button:return;
                case Gesture.Select:
                    if(Math.Abs(dx)+Math.Abs(dy)>=3){
                        Point to=pointer;
                        if(to.X==canvas.Right-1)to.X++;
                        if(to.Y==canvas.Bottom-1)to.Y++;
                        Adjust(ShotGeometry.Drag(anchor,to,canvas,shift));
                    }
                    break;
                case Gesture.Move:
                    Adjust(ShotGeometry.Move(original,dx,dy,canvas));break;
                case Gesture.Resize:
                    Adjust(ShotGeometry.Resize(original,edge,dx,dy,canvas));break;
                case Gesture.Pan:PanView(pointer.X-last.X,pointer.Y-last.Y);break;
                case Gesture.Draw:
                    if(draft!=null){
                        var old=draft.Bounds;
                        if(tool==ShotTool.Number){
                            var spot=BadgeCenter(SourceAt(pointer),thickness);
                            if(spot==draft.Start)break;
                            draft=new ShotMark(tool,spot,ink,thickness){Number=Document.NextNumber};
                        }else draft.Continue(SourceAt(pointer),shift,Document.Area);
                        if(longImage!=null){
                            var box=Rectangle.Union(old,draft.Bounds);
                            var area=Rectangle.Ceiling(new RectangleF(viewOrigin.X+box.X*viewScale,
                                viewOrigin.Y+box.Y*viewScale,box.Width*viewScale,box.Height*viewScale));
                            Invalidate(Rectangle.Inflate(area,4,4));
                        }
                        else if(tool==ShotTool.Pen)Invalidate(Rectangle.Inflate(Rectangle.Union(new Rectangle(pointer,Size.Empty),
                                new Rectangle(last,Size.Empty)),thickness+3,thickness+3));
                        else Invalidate(Rectangle.Union(old,draft.Bounds));
                    }
                    break;
                case Gesture.None:
                    if(!selected){
                        if(!MonitorAt(last).Contains(pointer))ChangeMonitor(last);
                        SetHover(pointer);if(Cursor!=Cursors.Cross)Cursor=Cursors.Cross;
                        if(animating && (pointerTween && !animatedBox.Contains(pointer) && Document.Area.Contains(pointer) ||
                           System.Diagnostics.Stopwatch.GetTimestamp()-lastFrame>=System.Diagnostics.Stopwatch.Frequency/144))
                            AnimateTarget();
                    }
                    else if(picking)Cursor=Cursors.Cross;
                    else{
                        var hit=ShowTools?Bar.Hit(pointer):ShotCommand.None;
                        if(tool==ShotTool.Number)PreviewNumber();
                        if(Bar.Hot!=hit){
                            var previous=Bar.Hot;
                            int radius=Bar.RadiusPreview(Document.Radius);
                            Bar.Hot=hit;
                            if(ShotBar.IsCorner(previous) || ShotBar.IsCorner(hit)){
                                DirtyCorners(radius,Bar.RadiusPreview(Document.Radius));
                                if(Bar.Buttons.ContainsKey(previous) || Bar.Buttons.ContainsKey(hit))DirtyBar();
                            }
                            else DirtyBar();
                            HoverRead(hit==ShotCommand.Read);
                        }
                        if(hit!=ShotCommand.None)Cursor=hit==ShotCommand.Move?Cursors.SizeAll:Cursors.Hand;
                        else if(chosen!=null && Endpoint(chosen,pointer)!=0)Cursor=Cursors.Hand;
                        else if(tool!=ShotTool.Select && View.Contains(pointer))Cursor=tool==ShotTool.Label?Cursors.IBeam:Cursors.Cross;
                        else Cursor=longImage!=null?Cursors.SizeAll:HandleCursor(ShotGeometry.Hit(View,pointer,Px(6)));
                    }
                    break;
            }
            if((!selected && prefs.ShotLoupe || picking) && last!=pointer) {
                Invalidate(Rectangle.Inflate(LoupeBox(last),6,6));
                Invalidate(Rectangle.Inflate(LoupeBox(pointer),6,6));
            }
        }
        protected override void OnMouseLeave(EventArgs e)
        {
            HideNumberHint();
            base.OnMouseLeave(e);
        }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if(e.Button==MouseButtons.Right){Close();return;}
            if(gesture==Gesture.Pan && (e.Button==MouseButtons.Middle || e.Button==MouseButtons.Left)){
                if(e.Location!=pointer)OnMouseMove(e);
                gesture=Gesture.None;Capture=false;
                Cursor=reading?Cursors.IBeam:Cursors.SizeAll;
                Invalidate();return;
            }
            if(e.Button!=MouseButtons.Left || outputBusy)return;
            if(reading){EndTextSelection();return;}
            if(copyOnRelease){copyOnRelease=false;Execute(ShotCommand.Copy);return;}
            if(e.Location!=pointer && gesture!=Gesture.None)OnMouseMove(e);
            var was=gesture;
            gesture=Gesture.None;Capture=false;
            if(was==Gesture.Object){EndSlide();return;}
            if(was==Gesture.Button){
                if(Bar.Hit(e.Location)==pressed)Execute(pressed);
                if(label!=null && !IsDisposed)label.Focus();
                return;
            }
            if(was==Gesture.Draw && draft!=null){
                bool undo=Document.CanUndo,redo=Document.CanRedo;
                if(draft.Start!=draft.End || draft.Tool==ShotTool.Number || draft.Tool==ShotTool.Pen)Document.Add(draft);
                // The draft already rendered with the same source coordinates
                // and sequence number. Only a changed history button is dirty.
                draft=null;
                if(undo!=Document.CanUndo)Invalidate(Bar.Buttons[ShotCommand.Undo]);
                if(redo!=Document.CanRedo)Invalidate(Bar.Buttons[ShotCommand.Redo]);
                return;
            }
            if(was==Gesture.Select || was==Gesture.Move || was==Gesture.Resize){
                if(was==Gesture.Select && (Math.Abs(pointer.X-anchor.X)+Math.Abs(pointer.Y-anchor.Y)<3 || !HasArea))
                    Document.Area=pressArea;
                Selected();
                if(was==Gesture.Select && selected && prefs.ShotAutoRead)Execute(ShotCommand.Read);
            }
            Invalidate();
        }
        protected override void OnMouseWheel(MouseEventArgs e)
        {
            if(outputBusy || help || gesture!=Gesture.None || selectingText)return;
            if(!selected){BrowseTargets(e.Location,e.Delta,(ModifierKeys&Keys.Control)!=0);return;}
            if(ShowTools && Bar.CornerBox.Contains(e.Location)){
                int limit=Math.Min(Document.Area.Width,Document.Area.Height)/2;
                int before=Document.Radius;
                Document.Radius=ShotGeometry.Fit(Math.Min(Document.Radius,limit)+Math.Sign(e.Delta),0,limit);
                DirtyCorners(before,Document.Radius);return;
            }
            if(!reading && selected && tool!=ShotTool.Select && tool!=ShotTool.Cover &&
                (longImage==null || Bar.PopupBox.Contains(e.Location) || (ModifierKeys&Keys.Control)!=0)){
                int step=tool==ShotTool.Number?2:1;
                SetSize(thickness+Math.Sign(e.Delta)*step);
                if(hideBar)Tell(ShotBar.MeasureLabel(tool)+"  "+thickness+" px");
                return;
            }
            if(longImage!=null){
                if(reading && (Reader.Bounds.Contains(e.Location) || !View.Contains(e.Location)))return;
                pointer=ShotGeometry.Limit(e.Location,canvas);
                ZoomView(pointer,e.Delta>0?1.2f:1/1.2f);
            }
        }
        protected override void Dispose(bool disposing)
        {
            if(disposing){
                FinishLabel(false);StopReading();
                EndHover();
                if(structure!=null)structure.Close();
                if(lensShell!=null){lensShell.Dispose();lensShell=null;}
                if(lensCells!=null){lensCells.Dispose();lensCells=null;}
                foreach(var tag in recentTags)if(tag!=null && tag.Image!=null){tag.Image.Dispose();tag.Image=null;}
                if(tween!=null)tween.Dispose();
                if(blink!=null)blink.Dispose();
                if(noticeTime!=null){noticeTime.Dispose();noticeTime=null;}
                if(readDwell!=null){readDwell.Dispose();readDwell=null;}
                if(frame!=null){frame.Dispose();frame=null;}
                if(longImage!=null){longImage.Dispose();longImage=null;}
            }
            base.Dispose(disposing);
        }
    }
}
