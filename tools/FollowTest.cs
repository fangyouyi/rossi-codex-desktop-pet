using System;
using System.Diagnostics;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Windows.Forms;
using System.Globalization;

namespace Rossi
{
    internal static class FollowTest
    {
        internal static bool Passed;
        [STAThread] static int Main()
        {
            Win.Init();Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
            string dir=Path.GetFullPath("QA/Follow-"+Guid.NewGuid().ToString("N").Substring(0,7));
            Directory.CreateDirectory(dir);
            var p=new Prefs{Size=145,Fullscreen=false,WatchCodex=false,Gaze=true,StandMinutes=0,Titles=false,FrameLimit=60};
            p.Save(Path.Combine(dir,"prefs.json"));
            using(var host=new Host(Path.Combine(dir,"prefs.json"),Path.Combine(dir,"absent"),true))
                Application.Run(host);
            return Passed?0:1;
        }
    }

    // The partial hooks do not exist in the release binary. Input is supplied to the
    // offscreen test host only. No SendInput, mouse warps or user windows are involved.
    internal sealed partial class Host
    {
        static double P(double[] a,double pct){return a.Length==0?999:a[(int)((a.Length-1)*pct)];}
        readonly List<double> intervals=new List<double>();
        double t0,beginCpu,lastPresent,oldX,oldY,worst,eyeLead;
        int distinct,displays;
        Process meter=Process.GetCurrentProcess();
        partial void SampleTestPointer(double now,ref Point mouse)
        {
            activity=ActionKind.Working;
            double ph=now*2.77;
            double x=730*Math.Cos(ph),y=410*Math.Sin(ph);
            if(now>4.5 && now<6.7){x=1040*Math.Sin(ph*1.8);y=22*Math.Cos(ph*3);}
            mouse=new Point(anchor.X+(int)(x*dpi),anchor.Y-(int)(101*scale)+(int)(y*dpi));
        }
        partial void PostFrame(double now,Scene s)
        {
            if(now<.85 || lastDraw!=now)return;
            double time=Now;
            if(t0==0){t0=time;beginCpu=meter.TotalProcessorTime.TotalMilliseconds;}
            else{
                intervals.Add((time-lastPresent)*1000);
                double dx=s.GazeX-oldX,dy=s.GazeY-oldY;
                double step=Math.Sqrt(dx*dx+dy*dy);
                if(step>.00001)distinct++;
                worst=Math.Max(worst,step);
                eyeLead=Math.Max(eyeLead,Math.Abs(s.EyeX-s.GazeX));
            }
            oldX=s.GazeX;oldY=s.GazeY;
            if(s.Continuous && s.Pose==Pose.Work)displays++;
            lastPresent=time;
            if(time-t0<8)return;
            meter.Refresh();
            var a=intervals.ToArray();Array.Sort(a);
            double rate=a.Length/(time-t0);
            double cpu=(meter.TotalProcessorTime.TotalMilliseconds-beginCpu)/(10*(time-t0)*Environment.ProcessorCount);
            Console.WriteLine(String.Format(CultureInfo.InvariantCulture,
                "Offscreen layered-window render, main screen {0} Hz, target {1} Hz, DPI x{2}, pet {3} dp. High precision clock {4}.",
                displayHz,InteractionRate,dpi,prefs.Size,clock.HighPrecision));
            Console.WriteLine(String.Format(CultureInfo.InvariantCulture,
                "Measured {0:0.00}s, {1} intervals, {2} changes, {3:0.00} rendered frames/s. Median {4:0.00} ms p95 {5:0.00} ms p99 {6:0.00} ms, peak {7:0.00} ms.",
                time-t0,a.Length,distinct,rate,P(a,.5),P(a,.95),P(a,.99),P(a,1)));
            Console.WriteLine(String.Format(CultureInfo.InvariantCulture,
                "Max neck step {0:F3}, max eye lead {1:F3}, CPU {2:F3}% across {3} logical processors, private {4:F1} MiB, errors {5}.",
                worst,eyeLead,cpu,Environment.ProcessorCount,meter.PrivateMemorySize64/1048576.0,pet.Errors+recoveries));
            FollowTest.Passed=rate>InteractionRate*.66 && distinct>a.Length*.86 && displays>a.Length*.98 &&
                eyeLead>.15 && worst<.72 && pet.Errors+recoveries==0 && !SystemInformation.VirtualScreen.IntersectsWith(pet.ActualBounds);
            Console.WriteLine((FollowTest.Passed?"PASS ":"FAIL ")+"real render path with synthetic cursor, including reversal over nose. Not a physical monitor FPS measurement.");
            ExitThread();
        }
    }
}