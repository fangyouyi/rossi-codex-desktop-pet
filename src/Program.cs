using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;

[assembly:AssemblyTitle("洛茜 · Rossi")]
[assembly:AssemblyDescription("A lightweight Windows companion for local Codex sessions")]
[assembly:AssemblyProduct("Rossi Companion")]
[assembly:AssemblyVersion("2.7.0.0")]
[assembly:AssemblyFileVersion("2.7.0.0")]

namespace Rossi
{
    internal static class Single
    {
        const string Prefix=@"Local\Rossi.Companion.w1.";
        static EventWaitHandle quit, show;
        internal static void Log(Exception ex)
        {
            try{
                var dir=Prefs.DataRoot;
                Directory.CreateDirectory(dir);
                string file=Path.Combine(dir,"errors.txt");
                if(File.Exists(file) && new FileInfo(file).Length>24576)File.WriteAllText(file,"");
                string method=ex.TargetSite==null?"unknown":ex.TargetSite.Name;
                File.AppendAllText(file,DateTime.UtcNow.ToString("u")+" "+ex.GetType().Name+" "+method+Environment.NewLine);
            }catch(Exception){}
        }
        internal static bool Commands(Host app)
        {
            if(quit!=null && quit.WaitOne(0)){app.RequestQuit();return true;}
            if(show!=null && show.WaitOne(0))app.ShowAgain(false);
            return false;
        }
        [STAThread]
        static int Main(string[] args)
        {
            bool stop=args.Length==1 && String.Equals(args[0],"/quit",StringComparison.OrdinalIgnoreCase);
            bool owner;
            try{
                using(var control=new Mutex(true,Prefix+"instance",out owner))
                using(quit=new EventWaitHandle(false,EventResetMode.AutoReset,Prefix+"quit"))
                using(show=new EventWaitHandle(false,EventResetMode.AutoReset,Prefix+"show"))
                {
                    if(!owner || stop)
                    {
                        if(!owner){if(stop)quit.Set();else show.Set();}
                        return 0;
                    }
                    try{
                        Win.Init();Application.EnableVisualStyles();
                        Application.SetCompatibleTextRenderingDefault(false);
                        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
                        using(var app=new Host(Prefs.UserSettings,SessionMonitor.DefaultRoot(),false)){
                            LaunchOptions.Initialize(args.Length==1 && args[0]=="/noShortcut");
                            Application.Run(app);
                        }
                    }
                    finally{control.ReleaseMutex();}
                }
                return 0;
            }
            catch(Exception e){Log(e);return 1;}
        }
    }
}
