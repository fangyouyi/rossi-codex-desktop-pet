using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Runtime.CompilerServices;
using Beam=Rossi.LensOptics.Beam;
using Sample=Rossi.LensOptics.Sample;
namespace Rossi {
    internal sealed partial class LiquidTabs{
        // A small precomputed surface normal field. Each offset follows the
        // nearest capsule normal, including the straight sides. The displaced
        // sample belongs to the local rail only. DWM handles the room behind
        // the translucent window. Text is never part of the optical sample.
        static readonly Beam[] profile=LensOptics.profile;
        struct Under{
            internal Sample ink;
            internal float edge,nx,ny,cover;
        }
        Under[] rail;
        Sample[] material;
        int[] bgra;
        int width,height;
        WriteableBitmap bitmap;
        float[] shine,local,band;
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static float Unit(float x){return x<=0?0:x>=1?1:x;}
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static float Hill(float value){
            float a=1/(1+value*value);
            return a*a;
        }
        void Prepare(double dpi){
            int w=(int)Math.Round(W*dpi),h=(int)Math.Round(H*dpi);
            if(bitmap!=null && width==w && height==h)return;
            width=w;height=h;
            bitmap=new WriteableBitmap(w,h,96,96,PixelFormats.Pbgra32,null);
            bgra=new int[w*h];material=new Sample[w*h];rail=new Under[w*h];
            shine=new float[w];local=new float[w];band=new float[w];
            float ss=(float)(w/W),isx=1/ss,isy=(float)(H/h);
            for(int y=0;y<h;y++){
                float dy=(y+.5f)*isy-19;
                for(int x=0;x<w;x++){
                    float dx=(x+.5f)*isx-165;
                    dx=dx<0?Math.Min(0,dx+147):Math.Max(0,dx-147);
                    float length=(float)Math.Sqrt(dx*dx+dy*dy);
                    float d=17.5f-length;
                    if(d<-.7f)continue;
                    float cover=Unit(.5f+ss*d),nx=dx/Math.Max(.0001f,length),ny=dy/Math.Max(.0001f,length);
                    float edge=Unit(1.14f-d*1.05f);
                    var k=LensOptics.Rail(night,d,nx,ny);
                    rail[y*w+x]=new Under{ink=k,nx=nx,ny=ny,edge=edge,cover=cover};
                }
            }
        }
        internal int PixelCount{get{return width*height;}}
        internal void RenderPlate(double dpi){
            Prepare(dpi);
            float power=Unit((float)active.x),press=(float)push.x,stretching=Unit((float)stretch.x);
            float hX=(float)lightX.x,hY=(float)lightY.x;
            float tiltY=(hY-19)/19f;
            float radius=14.75f+.69f*press-1.21f*stretching;
            float half=40.15f+12.5f*stretching+press*2.02f;
            float floatMid=(float)center.x;
            float pull=(hX-floatMid)*Hill((hX-floatMid)/59f);
            float cx=(float)Limit(floatMid+power*pull*.061f,half+1,W-half-1);
            float cy=19+.58f*tiltY*power*Hill((hX-cx)/52f)+.45f*press;
            float refraction=1+.38f*stretching+.48f*press;
            float sx=(float)(width/W),sy=(float)(height/H),ix=1/sx,iy=1/sy;
            float close=Hill((hX-cx)/54f)*power;
            float fire=(float)Limit(.48+.38*power+.21*press+stretching*.23,0,1);
            float lamp=(float)Limit((hX-cx)/64,-1,1)*power;
            float keyX=-.52f+.84f*lamp,keyY=-.86f+tiltY*power*.28f;
            float mag=(float)Math.Sqrt(keyX*keyX+keyY*keyY);keyX/=mag;keyY/=mag;
            for(int x=0;x<width;x++){
                float xx=(x+.5f)*ix;
                shine[x]=power*Hill((xx-hX)/45f);
                local[x]=power*Hill((xx-hX)/22f);
                float rel=xx-cx;
                band[x]=Hill((rel+20-lamp*37)/32f)+.66f*Hill((rel-30-lamp*17)/18f);
            }
            // One continuous light under the entire lens, including the gaps
            // between labels. No hit-tests, throttled mouse state or cell seams.
            for(int y=0,k=0;y<height;y++){
                float yy=(y+.5f)*iy;
                float kGlow=Hill((yy-hY)/25f);
                float railLight=Hill((yy-hY)/19f);
                for(int x=0;x<width;x++,k++){
                    var f=rail[k];
                    var m=f.ink;
                    if(power>.0001f){
                        float edge=f.edge*(.32f*shine[x]+.68f*local[x])*(.53f+.47f*railLight);
                        if(night)m.White(shine[x]*kGlow*.115f+edge*.59f);
                        else{
                            m.Black(shine[x]*kGlow*.040f);
                            m.White(Unit(edge*.91f+.37f*local[x]*Hill((yy-hY+9)/15)));
                        }
                    }
                    m.light*=f.cover;m.dark*=f.cover;
                    material[k]=m;bgra[k]=m.Pack();
                }
            }
            int start=Math.Max(0,(int)((cx-half-6)*sx)),end=Math.Min(width,(int)((cx+half+6)*sx+1));
            float core=half-radius,inv=1/radius;
            for(int y=0;y<height;y++){
                float dy=(y+.5f)*iy-cy;
                int row=y*width;
                for(int x=start;x<end;x++){
                    float z=(x+.5f)*ix-cx;
                    float dx=z<0?Math.Min(0,z+core):Math.Max(0,z-core);
                    float len=(float)Math.Sqrt(dx*dx+dy*dy);
                    float d=radius-len;
                    if(d< -5.5f)continue;
                    int k=row+x;
                    var glass=material[k];
                    float cover=Unit(.5f+d*sy);
                    if(cover<1){
                        float offset=(d+dy*.09f)/2.65f;
                        float shade=Hill(offset)*(night?.24f:.136f)*(.76f+.22f*dy/(radius+5));
                        glass.Black(shade);
                        if(cover==0){bgra[k]=glass.Pack();continue;}
                    }
                    float nx=dx/Math.Max(.001f,len),ny=dy/Math.Max(.001f,len);
                    var beam=profile[(int)(1024*Unit(d*inv))];
                    float travel=refraction*beam.distance;
                    // Displaced glass sample, using bilinear filtering on the
                    // locally composed track texture. Never sample desktop pixels.
                    float ux=Math.Max(0,Math.Min(width-1.01f,x-nx*travel*sx)),uy=Math.Max(0,Math.Min(height-1.01f,y-ny*travel*sy));
                    int u=(int)ux,v=(int)uy,index=v*width+u;
                    float ax=ux-u,ay=uy-v;
                    var p=material[index];var q=material[index+1];var r=material[index+width];var s=material[index+width+1];
                    Sample lens;
                    lens.light=(p.light+(q.light-p.light)*ax)*(1-ay)+(r.light+(s.light-r.light)*ax)*ay;
                    lens.dark=(p.dark+(q.dark-p.dark)*ax)*(1-ay)+(r.dark+(s.dark-r.dark)*ax)*ay;
                    lens=LensOptics.Shade(lens,beam,nx,ny,keyX,keyY,band[x],local[x],dy,radius,inv,fire,close,press,night);
                    glass.light+=cover*(lens.light-glass.light);
                    glass.dark+=cover*(lens.dark-glass.dark);
                    bgra[k]=glass.Pack();
                }
            }
            bitmap.WritePixels(new Int32Rect(0,0,width,height),bgra,width*4,0);
        }
    }
}