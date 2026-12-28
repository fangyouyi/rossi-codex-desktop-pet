using System;
using System.Drawing;
namespace Rossi {
    // The working face is a three-quarter drawing. Its eyes have different
    // widths and angles. Register everything in source pixels, then work on
    // just the two small eye areas at the current display resolution.
    internal sealed class LapEyes
    {
        readonly Sprite plate,closed;
        readonly Texture layer=new Texture();
        Bitmap active;
        Eye near,far;
        int lx,ly,lb;
        internal LapEyes(Sprite sprite,Sprite blink){plate=sprite;closed=blink;}
        static float Sat(float k){return k<=0?0:k>=1?1:k;}
        static uint Blend(uint a,uint b,float f){return Raster.Lerp(a,b,(uint)(.5f+256*Sat(f)));}
        static float Curve(float t,float[] nodes){
            if(t<=nodes[0])return nodes[1];
            for(int i=2;i<nodes.Length;i+=2){
                if(t<=nodes[i])return nodes[i-1]+(nodes[i+1]-nodes[i-1])*(t-nodes[i-2])/(nodes[i]-nodes[i-2]);
            }
            return nodes[nodes.Length-1];
        }
        sealed class Eye {
            // Native outlines: first fixed lash with bang overlaps, then the
            // exposed sclera, then the original amber iris and its white spark.
            static readonly float[] NearHigh={447,630,464,632,488,633,489,605,501,607,517,611,560,616,584,620,608,626,615,630,617,639,626,634,640,640,652,650,667,662,678,676};
            static readonly float[] FarHigh={740,694,750,671,764,651,781,642,794,631,822,621,852,613,854,637,867,641};
            static readonly float[] NearLow={447,630,487,661,506,683,522,706,546,725,568,738,582,746,605,752,629,756,643,754,657,739,669,716,675,693,680,692};
            static readonly float[] FarLow={740,698,742,720,747,742,752,754,767,756,778,752,789,744,797,740,805,727,826,690,843,665,868,642};
            static readonly float[] NearRim={447,630,480,639,522,652,538,648,557,646,576,646,601,649,623,654,644,663,657,670,668,678,679,694};
            static readonly float[] FarRim={740,699,751,681,768,665,789,655,803,651,818,650,823,653,867,642};
            static readonly float[] NearEdge={645,523,656,521,670,522,686,525,697,529,711,536,722,544,730,558,743,581,754,609};
            static readonly float[] FarEdge={647,820,652,823,665,822,680,818,694,813,709,807,722,800,734,795,748,783,754,776};
            static readonly float[] NearLt={631,607,646,598,655,592,666,587,676,584,686,583,698,582,711,584,723,587,735,593,743,599,748,606,752,615,754,625};
            static readonly float[] NearRt={631,647,650,659,665,662,681,663,700,663,713,661,725,658,735,654,746,647,751,642,753,631,754,625};
            static readonly float[] FarLt={632,787,647,776,658,770,670,763,684,758,697,753,711,751,722,749,734,749,746,751,751,754,754,761};
            static readonly float[] FarRt={632,800,648,805,660,806,673,805,690,803,699,800,711,797,724,791,736,786,745,780,752,774,754,765};
            static readonly float[] NearShut={447,689,502,713,515,713,527,712,543,707,564,705,583,705,607,710,623,716,639,723,649,728,680,746};
            static readonly float[] FarShut={740,730,756,721,780,714,796,713,812,717,824,720,838,704,868,694};
            struct Strip{
                internal float high,low,opening,travel,close,weight,edge,aperture;
                internal uint ink;
            }
            readonly bool far;
            readonly Texture atlas;
            readonly int width,height,x0,y0;
            readonly float ux,uy,kx,ky;
            readonly uint[] iris,basePixels,under,shut;
            readonly float[] slot,coverMask;
            readonly Strip[] col;
            uint Pixel(int x,int y){return (uint)atlas.RGBA[(y+1)*atlas.Stride+x+1];}
            internal Eye(Texture t,bool side,LidPatch art){
                atlas=t;far=side;
                kx=(t.Stride-2)/768f;ky=(t.Height-2)/978f;
                ux=1/kx;uy=1/ky;
                float start=far?740:447,end=far?868:680;
                x0=(int)((start-204)*kx);y0=(int)(590*ky);
                width=(int)Math.Ceiling((end-196)*kx)-x0;
                height=(int)Math.Ceiling(766*ky)-y0;
                col=new Strip[width];
                shut=new uint[width*height];iris=new uint[width*height];basePixels=new uint[width*height];under=new uint[width*height];slot=new float[width*height];coverMask=new float[width*height];
                for(int i=0;i<width;i++){
                    float u=(x0+i+.5f)*ux+200;
                    float q=(u-start)/(end-start);if(far)q=1-q;
                    Strip s=new Strip();
                    s.high=Curve(u,far?FarHigh:NearHigh)-.57f;
                    s.low=Curve(u,far?FarLow:NearLow)+.53f;
                    s.opening=Curve(u,far?FarRim:NearRim);
                    s.travel=645+42*q-22*(float)Math.Sin(Math.PI*q);
                    s.close=Curve(u,far?FarShut:NearShut);
                    float k=far?(837-u)/100:(u-505)/144;
                    s.edge=Sat(15*Math.Min(k,1-k));
                    s.weight=16*(1-.6f*k)*Sat(7*k)*Sat(6*(1-k));
                    s.aperture=(float)Math.Pow(Math.Max(0,Math.Sin(Math.PI*Sat(k))),.76)*(far?96:102);
                    s.travel=Math.Max(s.travel,s.opening);
                    s.ink=Blend(0xff8d2421,0xff381015,Sat(q*3.9f));
                    col[i]=s;
                    for(int j=0;j<height;j++){
                        int index=j*width+i;
                        float v=(y0+j+.5f)*uy;
                        uint source=Pixel(x0+i,y0+j);
                        basePixels[index]=source;
                        // The art extends beyond both eye corners, including the
                        // foreground locks where the upper lashes disappear.
                        float m=Math.Min(v-s.high+15,Math.Max(s.low,s.close+5)+11-v);
                        float lr=Math.Min(u-start,end-u);
                        coverMask[index]=Sat((lr+3.8f)/4.2f)*Sat(m/8f);
                        uint draw=art.At(u,v);
                        shut[index]=draw;
                        // Fill the narrow band under the moving lash. At rest
                        // the native arc is used whole, including its tapered tips.
                        float delta=v-s.close;
                        if(k>-.05f && k<1.12f && delta>=-24 && delta<=14){
                            float a=Sat((delta+24)*.13f)*Sat((15-delta)*.14f)*Sat((k+.05f)*20)*Sat((1.12f-k)*15);
                            uint soft=art.At(u,s.close-25);
                            soft=Blend(0xfffee7dc,soft,Sat((((soft>>8)&255)-185f)/30f)*.5f);
                            draw=Blend(draw,soft,a);
                        }
                        under[index]=draw;
                        float lo=Curve(v,far?FarLt:NearLt);
                        float hi=Curve(v,far?FarRt:NearRt);
                        float cov=Sat(.5f+Math.Min(u-lo,hi-u)*kx)*Sat(.5f+(754-v)*ky)*Sat(.5f+(v-632)*ky);
                        if(cov>0){
                            uint color=source;
                            if(v<s.opening+1.4f)color=Blend(0xff36101a,0xff823747,Sat((v-s.opening+9)*.096f));
                            iris[index]=Blend(0,color,cov);
                        }
                        float outside=far?Curve(v,FarEdge)-u:u-Curve(v,NearEdge);
                        float inset=Sat(outside*kx+.35f)*Sat(.5f+(v-s.opening)*ky);
                        slot[index]=inset*Sat(.5f+(s.low-v)*ky);
                    }
                }
            }
            internal void Set(float x,float y,float blink){
                // Source gaze is already pointed down at the screen.
                float h=(x-.48f),v=(y-.86f);
                float offX=h*(h>0?(far?19:21):(far?9.7f:24.9f))*kx;
                float offY=v*(far?11.4f:11.5f)*ky;
                if(far)offX-=offY*.24f;
                int dx=(int)Math.Floor(offX),dy=(int)Math.Floor(offY);
                uint fx=(uint)((offX-dx)*256),fy=(uint)((offY-dy)*256);
                float moved=Sat((Math.Abs(offX)*ux+Math.Abs(offY)*uy)*.48f);
                float closing=Sat(blink*6),finish=Sat((blink-.76f)/.21f);
                for(int i=0;i<width;i++){
                    var s=col[i];
                    int tx=i-dx;
                    float rim=s.travel+(s.close-s.travel)*blink;
                    float bottom=Math.Min(s.low+(s.close-s.low)*blink,rim+s.aperture*(1-blink));
                    int at=(y0+1)*atlas.Stride+x0+i+1;
                    for(int j=0;j<height;j++,at+=atlas.Stride){
                        int idx=j*width+i;
                        float py=(y0+j+.5f)*uy;
                        uint src=basePixels[idx],color=src;
                        float fraction=slot[idx];
                        if(moved>0 && fraction>0){
                            int ty=j-dy;
                            uint paper=Blend(0xffe6dfe4,0xfffdf9f9,Sat((py-s.opening-14)*.14f));
                            if(tx>0 && tx<width && ty>0 && ty<height){
                                int z=ty*width+tx;
                                uint a=Raster.Lerp(iris[z],iris[z-1],fx);
                                uint b=Raster.Lerp(iris[z-width],iris[z-width-1],fx);
                                uint pupil=Raster.Lerp(a,b,fy);
                                paper=(uint)Raster.Over(pupil,paper,pupil>>24);
                            }
                            color=Blend(color,paper,fraction*moved);
                        }
                        if(closing>0){
                            float edge=coverMask[idx];
                            if(fraction>.015f && blink>.24f)edge=1;
                            float atTop=Sat((rim-py)*ky+.5f);
                            float atBase=Sat((py-bottom)*ky+.5f);
                            float cover=Math.Max(atTop,Math.Max(atBase,1-fraction));
                            if(blink>.83f)cover=Math.Max(cover,Sat((blink-.83f)*6));
                            color=Blend(color,under[idx],closing*edge*cover);
                            float lash=Sat((rim-py)*ky+.6f)*Sat((py-rim+s.weight*(1.51f-.51f*blink))*ky+.45f);
                            float lower=Sat((py-bottom+1.55f)*ky+.43f)*Sat((bottom+.9f-py)*ky+.33f)*s.edge;
                            if(lower>0 && bottom>rim+1)color=Blend(color,0xffba5742,closing*lower*.43f);
                            if(lash>0)color=Blend(color,s.ink,closing*lash*s.edge);
                            if(finish>0)color=Blend(color,shut[idx],finish*edge);
                        }
                        atlas.RGBA[at]=(int)color;
                    }
                }
            }
        }
        internal void Draw(Raster raster,float x,float y,float size,float tilt,float ex,float ey,float blink){
            var img=plate.Level(size);
            int ix=(int)Math.Round(2048*ex),iy=(int)Math.Round(2048*ey),ib=(int)Math.Round(512*blink);
            if(img!=active){
                layer.Load(img);var lid=new LidPatch(closed,size,420,565);
                near=new Eye(layer,false,lid);far=new Eye(layer,true,lid);active=img;
                lb=-1;
            }
            if(ix!=lx || iy!=ly || ib!=lb){
                near.Set(ex,ey,blink);far.Set(ex,ey,blink);
                lx=ix;ly=iy;lb=ib;
            }
            raster.Blit(plate,layer,x,y,399,809,size,tilt);
        }
    }
}