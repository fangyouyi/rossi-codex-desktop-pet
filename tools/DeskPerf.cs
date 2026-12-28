using System;
using System.IO;
using System.Drawing;
using System.Windows.Forms;
using System.Diagnostics;
namespace Rossi
{
    // Real renderer, no mouse injection, no access to the personal task store.
    internal static class DeskPerf
    {
        internal static int Seconds;
        internal static bool Passed;
        [STAThread]static int Main(string[] args){
            Win.Init();Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
            string folder=Path.GetFullPath("QA/Sample-"+DeskBook.Id().Substring(0,8));
            var db=new DeskStore(folder);
            if(!db.Commit(b=>{
                for(int j=0;j<6;j++)b.Tasks.Add(new PlanItem{Id=DeskBook.Id(),Title="核对任务 "+j,Daily=true,Day=DeskBook.DateKey(DateTime.Today)});
            }))return 1;
            Seconds=args.Length>=3?Int32.Parse(args[2]):12;
            string file=Path.Combine(folder,"local.json");
            var prefs=new Prefs{Dark=true,WatchCodex=false,Fullscreen=false,StandMinutes=0,FrameLimit=60,Size=Int32.Parse(args[0]),Eco=args[1]=="eco"};
            if(!prefs.Save(file))return 1;
            using(var app=new Host(file,Path.Combine(folder,"absent"),true))Application.Run(app);
            return Passed?0:1;
        }
    }
    internal sealed partial class DeskBridge
    {
        internal bool TestCard(){
            System.Windows.Threading.Dispatcher d;
            lock(sync){if(!fixture || !ready)return false;d=dispatcher;}
            bool shown=false;
            d.Invoke(new Action(()=>{
                if(today==null || !today.IsVisible || !today.Elements.ContainsKey("task0"))return;
                Win.Bounds b;
                shown=Win.GetWindowRect(new System.Windows.Interop.WindowInteropHelper(today).Handle,out b) &&
                 !SystemInformation.VirtualScreen.IntersectsWith(Rectangle.FromLTRB(b.left,b.top,b.right,b.bottom));
            }));
            return shown;
        }
    }
    internal sealed partial class Host
    {
        int phase;
        double sampled,cpuBase;
        long rendered;
        long measured;
        double stamp;
        readonly System.Collections.Generic.List<double> frameTimes=new System.Collections.Generic.List<double>(2400);
        [System.Runtime.InteropServices.DllImport("kernel32.dll",SetLastError=true)]
        private static extern bool QueryProcessCycleTime(IntPtr handle, out ulong count);
        ulong initialCycles;
        ulong GetCycles(){
            ulong c;
            if(!QueryProcessCycleTime(meter.Handle,out c))throw new System.ComponentModel.Win32Exception();
            return c;
        }
        partial void PostFrame(double now,Scene s){
            if(sampled<=0 || measured==frames)return;
            frameTimes.Add((Now-stamp)*1000.0);
            measured=frames;
        }
        readonly Process meter=Process.GetCurrentProcess();
        partial void SampleTestPointer(double now,ref Point mouse){
            stamp=Now;
            activity=phase==0?ActionKind.Rest:ActionKind.Working;
            mouse=new Point(anchor.X+10000,anchor.Y+10000);
        }
        partial void TestHooks(double now){
            if(now>DeskPerf.Seconds*3+18){Console.WriteLine("FAIL performance test timeout");ExitThread();return;}
            if(now<4)return;
            if(sampled<=0){
                if(now+sampled<0 || !desk.TestCard())return;
                if(SystemInformation.VirtualScreen.IntersectsWith(pet.ActualBounds))throw new InvalidOperationException("fixture is visible");
                frameTimes.Clear();sampled=now;meter.Refresh();initialCycles=GetCycles();cpuBase=meter.TotalProcessorTime.TotalMilliseconds;measured=rendered=frames;
                return;
            }
            if(now-sampled<DeskPerf.Seconds)return;
            meter.Refresh();
            double duration=now-sampled,ms=meter.TotalProcessorTime.TotalMilliseconds-cpuBase;
            double cycles=(GetCycles()-initialCycles)/duration/1000000.0;
            if(frameTimes.Count!=frames-rendered || frameTimes.Count==0 || cycles<=0){Console.WriteLine("FAIL measurement");ExitThread();return;}
            frameTimes.Sort();
            double p50=frameTimes[frameTimes.Count/2],p95=frameTimes[(int)(frameTimes.Count*.95)],p99=frameTimes[(int)(frameTimes.Count*.99)];
            var label=phase==0?"rest":phase==1?"work":"work+timer";
            // On some sampling runs the process CPU time counter stays flat
            // while the cycle counter advances. Do not report that as 0% CPU.
            string cpu=ms<=0?"unavailable":(ms/(10*duration*Environment.ProcessorCount)).ToString("F3")+"%";
            string core=ms<=0?"unavailable":(ms/(10*duration)).ToString("F2")+"%";
            Console.WriteLine("size={0} eco={1} scene={2} card={3} seconds={4:F2} renders/s={5:F1} CPU_all={6} one_core={7} private_MiB={8:F1} working_MiB={9:F1} handles={10} gdi={11} faults={12} McyclesPerSec={13:F2} draw_p50_ms={14:F3} draw_p95_ms={15:F3} draw_p99_ms={16:F3} updates={17}",
                prefs.Size,prefs.Eco,label,desk.TestCard(),duration,(frames-rendered)/duration,
                cpu,core,meter.PrivateMemorySize64/1048576.0,meter.WorkingSet64/1048576.0,
                meter.HandleCount,Win.GetGuiResources(meter.Handle,0),recoveries+panel.Errors+pet.Errors,cycles,p50,p95,p99,frameTimes.Count);
            if(recoveries+panel.Errors+pet.Errors>0 || frames<=rendered || !desk.TestCard()){ExitThread();return;}
            phase++;sampled=-now-2.75;
            if(phase==2)Begin(25);
            if(phase>=3){DeskPerf.Passed=true;ExitThread();}
        }
    }
}
