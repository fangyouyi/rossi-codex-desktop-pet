using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;

namespace Rossi.Recording
{
    internal static partial class Tests
    {
        static partial void RunMedia(string which, ref bool ran)
        {
            if(which=="cpu") {ran=true;SoftwareVideo();return;}
            if(which!="gpu" && which!="hevcgpu") return;
            ran=true;
            var c = new Config { SystemAudio=false,Hevc=which=="hevcgpu" };
            c.Height=720;
            var size=new Size(1920,1080);
            var plan=c.Plan(size);
            int received=0;
            var sw=Stopwatch.StartNew();
            using(var file=File.Create(Path.Combine(Output,c.Hevc?"pattern.h265":"pattern.h264")))
            using(var video=new Hardware())
            using(var sample=new Pattern(video,size))
            using(var writer=new VideoEncoder(video,plan,(bytes,len,frame)=>{
                Check(len>0 && len<=bytes.Length, "valid packet");
                Check(frame==received,"low-delay display order");
                if(received==0) Console.WriteLine("First packet {0} bytes: {1}",len,BitConverter.ToString(bytes,0,Math.Min(40,len)));
                file.Write(bytes,0,len); ++received;
            })) {
                Check(!writer.Name.Contains("CPU 兼容"),"hardware test needs a compatible driver");
                Console.WriteLine("Hardware: {0}, {1}, {2} fps",writer.Name,plan.Resolution,plan.Fps);
                long ready=sw.ElapsedMilliseconds;
                var rect=new Rectangle(Point.Empty,size);
                for(int i=0;i<181;i++) {
                    sample.Animate(i);
                    writer.Submit(sample.Texture,rect,i);
                }
                writer.Finish();
                Check(received==181 && file.Length>1000,"hardware stream flush");
                Console.WriteLine("PASS GPU. Startup {0} ms. 181 frames in {1} ms.",ready,sw.ElapsedMilliseconds-ready);
                Check(sw.ElapsedMilliseconds-ready<3000,"60 fps throughput on 720p fixture");
            }
        }

        static void SoftwareVideo()
        {
            var size=new Size(1920,1080);
            var cfg=new Config {SystemAudio=false,Fps=30,Height=720};
            using(var device=new Hardware(warp:true))
            using(var source=new Pattern(device,size)) {
                Check(device.Manager==IntPtr.Zero && !cfg.Software,"no DXGI video manager, automatic H.264");
                var plan=cfg.Plan(size);
                string path=Path.Combine(Output,"software.mp4");
                using(var stream=new FileStream(path,FileMode.CreateNew,FileAccess.ReadWrite,FileShare.Read)) {
                    var movie=new Movie(stream,plan);
                    using(var video=new VideoEncoder(device,plan,movie.Video)) {
                        Check(video.Name.Contains("CPU 兼容"),"automatic fallback without video hardware");
                        for(int n=0;n<100;n++) {
                            source.Animate(n);
                            if(n==41) continue;
                            var crop=n<40?new Rectangle(Point.Empty,size):new Rectangle(489,15,1283,791);
                            video.Submit(source.Texture,crop,n);
                        }
                        video.Finish();movie.Finish(100);
                        Check(movie.Frames==99 && movie.Parts>=2,"CPU stream flushed with timestamp gap and periodic keyframes");
                    }
                }
                PlayTest(path,false);
                ReadFrames(path,99,(frame,pixels)=>{
                    int first=Marshal.ReadByte(pixels,1280*60+12);
                    if(frame<40) {
                        int red=Marshal.ReadByte(pixels,1280*60+880);
                        int chroma=1280*720+1280*30+880;
                        Check(first>225 && Math.Abs(red-63)<8,"downscaled white and red luma");
                        Check(Math.Abs(Marshal.ReadByte(pixels,chroma)-102)<8 && Marshal.ReadByte(pixels,chroma+1)>225,
                            "red NV12 chroma");
                    } else {
                        int cyan=Marshal.ReadByte(pixels,1280*60+100);
                        Check(first<25 && Math.Abs(cyan-188)<8,"letterbox and cropped cyan luma");
                    }
                },false,1280*720*3/2);
                cfg.Hevc=true;
                bool warned=false;
                try {using(var encoder=new VideoEncoder(device,cfg.Plan(size),(bytes,length,n)=>{})){}}
                catch(InvalidOperationException e) {warned=e.Message.Contains("H.264");}
                Check(warned,"HEVC on unsupported devices offers H.264 before recording");
                Console.WriteLine("PASS WARP, auto CPU fallback, crop/resize, software H.264, missing HEVC");
            }
        }

        // Real BGRA texture with colour bars, thin lines and a translating patch.
        sealed class Pattern : IDisposable
        {
            readonly Hardware device;
            internal IntPtr Texture;
            readonly Size size;
            readonly int[] patch = new int[64*64];
            [StructLayout(LayoutKind.Sequential)]
            struct TextureDesc {
                internal int Width,Height,Mips,Array,Format,Count,Quality,Usage,Bind,Cpu,Misc;
            }
            [StructLayout(LayoutKind.Sequential)]
            struct Box { internal int L,T,F,R,B,Back; }
            delegate int CreateTexture(IntPtr dev,ref TextureDesc desc,IntPtr data,out IntPtr texture);
            delegate void GetDesc(IntPtr texture,out TextureDesc desc);
            delegate void Copy(IntPtr context,IntPtr to,IntPtr from);
            [StructLayout(LayoutKind.Sequential)]
            struct Mapped {internal IntPtr Pixels;internal int Pitch,Depth;}
            delegate int Map(IntPtr ctx,IntPtr resource,int sub,int mode,int flags,out Mapped mapped);
            delegate void Unmap(IntPtr ctx,IntPtr resource,int sub);
            internal static int ReadPixel(Hardware dev, IntPtr texture,int x,int y)
            {
                TextureDesc desc;
                Native.Call<GetDesc>(texture,10)(texture,out desc);
                if(x>=desc.Width || y>=desc.Height) throw new IndexOutOfRangeException();
                desc.Usage=3;desc.Bind=0;desc.Misc=0;desc.Cpu=0x20000;
                IntPtr staging;
                Native.Check(Native.Call<CreateTexture>(dev.Device,5)(dev.Device,ref desc,IntPtr.Zero,out staging),"sample readback");
                try {
                    Native.Call<Copy>(dev.Context,47)(dev.Context,staging,texture);
                    Mapped map;
                    Native.Check(Native.Call<Map>(dev.Context,14)(dev.Context,staging,0,1,0,out map),"read pixels");
                    try { return Marshal.ReadInt32(map.Pixels,y*map.Pitch+4*x)&0xffffff; }
                    finally { Native.Call<Unmap>(dev.Context,15)(dev.Context,staging,0); }
                } finally { Native.Release(ref staging); }
            }
            delegate void Update(IntPtr ctx,IntPtr texture,int sub,ref Box box,IntPtr data,int pitch,int depth);
            internal Pattern(Hardware dev,Size sz)
            {
                device=dev; size=sz;
                var desc=new TextureDesc { Width=sz.Width,Height=sz.Height,Mips=1,Array=1,Format=87,Count=1,Bind=0x28 };
                Native.Check(Native.Call<CreateTexture>(dev.Device,5)(dev.Device,ref desc,IntPtr.Zero,out Texture),"test texture");
                var pixels=new int[sz.Width*sz.Height];
                int[] bars={0xffffff,0xffff00,0x00ffff,0x00ff00,0xff00ff,0xff0000,0x0000ff,0};
                for(int y=0;y<sz.Height;y++) for(int x=0;x<sz.Width;x++)
                    pixels[y*sz.Width+x]=unchecked((int)0xff000000) | (y<sz.Height*3/4?bars[x*8/sz.Width] : x%12<3?0xcccccc:0x222222);
                Paint(pixels,0,0,sz.Width,sz.Height);
            }
            unsafe void Paint(int[] pixels,int x,int y,int w,int h)
            {
                var area=new Box { L=x,T=y,R=x+w,B=y+h,Back=1 };
                fixed(int* data=pixels)
                    Native.Call<Update>(device.Context,48)(device.Context,Texture,0,ref area,(IntPtr)data,4*w,0);
            }
            internal unsafe void Pan(int[] panorama,int column)
            {
                Check(column>=0 && column<=size.Width && panorama.Length==size.Width*size.Height*2,"test panorama bounds");
                var box=new Box{R=size.Width,B=size.Height,Back=1};
                fixed(int* p=panorama)
                    Native.Call<Update>(device.Context,48)(device.Context,Texture,0,ref box,(IntPtr)(p+column),size.Width*8,0);
            }
            internal void Animate(int i)
            {
                for(int j=0;j<patch.Length;j++) patch[j]=unchecked((int)0xff000000)| ((i*275711 + j*101) & 0xffffff);
                Paint(patch,(i*13)%(size.Width-64),size.Height/2,64,64);
            }
            public void Dispose(){ Native.Release(ref Texture); }
        }
    }
}
