using System;
using System.IO;
using System.Drawing;
using System.Diagnostics;
using System.Globalization;

namespace Rossi.Recording
{
    internal static partial class Tests
    {
        internal static string Output;
        static int checks;
        internal static void Check(bool ok, string why)
        {
            if (!ok) throw new InvalidOperationException(why);
            ++checks;
        }
        [STAThread]
        static int Main(string[] args)
        {
            CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
            Output = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Check-" + Guid.NewGuid().ToString("N").Substring(0,8));
            Directory.CreateDirectory(Output);
            Console.WriteLine("Fixtures: " + Output);
            try {
                foreach(string which in args) {
                    bool ran = false;
                    if (which=="unit") { ConfigTests(); ran=true; }
                    RunMedia(which, ref ran);
                    RunCapture(which, ref ran);
                    RunAudio(which, ref ran);
                    RunMovie(which, ref ran);
                    RunSession(which, ref ran);
                    RunPanel(which, ref ran);
                    DesktopTests(which,ref ran);
                    PlaybackTests(which,ref ran);
                    CostTests(which,ref ran);
                    ReplayTests(which,ref ran);
                    Edges(which,ref ran);
                    SignalTests(which,ref ran);
                    QualityTests(which,ref ran);
                    MotionDemo(which,ref ran);
                    Check(ran,"unknown case " + which);
                }
                Console.WriteLine("PASS {0} checks", checks);
                return 0;
            } catch(Exception error) { Console.Error.WriteLine(error); return 1; }
        }
        static partial void RunMedia(string which, ref bool ran);
        static partial void RunCapture(string which, ref bool ran);
        static partial void RunAudio(string which, ref bool ran);
        static partial void RunMovie(string which, ref bool ran);
        static partial void RunSession(string which, ref bool ran);
        static partial void RunPanel(string which, ref bool ran);

        static void ConfigTests()
        {
            var c = new Config();
            Check(!c.KeepAwake,"no power changes at startup");
            c.KeepAwake=true;
            Check(c.Game && c.SystemAudio && !c.Microphone, "system sound, mic opt-in");
            var hd = c.Plan(new Size(2560,1440));
            var uhd=new Config{Game=false};
            var film=uhd.Plan(new Size(3840,2160));uhd.Fps=60;
            var fast=uhd.Plan(new Size(3840,2160));
            Check(fast.QualitySpeed<film.QualitySpeed && fast.QualitySpeed>=hd.QualitySpeed &&
                fast.Bitrate>film.Bitrate && fast.Size==film.Size,"reserve hardware throughput on high pixel rates");
            Check(!hd.Hevc,"H.264 by default for broad playback");
            c.Hevc=true;
            var compact=c.Copy().Plan(new Size(2560,1440));
            Check(compact.Hevc && compact.Bitrate<hd.Bitrate,"hardware HEVC reduces the target size at the same preset");
            c.Bitrate=31;Check(c.Plan(new Size(2560,1440)).Bitrate==31000000,"HEVC respects manual target");c.Bitrate=0;
            Check(hd.Size==new Size(1920,1080) && hd.Fps==60, "game limits UHD without stretching");
            var portrait=c.Plan(new Size(1080,1920));
            Check(portrait.Size==new Size(1080,1920), "portrait aspect ratio");
            c.Select(false);
            Check(!c.Hevc,"different codecs by recording mode");
            Check(c.Plan(new Size(2560,1440)).Size==new Size(2560,1440) && !c.Cursor, "video at source resolution");
            c.Fps=24;c.Height=720;c.Quality=0;
            var p=c.Plan(new Size(1920,1080));
            Check(p.Size==new Size(1280,720) && p.Fps==24, "720p24");
            Check(c.Plan(new Size(800,601)).Size==new Size(800,600), "never upscale, even for NV12");
            var wide=c.Plan(new Size(3440,1440));
            Check(wide.Size==new Size(1720,720),"ultrawide");
            c.Quality=2;
            Check(c.Plan(new Size(1920,1080)).Bitrate>p.Bitrate,"quality adjusts bitrate");
            Check(p.BytesPerHour>0 && p.AvailableSeconds(0)==0 && p.AvailableSeconds(p.BytesPerHour+VideoPlan.Reserve)==3600,"disk reserve and hours");
            Check(p.Time(24*60*60*12)==432000000000L, "12h rational timeline");
            c.Select(true);
            Check(c.Fps==60 && c.Hevc,"changing video profile leaves game settings alone");
            c.Select(false);
            Check(c.Fps==24 && c.Height==720 && c.Quality==2, "both profiles persist controls");
            var path=Path.Combine(Output,"记录设置.json");
            c.Software=true;
            c.Folder=Path.Combine(Output,"录像 空格"); c.Save(path); c.Save(path);
            var d=Config.Read(path);
            Check(d.Plan(new Size(1280,720)).Software && !d.Hevc && d.Play.Hevc && !d.Play.Software,"software selection preserved independently");
            d.Hevc=true;
            Check(!d.Software && d.Hevc,"HEVC selection clears software mode");
            Check(d.KeepAwake && d.Copy().KeepAwake,"persist awake preference without changing Windows settings");
            Check(d.Folder==c.Folder && !d.Game && d.Fps==24 && d.Height==720, "restore preferences");
            File.WriteAllText(path,"{bad");
            Check(!Config.Read(path).Microphone && Config.Read(path).Game,"corrupt settings fail closed");
            File.WriteAllText(path,"{\"Video\":{\"Fps\":444,\"Height\":-2,\"Quality\":42},\"Game\":false,\"Play\":null,\"Folder\":\"relative\"}");
            var bad=Config.Read(path);
            Check(bad.Fps==30 && bad.Height==0 && bad.Quality==2 && Path.IsPathRooted(bad.Folder),"invalid options normalized");
            foreach(string folder in new[]{@"C:relative",@"\relative",@"D:",@"D:\folder\..\bad|name"}) {
                File.WriteAllText(path,new System.Web.Script.Serialization.JavaScriptSerializer().Serialize(new {Folder=folder}));
                Check(Config.Read(path).Folder==Config.DefaultFolder,"relative or unusable folder cannot become the destination");
            }
            var stamp = new DateTime(2026,12,30,23,59,59);
            using(var a=Clips.Create(c.Folder,stamp))
            using(var b=Clips.Create(c.Folder,stamp))
                Check(a.Name!=b.Name && Path.GetExtension(a.Name)==".mp4" && File.Exists(b.Name),"identical seconds no overwrite");
            Console.WriteLine("PASS profiles, clock, paths and disk protection");
        }
    }
}
