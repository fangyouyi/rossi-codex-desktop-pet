using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Web.Script.Serialization;
namespace Rossi
{
    static class Audit
    {
        static int checks,bad;
        static void Check(bool ok,string label)
        {checks++;if(!ok){Console.WriteLine("FAIL "+label);bad++;}}
        static void Springs()
        {
            var a=new Motion();var b=new Motion();
            a.Open(true);b.Open(true);
            double max=0,maxDiff=0,maxTailDiff=0;
            double[] key={0,.066,.133,.20,.267,.333,.40,.467,.533};
            for(int i=1;i<35;i++)
            {
                a.Tick(1.0/30);b.Tick(1.0/60);b.Tick(1.0/60);
                max=Math.Max(max,a.Span);
                maxDiff=Math.Max(maxDiff,Math.Abs(a.Span-b.Span));
                maxTailDiff=Math.Max(maxTailDiff,Math.Abs(a.Last.Value-b.Last.Value));
                if(i%2==0 && i<=16)Console.WriteLine("  {0:0} ms   width={1:F4}  middle={2:F4}  last={3:F4}",1000*i/30.0,a.Span,a.Follow.Value,a.Last.Value);
            }
            Check(max>1.001 && max<1.02,"subtle overshoot");
            Check(maxDiff<.002 && maxTailDiff<.002,"30 / 60 Hz parity");
            Check(!a.PanelMoving && !b.PanelMoving,"springs sleep after convergence");
            a.Open(false);a.Tick(.078);
            double v=a.Width.Velocity,x=a.Width.Value;
            a.Open(true);
            Check(a.Width.Velocity==v && a.Width.Value==x && v<0,"position and velocity preserved");
            a.Tick(.002);Check(a.Width.Value<x,"continuous movement after reversal");
            for(int i=0;i<10000;i++)
            {
                if(i%7==0)a.Open(!a.Opening);
                a.Tick(i%9==0?.050:1.0/60);
                if(Double.IsNaN(a.Width.Value) || a.Width.Value<-.05 || a.Width.Value>1.05){Check(false,"unstable spring");break;}
            }
            a.Open(false);a.Tick(3);Check(!a.PanelMoving && a.Span==0,"recover from long suspend");
            a.Position(new Point(120,120));var box=new Rectangle(50,50,120,120);
            a.Release(new Point(120,120),1900,-1200,box);
            var result=new Point();
            for(int i=0;i<240;i++)result=a.Advance(.016,box);
            Check(result.X>120 && result.X<148 && result.Y<120 && !a.X.Moving && !a.Y.Moving,"drag momentum limited");
            a.Release(new Point(51,51),-8000,-9100,box);
            for(int i=0;i<120;i++)result=a.Advance(.016,box);
            Check(result==new Point(50,50),"drag never leaves screen");
            Console.WriteLine("  max-width={0:F4} max-rate-difference={1:E3} last-card-difference={2:E3}",max,maxDiff,maxTailDiff);
        }
        static void InboxAndTimer()
        {
            var prefs=new Prefs();
            var data=new Inbox();
            var now=WorkTracker.Now;
            var rows=new WorkInfo{Online=true,Mode=ActionKind.Waiting,Active=3,Waiting=1,Entries=new[]{
                new Entry{Id="00",Mode=ActionKind.Working,Changed=now,Title="title"},
                new Entry{Id="01",Mode=ActionKind.Waiting,Changed=now},
                new Entry{Id="02",Mode=ActionKind.Failed,Changed=now},
                new Entry{Id="03",Mode=ActionKind.Finished,Changed=now},
                new Entry{Id="04",Mode=ActionKind.Reviewing,Changed=now}}};
            data.Update(rows);
            Check(data.Rows.Count==5 && data.Fresh==1 && data.Errors==1 && data.Rows[0].Mode==ActionKind.Waiting && data.Rows[1].Mode==ActionKind.Failed,"sorted priorities");
            data.Read(rows.Entries[3]);data.Update(rows);
            Check(data.Fresh==0 && data.Errors==1 && data.Rows.Count==4,"ack retained");
            rows.Entries[3].Changed++;
            data.Update(rows);Check(data.Fresh==1,"next reply in same chat");
            data.Clear();Check(data.Rows.Count==3 && !data.HasNotice,"do not dismiss active jobs");
            Check(Inbox.ShortName(rows.Entries[0],false)!="title","private display");
            var id=Guid.NewGuid().ToString("D");
            Check(Inbox.OpenTarget(new Entry{Id=id})=="codex://threads/"+id,"chat link structure");
            Check(Inbox.OpenTarget(new Entry{Id=id+"?q=x"})==null && Inbox.OpenTarget(new Entry{Id="file:///x"})==null,"reject invalid links");
            var timer=new ClockState(prefs);timer.Begin(25);
            Check(timer.Remain==1500 && !timer.Breaking,"focus clock");
            Check(timer.Check(prefs.FocusUntil+1) && !timer.Active && timer.Notice=="专注完成","timer fires once");
            Check(!timer.Check(WorkTracker.Now+5000),"no repeated nudge");
            timer.Begin(5,TimerKind.Break);Check(timer.Breaking && timer.Active,"break clock");
            timer.Cancel();Check(!timer.Active,"cancel");
            var compact=new Inbox();
            using(var sample=new Glass(prefs,compact,timer))
            {
                compact.Update(new WorkInfo{Online=true,Active=1,Mode=ActionKind.Working,Entries=new[]{rows.Entries[0]}});
                Check(sample.Solo && sample.ShowClosed && sample.Hint && sample.Width==40 && sample.ClosedHeight==24,"quiet waveform without a title");
                compact.Update(new WorkInfo{Online=true,Mode=ActionKind.Finished,Entries=new[]{rows.Entries[3]}});
                Check(sample.Solo && sample.Head=="新回复" && compact.Fresh==1,"single reply with badge");
                compact.Update(rows);
                Check(!sample.Solo && sample.Width>=158 && sample.ShowRows==5 && sample.MaxScroll==0,"all five chats at a glance");
                timer.Begin(25);
                Check(!sample.Solo && sample.Width>170,"timer does not collide with status");
                timer.Cancel();
            }
            using(var glass=new Glass(prefs,data,timer))
            {
                Check(glass.Hit(41,28,0)==0 && glass.Hit(43,65,0)==-1 && glass.Hit(121,94,0)==1,"glass hit regions");
                for(int n=0;n<3;n++){
                    var r=glass.Sheet(n,Glass.ExpandedW,glass.FullHeight,1);
                    Check(r.Left>=0 && r.Right<=Glass.ExpandedW && r.Bottom<=glass.FullHeight,"window containment");
                }
                foreach(var dark in new[]{true,false})
                using(var target=new Pixels(new Size(720,550)))
                {
                    prefs.Dark=dark;glass.Paint(target.G,Glass.ExpandedW,glass.FullHeight,1,2,0,-1,true,0);
                    Check(target.Image.GetPixel(300,159).A==0 && target.Image.GetPixel(300,279).A==0,"clear gap");
                    var color=target.Image.GetPixel(370,73);
                    Check(color.A>=151 && color.A<=188 && Math.Abs(color.R-color.B)<2 && Math.Abs(color.R-color.G)<2,"neutral translucent glass");
                }
            }
        }
        static void Visual(Painter painter,int q)
        {
            using(var buf=new Pixels(new Size(Painter.W*q,Painter.H*q)))
            {
                int w=buf.Size.Width,h=buf.Size.Height;
                int[] pixels=new int[w*h];
                int sumFrames=0;
                foreach(Pose pose in Enum.GetValues(typeof(Pose)))
                {
                    int x0=w,x1=0,y0=h,y1=0,peak=0,minCount=int.MaxValue,bright=0,count=0,topEmpty=0;
                    int steps=pose==Pose.Look?16:pose==Pose.Carry?60:pose==Pose.Jump?59:pose==Pose.Wait?168:pose==Pose.Done?200:148;
                    for(int i=0;i<steps;i++)
                    {
                        double t=pose==Pose.Look?i*.5:i/(pose==Pose.Jump?60.0:pose==Pose.Done?60:30);
                        double a=i*Math.PI/8;
                        var s=new Scene{Time=t,Now=t+.32,Pose=pose,Direction=i%16,GazeX=(float)Math.Sin(a),GazeY=-(float)Math.Cos(a)};
                        if(pose==Pose.Carry)s.Lean=(float)(7*Math.Sin(a));
                        painter.Render(buf,s,q);buf.G.Flush();Marshal.Copy(buf.Data,pixels,0,pixels.Length);
                        int left=w,right=0,top=h,bot=0,coverage=0;
                        for(int j=0;j<pixels.Length;j++)
                        {
                            int argb=pixels[j];if(argb==0)continue;
                            uint rgba=(uint)argb;
                            uint alpha=rgba>>24;
                            if((rgba&255)>alpha || (rgba>>8&255)>alpha || (rgba>>16&255)>alpha)bright++;
                            if(alpha<16)continue;
                            int y=j/w,x=j-y*w;
                            if(x<left)left=x;if(x>right)right=x;if(y<top)top=y;if(y>bot)bot=y;coverage++;
                        }
                        if(left<=0 || right>=w-1 || top<=0 || bot>=h-1)topEmpty++;
                        peak=Math.Max(peak,coverage);minCount=Math.Min(minCount,coverage);
                        x0=Math.Min(left,x0);x1=Math.Max(right,x1);y0=Math.Min(top,y0);y1=Math.Max(bot,y1);
                        count++;
                    }
                    sumFrames+=count;
                    Check(topEmpty==0,pose+" trim");
                    Check(minCount>6500*q*q && minCount>.75*peak,pose+" coverage");
                    Check(bright==0,pose+" premultiplied");
                    Console.WriteLine("{0,-8} {1,3} frames   bounds [{2,3} {3,3}] to [{4,3} {5,3}]  coverage={6,5}..{7,-5}  clipped={8} invalid={9}",pose,count,x0,y0,x1,y1,minCount,peak,topEmpty,bright);
                }
                Console.WriteLine("Rendered "+sumFrames+" frames at "+q+"x");
            }
        }
        [STAThread] static int Main(string[] args)
        {
            Win.Init();
            Springs();InboxAndTimer();
            using(var p=new Painter()) {Visual(p,1);Visual(p,2);}
            Console.WriteLine("Tests "+checks+". Failures "+bad+".");
            return bad>0?1:0;
        }
    }
}
