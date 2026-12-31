using System;
using System.Drawing;
using System.Runtime.InteropServices;

namespace Rossi.Recording
{
    // Read only the chosen rectangle. The staging surface is reused and never
    // depends on a video processor, an NV12 texture, or a hardware MFT.
    internal sealed class SoftwareScaler : IDisposable
    {
        [StructLayout(LayoutKind.Sequential)]
        struct TextureDesc {
            internal int Width,Height,Mips,Array,Format,Count,Quality,Usage,Bind,Cpu,Misc;
        }
        [StructLayout(LayoutKind.Sequential)]
        struct Box { internal int L,T,F,R,B,Back; }
        [StructLayout(LayoutKind.Sequential)]
        struct Mapped { internal IntPtr Pixels; internal int Pitch,Depth; }
        delegate void GetDesc(IntPtr texture,out TextureDesc desc);
        delegate int CreateTexture(IntPtr device,ref TextureDesc desc,IntPtr data,out IntPtr texture);
        delegate void CopyRegion(IntPtr context,IntPtr dest,int dstSub,int x,int y,int z,IntPtr source,int srcSub,ref Box crop);
        delegate int Map(IntPtr context,IntPtr resource,int sub,int mode,int flags,out Mapped mapped);
        delegate void Unmap(IntPtr context,IntPtr resource,int sub);

        readonly Hardware device;
        readonly Size output;
        readonly int[] columns;
        Size source;
        Rectangle fit;
        IntPtr staging;

        internal SoftwareScaler(Hardware hardware,Size size)
        {
            device=hardware;output=size;
            columns=new int[output.Width];
        }
        void Prepare(IntPtr texture,Rectangle crop)
        {
            TextureDesc desc;
            Native.Call<GetDesc>(texture,10)(texture,out desc);
            if(desc.Format!=87 || desc.Count!=1 || crop.X<0 || crop.Y<0 || crop.Width<2 || crop.Height<2 ||
               crop.Width>desc.Width-crop.X || crop.Height>desc.Height-crop.Y)
                throw new InvalidOperationException("录制区域或捕获格式已改变，请重新选择");
            if(source==crop.Size && staging!=IntPtr.Zero) return;
            Native.Release(ref staging);
            var request=new TextureDesc {Width=crop.Width,Height=crop.Height,Mips=1,Array=1,Format=87,Count=1,Usage=3,Cpu=0x20000};
            Native.Check(Native.Call<CreateTexture>(device.Device,5)(device.Device,ref request,IntPtr.Zero,out staging),"创建 CPU 读回缓存");
            source=crop.Size;
            fit=Scaler.Fit(source,output);
            for(int x=0;x<fit.Width;x++) columns[x]=4*((2*x+1)*source.Width/(2*fit.Width));
        }
        internal IntPtr Convert(IntPtr texture,Rectangle crop)
        {
            Prepare(texture,crop);
            var area=new Box { L=crop.Left,T=crop.Top,R=crop.Right,B=crop.Bottom,Back=1 };
            var ctx=device.Context;
            Native.Call<CopyRegion>(ctx,46)(ctx,staging,0,0,0,0,texture,0,ref area);
            int bytes=output.Width*output.Height*3/2;
            var sample=Native.Sample(bytes);
            IntPtr buffer=IntPtr.Zero;
            try {
                buffer=Native.Buffer(sample);
                IntPtr dest;int capacity,used;
                Native.Check(Native.Call<Native.LockBuffer>(buffer,3)(buffer,out dest,out capacity,out used),"打开 CPU 视频缓存");
                try {
                    if(capacity<bytes) throw new InvalidOperationException("CPU 视频缓存过小");
                    Mapped map;
                    Native.Check(Native.Call<Map>(ctx,14)(ctx,staging,0,1,0,out map),"读取捕获画面");
                    try {
                        if(map.Pitch<4*source.Width) throw new InvalidOperationException("捕获画面行宽不足");
                        Write(map,dest);
                    } finally {Native.Call<Unmap>(ctx,15)(ctx,staging,0);}
                } finally {Native.Call<Native.Do>(buffer,4)(buffer);}
                Native.Check(Native.Call<Native.WriteInt>(buffer,6)(buffer,bytes),"写入 CPU 视频缓存");
                return sample;
            } catch {Native.Release(ref sample);throw;}
            finally {Native.Release(ref buffer);}
        }

        // Limited-range Rec.709. Sample at pixel centres, average chroma over
        // each 2x2 output block and keep any letterbox bars neutral black.
        unsafe void Write(Mapped map,IntPtr dest)
        {
            int width=output.Width,pixels=width*output.Height;
            byte* luma=(byte*)dest;
            byte* uv=luma+pixels;
            if(fit.Size!=output) {
                for(int i=0;i<pixels;i++) luma[i]=16;
                for(int i=0;i<pixels/2;i++) uv[i]=128;
            }
            for(int y=0;y<fit.Height;y+=2) {
                byte* a=(byte*)map.Pixels+((2*y+1)*source.Height/(2*fit.Height))*map.Pitch;
                byte* b=(byte*)map.Pixels+((2*y+3)*source.Height/(2*fit.Height))*map.Pitch;
                byte* row=luma+(fit.Top+y)*width+fit.Left;
                byte* color=uv+((fit.Top+y)/2)*width+fit.Left;
                for(int x=0;x<fit.Width;x+=2) {
                    int left=columns[x],right=columns[x+1];
                    byte* p=a+left;byte* q=a+right;byte* r=b+left;byte* s=b+right;
                    row[x]=Y(p);row[x+1]=Y(q);
                    row[x+width]=Y(r);row[x+width+1]=Y(s);
                    int blue=p[0]+q[0]+r[0]+s[0];
                    int green=p[1]+q[1]+r[1]+s[1];
                    int red=p[2]+q[2]+r[2]+s[2];
                    color[x]=(byte)(128+((112*blue-86*green-26*red+512)>>10));
                    color[x+1]=(byte)(128+((112*red-102*green-10*blue+512)>>10));
                }
            }
        }
        static unsafe byte Y(byte* p)
        {
            return (byte)(16+((47*p[2]+157*p[1]+16*p[0]+128)>>8));
        }
        public void Dispose(){Native.Release(ref staging);}
    }
}
