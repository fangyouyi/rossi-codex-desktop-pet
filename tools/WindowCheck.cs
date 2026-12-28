using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text;
using System.Globalization;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Threading;
using System.Windows.Forms;

namespace Rossi
{
    internal static class WindowCheck
    {
        internal static string Home,Dir,Log;
        internal static int Result=2;
        internal static bool Live;
        internal static void Record(string text)
        {
            File.AppendAllText(Log,text+Environment.NewLine,Encoding.UTF8);
            Console.WriteLine(text);
        }
        [STAThread] static int Main(string[] args)
        {
            Win.Init();Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Live=args.Length>0 && args[0]=="live";
            Home=Path.GetFullPath("QA/Window-"+Guid.NewGuid().ToString("N").Substring(0,8));
            Directory.CreateDirectory(Home);Log=Path.Combine(Home,"check.txt");
            string root=Path.Combine(Home,"sessions");
            Dir=Path.Combine(root,DateTime.Today.ToString("yyyy/MM/dd",CultureInfo.InvariantCulture));
            Directory.CreateDirectory(Dir);
            var p=new Prefs {Titles=Live,ShowIdle=false,Size=188,Fullscreen=false};
            p.Save(Path.Combine(Home,"preferences.json"));
            Record("Synthetic status and motion test = "+(!Live));
            if(!Live)Host.Inject(0,"task_started",true);
            using(var app=new Host(Path.Combine(Home,"preferences.json"),Live?SessionMonitor.DefaultRoot():root,true)) Application.Run(app);
            return Result;
        }
    }

    internal sealed partial class Host
    {
        internal static void Inject(int i,string kind,bool fresh)
        {
            string id="00000000-0000-0000-0000-"+(i+1).ToString("000000000000");
            string file=Path.Combine(WindowCheck.Dir,"rollout-"+id+".jsonl");
            string when=DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ss.fffZ",CultureInfo.InvariantCulture);
            if(fresh)File.WriteAllText(file,"{\"type\":\"session_meta\",\"payload\":{\"source\":\"vscode\"}}\n");
            string line="{\"timestamp\":\""+when+"\",\"type\":\"event_msg\",\"payload\":{\"type\":\""+kind+"\",\"turn_id\":\"task"+i+"\"}}\n";
            File.AppendAllText(file,line);
        }
        int phase=-1;
        IntPtr previous;
        double startStage,baseCPU,frameAt,peakMB,expectedOpen;
        int maxGDI,maxHandles,checks,bad;
        long rendered,totalUpdates;

        Process process=Process.GetCurrentProcess();
        readonly List<double> times=new List<double>();
        void Record(string text){WindowCheck.Record(text);}
        void Verify(bool success,string label)
        {
            if(!success)bad++;
            checks++;Record((success?"PASS ":"FAIL ")+label);
        }
        void BeginStage(string label)
        {
            process.Refresh();
            startStage=Now;baseCPU=process.TotalProcessorTime.TotalMilliseconds;rendered=frames;totalUpdates=updates;
            times.Clear();frameAt=0;
            Record("Stage "+label);
        }
        void Stats()
        {
            process.Refresh();
            double seconds=Now-startStage;
            double cpu=process.TotalProcessorTime.TotalMilliseconds-baseCPU;
            int gdi=Win.GetGuiResources(process.Handle,0);
            var sorted=times.ToArray();Array.Sort(sorted);
            double p95=sorted.Length==0?0:sorted[(int)((sorted.Length-1)*.95)];
            Record(String.Format(CultureInfo.InvariantCulture,
                "{0:0.00}s  frames={1}  refresh={2:0.00}/s  ticks={3}  CPU_ms={4:0.0}  core={5:0.000}%  process={6:0.000}%  private={7:0.0}MiB  working={8:0.0}MiB  handles={9}  GDI={10}  p95={11:0.00}ms",
                seconds,frames-rendered,(frames-rendered)/seconds,updates-totalUpdates,cpu,cpu/(seconds*10),cpu/(seconds*10*Environment.ProcessorCount),process.PrivateMemorySize64/1048576.0,process.WorkingSet64/1048576.0,process.HandleCount,gdi,p95));
            maxGDI=Math.Max(gdi,maxGDI);maxHandles=Math.Max(maxHandles,process.HandleCount);peakMB=Math.Max(peakMB,process.PrivateMemorySize64/1048576.0);
        }

        partial void TestHooks(double now)
        {
            if(!testing)return;
            if(phase<0)
            {
                previous=Win.GetForegroundWindow();
                Record("Logical processors="+Environment.ProcessorCount+"  high-resolution timer="+clock.HighPrecision+"  DPI scale="+dpi);
                phase=0;BeginStage("warm-up");return;
            }
            double dt=now-startStage;
            if(WindowCheck.Live)
            {
                if(now>8)
                {
                    Stats();Record("Online="+inbox.Status.Online+"  active="+inbox.Status.Active+"  waiting="+inbox.Status.Waiting+
                    "  pose="+pose+"  seen="+monitor.WatchEvents+"  roots="+monitor.RootFiles+"  errors="+monitor.ParseErrors+"  native="+panel.Native);
                    Verify(inbox.Status.Online && inbox.Status.Active>0 && pose==Linked(inbox.Status.Mode),"live event to rendered pose");
                    Record("Active titles found="+Array.FindAll(inbox.Status.Entries,e=>!String.IsNullOrEmpty(e.Title)).Length+
                        " action signals="+Array.FindAll(inbox.Status.Entries,e=>!String.IsNullOrEmpty(e.Step)).Length+
                        " automatic chip visible="+panel.Presenting);
                    Verify(Array.TrueForAll(inbox.Status.Entries,e=>String.IsNullOrEmpty(e.Preview)),"private by default");
                    if(inbox.AttentionCount==0)Verify(inbox.Status.Active==0?!panel.Presenting:panel.Hint && !panel.Open,"quiet live signal only");
                    Verify(recoveries==0 && pet.Errors+panel.Errors==0,"no display or application errors");
                    Finish();
                }
                return;
            }
            if(now>90){Verify(false,"deadline");Finish();return;}
            switch(phase)
            {
                case 0: if(dt>1) {
                    Verify(inbox.Status.Online && pose==Pose.Work,"initial real window follows fixture");
                    Verify(pet.Visible && panel.Presenting && panel.Hint && !panel.Open,"ordinary work shows only the tiny hint");
                    Verify(!SystemInformation.VirtualScreen.IntersectsWith(pet.ActualBounds) && !SystemInformation.VirtualScreen.IntersectsWith(panel.Face.ActualBounds),"test windows isolated from pointer");
                    Record("Foreground unchanged = "+(Win.GetForegroundWindow()==previous));
                    Verify((Win.GetWindowLong(pet.Handle,-20)&Win.WS_EX_NOACTIVATE)!=0 && (Win.GetWindowLong(panel.Face.Handle,-20)&Win.WS_EX_NOACTIVATE)!=0,"both input windows non-activating");
                    BeginStage("typing");phase++;}break;
                case 1: if(dt>6){
                    Stats();Inject(1,"task_started",true);Inject(2,"task_started",true);Inject(3,"task_started",true);
                    Inject(1,"request_user_input",false);Inject(3,"task_complete",false);
                    BeginStage("multi");phase++;}break;
                case 2: if(dt>1.3) {
                    Verify(inbox.Rows.Count==4 && inbox.Fresh==1 && pose==Pose.Wait,"3 live threads / 1 pending / 1 reply");
                    Verify(panel.Presenting && !panel.Held && motion.Span>.998 && panel.Intent.Reading,"new result opens without click and stays temporary");
                    panel.Pin(true);expectedOpen=now;phase++;}break;
                case 3: if(now-expectedOpen>.70){
                    Verify(panel.Presenting && motion.Span>.998 && panel.Native,"open glass without a toast");
                    Verify(!SystemInformation.VirtualScreen.IntersectsWith(panel.Face.ActualBounds),"material outside real display");
                    Record("foreground changed by test = "+(Win.GetForegroundWindow()!=previous));
                    panel.Face.Surface.Image.Save(Path.Combine(WindowCheck.Home,"light.png"),ImageFormat.Png);
                    panel.Wheel(-120);SetDark(true);expectedOpen=now;phase++;}break;
                case 4: if(now-expectedOpen>.47){
                    Verify(panel.VisibleRows==4 && panel.Scroll==0 && prefs.Dark,"four conversations, no paging / dark theme");
                    panel.Face.Surface.Image.Save(Path.Combine(WindowCheck.Home,"dark.png"),ImageFormat.Png);
                    panel.Pin(false);panel.Clear();SetPass(true);expectedOpen=now;phase++;}break;
                case 5: if(now-expectedOpen>.48) {
                    Verify((Win.GetWindowLong(pet.Handle,-20)&Win.WS_EX_TRANSPARENT)!=0 && (Win.GetWindowLong(panel.Face.Handle,-20)&Win.WS_EX_TRANSPARENT)!=0 && !panel.Native,"click-through all surfaces");
                    Verify(inbox.Fresh==0 && inbox.Rows.Count==3,"local reminder cleared");
                    SetPass(false);Inject(1,"user_message",false);Inject(2,"entered_review_mode",false);
                    BeginStage("review");phase++;}break;
                case 6: if(dt>1.25) {
                    Verify(pose==Pose.Check && !pass,"review mode and restored mouse");
                    Inject(0,"task_complete",false);Inject(1,"turn_aborted",false);Inject(2,"error",false);
                    BeginStage("failed");phase++;}break;
                case 7: if(dt>1.1){
                    Record("Consecutive terminal states. Pose="+pose+" failures="+inbox.Errors+" replies="+inbox.Fresh+" active="+inbox.Status.Active);
                    Verify(pose==Pose.Sad && inbox.Errors==1 && inbox.Fresh==1 && inbox.Status.Active==0,"failure / completion / cancellation");
                    panel.Clear();panel.Pin(false);
                    BeginStage("quiet time");phase++;}break;
                case 8: if(dt>4.3){
                    Verify((pose==Pose.Rest || pose==Pose.Look) && !panel.Presenting,"return to idle without a banner");
                    BeginStage("idle");phase++;}break;
                case 9: if(dt>5){
                    Stats();StartWalk(true);BeginStage("walk");phase++;}break;
                case 10: if(dt>2.16){
                    Stats();Record("Moving. Pose="+pose+" play="+playRun+" drag="+drag+" held="+pressed+" distance="+Math.Abs(distance));
                    Verify(pose==Pose.East || pose==Pose.West,"move");
                    StopWalk();Begin(25);timer.Check(WorkTracker.Now);prefs.FocusUntil=WorkTracker.Now+260;
                    BeginStage("timer");phase++;}break;
                case 11: if(dt>1) {
                    Verify(!timer.Active && focusAlerts==1 && timer.Notice=="专注完成","focus complete inline");
                    manualUntil=0;prefs.ShowIdle=false;timer.Cancel();SetQuality(30,true);
                    Play(Pose.Nap,8,false);BeginStage("nap");phase++;}break;
                case 12: if(dt>5) {
                    Stats();Verify(pose==Pose.Nap && isQuiet,"low power nap");
                    locked=true;BeginStage("locked");phase++;}break;
                case 13: if(dt>3) {
                    Stats();Verify(!pet.Visible && !panel.Presenting && frames==rendered,"session lock stops rendering");
                    locked=false;SetQuality(60,false);Toggle(false);BeginStage("resume");phase++;}break;
                case 14: if(dt>1.6){
                    Verify(pet.Visible && !paused,"resume");
                    Verify(prefs.Dark && Prefs.Read(saveTo).Dark,"preference persistence");
                    Verify(recoveries==0 && pet.Errors+panel.Errors==0 && monitor.ParseErrors==0,"no display / application / event errors");
                    Verify(maxGDI<150 && maxHandles<900,"resources bounded");
                    Finish();}break;
            }
        }
        void Finish()
        {
            WindowCheck.Result=bad==0?0:1;
            Record("Checks="+checks+" failures="+bad+" renders="+frames+" recoveries="+recoveries+" panel_errors="+panel.Errors+" sprite_errors="+pet.Errors);
            ExitThread();
        }
        partial void PostFrame(double now,Scene s)
        {
            if(lastDraw==now){if(frameAt>0)times.Add((now-frameAt)*1000);frameAt=now;}
        }
    }
}
