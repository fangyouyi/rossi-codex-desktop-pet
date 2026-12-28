using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Drawing;
using System.Windows.Forms;
using System.Threading;

namespace Rossi
{
    static class Installed
    {
        delegate bool Visitor(IntPtr h,IntPtr l);
        [DllImport("user32.dll")]static extern bool EnumWindows(Visitor visitor,IntPtr l);
        [DllImport("user32.dll")]static extern uint GetWindowThreadProcessId(IntPtr hwnd,out uint id);
        [DllImport("user32.dll")]static extern bool IsWindowVisible(IntPtr hwnd);
        [DllImport("user32.dll")]static extern bool IsHungAppWindow(IntPtr h);
        [STAThread]
        static int Main(string[] args)
        {
            Win.Init();
            // A migrated installation can live on another drive. Match only
            // the requested program and never record user-visible titles.
            string wanted=args.Length>1?Path.GetFullPath(args[1]):Path.Combine(Prefs.DataRoot,"Rossi.exe");
            int found=0,onScreen=0,flags=0,native=0,unresponsive=0;
            foreach(var app in Process.GetProcessesByName("Rossi"))
            using(app)
            {
                if(!String.Equals(app.MainModule.FileName,wanted,StringComparison.OrdinalIgnoreCase))continue;
                found++;var area=SystemInformation.VirtualScreen;
                Console.WriteLine("Windows session={0} responding={1} alive_seconds={2:0.0}  display={3}x{4}",app.SessionId,app.Responding,(DateTime.Now-app.StartTime).TotalSeconds,area.Width,area.Height);
                EnumWindows((h,l)=>{
                    uint id;GetWindowThreadProcessId(h,out id);
                    if(app.Id!=id || !IsWindowVisible(h))return true;
                    Win.Bounds r; if(!Win.GetWindowRect(h,out r))return true;
                    Rectangle rect=Rectangle.FromLTRB(r.left,r.top,r.right,r.bottom);
                    int mask=Win.GetWindowLong(h,-20);
                    bool layer=(mask&Win.WS_EX_LAYERED)!=0,passive=(mask&Win.WS_EX_NOACTIVATE)!=0;
                    if(layer && passive && area.IntersectsWith(rect) && !IsHungAppWindow(h))flags++;
                    if(IsHungAppWindow(h))unresponsive++;
                    if(!layer && passive)native++;
                    if(layer && area.IntersectsWith(rect))onScreen++;
                    Console.WriteLine("Window {0}x{1}  on-screen={2} layered={3} no-activate={4} dpi={5}",rect.Width,rect.Height,area.IntersectsWith(rect),layer,passive,Win.Dpi(h));
                    return true;
                },IntPtr.Zero);
                app.Refresh();
                var begin=app.TotalProcessorTime;var sw=Stopwatch.StartNew();
                Thread.Sleep(args.Length>0?Int32.Parse(args[0]):1200);
                app.Refresh();
                var duration=sw.Elapsed.TotalSeconds;
                Console.WriteLine("In {0:F2}s cpu_ms={1:F1} cpu_total={2:F3}% private={3:F1}MiB working={4:F1}MiB handles={5} gdi={6}",duration,
                   (app.TotalProcessorTime-begin).TotalMilliseconds,(app.TotalProcessorTime-begin).TotalMilliseconds/(10*duration*Environment.ProcessorCount),
                   app.PrivateMemorySize64/1048576.0,app.WorkingSet64/1048576.0,app.HandleCount,Win.GetGuiResources(app.Handle,0));
            }
            Console.WriteLine("Instances={0} visible_layers={1} passive_layers={2} materials={3} hung={4}",found,onScreen,flags,native,unresponsive);
            return found==1 && unresponsive==0 && onScreen>0 && flags==onScreen ? 0:1;
        }
    }
}
