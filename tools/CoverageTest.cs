using System;
using System.Drawing;
using System.Diagnostics;
using System.Windows.Forms;
using Windows.Media;
using Playback=Windows.Media.Control.GlobalSystemMediaTransportControlsSessionPlaybackStatus;

namespace Rossi
{
    // Exercises the detector without opening, activating or inspecting any
    // outside windows. Geometry uses physical screen coordinates throughout.
    static class CoverageTest
    {
        static int checks, failures;
        static void Check(bool ok,string name){
            checks++;
            if(!ok){failures++;Console.WriteLine("FAIL "+name);}
        }
        static void Geometry(Rectangle monitor,Rectangle work)
        {
            Check(Win.CoversDisplay(monitor,work,work),"browser maximized to work area");
            Check(Win.CoversDisplay(monitor,work,monitor),"borderless fullscreen");
            Check(Win.CoversDisplay(monitor,work,Rectangle.Inflate(work,8,8)),"oversized invisible border");
            Check(Win.CoversDisplay(monitor,work,Rectangle.Inflate(work,-1,-1),true),"maximized frame rounding");
            Check(!Win.CoversDisplay(monitor,work,Rectangle.Inflate(work,-5,-5),true),"zoom state alone is insufficient");
            Check(!Win.CoversDisplay(monitor,work,Rectangle.Inflate(work,-1,-1)),"ordinary near-fill");
            var left=new Rectangle(work.X,work.Y,work.Width/2,work.Height);
            var right=Rectangle.FromLTRB(left.Right,work.Top,work.Right,work.Bottom);
            Check(!Win.CoversDisplay(monitor,work,left) && !Win.CoversDisplay(monitor,work,right),"split windows are not aggregated");
            Check(!Win.CoversDisplay(monitor,work,new Rectangle(work.Left,work.Top,work.Width,work.Height/2)),"stacked half");
            var other=monitor;other.Offset(monitor.Width,0);
            Check(!Win.CoversDisplay(monitor,work,other),"maximized on another display");
            Check(!Win.CoversDisplay(monitor,other,other),"foreign work area ignored");
            Check(Win.CoversDisplay(monitor,Rectangle.Empty,monitor),"missing work area falls back to bounds");
            Check(!Win.CoversDisplay(monitor,work,Rectangle.Empty),"empty window");
            var partial=new Rectangle(monitor.X+monitor.Width/3,monitor.Y,monitor.Width*2,monitor.Height);
            Check(!Win.CoversDisplay(monitor,work,partial),"wide window partially obscures this display");
        }
        sealed class Sample : Form
        {
            protected override bool ShowWithoutActivation {get{return true;}}
        }
        static void MediaGeometry(){
            var full=new Rectangle(-1920,-80,1920,1080);
            var work=new Rectangle(-1920,-32,1920,1032);
            Check(!WindowCoverage.EdgeToEdge(full,work,false,false),"maximized browser with a playing tab can interrupt");
            Check(WindowCoverage.EdgeToEdge(full,full,false,false),"fullscreen on a negative monitor");
            Check(!WindowCoverage.EdgeToEdge(full,full,true,true),"captioned maximized window on an auto-hide display");
            Check(WindowCoverage.EdgeToEdge(full,full,true,false),"borderless zoomed fullscreen");
            Check(WindowCoverage.VideoPlayer("PotPlayerMini64.exe") && WindowCoverage.VideoPlayer("VLC.exe"),"player names ignore case");
            Check(!WindowCoverage.VideoPlayer("notvlc.exe") && !WindowCoverage.VideoPlayer("chrome.exe"),"browser is not automatically a video player");
            Check(WindowCoverage.Matches("msedge.exe",null,"MSEdge.Default"),"Edge profile");
            Check(WindowCoverage.Matches("chrome.exe",null,"Chrome"),"Chrome media session");
            Check(WindowCoverage.Matches("firefox.exe",null,"308046B0AF4A39CB"),"Firefox stable");
            Check(WindowCoverage.Matches("app.exe","Movies_example!Player","Movies_example!Player"),"packaged video app id");
            Check(!WindowCoverage.Matches("chrome.exe",null,"MSEdge") && !WindowCoverage.Matches("chrome.exe",null,"NotChrome"),"other browsers and unrelated apps do not count");
            Check(!WindowCoverage.Matches(null,null,"") && !WindowCoverage.Matches("",null,"Music"),"unknown process");
            Check(WindowCoverage.VideoSession("chrome.exe",Playback.Playing,MediaPlaybackType.Video,false),"fullscreen browser video");
            Check(WindowCoverage.VideoSession("chrome.exe",Playback.Paused,MediaPlaybackType.Video,false),"paused video still avoids");
            Check(WindowCoverage.VideoSession("chrome.exe",Playback.Playing,null,false),"untyped browser playback");
            Check(WindowCoverage.VideoSession("chrome.exe",Playback.Paused,MediaPlaybackType.Unknown,true),"pausing current playback remains quiet");
            Check(!WindowCoverage.VideoSession("chrome.exe",Playback.Paused,null,false),"old paused untyped session does not suppress F11");
            Check(WindowCoverage.VideoSession("chrome.exe",Playback.Playing,MediaPlaybackType.Music,false),"Chromium publishes Music even for video");
            Check(WindowCoverage.VideoSession("msedge.exe",Playback.Paused,MediaPlaybackType.Music,true),"Chromium stays quiet on pausing a full-screen video");
            Check(!WindowCoverage.VideoSession("chrome.exe",Playback.Paused,MediaPlaybackType.Music,false),"old paused tab does not block a new F11 page");
            Check(!WindowCoverage.VideoSession("player.exe",Playback.Playing,MediaPlaybackType.Music,true),"ordinary music app can interrupt");
            Check(!WindowCoverage.VideoSession("chrome.exe",Playback.Stopped,MediaPlaybackType.Video,true),"stopped video");
            Check(!WindowCoverage.VideoSession("editor.exe",Playback.Playing,MediaPlaybackType.Unknown,false),"untyped non-browser session");
        }
        // Use another instance of this same test as an observer. Only our
        // own offscreen fixture is inspected, never the user's foreground app.
        static int InspectFixture(IntPtr h){
            Win.Bounds b;
            if(!Win.GetWindowRect(h,out b))return 2;
            var work=Rectangle.FromLTRB(b.left,b.top,b.right,b.bottom);
            var area=new Rectangle(work.Left,work.Top,work.Width,work.Height+48);
            if(SystemInformation.VirtualScreen.IntersectsWith(work))return 3;
            if(!WindowCoverage.Blocks(h,area,work))return 4;
            if(!WindowCoverage.Blocks(h,work,work))return 5;
            var both=new Rectangle(work.Left,work.Top,work.Width*2,work.Height);
            if(WindowCoverage.Blocks(h,both,both))return 6;
            if(WindowCoverage.Classify(h,area,work)!=CoverageKind.Covered)return 7;
            if(WindowCoverage.Classify(h,both,both)!=CoverageKind.None)return 8;
            return 0;
        }
        static void NativeGeometry(){
            using(var sample=new Sample()){
                sample.StartPosition=FormStartPosition.Manual;
                sample.AutoScaleMode=AutoScaleMode.None;
                sample.FormBorderStyle=FormBorderStyle.None;
                sample.ShowInTaskbar=false;
                sample.Bounds=new Rectangle(SystemInformation.VirtualScreen.Left-2400,-1700,1080,680);
                sample.Show();Application.DoEvents();Win.DwmFlush();
                Check(!SystemInformation.VirtualScreen.IntersectsWith(sample.Bounds),"window entirely offscreen");
                Check(!WindowCoverage.Blocks(sample.Handle,sample.Bounds,sample.Bounds),"own window exempt");
                var info=new ProcessStartInfo(Application.ExecutablePath,"fixture "+sample.Handle.ToInt64()){
                    UseShellExecute=false,CreateNoWindow=true,WindowStyle=ProcessWindowStyle.Hidden};
                using(var probe=Process.Start(info)){
                    var watch=Stopwatch.StartNew();
                    while(!probe.WaitForExit(15) && watch.ElapsedMilliseconds<6000)Application.DoEvents();
                    Check(probe.HasExited && probe.ExitCode==0,"external Win32 work area, fullscreen and split cases "+
                        (probe.HasExited?probe.ExitCode.ToString():"timeout"));
                }
                Check(Win.GetForegroundWindow()!=sample.Handle,"fixture did not take focus");
            }
        }
        [STAThread]
        static int Main(string[] args)
        {
            Win.Init();
            if(args.Length==2 && args[0]=="fixture")return InspectFixture(new IntPtr(Int64.Parse(args[1])));
            NativeGeometry();
            MediaGeometry();
            var desktop=new Rectangle(0,0,3840,2160);
            Geometry(desktop,new Rectangle(0,0,3840,2080));
            Geometry(desktop,desktop);
            Geometry(new Rectangle(-1920,-80,1920,1080),new Rectangle(-1920,-32,1920,1032));
            Geometry(new Rectangle(1920,-1440,1080,1920),new Rectangle(1992,-1440,1008,1920));
            Geometry(new Rectangle(-1600,-1200,1600,1200),new Rectangle(-1600,-1200,1544,1200));
            Check(!Win.CoversDisplay(Rectangle.Empty,Rectangle.Empty,desktop),"invalid screen");
            Check(!Win.CoversDisplay(desktop,Rectangle.Empty,new Rectangle(0,0,3840,2080)),"invalid work area uses whole display");
            foreach(var c in new[]{"Progman","WorkerW","Shell_TrayWnd","Shell_SecondaryTrayWnd","NotifyIconOverflowWindow"})
                Check(!WindowCoverage.AppWindow(c,0),"shell class "+c);
            Check(WindowCoverage.AppWindow("Chrome_WidgetWin_1",0),"ordinary Chromium window");
            Check(WindowCoverage.AppWindow("MozillaWindowClass",Win.WS_EX_TOPMOST),"topmost browser");
            Check(!WindowCoverage.AppWindow("Chrome_WidgetWin_1",Win.WS_EX_TOOLWINDOW),"tool popup");
            Check(!WindowCoverage.AppWindow("Chrome_WidgetWin_1",Win.WS_EX_NOACTIVATE),"non-activating overlay");
            Check(WindowCoverage.CodexImage(@"C:\apps\CoDeX.ExE",null),"Codex executable");
            Check(WindowCoverage.CodexImage(@"C:\apps\ChatGPT.exe","OpenAI.Codex_example"),"packaged Codex host");
            Check(WindowCoverage.CodexImage(@"C:\Program Files\WindowsApps\OpenAI.Codex_1.0.0.0_x64__example\app\ChatGPT.exe",null),"package path fallback");
            Check(!WindowCoverage.CodexImage(@"C:\apps\ChatGPT.exe","OpenAI.ChatGPT_example"),"standalone ChatGPT");
            Check(!WindowCoverage.CodexImage(@"C:\apps\ChatGPT.exe",null),"unpackaged ChatGPT");
            Check(!WindowCoverage.CodexImage(@"C:\Codex\chrome.exe",null),"browser sharing Chromium class");
            Check(!WindowCoverage.CodexImage(@"C:\apps\NotCodex.exe",null),"suffix match excluded");
            Check(!WindowCoverage.CodexImage(@"C:\apps\Codex Helper.exe",null),"helper application excluded");
            Check(!WindowCoverage.CodexImage(null,null),"unidentified process");
            Check(!WindowCoverage.Blocks(IntPtr.Zero,desktop,desktop),"no foreground window");
            using(var local=new Passive()){
                Check(!WindowCoverage.Blocks(local.Handle,desktop,desktop),"hidden self window");
                Check(local.Handle!=Win.GetForegroundWindow(),"does not steal focus");
            }
            Console.WriteLine("Checks={0} failures={1}",checks,failures);
            return failures>0?1:0;
        }
    }
}
