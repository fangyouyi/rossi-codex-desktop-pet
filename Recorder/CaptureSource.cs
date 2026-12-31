using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Text;
using System.Windows.Forms;
using Windows.Graphics;
using Windows.Graphics.Capture;
using Windows.Graphics.DirectX;
using Windows.Graphics.DirectX.Direct3D11;

namespace Rossi.Recording
{
    internal sealed class Target
    {
        [StructLayout(LayoutKind.Sequential)] struct Rect {internal int Left,Top,Right,Bottom;}
        [StructLayout(LayoutKind.Explicit,Size=220,CharSet=CharSet.Unicode)]
        struct CurrentMode
        {
            [FieldOffset(68)] internal ushort Size;
            [FieldOffset(184)] internal uint Hz;
        }
        [DllImport("user32.dll",CharSet=CharSet.Unicode)]
        static extern bool EnumDisplaySettings(string device,int mode,ref CurrentMode value);
        [DllImport("user32.dll")] static extern IntPtr MonitorFromPoint(Point point,int flags);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h,out Rect rect);
        [DllImport("user32.dll")] static extern int GetWindowThreadProcessId(IntPtr h,out int process);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetWindowText(IntPtr h,StringBuilder title,int max);
        [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h,int attr,out int value,int bytes);
        [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h,int attr,out Rect value,int bytes);
        delegate bool Callback(IntPtr h,IntPtr arg);
        [DllImport("user32.dll")] static extern bool EnumWindows(Callback fn,IntPtr data);
        internal bool Display;
        internal IntPtr Handle;
        internal string Title,Device;
        internal Rectangle Bounds,Region;
        int pid;
        internal int ProcessId {
            get {
                if(Display || pid<=0 || !Valid) throw new InvalidOperationException("无法确认录音应用，请重新选择窗口");
                return pid;
            }
        }
        internal Size Size { get {return Region.IsEmpty?Bounds.Size:Region.Size;} }
        internal int RefreshRate {
            get {
                // The companion's animation clock limits itself to 144 Hz.
                // Show the physical mode here, including faster game panels.
                if(!Display || string.IsNullOrEmpty(Device)) return 0;
                var mode=new CurrentMode{Size=220};
                return EnumDisplaySettings(Device,-1,ref mode) && mode.Hz>=10 && mode.Hz<=2000?(int)mode.Hz:0;
            }
        }
        internal bool Valid {
            get {
                if(Handle==IntPtr.Zero) return false;
                if(Display) return Displays().Exists(t=>t.Device==Device && t.Handle==Handle && t.Bounds==Bounds);
                int current;
                return GetWindowThreadProcessId(Handle,out current)!=0 && pid==current && IsWindowVisible(Handle);
            }
        }
        internal bool Minimized {get {return !Display && IsIconic(Handle);}}
        internal static Target Initial(Config c)
        {
            var screens=Displays();
            var last=screens.Find(t=>t.Device==c.Monitor);
            if(c.LastMode==0 && (last!=null || string.IsNullOrEmpty(c.Monitor))) return last??screens[0];
            // Remember intent, never persist private titles, rectangles or HWNDs.
            // Require explicit selection if the source is no longer available.
            var screen=last??screens[0];
            return new Target {Display=c.LastMode!=1,Device=screen.Device,Bounds=screen.Bounds,
                Region=c.LastMode==2?new Rectangle(Point.Empty,screen.Size):Rectangle.Empty,
                Title=c.LastMode==1?"请选择窗口":c.LastMode==2?"请框选区域":"请重新选择屏幕"};
        }
        internal Target Cropped(Rectangle rect)
        {
            if(!Display || rect.Width<64 || rect.Height<64 || !new Rectangle(Point.Empty,Bounds.Size).Contains(rect))
                throw new ArgumentException("请在同一块屏幕内选择至少 64 × 64 像素的区域");
            var item=(Target)MemberwiseClone();
            item.Region=rect;item.Title="选定区域";
            return item;
        }

        internal static List<Target> Displays()
        {
            var list=new List<Target>(); int i=0;
            foreach(var s in Screen.AllScreens) {
                ++i;
                list.Add(new Target {
                    Display=true, Bounds=s.Bounds, Device=s.DeviceName,
                    Title=s.Primary?"主屏幕":"显示器 "+i,
                    Handle=MonitorFromPoint(new Point(s.Bounds.Left+2,s.Bounds.Top+2),0)
                });
            }
            list.Sort((a,b)=>(a.Title=="主屏幕"?0:1).CompareTo(b.Title=="主屏幕"?0:1));
            return list;
        }
        internal static Target ForWindow(IntPtr h)
        {
            Rect bounds; int id;
            GetWindowThreadProcessId(h,out id);
            if(DwmGetWindowAttribute(h,9,out bounds,16)!=0) GetWindowRect(h,out bounds);
            var name=new StringBuilder(256);
            GetWindowText(h,name,name.Capacity);
            return new Target {Handle=h,Title=name.ToString().Trim(),pid=id,
                Bounds=Rectangle.FromLTRB(bounds.Left,bounds.Top,bounds.Right,bounds.Bottom)};
        }
        internal static List<Target> Windows()
        {
            int me;
            using(var current=Process.GetCurrentProcess()) me=current.Id;
            var list=new List<Target>();
            EnumWindows((hwnd,_)=>{
                int hidden,p;
                if(!IsWindowVisible(hwnd) || IsIconic(hwnd) ||
                    GetWindowThreadProcessId(hwnd,out p)==0 || p==me ||
                    (DwmGetWindowAttribute(hwnd,14,out hidden,4)==0 && hidden!=0)) return true;
                var t=ForWindow(hwnd);
                if(t.Title.Length!=0 && t.Size.Width>=64 && t.Size.Height>=64 && t.Title!="Program Manager")
                    list.Add(t);
                return true;
            },IntPtr.Zero);
            return list;
        }
    }

    internal sealed class CaptureSource : IDisposable
    {
        [ComImport,Guid("3628e81b-3cac-4c60-b7f4-23ce0e0c3356"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface CaptureInterop {
            void CreateForWindow(IntPtr window,ref Guid id,out IntPtr item);
            void CreateForMonitor(IntPtr monitor,ref Guid id,out IntPtr item);
        }
        [ComImport,Guid("a9b3d012-3df2-4ee3-b8d1-8695f457d3c1"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface DxgiAccess { void GetInterface(ref Guid id,out IntPtr resource); }
        [DllImport("d3d11.dll")] static extern int CreateDirect3D11DeviceFromDXGIDevice(IntPtr native,out IntPtr device);
        const DirectXPixelFormat Format=DirectXPixelFormat.B8G8R8A8UIntNormalized;
        readonly Target target;
        IDirect3DDevice device;
        GraphicsCaptureItem item;
        GraphicsCaptureSession session;
        Direct3D11CaptureFramePool frames;
        Direct3D11CaptureFrame held;
        IDirect3DSurface heldSurface;
        SizeInt32 allotted;
        IntPtr texture;
        volatile bool closed;
        bool started;
        internal bool Closed {get{return closed;}}
        internal IntPtr Texture {get{return texture;}}
        internal Size Size {get{return Crop.Size;}}
        internal Rectangle Crop {get;private set;}
        internal long Timestamp {get;private set;}
        internal CaptureSource(Hardware gpu,Target selection,bool cursor,int fps)
        {
            target=selection;
            if(!GraphicsCaptureSession.IsSupported()) throw new NotSupportedException("当前桌面不支持 Windows 图形捕获");
            if(!target.Valid || target.Minimized) throw new InvalidOperationException("录制目标不可用，请重新选择屏幕或还原窗口");
            try {
                var interop=(CaptureInterop)WindowsRuntimeMarshal.GetActivationFactory(typeof(GraphicsCaptureItem));
                var id=new Guid("79c3f95b-31f7-4ec2-a464-632ef5d30760");
                IntPtr p;
                if(target.Display) interop.CreateForMonitor(target.Handle,ref id,out p);
                else interop.CreateForWindow(target.Handle,ref id,out p);
                try { item=(GraphicsCaptureItem)Marshal.GetObjectForIUnknown(p); }
                finally { Native.Release(ref p); }
                allotted=item.Size;
                Crop=Rect(allotted);
                if(Size.Width<64 || Size.Height<64) throw new InvalidOperationException("请放大要录的窗口后重试");
                var dxgi=Native.Query(gpu.Device,new Guid("54ec77fa-1377-44e6-8c32-88fd5f44c84c"));
                try {Native.Check(CreateDirect3D11DeviceFromDXGIDevice(dxgi,out p),"连接图形捕获设备");}
                finally {Native.Release(ref dxgi);}
                try {device=(IDirect3DDevice)Marshal.GetObjectForIUnknown(p);}
                finally {Native.Release(ref p);}
                item.Closed+=OnClosed;
                frames=Direct3D11CaptureFramePool.CreateFreeThreaded(device,Format,3,allotted);
                session=frames.CreateCaptureSession(item);
                session.IsCursorCaptureEnabled=cursor;
                // Cap the system producer on high refresh displays when available.
                // Keep a little headroom to avoid rounding a refresh interval up.
                try {session.MinUpdateInterval=TimeSpan.FromTicks(VideoPlan.Second/(3*fps));}
                catch(COMException) {} catch(MissingMethodException) {} catch(InvalidCastException) {}
            } catch { Dispose(); throw; }
        }
        void OnClosed(GraphicsCaptureItem sender,object args) { closed=true; }
        Rectangle Rect(SizeInt32 size)
        {
            var full=new Rectangle(0,0,size.Width,size.Height);
            if(!target.Display || target.Region.IsEmpty) return full;
            if(!full.Contains(target.Region)) throw new InvalidOperationException("显示器尺寸已改变，请重新框选区域");
            return target.Region;
        }
        void Drop()
        {
            Native.Release(ref texture);
            if(heldSurface!=null){heldSurface.Dispose();heldSurface=null;}
            if(held!=null){held.Dispose();held=null;}
        }
        // Hold one frame while the source is idle. The other two slots absorb
        // jitter. Never let a slow frame create an ever-growing input queue.
        internal bool Poll(long earliest=long.MaxValue)
        {
            // The encoder and audio endpoint can take several frames to open.
            // Start the producer only once the consumer is ready to avoid a
            // stale initial frame followed by a jump.
            if(!started && !closed) {session.StartCapture();started=true;}
            bool changed=false;
            for(int i=0;i<3 && !closed;i++) {
                var frame=frames.TryGetNextFrame();
                if(frame==null) break;
                try {
                    var s=frame.ContentSize;
                    if(s.Width<2 || s.Height<2) break;
                    if(s.Width!=allotted.Width || s.Height!=allotted.Height) {
                        if(target.Display) throw new InvalidOperationException("显示分辨率已改变，已停止录制");
                        frame.Dispose();frame=null;
                        Drop(); allotted=s; Crop=Rect(s);
                        frames.Recreate(device,Format,3,allotted);
                        return false;
                    }
                    // During a resize the compositor can publish the new
                    // ContentSize on an old, clipped pool texture. Never give
                    // the video processor a rectangle outside that texture.
                    var surface=frame.Surface;
                    var actual=surface.Description;
                    if(actual.Width<s.Width || actual.Height<s.Height) {surface.Dispose();continue;}
                    Drop();
                    // The WinRT projection of Surface has its own lifetime.
                    // Closing just the frame leaves the texture alive until
                    // its managed wrapper happens to be collected.
                    heldSurface=surface;
                    Guid id=Hardware.TextureId;
                    ((DxgiAccess)(object)surface).GetInterface(ref id,out texture);
                    Timestamp=frame.SystemRelativeTime.Ticks;
                    held=frame;frame=null;changed=true;
                    // At similar source/output rates two frames can arrive on
                    // one tick. Leave an on-time successor queued for next tick.
                    if(Timestamp>=earliest) break;
                } finally { if(frame!=null) frame.Dispose(); }
            }
            return changed;
        }
        public void Dispose()
        {
            closed=true;
            if(item!=null) {try{item.Closed-=OnClosed;} catch(COMException){} item=null;}
            if(session!=null){session.Dispose();session=null;}
            Drop();
            if(frames!=null){frames.Dispose();frames=null;}
            if(device!=null){device.Dispose();device=null;}
        }
    }
}
