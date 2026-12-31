using System;
using System.Threading;
using System.Reflection;
using System.Windows;
using System.Windows.Interop;

[assembly:AssemblyTitle("洛茜 · 录屏")]
[assembly:AssemblyDescription("Rossi on-demand screen recorder")]
[assembly:AssemblyProduct("Rossi Recorder")]
[assembly:AssemblyVersion("1.3.0.0")]
[assembly:AssemblyFileVersion("1.3.0.0")]

namespace Rossi.Recording
{
    internal static class App
    {
        const string Instance=@"Local\Rossi.Recorder.1.";
        [STAThread]
        static int Main(string[] args)
        {
            bool owner;
            try {
                using(var guard=new Mutex(true,Instance+"mutex",out owner))
                using(var show=new EventWaitHandle(false,EventResetMode.AutoReset,Instance+"open")) {
                    if(!owner){show.Set();return 0;}
                    Win.Init();
                    System.Windows.Media.RenderOptions.ProcessRenderMode=RenderMode.SoftwareOnly;
                    var app=new Application {ShutdownMode=ShutdownMode.OnExplicitShutdown};
                    var cfg=Config.Read(Config.SettingsPath);
                    using(var recorder=new DesktopRecorder(cfg,Config.SettingsPath,false)) {
                        var wait=ThreadPool.RegisterWaitForSingleObject(show,(s,t)=>{
                            if(!app.Dispatcher.HasShutdownStarted) app.Dispatcher.BeginInvoke(new Action(recorder.ShowPanel));
                        },null,Timeout.Infinite,false);
                        try {
                            app.SessionEnding+=(s,e)=>recorder.FinishBeforeExit();
                            LaunchOptions.Initialize(false);
                            if(args.Length!=1 || args[0]!="/startup") recorder.ShowPanel();
                            app.Run();
                        } finally {wait.Unregister(null);}
                    }
                    guard.ReleaseMutex();
                }
                return 0;
            } catch(Exception error) {
                MessageBox.Show("无法继续录制。"+Environment.NewLine+error.Message,"洛茜 · 录屏",MessageBoxButton.OK,MessageBoxImage.Information);
                return 1;
            }
        }
    }
}
