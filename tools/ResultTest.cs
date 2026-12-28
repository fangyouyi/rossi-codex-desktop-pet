using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace Rossi
{
    internal static class ResultTest
    {
        static int checks,failures;
        static void Check(bool ok,string title){
            Console.WriteLine((ok?"PASS ":"FAIL ")+title);checks++;if(!ok)failures++;
        }
        static Entry Row(string id,ActionKind mode,long changed){
            return new Entry{Id=id,Title="测试 "+id,Mode=mode,Changed=changed};
        }
        [STAThread] static int Main(){
            Win.Init();Application.EnableVisualStyles();
            var screen=SystemInformation.VirtualScreen;
            var area=new Rectangle(screen.Left-5000,screen.Top-700,3840,2080);
            var foot=new Point(area.Right-220,area.Bottom-40);
            var p=new Prefs{Top=false,Dark=true};
            var box=new Inbox();
            var timer=new ClockState(p);
            var old=Row("old",ActionKind.Finished,50);
            var past=Row("past",ActionKind.Stopped,30);
            var working=Row("working",ActionKind.Working,60);
            var waiting=Row("ask",ActionKind.Waiting,70);
            var a=Row("a",ActionKind.Finished,80);
            var b=Row("b",ActionKind.Failed,90);
            var c=Row("c",ActionKind.Finished,100);
            box.Update(new WorkInfo{Entries=new[]{old,working,waiting},Recent=new[]{past}});
            Check(box.Results.Count==0,"old results never prime an alert");
            using(var ui=new Island(box,p,timer,new Motion(),()=>{},()=>{},()=>{})){
                double now=40;
                var previous=Win.GetForegroundWindow();
                bool video=false,suppress=false,full=true;
                Action<int> step=frames=>{
                    for(int i=0;i<frames;i++){
                        if(ui.CoveredResult(now,full,video,suppress))
                            ui.Update(now,.016,Point.Empty,area,foot,0,2,false,false);
                        now+=.016;Application.DoEvents();
                    }
                };
                ui.Apply(false);
                step(8);
                Check(!ui.Face.Visible,"no idle card or active work over a maximized page");
                box.Update(new WorkInfo{Successes=1,Entries=new[]{old,working,a,waiting},Recent=new[]{past,a}});
                ui.Arrived(now);timer.Note("计时提示",60);step(48);
                Check(ui.Face.Visible && ui.VisibleRows==1 && box.Results.Count==1 && box.Results[0].Id=="a","only the new result is displayed");
                Check(ui.Face.TopMost && !p.Top,"temporary alert above browser without changing preference");
                Check(!screen.IntersectsWith(ui.Face.ActualBounds) && area.Contains(ui.Face.ActualBounds),"real passive card is entirely offscreen in test");
                Check((Win.GetWindowLong(ui.Face.Handle,-20)&Win.WS_EX_NOACTIVATE)!=0 && previous!=ui.Face.Handle,"alert never activates its window");
                Func<int,int,Point> at=(x,y)=>new Point(ui.Face.ActualBounds.Left+(x+Glass.Pad)*2,ui.Face.ActualBounds.Top+(y+Glass.Pad+4)*2);
                Check(ui.Item(at(245,44))==Glass.ClearRow && ui.Item(at(230,19))!=Glass.Pin,"timer and pin cannot take over the alert");
                box.Update(new WorkInfo{Successes=1,Failures=1,Entries=new[]{old,working,a,b,waiting}});
                ui.Arrived(now);step(32);
                Check(ui.VisibleRows==2 && box.Results[0].Id=="b","burst includes both fresh results, newest first");
                var hit=at(245,44);ui.Press(hit);ui.Release(hit);step(25);
                Check(ui.VisibleRows==1 && box.Results[0].Id=="a" && box.Errors==0,"acknowledgement removes just the selected result");
                now+=8;step(40);
                Check(!ui.Face.Visible && !ui.Face.TopMost && box.Results.Count==0 && box.Fresh==2,"timeout hides overlay and keeps unread");
                step(10);Check(!ui.Presenting,"no replay on subsequent ticks");
                video=true;
                box.Update(new WorkInfo{Successes=2,Failures=1,Entries=new[]{old,working,a,b,c,waiting}});
                ui.Arrived(now);step(8);now+=3600;step(4);
                Check(!ui.Presenting && box.Results.Count==1,"fullscreen playback defers even beyond normal alert expiry");
                video=false;step(44);
                Check(ui.Presenting && ui.VisibleRows==1 && box.Results[0].Id=="c","exit playback into maximized window reveals once");
                video=true;step(1);
                Check(!ui.Face.Visible,"switching to video immediately hides an existing popup");
                video=false;step(5);
                Check(!ui.Presenting,"finished popup is not repeated");
                video=true;
                var d=Row("d",ActionKind.Finished,110);
                box.Update(new WorkInfo{Successes=3,Failures=1,Entries=new[]{a,b,c,d}});
                ui.Arrived(now);step(2);box.Read(d);step(1);video=false;step(3);
                Check(!ui.Face.Visible && box.Results.Count==0,"a deferred but already read chat cannot return");
                box.Update(new WorkInfo{Successes=4,Failures=1,Entries=new[]{a,b,c,Row("d",ActionKind.Finished,120)}});
                ui.Arrived(now);step(30);
                Check(ui.Presenting && box.Results.Count==1,"next completion of the same chat alerts");
                var close=at(263,18);ui.Press(close);ui.Release(close);step(2);
                Check(!ui.Presenting && box.Fresh>0,"close hides without marking read");
                suppress=true;
                box.Update(new WorkInfo{Successes=5,Failures=1,Entries=new[]{Row("x",ActionKind.Finished,130)}});
                ui.Arrived(now);step(2);suppress=false;step(8);
                Check(!ui.Face.Visible && box.Results.Count==0,"lock or explicit hide cancels transient playback");
                for(int i=0;i<3;i++){
                    p.ActivityDisplay=i==0?2:0;p.RevealResults=i!=1;p.Island=i!=2;
                    box.Update(new WorkInfo{Successes=6+i,Failures=1,Entries=new[]{Row("y",ActionKind.Finished,140+i)}});
                    ui.Arrived(now);step(2);
                    Check(!ui.Presenting && box.Results.Count==0,"opt-out "+i);
                }
                p.Island=p.RevealResults=true;
                video=true;
                var z=Row("z",ActionKind.Finished,150);
                box.Update(new WorkInfo{Successes=9,Failures=1,Entries=new[]{z}});
                ui.Arrived(now);step(2);now+=540;step(1);
                video=full=false;step(1);
                for(int i=0;i<45;i++){ui.Update(now,.016,Point.Empty,area,foot,300,2,false,false);now+=.016;}
                Check(ui.Presenting && ui.Open && box.Results.Count==0,"exit video directly to desktop announces via normal island");
                Check(ui.Errors==0 && Win.GetForegroundWindow()!=ui.Face.Handle,"no native errors or focus theft");
            }
            var folder=Path.GetFullPath("build/Notice-"+Guid.NewGuid().ToString("N").Substring(0,8));
            Directory.CreateDirectory(folder);
            using(var app=new Host(Path.Combine(folder,"preferences.json"),Path.Combine(folder,"sessions"),true)){
                app.CheckResultFlow(Check);
            }
            Console.WriteLine("Checks={0} failures={1}",checks,failures);
            return failures==0?0:1;
        }
    }

    internal sealed partial class Host
    {
        // The real host loop runs outside the desktop. Only the foreground
        // classification and event snapshot are synthetic.
        internal void CheckResultFlow(Action<bool,string> check){
            Action<bool,bool> frame=(covered,video)=>{
                nextCoverage=nextInspect=Now+10;
                full=covered;fullscreenVideo=video;
                Tick();
            };
            var tracker=new WorkTracker();
            Action<string> finish=id=>{
                tracker.Accept(id,"end",id,WorkTracker.Now,false);
                inbox.Update(tracker.Snapshot(true));panel.Arrived(Now);
            };
            frame(false,false);
            check(pet.Visible && !paused,"host starts showing the pet");
            panel.Pin(true);frame(true,false);
            check(!pet.Visible && !panel.Presenting && paused,"host suspends both surfaces while covered");
            finish("one");frame(true,false);
            check(!pet.Visible && panel.Presenting && panel.ShowingResult && libraryPaused,"host only wakes the result card");
            frame(true,true);
            check(!pet.Visible && !panel.Presenting,"video shuts the result surface");
            finish("two");frame(true,true);
            check(!panel.Presenting && inbox.Results.Count==1,"second result waits during playback");
            frame(true,false);
            check(panel.Presenting && panel.VisibleRows==1 && !pet.Visible,"maximized after playback shows just second result");
            frame(false,false);
            check(!panel.ShowingResult && panel.Held && pet.Visible && !paused,"original pin returns after avoidance");
            locked=true;finish("three");frame(true,false);
            check(!pet.Visible && !panel.Presenting && inbox.Results.Count==0 && inbox.HasNotice,"lock while covered hides all and keeps unread");
            locked=false;frame(true,false);
            check(!panel.Presenting && !pet.Visible && recoveries==0,"unlock avoids replay and host has no recoveries");
        }
    }
}
