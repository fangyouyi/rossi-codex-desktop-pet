using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Threading.Tasks;

namespace Rossi
{
    // Clipboard-only PNG for large transparent crops. A compressed PNG of
    // dense photos can take much longer than the capture itself. Emit a
    // standard zlib stream of independent stored blocks (RFC 1951 §3.2.4)
    // directly into the clipboard allocation. Saved files stay compressed.
    internal static class ClipboardPng
    {
        const uint IDAT=0x49444154;
        static readonly uint[] crc=Table();
        static uint[] Table()
        {
            var table=new uint[256];
            for(uint i=0;i<256;i++){
                uint v=i;
                for(int n=0;n<8;n++)v=(v&1)!=0?0xedb88320U^(v>>1):v>>1;
                table[i]=v;
            }
            return table;
        }
        static unsafe void BigEndian(byte* p,uint n)
        {
            p[0]=(byte)(n>>24);p[1]=(byte)(n>>16);p[2]=(byte)(n>>8);p[3]=(byte)n;
        }
        static unsafe void Chunk(byte* p,uint name,int size)
        {
            BigEndian(p,(uint)size);BigEndian(p+4,name);
            uint c=0xffffffff;
            for(int i=4;i<size+8;i++)c=crc[(c^p[i])&255]^(c>>8);
            BigEndian(p+size+8,~c);
        }
        internal static int ByteCount(int width,int height)
        {
            if(width<1 || width>16383 || height<1)throw new ArgumentOutOfRangeException();
            int row=4*width+1,rows=65535/row;
            return checked(75+row*height+17*((height+rows-1)/rows));
        }
        // DIB destinations, when supplied, point past their respective headers.
        internal static unsafe void Write(Bitmap image,IntPtr png,IntPtr v5,IntPtr legacy)
        {
            int w=image.Width,h=image.Height,row=4*w+1,rows=65535/row;
            int total=ByteCount(w,h);
            int count=(h+rows-1)/rows;
            byte* file=(byte*)png;
            BigEndian(file,0x89504e47);BigEndian(file+4,0x0d0a1a0a);
            BigEndian(file+16,(uint)w);BigEndian(file+20,(uint)h);
            file[24]=8;file[25]=6;file[26]=file[27]=file[28]=0;
            Chunk(file+8,0x49484452,13);
            file[41]=0x78;file[42]=1;
            Chunk(file+33,IDAT,2);
            var first=new uint[count];var second=new uint[count];
            var bits=image.LockBits(new Rectangle(0,0,w,h),ImageLockMode.ReadOnly,PixelFormat.Format32bppArgb);
            try{
                var options=new ParallelOptions{MaxDegreeOfParallelism=Math.Min(8,Environment.ProcessorCount)};
                Parallel.For(0,count,options,i=>{
                    int start=i*rows,end=Math.Min(h,start+rows);
                    int len=(end-start)*row;
                    byte* chunk=(byte*)png+47+i*(17+rows*row);
                    chunk[8]=(byte)(i==count-1?1:0);
                    chunk[9]=(byte)len;chunk[10]=(byte)(len>>8);
                    chunk[11]=(byte)~len;chunk[12]=(byte)(~len>>8);
                    byte* outRow=chunk+13;
                    uint a=0;
                    ulong b=0;
                    for(int y=start;y<end;y++){
                        *outRow++=0;b+=a;
                        var src=(uint*)((byte*)bits.Scan0+y*bits.Stride);
                        var dst=(uint*)outRow;
                        int at=(h-1-y)*w;
                        if(v5!=IntPtr.Zero)Buffer.MemoryCopy(src,(uint*)v5+at,4*w,4*w);
                        for(int x=0;x<w;x++){
                            uint v=src[x],red=(v>>16)&255,green=(v>>8)&255,blue=v&255,alpha=v>>24;
                            dst[x]=(v&0xff00ff00U)|(blue<<16)|red;
                            b+=4*a+4*red+3*green+2*blue+alpha;
                            a+=red+green+blue+alpha;
                            if(legacy!=IntPtr.Zero){
                                if(alpha!=255){
                                    uint bg=255-alpha;
                                    v=0xff000000U|((red*alpha/255+bg)<<16)|((green*alpha/255+bg)<<8)|(blue*alpha/255+bg);
                                }
                                ((uint*)legacy)[at+x]=v;
                            }
                        }
                        outRow+=w*4;
                    }
                    first[i]=a%65521;second[i]=(uint)(b%65521);
                    Chunk(chunk,IDAT,len+5);
                });
            }finally{image.UnlockBits(bits);}
            // Concatenate the per-block Adler-32 sums in image order.
            ulong sum=1,weighted=0;
            for(int i=0;i<count;i++){
                int n=row*Math.Min(rows,h-i*rows);
                weighted=(weighted+second[i]+sum*(uint)n)%65521;
                sum=(sum+first[i])%65521;
            }
            BigEndian(file+total-20,(uint)(weighted<<16|sum));
            Chunk(file+total-28,IDAT,4);Chunk(file+total-12,0x49454e44,0);
        }
    }
}
