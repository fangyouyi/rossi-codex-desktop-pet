using System;
using System.IO;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Runtime.InteropServices;

namespace Rossi.Recording
{
    internal static partial class Tests
    {
        const int Width=1920,Height=1080,Total=121;
        static int[] MovingDetail()
        {
            var data=new int[Width*Height*2];
            var rand=new Random(282);
            using(var image=new Bitmap(Width,Height,PixelFormat.Format32bppArgb))
            using(var g=Graphics.FromImage(image))
            using(var sky=new LinearGradientBrush(new Rectangle(0,0,Width,Height),Color.FromArgb(32,76,107),Color.FromArgb(253,173,120),90f))
            using(var face=new Font("Microsoft YaHei UI",18,FontStyle.Bold,GraphicsUnit.Pixel))
            using(var small=new Font("Segoe UI",13,FontStyle.Regular,GraphicsUnit.Pixel)) {
                g.FillRectangle(sky,0,0,Width,Height);
                g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
                g.SmoothingMode=SmoothingMode.AntiAlias;
                for(int i=0;i<1200;i++) g.FillEllipse(Brushes.White,rand.Next(Width),rand.Next(400),i%3+1,i%3+1);
                g.FillEllipse(Brushes.LemonChiffon,1380,95,131,131);
                for(int row=0;row<4;row++) {
                    for(int x=-20;x<Width;) {
                        int w=rand.Next(44,180),y=rand.Next(240,560)+row*122;
                        using(var b=new SolidBrush(Color.FromArgb(rand.Next(20,62),rand.Next(32,84),rand.Next(64,135))))
                            g.FillRectangle(b,x,y,w,Height-y);
                        g.DrawLine(Pens.LightSlateGray,x,y,x+w,y);
                        for(int i=x+6;i<x+w-6;i+=10)
                            for(int j=y+12;j<Height;j+=14)
                                if(rand.Next(5)>1) g.FillRectangle(rand.Next(3)==0?Brushes.Bisque:Brushes.SlateGray,i,j,5,8);
                        if(w>115) {
                            g.FillRectangle(Brushes.DarkSlateGray,x+4,y+5,w-8,56);
                            g.DrawString("洛茜 · "+(x+21),face,Brushes.White,x+8,y+11);
                            g.DrawString("R O S S I   |   60",small,Brushes.PaleTurquoise,x+10,y+38);
                        }
                        x+=w+1;
                    }
                }
                for(int i=0;i<180;i++) g.DrawLine(i%2==0?Pens.Gold:Pens.White,i*11,920,i*11+130,1080);
                for(int x=0;x<Width;x+=220) {
                    g.FillRectangle(Brushes.DarkSlateGray,x,28,208,54);
                    g.DrawString("高速移动画面   "+x,face,Brushes.AntiqueWhite,x+8,36);
                    g.DrawString("1920 x 1080    01:23:45   6789",small,Brushes.White,x+8,59);
                }
                var bitmap=image.LockBits(new Rectangle(0,0,Width,Height),ImageLockMode.ReadOnly,PixelFormat.Format32bppArgb);
                try {
                    for(int y=0;y<Height;y++) {
                        Marshal.Copy(IntPtr.Add(bitmap.Scan0,y*bitmap.Stride),data,y*Width*2,Width);
                        Array.Copy(data,2*y*Width,data,2*y*Width+Width,Width);
                    }
                } finally {image.UnlockBits(bitmap);}
            }
            return data;
        }
        static unsafe double QualityScore(string file,int[] field)
        {
            var luma=new byte[field.Length];
            for(int i=0;i<field.Length;i++) {
                int b=field[i]&255,g=(field[i]>>8)&255,r=(field[i]>>16)&255;
                luma[i]=(byte)Math.Round(16+(r*.2126+g*.7152+b*.0722)*219/255);
            }
            double squared=0;long count=0;
            ReadFrames(file,Total,(frame,ptr)=>{
                byte* p=(byte*)ptr;
                for(int y=1;y<Height;y+=4) {
                    int start=y*Width*2+frame*16;
                    for(int x=1;x<Width;x+=4) {
                        int delta=luma[start+x]-p[y*Width+x];
                        squared+=delta*delta;++count;
                    }
                }
            });
            return 10*Math.Log10(219d*219*count/squared);
        }
        static void ReadFrames(string file,int total,Action<int,IntPtr> inspect,bool fixedRate=true,int minBytes=Width*Height)
        {
            IntPtr reader=IntPtr.Zero,type=IntPtr.Zero;
            try {
                Native.Check(MFCreateSourceReaderFromURL(file,IntPtr.Zero,out reader),"read test pattern");
                type=Native.MediaType("73646976-0000-0010-8000-00aa00389b71","3231564e-0000-0010-8000-00aa00389b71");
                Native.Check(Native.Call<ConfigureOutput>(reader,7)(reader,-4,IntPtr.Zero,type),"decode test pattern");
                int frame=0;
                long last=-1;
                for(int i=0;i<total+8;i++) {
                    int stream,flags;long stamp;
                    IntPtr sample;
                    Native.Check(Native.Call<NextSample>(reader,9)(reader,-4,0,out stream,out flags,out stamp,out sample),"read test sample");
                    if(sample==IntPtr.Zero) {if((flags&2)!=0) break;continue;}
                    IntPtr buffer=IntPtr.Zero;
                    try {
                        Check(fixedRate?Math.Abs(stamp-frame*VideoPlan.Second/60)<=2:stamp>last,"correct cadence");
                        last=stamp;
                        buffer=Native.Buffer(sample);
                        IntPtr ptr;int capacity,len;
                        Native.Check(Native.Call<Native.LockBuffer>(buffer,3)(buffer,out ptr,out capacity,out len),"decoded luma");
                        try {
                            Check(len>=minBytes,"decoded NV12 data is complete");
                            Check(frame<total,"unexpected extra frames");
                            inspect(frame,ptr);
                        } finally { Native.Call<Native.Do>(buffer,4)(buffer); }
                        ++frame;
                    } finally { Native.Release(ref buffer);Native.Release(ref sample); }
                }
                Check(frame==total,"all fast-motion samples decoded");
            } finally { Native.Release(ref type);Native.Release(ref reader); }
        }
        static void QualityTests(string which,ref bool ran)
        {
            if(which!="quality") return;
            ran=true;
            var field=MovingDetail();
            var scores=new double[4];
            using(var gpu=new Hardware())
            using(var image=new Pattern(gpu,new Size(Width,Height))) {
                for(int k=0;k<4;k++) {
                    var c=new Config {SystemAudio=false,Quality=k==3?1:k,Hevc=k==3};
                    var plan=c.Plan(new Size(Width,Height));
                    var name=Path.Combine(Output,"motion-"+k+".mp4");
                    using(var stream=new FileStream(name,FileMode.CreateNew,FileAccess.ReadWrite,FileShare.Read)) {
                        var movie=new Movie(stream,plan);
                        using(var encoder=new VideoEncoder(gpu,plan,movie.Video)) {
                            for(int n=0;n<Total;n++) {
                                image.Pan(field,n*16);
                                encoder.Submit(image.Texture,new Rectangle(Point.Empty,plan.Size),n);
                            }
                            encoder.Finish();movie.Finish(Total);
                        }
                    }
                    scores[k]=QualityScore(name,field);
                    Console.WriteLine("{0} fast motion target {1} Mbps, actual {2:f2} Mbps, sampled Y-PSNR {3:f2} dB",plan.Codec,
                        plan.Bitrate/1000000,new FileInfo(name).Length*8d*60/Total/1000000,scores[k]);
                }
            }
            Check(scores[2]>scores[0],"higher quality improves detail");
            Check(scores[1]>31 && scores[3]>30,"preserve detail in motion");
        }
    }
}
