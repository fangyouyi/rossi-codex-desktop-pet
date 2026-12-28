using System;
using System.Drawing;
namespace Rossi {
    // The held-book pose has its own tilted eye line. Keep native highlights
    // and bangs. Only the exposed iris moves through each asymmetric aperture.
    internal sealed class BookEyes
    {
        readonly Sprite plate,closed;
        readonly Texture layer=new Texture();
        Bitmap active;
        Eye near,far;
        int lx,ly,lb;
        internal BookEyes(Sprite sprite,Sprite blink){plate=sprite;closed=blink;}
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
            static readonly float[] NearHigh={366,771,401,746,433,727,434,712,454,711,492,709,529,706,571,705,590,709,614,727,617,730};
            static readonly float[] FarHigh={697,690,714,658,728,639,747,618,775,597,820,574,821,596,865,603};
            static readonly float[] NearLow={366,771,424,773,447,794,471,809,494,817,532,819,560,816,585,809,599,800,610,786,614,763,613,744,610,732,617,730};
            static readonly float[] FarLow={697,698,705,711,710,727,718,741,731,751,744,756,760,756,781,750,797,740,809,727,815,716,820,704,825,690,838,634,854,614,866,603};
            static readonly float[] NearRim={366,771,414,772,438,768,445,762,455,752,466,745,478,739,487,735,503,731,522,728,532,727,550,724,556,728,579,721,590,722,604,726,617,730};
            static readonly float[] FarRim={697,700,708,684,720,669,736,652,750,640,766,629,777,624,791,621,804,623,815,628,822,635,844,626,866,603};
            static readonly float[] NearEdge={727,493,736,484,747,463,759,447,764,445,774,450,784,458,794,466,802,473,811,484,817,498};
            static readonly float[] FarEdge={620,794,629,814,644,818,667,821,683,820,699,818,712,814,726,808,740,797,752,778,756,758};
            static readonly float[] NearLt={695,507,711,498,725,490,736,488,746,487,755,488,766,490,777,496,789,504,800,514,806,523,810,530,813,540,815,555};
            static readonly float[] NearRt={695,564,714,578,728,589,739,595,750,598,763,601,773,602,785,601,795,598,801,593,806,584,811,572,815,555};
            static readonly float[] FarLt={588,742,609,729,635,718,654,713,667,711,680,710,692,711,704,714,717,719,730,725,741,733,750,742,754,753};
            static readonly float[] FarRt={588,753,609,761,625,776,636,787,648,794,662,799,676,802,689,803,702,802,716,799,730,795,741,787,750,772,754,753};
            static readonly float[] NearShut={366,784,445,792,462,795,486,783,518,769,542,764,575,761,594,762,609,765,617,768};
            static readonly float[] FarShut={695,757,704,749,719,737,743,724,767,715,790,711,817,711,824,710,836,694,866,671};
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
                kx=(t.Stride-2)/920f;ky=(t.Height-2)/1076f;
                ux=1/kx;uy=1/ky;
                float start=far?697:366,end=far?866:617;
                x0=(int)((start-122)*kx);y0=(int)((far?566:689)*ky);
                width=(int)Math.Ceiling((end-114)*kx)-x0;
                height=(int)Math.Ceiling((far?765:828)*ky)-y0;
                col=new Strip[width];
                shut=new uint[width*height];iris=new uint[width*height];basePixels=new uint[width*height];under=new uint[width*height];slot=new float[width*height];coverMask=new float[width*height];
                for(int i=0;i<width;i++){
                    float u=(x0+i+.5f)*ux+118;
                    float q=(u-start)/(end-start);if(far)q=1-q;
                    Strip s=new Strip();
                    s.high=Curve(u,far?FarHigh:NearHigh)-.57f;
                    s.low=Curve(u,far?FarLow:NearLow)+.53f;
                    s.opening=Curve(u,far?FarRim:NearRim);
                    // The outer lash sits higher on the right side of the
                    // tilted face. Neither eyelid goes through a hair lock.
                    float hump=(float)Math.Sin(Math.PI*q);
                    s.travel=far?630+61*q-33*hump:772-42*q-18*hump;
                    s.close=Curve(u,far?FarShut:NearShut);
                    float k=far?(835-u)/131:(u-445)/164;
                    s.edge=Sat(14*Math.Min(k,1-k));
                    s.weight=(far?16:17)*(1-.57f*k)*Sat(8*k)*Sat(5*(1-k));
                    s.aperture=(float)Math.Pow(Math.Max(0,Math.Sin(Math.PI*Sat(k))),.76)*(far?96:102);
                    s.travel=Math.Max(s.travel,s.opening);
                    s.ink=Blend(0xff881910,0xff361316,Sat(q*3.4f));
                    col[i]=s;
                    for(int j=0;j<height;j++){
                        int index=j*width+i;
                        float v=(y0+j+.5f)*uy;
                        uint source=Pixel(x0+i,y0+j);
                        basePixels[index]=source;
                        // The art extends beyond both eye corners, including the
                        // foreground locks where the upper lashes disappear.
                        float cap=(!far && u>401 && u<445)?Math.Min(s.high,708):s.high;
                        float m=Math.Min(v-cap+18,Math.Max(s.low,s.close+4)+10-v);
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
                        float cov=Sat(.71f+Math.Min(u-lo,hi-u)*kx)*Sat(.52f+((far?754:815)-v)*ky)*Sat(.52f+(v-(far?588:695))*ky);
                        if(cov>0){
                            uint color=source;
                            if(v<s.opening+1.45f)color=Blend(0xff3d1120,0xff782e42,Sat((v-s.opening+10)*.097f));
                            iris[index]=Blend(0,color,cov);
                        }
                        float outside=far?Curve(v,FarEdge)-u:u-Curve(v,NearEdge);
                        float inset=Sat(outside*kx+.35f)*Sat(.15f+(v-s.opening)*ky);
                        if(far)inset*=Sat((u-703)*.20f);
                        else inset*=Sat((613-u)*.26f);
                        slot[index]=inset*Sat(.5f+(s.low-v)*ky);
                    }
                }
            }
            internal void Set(float x,float y,float blink){
                float offX=(x*(far?(x>0?16.5f:12.4f):(x>0?13.8f:23.9f))+y*1.2f)*kx;
                float offY=(y*(y>0?6.8f:15.1f)-x*3.75f)*ky;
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
                                // A fine warm contour follows the lower eye when it clips
                                // a downward glance. Do not leave an open cut across the gold.
                                float lower=Sat((py+3.4f-s.low)*ky+.73f)*Sat((pupil>>24)*.0043f);
                                if(lower>0)paper=Blend(paper,0xff922419,.89f*lower);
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
                layer.Load(img);var lid=new LidPatch(closed,size,340,540);
                near=new Eye(layer,false,lid);far=new Eye(layer,true,lid);active=img;
                lb=-1;
            }
            if(ix!=lx || iy!=ly || ib!=lb){
                near.Set(ex,ey,blink);far.Set(ex,ey,blink);
                lx=ix;ly=iy;lb=ib;
            }
            raster.Blit(plate,layer,x,y,457,862,size,tilt);
        }
    }
}