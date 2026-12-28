using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;
using System.Diagnostics;

namespace Rossi
{
    internal static class StackTest
    {
        internal static int Checks,Bad;
        [STAThread]static int Main(){
            Win.Init();Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
            string path=Path.GetFullPath("QA/Layer-"+Guid.NewGuid().ToString("N").Substring(0,8));
            Directory.CreateDirectory(path);
            var file=Path.Combine(path,"preferences.json");
            var opts=new Prefs{Size=200,Top=true,Fullscreen=false,WatchCodex=false,Titles=false};
            opts.Save(file);
            using(var app=new Host(file,Path.Combine(path,"absent"),true))Application.Run(app);
            Console.WriteLine("Checks="+Checks+" failures="+Bad);
            return Checks<12 || Bad>0?1:0;
        }
    }
    internal sealed partial class Host
    {
        void AssertZ(bool ok,string what){
            StackTest.Checks++;if(!ok)StackTest.Bad++;
            Console.WriteLine((ok?"PASS ":"FAIL ")+what);
        }
        static bool NativeTop(Layer w){return (Win.GetWindowLong(w.Handle,-20)&8)!=0;}
        void FakeLoss(Layer layer,bool raise){
            if(!testing || SystemInformation.VirtualScreen.IntersectsWith(layer.ActualBounds))throw new InvalidOperationException("Requires offscreen test fixture.");
            var before=layer.ActualBounds;
            IntPtr fg=Win.GetForegroundWindow();
            bool ok=Win.SetWindowPos(layer.Handle,raise?Win.Topmost:Win.Normal,0,0,0,0,0x0213);
            AssertZ(ok && NativeTop(layer)==raise && layer.ActualBounds==before,"isolated stack change only");
            AssertZ(fg==Win.GetForegroundWindow(),"fixture never takes focus");
        }
        int stageZ;
        double beganZ;
        Rectangle initial;
        long countFrames;
        void MarkZ(double now){beganZ=now;stageZ++;}
        partial void TestHooks(double now)
        {
            if(now>13){AssertZ(false,"timeout");ExitThread();return;}
            double d=now-beganZ;
            switch(stageZ){
                case 0:if(d>.52){
                    var screenA=new Rectangle(-1920,0,1920,1080);
                    var usable=new Rectangle(-1920,0,1920,1040);
                    AssertZ(Win.CoversDisplay(screenA,usable,Rectangle.Inflate(usable,8,8),true),"maximized with invisible border");
                    AssertZ(Win.CoversDisplay(screenA,usable,usable),"a browser filling the work area hides the pet");
                    AssertZ(Win.CoversDisplay(screenA,usable,screenA),"borderless fullscreen on negative monitor");
                    AssertZ(!Win.CoversDisplay(screenA,usable,new Rectangle(-1920,0,960,1040)),"a snapped window does not hide the pet");
                    AssertZ(prefs.Top && pet.Visible && NativeTop(pet),"starts in requested native band");
                    initial=pet.ActualBounds;countFrames=frames;
                    FakeLoss(pet,false);
                    AssertZ(prefs.Top && !NativeTop(pet),"reproduce enabled preference with missing native style");
                    MarkZ(now);}break;
                case 1:if(NativeTop(pet)||d>.85){
                    Console.WriteLine("Pet first check after demotion {0:F1} ms",d*1000);
                    AssertZ(NativeTop(pet) && d<.48 && frames>countFrames,"recovers during normal use");
                    AssertZ(pet.ActualBounds==initial,"position and size preserved");
                    panel.Pin(true);MarkZ(now);}break;
                case 2:if(d>.54){
                    AssertZ(panel.Face.Visible && NativeTop(panel.Face) && panel.Held,"pinned panel starts above normal windows");
                    FakeLoss(panel.Face,false);MarkZ(now);}break;
                case 3:if(NativeTop(panel.Face) || d>.82){
                    AssertZ(NativeTop(panel.Face) && d<.48 && panel.Held && panel.Open,"recover pinned panel without closing");
                    panel.Reset();prefs.Top=false;pet.TopMost=false;panel.Apply(false);
                    MarkZ(now);}break;
                case 4:if(d>1.18){
                    AssertZ(!NativeTop(pet) && !prefs.Top,"no forced promotion while disabled");
                    FakeLoss(pet,true);MarkZ(now);}break;
                case 5:if(!NativeTop(pet) || d>.83){
                    AssertZ(!NativeTop(pet) && !prefs.Top,"honor opt-out even after stray promotion");
                    prefs.Top=true;pet.TopMost=true;panel.Apply(false);SetPass(true);MarkZ(now);}break;
                case 6:if(d>.31){
                    FakeLoss(pet,false);MarkZ(now);}break;
                case 7:if(NativeTop(pet)||d>.83){
                    AssertZ(NativeTop(pet) && (Win.GetWindowLong(pet.Handle,-20)&32)!=0,"repair preserves click-through");
                    SetPass(false);Menu();MarkZ(now);}break;
                case 8:if(d>.46){
                    AssertZ(menu.Face.Visible && NativeTop(menu.Face),"settings visible in topmost tier");
                    FakeLoss(menu.Face,false);MarkZ(now);}break;
                case 9:if(NativeTop(menu.Face)||d>.83){
                    AssertZ(NativeTop(menu.Face) && menu.Enabled,"settings remains usable");
                    menu.CloseNow();hidden=true;MarkZ(now);}break;
                case 10:if(d>.34){
                    AssertZ(!pet.Visible && !panel.Presenting,"never unhide a suspended pet");
                    hidden=false;MarkZ(now);}break;
                case 11:if(d>.33){
                    AssertZ(pet.Visible && NativeTop(pet) && !Win.IsIconic(pet.Handle),"correct after hide and restore");
                    AssertZ(recoveries==0 && pet.Errors+panel.Errors+menu.Face.Errors==0,"no render faults");
                    ExitThread();return;}break;
            }
        }
    }
}
