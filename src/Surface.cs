using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using System.Text;
using System.ComponentModel;

namespace Rossi
{
    internal static class Win
    {
        internal const int WS_EX_TOPMOST=8;
        internal const int WS_EX_NOACTIVATE=0x08000000, WS_EX_LAYERED=0x80000, WS_EX_TRANSPARENT=0x20, WS_EX_TOOLWINDOW=0x80;
        internal const uint MOVE=0x0015, ORDER=0x0013;
        internal static IntPtr Topmost=new IntPtr(-1), Normal=new IntPtr(-2);
        [StructLayout(LayoutKind.Sequential)]
        internal struct BMP {
            public uint size;
            public int width, height;
            public short planes, bitcount;
            public uint compression, imagesize;
            public int xppm,yppm;
            public uint used,important;
        }
        [StructLayout(LayoutKind.Sequential,Pack=1)]
        internal struct Blend {public byte op,flags,alpha,format;}
        [StructLayout(LayoutKind.Sequential)]
        public struct Margins {public int left,right,top,bottom;}
        [StructLayout(LayoutKind.Sequential)]
        internal struct Bounds {public int left,top,right,bottom;}
        [DllImport("user32.dll")] internal static extern bool SetProcessDpiAwarenessContext(IntPtr level);
        [DllImport("user32.dll")] internal static extern bool SetProcessDPIAware();
        [DllImport("user32.dll")] internal static extern uint GetDpiForWindow(IntPtr hwnd);
        [DllImport("user32.dll")] internal static extern IntPtr GetDC(IntPtr hwnd);
        [DllImport("user32.dll")] internal static extern int ReleaseDC(IntPtr hwnd,IntPtr dc);
        [DllImport("gdi32.dll")] internal static extern IntPtr CreateCompatibleDC(IntPtr src);
        [DllImport("gdi32.dll")] internal static extern IntPtr SelectObject(IntPtr dc,IntPtr obj);
        [DllImport("gdi32.dll")] internal static extern bool DeleteObject(IntPtr obj);
        [DllImport("gdi32.dll")] internal static extern bool DeleteDC(IntPtr dc);
        [DllImport("gdi32.dll")] internal static extern IntPtr CreateDIBSection(IntPtr dc, ref BMP bmp, uint mode,out IntPtr bits,IntPtr s,uint offset);
        [DllImport("user32.dll", SetLastError=true)] internal static extern bool UpdateLayeredWindow(IntPtr hwnd,IntPtr target,ref Point at,ref Size size,IntPtr dc,ref Point origin,int key,ref Blend settings,int flags);
        [DllImport("user32.dll")] internal static extern bool SetWindowPos(IntPtr hwnd,IntPtr after,int x,int y,int w,int h,uint flags);
        [DllImport("user32.dll")] internal static extern int GetWindowLong(IntPtr hwnd,int index);
        [DllImport("user32.dll")] internal static extern int SetWindowLong(IntPtr hwnd,int index,int value);
        [DllImport("user32.dll")] internal static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] internal static extern bool GetWindowRect(IntPtr h,out Bounds box);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] internal static extern int GetClassName(IntPtr hwnd,StringBuilder name,int len);
        [DllImport("user32.dll")] internal static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll")] internal static extern IntPtr WindowFromPoint(Point p);
        [DllImport("user32.dll")] internal static extern int GetGuiResources(IntPtr process,int flags);
        [DllImport("dwmapi.dll")] internal static extern int DwmSetWindowAttribute(IntPtr hwnd,int key,ref int value,int len);
        [DllImport("dwmapi.dll")] internal static extern int DwmExtendFrameIntoClientArea(IntPtr hwnd,ref Margins m);
        [DllImport("dwmapi.dll")] internal static extern int DwmIsCompositionEnabled(out bool yes);
        [DllImport("dwmapi.dll")] internal static extern int DwmFlush();

        internal static void Init()
        {
            try {SetProcessDpiAwarenessContext(new IntPtr(-4));} catch (EntryPointNotFoundException){SetProcessDPIAware();}
        }
        [StructLayout(LayoutKind.Explicit,Size=220,CharSet=CharSet.Unicode)]
        struct CurrentMode
        {
            [FieldOffset(68)] public ushort size;
            [FieldOffset(184)] public uint hz;
        }
        [DllImport("user32.dll",CharSet=CharSet.Unicode)]
        static extern bool EnumDisplaySettings(string device,int mode,ref CurrentMode value);
        internal static int DisplayHz(string device)
        {
            var m=new CurrentMode{size=220};
            if(!EnumDisplaySettings(device,-1,ref m) || m.hz<24 || m.hz>1000)return 60;
            return Math.Max(30,Math.Min(144,(int)m.hz));
        }
        internal static float Dpi(IntPtr h)
        {
            try {var v=GetDpiForWindow(h); return Math.Max(1,Math.Min(3,v/96f));}
            catch(EntryPointNotFoundException){return 1f;}
        }
        internal static bool CoversDisplay(Rectangle monitor,Rectangle workArea,Rectangle frame,bool maximized=false){
            if(monitor.Width<=0 || monitor.Height<=0 || frame.Width<=0 || frame.Height<=0)return false;
            // The taskbar can occupy any edge, also on a secondary display.
            if(workArea.Width<=0 || workArea.Height<=0 || !monitor.Contains(workArea))workArea=monitor;
            if(frame.Contains(workArea))return true;
            // Allow physical pixel rounding on maximized windows only.
            return maximized && Rectangle.Inflate(frame,2,2).Contains(workArea);
        }
        internal static bool InFullScreen(Rectangle monitor)
        {
            return InFullScreen(monitor,Screen.GetWorkingArea(monitor));
        }
        internal static bool InFullScreen(Rectangle monitor,Rectangle workArea)
        {
            return WindowCoverage.Blocks(GetForegroundWindow(),monitor,workArea);
        }
    }

    // A small persistent premultiplied DIB. No allocating HBITMAP or GetDC-style
    // desktop reads on an animation tick. The only target is our own window.
    internal sealed class Pixels : IDisposable
    {
        IntPtr dc, dib, old;
        internal readonly IntPtr Data;
        internal readonly Bitmap Image;
        internal readonly Graphics G;
        internal readonly Size Size;
        internal Pixels(Size size)
        {
            if(size.Width<1 || size.Width>4096 || size.Height<1 || size.Height>4096) throw new ArgumentOutOfRangeException("size");
            Size=size;
            var info=new Win.BMP {size=40,width=size.Width,height=-size.Height,planes=1,bitcount=32};
            IntPtr bits;
            dc=Win.CreateCompatibleDC(IntPtr.Zero);
            dib=Win.CreateDIBSection(dc,ref info,0,out bits,IntPtr.Zero,0);
            if(dc==IntPtr.Zero || dib==IntPtr.Zero || bits==IntPtr.Zero){Dispose();throw new Win32Exception("Could not create sprite surface.");}
            Data=bits;
            old=Win.SelectObject(dc,dib);
            Image=new Bitmap(size.Width,size.Height,size.Width*4,PixelFormat.Format32bppPArgb,bits);
            G=Graphics.FromImage(Image);
        }
        internal bool Present(IntPtr h,Point at,byte opacity,Size viewport)
        {
            G.Flush(System.Drawing.Drawing2D.FlushIntention.Sync);
            var src=Point.Empty;
            var size=viewport;
            var blend=new Win.Blend {alpha=opacity,format=1};
            return Win.UpdateLayeredWindow(h,IntPtr.Zero,ref at,ref size,dc,ref src,0,ref blend,2);
        }
        public void Dispose()
        {
            if(G!=null)G.Dispose();
            if(Image!=null)Image.Dispose();
            if(old!=IntPtr.Zero){Win.SelectObject(dc,old);old=IntPtr.Zero;}
            if(dib!=IntPtr.Zero){Win.DeleteObject(dib);dib=IntPtr.Zero;}
            if(dc!=IntPtr.Zero){Win.DeleteDC(dc);dc=IntPtr.Zero;}
        }
    }

    internal class Passive : Form
    {
        internal Passive()
        {
            FormBorderStyle=FormBorderStyle.None;
            ShowInTaskbar=false;
            StartPosition=FormStartPosition.Manual;
            AutoScaleMode=AutoScaleMode.None;
            MinimizeBox=MaximizeBox=false;
            TopMost=true; Location=new Point(-10000,-10000);
            Size=new Size(2,2);
        }
        protected override bool ShowWithoutActivation {get{return true;}}
        protected override CreateParams CreateParams {
            get {var cp=base.CreateParams; cp.ExStyle|=Win.WS_EX_TOOLWINDOW|Win.WS_EX_NOACTIVATE;return cp;}
        }
        protected override void WndProc(ref Message m)
        {
            if(m.Msg==0x0021){m.Result=(IntPtr)3;return;}
            base.WndProc(ref m);
        }
        // UpdateLayeredWindow does not always invalidate WinForms' bounds
        // cache. Hit testing and movement must use the compositor's actual rect.
        internal Rectangle ActualBounds
        {
            get{
                Win.Bounds b;
                return IsHandleCreated && Win.GetWindowRect(Handle,out b)
                    ?Rectangle.FromLTRB(b.left,b.top,b.right,b.bottom):Bounds;
            }
        }
        internal void Go(Point p)
        {
            if(p!=ActualBounds.Location)Win.SetWindowPos(Handle,IntPtr.Zero,p.X,p.Y,0,0,Win.MOVE);
        }
        internal void Passthrough(bool value)
        {
            int ex=Win.GetWindowLong(Handle,-20);
            int to=value ? ex|Win.WS_EX_TRANSPARENT : ex&~Win.WS_EX_TRANSPARENT;
            if(ex!=to)Win.SetWindowLong(Handle,-20,to);
        }
    }
    internal class Layer : Passive
    {
        internal Pixels Surface;
        Size viewport;
        internal int Errors;
        internal event Action<int> Wheel;
        // TopMost is a managed preference. Explorer and other window managers
        // can change the native band independently while the form is visible.
        bool bandDirty=true;
        int lastCheck,backoff;
        internal int BandRepairs;
        internal bool CheckBand(bool wanted)
        {
            if(!Visible || !IsHandleCreated || IsDisposed)return false;
            int now=Environment.TickCount;
            uint since=unchecked((uint)(now-lastCheck));
            if(since<(bandDirty?backoff:1150))return false;
            bandDirty=false;lastCheck=now;backoff=50;
            if(((Win.GetWindowLong(Handle,-20)&Win.WS_EX_TOPMOST)!=0)==wanted || Win.IsIconic(Handle))return false;
            // Don't grab input, move the owner, or repeatedly raise a window
            // already in the requested band. Always respect an explicit opt-out.
            bool ok=Win.SetWindowPos(Handle,wanted?Win.Topmost:Win.Normal,0,0,0,0,Win.ORDER|0x0200);
            if(ok)BandRepairs++;
            backoff=ok?125:800;bandDirty=true;
            return ok;
        }
        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);bandDirty=true;backoff=0;
        }
        protected override CreateParams CreateParams {
            get {var cp=base.CreateParams; cp.ExStyle|=Win.WS_EX_LAYERED;return cp;}
        }
        protected override void WndProc(ref Message m)
        {
            // WM_WINDOWPOSCHANGED / WM_STYLECHANGED. Reconcile in the
            // existing animation loop, outside the native position callback.
            if(m.Msg==0x47 || m.Msg==0x7d)bandDirty=true;
            if(m.Msg==0x20A && Wheel!=null){Wheel((short)((long)m.WParam>>16));m.Result=IntPtr.Zero;return;}
            base.WndProc(ref m);
        }
        internal Graphics Clear(Size s){return Clear(s,s);}
        internal Graphics Clear(Size s,Size reserve)
        {
            viewport=s;
            reserve=new Size(Math.Max(s.Width,reserve.Width),Math.Max(s.Height,reserve.Height));
            if(Surface==null || Surface.Size!=reserve)
            {
                var fresh=new Pixels(reserve);
                if(Surface!=null)Surface.Dispose();
                Surface=fresh;
            }
            var g=Surface.G;
            g.ResetTransform();g.ResetClip();g.Clear(Color.Transparent);
            return g;
        }
        internal void Present(Point origin,byte alpha)
        {
            if(Surface==null)return;
            bool ok=Surface.Present(Handle,origin,alpha,viewport);
            if(!ok){Errors++;return;}
            if(!Visible) Show();
        }
        protected override void Dispose(bool closing)
        {
            if(closing && Surface!=null){Surface.Dispose();Surface=null;}
            base.Dispose(closing);
        }
    }
}
