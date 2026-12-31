using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace Rossi
{
    // Interactive diagnostic with an isolated Host, generated foreground,
    // temporary preferences and no user input, clipboard or saved pixels.
    static class CaptureHostTest
    {
        public static int Failures,Checks;
        public static void Verify(bool ok,string line)
        {
            Checks++;if(!ok)Failures++;
            Console.WriteLine((ok?"PASS ":"FAIL ")+line);
        }
        internal static void Dwell(int ms)
        {
            var watch=Stopwatch.StartNew();
            do{Application.DoEvents();Thread.Sleep(2);}while(watch.ElapsedMilliseconds<ms);
        }
        [STAThread]static int Main(string[] args)
        {
            Win.Init();Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
            var area=Screen.PrimaryScreen.Bounds;
            var root=Path.GetFullPath("build/Host-"+Guid.NewGuid().ToString("N").Substring(0,8));
            Directory.CreateDirectory(root);
            string file=Path.Combine(root,"preferences.json");
            new Prefs{Fullscreen=false,ShotHide=true,Top=true,ShotKey=0}.Save(file);
            using(var screen=new Form{StartPosition=FormStartPosition.Manual,AutoScaleMode=AutoScaleMode.None,
                FormBorderStyle=FormBorderStyle.None,Bounds=area,TopMost=true,ShowInTaskbar=false,
                BackColor=Color.FromArgb(81,150,161)})
            using(var app=new Host(file,Path.Combine(root,"offline"),true)){
                screen.Show();screen.Update();Win.DwmFlush();
                EventHandler run=null;
                run=(s,e)=>{
                    Application.Idle-=run;
                    try{app.CheckShotCycle(screen,Array.IndexOf(args,"native")>=0);}
                    catch(Exception ex){Console.WriteLine(ex);Failures++;}
                    finally{app.RequestQuit();}
                };
                Application.Idle+=run;
                Application.Run(app);
            }
            Console.WriteLine("Host capture checks={0} failures={1}",Checks,Failures);
            return Failures>0?1:0;
        }
    }
    internal sealed partial class Host
    {
        [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr hwnd,int msg,IntPtr w,IntPtr l);
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode)] static extern IntPtr GetModuleHandle(string name);
        Rectangle testArea;
        partial void CaptureTestBounds(ref Rectangle area){area=testArea;}
        static void Check(bool ok,string label){CaptureHostTest.Verify(ok,label);}
        static void Pump(int ms){CaptureHostTest.Dwell(ms);}
        int[] Stat(string step)
        {
            GC.Collect();GC.WaitForPendingFinalizers();GC.Collect();
            using(var p=Process.GetCurrentProcess()){
                int gdi=Win.GetGuiResources(p.Handle,0),user=Win.GetGuiResources(p.Handle,1);
                Console.WriteLine("{0} private={1:F1} MiB working={2:F1} MiB managed={3:F1}MiB handles={4} GDI={5} USER={6}",
                    step,p.PrivateMemorySize64/1048576d,p.WorkingSet64/1048576d,GC.GetTotalMemory(false)/1048576d,p.HandleCount,gdi,user);
                return new[]{gdi,user,p.HandleCount,(int)(p.PrivateMemorySize64/1048576d)};
            }
        }
        internal void CheckShotCycle(Form background,bool native)
        {
            testArea=background.Bounds;
            Pump(300);
            Check(pet.Visible && !closing && !locked,"idle companion active on isolated settings");
            var inference=GetModuleHandle("onnxruntime.dll");
            Stat("Idle");
            if(native){
                shortcut=new ShotHotkey(StartCapture);
                Check(shortcut.Change(Keys.Control|Keys.Shift|Keys.F22),"temporary binding");
            }
            Action trigger=()=>{
                if(!native)StartCapture();
                else SendMessage(shortcut.Handle,0x312,(IntPtr)shortcut.Id,(IntPtr)((int)Keys.F22*65536+6));
            };
            panel.Pin(true);
            var timer=Stopwatch.StartNew();
            trigger();
            Win.DwmFlush();
            Console.WriteLine("First trigger through desktop flush {0:f1}ms",timer.Elapsed.TotalMilliseconds);
            Check(editor!=null && editor.Visible && !pet.Visible && !panel.Face.Visible,"trigger freezes screen, hides pet and strip");
            if(editor==null)return;
            Check(editor.Document.Source.GetPixel(100,120).ToArgb()==background.BackColor.ToArgb(),"target window pixels through host");
            var frozen=frames;Pump(280);
            Check(frames==frozen,"no pet painting under the selector");
            Check(editor.Document.Area.Width>0 && editor.Document.Area.Height>0,"initial hover has a real target");
            trigger();Pump(100);
            Check(editor==null && pet.Visible && panel.Held,"second trigger exits and restores held panel");
            panel.Pin(false);
            Menu();menu.View.SetTab(3,true);
            PickSetting(Key.CaptureNow,0);
            Check(editor!=null && editor.Visible && !PreferencesOpen,"capture from settings dismisses that menu");
            editor.CancelCapture();Pump(100);
            DelayCapture();Check(delayShot!=null,"delay scheduled");
            trigger();Check(delayShot==null && editor==null,"second trigger cancels countdown");
            DelayCapture();Pump(3250);
            Check(delayShot==null && editor!=null && editor.Visible,"three-second delayed capture");
            if(editor!=null)editor.Close();
            Pump(50);
            prefs.ShotHide=false;
            trigger();
            Check(pet.Visible && editor!=null,"include companion when configured");
            prefs.ShotHide=true;
            editor.Document.Area=new Rectangle(60,70,475,240);editor.Execute(ShotCommand.Pin);
            Pump(100);
            Check(editor==null && pins.Count==1 && pins[0].TopMost && pins[0].Visible && pet.Visible,"capture to live pinned window");
            trigger();editor.Document.Area=new Rectangle(250,130,572,280);editor.Execute(ShotCommand.Pin);Pump(70);
            Check(pins.Count==2,"independent simultaneous pins");
            var firstPin=pins[0];
            var target=pins[1];
            var mid=(IntPtr)(target.Width/2+(target.Height/2<<16));
            SendMessage(target.Handle,0x201,(IntPtr)1,mid);SendMessage(target.Handle,0x202,IntPtr.Zero,mid);Pump(100);
            Check(target.OwnedForms.Length==1 && target.OwnedForms[0].Visible,"click on a live pin reveals its action strip");
            if(target.OwnedForms.Length==1){
                var actions=target.OwnedForms[0];
                var remove=(IntPtr)(actions.Width*9/10+(actions.Height/2<<16));
                SendMessage(actions.Handle,0x201,(IntPtr)1,remove);SendMessage(actions.Handle,0x202,IntPtr.Zero,remove);Pump(60);
                Check(pins.Count==1 && pins[0]==firstPin && firstPin.Visible && !target.Visible,"live delete keeps the other pin");
            }
            ClosePins();Check(pins.Count==0,"close all pins");
            trigger();locked=true;ShotTick();
            Check(editor==null,"session lock closes overlay");
            trigger();Check(editor==null,"session lock blocks new screenshot");
            locked=false;Wake();Pump(100);
            trigger();screensChanged=true;ShotTick();
            Check(editor==null,"display change closes overlay");
            Pump(150);
            trigger();suspended=true;ShotTick();
            Check(editor==null,"suspend closes overlay");
            suspended=false;Wake();Pump(180);
            var before=Stat("Warmed");
            var samples=new List<double>();int correct=0;
            for(int i=0;i<32;i++){
                timer.Restart();trigger();Win.DwmFlush();
                samples.Add(timer.Elapsed.TotalMilliseconds);
                if(editor==null)throw new InvalidOperationException("capture failed");
                if(editor.Document.Source.GetPixel(121,158).ToArgb()==background.BackColor.ToArgb())correct++;
                editor.Close();Pump(27);
            }
            samples.Sort();
            var after=Stat("After 32 cycles");
            Console.WriteLine("Warm {0}x{1} through desktop flush n={2} median={3:f2}ms p95={4:f2}ms max={5:f2}ms",
                testArea.Width,testArea.Height,samples.Count,samples[16],samples[30],samples[31]);
            Check(correct==samples.Count,"no stale overlays in repeated captures");
            Check(after[0]-before[0]<6 && after[1]-before[1]<6 && after[2]-before[2]<20,"window and GDI handles stable");
            Check(after[3]-before[3]<25,"no retained 4K frame");
            Check(GetModuleHandle("onnxruntime.dll")==inference,"ordinary screenshots and pins do not load the inference runtime");
            ProbeControls(background,trigger);
            Check(recoveries==0 && pet.Visible,"host recovered all interactions without exceptions");
        }
        void ProbeControls(Form window,Action trigger)
        {
            using(var pane=new Panel{BackColor=window.BackColor,Bounds=new Rectangle(135,120,554,402)})
            using(var button=new Button{Bounds=new Rectangle(18,30,160,55),Text="Open folder"})
            using(var rows=new ListBox{Bounds=new Rectangle(22,134,345,200),IntegralHeight=false}){
                rows.Items.AddRange(new object[]{"Kyoto","Kobe","Sapporo","Osaka"});
                pane.Controls.Add(button);pane.Controls.Add(rows);
                window.Controls.Add(pane);window.Activate();window.Refresh();Pump(80);Win.DwmFlush();
                trigger();Pump(140);
                var point=new Point(pane.Left+button.Left+33,pane.Top+button.Top+22);
                var expected=button.Bounds;expected.Offset(pane.Location);
                SendMessage(editor.Handle,0x200,IntPtr.Zero,(IntPtr)(point.X+(point.Y<<16)));
                Check(editor.Document.Area==expected,"native button is immediately available before visual or accessibility probes");
                Pump(290);
                Check(editor.Document.Area==expected,"smart selection finds nested native button "+editor.Document.Area+" expected "+expected);
                var row=rows.GetItemRectangle(1);
                row.Location=window.PointToClient(rows.PointToScreen(row.Location));
                point=new Point(row.Left+76,row.Top+row.Height/2);
                SendMessage(editor.Handle,0x200,IntPtr.Zero,(IntPtr)(point.X+(point.Y<<16)));
                Pump(360);
                Check(editor.Document.Area==row,"native list row "+editor.Document.Area+" expected "+row);
                editor.Close();Pump(100);
            }
        }
    }
}
