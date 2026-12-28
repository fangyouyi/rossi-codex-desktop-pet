using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;

namespace Rossi
{
    static class Studio
    {
        internal static WorkInfo Demo(int count)
        {
            var v=new WorkInfo { Online=true, Mode=count==1?ActionKind.Working:ActionKind.Waiting,Active=count==1?1:count-1,Waiting=count>1?1:0,Entries=new Entry[count] };
            string[] names={"改进洛茜的桌面交互","修复登录后白屏","首页深色模式回归测试","整理发布说明","导出高清素材","重构会话列表"};
            for(int i=0;i<count;i++)v.Entries[i]=new Entry{Id=i.ToString(),Order=i+1,Title=names[i%names.Length],Mode=count==1?ActionKind.Working:i==0?ActionKind.Waiting:i==1?ActionKind.Finished:i==2?ActionKind.Reviewing:ActionKind.Working,Changed=WorkTracker.Now-60000*i,Started=WorkTracker.Now-60000*i-136000,Changes=i==1?4:0,Commands=i==2?12:0,Step=i==3?"编辑文件":"",Preview=i==0?"保留现有快捷键，还是改成按住展开？":i==1?"已修复登录问题，12 项测试均已通过。":""};
            return v;
        }
        static void Cell(Painter paint,Graphics g,Pose pose,int x,int y,double t,int look,float size)
        {
            var save=g.Save();
            g.TranslateTransform(x,y);
            double angle=Math.PI*look/8;
            var scene=new Scene{Pose=pose,Time=t,Now=t,Direction=look,GazeX=(float)Math.Sin(angle),GazeY=-(float)Math.Cos(angle)};
            using(var frame=new Pixels(new Size((int)Math.Ceiling(Painter.W*size),(int)Math.Ceiling(Painter.H*size))))
            {
                paint.Render(frame,scene,size);frame.G.Flush();
                g.DrawImage(frame.Image,new Rectangle(0,0,frame.Size.Width,frame.Size.Height),0,0,frame.Size.Width,frame.Size.Height,GraphicsUnit.Pixel);
            }
            g.Restore(save);
        }
        static void Grid(Painter paint,string path,int what)
        {
            Pose[] tests={Pose.Rest,Pose.West,Pose.East,Pose.Wave,Pose.Jump,Pose.Sad,Pose.Wait,Pose.Work,Pose.Check,Pose.Nap,Pose.Tea,Pose.Snack,Pose.Pat,Pose.Carry,Pose.Done,Pose.Work};
            double[] times={.54,0,0,.38,.42,1,1,.18,.55,2,1.02,.3,.32,.21,1.36,3.3};
            using(var b=new Bitmap(192*4,224*4,PixelFormat.Format32bppPArgb))
            using(var g=Graphics.FromImage(b))
            {
                for(int i=0;i<16;i++){
                    Pose pose=what==0?tests[i]:what==1?Pose.Look:what==2?i>=8?Pose.West:Pose.East:what==3?i<4?Pose.Nap:i<8?Pose.Check:i<12?Pose.Tea:Pose.Wave:Pose.Work;
                    double time=what==0?times[i]:what==2?(i%8)*Painter.StepCycle/8:what==3?.54*(i%4):.1;
                    Cell(paint,g,pose,192*(i%4),224*(i/4),time,i,1);
                }
                b.Save(path,ImageFormat.Png);
            }
        }
        internal static void Panel(Painter paint,string path,bool dark,bool open,int count,bool active=false)
        {
            var prefs=new Prefs{Dark=dark};
            var clock=new ClockState(prefs);
            var data=new Inbox();
            var sample=Demo(count);
            if(active){
                sample.Mode=ActionKind.Working;sample.Active=count;sample.Waiting=0;
                foreach(var e in sample.Entries)e.Mode=ActionKind.Working;
            }
            data.Update(sample);
            using(var glass=new Glass(prefs,data,clock))
            using(var b=new Bitmap(720,open?980:640,PixelFormat.Format32bppPArgb))
            using(var g=Graphics.FromImage(b))
            {
                float width=open?Glass.ExpandedW:glass.Width;
                float height=open?glass.FullHeight:glass.ClosedHeight;
                if(open||glass.ShowClosed){
                    g.TranslateTransform((b.Width-width*2)/2-Glass.Pad*2,0);
                    glass.Paint(g,width,height,open?1:0,2,0,-1,false,.5f);
                }
                Cell(paint,g,count==1 || active?Pose.Work:Pose.Wait,148,(int)(height*2+36),.64,0,2.2f);
                b.Save(path,ImageFormat.Png);
            }
        }
        internal static void Settings(Painter artist,string path,int tab,bool dark,bool large)
        {
            var p=new Prefs{Dark=dark,Size=164};
            var inbox=new Inbox();
            inbox.Update(Demo(3));
            var c=new ClockState(p);
            using(var ui=new SettingsView(p,inbox,c,artist))
            using(var b=new Bitmap(large?764:382,large?1100:550,PixelFormat.Format32bppPArgb))
            using(var g=Graphics.FromImage(b))
            {
                ui.SetTab(tab,true);
                ui.Paint(g,large?2:1,false);
                b.Save(path,ImageFormat.Png);
            }
        }
        [STAThread] static void Main(string[] args)
        {
            Win.Init();
            using(var painter=new Painter())
            {
                System.IO.Directory.CreateDirectory("Preview");
                for(int tab=0;tab<3;tab++){
                    Settings(painter,"Preview/mist-"+tab+".png",tab,false,true);
                    Settings(painter,"Preview/ink-"+tab+".png",tab,true,true);
                    Settings(painter,"QA/settings-"+tab+".png",tab,tab==1,false);
                    Settings(painter,"QA/large-"+tab+".png",tab,tab==0,true);
                }
                if(args.Length>0)return;
                Grid(painter,"QA/poses.png",0);Grid(painter,"QA/look.png",1);
                Grid(painter,"QA/steps.png",2);Grid(painter,"QA/interactions.png",3);
                Panel(painter,"QA/panel-white.png",false,true,4);
                Panel(painter,"QA/panel-black.png",true,true,3);
                Panel(painter,"QA/compact-white.png",false,false,1);
                Panel(painter,"QA/compact-black.png",true,false,4);
                Panel(painter,"QA/activity.png",true,false,3,true);
            }
        }
    }
}
