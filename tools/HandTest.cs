using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
namespace Rossi {
    internal static class HandTest {
        static int failures,total;
        static void Check(bool ok,string name){
            total++;Console.WriteLine((ok?"PASS ":"FAIL ")+name);
            if(!ok)failures++;
        }
        static bool Skin(int value){
            int r=(value>>16)&255,g=(value>>8)&255,b=value&255;
            return (uint)value>>24>225 && r>=216 && g>120 && g<238 && b>116 && b<232 && r>b+18;
        }
        // Use the *complete* production renderer. Static crops of just the
        // hands would miss alignment errors at the sleeves, knees and tail.
        static void Verify(Painter p){
            Check(Host.KeyRate(60,60,false,1)==60 && Host.KeyRate(120,60,false,1)==60 && Host.KeyRate(144,60,false,1)==48,"typing cadence for 60, 120 and 144 Hz");
            Check(Host.KeyRate(144,30,false,1)==30 && Host.KeyRate(144,60,true,1)==17 && Host.KeyRate(144,60,true,0)==12 && Host.KeyRate(144,60,false,0)==24,"reading pauses, balanced and battery limits");
            const int q=3,w=Painter.W*q,h=Painter.H*q;
            var taps=new SortedDictionary<double,int>();
            foreach(string hand in new[]{"NearKeys","FarKeys"}){
                var beats=(double[])typeof(TypingRig).GetField(hand,BindingFlags.NonPublic|BindingFlags.Static).GetValue(null);
                foreach(double beat in beats)if(Painter.TypingStrength(beat)>.45f)taps.Add(beat,hand=="NearKeys"?1:2);
            }
            int previous=0,runs=0,alternations=0;
            foreach(int hand in taps.Values){
                if(previous==hand)runs++;else if(previous!=0)alternations++;
                previous=hand;
            }
            Check(runs>=3 && alternations>runs,"same-hand runs interleave with alternating keystrokes");
            Check(Painter.TypingStrength(6.51)==0 && Painter.TypingStrength(.28)==1 && Painter.TypingStrength(7.2)>0 && Painter.TypingStrength(7.2)<1 && Painter.TypingStrength(7.395)==1,"rest, restart and pickup");
            const int Last=(int)(TypingRig.Period*60+.5);
            int[] data=new int[w*h],prior=new int[w*h],queue=new int[w*h],first=new int[w*h];
            float unit=p.lap.Unit*q;
            float originX=w/2-LapRig.OriginX*unit,originY=Painter.Boot*q-LapRig.OriginY*unit;
            int[] columns=new int[w],rows=new int[h];
            for(int x=0;x<w;x++)columns[x]=(int)((x+.5f-originX)/unit);
            for(int y=0;y<h;y++)rows[y]=(int)((y+.5f-originY)/unit);
            foreach(bool far in new[]{false,true}){
                double high=0,stretch=0;
                var old=TypingRig.Sample(0,far);
                for(int i=1;i<=Last*4;i++){
                    var c=TypingRig.Sample(i/240.0,far);
                    high=Math.Max(high,Length(old.Key,c.Key));
                    stretch=Math.Max(stretch,Math.Abs(Length(c.Wrist,c.Elbow)-(far?Math.Sqrt(1010):Math.Sqrt(5876))));
                    old=c;
                }
                Console.WriteLine("Arm {0}: length drift {1:F6}, peak finger travel {2:F3} / 240 Hz",far?"far":"near",stretch,high);
                Check(high<1.8 && stretch<.0002,"continuous fingertip, rigid forearm");
            }
            using(var bitmap=new Pixels(new Size(w,h))){
                foreach(int side in new[]{1,-1}){
                    int peak=0,changed=0,moved=0,disconnected=0,margin=h,missing=0,firstKey=-1;
                    int minNear=1000,maxNear=-1,minFar=1000,maxFar=-1,minGap=w,minH=w,maxH=0,minB=w,maxB=0,minTail=h,maxTail=0;
                    for(int i=0;i<=Last;i++){
                        double t=i/60.0;
                        var scene=new Scene{Pose=Pose.Work,Time=t,Now=t,Left=side<0,Continuous=true,EyeX=.48f*side,GazeX=.48f*side,EyeY=.86f,GazeY=.86f};
                        p.Render(bitmap,scene,q);bitmap.G.Flush();Marshal.Copy(bitmap.Data,data,0,data.Length);
                        if(i==0)Array.Copy(data,first,data.Length);
                        if(i==Last){
                            int difference=0;
                            for(int j=0;j<data.Length;j++)if(data[j]!=first[j])difference++;
                            Console.WriteLine("Loop mismatch: "+difference);
                            Check(difference==0,"identical pixels at the 7.4 s loop boundary");
                        }
                        int delta=0,near=-1,far=-1,nearRight=-1,farLeft=w;
                        int heel0=-1,heel1=-1,tailTip=-1;
                        int start=-1,big=0;
                        for(int v=0;v<h;v++){
                            int y=rows[v],at=v*w+(side>0?0:w-1);
                            for(int u=0;u<w;u++,at+=side){
                                int x=columns[u],value=data[at];
                                if(i>0 && prior[at]!=value){
                                    if((x>=773 && x<930 && y>903 && y<1044) || (x>608 && x<739 && y>1046 && y<1052))moved++;
                                    if(y>=972 && y<1042 && x>=501 && x<=741 && Math.Abs(((prior[at]>>8)&255)-((value>>8)&255))>18)delta++;
                                }
                                prior[at]=value;
                                if(((uint)value>>24)<107)continue;
                                if(y>971 && y<1040 && Skin(value)){
                                    if(x>=636 && x<=682 && y>994){near=Math.Max(near,v);nearRight=Math.Max(u,nearRight);}
                                    if(x>=708 && x<=741){far=Math.Max(far,v);farLeft=Math.Min(u,farLeft);}
                                }
                                // The tail pivots beside the skirt. Track its free tip,
                                // not the bottom of its much flatter, rounded base.
                                if(tailTip<0 && y>1116 && x>216 && x<263)tailTip=v;
                                if(y>1210 && x>569 && ((value>>16)&255)>142 && ((value>>8)&255)<115 && (value&255)<136){
                                    if(x<706)heel0=Math.Max(u,heel0);else heel1=Math.Max(u,heel1);
                                }
                                if(start<0)start=at;big++;
                                int d=Math.Min(Math.Min(v,h-1-v),Math.Min(u,w-1-u));if(d<margin)margin=d;
                            }
                        }
                        if(delta>0)changed++;
                        peak=Math.Max(delta,peak);
                        if(near<0||far<0||heel0<0||heel1<0||tailTip<0){if(firstKey<0)firstKey=i;missing++;}
                        minGap=Math.Min(minGap,farLeft-nearRight-1);
                        minNear=Math.Min(minNear,near);maxNear=Math.Max(maxNear,near);
                        minFar=Math.Min(minFar,far);maxFar=Math.Max(maxFar,far);
                        minH=Math.Min(minH,heel0);maxH=Math.Max(maxH,heel0);
                        minB=Math.Min(minB,heel1);maxB=Math.Max(maxB,heel1);
                        minTail=Math.Min(minTail,tailTip);maxTail=Math.Max(maxTail,tailTip);
                        if(start<0)throw new InvalidDataException("missing pose");
                        int tail=1;queue[0]=start;data[start]=0;
                        for(int k=0;k<tail;k++){
                            for(int a=-1;a<=1;a++)for(int b=-1;b<=1;b++){
                                int idx=queue[k]+a*w+b;
                                if(idx<0 || idx>=data.Length || ((uint)data[idx]>>24)<107)continue;
                                data[idx]=0;queue[tail++]=idx;
                            }
                        }
                        disconnected=Math.Max(disconnected,big-tail);
                    }
                    Console.WriteLine("Side {0}. 445 samples at 3x. Near Y {1}..{2}, far Y {3}..{4}, gap {5}. Peak delta {6}. Max disconnected {7}.",side,minNear,maxNear,minFar,maxFar,minGap,peak,disconnected);
                    Console.WriteLine("Computer changes {0}, missing {1} first {2}, margin {3}, moving samples {4}. Boot motion {5}/{6} and tail {7}.",moved,missing,firstKey,margin,changed,maxH-minH,maxB-minB,maxTail-minTail);
                    Check(moved==0,"fixed computer base, display and paw print");
                    Check(margin>=q*6 && missing==0,"ears, two fingertips, two boots and tail stay in frame");
                    Check(disconnected<18,"connected silhouette through every pose");
                    Check(maxNear-minNear>=5 && maxFar-minFar>=3 && maxNear>maxFar && minGap>0,"two moving hands, distinct landing rows");
                    Check(changed>370 && peak<1300,"bounded hand region changes through the cycle");
                    Check(maxH-minH>=5 && maxB-minB>=3 && maxTail-minTail>=3,"independent lower legs and tail");
                }
            }
        }
        static double Length(PointF a,PointF b){
            double dx=a.X-b.X,dy=a.Y-b.Y;return Math.Sqrt(dx*dx+dy*dy);
        }
        [STAThread]static int Main(string[] args){
            Win.Init();string stem=args.Length>0?args[0]:"hands";
            using(var p=new Painter())
            using(var frame=new Pixels(new Size(192*5,224*5)))
            using(var img=new Bitmap(414*3,265*3,PixelFormat.Format32bppArgb))
            using(var g=Graphics.FromImage(img)){
                Verify(p);
                var parts=(Dictionary<string,Sprite>)typeof(Painter).GetField("art",BindingFlags.NonPublic|BindingFlags.Instance).GetValue(p);
                foreach(var key in new[]{"lapNearArm","lapNearHand","lapNearTip","lapFarArm","lapFarHand","lapFarTip","lapNearLeg","lapFarLeg","lapNearBoot","lapFarBoot","lapTail","lapScreen"}) {
                    var item=parts[key];
                    Console.WriteLine(key+" "+item.Width+"x"+item.Height+" stored "+item.Image.Size);
                    item.Image.Save("QA/part-"+key+".png",ImageFormat.Png);
                }
                for(int n=0;n<9;n++){
                    var t=(new double[]{.045,.13,.251,.75,.921,1.098,1.225,1.379,1.55})[n];
                    var s=new Scene{Pose=Pose.Work,Time=t,Now=t,Continuous=true,GazeY=.72f,EyeY=.92f,GazeX=n>=6?-.45f:.45f,EyeX=n>=6?-.48f:.48f,Left=n>=6};
                    p.Render(frame,s,5);frame.G.Flush();
                    g.DrawImage(frame.Image,new Rectangle(n%3*414,n/3*265,414,265),((n>=6?83:109)*5)-207,670,414,265,GraphicsUnit.Pixel);
                    if(n==0)frame.Image.Save("QA/"+stem+"-whole.png",ImageFormat.Png);
                }
                img.Save("QA/"+stem+".png",ImageFormat.Png);
                foreach(int setting in new[]{120,380}){
                    float scale=setting*2f/188f;
                    var size=new Size((int)Math.Ceiling(Painter.W*scale),(int)Math.Ceiling(Painter.H*scale));
                    using(var surface=new Pixels(size)){
                        var watch=System.Diagnostics.Stopwatch.StartNew();
                        for(int i=0;i<222;i++){
                            double t=i/30.0;
                            var scene=new Scene{Pose=Pose.Work,Time=t,Now=t,Continuous=true,GazeX=.48f,EyeX=.48f,GazeY=.86f,EyeY=.86f};
                            p.Render(surface,scene,scale);surface.G.Flush();
                            if(i==3)surface.Image.Save("QA/typing-"+setting+".png",ImageFormat.Png);
                        }
                        Console.WriteLine("Work at 200% DPI, size {0}, native {1}x{2}, 222 frames, mean render {3:F2} ms (includes one PNG capture).",setting,size.Width,size.Height,watch.Elapsed.TotalMilliseconds/222);
                    }
                }
            }
            Console.WriteLine("Checks="+total+" failures="+failures);
            return failures==0?0:1;
        }
    }
}