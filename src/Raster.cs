using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Runtime.CompilerServices;

namespace Rossi
{
    // Read-only premultiplied pixels with one texel of clear padding. Texture
    // preparation happens once per used part/scale, never on a steady frame.
    internal sealed class Texture
    {
        internal int Stride,Height;
        internal int[] RGBA;
        internal void Load(Bitmap image)
        {
            Height=image.Height+2;Stride=image.Width+2;
            if(RGBA==null || RGBA.Length<Stride*Height)RGBA=new int[Stride*Height];
            else Array.Clear(RGBA,0,Stride*Height);
            var block=image.LockBits(new Rectangle(0,0,image.Width,image.Height),ImageLockMode.ReadOnly,PixelFormat.Format32bppPArgb);
            try{
                for(int i=0;i<image.Height;i++)
                    Marshal.Copy(IntPtr.Add(block.Scan0,block.Stride*i),RGBA,Stride*(i+1)+1,image.Width);
            }finally{image.UnlockBits(block);}
        }
    }

    // Fixed point inverse sampling of small rigid sprites directly into the
    // window-sized buffer. No native code injection, screen reads or graphics
    // context outside this process. All indexing is bounds-checked by the CLR.
    internal sealed class Raster
    {
        internal float Side=1;
        float scale;
        Pixels target;
        int[] dest;
        int width,height;
        internal void Begin(Pixels pixels,float factor)
        {
            scale=factor;Side=1;target=pixels;
            width=target.Size.Width;height=target.Size.Height;
            if(dest==null || dest.Length<width*height)dest=new int[width*height];
            else Array.Clear(dest,0,width*height);
        }
        internal void Flush()
        {
            if(target==null)return;
            Marshal.Copy(dest,0,target.Data,width*height);
            target=null;
        }
        const uint mask=0x00ff00ff, half=0x00800080;
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal static uint Lerp(uint a,uint b,uint w)
        {
            uint bias=256-w;
            uint lo=((a&mask)*bias+(b&mask)*w+half)>>8;
            uint hi=((a>>8)&mask)*bias+((b>>8)&mask)*w+half;
            return (lo&mask)|(hi&0xff00ff00);
        }
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal static int Over(uint pixel,uint back,uint alpha)
        {
            uint k=256-alpha-(alpha>>7);
            uint lo=((back&mask)*k+half)>>8;
            uint hi=((back>>8)&mask)*k+half;
            return unchecked((int)(pixel+(lo&mask)+(hi&0xff00ff00)));
        }
        internal void Blit(Sprite part,Texture tex,float x,float y,float pivotX,float pivotY,float size,float rotation)
        {
            double r=rotation*(Math.PI/180.0),cos=Math.Cos(r),sin=Math.Sin(r);
            double m=size*scale;
            double originX=(Painter.W*.5+Side*x)*scale,originY=y*scale;
            double ax=(.5*part.Width-pivotX)*m,ay=(.5*part.Height-pivotY)*m;
            double cx=originX+(ax*cos-ay*sin)*Side,cy=originY+ax*sin+ay*cos;
            double dx=.5*m*(Math.Abs(cos)*part.Width+Math.Abs(sin)*part.Height)+2;
            double dy=.5*m*(Math.Abs(sin)*part.Width+Math.Abs(cos)*part.Height)+2;
            int x0=Math.Max(0,(int)Math.Floor(cx-dx)),x1=Math.Min(width,(int)Math.Ceiling(cx+dx));
            int y0=Math.Max(0,(int)Math.Floor(cy-dy)),y1=Math.Min(height,(int)Math.Ceiling(cy+dy));
            if(x0>=x1 || y0>=y1)return;
            int stride=tex.Stride,cols=tex.Stride-1,rows=tex.Height-1;
            double kx=(stride-2)/part.Width,ky=(tex.Height-2)/part.Height;
            double originU=(pivotX+Side*(x0+.5-originX)*cos/m)*kx+.5;
            double originV=(pivotY-Side*(x0+.5-originX)*sin/m)*ky+.5;
            int du=(int)Math.Round(65536*Side*cos*kx/m),dv=(int)Math.Round(-65536*Side*sin*ky/m);
            double rowU=65536*sin*kx/m,rowV=65536*cos*ky/m;
            int[] source=tex.RGBA,output=dest;
            for(int iy=y0;iy<y1;iy++)
            {
                int u=(int)(65536*originU+(iy+.5-originY)*rowU),v=(int)(65536*originV+(iy+.5-originY)*rowV);
                int last=iy*width+x1;
                for(int pos=iy*width+x0;pos<last;pos++,u+=du,v+=dv)
                {
                    int a=u>>16,b=v>>16;
                    if((uint)a>=(uint)cols || (uint)b>=(uint)rows)continue;
                    int idx=b*stride+a;
                    uint c00=(uint)source[idx],c10=(uint)source[idx+1],c01=(uint)source[idx+stride],c11=(uint)source[idx+stride+1];
                    if((c00|c10|c01|c11)==0)continue;
                    uint fx=(uint)(u>>8)&255,fy=(uint)(v>>8)&255;
                    uint fg=Lerp(Lerp(c00,c10,fx),Lerp(c01,c11,fx),fy);
                    uint alpha=fg>>24;
                    if(alpha==0)continue;
                    int bg=output[pos];
                    output[pos]=(alpha==255 || bg==0)?unchecked((int)fg):Over(fg,(uint)bg,alpha);
                }
            }
        }
    }
}
