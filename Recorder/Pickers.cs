using System;
using System.Runtime.InteropServices;
using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using DRect=System.Drawing.Rectangle;
using DSize=System.Drawing.Size;

namespace Rossi.Recording
{
    internal static class FolderPicker
    {
        [DllImport("shell32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
        static extern int SHCreateItemFromParsingName(string path,IntPtr context,ref Guid iid,out IntPtr item);
        delegate int Title(IntPtr self,[MarshalAs(UnmanagedType.LPWStr)] string value);
        delegate int PathName(IntPtr item,uint type,out IntPtr text);
        internal static string Show(IntPtr owner,string current)
        {
            var dialog=Native.Create("dc1c5a9c-e88a-4dde-a5a1-60f82a20aef7","d57c7288-d4ad-4768-be02-9d969532d960","打开文件夹选择器");
            IntPtr folder=IntPtr.Zero,selected=IntPtr.Zero,text=IntPtr.Zero;
            try {
                var iid=new Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe");
                int options;
                Native.Check(Native.Call<Native.ReadInt>(dialog,10)(dialog,out options),"读取文件夹选项");
                Native.Check(Native.Call<Native.WriteInt>(dialog,9)(dialog,options|0x2000868),"配置保存位置选择器");
                Native.Call<Title>(dialog,17)(dialog,"洛茜 · 选择录像保存位置");
                if(SHCreateItemFromParsingName(current,IntPtr.Zero,ref iid,out folder)>=0)
                    Native.Call<Native.WritePointer>(dialog,12)(dialog,folder);
                int hr=Native.Call<Native.WritePointer>(dialog,3)(dialog,owner);
                if(hr==unchecked((int)0x800704c7)) return null;
                Native.Check(hr,"选择保存位置");
                Native.Check(Native.Call<Native.ReadPointer>(dialog,20)(dialog,out selected),"读取文件夹");
                Native.Check(Native.Call<PathName>(selected,5)(selected,0x80058000,out text),"请使用普通的文件系统目录");
                return Marshal.PtrToStringUni(text);
            } finally {
                if(text!=IntPtr.Zero) Marshal.FreeCoTaskMem(text);
                Native.Release(ref selected);Native.Release(ref folder);Native.Release(ref dialog);
            }
        }
    }

    // Live, transparent marquee. No screenshot or desktop bitmap is needed.
    internal sealed class RegionPicker : Window
    {
        readonly Target screen;
        readonly Brush shade=new SolidColorBrush(Color.FromArgb(109,26,24,23));
        readonly Brush cut=new SolidColorBrush(Color.FromArgb(1,255,255,255));
        readonly Brush accent=new SolidColorBrush(Color.FromRgb(255,113,97));
        readonly Brush badge=new SolidColorBrush(Color.FromArgb(235,42,40,39));
        readonly Pen outline;
        readonly Typeface typography=new Typeface(new FontFamily("Microsoft YaHei UI"),FontStyles.Normal,FontWeights.SemiBold,FontStretches.Normal);
        bool selecting;
        Point start,here;
        internal Target Selection {get;private set;}

        internal RegionPicker(Target target)
        {
            screen=target;
            outline=new Pen(accent,1.5);
            ShowInTaskbar=false;Topmost=true;ResizeMode=ResizeMode.NoResize;WindowStyle=WindowStyle.None;
            AllowsTransparency=true;Background=Brushes.Transparent;Cursor=Cursors.Cross;
            WindowStartupLocation=WindowStartupLocation.Manual; Left=-9000;Top=-9000;
            Title="洛茜 · 选择录制区域";
            SourceInitialized+=(s,e)=>Place();
            ContentRendered+=(s,e)=>{Place();Activate();};
            PreviewKeyDown+=(s,e)=>{if(e.Key==Key.Escape)Close();};
            MouseRightButtonDown+=(s,e)=>Close();
            MouseLeftButtonDown+=(s,e)=>{start=here=e.GetPosition(this);selecting=CaptureMouse();InvalidateVisual();};
            MouseMove+=(s,e)=>{if(selecting){here=e.GetPosition(this);InvalidateVisual();}};
            MouseLeftButtonUp+=(s,e)=>{
                if(!selecting) return;
                here=e.GetPosition(this);selecting=false;ReleaseMouseCapture();
                var region=Pixels(start,here,RenderSize,screen.Size);
                if(region.Width<64 || region.Height<64){InvalidateVisual();return;}
                Selection=screen.Cropped(region);Close();
            };
            Deactivated+=(s,e)=>{if(IsVisible)Close();};
        }
        void Place()
        {
            var b=screen.Bounds;
            Win.SetWindowPos(new WindowInteropHelper(this).Handle,Win.Topmost,b.X,b.Y,b.Width,b.Height,0x10);
        }
        internal static DRect Pixels(Point a,Point b,Size dip,DSize physical)
        {
            if(dip.Width<=0 || dip.Height<=0) return DRect.Empty;
            Func<double,int> x=v=>Math.Max(0,Math.Min(physical.Width,(int)Math.Round(v*physical.Width/dip.Width)));
            Func<double,int> y=v=>Math.Max(0,Math.Min(physical.Height,(int)Math.Round(v*physical.Height/dip.Height)));
            return DRect.FromLTRB(x(Math.Min(a.X,b.X)),y(Math.Min(a.Y,b.Y)),x(Math.Max(a.X,b.X)),y(Math.Max(a.Y,b.Y)));
        }
        protected override void OnRender(DrawingContext dc)
        {
            var full=new Rect(RenderSize); var area=new Rect(start,here);
            var mask=new GeometryGroup {FillRule=FillRule.EvenOdd};
            mask.Children.Add(new RectangleGeometry(full));
            string tip="拖动框选录制区域    ·    Esc 取消";
            if(selecting) {
                area.Intersect(full);mask.Children.Add(new RectangleGeometry(area));
                dc.DrawRectangle(cut,outline,area);
                var rect=Pixels(start,here,RenderSize,screen.Size);
                tip=rect.Width+" × "+rect.Height+(rect.Width<64 || rect.Height<64?"    至少 64 × 64":"    松开选定");
            }
            dc.DrawGeometry(shade,null,mask);
            var text=new FormattedText(tip,CultureInfo.CurrentCulture,FlowDirection.LeftToRight,typography,13.5,Brushes.White,
                VisualTreeHelper.GetDpi(this).PixelsPerDip);
            double w=text.Width+36,h=40;
            double px=selecting?area.Left:(ActualWidth-w)/2;
            double py=selecting?(area.Top>56?area.Top-50:area.Bottom+10):(ActualHeight-h)/2;
            px=Math.Max(6,Math.Min(ActualWidth-w-6,px));py=Math.Max(6,Math.Min(ActualHeight-h-6,py));
            dc.DrawRoundedRectangle(badge,null,new Rect(px,py,w,h),15,15);
            dc.DrawText(text,new Point(px+18,py+(h-text.Height)/2));
        }
    }
}
