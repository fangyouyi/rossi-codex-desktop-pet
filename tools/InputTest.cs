using System;
using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;
using System.IO;
namespace Rossi
{
    internal static class InputTest
    {
        internal static int failed,checks;
        [STAThread] static int Main()
        {
            Win.Init();Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
            string d=Path.GetFullPath("QA/Controls-"+Guid.NewGuid().ToString("N").Substring(0,7));
            Directory.CreateDirectory(d);
            var p=new Prefs{Fullscreen=false,Titles=false,ShowIdle=false};
            p.Save(Path.Combine(d,"prefs.json"));
            using(var host=new Host(Path.Combine(d,"prefs.json"),Path.Combine(d,"absent"),true))
            {Application.Run(host);}
            Console.WriteLine("Checks="+checks+" failures="+failed);
            return failed==0?0:1;
        }
    }

    internal sealed partial class Host
    {
        int scenario;
        double entered;
        void Expect(bool value,string label)
        {
            if(!value)InputTest.failed++;
            InputTest.checks++;
            Console.WriteLine((value?"PASS ":"FAIL ")+label);
        }
        void Click(Key key)
        {
            if(!menu.View.Targets.ContainsKey(key)){
                Expect(false,"missing "+key);return;
            }
            var position=menu.Midpoint(key);
            if(menu.At(position)!=key){Expect(false,"overlap "+key);return;}
            menu.Move(position);menu.Press(position);menu.Release(position);
            if(!closing)menu.Update(.03);
        }
        void OpenView(int tab)
        {
            if(!PreferencesOpen || !menu.Enabled){
                Menu();
                for(int i=0;i<16;i++)menu.Update(.035);
            }
            if(menu.View.Tab!=tab)Click((Key)((int)Key.Codex+tab));
        }
        void PreviewAction(int index)
        {
            OpenView(2);
            for(int i=0;i<SettingsView.Choices && menu.View.Option!=index;i++)Click(Key.Next);
            Click(Key.Play);
        }
        void NextStep(double now){entered=now;scenario++;}
        partial void TestHooks(double now)
        {
            if(now>31){Expect(false,"scenario timeout");ExitThread();return;}
            double elapsed=now-entered;
            if(elapsed<.32)return;
            if(scenario==0){
                Expect(pet.Visible && !panel.Presenting,"quiet at rest");
                OpenView(0);
                Expect(menu.Face.Visible && menu.Native && menu.View.Tab==0,"native preferences sheet");
                Expect(!SystemInformation.VirtualScreen.IntersectsWith(menu.Face.ActualBounds),"settings isolated");
                Expect((Win.GetWindowLong(menu.Face.Handle,-20)&Win.WS_EX_NOACTIVATE)!=0,"settings never activate");
                menu.Move(Point.Empty);menu.Outside(false,false,false);
                Expect(menu.Enabled,"leaving alone retains settings");
                Expect(menu.View.Targets.ContainsKey(Key.New) && menu.View.Targets.ContainsKey(Key.NewWeb),"two new conversation destinations");
                Expect(prefs.RevealResults,"new results expand by default");
                Click(Key.Reveal);Expect(!prefs.RevealResults,"disable arrival expansion");Click(Key.Reveal);
                Click(Key.Pointer);Expect(!prefs.WatchCodex && prefs.Gaze,"pointer only");
                Click(Key.NoLook);Expect(!prefs.Gaze,"disable gaze");
                Click(Key.AutoLook);Expect(prefs.Gaze && prefs.WatchCodex,"window + pointer");
                Click(Key.Titles);Expect(monitor.ShowTitles,"enable titles");
                Click(Key.Preview);Expect(monitor.ShowPreviews,"opt in first-line preview");
                Click(Key.Titles);Expect(!monitor.ShowTitles && !monitor.ShowPreviews && !menu.View.Targets.ContainsKey(Key.Preview),"private mode cuts off preview");
                Click(Key.Progress);Expect(prefs.ActivityDisplay==1,"opt-in progress");
                Click(Key.Quiet);Expect(prefs.QuietMode,"on demand");
                Click(Key.Alerts);Expect(prefs.ActivityDisplay==0,"alert-only default restored");
                Click(Key.Hover);Expect(!prefs.AutoOpen,"disable auto-open");Click(Key.Hover);
                Click(Key.Style);
                Click(Key.Black);Expect(prefs.Dark,"dark theme");
                Click(Key.White);Expect(!prefs.Dark,"mist theme");
                Click(Key.Top);Expect(!pet.TopMost && !panel.Face.TopMost,"topmost off");
                Click(Key.Top);Expect(pet.TopMost && panel.Face.TopMost,"topmost on");
                Click(Key.Dim);Expect(dim && prefs.Dim,"dim persistent");Click(Key.Dim);
                var start=menu.Midpoint(Key.Size);
                menu.Press(start);menu.Move(new Point(-999,start.Y));
                Expect(prefs.Size==120,"slider minimum outside track");
                menu.Move(new Point(3400,start.Y));Expect(prefs.Size==380,"slider maximum outside track");
                menu.Release(start);Expect(prefs.Size==250,"slider midpoint");
                AnimateSize(180);
                Click(Key.Normal);Expect(prefs.FrameLimit==30 && !prefs.Eco,"balanced");
                Click(Key.Economy);Expect(prefs.Eco && !menu.Native,"power saver without native blur");
                Click(Key.Fast);Expect(prefs.FrameLimit==60 && !prefs.Eco,"smooth cap");
                Click(Key.Companion);
                Expect(menu.View.Targets.ContainsKey(Key.CustomTimer),"custom timer in companion settings");
                Click(Key.Focus50);Expect(timer.Active && timer.Remain>=2999,"focus 50");
                Click(Key.PauseTimer);Expect(timer.Paused,"pause through settings");
                Click(Key.PauseTimer);Expect(!timer.Paused && timer.Active,"resume through settings");
                Click(Key.Focus45);Expect(timer.Active && timer.Remain>=2699,"focus 45");
                Click(Key.Break);Expect(timer.Breaking,"break replaces focus");
                Click(Key.Stop);Expect(!timer.Active,"timer off");
                Click(Key.Reminder);Expect(prefs.Reminder,"water reminders");Click(Key.Reminder);
                Click(Key.Stand30);Expect(prefs.StandMinutes==30,"standing every 30");
                Click(Key.StandOff);Expect(prefs.StandMinutes==0,"standing disabled");
                Click(Key.Stand60);Expect(prefs.StandMinutes==60,"standing every 60");
                Click(Key.Stand45);Expect(prefs.StandMinutes==45,"standing every 45");
                Click(Key.Roam);Expect(!prefs.Stay,"free movement");Click(Key.Roam);
                Click(Key.Nap);Expect(!prefs.AutoNap,"disable sleep");Click(Key.Nap);
                PreviewAction(1);
            }
            else if(scenario==1){
                Expect(pose==Pose.Snack,"snack");PreviewAction(2);
            }
            else if(scenario==2){
                Expect(pose==Pose.Tea,"tea");PreviewAction(7);
            }
            else if(scenario==3){
                Expect(pose==Pose.Look && preview,"direction preview");PreviewAction(3);
            }
            else if(scenario==4){
                Expect(playRun && (pose==Pose.West || pose==Pose.East),"walk gesture");
                OpenView(2);Click(Key.Live);
                PickTest();
                ShowInbox();
            }
            else if(scenario==5){
                if(elapsed<.65)return;
                Expect(!playRun && !preview,"return to real activity");
                Expect(!panel.Held && motion.Span>.995f,"tray peek is temporary");
                OpenView(0);Click(Key.Pass);Expect(pass && !menu.Showing,"mouse pass-through");
                OpenView(0);Click(Key.Pass);Expect(!pass,"restore from tray menu");
                OpenView(0);Click(Key.Hide);
            }
            else if(scenario==6){
                Expect(paused && !pet.Visible && !panel.Presenting,"hidden");
                OpenView(0);Click(Key.Hide);Expect(!hidden,"show via tray menu");
            }
            else if(scenario==7){
                Expect(pet.Visible && !hidden,"show again");
                Zoom(-120);Expect(prefs.Size==166,"wheel shrink");
                Zoom(120);Expect(prefs.Size==180,"wheel enlarge");
                AnimateSize(188);
                lastPress=0;pressed=true;
                MouseUp(this,new MouseEventArgs(MouseButtons.Left,1,110,110,0));
                Expect(manual==Pose.Pat && !panel.Held && motion.Opening,"head click peeks and pats without pinning");
                pressed=true;MouseUp(this,new MouseEventArgs(MouseButtons.Left,1,110,110,0));
                Expect(playRun && !panel.Held,"double click walks without pinning");
                StopWalk();drag=pressed=true;
                xVelocity=940;yVelocity=-120;lastPointTime=Now;EndDrag(anchor);
                Expect(drifting && !pressed && !drag,"drag release momentum");
            }
            else if(scenario==8){
                if(elapsed<.9)return;
                Expect(!drifting && anchor==Constrain(anchor),"settles on screen");
                OpenView(1);
                menu.Outside(true,false,false);Expect(!menu.Enabled,"outside click closes");
                menu.CloseNow();OpenView(1);
                menu.Outside(false,true,true);Expect(!menu.Enabled,"escape closes");
                menu.CloseNow();OpenView(1);
                var old=menu.Midpoint(Key.Black);menu.Press(old);menu.Release(menu.Midpoint(Key.White));
                Expect(!prefs.Dark,"release on different button cancelled");
                nextCoverage=nextInspect=now+4;full=true;
            }
            else if(scenario==9){
                Expect(paused && !pet.Visible && !menu.Showing,"fullscreen suspends and dismisses settings");
                full=false;nextInspect=0;
            }
            else if(scenario==10){
                Expect(!paused && pet.Visible,"fullscreen resume");
                panel.Pin(true);
                timer.Apply(new TimerPlan(25,5,15,4,true));timer.Begin(25);
                prefs.FocusUntil=WorkTracker.Now;
                nextCoverage=nextInspect=now+4;full=true;
            }
            else if(scenario==11){
                Expect(paused && !panel.Face.Visible && !pet.Visible,"maximized foreground also hides pinned conversations");
                Expect(timer.Breaking && !timer.Paused && prefs.CompletedFocus==1,"automatic timer advances unobtrusively");
                full=false;nextInspect=nextCoverage=0;
            }
            else if(scenario==12){
                Expect(!paused && pet.Visible && panel.Held && panel.Face.Visible,"pinned state survives a temporary full-screen app");
                nextCoverage=nextInspect=now+4;full=true;
            }
            else if(scenario==13){
                OpenView(1);
                Expect(settingsOverFull && menu.Showing,"tray can open settings even with a maximized browser");
            }
            else if(scenario==14){
                Expect(menu.Showing && !pet.Visible,"explicit settings stay accessible during avoidance");
                timer.Cancel();menu.CloseNow();full=false;nextCoverage=nextInspect=0;
            }
            else if(scenario==15){
                Expect(recoveries==0 && pet.Errors==0 && panel.Errors==0 && menu.Face.Errors==0,"no failures");
                OpenView(0);Click(Key.Exit);return;
            }
            NextStep(now);
        }
        void PickTest()
        {
            OpenView(2);
            bool ok=true;
            for(int i=0;i<SettingsView.Choices;i++){
                if(!menu.View.Targets.ContainsKey(Key.Play))ok=false;
                Click(Key.Next);
            }
            Expect(ok && menu.View.Option==3,"all sixteen actions and wrap");
            Click(Key.Close);Expect(!menu.Enabled,"close button");
            menu.CloseNow();
        }
    }
}
