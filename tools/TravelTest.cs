using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace Rossi
{
    internal static class TravelTest
    {
        internal static int Counts,Failures;
        [STAThread] static int Main(){
            Win.Init();Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
            string dir=Path.GetFullPath("QA/Travel-"+Guid.NewGuid().ToString("N").Substring(0,7));
            Directory.CreateDirectory(dir);
            // Older installations do not have new preferences. Test actual migration too.
            var save=Path.Combine(dir,"prefs.json");
            File.WriteAllText(save,"{\"Size\":132,\"Fullscreen\":false,\"Titles\":false,\"WatchCodex\":false,\"FrameLimit\":60}");
            using(var host=new Host(save,Path.Combine(dir,"absent"),true))Application.Run(host);
            Console.WriteLine("Checks="+Counts+" failures="+Failures);
            return Counts<9 || Failures>0?1:0;
        }
    }
    internal sealed partial class Host
    {
        double hoverAt,openAt,readyAt,awayAt,closingAt;
        bool staged,clicked,farStarted;
        Rectangle fixture;
        void AssertPath(bool ok,string item){
            Console.WriteLine((ok?"PASS ":"FAIL ")+item);
            TravelTest.Counts++;
            if(!ok)TravelTest.Failures++;
        }
        partial void TestHooks(double now){
            if(!staged && now>.48){
                staged=true;
                AssertPath(prefs.StandMinutes==45 && prefs.RevealResults && prefs.Size==132,"legacy prefs migrate");
                AssertPath(!SystemInformation.VirtualScreen.IntersectsWith(pet.ActualBounds),"isolated");
                // WindowFromPoint can't hit a test surface outside the monitor.
                panel.PetHandle=IntPtr.Zero;prefs.ActivityDisplay=2;
                var e=new WorkInfo{Online=true,Active=3,Mode=ActionKind.Working,Entries=new Entry[3]};
                for(int i=0;i<3;i++)e.Entries[i]=new Entry{Mode=ActionKind.Working,Order=i+1,Id="fixture"+i,Changed=WorkTracker.Now,Started=WorkTracker.Now};
                inbox.Update(e);activity=ActionKind.Working;
                hoverAt=now;
            }
            if(now>8){AssertPath(false,"timeout");ExitThread();}
        }
        partial void SampleTestPointer(double now,ref Point mouse){
            if(!staged){mouse=Point.Empty;return;}
            double t=now-hoverAt;
            var start=new Point(anchor.X,anchor.Y-(int)(94*scale));
            mouse=start;
            if(t<.46)return;
            if(!clicked){
                clicked=true;lastPress=0;pressed=true;
                MouseUp(this,new MouseEventArgs(MouseButtons.Left,1,56,79,0));
                AssertPath(motion.Opening && !panel.Held,"single click is unpinned");
                fixture=panel.Face.ActualBounds;
            }
            double u=Math.Max(0,Math.Min(1,(t-.46)/.64));
            Point dest=new Point(fixture.Left+(int)(31*dpi),fixture.Bottom-(int)(28*dpi));
            mouse=new Point((int)Math.Round(start.X+(dest.X-start.X)*u),(int)Math.Round(start.Y+(dest.Y-start.Y)*u));
            if(t<1.1)return;
            if(t<2.4){
                double v=(t-1.1)/1.30;
                mouse=new Point(dest.X+(int)((fixture.Width-62*dpi)*v),dest.Y-(int)((fixture.Height-56*dpi)*v));
            }
            else if(t<3.15){
                // Rest in the first air gap, far longer than the near-edge grace.
                mouse=new Point(fixture.Left+fixture.Width/2,fixture.Top+(int)((Glass.Pad+4+65)*dpi));
            }
            else if(t<3.45)mouse=new Point(fixture.Left-(int)(17*dpi),fixture.Top+(int)(49*dpi));
            else if(t<3.72)mouse=dest;
            else{
                if(!farStarted){
                    farStarted=true;awayAt=now;
                    AssertPath(continuous && !panel.Held,"diagonal approach, two gaps, near miss and return never dismiss or pin");
                }
                mouse=new Point(workArea.Left+90,workArea.Top+80);
            }
        }
        bool continuous=true;
        partial void PostFrame(double now,Scene scene){
            if(!staged)return;
            if(!farStarted && motion.Opening && openAt==0)openAt=now;
            if(!farStarted && readyAt==0 && motion.Reached>=.92)readyAt=now;
            if(!farStarted && now-hoverAt>.35 && (!motion.Opening || !panel.Presenting || motion.Reached<.9))continuous=false;
            if(!farStarted)return;
            if(!motion.Opening && closingAt==0)closingAt=now;
            if(panel.Presenting)return;
            Console.WriteLine("Onset {0:0.0} ms, interactive {1:0.0} ms, distant leave {2:0.0} ms, invisible by {3:0.0} ms.",
                1000*(openAt-hoverAt),1000*(readyAt-hoverAt),1000*(closingAt-awayAt),1000*(now-awayAt));
            AssertPath(openAt>hoverAt && openAt-hoverAt<.15,"hover triggers within 150ms");
            AssertPath(readyAt>openAt && readyAt-hoverAt<.32,"controls respond quickly");
            AssertPath(closingAt-awayAt>=.13 && closingAt-awayAt<.245,"far departure starts close promptly");
            AssertPath(now-awayAt<.43 && !panel.Held && !panel.Face.Visible,"no permanent panel or invisible rectangle");
            AssertPath(recoveries==0 && panel.Errors+pet.Errors==0,"no rendering faults");
            ExitThread();
        }
    }
}