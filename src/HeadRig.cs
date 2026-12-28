using System;
using System.Drawing;
using System.Runtime.CompilerServices;

namespace Rossi
{
    // Runtime articulation of the original, straight-on eye drawing. The hood,
    // hair, nose and jaw share one rigid pivot. Each iris is a sliding texture
    // clipped by its own eyelid, independent of the angle of the neck.
    internal sealed class HeadRig
    {
        readonly Sprite anchor;
        readonly Texture surface=new Texture(),small=new Texture();
        readonly int[] source;
        readonly Eye near,far;
        int lastX=-9999,lastY=-9999,lastLid=-9999;
        Bitmap filtered;
        static float Sat(float value){return Math.Max(0,Math.Min(1,value));}
        static uint Mix(uint a,uint b,float fraction){return Raster.Lerp(a,b,(uint)(Sat(fraction)*256+.5f));}
        static float Squared(float v){return v*v;}
        internal HeadRig(Sprite pose)
        {
            anchor=pose;
            surface.Load(pose.Image);
            source=(int[])surface.RGBA.Clone();
            near=new Eye(false,surface,source);
            far=new Eye(true,surface,source);
        }
        sealed class Eye
        {
            const int MapWidth=44,MapHeight=52,MinY=152,MaxY=204;
            readonly uint[] iris=new uint[MapWidth*MapHeight];
            readonly int[] original;
            readonly Texture atlas;
            readonly int first,last,left,top;
            readonly bool right;
            struct Strip
            {
                internal int upper,lowerInk;
                internal float opening,lower,crease,thick,inset;
                internal uint skin,hair,ink;
            }
            readonly Strip[] strips;
            internal Eye(bool rightSide,Texture sheet,int[] baseInk)
            {
                right=rightSide;atlas=sheet;original=baseInk;
                left=right?155:87;top=146;
                first=right?160:65;last=right?216:131;
                strips=new Strip[last-first];
                BuildIris();PrepareSlots();
            }
            uint Pixel(int x,int y){return (uint)original[(y+1)*atlas.Stride+x+1];}
            void BuildIris()
            {
                // Preserve the original gold gradient, dark limbal ring and both
                // specular highlights. Hidden upper margin lies behind the lashes.
                for(int j=1;j<MapHeight-1;j++)
                for(int i=1;i<MapWidth-1;i++)
                {
                    int x=i+left,y=j+top;
                    float u=x+.5f,v=y+.5f;
                    float cy=right?173.7f:174.7f;
                    float cx=(right?177.4f:108.9f)+(v-cy)*(right?.056f:.066f);
                    float rr=Squared((u-cx)/(right?12.9f:14.6f))+Squared((v-cy)/(right?16.7f:17.6f));
                    float cov=Sat((1-rr)*9.3f+.55f);
                    if(cov<=0)continue;
                    uint pixel=Pixel(x,y);
                    float cap=(right?162.6f:163.5f)+.018f*Squared(u-(right?181:105));
                    uint dark=right?0xff52202b:0xff53202b;
                    if(v<cap+.75f)pixel=Mix(0xff2a0b13,dark,(v-cap+7)*.12f);
                    if(rr>.83f && v<cy+6 && ((pixel>>16)&255)>206 && (pixel&255)>172 && u>cx)
                        pixel=Mix(pixel,dark,(rr-.83f)*6);
                    iris[j*MapWidth+i]=Mix(0,pixel,cov);
                }
            }
            void PrepareSlots()
            {
                for(int x=first;x<last;x++)
                {
                    var s=new Strip();
                    float u=x+.5f;
                    float z=(u-(right?180.6f:105.9f))/(right?19.5f:22.7f);
                    float k=(u-first)/(last-first);
                    if(right)k=1-k;
                    s.opening=(right?161.65f:163.25f)+(right?.025f:.018f)*Squared(u-(right?181.3f:105.5f));
                    s.lower=(right?173f:174f)+(right?27.75f:28.4f)*(float)Math.Sqrt(Math.Max(0,1-z*z));
                    s.inset=Sat((1-Math.Abs(z))*19);
                    s.crease=(right?187.6f:189.5f)+(float)Math.Sin(k*Math.PI)*6.3f-k*2.7f;
                    s.thick=Sat(Math.Min(k*6,(1-k)*4))*(7.2f-3.4f*k);
                    s.ink=Mix(0xff79211c,0xff371014,Math.Min(1,k*3.8f));
                    int start=177;
                    for(int y=MinY;y<177;y++){
                        uint argb=Pixel(x,y);
                        int r=(int)((argb>>16)&255),g=(int)((argb>>8)&255);
                        if(r<163 && g<85){start=y;break;}
                    }
                    s.upper=Math.Max(MinY,start-2);
                    int finalInk=start;
                    for(int i=start;i<197;i++){
                        uint c=Pixel(x,i);
                        if(((c>>16)&255)<185 && ((c>>8)&255)<128)finalInk=i;
                    }
                    s.lowerInk=finalInk+2;
                    if(s.inset<.03f)s.opening=Math.Min(180,Math.Max(s.upper+4,s.opening));
                    s.skin=right?0xfffce7e1:0xfffce9e4;
                    s.hair=Pixel(x,Math.Max(145,s.upper-1));
                    if(((s.hair>>16)&255)<200)s.hair=0xfff6d2a4;
                    if(k<.23f && s.lowerInk<196)s.hair=Mix(s.hair,Pixel(x,Math.Min(s.lowerInk+2,197)),.44f);
                    strips[x-first]=s;
                }
            }
            internal void Draw(float hor,float vert,float blink)
            {
                float shiftX=hor*(right?(hor<0?6.25f:8.25f):(hor<0?9.6f:7.4f));
                float shiftY=vert*(vert>0?7.2f:5.7f);
                int ax=(int)Math.Floor(shiftX),ay=(int)Math.Floor(shiftY);
                uint fx=(uint)((shiftX-ax)*256),fy=(uint)((shiftY-ay)*256);
                int stride=atlas.Stride;
                int[] output=atlas.RGBA;
                float hasLid=Sat(blink*9),full=Sat((blink-.45f)*2.7f);
                for(int x=first;x<last;x++)
                {
                    var strip=strips[x-first];
                    float u=x+.5f;
                    float k=(u-first)/(last-first);
                    if(right)k=1-k;
                    float rim=strip.opening+(strip.crease-strip.opening)*blink;
                    float lower=strip.lower+(strip.crease-strip.lower)*blink;
                    float thick=strip.thick*(1+(1-blink)*.31f);
                    int tx=x-left-ax;
                    int pos=(MinY+1)*stride+x+1;
                    for(int y=MinY;y<=MaxY;y++,pos+=stride)
                    {
                        uint originalPixel=(uint)original[pos];
                        float v=y+.5f;
                        uint color=originalPixel;
                        float inSlot=strip.inset*Sat(v-strip.opening+.6f)*Sat(strip.lower-v+.25f);
                        if(inSlot>.001f){
                            float shade=Sat((v-strip.opening)*.105f);
                            uint paper=Mix(0xffd5ced1,0xfffefdfc,shade);
                            int ty=y-top-ay;
                            if(tx>0 && tx<MapWidth && ty>0 && ty<MapHeight){
                                int index=ty*MapWidth+tx;
                                uint l=Raster.Lerp(iris[index],iris[index-1],fx);
                                uint r=Raster.Lerp(iris[index-MapWidth],iris[index-MapWidth-1],fx);
                                uint fg=Raster.Lerp(l,r,fy);
                                if(fg!=0)paper=(uint)Raster.Over(fg,paper,fg>>24);
                            }
                            color=Mix(color,paper,inSlot);
                        }
                        if(hasLid>.001f && y>=strip.upper){
                            float cover=Sat(rim-v+.45f);
                            float replace=Math.Max(inSlot,Sat(strip.lowerInk-v+.45f));
                            if(strip.inset>.4f && v<strip.lower+1.65f)replace=1;
                            float soft=Sat((k-.18f)*11);
                            uint skin=Mix(strip.hair,strip.skin,soft*Sat((v-strip.upper+.5f)*.27f));
                            if(v>190 && strip.inset>.05f)skin=strip.skin;
                            if(cover>0)color=Mix(color,skin,replace*cover*hasLid);
                            if(v>=lower-1){
                                float clean=Sat(((originalPixel>>8)&255)/10f-22.55f)*Sat((v-181)/4);
                                if(v>=202)clean*=Sat(204-v);
                                color=Mix(color,strip.skin,Sat(v-lower+1)*Math.Max(inSlot,clean*Sat(blink*4)));
                            }
                            if(v>=rim && inSlot<.2f)color=Mix(color,skin,full*replace);
                            float ink=Sat(rim-v+1.1f)*Sat(v-rim+thick+.45f)*Sat(Math.Min(k,1-k)*32);
                            if(ink>0)color=Mix(color,strip.ink,ink*hasLid);
                        }
                        output[pos]=unchecked((int)color);
                    }
                }
            }
        }
        Texture Select(float size,bool update)
        {
            var img=anchor.Level(size);
            if(img==anchor.Image)return surface;
            if(filtered!=img){filtered=img;small.Load(img);update=true;}
            if(!update)return small;
            // Only resample the small eye strip when the direction changes.
            var src=surface.RGBA;var dst=small.RGBA;
            int w=surface.Stride,t=small.Stride;
            float a=(w-2f)/(t-2),b=(surface.Height-2f)/(small.Height-2);
            int x0=(int)(63/a),x1=(int)(219/a),y0=(int)(150/b),y1=(int)(208/b);
            for(int j=y0;j<=y1;j++){
                float v=(j+.5f)*b+.5f;
                int row=(int)v*w;
                uint fy=(uint)((v-(int)v)*256);
                for(int i=x0;i<=x1;i++){
                    float u=(i+.5f)*a+.5f;
                    int n=row+(int)u;
                    uint fx=(uint)((u-(int)u)*256);
                    uint p=Raster.Lerp((uint)src[n],(uint)src[n+1],fx);
                    uint q=Raster.Lerp((uint)src[n+w],(uint)src[n+w+1],fx);
                    dst[(j+1)*t+i+1]=(int)Raster.Lerp(p,q,fy);
                }
            }
            return small;
        }
        internal void Draw(Raster raster,float x,float jaw,float tilt,float hor,float vert,float lid)
        {
            int ix=(int)Math.Round(Math.Max(-1,Math.Min(1,hor))*4096);
            int iy=(int)Math.Round(Math.Max(-1,Math.Min(1,vert))*4096);
            int blink=(int)Math.Round(Sat(lid)*512);
            bool change=lastX!=ix || lastY!=iy || lastLid!=blink;
            if(change){
                near.Draw(ix/4096f,iy/4096f,blink/512f);
                far.Draw(ix/4096f,iy/4096f,blink/512f);
                lastX=ix;lastY=iy;lastLid=blink;
            }
            const float size=.466f;
            raster.Blit(anchor,Select(size,change),x,jaw,138,240,size,tilt);
        }
        internal static float Lid(double now)
        {
            double s=(now+.65)%10.9;
            if(s>7.78)s-=7.78;else if(s>4.53)s-=4.53;else if(s>4.21)s-=4.21;else if(s>1.74)s-=1.74;
            float f=s<.068?(float)(s/.068):s<.113?1:s<.21?(float)((.21-s)/.097):0;
            return Glass.Ease(f);
        }
    }
}
