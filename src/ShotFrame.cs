using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Rossi
{
    // A top-down screen DIB. Keep a composition buffer only for the live selector.
    // Scrolling samples use just the original, and only within the user's crop.
    internal sealed partial class ShotFrame : IDisposable
    {
        const uint Copy=0x00cc0020,Layered=0x40000000;
        [DllImport("gdi32.dll",SetLastError=true)]
        static extern bool BitBlt(IntPtr dest,int x,int y,int w,int h,IntPtr from,int sx,int sy,uint op);
        [DllImport("gdi32.dll")] static extern bool GdiFlush();
        IntPtr dc,dib,old,scan;
        ShotFrame buffer;
        Graphics surface;
        Task initialPatch;
        Rectangle initialView;
        internal readonly Bitmap Image;
        internal readonly Size Size;
        internal ShotFrame(Size size)
        {
            Size=size;
            if(size.Width<=0 || size.Height<=0 || (long)size.Width*size.Height>64000000)
                throw new ArgumentOutOfRangeException("size");
            try{
                dc=Win.CreateCompatibleDC(IntPtr.Zero);
                var info=new Win.BMP{size=40,width=size.Width,height=-size.Height,planes=1,bitcount=32};
                dib=Win.CreateDIBSection(dc,ref info,0,out scan,IntPtr.Zero,0);
                if(dc==IntPtr.Zero || dib==IntPtr.Zero || scan==IntPtr.Zero)throw new Win32Exception();
                old=Win.SelectObject(dc,dib);
                if(old==IntPtr.Zero)throw new Win32Exception();
                Image=new Bitmap(size.Width,size.Height,size.Width*4,PixelFormat.Format32bppRgb,scan);
            }
            catch{Dispose();throw;}
        }
        internal static ShotFrame Grab(Rectangle bounds)
        {
            ShotStartup.Begin();
            var frame=new ShotFrame(bounds.Size);
            try{frame.Refresh(bounds.Location);return frame;}
            catch{frame.Dispose();throw;}
        }
        internal void Refresh(Point origin)
        {
            FinishFirstPaint();
            ResetBackdrop();
            layouts.Clear();passages.Clear();
            horizontalEdges=verticalEdges=null;edgeProbes=0;
            IntPtr screen=Win.GetDC(IntPtr.Zero);
            try{
                if(screen==IntPtr.Zero || !BitBlt(dc,0,0,Size.Width,Size.Height,screen,
                        origin.X,origin.Y,Copy|Layered))throw new Win32Exception(Marshal.GetLastWin32Error());
                GdiFlush();
            }
            finally{if(screen!=IntPtr.Zero)Win.ReleaseDC(IntPtr.Zero,screen);}
        }
        internal static ShotFrame From(Bitmap source)
        {
            var frame=new ShotFrame(source.Size);
            try{
                // GDI+ DrawImageUnscaled can apply the source image's DPI.
                // Specify both rectangles in pixels, as a captured DIB would.
                var pixels=new Rectangle(Point.Empty,source.Size);
                using(var g=Graphics.FromImage(frame.Image))g.DrawImage(source,pixels,pixels,GraphicsUnit.Pixel);
                return frame;
            }
            catch{frame.Dispose();throw;}
        }
        // Prepare the first composition while WinForms creates the overlay.
        // Both DIBs are owned by this thread. The worker uses only their raw
        // pixels after the capture flush. It never calls GDI or a UI method.
        internal void PrepareFirstPaint(Rectangle selection)
        {
            if(buffer!=null || (long)Size.Width*Size.Height<1800000 || Environment.ProcessorCount<4)return;
            buffer=new ShotFrame(Size);
            initialView=selection;
            GdiFlush();
            initialPatch=Task.Run(()=>Patch(new Rectangle(Point.Empty,Size),selection));
        }
        bool FinishFirstPaint()
        {
            if(initialPatch==null)return false;
            var work=initialPatch;initialPatch=null;
            work.GetAwaiter().GetResult();
            return true;
        }
        unsafe void Patch(Rectangle area,Rectangle selection)
        {
            var r=Rectangle.Intersect(area,new Rectangle(Point.Empty,Size));
            if(r.Width<=0 || r.Height<=0)return;
            var clear=Rectangle.Intersect(r,selection);
            int stride=Size.Width;
            uint* src=(uint*)scan+r.Top*stride+r.Left;
            uint* dst=(uint*)buffer.scan+r.Top*stride+r.Left;
            for(int y=r.Top;y<r.Bottom;y++,src+=stride,dst+=stride){
                if(y<clear.Top || y>=clear.Bottom || clear.Width<=0){Shade(src,dst,r.Width);continue;}
                int dx=clear.X-r.X;
                Shade(src,dst,dx);
                Buffer.MemoryCopy(src+dx,dst+dx,4*clear.Width,4*clear.Width);
                int end=dx+clear.Width;
                Shade(src+end,dst+end,r.Width-end);
            }
        }
        static unsafe void Shade(uint* src,uint* dst,int count)
        {
            int pairs=count>>1;
            ulong* a=(ulong*)src;
            ulong* b=(ulong*)dst;
            for(int i=0;i<pairs;i++){
                ulong v=a[i];
                b[i]=((v>>1)&0x007f7f7f007f7f7fUL)+((v>>3)&0x001f1f1f001f1f1fUL);
            }
            if((count&1)!=0){
                uint v=src[count-1];
                dst[count-1]=((v>>1)&0x007f7f7fU)+((v>>3)&0x001f1f1fU);
            }
        }
        [DllImport("gdi32.dll")] static extern int StretchDIBits(IntPtr dc,int dx,int dy,int dw,int dh,
            int sx,int sy,int sw,int sh,IntPtr bits,ref Win.BMP info,uint colors,uint op);
        [DllImport("gdi32.dll")] static extern int SetStretchBltMode(IntPtr dc,int mode);
        [DllImport("gdi32.dll")] static extern int IntersectClipRect(IntPtr dc,int l,int t,int r,int b);
        [DllImport("gdi32.dll")] static extern int SaveDC(IntPtr dc);
        [DllImport("gdi32.dll")] static extern bool RestoreDC(IntPtr dc,int state);
        internal void Preview(Graphics g,Rectangle clip,Bitmap source,Rectangle view,Action<Graphics> draw)
        {
            clip=Rectangle.Intersect(new Rectangle(Point.Empty,Size),clip);
            if(clip.Width<1 || clip.Height<1)return;
            if(surface==null)surface=Graphics.FromHdc(dc);
            if(!view.Contains(clip)){
                using(var fill=new SolidBrush(ShotUi.Night))surface.FillRectangle(fill,clip);
                surface.Flush(System.Drawing.Drawing2D.FlushIntention.Sync);
            }
            DrawScaled(dc,clip,source,view,Size.Height);
            var state=surface.Save();
            try{
                surface.SetClip(clip);
                draw(surface);
                surface.Flush(System.Drawing.Drawing2D.FlushIntention.Sync);
            }finally{surface.Restore(state);}
            IntPtr target=g.GetHdc();
            try{BitBlt(target,clip.X,clip.Y,clip.Width,clip.Height,dc,clip.X,clip.Y,Copy);}
            finally{g.ReleaseHdc(target);}
        }
        internal static void DrawScaled(IntPtr dc,Rectangle clip,Bitmap source,Rectangle view,int height)
        {
            if(view.IntersectsWith(clip)){
                // GDI may reject an enlarged destination over 32767 pixels.
                // Address the visible source rows directly, including one row
                // for the sampling edge. The zoomed image can be 128000px tall.
                int y=0,bottom=source.Height;
                var targetBox=view;
                if(view.Height>height){
                    double scale=view.Height/(double)source.Height;
                    // Use the viewport, not the invalidated sub-rectangle, to
                    // keep the sampling grid stable while marks are drawn.
                    y=Math.Max(0,(int)(-view.Top/scale)-1);
                    bottom=Math.Min(source.Height,(int)Math.Ceiling((height-view.Top)/scale)+1);
                    targetBox.Y=view.Y+(int)Math.Round(y*scale);
                    targetBox.Height=(int)Math.Round(bottom*scale)+view.Y-targetBox.Y;
                }
                var format=source.PixelFormat==PixelFormat.Format32bppRgb?PixelFormat.Format32bppRgb:PixelFormat.Format32bppArgb;
                var data=source.LockBits(new Rectangle(Point.Empty,source.Size),ImageLockMode.ReadOnly,format);
                int prior=SaveDC(dc);
                try{
                    if(data.Stride!=source.Width*4 || prior==0)throw new InvalidOperationException("Cannot display image.");
                    IntersectClipRect(dc,clip.Left,clip.Top,clip.Right,clip.Bottom);
                    SetStretchBltMode(dc,view.Width>=source.Width?3:4);
                    var info=new Win.BMP{size=40,width=source.Width,height=y-bottom,planes=1,bitcount=32};
                    StretchDIBits(dc,targetBox.X,targetBox.Y,targetBox.Width,targetBox.Height,0,0,source.Width,bottom-y,
                        IntPtr.Add(data.Scan0,y*data.Stride),ref info,0,Copy);
                }
                finally{RestoreDC(dc,prior);source.UnlockBits(data);}
            }
        }
        internal void Paint(Graphics g,Rectangle clip,Rectangle selection,Region damage=null,Action<Graphics> draw=null,Overlay ui=null)
        {
            if(clip.Width<1 || clip.Height<1)return;
            bool ready=FinishFirstPaint() && initialView==selection;
            if(buffer==null)buffer=new ShotFrame(Size);
            if(surface==null)surface=Graphics.FromHdc(buffer.dc);
            GdiFlush();
            RectangleF[] scans=null;
            if(damage!=null)using(var identity=new System.Drawing.Drawing2D.Matrix())scans=damage.GetRegionScans(identity);
            RectangleF[] source=null;
            if(ui!=null && !ready && LargeChange(clip,scans))
                ComposeMask(clip,damage,selection,ui,out source,out scans);
            else{
                if(!ready){
                    if(scans==null)Patch(clip,selection);
                    else foreach(var scanBox in scans)Patch(Rectangle.Round(scanBox),selection);
                }
                SimpleChange(clip,selection,ui,ready || scans==null && clip.Size==Size);
            }
            if(draw!=null){
                var state=surface.Save();
                try{
                    if(damage!=null)surface.SetClip(damage,System.Drawing.Drawing2D.CombineMode.Replace);
                    else surface.SetClip(clip);
                    draw(surface);
                    surface.Flush(System.Drawing.Drawing2D.FlushIntention.Sync);
                }finally{surface.Restore(state);}
            }
            IntPtr target=g.GetHdc();
            try{
                if(source!=null){
                    Present(target,dc,source);
                    Present(target,buffer.dc,scans);
                }
                else if(scans==null)
                    BitBlt(target,clip.X,clip.Y,clip.Width,clip.Height,buffer.dc,clip.X,clip.Y,Copy);
                else foreach(var scanBox in scans){
                    var part=Rectangle.Round(scanBox);
                    BitBlt(target,part.X,part.Y,part.Width,part.Height,buffer.dc,part.X,part.Y,Copy);
                }
            }
            finally{g.ReleaseHdc(target);}
        }
        // Copy single source pixels to the cells of the loupe in one pass.
        // The screen DIB is frozen; no further system reads are required.
        internal unsafe void ZoomLens(Bitmap image,Rectangle[] mask,Point to,Point from,int cell)
        {
            var all=new Rectangle(Point.Empty,image.Size);
            var b=image.LockBits(all,ImageLockMode.ReadWrite,PixelFormat.Format32bppPArgb);
            try{
                foreach(var part in mask){
                    var span=Rectangle.Intersect(part,all);
                    if(span.Width<1 || span.Height<1)continue;
                    for(int y=span.Top;y<span.Bottom;){
                        int iy=(y-to.Y)/cell,sy=from.Y+iy,stop=Math.Min(span.Bottom,to.Y+(iy+1)*cell);
                        if((uint)sy>=(uint)Size.Height || stop<=y)throw new ArgumentOutOfRangeException("from");
                        uint* src=(uint*)scan+sy*Size.Width;
                        uint* dst=(uint*)((byte*)b.Scan0+y*b.Stride);
                        for(int x=span.Left;x<span.Right;){
                            int ix=(x-to.X)/cell,sx=from.X+ix,end=Math.Min(span.Right,to.X+(ix+1)*cell);
                            if((uint)sx>=(uint)Size.Width || end<=x)throw new ArgumentOutOfRangeException("from");
                            uint color=src[sx] | 0xff000000U;
                            while(x<end)dst[x++]=color;
                        }
                        for(int j=y+1;j<stop;j++){
                            uint* row=(uint*)((byte*)b.Scan0+j*b.Stride);
                            Buffer.MemoryCopy(dst+span.Left,row+span.Left,span.Width*4,span.Width*4);
                        }
                        y=stop;
                    }
                }
            }finally{image.UnlockBits(b);}
        }
        internal void DropPreview()
        {
            FinishFirstPaint();
            ResetBackdrop();
            if(surface!=null){surface.Dispose();surface=null;}
            if(buffer!=null){buffer.Dispose();buffer=null;}
        }
        public void Dispose()
        {
            DropPreview();
            if(Image!=null)Image.Dispose();
            if(old!=IntPtr.Zero){Win.SelectObject(dc,old);old=IntPtr.Zero;}
            if(dib!=IntPtr.Zero){Win.DeleteObject(dib);dib=IntPtr.Zero;}
            if(dc!=IntPtr.Zero){Win.DeleteDC(dc);dc=IntPtr.Zero;}
        }
    }

    internal sealed partial class ShotDesktop
    {
        delegate bool Visitor(IntPtr hwnd,IntPtr param);
        [DllImport("user32.dll")] static extern bool EnumWindows(Visitor visit,IntPtr param);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr hwnd);
        [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr hwnd,int id,out Win.Bounds b,int size);
        [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr hwnd,int id,out int flag,int size);
        internal readonly Rectangle Bounds;
        internal readonly List<Rectangle> Windows=new List<Rectangle>(),Monitors=new List<Rectangle>();
        readonly List<IntPtr> windowIds=new List<IntPtr>();
        internal ShotDesktop(Rectangle desktop,bool includeWindows=true)
        {
            Bounds=desktop;
            foreach(var s in Screen.AllScreens){
                var part=Local(s.Bounds);
                if(part.Width>0 && part.Height>0)Monitors.Add(part);
            }
            if(Monitors.Count==0)Monitors.Add(new Rectangle(Point.Empty,Bounds.Size));
            // A simulated desktop has no real HWNDs. Do not let an
            // unrelated off-screen window supply controls for its image.
            if(includeWindows)EnumWindows(Visit,IntPtr.Zero);
        }
        Rectangle Local(Rectangle screen)
        {
            var r=Rectangle.Intersect(screen,Bounds);
            r.Offset(-Bounds.X,-Bounds.Y);
            return r;
        }
        bool Visit(IntPtr hwnd,IntPtr unused)
        {
            if(!IsWindowVisible(hwnd) || Win.IsIconic(hwnd) ||
                (Win.GetWindowLong(hwnd,-20)&Win.WS_EX_TRANSPARENT)!=0)return true;
            int cloaked;
            if(DwmGetWindowAttribute(hwnd,14,out cloaked,4)==0 && cloaked!=0)return true;
            Win.Bounds bounds;
            if(DwmGetWindowAttribute(hwnd,9,out bounds,16)!=0 && !Win.GetWindowRect(hwnd,out bounds))return true;
            var r=Local(Rectangle.FromLTRB(bounds.left,bounds.top,bounds.right,bounds.bottom));
            if(r.Width<12 || r.Height<12)return true;
            var name=new StringBuilder(48);
            Win.GetClassName(hwnd,name,name.Capacity);
            string klass=name.ToString();
            if(klass!="WorkerW" && klass!="Progman"){Windows.Add(r);windowIds.Add(hwnd);}
            return true;
        }
    }
}
