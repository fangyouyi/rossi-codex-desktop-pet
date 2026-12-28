using System;
using System.Drawing;
using System.Diagnostics;
using System.IO;
using System.Collections.Generic;
using System.Drawing.Imaging;
using System.Windows.Forms;
using System.Threading;

namespace Rossi
{
    // Desktop burn-in harness. Uses the same layered windows and memory surfaces
    // on a test position outside the virtual desktop. No synthetic chat is sent.
    static class StateStress
    {
        static int bad,total;
        static void Check(bool value,string what){total++;if(!value){bad++;Console.WriteLine("FAIL "+what);}}
        [STAThread] static int Main(string[] args)
        {
            Win.Init();Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
            int seconds=args.Length>0?Int32.Parse(args[0]):150;
            var prefs=new Prefs{Titles=false,ShowIdle=true};
            var counts=new Inbox();var timers=new ClockState(prefs);var movement=new Motion();
            var proc=Process.GetCurrentProcess();
            int prevHandles=0,prevGdi=0,highGdi=0,highHandles=0,lowGdi=100000;
            int rounds=0,frames=0,groups=0;
            long peak=0,initial=0;
            string root=Path.GetFullPath("build/Stress-"+DeskBook.Id().Substring(0,8));
            string day=Path.Combine(root,DateTime.Today.ToString("yyyy/MM/dd",System.Globalization.CultureInfo.InvariantCulture));
            Directory.CreateDirectory(day);
            File.WriteAllText(Path.Combine(day,"rollout-stress.jsonl"),"{\"type\":\"session_meta\",\"payload\":{\"source\":\"example\"}}\n");
            using(var meter=new SessionMonitor(root,""){ShowTitles=false,ShowPreviews=false})
            using(var artist=new Painter())
            using(var menu=new SettingsFlyout(prefs,counts,timers,artist,()=>{},(k,v)=>{},true))
            using(var companion=new Layer())
            using(var ui=new Island(counts,prefs,timers,movement,()=>{},()=>{},()=>{}))
            {
                meter.Start();
                var bounds=SystemInformation.VirtualScreen;
                var safe=new Rectangle(bounds.Left-4500,bounds.Top-2700,3000,1700);
                var anchor=new Point(safe.X+950,safe.Y+1200);
                var snapshot=new WorkInfo{Online=true,Mode=ActionKind.Working,Active=29,Waiting=1,Entries=new Entry[30]};
                for(int j=0;j<snapshot.Entries.Length;j++)snapshot.Entries[j]=new Entry{Id=j.ToString(),Order=j+1,Mode=j==0?ActionKind.Waiting:j==1?ActionKind.Finished:ActionKind.Working,Changed=WorkTracker.Now-j};
                counts.Update(snapshot);ui.Apply(false);
                var t=Stopwatch.StartNew();
                double last=0,next=0,notice=1,flip=.16;
                while(t.Elapsed.TotalSeconds<seconds)
                {
                    double now=t.Elapsed.TotalSeconds,dt=now-last;last=now;
                    if(now>flip)
                    {
                        rounds++;
                        if(rounds%10==0){menu.Show(safe,anchor,395,1.5f,false,false,false);}
                        if(rounds%10==1 || rounds%10==2 || rounds%10==3){
                            menu.View.SetTab(rounds%10-1,false);menu.View.Option=(rounds/10)%SettingsView.Choices;menu.Dirty=true;
                        }
                        if(rounds%10==4)menu.Dismiss();
                        ui.Pin(!ui.Held);
                        if(ui.Held)ui.Wheel(rounds%4==1?-720:360);
                        if(rounds%9==0){prefs.Dark=!prefs.Dark;ui.Apply(false);}
                        if(rounds%12==0)ui.Reset();
                        if(rounds%8==0){prefs.Eco=!prefs.Eco;ui.Apply(false);}
                        // Mix timer overlays into light/dark, economy, DPI,
                        // pinning and menu churn. Each tenth step returns idle.
                        int phase=rounds%10;
                        if(phase==1){timers.Apply(new TimerPlan(180,5,15,2,true));timers.Begin(180);}
                        if(phase==2 || phase==3)timers.PauseOrResume();
                        if(phase==4 || phase==6 || phase==7){
                            prefs.FocusUntil=WorkTracker.Now;
                            timers.Check(prefs.FocusUntil);
                        }
                        if(phase==5)timers.SkipBreak();
                        if(phase==6 && timers.Kind==TimerKind.LongBreak && prefs.CompletedFocus==2)groups++;
                        if(phase==8)timers.Cancel();
                        ui.Dirty=menu.Dirty=true;
                        flip+=rounds%5==0?.095:.56;
                    }
                    if(menu.Showing)menu.Update(dt);
                    int id=(int)(now*1.83)%16;
                    float scale=1.5f+(int)(now/6)%2*.5f;
                    var g=companion.Clear(new Size((int)(Painter.W*scale),(int)(Painter.H*scale)));
                    var scene=new Scene{Pose=(Pose)id,Time=now%2.4,Now=now,Direction=frames%16,
                        Continuous=true,EyeX=(float)Math.Cos(now*3.65),EyeY=(float)Math.Sin(now*3.65),Attending=frames%14!=0,Left=(rounds%2)!=0,Glance=rounds%5==0,
                        GazeX=(float)Math.Cos(now*3.5),GazeY=(float)Math.Sin(now*3.5)};
                    artist.Render(companion.Surface,scene,scale);
                    companion.Present(new Point(anchor.X-200,anchor.Y-395),255);
                    ui.Update(now,dt,Point.Empty,safe,anchor,395,scale,false,false);
                    Application.DoEvents();frames++;
                    if(now>notice)
                    {
                        proc.Refresh();
                        int gdi=Win.GetGuiResources(proc.Handle,0),h=proc.HandleCount;
                        if(initial==0 && now>10){initial=proc.PrivateMemorySize64;prevGdi=gdi;prevHandles=h;}
                        highHandles=Math.Max(highHandles,h);highGdi=Math.Max(highGdi,gdi);lowGdi=Math.Min(lowGdi,gdi);
                        peak=Math.Max(peak,proc.PrivateMemorySize64);
                        Console.WriteLine("t={0:F1} frames={1} changes={2} gdi={3} handles={4} private_mib={5:F1} active={6} log_errors={7} window_errors={8}",
                            now,frames,rounds,gdi,h,proc.PrivateMemorySize64/1048576f,meter.Current.Active,meter.ParseErrors,ui.Errors+companion.Errors+menu.Face.Errors);
                        notice+=10;
                    }
                    next+=1.0/60;
                    var ms=(int)((next-t.Elapsed.TotalSeconds)*1000);
                    if(ms>0)Thread.Sleep(ms);else if(ms<-17)next=t.Elapsed.TotalSeconds;
                }
                GC.Collect();GC.WaitForPendingFinalizers();GC.Collect();proc.Refresh();
                Check(meter.Current.Online && meter.RootFiles==1,"isolated session fixture");
                Check(groups==(rounds+4)/10,"short breaks skipped and long breaks earned under load");
                Console.WriteLine("Completed simulated timer groups="+groups);
                Check(meter.ParseErrors==0 && ui.Errors+companion.Errors+menu.Face.Errors==0,"window and decoding");
                Check(frames>seconds*38,"render loop progress");
                Check(highGdi-lowGdi<55 && highGdi<150,"stable GDI");
                Check(highHandles<prevHandles+112 && highHandles<700,"stable process handles");
                Check(proc.PrivateMemorySize64<initial+40*1048576L,"bounded memory");
                Check(rounds>seconds*1.6,"continuous open/reverse");
                Console.WriteLine("first_gdi={0} max_gdi={1} final_gdi={2} max_handles={3} peak_private_mib={4:F1} final_private_mib={5:F1}",
                    prevGdi,highGdi,Win.GetGuiResources(proc.Handle,0),highHandles,peak/1048576f,proc.PrivateMemorySize64/1048576f);
                Console.WriteLine("Frames {0}. State changes {1}. Checks {2}. Failures {3}.",frames,rounds,total,bad);
            }
            return bad>0?1:0;
        }
    }
}
