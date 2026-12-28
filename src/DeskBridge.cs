using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Drawing;
using System.Drawing.Imaging;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using System.Windows.Interop;
using System.Runtime.InteropServices;
using Forms=System.Windows.Forms;

namespace Rossi
{
    // A minute value is data, never a command ID. Only timer commands carry
    // durations, and the host validates them before touching preferences.
    internal enum DeskAction {
        Error, Settings, NewCodex, NewWeb, Prompts, TaskChanged, RevealDraft, QuitConfirmed,
        ToggleTimer, StopTimer, SkipBreak, CustomTimer, SaveTimer, StartFocus, StartBreak, StartLongBreak
    }
    internal delegate void DeskCommand(DeskAction action,TimerPlan plan=null);

    // Separate STA for the editable tools. The pet never waits on layout,
    // clipboard ownership or a file write when it is following the mouse.
    internal sealed partial class DeskBridge:IDisposable
    {
        readonly object sync=new object();
        readonly Queue<Action> pending=new Queue<Action>();
        readonly DeskStore store;
        readonly DeskCommand onCommand;
        readonly Func<byte[]> readPortrait;
        readonly bool fixture;
        readonly Dictionary<string,Sticky> pinned=new Dictionary<string,Sticky>();
        volatile bool stop;
        volatile bool visible;
        internal bool Visible{get{return visible;}}
        Thread ui;
        Dispatcher dispatcher;
        DeskWindow main;
        TodayPane today;
        TimerDialog timerDialog;
        BitmapImage portrait;
        DispatcherTimer release;
        bool ready;
        bool sleeping;
        string location="";
        internal sealed class Config {
            internal Rectangle Area;
            internal Point Foot;
            internal float Dpi;
            internal bool Black,Economy,Pause;
            internal int Avoid,TimerLength,CompletedFocus;
            internal long FocusUntil,PausedMs;
            internal TimerPlan Plan=new TimerPlan();
            internal TimerKind Kind;
            internal string ClockStamp{get{return Plan.Signature+"|"+FocusUntil+"|"+PausedMs+"|"+TimerLength+"|"+Kind+"|"+CompletedFocus;}}
        }
        Config current;
        byte[] picture;
        internal DeskBridge(DeskStore db,Func<byte[]> portraitSource,DeskCommand callback,bool test){
            store=db;readPortrait=portraitSource;onCommand=callback;fixture=test;
        }
        void Queue(Action action){
            if(stop)return;
            lock(sync){
                if(stop)return;
                if(ready){dispatcher.BeginInvoke(action);return;}
                pending.Enqueue(action);
                if(ui!=null)return;
                picture=readPortrait();
                ui=new Thread(Run){IsBackground=true,Name="Rossi Desk"};
                ui.SetApartmentState(ApartmentState.STA);
                ui.Start();
            }
        }
        void Run(){
            try{
                var active=Dispatcher.CurrentDispatcher;
                active.UnhandledException+=(s,e)=>{e.Handled=true;Single.Log(e.Exception);if(!stop)onCommand(DeskAction.Error);};
                using(var memory=new MemoryStream(picture,false)){
                    portrait=new BitmapImage();portrait.BeginInit();portrait.CacheOption=BitmapCacheOption.OnLoad;portrait.StreamSource=memory;portrait.EndInit();portrait.Freeze();
                }
                picture=null;
                release=new DispatcherTimer{Interval=TimeSpan.FromSeconds(40)};
                release.Tick+=(s,e)=>{
                    release.Stop();
                    if(main!=null && !main.IsVisible && !main.KeepOpen){var old=main;main=null;old.Close();}
                };
                lock(sync){
                    if(stop)return;
                    dispatcher=active;ready=true;
                    while(pending.Count>0)dispatcher.BeginInvoke(pending.Dequeue());
                }
                Dispatcher.Run();
            }catch(Exception e){Single.Log(e);if(!stop)onCommand(DeskAction.Error);}
            finally{lock(sync){ready=false;dispatcher=null;ui=null;visible=false;}}
        }
        // Even an empty widget displays the local date. Reuse the regular
        // sync pass to roll it over without starting a separate UI timer.
        internal static long CalendarStamp(DateTime local,bool hasTasks){
            return local.Ticks/(hasTasks?TimeSpan.TicksPerMinute:TimeSpan.TicksPerDay);
        }
        internal void Sync(Config state,bool force=false){
            string signature=state.Black+"|"+state.Economy+"|"+state.Pause+"|"+state.Area+"|"+state.Dpi;
            var data=store.Snapshot;
            signature+="|"+state.ClockStamp+
                "|"+CalendarStamp(DateTime.Now,data.Tasks.Count!=0);
            if(signature==location && !force && ui!=null)return;
            location=signature;
            if(ui==null && !data.Notes.Exists(n=>n.Pinned) && (!store.Options.ShowToday || fixture && data.Tasks.Count==0))return;
            Queue(()=>{
                current=state;
                if(main!=null){
                    main.Theme(state.Black,state.Economy);
                    if(state.Pause && main.IsVisible){main.Paused=true;main.Hide();}
                    else if(!state.Pause && main.Paused){
                        if(main.KeepOpen)main.Display(state.Area,state.Foot,state.Dpi,state.Avoid,main.TabIndexNow);
                        else main.Paused=false;
                    }
                }
                sleeping=state.Pause;
                if(timerDialog!=null){
                    if(sleeping)timerDialog.Hide();
                    else{
                        timerDialog.SetRunning(state.FocusUntil>0 || state.PausedMs>0);
                        if(!timerDialog.IsVisible)timerDialog.Restore(state);
                    }
                }
                UpdateSticky();
            });
        }
        internal void OpenTimer(Config state,bool fromToday){
            Queue(()=>{
                if(stop || state.Pause)return;
                current=state;
                if(timerDialog!=null){
                    if(!timerDialog.IsVisible)timerDialog.Display(state,fromToday?today:null);
                    else if(!fixture)timerDialog.Activate();
                    return;
                }
                var dialog=new TimerDialog(state,fixture,onCommand);
                dialog.Closed+=(s,e)=>{if(timerDialog==dialog)timerDialog=null;};
                timerDialog=dialog;
                dialog.Display(state,fromToday?today:null);
            });
        }
        // A hidden daily widget does not require an STA until a tool is opened.
        internal void Prime(){
            if(ui==null)Queue(()=>{});
        }
        // Inspect the draft on its owning dispatcher. Do not make the pet
        // wait for a disk write, or dispose an editor that is awaiting consent.
        internal bool CheckBeforeQuit(){
            lock(sync){
                if(!ready || stop)return false;
                dispatcher.BeginInvoke(new Action(()=>{
                    if(stop)return;
                    if(main==null || !main.DirtyEditor){onCommand(DeskAction.QuitConfirmed);return;}
                    if(!main.IsVisible)onCommand(DeskAction.RevealDraft);
                    else if(!fixture)main.Activate();
                    main.AskBeforeQuit(()=>onCommand(DeskAction.QuitConfirmed));
                }));
                return true;
            }
        }
        internal void Open(Config state,int tab){
            Queue(()=>{
                current=state;sleeping=false;location="";
                Show(tab,null);
            });
        }
        void Show(int tab,string note){
            if(stop || current==null)return;
            if(main==null){
                var view=new DeskWindow(store,current.Black,fixture,current.Economy,portrait,
                    n=>{if(!stop)onCommand(n);},UpdateSticky,Copy,Paste);
                main=view;
                view.IsVisibleChanged+=(s,e)=>{
                    visible=view.IsVisible;
                    if(visible)release.Stop();else if(!stop)release.Start();
                };
                view.Closing+=(s,e)=>{if(!stop && view.DirtyEditor){e.Cancel=true;view.AskBeforeClose();}};
                view.Closed+=(s,e)=>{if(main==view)main=null;visible=false;};
            }
            main.Theme(current.Black,current.Economy);
            main.Display(current.Area,current.Foot,current.Dpi,current.Avoid,tab);
            if(note!=null)main.EditPinnedNote(note);
        }
        bool Copy(string text){
            if(fixture)return false;
            try{System.Windows.Clipboard.SetDataObject(text,true);return true;}
            catch(ExternalException){return false;}catch(System.Threading.ThreadStateException){return false;}
        }
        string Paste(){
            if(fixture)return "";
            try{return System.Windows.Clipboard.ContainsText()?System.Windows.Clipboard.GetText():"";}
            catch(ExternalException){return "";}
        }
        void UpdateToday(DeskBook book){
            if(sleeping || !store.Options.ShowToday){
                if(today!=null && today.IsVisible)today.Hide();
                return;
            }
            if(today==null){
                var panel=new TodayPane(store.Options,current,fixture,onCommand,
                    (add,id)=>{
                        Show(3,null);
                        if(main!=null)main.GoToday(add,id);
                    },
                    (id,day)=>{
                        if(day!=DeskBook.DateKey(DateTime.Today)){UpdateSticky();return;}
                        if(!store.Commit(b=>b.Tasks.Find(t=>t.Id==id).Toggle(day))){onCommand(DeskAction.Error);return;}
                        if(main!=null)main.RefreshBook();
                        UpdateSticky();
                        onCommand(DeskAction.TaskChanged);
                    },
                    ()=>{
                        UpdateSticky();
                        if(main!=null)main.RefreshTodaySetting();
                    });
                panel.Closing+=(s,e)=>{
                    if(!stop){e.Cancel=true;store.Options.ShowToday=false;store.Options.Save();panel.Hide();if(main!=null)main.RefreshTodaySetting();}
                };
                today=panel;
            }
            today.Update(book,current);
        }
        void UpdateSticky(){
            if(stop || current==null)return;
            var book=store.Snapshot;
            UpdateToday(book);
            foreach(string id in new List<string>(pinned.Keys)){
                var w=pinned[id];
                if(!book.Notes.Exists(n=>n.Id==id && n.Pinned)){
                    pinned.Remove(id);w.Close();
                }else if(sleeping && w.IsVisible)w.Hide();
            }
            if(sleeping)return;
            int index=store.Options.ShowToday && !store.Options.TodayX.HasValue?2:0;
            foreach(var n in book.Notes){
                if(!n.Pinned)continue;
                Sticky note;
                if(!pinned.TryGetValue(n.Id,out note)){
                    note=new Sticky(n,current.Black,fixture,current.Economy,id=>Show(1,id),id=>{
                        if(store.Commit(b=>b.Notes.Find(x=>x.Id==id).Pinned=false)){
                            UpdateSticky();
                            if(main!=null)main.RefreshBook();
                        }else onCommand(DeskAction.Error);
                    },(id,x,y)=>{
                        var old=store.Snapshot.Notes.Find(a=>a.Id==id);
                        if(old==null || !old.Pinned)return;
                        if(!store.Commit(b=>{var row=b.Notes.Find(a=>a.Id==id);row.Left=x;row.Top=y;}))onCommand(DeskAction.Error);
                    });
                    pinned[n.Id]=note;
                    note.Closing+=(s,e)=>{if(!stop && pinned.ContainsKey(n.Id)){e.Cancel=true;note.Hide();}};
                }
                note.Update(n,current.Black,current.Economy);
                if(!note.IsVisible)note.ShowAt(current.Area,current.Foot,current.Dpi,index);
                index++;
            }
        }
        public void Dispose(){
            stop=true;
            Thread existing;
            lock(sync){
                existing=ui;
                pending.Clear();
                if(ready && dispatcher!=null)dispatcher.BeginInvoke(new Action(()=>{
                    release.Stop();if(timerDialog!=null)timerDialog.Close();if(main!=null)main.Close();if(today!=null)today.Close();
                    foreach(var n in pinned.Values)n.Close();pinned.Clear();
                    Dispatcher.CurrentDispatcher.BeginInvokeShutdown(DispatcherPriority.Normal);
                }));
            }
            if(existing!=null && existing!=Thread.CurrentThread)existing.Join(1350);
        }
    }

    internal sealed partial class Host
    {
        DeskStore library;
        DeskBridge desk;
        TaskReminder reminder;
        DeskBook reminderSnapshot;
        double nextLibrary;
        internal byte[] AvatarBytes(){
            using(var file=new MemoryStream()){artist.Portrait.Save(file,ImageFormat.Png);return file.ToArray();}
        }
        void InitLibrary(){
            library=new DeskStore(Path.GetDirectoryName(saveTo));
            desk=new DeskBridge(library,AvatarBytes,DispatchDesk,testing);
        }
        DeskBridge.Config DeskPosition(){
            return new DeskBridge.Config{Area=workArea,Foot=anchor,Dpi=dpi,Avoid=(int)(scale*75+18*dpi),Black=prefs.Dark,Economy=isQuiet||prefs.Eco,Pause=paused,
                Plan=timer.Plan,TimerLength=prefs.TimerLength,CompletedFocus=prefs.CompletedFocus,
                FocusUntil=prefs.FocusUntil,PausedMs=prefs.FocusPausedMs,Kind=timer.Kind};
        }
        void Desk(int tab){
            if(closing || desk==null)return;
            if(PreferencesOpen)menu.CloseNow();
            if(pass || hidden)ShowAgain(false);
            StopWalk();
            if(!panel.Held){panel.Reset();panel.Intent.Reset(true);}
            lastTouch=Now;
            desk.Open(DeskPosition(),tab);
        }
        void DispatchDesk(DeskAction action,TimerPlan plan){
            if(closing || !pet.IsHandleCreated)return;
            try{
                pet.BeginInvoke(new Forms.MethodInvoker(()=>{
                    if(closing)return;
                    switch(action){
                        case DeskAction.RevealDraft:if(hidden || pass)ShowAgain(false);break;
                        case DeskAction.QuitConfirmed:ExitThread();break;
                        case DeskAction.Settings:Menu();break;
                        case DeskAction.NewCodex:case DeskAction.NewWeb:
                            if(!testing)panel.OpenNew(action==DeskAction.NewWeb);
                            break;
                        case DeskAction.Prompts:Desk(0);break;
                        case DeskAction.ToggleTimer:timer.PauseOrResume();SettingsChanged();break;
                        case DeskAction.StopTimer:if(timer.Active)StopTimer();break;
                        case DeskAction.SkipBreak:SkipBreak();break;
                        case DeskAction.CustomTimer:desk.OpenTimer(DeskPosition(),true);break;
                        case DeskAction.SaveTimer:case DeskAction.StartFocus:case DeskAction.StartBreak:case DeskAction.StartLongBreak:
                            if(plan==null || !plan.Valid)return;
                            // A second click may arrive before the widget receives its new state.
                            if(action!=DeskAction.SaveTimer && timer.Active)return;
                            timer.Apply(plan);
                            if(action==DeskAction.StartFocus)Begin(plan.Focus);
                            else if(action==DeskAction.StartBreak)Begin(plan.Rest,TimerKind.Break);
                            else if(action==DeskAction.StartLongBreak)Begin(plan.LongRest,TimerKind.LongBreak);
                            else SettingsChanged();
                            break;
                        case DeskAction.TaskChanged:
                            nextLibrary=0;Wake();
                            break;
                        default:timer.Note("无法完成操作，请重试",4);panel.Pulse(Now);break;
                    }
                }));
            }catch(InvalidOperationException){}
        }
        void ReconcileReminder(){
            if(reminder==null)return;
            if(!timer.HasTask){reminder=null;reminderSnapshot=null;return;}
            var book=library.Snapshot;
            if(reminderSnapshot==book)return;
            reminderSnapshot=book;
            timer.UpdateTask(reminder.Describe(book));
            panel.Dirty=true;
        }
        void RefreshLibrary(double now,bool refresh){
            if(desk==null || (now<nextLibrary && !refresh))return;
            nextLibrary=now+4;
            desk.Sync(DeskPosition(),refresh);
            if(paused || timer.Notice.Length>0 || timer.HasTask || !prefs.Island || panel.Held || panel.Open || panel.Intent.Reading || PreferencesOpen)return;
            string alert=library.TakeDue(DateTime.Now,out reminder);
            if(alert.Length>0){
                reminderSnapshot=null;
                timer.Due(alert);panel.Pulse(now);
                if(activity==ActionKind.Rest || activity==ActionKind.Disconnected)Play(Pose.Wave,1.7,false);
            }
        }
    }
}
