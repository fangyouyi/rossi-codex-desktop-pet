using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;

namespace Rossi
{
    internal enum ScrollChange { Same, Added, Lost, Limit, Paused }

    // Keep just the first image and a tail for each accepted scroll. Tails
    // overlay the previous footer. The matching state is a small row sample,
    // not a stack of whole screenshots.
    internal sealed class ScrollStrip : IDisposable
    {
        const int Samples=96;
        sealed class Rows
        {
            internal readonly byte[] Data;
            internal readonly bool[] Texture;
            readonly int[] xs=new int[Samples];
            internal Rows(int width,int height)
            {
                Data=new byte[Samples*height];
                Texture=new bool[height];
                for(int x=0;x<Samples;x++)xs[x]=(int)(width*(.035+.925*x/Samples))*4;
            }
            internal unsafe void Read(Bitmap b)
            {
                var format=b.PixelFormat==PixelFormat.Format32bppRgb?b.PixelFormat:PixelFormat.Format32bppArgb;
                var bits=b.LockBits(new Rectangle(Point.Empty,b.Size),ImageLockMode.ReadOnly,format);
                try{
                    for(int y=0;y<b.Height;y++){
                        int dark=255,light=0;
                        byte* row=(byte*)bits.Scan0+y*bits.Stride;
                        for(int x=0;x<Samples;x++){
                            byte* p=row+xs[x];
                            int value=(p[0]+p[1]*2+p[2])>>2;
                            Data[y*Samples+x]=(byte)value;
                            if(value<dark)dark=value;
                            if(value>light)light=value;
                        }
                        Texture[y]=light-dark>18;
                    }
                }finally{b.UnlockBits(bits);}
            }
            internal bool Matches(int y,Rows other,int old)
            {
                int i=y*Samples,j=old*Samples,loss=0;
                for(int k=0;k<Samples;k++){
                    int d=Data[i+k]-other.Data[j+k];
                    if(d<0)d=-d;
                    if(d>5)loss+=Math.Min(d-5,60);
                    if(loss>146)return false;
                }
                return true;
            }
            internal bool HasMoved(Rows previous)
            {
                int changed=0;
                for(int y=0;y<Texture.Length;y++)
                    if(!Matches(y,previous,y) && ++changed>=3)return true;
                return false;
            }
        }
        sealed class Part
        {
            internal Bitmap Pixels;
            internal Rows Sample;
            internal int Y;
            internal int Bottom {get{return Y+Pixels.Height;}}
        }
        readonly List<Part> frames=new List<Part>();
        readonly int width,height;
        Rows lastSeen,paused,scratch;
        long stored;
        internal int Height {get{return frames[frames.Count-1].Bottom;}}
        internal int Count {get{return frames.Count;}}
        // The source can be a Bitmap over a borrowed DIB. GDI+ Clone may
        // share that storage for a full-sized crop. Each sample is released
        // immediately, so the retained pixels must own their backing store.
        static Bitmap Retain(Bitmap source,int y)
        {
            var copy=new Bitmap(source.Width,source.Height-y,PixelFormat.Format32bppRgb);
            try{
                using(var g=Graphics.FromImage(copy))g.DrawImageUnscaled(source,0,-y);
                return copy;
            }
            catch{copy.Dispose();throw;}
        }
        internal ScrollStrip(Bitmap seed)
        {
            width=seed.Width;height=seed.Height;
            lastSeen=new Rows(width,height);lastSeen.Read(seed);
            frames.Add(new Part{Sample=lastSeen,Pixels=Retain(seed,0)});
            stored=(long)width*height;
        }
        internal ScrollChange Append(Bitmap image)
        {
            if(image.Width!=width || image.Height!=height)return ScrollChange.Lost;
            // Stationary captures reuse the sample. A retained frame or undo
            // reference must never point to the next writable sample.
            if(scratch==null)scratch=new Rows(width,height);
            scratch.Read(image);
            var next=lastSeen=scratch;
            // A timer must not append a discarded frame again on its next tick
            // or in the final sample taken by the Done button.
            if(paused!=null && !next.HasMoved(paused))return ScrollChange.Paused;
            paused=null;
            var old=frames[frames.Count-1].Sample;
            var changed=new List<int>();
            int motion=0;
            for(int y=0;y<height;y++){
                if(next.Matches(y,old,y))continue;
                motion++;
                if(next.Texture[y])changed.Add(y);
            }
            if(motion<3)return ScrollChange.Same;
            if(changed.Count<3)return ScrollChange.Lost;

            // Vote only with changed rows so a static header or large empty
            // margins cannot win. Bound the search even on a 4K display.
            int minimum=Math.Max(16,height/10);
            int step=0,best=0,second=0;
            int samples=Math.Min(80,changed.Count);
            for(int d=1;d<=height-minimum;d++){
                int votes=0;
                for(int i=0;i<samples;i++){
                    int y=changed[(i*changed.Count)/samples];
                    if(y+d>=height)break;
                    if(old.Texture[y+d] && next.Matches(y,old,y+d))votes++;
                }
                if(votes>best){second=best;best=votes;step=d;}
                else if(votes>second)second=votes;
            }
            if(best<Math.Max(3,samples/12) || second>=best)return ScrollChange.Lost;

            // Find a contiguous shared band. A jumping page or a wholly new
            // view must not be joined merely because a few text rows line up.
            int start=0,good=0,end=0,run=0,quality=0,high=0,ink=0,shared=0;
            for(int y=0;y+step<height;y++){
                bool matches=next.Matches(y,old,y+step);
                bool active=matches && next.Texture[y];
                quality+=active?4:matches?1:-12;
                if(active)ink++;
                if(quality<0){run=y+1;quality=0;ink=0;}
                if(quality>high){
                    high=quality;start=run;end=y+1;good=ink;
                }
            }
            shared=end-start;
            if(good<3 || shared<minimum || shared<(height-step)*.40)return ScrollChange.Lost;
            int cut=Math.Max(start,end-3);
            int partHeight=height-cut;
            if(Height+step>32000 || ((long)Height+step)*width>32000000 ||
               stored+(long)partHeight*width+(long)(frames.Count+1)*height*(Samples+1)/4>48000000 ||
               frames.Count>=512)return ScrollChange.Limit;
            var piece=Retain(image,cut);
            frames.Add(new Part{Y=Height+step-partHeight,Sample=next,Pixels=piece});
            scratch=null;
            stored+=(long)partHeight*width;
            return ScrollChange.Added;
        }
        internal void Undo()
        {
            if(frames.Count<=1)return;
            paused=lastSeen;scratch=null;
            var last=frames[frames.Count-1];
            stored-=(long)last.Pixels.Height*width;
            last.Pixels.Dispose();
            frames.RemoveAt(frames.Count-1);
        }
        internal Bitmap Render()
        {
            var result=new Bitmap(width,Height,PixelFormat.Format32bppRgb);
            try{
                using(var g=Graphics.FromImage(result))
                    foreach(var part in frames)g.DrawImageUnscaled(part.Pixels,0,part.Y);
                return result;
            }
            catch{result.Dispose();throw;}
        }
        public void Dispose()
        {
            foreach(var part in frames)part.Pixels.Dispose();
            frames.Clear();lastSeen=paused=scratch=null;
        }
    }
}
