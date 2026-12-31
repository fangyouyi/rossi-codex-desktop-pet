using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Threading;
using System.Windows.Interop;

namespace Rossi.Recording
{
    internal static partial class Tests
    {
        [DllImport("dxgi.dll")]
        static extern int CreateDXGIFactory(ref Guid id,out IntPtr factory);
        [StructLayout(LayoutKind.Sequential)]
        struct VideoMemory { public long Budget,Used,Available,Reservation; }
        delegate int GetVideoMemory(IntPtr adapter,int node,int group,out VideoMemory memory);
        static long Dedicated()
        {
            var id=new Guid("7b7166ec-21c7-44ae-b21a-c9ae321ae369");
            IntPtr factory=IntPtr.Zero,adapter=IntPtr.Zero,adapter3=IntPtr.Zero;
            try {
                Native.Check(CreateDXGIFactory(ref id,out factory),"create DXGI factory");
                Native.Check(Native.Call<Native.Indexed>(factory,7)(factory,0,out adapter),"enumerate adapters");
                adapter3=Native.Query(adapter,new Guid("645967a4-1392-4310-a798-8053ce3e93fd"));
                VideoMemory data;
                Native.Check(Native.Call<GetVideoMemory>(adapter3,14)(adapter3,0,0,out data),"local DXGI process usage");
                return data.Used;
            } finally {Native.Release(ref adapter3);Native.Release(ref adapter);Native.Release(ref factory);}
        }
        static void PumpHost()
        {
            Dispatcher.CurrentDispatcher.Invoke(DispatcherPriority.ApplicationIdle,new Action(()=>{}));
        }
        static void Measure(string arg)
        {
            Console.OutputEncoding=new System.Text.UTF8Encoding(false);
            var a=arg.Split(':');
            var t=Target.ForWindow(new IntPtr(long.Parse(a[1])));
            Check(!t.Display && t.Valid && t.Title=="Rossi Recorder synthetic test" && t.ProcessId==int.Parse(a[2]),"only the synthetic parent window");
            using(var source=Process.GetProcessById(t.ProcessId))
            using(var me=Process.GetCurrentProcess())
                Check(source.MainModule.FileName==me.MainModule.FileName,"recording fixture belongs to the test executable");
            bool game=a[3]!="costvideo";
            var c=new Config{Folder=Output,Theme=1,SystemAudio=true,WindowAudio=true,Microphone=false};
            c.Select(game);
            if(!game) c.Hevc=true;
            if(a[3]=="cost120") c.Fps=120;
            Check(c.WindowAudio && !c.Microphone && !t.Display,"use only the synthetic scene's silent app audio");
            System.Windows.Media.RenderOptions.ProcessRenderMode=RenderMode.SoftwareOnly;
            using(var host=new DesktopRecorder(c,Path.Combine(Output,"test.json"),true))
            using(var process=Process.GetCurrentProcess()) {
                host.ShowPanel();host.View.SetTarget(t);PumpHost();
                Console.WriteLine("Idle WPF fixture {0}MiB working set, {1}MiB private, {2}MiB DXGI local",
                    process.WorkingSet64>>20,process.PrivateMemorySize64>>20,Dedicated()>>20);
                var plan=c.Plan(t.Size);
                Console.WriteLine("Cost {0}x{1} -> {2} {3}fps {4} active with app sound",t.Size.Width,t.Size.Height,plan.Resolution,plan.Fps,plan.Codec);
                var clock=Stopwatch.StartNew();
                host.Toggle();
                var run=host.Session;
                Check(run!=null,"active synthetic test");
                long peakW=0,peakP=0,peakGpu=0,baseTime=0,now=0;
                TimeSpan baseCpu=TimeSpan.Zero,used=TimeSpan.Zero;
                int samples=0;
                while(host.Active && clock.ElapsedMilliseconds<26000) {
                    PumpHost();
                    if(!host.Active) break;
                    if(run.Status==Stage.Recording && run.Elapsed>=VideoPlan.Second*2) {
                        process.Refresh();++samples;
                        peakW=Math.Max(peakW,process.WorkingSet64);peakP=Math.Max(peakP,process.PrivateMemorySize64);
                        peakGpu=Math.Max(peakGpu,Dedicated());
                        if(baseTime==0){baseTime=clock.ElapsedMilliseconds;baseCpu=process.TotalProcessorTime;}
                        now=clock.ElapsedMilliseconds;used=process.TotalProcessorTime-baseCpu;
                        if(run.Elapsed>=VideoPlan.Second*12) host.Toggle();
                    }
                    Thread.Sleep(125);
                }
                Console.WriteLine("Status {0} {1}, output {2}, encoded {3}, source updates {4}, missing slots {5}, duration {6:f3}s",
                    run.Status,run.Hint,run.Path,run.Written,run.Unique,run.Skipped,run.Elapsed/1e7);
                Check(!host.Active && run.Status==Stage.Saved && samples>25,"isolated resource session finished");
                Console.WriteLine("Recording process only: CPU {0:f3}% of {1} logical CPUs ({2:f2}% of one), {3}MiB peak working set, {4}MiB private, {5}MiB DXGI local, {6} samples",
                    used.TotalMilliseconds*100/(now-baseTime)/Environment.ProcessorCount,Environment.ProcessorCount,used.TotalMilliseconds*100/(now-baseTime),peakW>>20,peakP>>20,peakGpu>>20,samples);
                Check(run.Written>=plan.Fps*11.7,"sustained cadence");
                long remaining=0;
                int time=0;
                foreach(int delay in new[]{400,600,1000,2000,4000,4000}) {
                    Thread.Sleep(delay);time+=delay;PumpHost();process.Refresh();
                    remaining=Dedicated();
                    Console.WriteLine("After {0}ms: {1}MiB working set, {2}MiB private, {3}MiB local",
                        time,process.WorkingSet64>>20,process.PrivateMemorySize64>>20,remaining>>20);
                    if(remaining<4L*1024*1024) break;
                }
                if(remaining>=4L*1024*1024) {
                    GC.Collect();GC.WaitForPendingFinalizers();Thread.Sleep(500);
                    Console.WriteLine("Diagnostic only, after managed collection: {0}MiB local",Dedicated()>>20);
                }
                Check(remaining<16L*1024*1024,"GPU frames released without manual collection");
            }
        }
        static void CostTests(string which,ref bool ran)
        {
            if(which.StartsWith("measure:")) {ran=true;Measure(which);return;}
            if(which!="cost" && which!="costuhd" && which!="costvideo" && which!="cost120") return;
            ran=true;
            bool uhd=which=="costuhd" || which=="costvideo";
            int hz=which=="costvideo"?30:which=="cost120"?120:60;
            using(var self=Process.GetCurrentProcess())
            using(var scene=new TestScene(uhd?3840:1920,uhd?2160:1080))
            using(var timer=new FrameTimer()) {
                scene.Advance();
                var info=new ProcessStartInfo(self.MainModule.FileName,"measure:"+scene.Handle.ToInt64()+":"+self.Id+":"+which) {
                    CreateNoWindow=true,UseShellExecute=false,RedirectStandardOutput=true,RedirectStandardError=true,
                    StandardOutputEncoding=System.Text.Encoding.UTF8
                };
                using(var worker=Process.Start(info)) {
                    var output=worker.StandardOutput.ReadToEndAsync();
                    var errors=worker.StandardError.ReadToEndAsync();
                    var clock=Stopwatch.StartNew();
                    long next=FrameTimer.Now,last=0;int frames=0,late=0;
                    while(!worker.HasExited && clock.ElapsedMilliseconds<37000) {
                        scene.Advance();++frames;
                        long tick=FrameTimer.Now;
                        if(last>0 && tick-last>VideoPlan.Second*3/(2*hz)) ++late;
                        last=tick;
                        next+=VideoPlan.Second/hz;
                        if(FrameTimer.Now-next>VideoPlan.Second/2) next=FrameTimer.Now;
                        timer.Wait(next-FrameTimer.Now);
                    }
                    Check(worker.WaitForExit(10000),"measurement worker closes");
                    Console.WriteLine("Generator present rate {0:f2} fps, late intervals {1}/{2}",frames/clock.Elapsed.TotalSeconds,late,frames);
                    Console.Write(output.Result); Console.Write(errors.Result);
                    Check(worker.ExitCode==0,"measurement succeeded");
                }
            }
        }
    }
}
