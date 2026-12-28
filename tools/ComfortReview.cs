using Windows.Graphics.Capture;
using Windows.Graphics.DirectX;
using Windows.Graphics.DirectX.Direct3D11;
using Windows.Graphics.Imaging;
using System.Runtime.InteropServices.WindowsRuntime;
using System;
using System.Diagnostics;
using System.Text;
using System.IO;
using System.Runtime.InteropServices;
using System.Drawing;
using System.Windows.Forms;
using System.Threading;

namespace Rossi
{
    static class ComfortReview
    {
        [ComImport, Guid("3628E81B-3CAC-4C60-B7F4-23CE0E0C3356"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IItemFactory
        {
           [PreserveSig] int CreateForWindow(IntPtr hwnd,ref Guid iid,out IntPtr item);
        }
        [DllImport("d3d11.dll")]static extern int D3D11CreateDevice(IntPtr adapter, int type, IntPtr soft, uint flags,IntPtr wish,uint count, uint version, out IntPtr dev, out uint level, out IntPtr ctx);
        [DllImport("d3d11.dll")]static extern int CreateDirect3D11DeviceFromDXGIDevice(IntPtr dev,out IntPtr inspectable);
        [ComImport,Guid("905A0FEF-BC53-11DF-8C49-001E4FC686DA"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IBytes{[PreserveSig]int Buffer(out IntPtr data);}
        static IDirect3DDevice Device(){
            IntPtr dev,ctx,dxgi=IntPtr.Zero,handle=IntPtr.Zero;
            uint level;
            Marshal.ThrowExceptionForHR(D3D11CreateDevice(IntPtr.Zero,1,IntPtr.Zero,32,IntPtr.Zero,0,7,out dev,out level,out ctx));
            try{
                Guid id=new Guid("54ec77fa-1377-44e6-8c32-88fd5f44c84c");
                Marshal.ThrowExceptionForHR(Marshal.QueryInterface(dev,ref id,out dxgi));
                Marshal.ThrowExceptionForHR(CreateDirect3D11DeviceFromDXGIDevice(dxgi,out handle));
                return (IDirect3DDevice)Marshal.GetObjectForIUnknown(handle);
            }finally{
                if(handle!=IntPtr.Zero)Marshal.Release(handle);
                if(dxgi!=IntPtr.Zero)Marshal.Release(dxgi);
                Marshal.Release(dev);Marshal.Release(ctx);
            }
        }
        static bool Capture(IntPtr h,Rectangle expected){
            var factory=(IItemFactory)WindowsRuntimeMarshal.GetActivationFactory(typeof(GraphicsCaptureItem));
            var iid=new Guid("79c3f95b-31f7-4ec2-a464-632ef5d30760");IntPtr native;
            Marshal.ThrowExceptionForHR(factory.CreateForWindow(h,ref iid,out native));
            GraphicsCaptureItem item;
            try{item=(GraphicsCaptureItem)Marshal.GetObjectForIUnknown(native);}finally{Marshal.Release(native);}
            var dims=item.Size;
            if(dims.Width!=expected.Width || dims.Height!=expected.Height)return false;
            int w=dims.Width,yh=dims.Height;
            using(var dev=Device())
            using(var pool=Direct3D11CaptureFramePool.CreateFreeThreaded(dev,DirectXPixelFormat.B8G8R8A8UIntNormalized,2,dims))
            using(var session=pool.CreateCaptureSession(item)){
                session.IsCursorCaptureEnabled=false;
                session.StartCapture();
                int index=0;
                if(w!=777||yh!=906)return false;
                Directory.CreateDirectory(folder);
                var timer=Stopwatch.StartNew();long next=0;
                while(timer.ElapsedMilliseconds<8250){
                    using(var frame=pool.TryGetNextFrame()){
                        if(frame==null){Thread.Sleep(7);continue;}
                        if(timer.ElapsedMilliseconds<next)continue;
                        long tick=timer.ElapsedMilliseconds;
                        if(frame.ContentSize.Width!=w||frame.ContentSize.Height!=yh)return false;
                        var op=SoftwareBitmap.CreateCopyFromSurfaceAsync(frame.Surface,BitmapAlphaMode.Premultiplied);
                        while(op.Status==Windows.Foundation.AsyncStatus.Started){if(timer.ElapsedMilliseconds>8600)return false;Thread.Sleep(1);}
                        using(var sb=op.GetResults()){
                            var buf=new Windows.Storage.Streams.Buffer((uint)(4*w*yh));
                            sb.CopyToBuffer(buf);
                            IntPtr ptr;
                            Marshal.ThrowExceptionForHR(((IBytes)(object)buf).Buffer(out ptr));
                            if(buf.Length!=4*w*yh)return false;
                            byte[] bytes=new byte[buf.Length];
                            Marshal.Copy(ptr,bytes,0,bytes.Length);GC.KeepAlive(buf);
                            int empty=0,painted=0;
                            for(int j=3;j<bytes.Length;j+=4){
                                if(bytes[j]==0)empty++;
                                if(bytes[j]>175)painted++;
                            }
                            Console.WriteLine("{0} {1} {2} {3}",index,tick,empty,painted);
                            if(empty<w*yh*.15 || painted<w*yh*.08)return false;
                            if(index%7==0)using(var f=new Bitmap(w,yh,System.Drawing.Imaging.PixelFormat.Format32bppPArgb)){
                                var data=f.LockBits(new Rectangle(0,0,w,yh),System.Drawing.Imaging.ImageLockMode.WriteOnly,f.PixelFormat);
                                try{Marshal.Copy(bytes,0,data.Scan0,bytes.Length);}finally{f.UnlockBits(data);}
                                f.Save(folder+"/body-"+index+".png",System.Drawing.Imaging.ImageFormat.Png);

                            }
                            index++;next=tick+20;
                        }
                    }
                }
                return index>=95;
            }
        }

        static string folder;static volatile bool end,ok;
        [STAThread]
        static int Main(string[] args){
            Win.Init();
            if(args.Length!=1){Console.Error.WriteLine("Supply a single companion action.");return 2;}
            Pose pose=(Pose)Enum.Parse(typeof(Pose),args[0],true);
            if(!Enum.IsDefined(typeof(Pose),pose))return 2;
            folder="QA/Capture/"+pose.ToString();
            using(var pet=new Layer())
            using(var p=new Painter()){
                // Only our own transparent, click-through form is captured.
                // No desktop surface, Codex window, microphone or pointer.
                pet.TopMost=false;pet.Text="Rossi / pose preview";
                var area=SystemInformation.VirtualScreen;
                int edge=area.Right;
                var at=new Point(edge+20,area.Top+60);
                var size=new Size(777,906);
                float zoom=760f/188;
                Action<double> draw=(t)=>{
                    double local=t;
                    if(pose==Pose.Snack)local%=2.2;
                    if(pose==Pose.Wave)local%=1.65;
                    var s=new Scene{Pose=pose,Time=local,Now=t};
                    if(pose==Pose.Work){
                        s.Left=t>=3.7;
                        s.Continuous=true;
                        s.EyeX=s.GazeX=s.Left?-.48f:.48f;
                        s.EyeY=s.GazeY=.86f;
                    }
                    if(pose==Pose.Rest)s.Continuous=true;
                    if(pose==Pose.Wait && t>5.6){
                        double a=(t-5.6)*Math.PI/1.2;
                        s.Continuous=true;s.Attending=true;
                        s.EyeX=s.GazeX=.82f*(float)Math.Sin(a);
                        s.EyeY=s.GazeY=-.65f*(float)Math.Sin(a*1.7);
                    }
                    pet.Clear(size);p.Render(pet.Surface,s,zoom);pet.Present(at,255);
                    if(pet.Errors!=0)throw new Exception("UpdateLayeredWindow error.");
                };
                pet.Passthrough(true);draw(0);
                var self=pet.Handle;
                Console.WriteLine("Isolated companion. Own preview window only. {0}x{1}",pet.ActualBounds.Width,pet.ActualBounds.Height);
                Thread take=new Thread(()=>{
                    try{ok=Capture(self,new Rectangle(at,size));}catch(Exception ex){Console.Error.WriteLine(ex);}
                    finally{end=true;}
                });
                take.IsBackground=true;take.SetApartmentState(ApartmentState.MTA);take.Start();
                var timer=Stopwatch.StartNew();double next=0;
                while(!end && timer.Elapsed.TotalSeconds<12){
                    Application.DoEvents();double t=timer.Elapsed.TotalSeconds;
                    if(next<=t){draw(t);next+=1.0/30;if(next<t)next=t+1.0/30;}
                    Thread.Sleep(1);
                }
                pet.Hide();
                return ok?0:1;
            }
        }
    }
}