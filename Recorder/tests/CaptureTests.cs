using System;
using System.IO;
using System.Drawing;
using System.Diagnostics;
using System.Windows.Forms;
using System.Runtime.InteropServices;

namespace Rossi.Recording
{
    internal static partial class Tests
    {
        sealed class TestScene : Layer
        {
            int index;
            readonly Point origin;
            Size dimensions;
            internal void Reshape(int w,int h){dimensions=new Size(w,h);}
            internal void PresentArtwork(Action<Graphics> paint)
            {
                paint(Clear(dimensions));Present(origin,255);Application.DoEvents();
            }
            internal TestScene(int w,int h) {
                TopMost=false; Text="Rossi Recorder synthetic test";
                dimensions=new Size(w,h);
                // DWM culls fully off-screen windows. Only one corner pixel
                // intersects a monitor, behind the taskbar, with no focus.
                var s=Screen.PrimaryScreen.Bounds;
                origin=new Point(SystemInformation.VirtualScreen.Right-1,s.Bottom-1);
                Bounds=new Rectangle(origin,dimensions);
                Win.SetWindowPos(Handle,new IntPtr(1),origin.X,origin.Y,w,h,0x10);
            }
            internal void Advance() {
                ++index;
                Graphics g=Clear(dimensions);
                g.Clear(Color.FromArgb(34,35,38));
                g.FillRectangle(Brushes.Coral,0,0,Width,Height/5);
                g.FillRectangle(Brushes.White,0,Height-24,Width,24);
                int x=index*6%Width;
                g.FillRectangle(Brushes.Turquoise,x,0,22,Height);
                g.DrawString("洛茜  •  "+index+"    |   0123456789",SystemFonts.CaptionFont,Brushes.White,36,Height/2);
                Present(origin,255);
                Application.DoEvents();
            }
        }
        static partial void RunCapture(string which,ref bool ran)
        {
            bool warp=which=="warpwindow";
            if(which!="window" && !warp) return;
            ran=true;
            var screens=Target.Displays();
            Check(screens.Count>0 && screens[0].Size.Width>200,"display selection");
            using(var scene=new TestScene(960,540))
            using(var hardware=new Hardware(warp:warp))
            using(var timer=new FrameTimer()) {
                scene.Advance();
                var target=Target.ForWindow(scene.Handle);
                Check(!target.Display && target.Size.Width>=940,"window target");
                using(var source=new CaptureSource(hardware,target,false,60)) {
                    Console.WriteLine("Window {0} x {1}",source.Size.Width,source.Size.Height);
                    long start=FrameTimer.Now;
                    int arrived=0,encoded=0,coral=0;
                    using(var file=File.Create(Path.Combine(Output,"window.h264")))
                    using(var video=new VideoEncoder(hardware,new Config().Plan(source.Size),(bytes,len,frame)=>{file.Write(bytes,0,len);++encoded;})){
                        if(warp) Check(video.Name.Contains("CPU 兼容"),"WARP capture selects software encoding");
                        for(int i=0;i<130;i++) {
                            scene.Advance();
                            timer.Wait(166667);
                            if(source.Poll()) ++arrived;
                            if(source.Texture!=IntPtr.Zero && i%30==15) {
                                var color=Pattern.ReadPixel(hardware,source.Texture,600,25);
                                Console.WriteLine("colour 0x{0:X6} corner 0x{1:X6}",color,Pattern.ReadPixel(hardware,source.Texture,0,0));
                                if(color==0xff7f50) ++coral;
                            }
                            if(source.Texture!=IntPtr.Zero) video.Submit(source.Texture,source.Crop,i);
                        }
                        video.Finish();
                        Console.WriteLine("{0} new frames, {1} encoded, {2} ms",arrived,encoded,(FrameTimer.Now-start)/10000);
                        Check(arrived>=60 && encoded>=100,"WGC returned active synthetic window");
                        Check(coral>=3 && file.Length>12000,"the window contains coral and animated content");
                        scene.Close(); Application.DoEvents();
                        for(int i=0;i<50 && !source.Closed;i++) { Application.DoEvents(); timer.Wait(100000); }
                        Check(source.Closed,"capture target closed");
                    }
                }
            }
        }
    }
}
