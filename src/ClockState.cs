using System;
using System.Globalization;

namespace Rossi
{
    internal enum TimerKind { Focus, Break, LongBreak }

    // Immutable so both UI threads use a consistent set of timer defaults.
    internal sealed class TimerPlan
    {
        internal readonly int Focus,Rest,LongRest,Every;
        internal readonly bool Auto;
        internal TimerPlan(int focus=ClockState.DefaultFocus,int rest=ClockState.DefaultBreak,
            int longRest=ClockState.DefaultLongBreak,int every=ClockState.DefaultEvery,bool auto=false){
            Focus=focus;Rest=rest;LongRest=longRest;Every=every;Auto=auto;
        }
        internal bool Valid {get{return ClockState.ValidMinutes(Focus) && ClockState.ValidMinutes(Rest) &&
            ClockState.ValidMinutes(LongRest) && ClockState.ValidEvery(Every);}}
        internal TimerPlan WithFocus(int value){return new TimerPlan(value,Rest,LongRest,Every,Auto);}
        internal string Signature{get{return Focus+"|"+Rest+"|"+LongRest+"|"+Every+"|"+Auto;}}
        internal int Duration(TimerKind kind){return kind==TimerKind.Focus?Focus:kind==TimerKind.Break?Rest:LongRest;}
        internal string Round(TimerKind kind,int completed){
            if(!Auto)return "";
            int n=completed+(kind==TimerKind.Focus?1:0);
            return n==0?"":n+"/"+Every;
        }
    }

    // The host owns one deadline. Saved defaults may change while the current
    // session keeps its original duration, even through pause and restart.
    internal sealed class ClockState
    {
        internal const int DefaultFocus=25,DefaultBreak=5,DefaultLongBreak=15,DefaultEvery=4;
        internal const int MinMinutes=1,MaxMinutes=180,MaxEvery=12;
        internal static bool ValidMinutes(int value){return value>=MinMinutes && value<=MaxMinutes;}
        internal static bool ValidEvery(int value){return value>=1 && value<=MaxEvery;}
        internal static bool ParseMinutes(string input,out int minutes){
            minutes=0;
            string text=(input??"").Trim();
            if(text.Length<1 || text.Length>3)return false;
            int n=0;
            foreach(char c in text){
                int digit=c>='０' && c<='９'?c-'０':c-'0';
                if(digit<0 || digit>9)return false;
                n=n*10+digit;
            }
            if(!ValidMinutes(n))return false;
            minutes=n;
            return true;
        }
        internal static void Normalize(Prefs p,long now){
            if(!ValidMinutes(p.FocusLength))p.FocusLength=DefaultFocus;
            if(!ValidMinutes(p.BreakLength))p.BreakLength=DefaultBreak;
            if(!ValidMinutes(p.LongBreakLength))p.LongBreakLength=DefaultLongBreak;
            if(!ValidEvery(p.LongBreakEvery))p.LongBreakEvery=DefaultEvery;
            if(p.LongBreak)p.ShortBreak=false;
            if(!p.AutoCycle || p.CompletedFocus<0 || p.CompletedFocus>p.LongBreakEvery ||
               (p.CompletedFocus==p.LongBreakEvery && !p.LongBreak))p.CompletedFocus=0;
            // Old versions only persisted the focus preference and ShortBreak.
            if(!ValidMinutes(p.TimerLength))p.TimerLength=p.LongBreak?p.LongBreakLength:p.ShortBreak?p.BreakLength:p.FocusLength;
            long total=p.TimerLength*60000L;
            if(p.FocusUntil<0 || p.FocusUntil>now+total)p.FocusUntil=0;
            if(p.FocusUntil!=0 || p.FocusPausedMs<0 || p.FocusPausedMs>total)p.FocusPausedMs=0;
            if(p.FocusUntil==0 && p.FocusPausedMs==0){p.TimerLength=p.CompletedFocus=0;p.ShortBreak=p.LongBreak=false;}
        }
        readonly Prefs prefs;
        readonly Func<long> clock;
        internal TimerPlan Plan{get{return new TimerPlan(prefs.FocusLength,prefs.BreakLength,prefs.LongBreakLength,prefs.LongBreakEvery,prefs.AutoCycle);}}
        internal void Apply(TimerPlan plan){
            if(plan==null || !plan.Valid)throw new ArgumentException("Invalid timer plan","plan");
            if(prefs.AutoCycle!=plan.Auto || prefs.LongBreakEvery!=plan.Every)prefs.CompletedFocus=0;
            prefs.FocusLength=plan.Focus;prefs.BreakLength=plan.Rest;prefs.LongBreakLength=plan.LongRest;
            prefs.LongBreakEvery=plan.Every;prefs.AutoCycle=plan.Auto;
        }
        enum NoticeKind { None, Info, Task, Finished, Stand, Water, Storage }
        NoticeKind noticeKind;
        internal string Notice { get;private set; }
        internal string TaskTitle { get;private set; }
        string deferredTask;
        long deferredUntil;
        internal bool TaskDue{get{return noticeKind==NoticeKind.Task;}}
        internal bool HasTask{get{return TaskDue || deferredTask!=null;}}
        internal bool Finished{get{return noticeKind==NoticeKind.Finished;}}
        internal bool Water{get{return noticeKind==NoticeKind.Water;}}
        internal void WarnStorage(){Note("设置未保存，将重试",8,clock(),NoticeKind.Storage);}
        internal void ClearStorageWarning(){if(noticeKind==NoticeKind.Storage)Dismiss();}
        internal void Due(string value){Due(value,clock());}
        void Due(string value,long now){Note("任务提醒",26,now,NoticeKind.Task);TaskTitle=value;}
        internal long Until,LastStand;
        internal bool Standing {get{return noticeKind==NoticeKind.Stand;}}
        internal void RestartStanding(){LastStand=clock();}
        internal ClockState(Prefs p,Func<long> now=null){
            prefs=p;clock=now??(()=>WorkTracker.Now);
            Dismiss();RestartStanding();
            if(prefs.LastBreak==0)prefs.LastBreak=LastStand;
        }
        internal void Dismiss(){Notice=TaskTitle="";Until=0;noticeKind=NoticeKind.None;}
        internal void DismissTask(){
            deferredTask=null;
            if(TaskDue)Dismiss();
        }
        internal void UpdateTask(string text){
            if(String.IsNullOrEmpty(text)){DismissTask();return;}
            if(TaskDue)TaskTitle=text;
            if(deferredTask!=null)deferredTask=text;
        }
        internal void Note(string text,int seconds){Note(text,seconds,clock());}
        void Note(string text,int seconds,long now,NoticeKind kind=NoticeKind.Info){
            if(TaskDue && now<Until && kind!=NoticeKind.Task){
                // This reminder has already been marked delivered on disk.
                // Keep one interrupted notice in memory, bounded in time.
                deferredTask=TaskTitle;deferredUntil=now+60000;
            }
            TaskTitle="";Notice=text;Until=now+seconds*1000L;noticeKind=kind;
        }
        internal bool Active {get {return prefs.FocusUntil>0 || Paused;}}
        internal bool Paused {get {return prefs.FocusPausedMs>0;}}
        internal void PauseOrResume(){
            long now=clock();
            if(Paused){
                prefs.FocusUntil=now+prefs.FocusPausedMs;prefs.FocusPausedMs=0;
            }else if(prefs.FocusUntil>now){
                prefs.FocusPausedMs=prefs.FocusUntil-now;prefs.FocusUntil=0;
            }else return;
            // An immediate click supersedes the automatic transition cue.
            if(Finished)Dismiss();
        }
        internal TimerKind Kind {get{return prefs.LongBreak?TimerKind.LongBreak:prefs.ShortBreak?TimerKind.Break:TimerKind.Focus;}}
        internal static string NameOf(TimerKind kind){return kind==TimerKind.LongBreak?"长休息":kind==TimerKind.Break?"短休息":"专注";}
        internal string Title{get{return NameOf(Kind);}}
        internal bool Breaking {get {return Active && Kind!=TimerKind.Focus;}}
        internal void Begin(int minutes,TimerKind kind=TimerKind.Focus){
            if(!ValidMinutes(minutes))throw new ArgumentOutOfRangeException("minutes");
            if(kind==TimerKind.Break)prefs.BreakLength=minutes;
            else if(kind==TimerKind.LongBreak)prefs.LongBreakLength=minutes;
            else prefs.FocusLength=minutes;
            prefs.CompletedFocus=0;
            StartAt(kind,clock(),false);
            if(!TaskDue)Dismiss();
        }
        void StartAt(TimerKind kind,long now,bool paused){
            prefs.ShortBreak=kind==TimerKind.Break;prefs.LongBreak=kind==TimerKind.LongBreak;
            prefs.TimerLength=Plan.Duration(kind);
            long duration=prefs.TimerLength*60000L;
            prefs.FocusPausedMs=paused?duration:0;
            prefs.FocusUntil=paused?0:now+duration;
        }
        internal TimerKind NextKind{get{
            if(Kind!=TimerKind.Focus)return TimerKind.Focus;
            return prefs.CompletedFocus+1>=prefs.LongBreakEvery?TimerKind.LongBreak:TimerKind.Break;
        }}
        void Advance(long now,bool paused){
            TimerKind next=NextKind;
            if(Kind==TimerKind.Focus)prefs.CompletedFocus++;
            else if(Kind==TimerKind.LongBreak)prefs.CompletedFocus=0;
            StartAt(next,now,paused);
        }
        internal bool SkipBreak(){
            if(!prefs.AutoCycle || !Breaking)return false;
            Advance(clock(),false);
            if(Finished)Dismiss();
            return true;
        }
        void ClearSession(){
            prefs.FocusUntil=prefs.FocusPausedMs=0;prefs.TimerLength=prefs.CompletedFocus=0;
            prefs.ShortBreak=prefs.LongBreak=false;
        }
        internal void Cancel(){ClearSession();if(!TaskDue)Dismiss();}
        internal static long RemainingMs(long deadline,long pausedMs){
            return pausedMs>0?pausedMs:Math.Max(0,deadline-WorkTracker.Now);
        }
        internal static string FormatTime(int seconds){
            return (seconds/60).ToString("00",CultureInfo.InvariantCulture)+":"+(seconds%60).ToString("00",CultureInfo.InvariantCulture);
        }
        internal static float ElapsedFraction(long remainingMs,int totalMinutes){
            return totalMinutes<=0?0:1f-Math.Min(1f,remainingMs/(60000f*totalMinutes));
        }
        long Left {get{return Paused?prefs.FocusPausedMs:Math.Max(0,prefs.FocusUntil-clock());}}
        internal int Remain {get{return (int)((Left+999)/1000);}}
        internal string Text {get{return Active?FormatTime(Remain):"";}}
        internal float Progress {get{return ElapsedFraction(Left,prefs.TimerLength);}}
        internal bool Check(long now){
            if(noticeKind!=NoticeKind.None && now>=Until)Dismiss();
            if(Active && !Paused && now>=prefs.FocusUntil){
                if(prefs.AutoCycle){
                    // After sleep or an extended shutdown, never count unattended
                    // rounds. Prepare exactly one full interval for manual resume.
                    bool late=now-prefs.FocusUntil>=60000;
                    Advance(now,late);
                    Note(late?Title+"已暂停":"开始"+Title,late?20:7,now,NoticeKind.Finished);
                }else{
                    Note(prefs.LongBreak?"长休息结束":prefs.ShortBreak?"休息结束":"专注完成",30,now,NoticeKind.Finished);
                    ClearSession();
                }
                return true;
            }
            if(Notice.Length>0)return false;
            if(deferredTask!=null){
                string title=deferredTask;deferredTask=null;
                if(now<deferredUntil){Due(title,now);return true;}
            }
            if(prefs.StandMinutes>0 && (now-LastStand>=prefs.StandMinutes*60000L || now<LastStand)){
                LastStand=now;
                Note("起来活动一下",22,now,NoticeKind.Stand);return true;
            }
            // LastBreak is the persisted hydration interval, independent of
            // automatically alternating focus and rest sessions.
            if(prefs.Reminder && now-prefs.LastBreak>=50*60000){
                prefs.LastBreak=now; Note("喝口水吧",25,now,NoticeKind.Water); return true;
            }
            return false;
        }
    }
}
