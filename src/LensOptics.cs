using System;
using System.Runtime.CompilerServices;
using System.Collections.Generic;
namespace Rossi {
    // The tab strip, editor controls, settings and compact controls all
    // sample this same lens profile. Only our local material is refracted.
    internal static class LensOptics {
        internal struct Beam{
            internal float distance,edge,glint,shoulder,reveal,foot;
        }
        internal struct Sample{
            internal float light,dark;
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            internal void White(float a){light+=a*(1-light);dark*=1-a;}
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            internal void Black(float a){dark+=a*(1-dark);light*=1-a;}
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            internal int Pack(){
                int a=(int)(255*(light+dark)+.5f);
                if(a>255)a=255;
                int r=(int)(255*light+26*dark+.5f),g=(int)(254*light+24*dark+.5f),b=(int)(251*light+21*dark+.5f);
                return (a<<24)|(r<<16)|(g<<8)|b;
            }
        }
        internal static readonly Beam[] profile=Build();
        static Beam[] Build(){
            var table=new Beam[1025];
            for(int i=0;i<=1024;i++){
                double f=(double)i/1024;
                // Bevel of a flattened convex lens. Use an IOR of 1.47 and
                // precompute the angular deviation once for every surface.
                double q=1-f,slope=q*q*q*3.5;
                double incidence=Math.Atan(slope);
                double refracted=Math.Asin(Math.Sin(incidence)/1.47);
                double path=5.6+6.2*Math.Sqrt(f);
                double bend=path*Math.Tan(incidence-refracted);
                table[i]=new Beam{distance=(float)bend,edge=(float)Math.Exp(-f*13),
                    glint=(float)Math.Exp(-Math.Pow((f-.042)/.033,2)),
                    shoulder=(float)Math.Exp(-Math.Pow((f-.148)/.095,2)),
                    reveal=(float)Math.Pow(q,4.5),foot=(float)Math.Exp(-Math.Pow((f-.28)/.16,2))};
            }
            return table;
        }
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal static float Unit(float x){return x<=0?0:x>=1?1:x;}
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal static float Hill(float value){
            float a=1/(1+value*value);
            return a*a;
        }
        internal static Sample Rail(bool night,float d,float nx,float ny){
            float top=Unit(.5f-ny*.5f-nx*.12f);
            float rim=Hill((d-.36f)*1.75f);
            var k=new Sample();
            if(night){
                k.Black(.166f+.08f*top*Hill(d/3.3f));
                k.White(.034f+.007f*ny+.094f*rim*(1.28f-top));
            }else{
                k.Black(.062f+.012f*top+.073f*top*Hill(d/2.5f));
                k.White(.04f+.57f*rim*(1.04f-top));
            }
            return k;
        }
        internal static Sample Shade(Sample lens,Beam beam,float nx,float ny,float keyX,float keyY,float band,float local,
                                     float dy,float radius,float inv,float fire,float close,float press,bool night){
            float sun=nx*keyX+ny*keyY,energy=sun*sun;
            float reflection=energy*energy*(sun<0?.61f:1);
            float faceLight=Unit(.034f+.79f*reflection+.24f*band+.76f*local);
            float caustic=beam.glint*(.14f+.76f*faceLight)+beam.edge*.12f;
            float veil=local*Hill((dy+radius*.63f-3.8f*nx)/6.5f);
            if(night){
                lens.White(.138f+.018f*(-dy*inv)+.02f*press+.012f*close+.021f*band+.078f*veil);
                lens.Black(beam.foot*(.022f+.052f*faceLight));
                lens.White(Unit(caustic*(.52f+.46f*fire)+beam.reveal*.044f+beam.shoulder*reflection*fire*.11f));
            }else{
                lens.White(.602f-.084f*dy*inv+.08f*close+.047f*press+.13f*veil+.064f*band);
                lens.Black(Unit(beam.shoulder*(.012f+.062f*(1-faceLight))+.018f*beam.foot+.042f*beam.edge));
                lens.White(Unit(caustic*(.93f+.65f*fire)+beam.reveal*.122f));
            }
            return lens;
        }

        // A premultiplied, neutral tile, including the soft shadow outside
        // the hit rectangle. Moving lights use a small composited brush.
        internal static int[] Bake(LensKey id) {
            int w=id.W,h=id.H,p=id.Pad;
            bool night=id.Dark,rail=id.Kind==LensKind.Rail,card=id.Kind==LensKind.Card;
            float ss=id.Scale,ix=1/ss,hw=(w-2*p)*.5f*ix,hh=(h-2*p)*.5f*ix;
            float r=Math.Max(.25f,Math.Min(Math.Min(hh,hw),id.Corner*ix));
            float bevel=Math.Min(14.75f,r),inv=1/bevel;
            float opacity=card?.47f:id.Kind==LensKind.Soft?.72f:1;
            float span=Math.Min(1.65f,Math.Max(.36f,hw/40));
            var pixels=new int[w*h];var band=new float[w];
            for(int x=0;x<w;x++){
                float rel=(x+.5f-w*.5f)*ix/span;
                band[x]=Hill((rel+20)/32f)+.66f*Hill((rel-30)/18f);
            }
            for(int y=0,k=0;y<h;y++){
                float dy=(y+.5f-h*.5f)*ix,vy=Math.Abs(dy)-(hh-r),my=Math.Max(vy,0);
                float sy=dy<0?-1:1,fy=dy/Math.Max(hh,.5f);
                for(int x=0;x<w;x++,k++){
                    float dx=(x+.5f-w*.5f)*ix,vx=Math.Abs(dx)-(hw-r),mx=Math.Max(vx,0);
                    float len=(float)Math.Sqrt(mx*mx+my*my);
                    float d=r-len-Math.Min(0,Math.Max(vx,vy));
                    if(d< -2.72f)continue;
                    float cover=Unit(.5f+d*ss),sx=dx<0?-1:1;
                    float nx=len>.0001f?sx*mx/len:vx>vy?sx:0;
                    float ny=len>.0001f?sy*my/len:vx>vy?0:sy;
                    if(rail){
                        var t=Rail(night,d,nx,ny);
                        t.light*=cover;t.dark*=cover;pixels[k]=t.Pack();continue;
                    }
                    var glass=new Sample();
                    if(cover<1){
                        float shade=Hill((d+fy*1.05f)/2.30f)*(night?.25f:.168f)*(.73f+.21f*fy);
                        glass.Black(shade*Unit((d+2.72f)/1.42f)*opacity);
                        if(cover==0){pixels[k]=glass.Pack();continue;}
                    }
                    var beam=profile[(int)(1024*Unit(d*inv))];
                    // The local rail is analytic here. Its distance after
                    // displacement is d + travel along the inward normal.
                    var lens=Rail(night,d+beam.distance+2.75f,nx,ny);
                    lens=Shade(lens,beam,nx,ny,-.52f,-.86f,band[x],0,fy*bevel,bevel,inv,.48f,0,0,night);
                    if(id.Kind==LensKind.Primary){
                        lens.White(night?.065f:.35f);
                        lens.White(beam.glint*(night?.16f:.45f));
                    }
                    if(!night){
                        // A pearl edge stays readable over a near-white
                        // acrylic background as well as over a window tint.
                        lens.Black((.145f+.065f*fy)*Hill((d-.18f)*2.96f));
                        if(card)lens.White(.17f);
                    }
                    float alpha=opacity;
                    if(card)alpha+=night?.037f*(1-fy):.39f;
                    glass.light+=cover*(lens.light*alpha-glass.light);
                    glass.dark+=cover*(lens.dark*alpha-glass.dark);
                    pixels[k]=glass.Pack();
                }
            }
            return pixels;
        }
    }
    internal enum LensKind:byte {Quiet,Inset,Soft,Selected,Primary,Card,Rail}
    internal struct LensKey:IEquatable<LensKey> {
        internal readonly int W,H,Pad,Corner,Zoom;
        internal readonly bool Dark;
        internal readonly LensKind Kind;
        internal float Scale{get{return Zoom/64f;}}
        internal LensKey(double width,double height,double corner,double dpi,bool dark,LensKind kind) {
            Zoom=Math.Max(32,Math.Min(256,(int)Math.Round(64*dpi)));
            float ss=Zoom/64f;
            Pad=(int)Math.Ceiling(2.72*ss);
            Corner=Math.Max(1,(int)Math.Round(corner*ss));
            W=Math.Max(1,(int)Math.Round(width*ss))+2*Pad;
            H=Math.Max(1,(int)Math.Round(height*ss))+2*Pad;
            Dark=dark;Kind=kind;
        }
        public bool Equals(LensKey k){return W==k.W && H==k.H && Pad==k.Pad && Corner==k.Corner && Zoom==k.Zoom && Kind==k.Kind && Dark==k.Dark;}
        public override bool Equals(object o){return o is LensKey && Equals((LensKey)o);}
        public override int GetHashCode(){return unchecked((((W*397+H)*31+Corner)*277+Zoom)*37+(int)Kind*2+(Dark?1:0));}
    }
    // Bound entries AND bytes. A resize never creates an unbounded history
    // of panel widths. No native bitmap survives eviction in the GDI path.
    internal sealed class LensCache<T>:IDisposable where T:class {
        sealed class Entry {internal LensKey Key;internal T Image;}
        readonly LinkedList<Entry> lru=new LinkedList<Entry>();
        readonly Dictionary<LensKey,LinkedListNode<Entry>> tiles=new Dictionary<LensKey,LinkedListNode<Entry>>();
        readonly Func<LensKey,T> create;
        readonly int limit;
        internal int Pixels {get;private set;}
        internal int Count{get{return tiles.Count;}}
        internal LensCache(int capacity,Func<LensKey,T> createImage){limit=capacity;create=createImage;}
        internal T Get(LensKey key){
            LinkedListNode<Entry> slot;
            if(tiles.TryGetValue(key,out slot)){
                if(slot!=lru.First){lru.Remove(slot);lru.AddFirst(slot);}
                return slot.Value.Image;
            }
            int size=key.W*key.H;
            while(Count>0 && (Count>=64 || Pixels+size>limit))Evict();
            var e=new Entry{Key=key,Image=create(key)};
            tiles.Add(key,lru.AddFirst(e));Pixels+=size;return e.Image;
        }
        void Evict(){
            var last=lru.Last.Value;
            var owned=last.Image as IDisposable;if(owned!=null)owned.Dispose();
            Pixels-=last.Key.W*last.Key.H;
            tiles.Remove(last.Key);lru.RemoveLast();
        }
        public void Dispose(){while(Count>0)Evict();}
    }
}
