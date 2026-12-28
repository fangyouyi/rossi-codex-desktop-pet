using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;

namespace Rossi
{
    static class Export
    {
        static string encoder,folder;
        static int[] argb;
        static byte[] raw;
        static Process Start(string name,int width,int height,int fps)
        {
            var output=Path.GetFullPath(Path.Combine(folder,name+".webp"));
            var opt=new ProcessStartInfo{FileName=encoder,UseShellExecute=false,RedirectStandardInput=true,CreateNoWindow=true};
            opt.Arguments="-v error -y -f rawvideo -pixel_format bgra -video_size "+width+"x"+height+" -framerate "+fps+
              " -i pipe:0 -an -c:v libwebp_anim -quality 94 -compression_level 3 -loop 0 -pix_fmt bgra \""+output+"\"";
            return Process.Start(opt);
        }
        static void Write(Stream dest,Pixels p)
        {
            p.G.Flush(FlushIntention.Sync);
            int count=p.Size.Width*p.Size.Height;
            if(argb==null || argb.Length!=count){argb=new int[count];raw=new byte[count*4];}
            Marshal.Copy(p.Data,argb,0,count);
            for(int i=0;i<count;i++)
            {
                uint v=(uint)argb[i];if(v==0 || (v>>24)==255)continue;
                uint a=v>>24;if(a==0){argb[i]=0;continue;}
                uint red=(((v>>16)&255)*255+a/2)/a;
                uint green=(((v>>8)&255)*255+a/2)/a;
                uint blue=((v&255)*255+a/2)/a;
                argb[i]=(int)((a<<24)|(red<<16)|(green<<8)|blue);
            }
            Buffer.BlockCopy(argb,0,raw,0,count*4);
            dest.Write(raw,0,count*4);
        }
        static void Close(Process p,string name)
        {
            p.StandardInput.BaseStream.Flush();
            p.StandardInput.Close();p.WaitForExit();
            if(p.ExitCode!=0)throw new Exception("encode: "+name);
            Console.WriteLine(name+" "+new FileInfo(Path.Combine(folder,name+".webp")).Length);
        }
        static void State(Painter paint,Pose pose,double duration,int fps)
        {
            string name=pose.ToString().ToLowerInvariant();
            const float factor=2f;
            int frames=(int)Math.Round(duration*fps);
            int width=(int)(Painter.W*factor), height=(int)(Painter.H*factor);
            var size=new Size(width,height);
            var attention=new Attention();
            using(var renderer=new Pixels(size))
            using(var child=Start(name,width,height,fps))
            {
                for(int i=0;i<frames;i++)
                {
                    double t=duration*i/frames;
                    int direction=(int)(t*2)%16;
                    var scene=new Scene{Pose=pose,Time=t,Now=t*.999,Direction=direction,GazeX=(float)Math.Sin(direction*Math.PI/8),GazeY=-(float)Math.Cos(direction*Math.PI/8)};
                    if(pose==Pose.East || pose==Pose.West)scene.Now=.22+(i*2.68/frames);
                    if(pose==Pose.Wait)scene.Now=t;
                    if(pose==Pose.Work){
                        for(int j=i==0?-45:0;j<=0;j++){
                            double at=t+j/(double)fps;
                            bool glancing=at>6.08 && at<6.88;
                            var gaze=glancing?new Point(15,-50):new Point(135,305);
                            attention.Sample(gaze,Point.Empty,1,Rectangle.Empty,at+5,1.0/fps,true,false);
                            if(!glancing)attention.Focus=Interest.None;
                            attention.Apply(ref scene,true);
                        }
                    }
                    if(pose==Pose.Look || pose==Pose.Rest || pose==Pose.Check){
                        bool look=pose==Pose.Look;
                        int start=i==0?-42:0;
                        for(int j=start;j<=0;j++){
                            double u=(t+j/(double)fps)*Math.PI*2/duration;
                            var target=look?new Point((int)(Math.Sin(u)*710),-(int)(Math.Cos(u)*560)):Point.Empty;
                            attention.Sample(target,Point.Empty,1,Rectangle.Empty,t+10+j/(double)fps,1.0/fps,false,look);
                            if(!look)attention.Focus=Interest.None;
                            attention.Apply(ref scene,false);
                        }
                    }
                    if(pose==Pose.Carry)scene.Lean=5.6f*(float)Math.Sin(t*Math.PI*2/duration);
                    paint.Render(renderer,scene,factor);
                    Write(child.StandardInput.BaseStream,renderer);
                }
                Close(child,name);
            }
        }
        static Scene Watching(Attention gaze,double time,double dt,bool wait)
        {
            double u=time*1.57;
            var eye=new Point(520,392);
            var mouse=new Point((int)(520+410*Math.Sin(u*.95)),(int)(392-275*Math.Cos(u)));
            var codex=new Rectangle(655,0,580,584);
            gaze.Sample(mouse,eye,1,codex,time,dt,!wait,false);
            var scene=new Scene{Pose=wait?Pose.Wait:Pose.Work,Time=time,Now=time};
            gaze.Apply(ref scene,!wait);return scene;
        }
        static void Demo(Painter paint,bool dark,int fps,bool audit)
        {
            string name=dark?"Ink":"Mist";
            var motion=new Motion();
            var prefs=new Prefs{Dark=dark};var clock=new ClockState(prefs);
            var data=new Inbox();var stack=Studio.Demo(3);var simple=Studio.Demo(1);
            var attention=new Attention();
            const float factor=1.5f;
            const int w=560,h=722;
            int n=(int)(6*fps);
            using(var glass=new Glass(prefs,data,clock))
            using(var preview=new Pixels(new Size(w,h)))
            using(var pet=new Pixels(new Size(288,336)))
            using(var child=audit?null:Start(name,w,h,fps))
            using(var contact=audit?new Bitmap(w*4/2,h*2/2,PixelFormat.Format32bppArgb):null)
            using(var ga=audit?Graphics.FromImage(contact):null)
            {
                int col=0;
                for(int i=0;i<n;i++)
                {
                    double t=(double)i/fps;
                    bool waiting=t<3.86 || t>5.86;
                    data.Update(waiting?stack:simple);
                    motion.Open(t>=.14 && t<3.08);
                    motion.Tick(1.0/fps);glass.Pinned=false;
                    var g=preview.G;g.ResetTransform();g.Clear(Color.Transparent);
                    float open=motion.Reached;
                    var width=glass.Width+(Glass.ExpandedW-glass.Width)*motion.Span;
                    var height=glass.ClosedHeight+(glass.FullHeight-glass.ClosedHeight)*open;
                    glass.First=(float)motion.Follow.Value;glass.Second=(float)motion.Last.Value;
                    if(glass.ShowClosed || motion.PanelMoving){
                        var pos=new PointF((w-width*factor)*.5f-Glass.Pad*factor,371-(height+Glass.Pad+4)*factor);
                        g.TranslateTransform(pos.X,pos.Y);
                        glass.Paint(g,width,height,open,factor,0,t>.96 && t<1.65?0:t>2 && t<2.76?1:-1,false,(float)t*3.6f);
                    }
                    var scene=Watching(attention,t,1.0/fps,waiting);
                    paint.Render(pet,scene,factor);
                    g.DrawImage(pet.Image,new Rectangle((w-288)/2,377,288,336),0,0,288,336,GraphicsUnit.Pixel);
                    if(!audit)Write(child.StandardInput.BaseStream,preview);
                    else if(i==0 || i==11 || i==13 || i==15 || i==17 || i==21 || i==70 || i==290){
                        ga.InterpolationMode=InterpolationMode.HighQualityBicubic;
                        ga.DrawImage(preview.Image,new Rectangle((col%4)*w/2,(col/4)*h/2,w/2,h/2),0,0,w,h,GraphicsUnit.Pixel);
                        col++;
                    }
                }
                if(audit)contact.Save("QA/island-curve.png",ImageFormat.Png);
                else Close(child,name);
            }
        }
        static void Twin(Painter paint,Pixels sheet,Pixels pet,SettingsView settings,Glass cards,Motion motion,Attention attention,float scale,double t,double dt,bool waiting)
        {
            var g=sheet.G;g.ResetTransform();g.Clear(Color.Transparent);
            g.TranslateTransform(10*scale,9*scale);
            settings.Paint(g,scale,false);
            g.ResetTransform();
            float open=motion.Reached;
            float width=cards.Width+(Glass.ExpandedW-cards.Width)*motion.Span;
            float height=cards.ClosedHeight+(cards.FullHeight-cards.ClosedHeight)*open;
            cards.First=(float)motion.Follow.Value;cards.Second=(float)motion.Last.Value;
            if(cards.ShowClosed || open>.12f){
                g.TranslateTransform((585-width*.5f-Glass.Pad)*scale,(279-height-Glass.Pad-4)*scale);
                cards.Paint(g,width,height,open,scale,0,-1,false,(float)t*3.6f);
            }
            var scene=Watching(attention,t,dt,waiting);
            float k=1.08f*scale;
            paint.Render(pet,scene,k);
            g.DrawImageUnscaled(pet.Image,(int)(585*scale-pet.Size.Width/2),(int)(280*scale));
        }
        // Fully synthetic conversations. The actual window components provide
        // every pixel; neither a desktop capture nor a real title is exported.
        static void Pair(Painter paint)
        {
            const int w=784,h=568,fps=30;
            var one=new Prefs{Dark=true,Size=132};var two=new Prefs{Dark=false};
            var inbox=new Inbox();var sample=Studio.Demo(3);var work=Studio.Demo(1);
            inbox.Update(sample);
            var motion=new Motion();var attention=new Attention();
            motion.Open(true);motion.Tick(2);
            folder=Path.GetFullPath("QA");
            using(var prefs=new SettingsView(one,inbox,new ClockState(one),paint))
            using(var cards=new Glass(two,inbox,new ClockState(two)))
            using(var large=new Pixels(new Size(w*2,h*2)))
            using(var largePet=new Pixels(new Size(416,484)))
            using(var sheet=new Pixels(new Size(w,h)))
            using(var pet=new Pixels(new Size(208,242)))
            using(var output=Start("TwoThemes",w,h,fps))
            {
                cards.Pinned=false;
                Twin(paint,large,largePet,prefs,cards,motion,attention,2,1.31,.1,true);
                large.Image.Save("QA/TwoThemes.png",ImageFormat.Png);
                for(int i=0;i<240;i++)
                {
                    double t=(double)i/fps;
                    bool waiting=t<3.2 || t>=6.0;
                    if(i==0)attention.Idle();
                    if(i==65)prefs.SetTab(1,false);
                    if(i==126)prefs.SetTab(2,false);
                    if(i==190)prefs.SetTab(0,false);
                    if(i==86 || i==164){one.Dark=!one.Dark;two.Dark=!two.Dark;}
                    inbox.Update(waiting?sample:work);
                    cards.Pinned=false;
                    motion.Open(t<2.12 || t>=6.12);motion.Tick(1.0/fps);
                    prefs.Advance(1.0/fps);
                    Twin(paint,sheet,pet,prefs,cards,motion,attention,1,t,1.0/fps,waiting);
                    Write(output.StandardInput.BaseStream,sheet);
                }
                Close(output,"TwoThemes");
            }
        }
        static void Follow(Painter animator)
        {
            const int w=442,h=478,fps=60,count=fps*6;
            var gaze=new Attention();
            folder=Path.GetFullPath("QA");
            using(var target=new Pixels(new Size(w,h)))
            using(var pet=new Pixels(new Size(348,406)))
            using(var sink=Start("Follow",w,h,fps))
            using(var pen=new Pen(Color.FromArgb(235,38,35,33),2.2f))
            {
                pen.LineJoin=LineJoin.Round;
                var cursor=new PointF[]{new PointF(0,0),new PointF(1,28),new PointF(8,21),new PointF(14,32),
                    new PointF(19,29),new PointF(13,18),new PointF(23,18)};
                var eye=new Point(w/2,209);
                for(int i=-50;i<count;i++){
                    double t=i/(double)fps;
                    double a=Math.PI*2*i/count;
                    double u=a+.215*Math.Sin(2*a);
                    float x=eye.X+(float)(184*Math.Sin(u)),y=eye.Y-(float)(174*Math.Cos(u));
                    gaze.Sample(new Point((int)x,(int)y),eye,1,Rectangle.Empty,t+2,1.0/fps,true,true);
                    var s=new Scene{Now=t,Time=t,Pose=Pose.Work};
                    gaze.Apply(ref s,true);
                    if(i<0)continue;
                    animator.Render(pet,s,1.81f);
                    Graphics g=target.G;
                    g.ResetTransform();g.Clear(Color.Transparent);
                    g.DrawImageUnscaled(pet.Image,(w-pet.Size.Width)/2,50);
                    g.SmoothingMode=SmoothingMode.AntiAlias;
                    g.TranslateTransform(x,y);g.RotateTransform(-14);
                    g.FillPolygon(Brushes.White,cursor);g.DrawPolygon(pen,cursor);
                    g.ResetTransform();
                    if(i==60)target.Image.Save("QA/Follow.png",ImageFormat.Png);
                    Write(sink.StandardInput.BaseStream,target);
                }
                Close(sink,"Follow");
            }
        }
        // Use the production rig for both views; the hood trim changes sides
        // anatomically and is not a horizontal flip in the player.
        static void TypeStudy(Painter p,bool left)
        {
            const int fps=60,count=444;
            string file=Path.GetFullPath(left?"QA/typing-left.webm":"QA/typing.webm");
            var opt=new ProcessStartInfo{FileName=encoder,UseShellExecute=false,RedirectStandardInput=true,CreateNoWindow=true};
            opt.Arguments="-v error -y -f rawvideo -pixel_format bgra -video_size 768x896 -framerate 60 -i pipe:0 -an "+
                "-vf crop=560:782:104:78 -pix_fmt yuva420p -c:v libvpx-vp9 -threads 4 -row-mt 1 -b:v 0 -crf 16 -cpu-used 4 -g 15 -auto-alt-ref 0 \""+file+"\"";
            using(var px=new Pixels(new Size(768,896)))
            using(var sink=Process.Start(opt)){
                var watch=new Attention();
                for(int i=0;i<count;i++){
                    double t=i/(double)fps;
                    var s=new Scene{Pose=Pose.Work,Time=t,Now=t};
                    for(int j=i==0?-45:0;j<=0;j++){
                        double at=t+j/(double)fps;
                        bool glance=at>6.08 && at<6.88;
                        var gaze=glance?new Point(15,-50):new Point(135,305);
                        watch.Sample(gaze,Point.Empty,1,Rectangle.Empty,at+5,1.0/fps,true,false);
                        if(!glance)watch.Focus=Interest.None;
                        watch.Apply(ref s,true);
                    }
                    s.Left=left;
                    if(left){s.GazeX=-s.GazeX;s.EyeX=-s.EyeX;}
                    p.Render(px,s,4);px.G.Flush();
                    Write(sink.StandardInput.BaseStream,px);
                }
                sink.StandardInput.Close();sink.WaitForExit();
                if(sink.ExitCode!=0)throw new Exception("typing QA");
                Console.WriteLine(Path.GetFileName(file)+" 444 frames, 7.4 s, 60 fps");
            }
        }
        [STAThread] static void Main(string[] args)
        {
            Win.Init();encoder=Path.GetFullPath(args[0]);folder=Path.GetFullPath("Preview");
            Directory.CreateDirectory(folder);
            using(var paint=new Painter())
            {
                if(args.Length>1 && args[1]=="comfort"){
                    State(paint,Pose.Wait,ComfortRig.WaitTime,30);
                    State(paint,Pose.Nap,ComfortRig.NapTime,30);return;
                }
                if(args.Length>1 && args[1]=="type-study"){TypeStudy(paint,false);TypeStudy(paint,true);return;}
                if(args.Length>1 && args[1]=="typing"){State(paint,Pose.Work,7.4,60);return;}
                if(args.Length>1 && args[1]=="inspect"){Demo(paint,false,60,true);return;}
                if(args.Length>1 && args[1]=="pair"){Pair(paint);return;}
                if(args.Length>1 && args[1]=="follow"){Follow(paint);return;}
                if(args.Length<2 || args[1]=="panels"){
                    Demo(paint,false,60,false);
                    Demo(paint,true,60,false);
                }
                if(args.Length<2 || args[1]=="poses"){
                    double[] lengths={3.52,2.24,2.24,1.65,1.4,3.52,5.6,7.4,3.15,3.45,4.6,4.7,2.2,1.68,8.0,2.56};
                    int[] rates={30,60,60,60,60,30,30,60,60,60,30,30,30,60,60,30};
                    for(int i=0;i<lengths.Length;i++)State(paint,(Pose)i,lengths[i],rates[i]);
                }
            }
        }
    }
}
