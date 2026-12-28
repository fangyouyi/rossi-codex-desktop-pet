using System;
using System.IO;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Text;
using System.Collections.Generic;

// Package the unpainted cutouts and the approved original cells as one resource.
static partial class Bake
{
    static BinaryWriter output;
    static readonly HashSet<string> known=new HashSet<string>();
    static void Add(Bitmap source,string name,int x,int y,int w,int h,float scale)
    {
        if(!known.Add(name)) throw new Exception("Duplicate part "+name);
        var crop=new Rectangle(x-2,y-2,w+4,h+4);
        var size=new Size((int)Math.Round(crop.Width*scale),(int)Math.Round(crop.Height*scale));
        using(var target=new Bitmap(size.Width,size.Height,PixelFormat.Format32bppArgb))
        using(var g=Graphics.FromImage(target))
        using(var ms=new MemoryStream())
        {
            g.CompositingMode=CompositingMode.SourceCopy;
            g.PixelOffsetMode=PixelOffsetMode.Half;
            g.InterpolationMode=scale==1?InterpolationMode.NearestNeighbor:InterpolationMode.HighQualityBicubic;
            g.DrawImage(source,new Rectangle(0,0,size.Width,size.Height),crop,GraphicsUnit.Pixel);
            g.Flush(FlushIntention.Sync);
            // Treat the native atlas' near-invisible padding as empty hit area.
            var block=target.LockBits(new Rectangle(0,0,target.Width,target.Height),ImageLockMode.ReadWrite,PixelFormat.Format32bppArgb);
            var pixels=new int[target.Width*target.Height];
            System.Runtime.InteropServices.Marshal.Copy(block.Scan0,pixels,0,pixels.Length);
            for(int i=0;i<pixels.Length;i++)if(((uint)pixels[i]>>24)<5)pixels[i]=0;
            System.Runtime.InteropServices.Marshal.Copy(pixels,0,block.Scan0,pixels.Length);
            target.UnlockBits(block);
            target.Save(ms,ImageFormat.Png);
            output.Write(name); output.Write((float)crop.Width); output.Write((float)crop.Height);
            output.Write((int)ms.Length);
            output.Write(ms.GetBuffer(),0,(int)ms.Length);
        }
    }

    static void IconFile(Bitmap src)
    {
        using(var o=new BinaryWriter(File.Create("assets/Rossi.ico")))
        {
            int[] sizes={16,24,32,48,64,128,256};
            o.Write((short)0);o.Write((short)1);o.Write((short)sizes.Length);
            int offset=6+16*sizes.Length;
            List<byte[]> icons=new List<byte[]>();
            foreach(int n in sizes)
            {
                using(var bmp=new Bitmap(n,n))
                using(var g=Graphics.FromImage(bmp))
                using(var ms=new MemoryStream())
                {
                    g.InterpolationMode=InterpolationMode.HighQualityBicubic;
                    g.PixelOffsetMode=PixelOffsetMode.Half;
                    g.DrawImage(src,new Rectangle(0,0,n,n),new Rectangle(50,6,484,484),GraphicsUnit.Pixel);
                    bmp.Save(ms,ImageFormat.Png);
                    o.Write((byte)n);o.Write((byte)n);o.Write((short)0);o.Write((short)1);o.Write((short)32);
                    o.Write((int)ms.Length);o.Write(offset);
                    icons.Add(ms.ToArray());
                    offset+=(int)ms.Length;
                }
            }
            foreach(var bytes in icons)o.Write(bytes);
        }
    }

    static void Main(string[] args)
    {
        using(output=new BinaryWriter(File.Create("assets/rossi.sprites"),Encoding.UTF8))
        {
            using(var b=new Bitmap("Art/rig/source.png"))
            {
                // The outfit, all heads and the tools are in the latest artwork.
                Add(b,"cape",564,41,419,310,.45f);
                Add(b,"tail",1101,64,351,289,.5f);
                Add(b,"leg",224,743,90,250,.55f);
                Add(b,"back",684,741,161,251,.55f);
                Add(b,"cookie",1193,794,171,155,.6f);
            }
            using(var b=new Bitmap("Art/Work-Kit/source.png"))
            {
                Add(b,"dress",125,18,307,330,.60f);
                Add(b,"paper",649,36,258,303,.55f);
                Add(b,"loupe",1114,29,306,312,.55f);
                Add(b,"mug",1168,414,225,193,.55f);
                Add(b,"curl",593,685,349,313,.6f);
            }
            using(var b=new Bitmap("Art/Atelier-Heads/source.png"))
            {
                IconFile(b);
                Add(b,"head0",99,8,381,478,.92f);
                Add(b,"head1",582,8,381,478,.92f);
                Add(b,"head2",1066,8,381,478,.92f);
                Add(b,"head3",81,517,389,482,.92f);
                Add(b,"head4",582,518,380,479,.92f);
                Add(b,"head5",1067,518,380,480,.92f);
            }
            using(var b=new Bitmap("Art/Atelier-Moods/source.png"))
            {
                for(int i=0;i<6;i++) Add(b,"head"+(i+6),97+(i%3)*480,9+(i/3)*512,383,479,.92f);
            }
            using(var b=new Bitmap("Art/Atelier-Gaze/source.png"))
            {
                int[] x={35,348,663,977,35,348,662,978,35,348,662,975,35,349,663,978};
                int[] y={7,7,7,7,320,321,321,321,634,634,634,634,947,948,948,948};
                for(int i=0;i<16;i++) Add(b,"look"+i,x[i],y[i],253,300,1);
            }
            GestureParts();
            Lap();
            Comfort();
            Console.WriteLine(known.Count+" sprites, "+output.BaseStream.Length+" bytes.");
        }
    }
}
