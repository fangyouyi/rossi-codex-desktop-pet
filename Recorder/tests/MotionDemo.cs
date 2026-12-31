using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;

namespace Rossi.Recording
{
    internal static partial class Tests
    {
        // An original, deterministic 60 Hz source for testing motion and text.
        // All layers are rendered by this test process. The two recording
        // cases use WGC only for the private test window.
        sealed class Ride : IDisposable
        {
            readonly Bitmap sky,city,train,bridge,foreground;
            readonly Random r=new Random(6366);
            readonly Font type=new Font("Microsoft YaHei UI",22,FontStyle.Bold,GraphicsUnit.Pixel);
            readonly Font numbers=new Font("Consolas",24,FontStyle.Bold,GraphicsUnit.Pixel);
            readonly Font small=new Font("Segoe UI",14,FontStyle.Bold,GraphicsUnit.Pixel);
            static Color C(int rgb,int a=255){return Color.FromArgb(a,rgb>>16&255,rgb>>8&255,rgb&255);}
            static void Fill(Graphics g,int rgb,int x,int y,int w,int h,int a=255)
            {using(var b=new SolidBrush(C(rgb,a)))g.FillRectangle(b,x,y,w,h);}
            static void Circle(Graphics g,int rgb,int x,int y,int radius,int a=255)
            {using(var b=new SolidBrush(C(rgb,a)))g.FillEllipse(b,x-radius,y-radius,radius*2,radius*2);}
            static void Line(Graphics g,int rgb,int x,int y,int x2,int y2,float width=1,int a=255)
            {using(var p=new Pen(C(rgb,a),width)) g.DrawLine(p,x,y,x2,y2);}
            static void Poly(Graphics g,int rgb,params int[] xy)
            {
                var points=new Point[xy.Length/2];
                for(int i=0;i<points.Length;i++) points[i]=new Point(xy[i*2],xy[2*i+1]);
                using(var b=new SolidBrush(C(rgb))) g.FillPolygon(b,points);
            }
            static void Glow(Graphics g,int rgb,int x,int y,int radius,int alpha)
            {
                using(var path=new GraphicsPath()) {
                    path.AddEllipse(x-radius,y-radius,2*radius,2*radius);
                    using(var b=new PathGradientBrush(path)) {
                        b.CenterColor=C(rgb,alpha);b.SurroundColors=new[]{C(rgb,0)};
                        g.FillPath(b,path);
                    }
                }
            }
            static void Smooth(Graphics g)
            {
                g.SmoothingMode=SmoothingMode.AntiAlias;
                g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
            }
            static Bitmap Paint(int w,int h,Action<Graphics> draw)
            {
                var bitmap=new Bitmap(w,h,PixelFormat.Format32bppPArgb);
                using(var g=Graphics.FromImage(bitmap)){Smooth(g);draw(g);}
                return bitmap;
            }
            internal Ride()
            {
                sky=Paint(1920,1080,Sky);
                city=Paint(2560,510,City);
                bridge=Paint(1920,217,Tracks);
                train=Paint(1700,186,Cars);
                foreground=Paint(1920,150,Foliage);
            }
            void Sky(Graphics g)
            {
                using(var b=new LinearGradientBrush(new Rectangle(0,0,1920,1080),C(0x222048),C(0xFF875F),90f)) {
                    b.InterpolationColors=new ColorBlend {
                        Colors=new[]{C(0x17193E),C(0x5D5086),C(0xED817C),C(0xFFB476),C(0xFFE6B0),C(0xEA7580),C(0x212B52)},
                        Positions=new[]{0f,.20f,.355f,.44f,.5f,.55f,1f}};
                    g.FillRectangle(b,0,0,1920,1080);
                }
                for(int i=0;i<900;i++) {
                    int x=r.Next(1920),y=r.Next(320);
                    Circle(g,0xFFF1E2,x,y,1,r.Next(45,165));
                    if(i%64==0){Line(g,0xFFEED7,x-5,y,x+5,y,1,142);Line(g,0xFFEED7,x,y-5,x,y+5,1,142);}
                }
                Glow(g,0xFFCD72,1250,370,544,164);
                Glow(g,0xFFF0AE,1250,370,257,203);
                Circle(g,0xFFEDBF,1250,370,111);
                Circle(g,0xFFFADE,1250,368,107);
                for(int i=0;i<76;i++) {
                    int x=r.Next(-230,1930),y=r.Next(138,445),w=r.Next(56,431),h=r.Next(1,5);
                    using(var b=new SolidBrush(C(0xFFD3BD,r.Next(25,115))))g.FillEllipse(b,x,y,w,h);
                }
                for(int j=0;j<3;j++) {
                    int shade=new[]{0xC87988,0x9C6683,0x665980}[j];
                    int x1=-70,y1=412;
                    while(x1<1920) {
                        int x2=x1+r.Next(12,60);
                        int y2=(int)(371+j*58+49*Math.Sin(x2*.007+j*2.6)+23*Math.Sin(x2*.017+j)+
                            64*Math.Exp(-Math.Pow((x2-1240)/205d,2)))+r.Next(-13,14);
                        Poly(g,shade,x1,y1,x2,y2,x2,595,x1,595);
                        if(y2<y1) Poly(g,0xCB7686-j*0x281302,x1,y1,x2,y2,x2-8,y2+17,x1-8,y1+4);
                        x1=x2;y1=y2;
                    }
                }
                using(var b=new LinearGradientBrush(new Rectangle(0,591,1920,490),C(0xDD8690),C(0x393459),90f))
                    g.FillRectangle(b,0,591,1920,490);
                for(int j=0;j<2100;j++) {
                    int y=r.Next(593,920),x=r.Next(1920);
                    bool sun=Math.Abs(x-1250)<r.Next(36,430)+(y-591)/3;
                    Fill(g,sun?0xFFD48B:0x533F79,x,y,r.Next(6,96),1,r.Next(26,sun?212:88));
                }
            }
            void City(Graphics g)
            {
                const int floor=334;
                for(int j=0;j<3;j++) {
                    int shade=new[]{0x82638A,0x504870,0x34375F}[j];
                    for(int x=0;x<2560;) {
                        int w=r.Next(28,102),h=r.Next(56,195)-j*17;
                        if(x>915 && x<1530) h=h*2/3;
                        if(x==0 || r.Next(12)==0) h+=86;
                        if(x+w>2560) w=2560-x;
                        int y=floor-h;
                        Fill(g,shade,x,y,w,h);
                        Fill(g,shade,x+w/6,y-7,Math.Max(1,w*2/3),8);
                        Fill(g,0xF3A584,x,y,3,h,76);
                        if(h>154) {
                            int pole=x+w/2;
                            Line(g,shade,pole,y-57,pole,y,3);Line(g,shade,pole-6,y-32,pole+6,y-32,2);
                            Glow(g,0xFF6A3E,pole,y-57,10,191);Circle(g,0xFFDED2,pole,y-57,2);
                        }
                        for(int yy=y+9;yy<floor;yy+=11)
                            for(int xx=x+8;xx<x+w-6;xx+=11) {
                                int rand=r.Next(8);
                                if(rand==0)continue;
                                Fill(g,rand>=5?0xFFD791:0xA599BB,xx,yy,5,4,rand>=5?r.Next(100,245):r.Next(23,104));
                            }
                        Fill(g,shade,x,floor,w,h/2,81);
                        x+=w+r.Next(2,20);
                    }
                }
                Fill(g,0x252342,0,floor-8,2560,11);
                for(int x=0;x<2560;x+=31) {
                    int k=x%4==0?0xBFE5EA:0xFFCA82;
                    Glow(g,k,x,floor-6,9,156);Circle(g,0xFFEDCF,x,floor-6,2);
                    for(int n=0;n<22;n++) Fill(g,k,x+r.Next(-12,12),floor+r.Next(5,125),r.Next(6,30),1,r.Next(14,152));
                }
            }

            void Tracks(Graphics g)
            {
                Fill(g,0x202344,0,16,1920,47);
                Fill(g,0xFA9476,0,4,1920,3);
                Fill(g,0x343052,0,7,1920,7);
                for(int x=0;x<1920;x+=24) {
                    Fill(g,0x191C39,x,8,15,10);Fill(g,0x6E4C72,x,16,12,2);
                    Fill(g,0x9C5C79,x,32,3,23);
                    if(x%120!=0) continue;
                    Line(g,0x1D2040,x,60,x+60,157,15);Line(g,0x1D2040,x+120,60,x+60,157,15);
                    Fill(g,0x242344,x,51,9,105);
                    Fill(g,0x494068,x+1,54,3,103);
                    Fill(g,0xF9B678,x+14,40,14,4);
                    Glow(g,0xFF654C,x+21,42,36,125);
                }
                Fill(g,0x151B38,0,149,1920,22);
                Fill(g,0x63567A,0,148,1920,3);
                for(int x=0;x<1920;x+=480) {
                    Poly(g,0x222441,x+5,159,x+156,159,x+125,192,x+111,230,x+40,230,x+36,192);
                }
            }
            void Cars(Graphics g)
            {
                for(int j=0;j<4;j++) {
                    int x=j*396+5;
                    for(int k=0;k<2;k++) {
                        int hub=x+58+243*k;
                        Fill(g,0x181B34,hub-27,134,99,24);
                        for(int t=0;t<2;t++) {
                            Circle(g,0x18182C,hub+t*43,157,17);Circle(g,0x625670,hub+t*43,157,10);
                            Circle(g,0x232640,hub+t*43,157,6);
                        }
                    }
                    Fill(g,0x352642,x,98,402,33);
                    Fill(g,0x553B58,x+8,116,379,33);
                    Fill(g,0x423452,x+43,27,219,18);
                    for(int i=0;i<25;i++)Fill(g,0x8B536B,x+49+i*8,30,3,6);
                    Fill(g,0xF4C4A1,x,42,389,90);
                    Fill(g,0xEF624E,x,85,389,44);
                    Fill(g,0x9B4059,x,125,389,9);
                    Fill(g,0xFFF1C4,x,99,389,3);
                    Fill(g,0xF3785C,x,41,389,12);
                    Fill(g,0xFFE4A9,x,41,389,3);
                    for(int n=0;n<9;n++) {
                        int xx=x+13+n*41,y=59;
                        bool door=n==0 || n==8;
                        Fill(g,0x4C384E,xx,y,32,door?71:34);
                        if(door) Fill(g,0xAC4558,xx+2,y+2,28,68);
                        Fill(g,0xFFCE84,xx+2,y+2,28,28);
                        Fill(g,0xFFF0BB,xx+2,y+2,28,3);
                        Line(g,0xFFE6B8,xx+14,y+5,xx+5,y+25,6);
                        if(r.Next(3)!=0) {
                            int px=xx+r.Next(11,22);
                            Circle(g,0x5E4059,px,y+20,5);Fill(g,0x5E4059,px-6,y+25,13,5);
                        }
                        if(door)Line(g,0x683F55,xx+16,y,xx+16,y+69,2);
                        else Line(g,0x775267,xx+16,y+2,xx+16,y+30);
                    }
                    g.DrawString("R  O  S  S  I    /    0"+(4-j),small,Brushes.Cornsilk,x+120,104);
                    if(j%2==0) {
                        Line(g,0x39314F,x+175,28,x+146,12,4);
                        Line(g,0x39314F,x+146,12,x+180,0,4);Line(g,0x39314F,x+158,1,x+203,1,4);
                    }
                }
                int end=1582;
                Poly(g,0xF06351,end,42,end+13,42,end+65,87,end+73,125,end+58,136,end-7,136,end-7,42);
                Poly(g,0x343459,end+4,56,end+22,56,end+55,86,end+6,86);
                Line(g,0x91768A,end+19,62,end+35,80,4);
                Fill(g,0xFFF1BB,end+50,101,16,8);
                Glow(g,0xFFAC56,end+58,105,45,184);
            }
            void Foliage(Graphics g)
            {
                for(int j=0;j<2;j++) {
                    for(int x=-120;x<2000;) {
                        int y=r.Next(55,144)+j*20,w=r.Next(23,99);
                        Circle(g,j==0?0x2A2648:0x151A34,x,y,w);
                        x+=w/3+7;
                    }
                }
                for(int i=0;i<180;i++) {
                    int x=r.Next(1920),y=r.Next(85,154);
                    Line(g,0x121A34,x-17,y+63,x,y,2);
                    Line(g,0x121A34,x-2,y+14,x+14,y-9,3);
                }
                for(int i=0;i<40;i++) {
                    int x=r.Next(1920),y=r.Next(16,144);
                    Glow(g,0xF88C4D,x,y,19,77);Circle(g,0xFFD995,x,y,2);
                }
            }
            static void Repeat(Graphics g,Bitmap b,int y,int distance)
            {
                int x=-(distance%b.Width);
                for(;x<1920;x+=b.Width) g.DrawImageUnscaled(b,x,y);
            }
            internal void Draw(Graphics g,int frame)
            {
                Smooth(g);g.DrawImageUnscaled(sky,0,0);
                Repeat(g,city,251,frame*2);
                for(int i=0;i<9;i++) {
                    int bx=150+i*38+frame,by=244+i%3*12+(int)(22*Math.Sin(i*1.5+frame*.019));
                    int beat=(int)(7*Math.Sin(i*1.7+frame*.19));
                    Line(g,0x482F55,bx-10,by+beat,bx,by+4,2);Line(g,0x482F55,bx,by+4,bx+10,by+beat,2);
                }
                for(int x=-frame*9%800;x<1920;x+=800) {
                    Fill(g,0x33304B,x,482,8,404);
                    Line(g,0x3D3552,x,487,x+112,517,4);
                    Line(g,0x312D4A,x-22,519,x+127,519,5);
                    using(var p=new Pen(C(0x40334D),2))
                        g.DrawBezier(p,x+101,515,x+274,543,x+536,543,x+901,515);
                }
                Line(g,0x392D47,0,542,1920,542,2);
                Repeat(g,bridge,712,frame*9);
                int nose=1120+(int)(.931*frame);
                g.DrawImageUnscaled(train,nose-1650,542);
                for(int x=-frame*15%480;x<1920;x+=480) {
                    Fill(g,0x1C1C38,x,772,7,135);
                    Fill(g,0x34304C,x-4,767,16,10);
                    Fill(g,0xFFD590,x-1,768,10,4);
                }
                Line(g,0x1F1D38,0,797,1920,797,4);
                Repeat(g,foreground,918,frame*18);
                Fill(g,0x141931,0,1043,1920,40);
                using(var b=new LinearGradientBrush(new Rectangle(0,902,1920,178),C(0x10152D,0),C(0x10152D,247),90))
                    g.FillRectangle(b,0,902,1920,178);
                Circle(g,0xFF8875,70,65,12);Circle(g,0x222143,70,65,9);Circle(g,0xFF8875,70,65,6);
                g.DrawString("洛茜录屏    /    游戏流畅",type,Brushes.White,93,47);
                g.DrawString("1920 × 1080    /    60 FPS",numbers,Brushes.White,1504,52);
                g.DrawString("暮色列车",type,Brushes.White,57,981);
                g.DrawString("S U N S E T     E X P R E S S",small,Brushes.Lavender,59,1018);
                // Ten luma markers carry the exact generator frame number.
                for(int bit=0;bit<10;bit++)Fill(g,(frame&(1<<bit))!=0?0xFFF0CA:0x41455D,1510+bit*18,1010,12,12);
                g.DrawString("FRAME "+frame.ToString("0000"),numbers,Brushes.White,1719,1000);
            }
            public void Dispose()
            {
                sky.Dispose();city.Dispose();train.Dispose();bridge.Dispose();foreground.Dispose();
                type.Dispose();numbers.Dispose();small.Dispose();
            }
        }
        static unsafe void ReadMarkers(string file,int total,bool loop=false)
        {
            int previous=-1,repeat=0,jump=0,held=1,maxHeld=1;
            using(var gpu=new Hardware()) {
                ReadFrames(file,total,(index,address)=>{
                    byte* p=(byte*)address+1016*Width+1516;
                    int number=0;
                    for(int i=0;i<10;i++) if(p[18*i]>130) number|=1<<i;
                    if(previous!=-1) {
                        int advance=number-previous;
                        if(loop && advance<0) advance+=600;
                        Check(advance>=0 && (!loop || (advance<300 && number<600)),"source frames never reversed");
                        if(advance==0) {++repeat;maxHeld=Math.Max(maxHeld,++held);}
                        else {jump+=advance-1;held=1;}
                    }
                    previous=number;
                },!loop);
            }
            Console.WriteLine("Decoded source markers: {0} changes including first, {1} repeats, {2} omitted by source or capture, longest run {3} frames",
                total-repeat,repeat,jump,maxHeld);
            Check(repeat<total/15,"no excessive repetition in decoded sample");
        }
        static void MotionDemo(string name,ref bool ran)
        {
            if(name.StartsWith("markers:",StringComparison.Ordinal)) {
                ran=true;ReadMarkers(Path.GetFullPath(name.Substring(8)),600);return;
            }
            bool loop=name=="gameplay";
            if(name!="sample" && name!="landscape" && !loop) return;
            ran=true;
            using(var ride=new Ride()) {
                if(name=="landscape") {
                    using(var image=new Bitmap(1920,1080,PixelFormat.Format32bppPArgb))
                    using(var g=Graphics.FromImage(image)) {
                        ride.Draw(g,380);g.Flush();
                        image.Save(Path.Combine(Output,"landscape.png"),ImageFormat.Png);
                    }
                    return;
                }
                using(var scene=new TestScene(1920,1080))
                using(var timer=new FrameTimer()) {
                    scene.PresentArtwork(g=>ride.Draw(g,0));
                    var source=Target.ForWindow(scene.Handle);
                    var cfg=new Config {Folder=Output,Cursor=false,SystemAudio=loop,Microphone=false,LimitMinutes=loop?10:0};
                    Check(!source.Display && source.Size==new Size(1920,1080),"only the private test scene");
                    if(loop) Check(Disk.Free(Output)>4L*1024*1024*1024,"space for ten minutes of motion");
                    using(var session=new RecorderSession(cfg,source,(mic,gain)=>new TestFeed())) {
                        long start=FrameTimer.Now;
                        int frame=0,late=0;
                        session.Start();
                        while(!session.Done && frame<(loop?37200:1024)) {
                            scene.PresentArtwork(g=>ride.Draw(g,loop?frame%600:frame));
                            if(!loop && session.Elapsed>=10*VideoPlan.Second) session.Stop();
                            if(loop && frame%3600==0) Console.WriteLine("Motion {0:F2}s, frames={1}, skipped={2}, updates={3}, late source={4}, MiB={5}",
                                session.Elapsed/1e7,session.Written,session.Skipped,session.Unique,late,session.Bytes>>20);
                            long due=start+(++frame)*VideoPlan.Second/60-FrameTimer.Now;
                            if(due<0) ++late;
                            timer.Wait(due);
                        }
                        Check(session.Status==Stage.Saved,"sample recording "+session.Hint);
                        Console.WriteLine("Sample frames {0}, misses {1}, source changes {2}, duration {3:F3}s, late source updates {4}/{5}",
                            session.Written,session.Skipped,session.Unique,session.Elapsed/1e7,late,frame);
                        if(loop) Check(session.Elapsed==600*VideoPlan.Second,"ten minute timer");
                        int scale=loop?60:1;
                        Check(session.Written>=595*scale && session.Unique>=560*scale,"smooth scene capture");
                        PlayTest(session.Path,loop);
                        ReadMarkers(session.Path,(int)session.Written,loop);
                    }
                }
            }
        }
    }
}
