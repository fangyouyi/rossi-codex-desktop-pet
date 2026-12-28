using System;
using System.IO;

namespace Rossi
{
    internal static class CycleTest
    {
        static int checks,failed;
        static void Check(bool ok,string name){
            checks++;
            if(!ok){failed++;Console.WriteLine("FAIL "+name);}
        }
        static void Every(int count){
            long now=WorkTracker.Now;
            var p=new Prefs{StandMinutes=0};
            var c=new ClockState(p,()=>now);
            c.Apply(new TimerPlan(1,2,3,count,true));
            c.Begin(1);
            for(int round=1;round<=count*3;round++){
                bool isLong=round%count==0;
                string title="every "+count+", round "+round;
                Check(c.Kind==TimerKind.Focus && c.Text=="01:00" && p.CompletedFocus==(round-1)%count,title+" focus");
                Check(!c.SkipBreak() && !c.Check(now+59999),title+" cannot skip or finish early");
                now+=60000;
                Check(c.Check(now) && !c.Check(now) && c.Active && c.Breaking && !c.Paused,title+" advances once");
                Check(c.Kind==(isLong?TimerKind.LongBreak:TimerKind.Break) && c.Text==(isLong?"03:00":"02:00") &&
                      p.CompletedFocus==(round-1)%count+1,title+" right break and count");
                now+=isLong?180000:120000;
                Check(c.Check(now) && !c.Breaking && p.FocusUntil==now+60000,title+" returns to focus");
            }
            c.Cancel();
            Check(!c.Active && p.CompletedFocus==0 && p.AutoCycle && !c.Check(now+1000000),"cancel ends cycle, retains preference");
        }
        static void PauseAndRestore(string path){
            long now=WorkTracker.Now;
            var p=new Prefs{StandMinutes=0};
            var c=new ClockState(p,()=>now);
            c.Apply(new TimerPlan(7,2,18,2,true));
            c.Begin(7);
            now+=420000;c.Check(now);now+=20000;c.PauseOrResume();
            Check(c.Paused && c.Text=="01:40" && p.Save(path),"save paused auto break");
            p=Prefs.Read(path);c=new ClockState(p,()=>now);
            now+=9500000;
            Check(c.Paused && p.CompletedFocus==1 && c.Kind==TimerKind.Break && !c.Check(now) && c.Text=="01:40","paused break stays frozen through restart");
            c.PauseOrResume();now+=100000;
            Check(c.Check(now) && !c.Breaking && p.CompletedFocus==1,"second focus after pause");
            c.Apply(new TimerPlan(9,3,25,2,true));
            Check(c.Text=="07:00" && p.TimerLength==7 && p.CompletedFocus==1,"updating defaults does not restart the cycle");
            now+=420000;c.Check(now);
            Check(c.Kind==TimerKind.LongBreak && c.Text=="25:00" && p.CompletedFocus==2,"new long break applies at transition");
            now+=60000;c.PauseOrResume();
            Check(p.Save(path),"save a long break");
            p=Prefs.Read(path);c=new ClockState(p,()=>now);
            Check(c.Paused && c.Kind==TimerKind.LongBreak && c.Text=="24:00" && p.CompletedFocus==2,"paused long break survives restart");
            Check(c.SkipBreak() && !c.Paused && !c.Breaking && c.Text=="09:00" && p.CompletedFocus==0,"skip long break resets group");
            now+=540000;c.Check(now);
            Check(c.SkipBreak() && c.Kind==TimerKind.Focus && p.CompletedFocus==1,"skip short break retains round count");
            c.Apply(new TimerPlan(5,1,10,4,false));
            now+=540000;
            Check(c.Check(now) && !c.Active && p.CompletedFocus==0 && c.Notice=="专注完成","turning automation off finishes the current session");
            c.Begin(10,TimerKind.LongBreak);
            Check(c.Kind==TimerKind.LongBreak && c.Text=="10:00" && !c.SkipBreak(),"long break also works manually");
            now+=600000;
            Check(c.Check(now) && !c.Active && c.Notice=="长休息结束","manual long break does not start a focus");
            c.Begin(5);
            c.Apply(new TimerPlan(17,2,15,1,true));
            now+=300000;
            Check(c.Check(now) && c.Kind==TimerKind.LongBreak && c.Text=="15:00","enabling auto during a focus applies to the next phase");
            c.Apply(new TimerPlan(17,2,15,8,true));
            Check(c.Kind==TimerKind.LongBreak && p.CompletedFocus==0 && c.Text=="15:00","editing group size retains current duration");
            c.Cancel();
            c.Begin(1);now+=7200000;
            Check(c.Check(now) && c.Paused && c.Kind==TimerKind.Break && p.CompletedFocus==1 && c.Text=="02:00","long absence prepares only one next phase, paused");
            c.PauseOrResume();
            Check(!c.Paused && c.Notice=="","manual resume clears the stale automatic pause notice");
            c.PauseOrResume();
            Check(!c.Check(now+86400000) && c.Paused && p.CompletedFocus==1,"no unattended rounds");
            c.Cancel();c.Begin(1);now+=119999;
            Check(c.Check(now) && !c.Paused && c.Text=="02:00","short scheduling delay starts a full next interval");
            c.PauseOrResume();
            Check(c.Paused && c.Notice=="","manual pause clears the previous phase start notice");
            c.Due("任务");c.PauseOrResume();
            Check(c.TaskDue && c.TaskTitle=="任务","resuming an automatic timer preserves a task notice");
            c.Cancel();c.DismissTask();c.Begin(1);now+=120000;
            Check(c.Check(now) && c.Paused && c.Text=="02:00","exactly 60 seconds overdue requires confirmation");
            string before=c.Plan.Signature;
            bool rejected=false;
            try{c.Apply(new TimerPlan(7,120,12,0,true));}catch(ArgumentException){rejected=true;}
            Check(rejected && c.Plan.Signature==before && c.Paused && c.Text=="02:00","invalid plan cannot partially update a live timer");
        }
        static void WaterReminder(){
            long now=WorkTracker.Now;
            var p=new Prefs{StandMinutes=0,Reminder=true};
            var t=new ClockState(p,()=>now);
            t.Apply(new TimerPlan(25,5,15,4,true));
            t.Begin(25);
            now+=25*60000;t.Check(now);
            now+=5*60000;t.Check(now);
            now+=20*60000;
            Check(t.Check(now) && t.Notice=="喝口水吧" && t.Text=="05:00","continuous cycles preserve independent water reminders");
            now+=25000;
            Check(!t.Check(now) && t.Notice=="","water reminder dismissed only once");
            now=p.FocusUntil;p.LastBreak=now-50*60000;
            Check(t.Check(now) && t.Kind==TimerKind.Break && t.Finished,"timer transition has priority over water");
            now+=7000;
            Check(t.Check(now) && t.Notice=="喝口水吧" && t.Breaking,"water reminder follows transition without resetting timer");
        }
        static int Main(){
            string folder=Path.GetFullPath("build/Cycle-"+DeskBook.Id().Substring(0,8));
            Directory.CreateDirectory(folder);
            string path=Path.Combine(folder,"prefs.json");
            File.WriteAllText(path,"{\"FocusLength\":37,\"BreakLength\":8,\"LongBreakLength\":19,\"LongBreakEvery\":2,\"AutoCycle\":true,\"StandMinutes\":0}");
            var p=Prefs.Read(path);
            var timer=new ClockState(p);
            timer.Begin(37);
            long first=p.FocusUntil;
            Check(timer.Check(first) && timer.Active && timer.Breaking && p.FocusUntil==first+480000,"auto transition to eight-minute short break");
            long next=first+480000;
            Check(timer.Check(next) && timer.Active && !timer.Breaking && p.FocusUntil==next+2220000,"return to 37-minute focus");
            long second=next+2220000;
            Check(timer.Check(second) && timer.Breaking && p.FocusUntil==second+1140000,"two completed focuses earn a nineteen-minute long break");
            foreach(int n in new[]{1,2,4,8,12})Every(n);
            PauseAndRestore(path);
            WaterReminder();
            File.WriteAllText(path,"{\"FocusLength\":50,\"FocusPausedMs\":7000}");
            var old=Prefs.Read(path);
            Check(!old.AutoCycle && old.LongBreakEvery==4 && old.LongBreakLength==15 && old.FocusPausedMs==7000,"old settings stay manual");
            File.WriteAllText(path,"{\"AutoCycle\":true,\"LongBreakEvery\":13,\"LongBreakLength\":0,\"CompletedFocus\":-8,\"LongBreak\":true,\"ShortBreak\":true,\"FocusPausedMs\":10000}");
            var bad=Prefs.Read(path);
            Check(bad.LongBreakEvery==4 && bad.LongBreakLength==15 && bad.CompletedFocus==0 && !bad.ShortBreak && bad.LongBreak,"normalize corrupt cycle preferences");
            Check(!new TimerPlan(1,2,181,1,true).Valid && !new TimerPlan(180,5,20,0,true).Valid &&
                !new TimerPlan(1,1,1,13,true).Valid && new TimerPlan(180,180,180,12,true).Valid,"plan boundaries");
            Console.WriteLine("Cycle checks="+checks+" failures="+failed);
            return failed==0?0:1;
        }
    }
}
