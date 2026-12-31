using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Rossi
{
    internal sealed partial class ShotEditor
    {
        Color ColorAt(Point p)
        {
            p=ShotGeometry.Limit(SourceAt(p),new Rectangle(Point.Empty,Document.Source.Size));
            return Document.Source.GetPixel(p.X,p.Y);
        }
        static string Hex(Color c){return "#"+(c.ToArgb()&0xffffff).ToString("X6");}
        Rectangle LoupeBox(Point p)
        {
            var monitor=MonitorAt(p);
            int w=Px(153),h=Px(125),gap=Px(24);
            int x=p.X+gap+w<monitor.Right?p.X+gap:p.X-gap-w;
            int y=p.Y+gap+h<monitor.Bottom?p.Y+gap:p.Y-gap-h;
            return new Rectangle(Math.Max(monitor.Left,x),Math.Max(monitor.Top,y),w,h);
        }
        Bitmap lensShell,lensCells;
        Rectangle[] lensMask;
        bool DrawLensBack(Graphics g,Rectangle box,Rectangle clip,Rectangle target,Rectangle pixels,int cell)
        {
            // Reuse the fixed glass rim and shadow while the pointer travels.
            // lensShell holds no screen pixels. Its per-editor clone is used
            // for the live grid only when every source pixel is available.
            const int pad=5;
            var area=Rectangle.Inflate(box,pad,pad);
            if(lensShell==null || lensShell.Size!=area.Size){
                if(lensShell!=null)lensShell.Dispose();
                if(lensCells!=null){lensCells.Dispose();lensCells=null;}
                lensShell=new Bitmap(area.Width,area.Height,System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
                using(var surface=Graphics.FromImage(lensShell)){
                    surface.SmoothingMode=SmoothingMode.AntiAlias;
                    ShotUi.GlassBox(surface,new Rectangle(pad,pad,box.Width,box.Height),Px(14),true);
                }
            }
            bool zoomed=longImage==null && frame!=null && canvas.Contains(pixels);
            if(zoomed){
                if(lensCells==null){
                    lensCells=(Bitmap)lensShell.Clone();
                    clip.Offset(-area.Left,-area.Top);
                    using(var path=Glass.Rounded(clip,Px(9)))
                    using(var region=new Region(path))
                    using(var matrix=new Matrix())
                        lensMask=Array.ConvertAll(region.GetRegionScans(matrix),f=>Rectangle.Round(f));
                }
                target.Offset(-area.Left,-area.Top);
                frame.ZoomLens(lensCells,lensMask,target.Location,pixels.Location,cell);
            }
            g.DrawImage(zoomed?lensCells:lensShell,area,0,0,area.Width,area.Height,GraphicsUnit.Pixel);
            return zoomed;
        }
        void ChangeMonitor(Point last)
        {
            var before=MonitorAt(last);var after=MonitorAt(pointer);
            if(before==after)return;
            StopTransition();
            // Invalidate the old geometry at the old DPI. The same window
            // can straddle displays even when the selected layer is unchanged.
            Invalidate(Rectangle.Inflate(TipBox(before),4,4));
            if(prefs.ShotLoupe)Invalidate(Rectangle.Inflate(LoupeBox(last),6,6));
            var scale=ScaleAt(pointer);
            if(zoom!=scale){
                if(HasArea)DirtyEdges(View,View);
                zoom=scale;
                if(HasArea)DirtyEdges(View,View);
            }
            Invalidate(Rectangle.Inflate(TipBox(after),4,4));
        }
        void Loupe(Graphics g)
        {
            var box=LoupeBox(pointer);
            var color=ColorAt(pointer);
            int size=Px(8),cx=box.X+box.Width/2,cy=box.Y+Px(43);
            var r=new Rectangle(box.X+Px(6),box.Y+Px(6),box.Width-2*Px(6),Px(74));
            var source=SourceAt(pointer);
            int w=r.Width/size/2+2,h=r.Height/size/2+2;
            var pixels=new Rectangle(source.X-w,source.Y-h,w*2+1,h*2+1);
            var target=new Rectangle(cx-w*size-size/2,cy-h*size-size/2,pixels.Width*size,pixels.Height*size);
            bool copied=DrawLensBack(g,box,r,target,pixels,size);
            var state=g.Save();
            if(copied)g.SetClip(r,CombineMode.Intersect);
            else using(var path=Glass.Rounded(r,Px(9)))g.SetClip(path,CombineMode.Intersect);
            // Apply the half-pixel sampling offset only after the clip.
            // Otherwise the rounded boundary shifts by one device pixel.
            g.InterpolationMode=InterpolationMode.NearestNeighbor;g.PixelOffsetMode=PixelOffsetMode.Half;
            if(!copied)g.DrawImage(Document.Source,target,pixels,GraphicsUnit.Pixel);
            g.SmoothingMode=SmoothingMode.None;
            Ink.Line(g,Color.FromArgb(130,ShotUi.Coral),1,r.Left,cy,r.Right,cy);
            Ink.Line(g,Color.FromArgb(130,ShotUi.Coral),1,cx,r.Top,cx,r.Bottom);
            g.DrawRectangle(Pens.Black,cx-size/2-1,cy-size/2-1,size+2,size+2);
            g.DrawRectangle(Pens.White,cx-size/2,cy-size/2,size,size);
            g.Restore(state);
            Glass.Dot(g,Color.White,box.X+Px(18),box.Y+Px(94),Px(6));
            Glass.Dot(g,color,box.X+Px(18),box.Y+Px(94),Px(5));
            ShotUi.Text(g,Hex(color)+"   C 复制",new Rectangle(box.X+Px(24),box.Y+Px(82),box.Width-Px(27),Px(22)),
                Color.White,12*zoom);
            ShotUi.Text(g,(source.X+desktop.Bounds.X)+" , "+(source.Y+desktop.Bounds.Y)+"  px",
                new Rectangle(box.X,box.Y+Px(102),box.Width,Px(18)),Color.FromArgb(213,213,213),11*zoom);
        }
        void Badge(Graphics g,string s,Rectangle r,bool dark)
        {
            Glass.Pill(g,dark?Color.FromArgb(240,ShotUi.Night):Color.FromArgb(246,251,250,248),
                r.X,r.Y,r.Width,r.Height,Px(10));
            ShotUi.Text(g,s,r,Ink.Text(dark),12.4f*zoom);
        }
        void Border(Graphics g,Rectangle view)
        {
            var accent=Color.FromArgb(248,96,83);
            int radius=ShowTools?Bar.RadiusPreview(Document.Radius):Document.Radius;
            float rad=Math.Min(radius*viewScale,Math.Min(view.Width,view.Height)*.5f);
            RectangleF r=new RectangleF(view.X-.5f,view.Y-.5f,view.Width+1,view.Height+1);
            using(var path=rad>0?Glass.Rounded(r,rad):new GraphicsPath()){
                if(rad<.1f)path.AddRectangle(r);
                if(rad>=1){
                    var state=g.Save();
                    using(var corners=new Region(view)){
                        corners.Exclude(path);
                        using(var fill=new SolidBrush(Color.FromArgb(111,ShotUi.Night)))g.FillRegion(fill,corners);
                    }
                    g.Restore(state);
                }
                using(var p=new Pen(Color.FromArgb(115,55,31,28),Px(3)))g.DrawPath(p,path);
                using(var p=new Pen(accent,Math.Max(1.5f,zoom*1.55f)))g.DrawPath(p,path);
            }
            if(selected && longImage==null && !reading && tool==ShotTool.Select && gesture!=Gesture.Select){
                for(int row=0;row<3;row++)for(int col=0;col<3;col++){
                    if(row==1 && col==1 || (col==1 && view.Width<Px(50)) || (row==1 && view.Height<Px(50)))continue;
                    float x=view.X+view.Width*col*.5f,y=view.Y+view.Height*row*.5f;
                    Glass.Dot(g,accent,x,y,4.3f*zoom);Glass.Dot(g,Color.White,x,y,2.8f*zoom);
                }
            }
            if(animating && pointerTween)DrawCue(g,View);
            var size=SizeBox(view);
            if(!g.IsVisible(Rectangle.Inflate(size,3,3)))return;
            if(ShowLevels){LayerTag(g,size);return;}
            string text=Document.Area.Width+" × "+Document.Area.Height+" px";
            if(longImage!=null)text+="   "+Math.Round(viewScale*100)+"%";
            Badge(g,text,size,true);
        }
        bool ShowLevels {get{return tracking && !selected && gesture==Gesture.None && longImage==null;}}
        sealed class SizeTag
        {
            internal Bitmap Image;
            internal Size Area;
            internal int Levels;
            internal bool Screen;
        }
        readonly SizeTag[] recentTags=new SizeTag[3];
        int nextTag;
        SizeTag activeTag;
        void LayerTag(Graphics g,Rectangle box)
        {
            // The label follows the contour and reports the committed crop.
            // Keep at most three sizes for repeated row/pane/window changes.
            int levels=OuterLevels;
            bool screen=levels==0 && MonitorAt(pointer)==Document.Area;
            var pixels=Document.Area.Size;
            activeTag=null;
            foreach(var tag in recentTags){
                if(tag!=null && tag.Image.Size==box.Size && tag.Area==pixels && tag.Levels==levels && tag.Screen==screen){
                    activeTag=tag;break;
                }
            }
            if(activeTag==null){
                activeTag=recentTags[nextTag]??(recentTags[nextTag]=new SizeTag());
                nextTag=(nextTag+1)%recentTags.Length;
                if(activeTag.Image==null || activeTag.Image.Size!=box.Size){
                    if(activeTag.Image!=null)activeTag.Image.Dispose();
                    activeTag.Image=new Bitmap(box.Width,box.Height,System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
                }
                activeTag.Area=pixels;activeTag.Levels=levels;activeTag.Screen=screen;
                using(var s=Graphics.FromImage(activeTag.Image)){
                    s.Clear(Color.Transparent);
                    s.SmoothingMode=SmoothingMode.AntiAlias;s.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
                    Glass.Pill(s,Color.FromArgb(240,ShotUi.Night),0,0,box.Width,box.Height,Px(10));
                    int split=box.Width-Px(55);
                    ShotUi.Text(s,pixels.Width+" × "+pixels.Height+" px",new Rectangle(0,0,split,box.Height),
                        Ink.Text(true),12.4f*zoom);
                    Ink.Line(s,Color.FromArgb(57,Color.White),Px(.8f),split,Px(7),split,box.Height-Px(7));
                    string note=levels==0?(screen?"整屏":"整窗"):"↑ "+levels+" 层";
                    ShotUi.Text(s,note,new Rectangle(split,0,box.Width-split,box.Height),
                        Color.FromArgb(255,186,171),11.6f*zoom,true);
                }
            }
            g.DrawImage(activeTag.Image,box,0,0,box.Width,box.Height,GraphicsUnit.Pixel);
        }
        void DrawCue(Graphics g,Rectangle target)
        {
            int length=Math.Min(Px(8),Math.Min(target.Width,target.Height)/3);
            using(var shade=new Pen(Color.FromArgb(105,46,27,24),Px(3)))
            using(var light=new Pen(Color.FromArgb(225,255,249,243),Math.Max(1.3f,1.5f*zoom))){
                for(int i=0;i<4;i++){
                    int sx=(i&1)==0?1:-1,sy=(i&2)==0?1:-1;
                    int x=sx>0?target.Left:target.Right,y=sy>0?target.Top:target.Bottom;
                    g.DrawLine(shade,x,y,x+sx*length,y);g.DrawLine(shade,x,y,x,y+sy*length);
                    g.DrawLine(light,x,y,x+sx*length,y);g.DrawLine(light,x,y,x,y+sy*length);
                }
            }
        }
        Rectangle SizeBox(Rectangle view)
        {
            var screen=MonitorAt(ShotGeometry.Limit(view.Location,canvas));
            int w=Px(longImage!=null?179:ShowLevels?174:132),h=Px(27);
            int left=ShotGeometry.Fit(view.X,screen.Left+5,screen.Right-w-5);
            int y0=view.Top-h-Px(7);
            if(y0<screen.Top+4)y0=ShowLevels && view.Height<Px(86) && view.Bottom+h+Px(10)<screen.Bottom?
                view.Bottom+Px(7):screen.Top+Px(9);
            return new Rectangle(left,y0,w,h);
        }
        [DllImport("gdi32.dll")] static extern IntPtr CreateRectRgn(int l,int t,int r,int b);
        [DllImport("user32.dll")] static extern int GetUpdateRgn(IntPtr hwnd,IntPtr region,bool erase);
        Region damage;
        protected override void WndProc(ref Message msg)
        {
            // WM_PAINT exposes the actual disjoint update region only until
            // BeginPaint. Retain it to avoid redrawing a whole 4K surface
            // when two edges and the size badge moved by a few pixels.
            if(msg.Msg!=15 || frame==null || longImage!=null){base.WndProc(ref msg);return;}
            IntPtr handle=CreateRectRgn(0,0,0,0);
            try{
                if(handle!=IntPtr.Zero && GetUpdateRgn(msg.HWnd,handle,false)==3)damage=Region.FromHrgn(handle);
                base.WndProc(ref msg);
            }finally{
                if(damage!=null){damage.Dispose();damage=null;}
                if(handle!=IntPtr.Zero)Win.DeleteObject(handle);
            }
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g=e.Graphics;
            if(frame==null && longImage==null)return;
            var view=Outline;
            if(longImage==null)frame.Paint(g,e.ClipRectangle,view,damage,DrawControls,OverlayBounds(view));
            else{
                if(frame==null)frame=new ShotFrame(canvas.Size);
                frame.Preview(g,e.ClipRectangle,longImage,view,DrawControls);
            }
        }
        void DrawControls(Graphics g)
        {
            var view=Outline;
            var state=g.Save();
            if(longImage!=null){g.TranslateTransform(viewOrigin.X,viewOrigin.Y);g.ScaleTransform(viewScale,viewScale);}
            if(redirection!=null)Document.Paint(g,redirection,chosen);
            else if(gesture==Gesture.Object)Document.Paint(g,draft,chosen,displacement);
            else Document.Paint(g,draft,editingLabel);
            if(badgeHint.HasValue)DrawNumberHint(g);
            if(label!=null)DrawLiveLabel(g);
            g.Restore(state);
            g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;g.SmoothingMode=SmoothingMode.AntiAlias;
            g.InterpolationMode=InterpolationMode.HighQualityBilinear;
            var monitor=MonitorAt(pointer);
            if(help){DrawGuide(g,monitor);return;}
            if(HasArea && !hideBar && (selected || longImage!=null || OverlayEdgeVisible(g,view)))Border(g,view);
            MarkFocus(g);
            if(ShowTools)Bar.Draw(g,prefs.Dark,portrait,tool,ink,thickness,Document,longImage!=null);
            if(reading)DrawTextSelection(g);
            if(!selected && gesture==Gesture.None && !hideBar){
                var r=TipBox(monitor);
                if(g.IsVisible(r))Badge(g,windowsOnly?"仅窗口    ·    Tab 识别元素    ·    拖动框选    ·    双击复制    ·    右键退出":
                    "滚轮 ↑ 选外层  ↓ 选细节  ·  Ctrl + 滚轮直达  ·  Tab 整窗  ·  拖动框选  ·  F1 帮助",r,true);
            }
            if((!selected && prefs.ShotLoupe || picking) && !hideBar && !reading &&
                g.IsVisible(Rectangle.Inflate(LoupeBox(pointer),6,6)))Loupe(g);
            if(!String.IsNullOrEmpty(notice)){
                int w=Math.Min(monitor.Width-20,Px(notice.Length*14+42));
                Badge(g,notice,new Rectangle(monitor.X+(monitor.Width-w)/2,monitor.Top+Px(29),w,Px(38)),true);
            }
        }
        bool OverlayEdgeVisible(Graphics g,Rectangle view)
        {
            if(g.IsVisible(Rectangle.Inflate(SizeBox(view),3,3)))return true;
            if(animating && pointerTween){
                var target=View;
                for(int i=0;i<4;i++)if(g.IsVisible(ShotFrame.CueBounds(target,CuePad,i)))return true;
            }
            int pad=Math.Max(Px(5),Document.Radius+3);
            var a=Rectangle.Inflate(view,pad,pad);
            if(!g.IsVisible(a))return false;
            return g.IsVisible(new Rectangle(a.X,a.Y,a.Width,pad*2)) ||
                   g.IsVisible(new Rectangle(a.X,a.Bottom-pad*2,a.Width,pad*2)) ||
                   g.IsVisible(new Rectangle(a.X,a.Y,pad*2,a.Height)) ||
                   g.IsVisible(new Rectangle(a.Right-pad*2,a.Y,pad*2,a.Height));
        }
        void FitView(Rectangle screen)
        {
            viewScale=FitScale(screen);
            viewOrigin=new Point(screen.Left+(screen.Width-(int)(longImage.Width*viewScale))/2,
                screen.Top+(screen.Height-Px(56)-(int)(longImage.Height*viewScale))/2);
        }
        float FitScale(Rectangle screen)
        {
            return Math.Max(.001f,Math.Min(1,Math.Min((screen.Width-Px(50))/(float)longImage.Width,
                (screen.Height-Px(166))/(float)longImage.Height)));
        }
        void PanView(int dx,int dy)
        {
            var monitor=MonitorAt(pointer);
            var r=View;
            viewOrigin.X=ShotGeometry.Fit(viewOrigin.X+dx,monitor.Left+Px(36)-r.Width,monitor.Right-Px(36));
            viewOrigin.Y=ShotGeometry.Fit(viewOrigin.Y+dy,monitor.Top+Px(36)-r.Height,monitor.Bottom-Px(36));
            if(selected && !reading && !Bar.Bounds.IsEmpty){Bar.SizeBadge=SizeBox(View);Bar.TrackCrop(View);}
            if(label!=null)UpdateLabelStyle();
            Invalidate();
        }
        void ZoomView(Point focus,float factor)
        {
            var anchor=SourceAt(focus);
            viewScale=Math.Min(Math.Min(4,30000f/longImage.Width),Math.Max(FitScale(MonitorAt(focus)),viewScale*factor));
            viewOrigin=new Point(focus.X-(int)(anchor.X*viewScale),focus.Y-(int)(anchor.Y*viewScale));
            PanView(0,0);
        }
    }
}
