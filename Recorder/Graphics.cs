using System;
using System.Drawing;
using System.Runtime.InteropServices;

namespace Rossi.Recording
{
    internal sealed class Hardware : IDisposable
    {
        [DllImport("mfplat.dll")] static extern int MFStartup(int version,int flags);
        [DllImport("mfplat.dll")] static extern int MFShutdown();
        [DllImport("mfplat.dll")] static extern int MFCreateDXGIDeviceManager(out int token,out IntPtr manager);
        [DllImport("d3d11.dll")] static extern int D3D11CreateDevice(IntPtr adapter,int driverType,IntPtr software,int flags,
            IntPtr levels,int count,int sdk,out IntPtr device,out int level,out IntPtr context);
        delegate int ResetDevice(IntPtr self,IntPtr device,int token);
        internal static readonly Guid TextureId=new Guid("6f15aaf2-d208-4e89-9ab4-489535d34f9c");
        internal IntPtr Device,Context,Manager,VideoDevice,VideoContext;
        bool started;

        internal Hardware(bool software=false,bool warp=false)
        {
            try {
                Native.Check(MFStartup(0x20070,0),"启动系统媒体服务");
                started=true;
                int level;
                // Windows Graphics Capture only needs a BGRA surface. Keep the
                // video processor and DXGI device manager optional for CPU encoding.
                bool video=!warp && !software && D3D11CreateDevice(IntPtr.Zero,1,IntPtr.Zero,0x820,IntPtr.Zero,0,7,out Device,out level,out Context)>=0;
                if(!video && (warp || D3D11CreateDevice(IntPtr.Zero,1,IntPtr.Zero,0x20,IntPtr.Zero,0,7,out Device,out level,out Context)<0))
                    Native.Check(D3D11CreateDevice(IntPtr.Zero,5,IntPtr.Zero,0x20,IntPtr.Zero,0,7,out Device,out level,out Context),"无法创建 D3D11 捕获设备");
                var threads=Native.Query(Context,new Guid("9b7e4e00-342c-4106-a19f-4f2704f689f0"));
                try { Native.Call<Native.WriteInt>(threads,5)(threads,1); }
                finally {Native.Release(ref threads);}
                if(video) TryVideo();
            } catch { Dispose(); throw; }
        }
        void TryVideo()
        {
            int token;
            try {
                VideoDevice=Native.Query(Device,new Guid("10ec4d5b-975a-4689-b9e4-d0aac30fe333"));
                VideoContext=Native.Query(Context,new Guid("61f21c45-3c0e-4a74-9cea-67100d9ad5e4"));
                Native.Check(MFCreateDXGIDeviceManager(out token,out Manager),"创建显卡管理器");
                Native.Check(Native.Call<ResetDevice>(Manager,7)(Manager,Device,token),"连接视频设备");
            } catch(COMException) {ReleaseVideo();}
        }
        void ReleaseVideo()
        {
            Native.Release(ref Manager);
            Native.Release(ref VideoContext);
            Native.Release(ref VideoDevice);
        }
        public void Dispose()
        {
            ReleaseVideo();
            Native.Release(ref Context);
            Native.Release(ref Device);
            if(started){ MFShutdown(); started=false; }
        }
    }

    // D3D11 video processor: crop, resize and convert sRGB to limited-range
    // Rec.709 NV12 in one pass. The only readbacks are compressed packets.
    internal sealed class Scaler : IDisposable
    {
        [StructLayout(LayoutKind.Sequential)]
        struct Content {
            internal int Format,InRate,InDen,InWidth,InHeight,OutRate,OutDen,OutWidth,OutHeight,Usage;
        }
        [StructLayout(LayoutKind.Sequential)]
        struct Rect {
            internal int L,T,R,B;
            internal Rect(Rectangle r){L=r.Left;T=r.Top;R=r.Right;B=r.Bottom;}
        }
        [StructLayout(LayoutKind.Sequential)]
        struct View { internal int A,B,C,D; }
        [StructLayout(LayoutKind.Sequential)]
        struct Stream {
            internal int Enable,OutputIndex,InputFrame,Past,Future;
            internal IntPtr Before,Input,After,RightBefore,RightInput,RightAfter;
        }
        delegate int Enumerator(IntPtr self,ref Content desc,out IntPtr result);
        delegate int Processor(IntPtr self,IntPtr caps,int index,out IntPtr result);
        delegate int NewView(IntPtr self,IntPtr texture,IntPtr caps,ref View view,out IntPtr result);
        delegate void OutputSpace(IntPtr self,IntPtr proc,ref int color);
        delegate void InputSpace(IntPtr self,IntPtr proc,int index,ref int color);
        delegate void Property(IntPtr self,IntPtr proc,int index,int flag);
        delegate void Area(IntPtr self,IntPtr proc,int index,int enable,ref Rect rect);
        delegate int Blit(IntPtr self,IntPtr proc,IntPtr output,int frame,int count,ref Stream input);
        delegate int InitPool(IntPtr self,int min,int max,IntPtr attributes,IntPtr type);
        [DllImport("mfplat.dll")] static extern int MFCreateVideoSampleAllocatorEx(ref Guid id,out IntPtr allocator);

        readonly Hardware gpu;
        readonly VideoPlan plan;
        IntPtr pool,caps,processor;
        Rectangle previous;
        static readonly Guid BufferId=new Guid("e7174cfa-1c9e-48b1-8866-626226bfc258");

        internal Scaler(Hardware device,VideoPlan settings,IntPtr type)
        {
            gpu=device; plan=settings;
            IntPtr attrs=IntPtr.Zero;
            try {
                var id=new Guid("545b3a48-3283-4f62-866f-a62d8f598f9f");
                Native.Check(MFCreateVideoSampleAllocatorEx(ref id,out pool),"创建显存池");
                Native.Check(Native.Call<Native.WritePointer>(pool,3)(pool,gpu.Manager),"连接显存池");
                Native.Check(Native.MFCreateAttributes(out attrs,1),"设置显存池");
                Native.Attribute(attrs,"eacf97ad-065c-4408-bee3-fdcbfd128be2",0x20); // render target
                Native.Check(Native.Call<InitPool>(pool,7)(pool,3,10,attrs,type),"分配 NV12 显存");
            } catch {Dispose();throw;}
            finally {Native.Release(ref attrs);}
        }
        internal static Rectangle Fit(Size source,Size target)
        {
            double scale=Math.Min(target.Width/(double)source.Width,target.Height/(double)source.Height);
            if(source.Width<160 || source.Height<64) scale=Math.Min(1,scale);
            int w=Math.Max(2,(int)Math.Round(scale*source.Width/2)*2);
            int h=Math.Max(2,(int)Math.Round(scale*source.Height/2)*2);
            return new Rectangle(((target.Width-w)/2)&~1,((target.Height-h)/2)&~1,w,h);
        }
        void Configure(Rectangle rect)
        {
            if(rect==previous && processor!=IntPtr.Zero) return;
            Native.Release(ref processor); Native.Release(ref caps);
            var desc=new Content { InWidth=rect.Width,InHeight=rect.Height, InRate=plan.Fps,InDen=1,
                OutRate=plan.Fps,OutDen=1,OutWidth=plan.Size.Width,OutHeight=plan.Size.Height, Usage=plan.Game?1:0 };
            var dev=gpu.VideoDevice; var ctx=gpu.VideoContext;
            Native.Check(Native.Call<Enumerator>(dev,10)(dev,ref desc,out caps),"查询硬件缩放");
            Native.Check(Native.Call<Processor>(dev,4)(dev,caps,0,out processor),"启动硬件缩放");
            int rgb=0x24, yuv=0x14;
            Native.Call<OutputSpace>(ctx,15)(ctx,processor,ref yuv);
            Native.Call<InputSpace>(ctx,28)(ctx,processor,0,ref rgb);
            Native.Call<Property>(ctx,27)(ctx,processor,0,0); // progressive
            Native.Call<Property>(ctx,37)(ctx,processor,0,0); // disable automatic filtering
            var source=new Rect(rect);
            var target=new Rect(Fit(rect.Size,plan.Size));
            Native.Call<Area>(ctx,30)(ctx,processor,0,1,ref source);
            Native.Call<Area>(ctx,31)(ctx,processor,0,1,ref target);
            previous=rect;
        }
        internal IntPtr Convert(IntPtr input,Rectangle rect)
        {
            Configure(rect);
            IntPtr sample=IntPtr.Zero,buffer=IntPtr.Zero,surface=IntPtr.Zero,texture=IntPtr.Zero;
            IntPtr inputView=IntPtr.Zero,outputView=IntPtr.Zero;
            try {
                Native.Check(Native.Call<Native.ReadPointer>(pool,6)(pool,out sample),"显存缓存池已满，请调低帧率");
                buffer=Native.Buffer(sample);
                surface=Native.Query(buffer,BufferId);
                var iid=Hardware.TextureId;
                Native.Check(Native.Call<Native.Interface>(surface,3)(surface,ref iid,out texture),"读取显存纹理");
                var src=new View { B=1 }; var dst=new View { A=1 };
                var dev=gpu.VideoDevice; var ctx=gpu.VideoContext;
                Native.Check(Native.Call<NewView>(dev,8)(dev,input,caps,ref src,out inputView),"创建画面输入");
                Native.Check(Native.Call<NewView>(dev,9)(dev,texture,caps,ref dst,out outputView),"创建 NV12 输出");
                var stream=new Stream { Enable=1,Input=inputView };
                Native.Check(Native.Call<Blit>(ctx,53)(ctx,processor,outputView,0,1,ref stream),"显卡画面转换");
                return sample;
            } catch { Native.Release(ref sample); throw; }
            finally {
                Native.Release(ref outputView); Native.Release(ref inputView);
                Native.Release(ref texture); Native.Release(ref surface); Native.Release(ref buffer);
            }
        }
        public void Dispose()
        {
            Native.Release(ref processor); Native.Release(ref caps);
            if(pool!=IntPtr.Zero) Native.Call<Native.Do>(pool,4)(pool);
            Native.Release(ref pool);
        }
    }
}
