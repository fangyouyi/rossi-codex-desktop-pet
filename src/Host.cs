using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace Rossi
{
    internal sealed partial class Host : ApplicationContext
    {
        readonly Layer pet=new Layer();
        readonly Motion motion=new Motion();
        readonly Attention attention=new Attention();
        readonly Inbox inbox=new Inbox();
        readonly Stopwatch time=Stopwatch.StartNew();
        readonly Prefs prefs;
        readonly ClockState timer;
        readonly SessionMonitor monitor;
        readonly Painter artist=new Painter();
        readonly Island panel;
        readonly NotifyIcon tray;
        readonly Icon icon;
        readonly FrameClock clock;
        readonly string saveTo;
        readonly Random random=new Random();
        readonly bool testing;
        volatile bool locked,suspended,closing;
        volatile bool screensChanged;
        Screen screen;
        Rectangle limits,workArea;
        Point anchor,origin;
        Size pixels;
        float scale,dpi;
        bool pass,hidden,full,paused,dirty=true,drifting,dim,drag,pressed,preview,playRun,changedSettings;
        double nextInspect,saveAt,last,poseAt,lastDraw=-20,forecast=-1,lockedAt,manualStart,manualUntil,lastTouch;
        bool libraryPaused,saveWarning,settingsOverFull;
        double nextCoverage;
        bool fullscreenVideo;
        int restorePinned=-1;
        int lastRate,displayHz=60;
        double nextRoam,walkStart,walkLength,lastPointTime,lastPress;
        double xVelocity,yVelocity,startX,distance;
        double walkPhase;
        float walkAmount;
        int successes,failures;
        WorkInfo inspected;
        Point down,dragOrigin,lastPoint;
        ActionKind activity=ActionKind.Disconnected;
        Pose pose=Pose.Rest,manual=Pose.Rest;
        long frames,updates,recoveries;
        int faults,focusAlerts;
        bool isQuiet;
        double Now {get{return time.Elapsed.TotalSeconds;}}
        internal Host(string settingsFile,string root,bool verification)
        {
            saveTo=settingsFile;testing=verification;
            prefs=Prefs.Read(saveTo);dim=prefs.Dim;
            timer=new ClockState(prefs);
            if(prefs.Recovered)timer.Note("设置异常，已隐藏标题",12);
            monitor=new SessionMonitor(root,""){ShowTitles=prefs.Titles,ShowPreviews=prefs.ShowPreviews && prefs.Titles};
            pet.Text="洛茜 · Rossi";
            pet.TopMost=prefs.Top;
            pet.MouseDown+=MouseDown;
            pet.MouseUp+=MouseUp;
            pet.MouseMove+=MouseMove;
            pet.MouseCaptureChanged+=(s,e)=>{if(!pet.Capture && pressed && drag && Control.MouseButtons==MouseButtons.None)EndDrag(Cursor.Position);};
            pet.MouseEnter+=(s,e)=>Wake();
            pet.MouseLeave+=(s,e)=>Wake();
            pet.Wheel+=Zoom;
            var hwnd=pet.Handle;
            var defaultScreen=Screen.PrimaryScreen;
            var area=defaultScreen.WorkingArea;
            anchor=new Point(prefs.X,prefs.Y);
            if(prefs.X==Int32.MinValue || prefs.Y==Int32.MinValue || !Screen.FromPoint(anchor).Bounds.Contains(anchor))
                anchor=new Point(area.Right-(testing?246:189),area.Bottom-41);
            screen=Screen.FromPoint(anchor);
            pet.Go(anchor);
            Measure(true);
            // Initial work pose is prepared before any surface is shown.
            // Power saver loads the optional reverse view on demand.
            pet.Clear(pixels);
            artist.PrimeTyping(pet.Surface,scale,prefs.Gaze && prefs.WatchCodex && !prefs.Eco &&
                SystemInformation.PowerStatus.PowerLineStatus!=PowerLineStatus.Offline);
            panel=new Island(inbox,prefs,timer,motion,Wake,Menu,InboxChanged);
            InitLibrary();
            panel.ShowTasks=()=>Desk(3);
            panel.PetHandle=hwnd;
            panel.Apply(false);
            icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            tray=new NotifyIcon{Icon=icon,Text="洛茜",Visible=!testing};
            InitShots();UpdateTip();
            tray.MouseClick+=(s,e)=>{
                if(e.Button==MouseButtons.Middle){StartCapture();return;}
                if(e.Button==MouseButtons.Right)Menu();
                if(e.Button==MouseButtons.Left)TrayClick((Control.ModifierKeys&Keys.Control)!=0);
            };
            tray.MouseDoubleClick+=(s,e)=>{if(e.Button==MouseButtons.Left)ShowAgain(false);};
            if(!prefs.Gaze)attention.Idle();
            nextRoam=Now+random.Next(50,92);
            SystemEvents.SessionSwitch+=Session;
            SystemEvents.PowerModeChanged+=Power;
            SystemEvents.DisplaySettingsChanged+=Display;
            Application.ApplicationExit+=End;
            Application.ThreadException+=OnException;
            monitor.Changed+=Signal;
            clock=new FrameClock(pet,Tick);
            monitor.Start();
            clock.Next(1);
        }
        void TrayClick(bool chats)
        {
            if(PreferencesOpen)menu.CloseNow();
            if(hidden || pass){ShowAgain(false);return;}
            if(!chats)Desk(0);
            else if(panel.Held)panel.Pin(false);
            else panel.FromOutside(Now);
        }
        internal void Wake(){if(clock!=null && !closing)clock.Next(.8);}
        void Signal(WorkInfo info){Wake();}
        void Session(object s,SessionSwitchEventArgs e)
        {
            switch(e.Reason)
            {
                case SessionSwitchReason.SessionLock:
                case SessionSwitchReason.RemoteDisconnect:
                case SessionSwitchReason.ConsoleDisconnect: locked=true;break;
                case SessionSwitchReason.SessionUnlock:
                case SessionSwitchReason.RemoteConnect:
                case SessionSwitchReason.ConsoleConnect:locked=false;screensChanged=true;break;
            }
            Wake();
        }
        void Power(object s,PowerModeChangedEventArgs e)
        {
            if(e.Mode==PowerModes.Suspend)suspended=true;
            if(e.Mode==PowerModes.Resume){suspended=false;screensChanged=true;}
            Wake();
        }
        void Display(object s,EventArgs e){screensChanged=true;Wake();}
        void Begin(int minutes,TimerKind kind=TimerKind.Focus)
        {
            timer.Begin(minutes,kind);
            panel.Pulse(Now);
            SettingsChanged();
        }
        void StopTimer()
        {
            timer.Cancel();
            panel.Pulse(Now);
            SettingsChanged();
        }
        void SkipBreak()
        {
            if(!timer.SkipBreak())return;
            panel.Pulse(Now);
            SettingsChanged();
        }
        void InboxChanged(){UpdateTip();dirty=true;Wake();}
        void SettingsChanged()
        {
            monitor.ShowTitles=prefs.Titles;monitor.ShowPreviews=prefs.ShowPreviews && prefs.Titles;
            if(menu!=null)menu.Dirty=true;
            nextLibrary=0;
            changedSettings=true;saveAt=Now+.54;dirty=true;
            panel.Dirty=true;Wake();
        }
        void Save()
        {
            if(!playRun && !drag){prefs.X=anchor.X;prefs.Y=anchor.Y;}
            bool failedBefore=prefs.SaveFailed;
            bool saved=prefs.Save(saveTo);
            if(menu!=null && failedBefore!=prefs.SaveFailed)menu.Dirty=true;
            if(saved){
                changedSettings=saveWarning=false;
                if(failedBefore){timer.ClearStorageWarning();panel.Dirty=true;}
                return;
            }
            changedSettings=true;saveAt=Now+15;
        }
        static int Fit(int value,int lower,int upper){return Math.Max(lower,Math.Min(upper,value));}
        Point Constrain(Point p){return new Point(Fit(p.X,limits.Left,limits.Right),Fit(p.Y,limits.Top,limits.Bottom));}
        void Measure(bool reposition)
        {
            screen=testing?Screen.PrimaryScreen:Screen.FromPoint(anchor);
            displayHz=Win.DisplayHz(screen.DeviceName);
            var box=screen.WorkingArea;
            if(testing)
            {
                // Exercise real window composition without placing a second pet
                // on the person's desktop or accepting any real mouse input.
                var whole=SystemInformation.VirtualScreen;
                box.Location=new Point(whole.Left-box.Width-800,whole.Top);
                if(!box.Contains(anchor))
                    anchor=new Point(box.Right-246,box.Bottom-41);
            }
            workArea=box;
            dpi=Win.Dpi(pet.Handle);
            scale=Math.Min(prefs.Size*dpi/188f,Math.Min((box.Width-12)/192f,(box.Height-30)/224f));
            scale=Math.Max(.35f,scale);
            pixels=new Size((int)Math.Ceiling(Painter.W*scale),(int)Math.Ceiling(Painter.H*scale));
            limits=Rectangle.FromLTRB(box.Left+(int)(76*scale)+2,box.Top+(int)(204*scale)+3,
                  box.Right-(int)(76*scale)-2,box.Bottom-(int)(9*scale)-3);
            if(reposition){anchor=Constrain(anchor);motion.Position(anchor);drifting=false;}
            dirty=true;
        }
        void Zoom(int delta)
        {
            if(pass || drag || delta==0)return;
            AnimateSize(Fit(prefs.Size+Math.Sign(delta)*14,120,380));
        }
        void AnimateSize(int size)
        {
            prefs.Size=size;Measure(true);SettingsChanged();
        }
        internal void ShowAgain(bool reset)
        {
            hidden=pass=false;
            if(reset){
                var box=Screen.FromPoint(Cursor.Position).WorkingArea;
                anchor=new Point(box.Right-189,box.Bottom-41);
                playRun=drag=pressed=false;
            }
            pet.Passthrough(false);panel.Apply(false);
            Measure(true);panel.Pulse(Now);UpdateTip();
            SettingsChanged();
        }
        void MouseDown(object sender,MouseEventArgs e)
        {
            if(pass)return;
            if(e.Button==MouseButtons.Right && (Control.ModifierKeys&(Keys.Control|Keys.Shift))==0){desk.Prime();return;}
            if(PreferencesOpen && e.Button==MouseButtons.Left)menu.CloseNow();
            if(e.Button==MouseButtons.Middle && inbox.Rows.Count>0){panel.OpenChat(inbox.Rows[0]);return;}
            if(e.Button!=MouseButtons.Left)return;
            StopWalk();drifting=false;
            pressed=true;drag=false;
            lastPoint=down=Cursor.Position;
            dragOrigin=anchor;
            lastPointTime=lastTouch=Now;
            xVelocity=yVelocity=0;
            pet.Capture=true;
            Wake();
        }
        void MouseMove(object sender,MouseEventArgs e)
        {
            if(!pressed || pass)return;
            var p=Cursor.Position;
            double now=Now;
            if(!drag && Math.Abs(p.X-down.X)+Math.Abs(p.Y-down.Y)>4*dpi)
            {
                drag=true;preview=false;manualUntil=0;panel.Reset();
            }
            if(!drag)return;
            double dt=now-lastPointTime;
            if(dt>=.006 && p!=lastPoint)
            {
                double weight=1-Math.Exp(-dt*31);
                xVelocity+=((p.X-lastPoint.X)/dt-xVelocity)*weight;
                yVelocity+=((p.Y-lastPoint.Y)/dt-yVelocity)*weight;
                lastPoint=p;lastPointTime=now;
            }
            Point candidate=new Point(dragOrigin.X+p.X-down.X,dragOrigin.Y+p.Y-down.Y);
            if(!screen.Bounds.Contains(candidate)){
                var next=Screen.FromPoint(candidate);
                if(next.DeviceName!=screen.DeviceName){anchor=candidate;Measure(false);}
            }
            anchor=Constrain(candidate);
            motion.Lean.Goal=Math.Min(7,Math.Max(-7,xVelocity*.007));
            Position();
            if(pet.Visible)pet.Go(origin);
            Wake();
        }
        void Position()
        {
            origin=new Point(anchor.X-pixels.Width/2,anchor.Y-(int)Math.Round(Painter.Boot*scale));
        }
        void MouseUp(object sender,MouseEventArgs e)
        {
            if(pass)return;
            if(e.Button==MouseButtons.Right){
                if((Control.ModifierKeys&Keys.Control)!=0)Menu();
                else if((Control.ModifierKeys&Keys.Shift)!=0)StartCapture();
                else Desk(0);
                return;
            }
            if(!pressed || e.Button!=MouseButtons.Left)return;
            if(drag){EndDrag(Cursor.Position);return;}
            pressed=false;pet.Capture=false;
            var now=Now;
            if(now-lastPress<=.34 && lastPress>0){panel.Pin(false);StartWalk(true);lastPress=0;}
            else{
                lastPress=now;
                panel.Peek();
                if(activity==ActionKind.Rest || activity==ActionKind.Disconnected){
                    if(e.Y<145*scale)Play(Pose.Pat,1.55,false);
                    else Play(Pose.Wave,1.6,false);
                }
            }
        }
        void EndDrag(Point p)
        {
            bool moved=drag;
            pressed=drag=false;
            pet.Capture=false;
            if(!moved)return;
            double decay=Math.Exp(-Math.Max(0,Now-lastPointTime-.021)*29);
            motion.Release(anchor,xVelocity*decay,yVelocity*decay,limits);
            drifting=true;SettingsChanged();
        }
        void Play(Pose value,double length,bool sample)
        {
            StopWalk();
            manual=value;manualStart=lastTouch=Now;manualUntil=Now+length;
            nextRoam=Now+random.Next(55,105);preview=sample;
            dirty=true;Wake();
        }
        void StartWalk(bool requested)
        {
            StopWalk();
            double amount=Math.Min(2*60.2*scale,(limits.Width)*.48);
            int left=anchor.X-limits.Left,right=limits.Right-anchor.X;
            bool goRight=left<amount || (right>=amount && random.Next(2)==0);
            distance=(goRight?1:-1)*Math.Min(amount,goRight?right:left);
            if(Math.Abs(distance)<30)return;
            startX=anchor.X;walkStart=Now;walkLength=2*Painter.StepCycle+.18;
            walkAmount=0;walkPhase=0;
            if(requested)lastTouch=Now;
            playRun=true;preview=false;manualUntil=0;
            nextRoam=Now+random.Next(65,110);dirty=true;Wake();
        }
        void StopWalk()
        {
            if(playRun){playRun=false;motion.Position(anchor);SettingsChanged();}
        }
        static bool SameRows(Entry[] left,Entry[] right)
        {
            if(left==right)return true;
            if(left.Length!=right.Length)return false;
            for(int i=0;i<left.Length;i++){
                var a=left[i];var b=right[i];
                if(a.Id!=b.Id || a.Mode!=b.Mode || a.Title!=b.Title || a.Preview!=b.Preview ||
                   a.Step!=b.Step || a.StepAt!=b.StepAt || a.Commands!=b.Commands || a.Changes!=b.Changes ||
                   a.Changed!=b.Changed || a.Started!=b.Started || a.Approval!=b.Approval ||
                   a.Historical!=b.Historical || a.Order!=b.Order)return false;
            }
            return true;
        }
        internal static bool SameDisplay(WorkInfo a,WorkInfo b)
        {
            return a==b || (a!=null && b!=null && a.Revision==b.Revision && a.Mode==b.Mode &&
                a.Online==b.Online && a.Active==b.Active && a.Waiting==b.Waiting && a.Reviews==b.Reviews &&
                a.Successes==b.Successes && a.Failures==b.Failures &&
                SameRows(a.Entries,b.Entries) && SameRows(a.Recent,b.Recent));
        }
        void CheckMonitor(double now)
        {
            var v=monitor.Current;
            if(v==inspected)return;
            bool updated=!SameDisplay(v,inspected);
            inspected=v;
            if(!updated)return;
            bool completed=v.Successes>successes || v.Failures>failures;
            successes=v.Successes;failures=v.Failures;
            bool switched=activity!=v.Mode;
            inbox.Update(v);
            activity=v.Mode;
            panel.Dirty=true;
            if(completed || switched)panel.Pulse(now);
            if(switched || completed){
                lastTouch=now;StopWalk();manualUntil=0;preview=false;
                dirty=true;
                nextRoam=now+random.Next(48,86);
                if(switched)motion.Lean.Velocity+=(activity==ActionKind.Finished?-21:12);
            }
            if(completed){panel.Arrived(now);nextCoverage=0;}
            UpdateTip();
        }
        void UpdateTip()
        {
            string tip="洛茜";
            if(inbox.AttentionCount>0)tip+=" · "+inbox.AttentionCount+" 条提醒";
            else if(inbox.Status.Active>0)tip+=" · "+inbox.Status.Active+" 个对话";
            if(!pass && !hidden)tip+="  ·  左键提示词，右键设置";
            if(pass)tip+="  ·  点击恢复交互";
            if(hidden)tip+="  ·  点击显示";
            if(!testing)tip+=shortcutBusy?"  ·  截图键已占用":"  ·  中键截图";
            if(tip.Length>63)tip=tip.Substring(0,63);
            if(tray.Text!=tip)tray.Text=tip;
        }
        static Pose Linked(ActionKind state)
        {
            switch(state)
            {
                case ActionKind.Working:return Pose.Work;
                case ActionKind.Waiting:return Pose.Wait;
                case ActionKind.Reviewing:return Pose.Check;
                case ActionKind.Failed:return Pose.Sad;
                case ActionKind.Finished:return Pose.Done;
                case ActionKind.Stopped:return Pose.Think;
                default:return Pose.Rest;
            }
        }
        bool Track(Point cursor,double now,double dt,Pose goal)
        {
            bool working=goal==Pose.Work;
            bool demo=preview && manual==Pose.Look && now<manualUntil;
            if(pass || (!prefs.Gaze && !demo) || (preview && !demo) || drag || playRun){
                attention.Idle();return false;
            }
            var eye=working?artist.lap.EyeAt(anchor,scale,attention.FacingLeft):
                (goal==Pose.Wait || goal==Pose.Think)?artist.comfort.BookEyeAt(anchor,scale):new Point(anchor.X,anchor.Y-(int)(101*scale));
            var target=prefs.WatchCodex && !testing && !demo?attention.Window.Get(now):Rectangle.Empty;
            attention.Sample(cursor,eye,scale,target,now,dt,working,panel.Open || demo,anchor.X);
            return attention.Focus!=Interest.None;
        }
        Scene Choose(double now,double dt,Point mouse)
        {
            Pose goal=Linked(activity);
            bool awake=goal!=Pose.Rest || panel.Open || PreferencesOpen ||
                (!pass && Math.Abs(mouse.X-anchor.X)<100*scale && Math.Abs(mouse.Y-anchor.Y+96*scale)<125*scale);
            bool track=Track(mouse,now,dt,goal);
            if(track && attention.Focus==Interest.Mouse && attention.Fast && now-lastTouch>164)lastTouch=now;
            if(drag)goal=Pose.Carry;
            else if(now<manualUntil)goal=manual;
            else{
                preview=false;
                if(!awake && prefs.AutoNap && now-lastTouch>170)goal=Pose.Nap;
                if(!awake && !playRun && !pressed && !prefs.Stay && !pass && now>=nextRoam && goal==Pose.Rest && !timer.Active)
                    StartWalk(false);
                if(playRun)
                {
                    double walkElapsed=Math.Max(0,Math.Min(walkLength,now-walkStart));
                    const double ease=.18;
                    double end=walkLength-walkElapsed;
                    walkPhase=walkElapsed<ease?walkElapsed*walkElapsed/(2*ease):end<ease?
                        walkLength-ease-end*end/(2*ease):walkElapsed-ease*.5;
                    double u=walkPhase/(walkLength-ease);
                    walkAmount=Glass.Ease((float)(Math.Min(walkElapsed,end)/ease));
                    anchor.X=Fit((int)Math.Round(startX+u*distance),limits.Left,limits.Right);
                    goal=distance<0?Pose.West:Pose.East;
                    if(end<=0){StopWalk();goal=Linked(activity);}
                }
                else if(!pressed && goal==Pose.Rest && track && (now-lastTouch>.25 || panel.Open))goal=Pose.Look;
            }
            if(goal!=pose){pose=goal;poseAt=now;dirty=true;}
            double elapsed=playRun?walkPhase:(manualUntil>now && !drag?now-manualStart:now-poseAt);
            var s=new Scene {Pose=goal,Time=elapsed,Now=now,Lean=(float)motion.Lean.Value};
            if(playRun){s.FootBlend=true;s.WalkAmount=walkAmount;}
            bool demo=preview && manual==Pose.Look && now<manualUntil;
            if(!pass && !drag && !playRun && (demo || (prefs.Gaze && !preview && now>=manualUntil)) &&
                (goal==Pose.Rest || goal==Pose.Look || goal==Pose.Work || goal==Pose.Wait || goal==Pose.Think || goal==Pose.Check))
                attention.Apply(ref s,goal==Pose.Work);
            return s;
        }
        int InteractionRate {get{return isQuiet?30:prefs.FrameLimit==60?displayHz:Math.Min(30,displayHz);}}
        // Hold a regular submultiple of the monitor rate while the fingers
        // move. Keep high-refresh tracking for direct pointer interaction.
        internal static int KeyRate(int hz,int cap,bool saver,float activity)
        {
            if(saver)return activity<.1f?12:17;
            if(activity<.1f)return Math.Min(24,cap);
            if(cap<=30)return Math.Min(hz,30);
            if(hz>=132)return Math.Min(60,(hz+1)/3);
            if(hz>=84)return Math.Min(60,(hz+1)/2);
            return Math.Min(60,hz);
        }
        int Rate(Scene s)
        {
            if(s.Continuous && attention.Fast)return InteractionRate;
            if(drag || drifting || motion.Lean.Moving || playRun || s.Pose==Pose.Jump || s.Pose==Pose.Wave || s.Pose==Pose.Snack ||
                s.Pose==Pose.Pat || s.Pose==Pose.Done || s.Pose==Pose.Carry || s.Pose==Pose.East || s.Pose==Pose.West)
                return isQuiet?30:prefs.FrameLimit;
            if(s.Pose==Pose.Nap && s.Time>.65){
                double u=s.Time/ComfortRig.NapTime%1;
                return (u>=.595 && u<=.86)?(isQuiet?12:Math.Min(30,prefs.FrameLimit)):(isQuiet?5:10);
            }
            if(s.Pose==Pose.Work && (!isQuiet || !Painter.NearBlink(s.Now)))
                return KeyRate(displayHz,prefs.FrameLimit,isQuiet,Painter.TypingStrength(s.Time));
            if(Painter.NearBlink(s.Now) || s.Time<.42)return isQuiet?24:prefs.FrameLimit;
            if(s.Pose==Pose.Check || s.Pose==Pose.Tea)return isQuiet?18:30;
            if(s.Pose==Pose.Wait || s.Pose==Pose.Think)return isQuiet?14:Math.Min(30,prefs.FrameLimit);
            return isQuiet?9:16;
        }
        bool Inspect(double now)
        {
            if(screensChanged || now>=nextInspect)
            {
                if(screensChanged){screensChanged=false;if(menu!=null)menu.CloseNow();Measure(true);panel.Reset();RecoverPins();}
                nextInspect=now+1.05;
                nextCoverage=0;
                bool onBattery=SystemInformation.PowerStatus.PowerLineStatus==PowerLineStatus.Offline;
                isQuiet=prefs.Eco || onBattery;
                if(Math.Abs(dpi-Win.Dpi(pet.Handle))>.01f)Measure(true);
                if(!testing && Single.Commands(this))return true;
            }
            if(now>=nextCoverage){
                nextCoverage=now+.155;
                CoverageKind coverage=prefs.Fullscreen && !testing
                    ?WindowCoverage.Classify(Win.GetForegroundWindow(),screen.Bounds,screen.WorkingArea,
                        inbox.Results.Count>0 && !hidden && !locked && !suspended && !pass)
                    :CoverageKind.None;
                full=coverage!=CoverageKind.None;
                fullscreenVideo=coverage==CoverageKind.Video;
            }
            if(!full)settingsOverFull=false;
            bool wasPaused=paused;
            paused=hidden || locked || suspended || full;
            if(hidden || locked || suspended)restorePinned=-1;
            if(paused && !wasPaused)
            {
                if(panel.Held && full && !hidden && !locked && !suspended)restorePinned=panel.Scroll;
                if(pet.Visible)pet.Hide();
                panel.Reset();
                lockedAt=now;dirty=true;StopWalk();
            }
            panel.CoveredResult(now,full,fullscreenVideo,hidden || locked || suspended || pass || (full && PreferencesOpen));
            if(!paused && wasPaused){
                if(restorePinned>=0 && !PreferencesOpen && !pass){
                    panel.Pin(true);panel.ScrollBy(restorePinned);
                }
                restorePinned=-1;
                if(now-lockedAt>90){lastTouch=now;timer.RestartStanding();}
                nextRoam=now+random.Next(46,90);dirty=true;forecast=-1;
            }
            return paused;
        }
        void Tick()
        {
            if(closing)return;
            double start=Now;
            try{
                double dt=last>0?Math.Max(0,start-last):.016;
                last=start; updates++;
                if(changedSettings && start>=saveAt && !drifting && !drag)Save();
                if(ShotTick())return;
                if(!testing || monitor.Current.Online)CheckMonitor(start);
                TestHooks(start);
                if(closing)return;
                bool idle=Inspect(start);
                if(closing)return;
                // Do not consume a new task reminder on the same tick that
                // would immediately replace it with a timer completion.
                ReconcileReminder();
                // A maximized browser can be the user's actual focus activity.
                // Continue opted-in cycles quietly. Sleep/lock still use the
                // existing overdue handling instead of counting unattended time.
                if(full && !hidden && !locked && !suspended && prefs.AutoCycle &&
                   prefs.FocusUntil>0 && WorkTracker.Now>=prefs.FocusUntil && timer.Check(WorkTracker.Now)){
                    SettingsChanged();
                }
                if(!idle && timer.Check(WorkTracker.Now)){
                    if(activity==ActionKind.Rest || activity==ActionKind.Disconnected){
                        if(timer.Standing)Play(Pose.Wave,1.85,false);else Play(Pose.Tea,4.4,false);
                    }
                    focusAlerts++;panel.Pulse(start);SettingsChanged();
                }
                RefreshLibrary(start,idle!=libraryPaused);
                libraryPaused=idle;
                // The strip is hidden while settings are open. Leave a
                // persistent status there and defer this transient until free.
                if(prefs.SaveFailed && !saveWarning && !idle && !PreferencesOpen && timer.Notice.Length==0){
                    saveWarning=true;timer.WarnStorage();panel.Pulse(start);
                }
                if(PreferencesOpen){
                    if(locked || suspended || (full && !settingsOverFull))menu.CloseNow();
                    else menu.Update(dt);
                }
                if(idle){
                    if(panel.ShowingResult){
                        panel.Update(start,Math.Min(.065,dt),Cursor.Position,workArea,anchor,0,dpi,false,false);
                        clock.Next(panel.Moving?16:45);
                    }else clock.Next(PreferencesOpen?(menu.Moving?16:29):full && !hidden && !locked && !suspended?170:1150);
                    return;
                }
                if(drifting)
                {
                    anchor=motion.Advance(dt,limits);
                    if(!(motion.X.Moving || motion.Y.Moving)){drifting=false;SettingsChanged();}
                }
                else motion.Lean.Advance(dt);
                var mouse=Cursor.Position;
                SampleTestPointer(start,ref mouse);
                Scene s=Choose(start,dt,mouse);
                Position();
                int rate=Rate(s);
                double period=1.0/rate;
                bool need=dirty || !pet.Visible || start+.00125>=forecast || rate>lastRate;
                lastRate=rate;
                if(need)
                {
                    pet.Clear(pixels);
                    artist.Render(pet.Surface,s,scale);
                    pet.Present(origin,dim?(byte)165:(byte)255);
                    if(dirty || forecast<start-period*.72 || forecast>start+.002)forecast=start;
                    forecast+=period;
                    lastDraw=start;frames++;dirty=false;
                }
                else if(pet.ActualBounds.Location!=origin)pet.Go(origin);
                pet.CheckBand(prefs.Top);
                panel.Update(start,Math.Min(.065,dt),mouse,workArea,anchor,(int)Math.Round(194*scale),dpi,pass,drag || PreferencesOpen || playRun);
                double due=forecast;
                if(panel.Moving || (PreferencesOpen && menu.Moving))due=Math.Min(due,start+1.0/Math.Min(90,InteractionRate));
                else if(panel.Tracking || PreferencesOpen)due=Math.Min(due,start+(PreferencesOpen?.022:.014));
                PostFrame(start,s);
                faults=0;
                if(!closing)clock.Next(Math.Max(.7,(due-Now)*1000));
            }catch(Exception ex){Recover(ex);}
        }
        void OnException(object sender,ThreadExceptionEventArgs e){Recover(e.Exception);}
        void Recover(Exception ex)
        {
            if(closing)return;
            recoveries++;faults++;
            Single.Log(ex);
            if(faults>4){ExitThread();return;}
            dirty=true;screensChanged=true;clock.Next(180*faults);
        }
        partial void SampleTestPointer(double now,ref Point mouse);
        partial void TestHooks(double now);
        partial void PostFrame(double now,Scene s);
        void End(object sender,EventArgs e){Shutdown();}
        internal void RequestQuit(){
            if(closing)return;
            CancelShots();
            if(menu!=null)menu.CloseNow();
            if(desk==null || !desk.CheckBeforeQuit())ExitThread();
        }
        protected override void ExitThreadCore(){Shutdown();base.ExitThreadCore();}
        protected override void Dispose(bool disposing){if(disposing)Shutdown();base.Dispose(disposing);}
        void Shutdown()
        {
            if(closing)return;closing=true;
            Application.ApplicationExit-=End;Application.ThreadException-=OnException;
            SystemEvents.SessionSwitch-=Session;SystemEvents.PowerModeChanged-=Power;SystemEvents.DisplaySettingsChanged-=Display;
            monitor.Changed-=Signal;clock.Dispose();monitor.Dispose();
            DisposeShots();
            if(changedSettings)Save();
            tray.Visible=false;tray.Dispose();icon.Dispose();
            if(desk!=null)desk.Dispose();
            if(menu!=null)menu.Dispose();
            panel.Dispose();pet.Dispose();artist.Dispose();
        }
    }
}
