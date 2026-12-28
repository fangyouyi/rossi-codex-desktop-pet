using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Windows.Forms;
using System.Windows.Interop;
using System.Windows.Threading;
using Controls=System.Windows.Controls;
namespace Rossi
{
    internal static class BridgeTest
    {
        internal static int Count,Errors;
        internal static void Expect(bool ok,string detail){
            Count++;if(!ok)Errors++;
            Console.WriteLine((ok?"PASS ":"FAIL ")+detail);
        }
        internal static bool Outside(System.Windows.Window w){
            Win.Bounds b;
            return w!=null && w.IsVisible && Win.GetWindowRect(new WindowInteropHelper(w).Handle,out b) &&
                !SystemInformation.VirtualScreen.IntersectsWith(Rectangle.FromLTRB(b.left,b.top,b.right,b.bottom));
        }
        internal static void Click(DeskSurface w,string key){
            var b=(Controls.Button)w.Elements[key];
            b.RaiseEvent(new System.Windows.RoutedEventArgs(Controls.Button.ClickEvent));
        }
        [STAThread]static int Main(){
            Win.Init();Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
            string path=Path.GetFullPath("QA/Bridge-"+DeskBook.Id().Substring(0,8));
            Directory.CreateDirectory(path);
            var file=Path.Combine(path,"prefs.json");
            var prefs=new Prefs{Top=true,Dark=true,Size=170,Fullscreen=false,WatchCodex=false,StandMinutes=0,AutoOpen=true};
            prefs.Save(file);
            var seed=new DeskStore(path);
            Expect(seed.Commit(b=>{
                b.Prompts.Add(new PromptItem{Id=DeskBook.Id(),Body="private fixture"});
                b.Notes.Add(new NoteItem{Id=DeskBook.Id(),Body="one pin",Pinned=true,Left=120,Top=160});
            }),"isolated pre-existing library");
            using(var app=new Host(file,Path.Combine(path,"absent"),true))Application.Run(app);
            Expect(new DeskStore(path).Snapshot.Notes.Count==1,"pin can be removed without deleting the note");
            Expect(new DeskStore(path).Snapshot.Prompts.Exists(row=>row.Body=="save before exiting"),"save a pending edit before application exit");
            Console.WriteLine("Checks="+Count+" failures="+Errors);
            return Errors==0 && Count>17?0:1;
        }
    }
    internal sealed partial class DeskBridge
    {
        internal bool OnTimer(Action<TimerDialog> fn){
            Dispatcher d;lock(sync){if(!fixture || !ready)return false;d=dispatcher;}
            bool found=false;
            d.Invoke(DispatcherPriority.Background,new Action(()=>{
                if(timerDialog==null || !timerDialog.IsVisible)return;
                found=true;fn(timerDialog);
            }));
            return found;
        }
        internal void OnToday(Action<TodayPane> fn){
            Dispatcher d;lock(sync){if(!fixture || !ready)throw new Exception("missing desktop view");d=dispatcher;}
            d.Invoke(DispatcherPriority.Background,new Action(()=>fn(today)));
        }
        internal bool OnTestUi(Action<DeskWindow,Dictionary<string,Sticky>> check){
            Dispatcher d;lock(sync){if(!fixture || !ready)return false;d=dispatcher;}
            d.Invoke(DispatcherPriority.Background,new Action(()=>check(main,pinned)));
            return true;
        }
    }
    internal sealed partial class Host
    {
        int cycle,flips;
        double entered;
        long frameCount;
        void Step(){entered=Now;cycle++;}
        void RightOnce(){
            var mouse=new MouseEventArgs(MouseButtons.Right,1,33,42,0);
            MouseDown(pet,mouse);MouseUp(pet,mouse);
        }
        partial void TestHooks(double now){
            try{VerifyBridge(now);}
            catch(Exception ex){BridgeTest.Expect(false,ex.ToString());ExitThread();}
        }
        void VerifyBridge(double now){
            if(now>32){BridgeTest.Expect(false,"bridge timeout "+cycle);ExitThread();return;}
            double age=now-entered;
            if(age<.12)return;
            switch(cycle){
                case 0:
                    if(!desk.OnTestUi((view,notes)=>{
                        BridgeTest.Expect(view==null && !desk.Visible,"no tools at startup");
                        BridgeTest.Expect(notes.Count==1,"sticky restored");
                        foreach(var w in notes.Values)BridgeTest.Expect(BridgeTest.Outside(w) && w.Topmost,"pinned note in test bounds");
                    }))return;
                    desk.OnToday(todayCard=>{
                        BridgeTest.Expect(BridgeTest.Outside(todayCard),"today card present without opening workspace");
                        var handle=new WindowInteropHelper(todayCard).Handle;
                        BridgeTest.Expect((Win.GetWindowLong(handle,-20)&Win.WS_EX_NOACTIVATE)!=0,"today never takes keyboard focus");
                    });
                    RightOnce();frameCount=frames;Step();break;
                case 1:
                    if(!desk.Visible)return;
                    desk.OnTestUi((v,notes)=>{
                        BridgeTest.Expect(v.TabIndexNow==0 && v.Elements.ContainsKey("prompt0"),"one right click directly reaches saved prompts");
                        BridgeTest.Expect(BridgeTest.Outside(v),"native tool stays within isolated display");
                        Console.WriteLine("Transient DWM material accepted="+v.Frosted);
                        BridgeTest.Click(v,"tab2");BridgeTest.Click(v,"tab1");BridgeTest.Click(v,"tab0");
                        BridgeTest.Click(v,"prefs");
                    });
                    Step();break;
                case 2:
                    if(!PreferencesOpen || !menu.Enabled || !menu.Face.Visible)return;
                    BridgeTest.Expect(!desk.Visible && menu.Face.Visible,"gear enters settings with no overlapping workspace");
                    BridgeTest.Expect(frames>frameCount,"pet frames continue while WPF operates");
                    menu.CloseNow();TrayClick(false);Step();break;
                case 3:
                    if(!desk.Visible)return;
                    desk.OnTestUi((v,notes)=>{
                        BridgeTest.Expect(v.TabIndexNow==0 && v.IsVisible,"one tray click directly reopens prompt library");
                        BridgeTest.Click(v,"create");
                        ((Controls.TextBox)v.Elements["content"]).Text="unfinished";
                        BridgeTest.Expect(v.DirtyEditor,"draft recognized");
                    });
                    hidden=true;Wake();Step();break;
                case 4:
                    if(!paused || desk.Visible)return;
                    desk.OnTestUi((v,notes)=>{
                        BridgeTest.Expect(v.DirtyEditor && !v.IsVisible,"draft suspended without discard");
                        foreach(var w in notes.Values)BridgeTest.Expect(!w.IsVisible,"note hidden while paused");
                    });
                    desk.OnToday(card=>BridgeTest.Expect(!card.IsVisible,"daily card hidden while suspended"));
                    hidden=false;Wake();Step();break;
                case 5:
                    if(paused || !desk.Visible)return;
                    desk.OnTestUi((v,notes)=>{
                        BridgeTest.Expect(((Controls.TextBox)v.Elements["content"]).Text=="unfinished","draft restored with content");
                        foreach(var w in notes.Values)BridgeTest.Expect(BridgeTest.Outside(w),"pinned note restored");
                        BridgeTest.Click(v,"cancel");BridgeTest.Click(v,"close");
                    });
                    var t=DateTime.Now;
                    BridgeTest.Expect(library.Commit(b=>b.Tasks.Add(new PlanItem{Id=DeskBook.Id(),Title="reminder",Day=DeskBook.DateKey(t),Time=t.ToString("HH:mm")})),"seed a due task");
                    inbox.Update(new WorkInfo{Online=true,Mode=ActionKind.Waiting,Waiting=1,Entries=new[]{new Entry{Id="local",Title="fixture",Mode=ActionKind.Waiting,Changed=WorkTracker.Now-90000}}});
                    panel.Reset();RefreshLibrary(now,true);Step();break;
                case 6:
                    if(age<.38)return;
                    BridgeTest.Expect(timer.TaskDue && panel.Presenting && !panel.Open,"scheduled reminder visible despite preexisting Codex alert");
                    BridgeTest.Expect(library.TakeDue(DateTime.Now)=="","no repeated reminder");
                    var rect=panel.Face.ActualBounds;
                    var point=new Point(rect.Left+rect.Width/2,rect.Top+rect.Height/2);
                    panel.Press(point);panel.Release(point);
                    Step();break;
                case 7:
                    if(!desk.Visible)return;
                    desk.OnTestUi((v,notes)=>{
                        BridgeTest.Expect(v.TabIndexNow==3 && !timer.TaskDue,"click reminder to view daily tasks");
                        BridgeTest.Click(v,"close");
                        var window=new List<Sticky>(notes.Values)[0];
                        BridgeTest.Click(window,"unpin");
                        BridgeTest.Expect(notes.Count==0,"unpin closes the desktop note");
                    });
                    BridgeTest.Expect(!library.Snapshot.Notes[0].Pinned,"pin state saved");
                    prefs.Dark=false;RefreshLibrary(now,true);frameCount=frames;Step();break;
                case 8:
                    if(flips<12){
                        RightOnce();
                        desk.OnTestUi((v,notes)=>{
                            if(!BridgeTest.Outside(v) || v.TabIndexNow!=0)throw new InvalidOperationException("reopen #"+flips);
                            BridgeTest.Click(v,"close");
                        });
                        entered=Now;flips++;return;
                    }
                    BridgeTest.Expect(!desk.Visible && frames>frameCount,"twelve reopen and close cycles with live pet");
                    desk.OnToday(card=>{
                        BridgeTest.Expect(BridgeTest.Outside(card) && card.Elements.ContainsKey("task0"),"widget synchronizes when a live task appears");
                        BridgeTest.Click(card,"focus");
                    });
                    Step();break;
                case 9:
                    if(!timer.Active)return;
                    BridgeTest.Expect(timer.Active && !timer.Paused && !timer.Breaking,"start existing focus clock from the desktop");
                    desk.OnToday(card=>{BridgeTest.Expect(card.Running,"desktop receives real focus state");BridgeTest.Click(card,"focus");});
                    Step();break;
                case 10:
                    if(!timer.Paused)return;
                    BridgeTest.Expect(timer.Paused && timer.Remain>1450,"pause reaches host");
                    desk.OnToday(card=>{BridgeTest.Click(card,"foldToday");BridgeTest.Click(card,"focus");});
                    Step();break;
                case 11:
                    if(timer.Paused)return;
                    BridgeTest.Expect(timer.Active && timer.Remain>1450,"resume from compact view");
                    desk.OnToday(card=>{BridgeTest.Click(card,"foldToday");BridgeTest.Click(card,"stopClock");});
                    Step();break;
                case 12:
                    if(timer.Active)return;
                    desk.OnToday(card=>{
                        BridgeTest.Expect(!card.Running,"clock stops in both views");
                        BridgeTest.Click(card,"done0");BridgeTest.Click(card,"prompts");
                    });
                    Step();break;
                case 13:
                    if(!desk.Visible)return;
                    BridgeTest.Expect(library.Snapshot.Tasks[0].Checked(DeskBook.DateKey(DateTime.Now)),"desktop checkbox persisted");
                    desk.OnTestUi((view,notes)=>{
                        BridgeTest.Expect(view.TabIndexNow==0,"prompt entry opens from desktop");
                        BridgeTest.Click(view,"close");
                    });
                    desk.OnToday(card=>BridgeTest.Click(card,"addToday"));Step();break;
                case 14:
                    if(!desk.Visible)return;
                    desk.OnTestUi((view,notes)=>{
                        BridgeTest.Expect(view.Editor && view.TabIndexNow==3,"plus opens task editor directly");
                        BridgeTest.Click(view,"cancel");BridgeTest.Click(view,"showToday");
                    });
                    desk.OnToday(card=>BridgeTest.Expect(!card.IsVisible,"hide widget"));
                    desk.OnTestUi((view,notes)=>{BridgeTest.Click(view,"showToday");BridgeTest.Click(view,"close");});
                    desk.OnToday(card=>{
                        BridgeTest.Expect(BridgeTest.Outside(card),"restore widget");
                        BridgeTest.Click(card,"durations");BridgeTest.Click(card,"customTimer");
                    });Step();break;
                case 15:
                    if(!desk.OnTimer(dialog=>{
                        BridgeTest.Expect(BridgeTest.Outside(dialog),"custom dialog offscreen");
                        ((Controls.TextBox)dialog.Elements["focusMinutes"]).Text="５";
                        ((Controls.TextBox)dialog.Elements["breakMinutes"]).Text="17";
                        BridgeTest.Click(dialog,"startFocus");
                    }))return;
                    Step();break;
                case 16:
                    if(!timer.Active)return;
                    BridgeTest.Expect(!timer.Breaking && timer.Remain>=298 && timer.Remain<=300 && prefs.BreakLength==17,"five-minute focus from editor");
                    desk.OnToday(card=>BridgeTest.Click(card,"focus"));
                    Step();break;
                case 17:
                    if(!timer.Paused)return;
                    Menu();PickSetting(Key.CustomTimer,0);Step();break;
                case 18:
                    if(!desk.OnTimer(dialog=>{
                        BridgeTest.Expect(!dialog.Elements["startBreak"].IsVisible,"no accidental replacement of paused timer");
                        ((Controls.TextBox)dialog.Elements["focusMinutes"]).Text="125";
                        BridgeTest.Click(dialog,"saveTimer");
                    }))return;
                    Step();break;
                case 19:
                    if(prefs.FocusLength!=125)return;
                    BridgeTest.Expect(timer.Paused && prefs.TimerLength==5 && timer.Remain<=300 && prefs.BreakLength==17,"new defaults never retime a paused session");
                    desk.OnToday(card=>BridgeTest.Click(card,"stopClock"));
                    Step();break;
                case 20:
                    if(timer.Active)return;
                    desk.OnToday(card=>{BridgeTest.Click(card,"durations");BridgeTest.Click(card,"startBreak");});
                    Step();break;
                case 21:
                    if(!timer.Active)return;
                    BridgeTest.Expect(timer.Breaking && timer.Remain>1015 && prefs.FocusLength==125,"one click custom break preserves focus");
                    Save();
                    var loaded=Prefs.Read(saveTo);
                    BridgeTest.Expect(loaded.ShortBreak && loaded.BreakLength==17 && loaded.FocusLength==125 && loaded.TimerLength==17,"both durations and active session stored");
                    StopTimer();
                    var date=DateTime.Now;
                    BridgeTest.Expect(library.Commit(b=>b.Tasks.Add(new PlanItem{Id=DeskBook.Id(),Title="simultaneous",Day=DeskBook.DateKey(date),Time=date.ToString("HH:mm")})),"seed simultaneous reminder");
                    Begin(1);prefs.FocusUntil=WorkTracker.Now-1;
                    panel.Reset();Step();break;
                case 22:
                    BridgeTest.Expect(timer.Notice=="专注完成" && library.Snapshot.Tasks[1].LastAlert=="","a simultaneous task remains pending");
                    timer.Until=0;nextLibrary=0;Step();break;
                case 23:
                    if(!timer.TaskDue)return;
                    BridgeTest.Expect(timer.TaskTitle=="simultaneous" && library.Snapshot.Tasks[1].LastAlert!="","deliver task once after timer notice");
                    timer.Note("interrupted",8);
                    desk.OnToday(card=>BridgeTest.Click(card,"done1"));
                    cycle=40;entered=Now;break;
                case 40:
                    timer.Until=0;Step();break;
                case 41:
                    BridgeTest.Expect(timer.TaskDue && timer.TaskTitle=="simultaneous","unrelated task edit on Today preserves deferred reminder");
                    timer.Note("interrupted",8);Desk(3);Step();break;
                case 42:
                    if(!desk.Visible)return;
                    int row=library.Snapshot.ListDay(DateTime.Today).FindIndex(item=>item.Title=="simultaneous");
                    desk.OnTestUi((view,notes)=>{
                        BridgeTest.Click(view,"task-done"+row);BridgeTest.Click(view,"close");
                    });
                    Step();break;
                case 43:
                    BridgeTest.Expect(library.Snapshot.Tasks[1].Checked(DeskBook.DateKey(DateTime.Now)),"task completed through the workspace");
                    timer.Until=0;Step();break;
                case 44:
                    BridgeTest.Expect(!timer.TaskDue,"completed task is not replayed after an interruption");
                    desk.OnToday(card=>BridgeTest.Click(card,"customTimer"));
                    cycle=24;entered=Now;break;
                case 24:
                    if(!desk.OnTimer(dialog=>{
                        BridgeTest.Click(dialog,"autoCycle");
                        ((Controls.TextBox)dialog.Elements["focusMinutes"]).Text="35";
                        ((Controls.TextBox)dialog.Elements["breakMinutes"]).Text="7";
                        ((Controls.TextBox)dialog.Elements["longBreakMinutes"]).Text="18";
                        ((Controls.TextBox)dialog.Elements["longBreakEvery"]).Text="２";
                        BridgeTest.Click(dialog,"startFocus");
                    }))return;
                    Step();break;
                case 25:
                    if(!timer.Active)return;
                    BridgeTest.Expect(prefs.AutoCycle && prefs.LongBreakEvery==2 && prefs.TimerLength==35 && !timer.Breaking,"auto plan crosses the UI thread intact");
                    DispatchDesk(DeskAction.StartLongBreak,new TimerPlan(5,1,10,1,true));
                    prefs.FocusUntil=WorkTracker.Now;Step();break;
                case 26:
                    if(!timer.Breaking)return;
                    BridgeTest.Expect(timer.Kind==TimerKind.Break && prefs.TimerLength==7 && prefs.CompletedFocus==1,"short break and no stale double start");
                    desk.OnToday(card=>{
                        BridgeTest.Expect(card.Running && card.ClockText.StartsWith("0") && card.Elements.ContainsKey("skipBreak"),"auto break updates today");
                        BridgeTest.Click(card,"skipBreak");
                    });
                    Step();break;
                case 27:
                    if(timer.Breaking)return;
                    BridgeTest.Expect(prefs.CompletedFocus==1 && prefs.TimerLength==35,"skip short break from today");
                    prefs.FocusUntil=WorkTracker.Now;Step();break;
                case 28:
                    if(!timer.Breaking)return;
                    BridgeTest.Expect(timer.Kind==TimerKind.LongBreak && prefs.TimerLength==18 && prefs.CompletedFocus==2,"second phase earns a long break");
                    Save();
                    var config=Prefs.Read(saveTo);
                    BridgeTest.Expect(config.AutoCycle && config.LongBreak && config.CompletedFocus==2 && config.LongBreakEvery==2 &&
                        config.TimerLength==18 && config.FocusUntil==prefs.FocusUntil,"host restores active long break from storage");
                    Menu();PickSetting(Key.SkipBreak,0);
                    BridgeTest.Expect(!timer.Breaking && prefs.CompletedFocus==0 && prefs.TimerLength==35,"skip long break from settings");
                    PickSetting(Key.Stop,0);
                    BridgeTest.Expect(!timer.Active && prefs.AutoCycle,"stop clears running group, keeps auto choice");
                    menu.CloseNow();
                    Step();break;
                case 29:
                    desk.OnToday(card=>{
                        BridgeTest.Click(card,"durations");
                        BridgeTest.Click(card,"startLongBreak");
                    });
                    Step();break;
                case 30:
                    if(!timer.Active)return;
                    BridgeTest.Expect(timer.Kind==TimerKind.LongBreak && prefs.TimerLength==18 && prefs.CompletedFocus==0,"direct long break from today does not credit a focus");
                    desk.OnToday(card=>BridgeTest.Click(card,"customTimer"));Step();break;
                case 31:
                    if(!desk.OnTimer(dialog=>{
                        BridgeTest.Expect(!dialog.Elements["startLongBreak"].IsVisible && !dialog.Elements["startFocus"].IsVisible,"running plan can only be edited for later");
                        BridgeTest.Click(dialog,"manualCycle");
                        BridgeTest.Click(dialog,"saveTimer");
                    }))return;
                    Step();break;
                case 32:
                    if(prefs.AutoCycle)return;
                    BridgeTest.Expect(timer.Kind==TimerKind.LongBreak && prefs.TimerLength==18,"disabling automatic mode preserves the active phase");
                    StopTimer();
                    Menu();timer.Due("existing task");
                    using(var held=new FileStream(saveTo,FileMode.Open,FileAccess.Read,FileShare.None)){
                        menu.Dirty=false;
                        Save();
                        BridgeTest.Expect(menu.Dirty && menu.View.HeaderStatus=="设置未保存" && changedSettings &&
                            saveAt>Now+10 && timer.TaskDue,"settings signal a locked preference file without replacing a task");
                        timer.DismissTask();
                        Save();
                        BridgeTest.Expect(menu.View.HeaderStatus=="设置未保存","failed retry keeps persistent settings warning");
                    }
                    menu.Dirty=false;Save();
                    BridgeTest.Expect(menu.Dirty && menu.View.HeaderStatus=="提示词" && !changedSettings,"successful save removes warning without reopening settings");
                    menu.CloseNow();
                    BridgeTest.Expect(recoveries==0 && pet.Errors+panel.Errors==0,"no rendering faults");
                    Desk(0);Step();break;
                case 33:
                    if(!desk.Visible)return;
                    desk.OnTestUi((view,notes)=>{
                        BridgeTest.Click(view,"create");
                        ((Controls.TextBox)view.Elements["content"]).Text="save before exiting";
                    });
                    Step();Menu();PickSetting(Key.Exit,0);break;
                case 34:
                    desk.OnTestUi((view,notes)=>{
                        BridgeTest.Expect(view.DirtyEditor && view.Elements["cancelDialog"].IsVisible,"application exit offers cancel with a draft");
                        BridgeTest.Click(view,"cancelDialog");
                        BridgeTest.Expect(view.DirtyEditor && ((Controls.TextBox)view.Elements["content"]).Text=="save before exiting","cancel application exit restores editing");
                    });
                    Step();Menu();PickSetting(Key.Exit,0);break;
                case 35:
                    desk.OnTestUi((view,notes)=>BridgeTest.Click(view,"confirm"));
                    Step();break;
            }
        }
    }
}
