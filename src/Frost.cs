using System;
using System.Drawing;
using System.Numerics;
using System.Windows.Forms;
using System.Runtime.InteropServices;
using Windows.UI.Composition;
using Windows.UI.Composition.Desktop;

namespace Rossi
{
    // HostBackdropBrush samples Windows' compositor. The geometry, including its
    // rounded corners, is clipped in the compositor rather than painted as the
    // background of a rectangular top-level window.
    internal sealed class Acrylic : Passive
    {
        [ComImport,Guid("29E691FA-4567-4DCA-B319-D0F207EB6807"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface DesktopInterop
        {
            void CreateDesktopWindowTarget(IntPtr hwnd,[MarshalAs(UnmanagedType.Bool)]bool top,out IntPtr target);
        }
        [StructLayout(LayoutKind.Sequential)]
        struct QueueOptions { internal int bytes,thread,apartment; }
        [DllImport("CoreMessaging.dll",ExactSpelling=true)] static extern int CreateDispatcherQueueController(QueueOptions opts,out IntPtr result);
        [ThreadStatic] static Compositor context;
        [ThreadStatic] static IntPtr queue;
        DesktopWindowTarget output;
        SpriteVisual visual;
        CompositionRoundedRectangleGeometry geometry;
        CompositionGeometricClip clip;
        CompositionBackdropBrush brush;
        bool tried,valid;
        int previousRadius;
        internal bool Ready {get{return valid;}}
        internal void Theme(bool dark){}
        protected override CreateParams CreateParams {
            get{var cp=base.CreateParams;cp.ExStyle|=0x00200000|Win.WS_EX_TRANSPARENT;return cp;}
        }
        protected override void WndProc(ref Message m)
        {
            if(m.Msg==0x84){m.Result=new IntPtr(-1);return;}
            base.WndProc(ref m);
        }
        protected override void OnPaintBackground(PaintEventArgs e){}
        protected override void OnPaint(PaintEventArgs e){}
        internal bool EnableGlass()
        {
            if(tried)return valid;
            tried=true;
            try
            {
                bool comp;
                if(SystemInformation.HighContrast || Win.DwmIsCompositionEnabled(out comp)!=0 || !comp)return false;
                int one=1;
                if(Win.DwmSetWindowAttribute(Handle,17,ref one,4)!=0)return false;
                Win.DwmSetWindowAttribute(Handle,33,ref one,4);
                Setup();
                valid=true;
            }
            catch(Exception e){System.Diagnostics.Debug.WriteLine(e);valid=false;}
            return valid;
        }
        void Setup()
        {
            if(context==null)
            {
                if(queue==IntPtr.Zero && Windows.System.DispatcherQueue.GetForCurrentThread()==null)
                    Marshal.ThrowExceptionForHR(CreateDispatcherQueueController(new QueueOptions{bytes=12,thread=2,apartment=2},out queue));
                context=new Compositor();
            }
            IntPtr raw;
            var desktop=(DesktopInterop)(object)context;
            desktop.CreateDesktopWindowTarget(Handle,true,out raw);
            try{output=(DesktopWindowTarget)Marshal.GetObjectForIUnknown(raw);}
            finally{Marshal.Release(raw);}
            brush=context.CreateHostBackdropBrush();
            geometry=context.CreateRoundedRectangleGeometry();
            clip=context.CreateGeometricClip(geometry);
            visual=context.CreateSpriteVisual();
            visual.Brush=brush;
            visual.Clip=clip;
            output.Root=visual;
        }
        internal bool Under(Layer face,Rectangle r,int radius)
        {
            if(!EnableGlass() || r.Width<1 || r.Height<1)return false;
            if(Size!=r.Size || radius!=previousRadius)
            {
                previousRadius=radius;
                Size=r.Size;
                var sz=new Vector2(r.Width,r.Height);
                geometry.Size=sz;
                geometry.CornerRadius=new Vector2(radius,radius);
                visual.Size=sz;
            }
            if(!Visible){Location=r.Location;Show();}
            Win.SetWindowPos(Handle,face.Handle,r.X,r.Y,r.Width,r.Height,0x0010);
            return true;
        }
        // One non-activating backdrop window for all secondary cards. A window
        // region leaves desktop gaps outside the hit surface, while composition
        // clips each card separately with antialiased corners.
        sealed class Row : IDisposable
        {
            internal Rectangle Bounds;
            internal readonly SpriteVisual Sprite;
            readonly CompositionRoundedRectangleGeometry shape;
            readonly CompositionGeometricClip mask;
            internal Row(CompositionBackdropBrush backdrop){
                Sprite=context.CreateSpriteVisual();
                shape=context.CreateRoundedRectangleGeometry();
                mask=context.CreateGeometricClip(shape);
                Sprite.Brush=backdrop;Sprite.Clip=mask;
            }
            internal void Set(Rectangle rect,int radius){
                Bounds=rect;
                Sprite.Offset=new Vector3(rect.X,rect.Y,0);
                Sprite.Size=shape.Size=new Vector2(rect.Width,rect.Height);
                shape.CornerRadius=new Vector2(radius,radius);
            }
            public void Dispose(){Sprite.Dispose();mask.Dispose();shape.Dispose();}
        }
        ContainerVisual group;
        Row[] rows;
        int shown;
        internal bool UnderRows(Layer face,Rectangle[] cards,int count,int radius,bool force)
        {
            if(count==0){if(Visible)Hide();return true;}
            if(!EnableGlass())return false;
            if(group==null){
                group=context.CreateContainerVisual();
                rows=new Row[cards.Length];
                output.Root=group;
            }
            var outer=cards[0];
            for(int i=1;i<count;i++)outer=Rectangle.Union(outer,cards[i]);
            bool changed=shown!=count || previousRadius!=radius;
            for(int i=0;i<count;i++){
                cards[i].Offset(-outer.X,-outer.Y);
                if(!changed && rows[i].Bounds!=cards[i])changed=true;
            }
            if(changed){
                Size=outer.Size;
                group.Size=new Vector2(outer.Width,outer.Height);
                for(int i=count;i<shown;i++)rows[i].Sprite.IsVisible=false;
                var region=new Region();region.MakeEmpty();
                for(int i=0;i<count;i++){
                    if(rows[i]==null){
                        rows[i]=new Row(brush);
                        group.Children.InsertAtTop(rows[i].Sprite);
                    }
                    var rect=cards[i];
                    rows[i].Sprite.IsVisible=true;
                    rows[i].Set(rect,radius);
                    // The compositor clips each curve. Keep one physical pixel
                    // around it so the integer window region never cuts it off.
                    using(var path=Glass.Rounded(Rectangle.Inflate(rect,1,1),radius+1))region.Union(path);
                }
                Region=region;
                shown=count;previousRadius=radius;
            }
            if(!force && !changed && Visible && ActualBounds==outer)return true;
            if(!Visible){Location=outer.Location;Show();}
            return Win.SetWindowPos(Handle,face.Handle,outer.X,outer.Y,outer.Width,outer.Height,0x0010);
        }
        protected override void Dispose(bool disposing)
        {
            if(disposing && output!=null)
            {
                try{
                    output.Root=null;
                    if(group!=null){
                        group.Children.RemoveAll();
                        foreach(var row in rows)if(row!=null)row.Dispose();
                        group.Dispose();
                    }
                    if(visual!=null)visual.Dispose();
                    if(clip!=null)clip.Dispose();
                    if(geometry!=null)geometry.Dispose();
                    if(brush!=null)brush.Dispose();
                    output.Dispose();
                }catch(COMException){}
                output=null;
            }
            base.Dispose(disposing);
        }
    }
}
