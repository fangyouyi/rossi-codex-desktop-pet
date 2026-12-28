using System;
using System.IO;
using System.Text;

namespace Rossi
{
    internal static class TimerTest
    {
        static int checks, errors;
        static void Check(bool ok,string name){
            checks++;
            if(!ok)errors++;
            Console.WriteLine((ok?"PASS ":"FAIL ")+name);
        }
        static int Main(){
            string folder=Path.GetFullPath("build/Timer-"+DeskBook.Id().Substring(0,8));
            Directory.CreateDirectory(folder);
            string path=Path.Combine(folder,"timer.json");
            var p=new Prefs{StandMinutes=0};
            var timer=new ClockState(p);
            timer.Begin(5);
            Check(!timer.Breaking && timer.Remain==300,"five-minute focus has its own identity");
            Check(timer.Check(p.FocusUntil) && timer.Notice=="专注完成","five-minute focus completes as focus");
            var inbox=new Inbox();
            inbox.Update(new WorkInfo{Waiting=1,Entries=new[]{new Entry{Mode=ActionKind.Waiting,Id="example"}}});
            using(var glass=new Glass(p,inbox,timer)){
                Check(glass.Timed && glass.Head=="专注完成","a waiting chat cannot hide timer completion");
                glass.Pinned=true;
                using(var first=new System.Drawing.Bitmap(320,90))
                using(var second=new System.Drawing.Bitmap(320,90)){
                    using(var g=System.Drawing.Graphics.FromImage(first))glass.Paint(g,276,62,1,1,0,-1,false,0);
                    timer.Dismiss();
                    using(var g=System.Drawing.Graphics.FromImage(second))glass.Paint(g,276,62,1,1,0,-1,false,0);
                    int change=0;
                    for(int i=150;i<226;i++)for(int j=19;j<44;j++)
                        if(first.GetPixel(i,j)!=second.GetPixel(i,j))change++;
                    Check(change>24,"pinned card shows an inline completion notice");
                }
            }
            timer.Begin(121);
            Check(p.Save(path),"persist long focus");
            var loaded=Prefs.Read(path);
            Check(loaded.FocusLength==121 && loaded.FocusUntil==p.FocusUntil,"restore a running timer longer than one hour");
            timer.PauseOrResume();
            Check(p.Save(path),"save paused focus");
            loaded=Prefs.Read(path);
            Check(loaded.FocusPausedMs==p.FocusPausedMs && loaded.FocusPausedMs>7200000,"restore paused long focus");
            File.WriteAllText(path,"{\"FocusLength\":45,\"ShortBreak\":true,\"FocusPausedMs\":214000}",Encoding.UTF8);
            loaded=Prefs.Read(path);
            var legacy=new ClockState(loaded);
            Check(loaded.FocusLength==45 && legacy.Breaking && legacy.Text=="03:34","old break remembers original focus preference");
            Check(loaded.BreakLength==5 && Math.Abs(legacy.Progress-86f/300f)<.001,"legacy five-minute progress");
            foreach(int min in new[]{1,2,3,4,5,6,7,25,45,50,60,90,180}){
                foreach(TimerKind kind in new[]{TimerKind.Focus,TimerKind.Break,TimerKind.LongBreak}){
                    var prefs=new Prefs{StandMinutes=0,FocusLength=43,BreakLength=8,LongBreakLength=29};
                    var t=new ClockState(prefs);
                    bool rest=kind!=TimerKind.Focus;
                    t.Begin(min,kind);
                    long goal=prefs.FocusUntil;
                    Check(t.Active && t.Breaking==rest && t.Remain==min*60 && t.Progress<.01 &&
                        prefs.FocusLength==(rest?43:min) && prefs.BreakLength==(kind==TimerKind.Break?min:8) &&
                        prefs.LongBreakLength==(kind==TimerKind.LongBreak?min:29),"start "+kind+" "+min);
                    t.PauseOrResume();
                    Check(t.Paused && !t.Check(goal+5000) && t.Remain==min*60,"pause "+kind+" "+min);
                    prefs.FocusPausedMs=min*30000L;
                    Check(Math.Abs(t.Progress-.5)<.001 && prefs.Save(path),"halfway "+kind+" "+min);
                    var again=Prefs.Read(path);
                    var resumed=new ClockState(again);
                    Check(resumed.Paused && resumed.Kind==kind && resumed.Breaking==rest && resumed.Remain==min*30,"reload "+kind+" "+min);
                    resumed.PauseOrResume();
                    long end=again.FocusUntil;
                    Check(!resumed.Check(end-1) && resumed.Check(end) && !resumed.Check(end+1) && !resumed.Active &&
                        resumed.Notice==(kind==TimerKind.LongBreak?"长休息结束":rest?"休息结束":"专注完成"),"finish once "+kind+" "+min);
                    Check(!resumed.Check(end+30000) && resumed.Notice=="","finish notice expires "+kind+" "+min);
                }
            }
            timer.Begin(180);timer.PauseOrResume();
            Check(timer.Text=="180:00","three-digit minutes");
            p.FocusPausedMs=5400000;
            p.FocusLength=33;p.BreakLength=9;
            Check(p.Save(path),"save new defaults during a running timer");
            loaded=Prefs.Read(path);
            var active=new ClockState(loaded);
            Check(loaded.FocusLength==33 && loaded.BreakLength==9 && active.Text=="90:00" && Math.Abs(active.Progress-.5)<.001,"new defaults keep the current duration unchanged");
            active.Cancel();
            Check(!active.Active && !active.Breaking && loaded.FocusLength==33 && loaded.BreakLength==9,"stop leaves both defaults intact");
            foreach(int bad in new[]{-1,0,181,int.MaxValue}){
                File.WriteAllText(path,"{\"FocusLength\":"+bad+",\"BreakLength\":"+bad+",\"FocusPausedMs\":10800001}");
                var invalid=Prefs.Read(path);
                Check(invalid.FocusLength==25 && invalid.BreakLength==5 && !new ClockState(invalid).Active,"safe fallback "+bad);
                bool rejected=false;
                try{active.Begin(bad);}catch(ArgumentOutOfRangeException){rejected=true;}
                Check(rejected && !active.Active && loaded.FocusLength==33,"reject invalid start "+bad);
            }
            File.WriteAllText(path,"{\"FocusLength\":17,\"BreakLength\":9,\"FocusUntil\":"+long.MaxValue+"}");
            Check(!new ClockState(Prefs.Read(path)).Active,"reject impossible deadline");
            File.WriteAllText(path,"{\"FocusLength\":17,\"FocusUntil\":"+(WorkTracker.Now+25000)+",\"FocusPausedMs\":3500}");
            var valid=Prefs.Read(path);
            Check(valid.FocusPausedMs==0 && valid.FocusUntil>0,"deadline takes precedence over paused remainder");
            File.WriteAllText(path,"{\"FocusLength\":25,\"BreakLength\":12,\"ShortBreak\":true,\"FocusPausedMs\":720001}");
            Check(!new ClockState(Prefs.Read(path)).Active,"paused break cannot exceed its own duration");
            int value;
            Check(ClockState.ParseMinutes(" ７５ ",out value) && value==75,"Chinese full-width digits");
            Check(ClockState.ParseMinutes("1",out value) && value==1 && ClockState.ParseMinutes("180",out value) && value==180,"inclusive minute limits");
            foreach(var s in new[]{""," ","0","-1","+2","1.5","2e1","30分钟","181","１8２","999999999999999","1 2"})
                Check(!ClockState.ParseMinutes(s,out value),"reject input ["+s+"]");
            var adjacent=new Prefs{StandMinutes=0};
            var reminders=new ClockState(adjacent);
            reminders.Due("日历");
            reminders.Begin(1);
            Check(reminders.TaskDue && reminders.TaskTitle=="日历","starting focus cannot dismiss a task");
            reminders.Cancel();
            Check(reminders.TaskDue,"stopping focus cannot dismiss a task");
            reminders.Begin(1);
            long near=WorkTracker.Now+1500;
            adjacent.FocusUntil=near;
            reminders.Due("日历");
            Check(reminders.Check(near) && reminders.Finished,"finish takes priority");
            Check(reminders.Check(near+30000) && reminders.TaskDue && reminders.TaskTitle=="日历","interrupted task returns after timer completion");
            Check(!reminders.Check(near+60000) && !reminders.TaskDue && reminders.Notice=="","deferred alert expires once");
            var backupPath=Path.Combine(folder,"prefs.json");
            var original=new Prefs{FocusLength=52,BreakLength=12,Dark=true};
            new ClockState(original).Begin(52);
            Check(original.Save(backupPath),"write original preferences");
            original.FocusLength=44;original.Titles=false;
            Check(original.Save(backupPath),"write a second preference revision");
            File.WriteAllText(backupPath,"{broken");
            var fallback=Prefs.Read(backupPath);
            Check(fallback.FocusLength==52 && fallback.BreakLength==12 && fallback.Dark,"recover previous preferences after corruption");
            Check(!fallback.Titles && !fallback.ShowPreviews && !new ClockState(fallback).Active,"recovery never revives a timer or enables private titles");
            Check(fallback.Save(backupPath) && Directory.GetFiles(folder,"prefs.json.damaged-*").Length==1 &&
                Prefs.Read(backupPath+".bak").FocusLength==52,"preserve corrupt prefs and known good backup");
            using(var file=new FileStream(backupPath,FileMode.Open,FileAccess.Read,FileShare.None)){
                Check(!fallback.Save(backupPath) && Directory.GetFiles(folder,"*.tmp").Length==0,"no temporary settings left by a failed replace");
                Check(fallback.SaveFailed,"failed write is visible to the settings window");
            }
            Check(fallback.Save(backupPath) && !fallback.SaveFailed && !File.ReadAllText(backupPath).Contains("SaveFailed"),"failed flag cleared and never persisted");
            Console.WriteLine("Checks="+checks+" failures="+errors);
            return errors==0?0:1;
        }
    }
}
