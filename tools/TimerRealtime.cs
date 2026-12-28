using System;
using System.IO;
using System.Windows.Forms;

namespace Rossi
{
    // Exercise the ordinary Host tick, persistence and reminders in an
    // off-screen application. No clock overrides or shortened deadlines.
    internal static class TimerRealtime
    {
        internal static bool Passed;
        [STAThread]static int Main(){
            Win.Init();Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
            string path=Path.GetFullPath("build/RealTime-"+DeskBook.Id().Substring(0,8));
            Directory.CreateDirectory(path);
            string file=Path.Combine(path,"prefs.json");
            var p=new Prefs{Fullscreen=false,StandMinutes=0,WatchCodex=false,Eco=true,AutoNap=false};
            if(!p.Save(file))return 1;
            using(var host=new Host(file,Path.Combine(path,"absent"),true))Application.Run(host);
            var final=Prefs.Read(file);
            Passed=Passed && final.AutoCycle && final.CompletedFocus==0 && final.FocusUntil==0 && final.FocusPausedMs==0;
            Console.WriteLine(Passed?"PASS full real-time cycle, saved transitions and clean stop":"FAIL real-time clock");
            return Passed?0:1;
        }
    }
    internal sealed partial class Host
    {
        int interval=-1;
        double began,previous;
        bool verified;
        readonly TimerKind[] order={TimerKind.Focus,TimerKind.Break,TimerKind.Focus,TimerKind.LongBreak,TimerKind.Focus};
        readonly int[] counts={0,1,1,2,0};
        partial void TestHooks(double now){
            if(interval==-1){
                interval=0;began=previous=now;
                timer.Apply(new TimerPlan(1,1,1,2,true));
                Begin(1);
                Console.WriteLine("t=0.000 phase=Focus duration=60s, long break every two focuses");
                return;
            }
            if(now-began>260 || !timer.Active || timer.Paused || faults!=0 || recoveries!=0){
                Console.WriteLine("FAIL timeout, pause or unexpected host state");ExitThread();return;
            }
            if(order[interval]!=timer.Kind){
                double delta=now-previous;
                interval++;
                Console.WriteLine("t={0:F3} phase={1} elapsed={2:F3} completed={3} alerts={4}",
                    now-began,timer.Kind,delta,prefs.CompletedFocus,focusAlerts);
                if(!verified || interval>=order.Length || order[interval]!=timer.Kind || counts[interval]!=prefs.CompletedFocus ||
                   timer.Remain!=60 || delta<59.80 || delta>61.00 || focusAlerts!=interval){
                    Console.WriteLine("FAIL transition or timing");ExitThread();return;
                }
                previous=now;verified=false;
            }
            if(!verified && now-previous>1.2){
                var saved=Prefs.Read(saveTo);
                var loaded=new ClockState(saved);
                verified=loaded.Kind==timer.Kind && loaded.Active && !loaded.Paused && saved.FocusUntil==prefs.FocusUntil &&
                    saved.CompletedFocus==counts[interval] && saved.AutoCycle && saved.LongBreakEvery==2;
                if(!verified){Console.WriteLine("FAIL durable phase "+interval);ExitThread();return;}
                if(interval==order.Length-1){
                    TimerRealtime.Passed=pet.Errors+panel.Errors==0;
                    StopTimer();ExitThread();
                }
            }
        }
    }
}
