using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Rossi
{
    // Opt-in interactive regression. Everything inside the crop is covered by
    // our own generated page. No clipboard, saved screen pixels or global input.
    static class ScrollWindowTest
    {
        sealed class Paper:Form
        {
            internal readonly Bitmap Page;
            internal int Offset,Wheels;
            internal bool AllowWheel;
            internal Paper(Rectangle bounds)
            {
                AutoScaleMode=AutoScaleMode.None;StartPosition=FormStartPosition.Manual;
                FormBorderStyle=FormBorderStyle.None;ShowInTaskbar=false;
                TopMost=true;Bounds=bounds;DoubleBuffered=true;
                Page=new Bitmap(bounds.Width,bounds.Height+1700,PixelFormat.Format32bppRgb);
                using(var g=Graphics.FromImage(Page))
                using(var font=new Font("Segoe UI",20,FontStyle.Bold,GraphicsUnit.Pixel)){
                    g.Clear(Color.WhiteSmoke);
                    var random=new Random(39);
                    for(int i=0;i<Page.Height;i+=38){
                        for(int j=0;j<Page.Width;j+=37){
                            using(var c=new SolidBrush(Color.FromArgb(random.Next(55,255),random.Next(55,255),random.Next(55,255))))
                                g.FillRectangle(c,j+4,i+3,28,random.Next(10,30));
                        }
                        g.FillRectangle(Brushes.White,28,i+1,235,32);
                        g.DrawString("Rossi test   /   "+i,font,Brushes.DarkSlateGray,34,i+3);
                    }
                }
            }
            protected override bool ShowWithoutActivation {get{return true;}}
            protected override void OnPaint(PaintEventArgs e){e.Graphics.DrawImageUnscaled(Page,0,-Offset);}
            protected override void OnMouseWheel(MouseEventArgs e)
            {
                if(AllowWheel && e.Delta==-120){
                    Wheels++;
                    ShowAt(Math.Min(348,Offset+116));
                }
            }
            internal void ShowAt(int offset)
            {
                Offset=offset;Refresh();Win.DwmFlush();
            }
            protected override void Dispose(bool disposing)
            {
                if(disposing)Page.Dispose();base.Dispose(disposing);
            }
        }
        static int checks,failures;
        static void Check(bool ok,string name)
        {
            checks++;if(!ok)failures++;
            Console.WriteLine((ok?"PASS ":"FAIL ")+name);
        }
        [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr window,int msg,IntPtr w,IntPtr l);
        static void Mouse(Control control,int msg,int x,int y)
        {
            SendMessage(control.Handle,msg,(IntPtr)(msg==0x201?1:0),(IntPtr)((x&65535)|((y&65535)<<16)));
        }
        static Rectangle Box(ScrollCapture dialog,string field)
        {
            return (Rectangle)typeof(ScrollCapture).GetField(field,BindingFlags.Instance|BindingFlags.NonPublic).GetValue(dialog);
        }
        static string Status(ScrollCapture dialog)
        {
            var flags=BindingFlags.Instance|BindingFlags.NonPublic;
            return "focus="+dialog.ContainsFocus+" active="+(Form.ActiveForm==dialog)+
                " auto="+dialog.Automatic+" state="+typeof(ScrollCapture).GetField("state",flags).GetValue(dialog)+
                " reason="+typeof(ScrollCapture).GetField("paused",flags).GetValue(dialog)+
                " current="+typeof(ScrollCapture).GetMethod("SameTarget",flags).Invoke(dialog,null)+
                " modifiers="+Control.ModifierKeys;
        }
        static bool FocusPaused(ScrollCapture dialog)
        {
            var field=typeof(ScrollCapture).GetField("paused",BindingFlags.Instance|BindingFlags.NonPublic);
            var message=field.GetValue(dialog) as string;
            return !dialog.Automatic && message!=null && message.Contains("焦点");
        }
        static void Pump(int ms)
        {
            var timer=Stopwatch.StartNew();
            do{Application.DoEvents();System.Threading.Thread.Sleep(4);}while(timer.ElapsedMilliseconds<ms);
        }
        // A real desktop can switch focus during the trial. Only the test
        // driver may simulate a second user click. Never retry a bad match,
        // a changed target, a timeout or a failed wheel delivery.
        static bool ResumeAfterFocusChange(ScrollCapture dialog,IntPtr target,Point center,int steps,ref int clicks)
        {
            if(steps>=4 || clicks>=2 || !FocusPaused(dialog) || dialog.Target!=target ||
                Win.WindowFromPoint(center)!=target || Control.ModifierKeys!=Keys.None)return false;
            clicks++;
            Console.WriteLine("Focus changed after {0} steps. Simulating an explicit press. {1}",steps,Status(dialog));
            dialog.Activate();dialog.Focus();
            if(!dialog.ContainsFocus || !FocusPaused(dialog) || Win.WindowFromPoint(center)!=target)return false;
            Press(dialog,"autoButton");
            Check(dialog.Automatic,"explicit resume on the original test window");
            return dialog.Automatic;
        }
        static void Press(ScrollCapture dialog,string field)
        {
            var r=Box(dialog,field);
            Mouse(dialog,0x201,r.X+r.Width/2,r.Y+r.Height/2);
            Mouse(dialog,0x202,r.X+r.Width/2,r.Y+r.Height/2);
        }
        static unsafe bool EqualsCrop(Bitmap result,Bitmap original,Rectangle area)
        {
            if(result.Size!=area.Size)return false;
            var a=result.LockBits(new Rectangle(Point.Empty,result.Size),ImageLockMode.ReadOnly,PixelFormat.Format32bppArgb);
            var b=original.LockBits(area,ImageLockMode.ReadOnly,PixelFormat.Format32bppArgb);
            int errors=0,above=0,minX=area.Width,minY=area.Height,maxX=0,maxY=0;
            try{
                for(int y=0;y<area.Height;y++){
                    uint* p=(uint*)((byte*)a.Scan0+y*a.Stride);
                    uint* q=(uint*)((byte*)b.Scan0+y*b.Stride);
                    for(int x=0;x<area.Width;x++)if(((p[x]^q[x])&0xffffff)!=0){
                        errors++;
                        for(int k=0;k<24;k+=8)if(Math.Abs((int)((p[x]>>k)&255)-(int)((q[x]>>k)&255))>3){above++;break;}
                        minX=Math.Min(minX,x);minY=Math.Min(minY,y);
                        maxX=Math.Max(maxX,x);maxY=Math.Max(maxY,y);
                    }
                }
                if(errors!=0)Console.WriteLine("differences={0} >3={1} box=({2},{3})-({4},{5})",errors,above,minX,minY,maxX,maxY);
                return errors==0;
            }
            finally{result.UnlockBits(a);original.UnlockBits(b);}
        }
        static void Trial(Paper paper,Painter artist,string mode)
        {
            bool full=mode=="overlap";
            var desktop=new ShotDesktop(paper.Bounds);
            var crop=full?new Rectangle(8,8,paper.Width-16,paper.Height-16):
                new Rectangle(53,34,paper.Width-112,paper.Height-245);
            int step=0;
            paper.ShowAt(0);
            using(var first=paper.Page.Clone(new Rectangle(Point.Empty,paper.ClientSize),PixelFormat.Format32bppRgb))
            using(var editor=new ShotEditor(ShotFrame.From(first),desktop,new Prefs(),artist.Portrait))
            using(var driver=new Timer{Interval=250}){
                editor.Show();Application.DoEvents();
                Mouse(editor,0x201,crop.Left,crop.Top);
                Mouse(editor,0x200,crop.Right,crop.Bottom);Mouse(editor,0x202,crop.Right,crop.Bottom);
                Check(editor.Document.Area==crop,mode+" select live crop");
                var watch=Stopwatch.StartNew();
                driver.Tick+=(s,e)=>{
                    ScrollCapture dialog=null;
                    foreach(Form f in Application.OpenForms)if(f is ScrollCapture)dialog=(ScrollCapture)f;
                    if(watch.ElapsedMilliseconds>6000){
                        driver.Stop();Check(false,"dialog timeout");editor.CancelCapture();return;
                    }
                    if(dialog==null || !dialog.Visible)return;
                    switch(++step){
                        case 1:
                            Check(Box(dialog,"band").IntersectsWith(Box(dialog,"bar"))==full,mode+" controls placement");
                            if(mode=="back"){Press(dialog,"back");break;}
                            if(mode=="cancel"){Mouse(dialog,0x205,3,3);break;}
                            paper.ShowAt(107);break;
                        case 2:paper.ShowAt(242);break;
                        case 3:paper.ShowAt(320);break;
                        case 4:if(mode=="undo")Press(dialog,"undo");break;
                        case 5:Press(dialog,"done");break;
                    }
                };
                driver.Start();
                editor.Execute(ShotCommand.Scroll);
                driver.Stop();Application.DoEvents();
                if(mode=="cancel"){Check(editor.IsDisposed,"cancel closes editor and dialog");return;}
                Check(!editor.IsDisposed && editor.Visible,mode+" returns to editor");
                if(editor.IsDisposed)return;
                var doc=editor.Document;
                if(mode=="back"){Check(doc.Area==crop,"back keeps crop intact");return;}
                crop.Height+=mode=="undo"?242:320;
                Check(crop.Size==doc.Area.Size,mode+" all live sections stitched, expected "+crop.Size+", actual "+doc.Area.Size);
                using(var result=doc.Render())
                    Check(EqualsCrop(result,paper.Page,crop),mode+" exact RGB, no seam or control pixels");
                editor.Execute(ShotCommand.Number);
                Mouse(editor,0x201,paper.Width/2,paper.Height/2);Mouse(editor,0x202,paper.Width/2,paper.Height/2);
                Check(doc.CanUndo,mode+" stitched image remains editable");
                editor.Close();
            }
        }
        static void AutoTrial(Paper paper)
        {
            paper.ShowAt(0);paper.AllowWheel=true;
            var crop=new Rectangle(paper.Left+60,paper.Top+40,paper.Width-123,paper.Height-217);
            var center=new Point(crop.X+crop.Width/2,crop.Y+crop.Height/2);
            using(var dialog=new ScrollCapture(paper.Bounds,crop,1.25f,false)){
                dialog.Show();dialog.Activate();Application.DoEvents();
                if(dialog.Target!=paper.Handle || Win.WindowFromPoint(center)!=paper.Handle){
                    Check(false,"automatic test requires the synthetic window under the center");return;
                }
                Check(!dialog.Automatic && paper.Wheels==0,"manual mode by default");
                Press(dialog,"autoButton");
                Check(dialog.Automatic,"one-click automatic mode");
                var timer=Stopwatch.StartNew();
                int clicks=0;
                while(timer.ElapsedMilliseconds<6500 && (dialog.Automatic ||
                    ResumeAfterFocusChange(dialog,paper.Handle,center,paper.Wheels,ref clicks))){
                    Application.DoEvents();System.Threading.Thread.Sleep(4);
                }
                Check(!dialog.Automatic && paper.Wheels==4 && paper.Offset==348,
                    "automatic stops after one non-moving step (wheel count "+paper.Wheels+") "+Status(dialog));
                Press(dialog,"done");
                using(var result=dialog.Result){
                    crop.Offset(-paper.Left,-paper.Top);crop.Height+=348;
                    Check(result!=null && EqualsCrop(result,paper.Page,crop),"automatic scroll preserves exact contents");
                }
                dialog.Close();
            }
            paper.ShowAt(0);paper.Wheels=0;
            using(var dialog=new ScrollCapture(paper.Bounds,new Rectangle(paper.Left+65,paper.Top+43,paper.Width-140,paper.Height-216),1,false)){
                dialog.Show();dialog.Activate();Application.DoEvents();
                if(dialog.Target!=paper.Handle || Win.WindowFromPoint(center)!=paper.Handle){
                    Check(false,"safety test requires the synthetic window");return;
                }
                Press(dialog,"autoButton");
                Press(dialog,"autoButton");
                Check(!dialog.Automatic && paper.Wheels==0,"pause takes effect before the next wheel message");
                using(var other=new Form{StartPosition=FormStartPosition.Manual,ShowInTaskbar=false,
                    FormBorderStyle=FormBorderStyle.None,TopMost=true,Bounds=new Rectangle(paper.Left,paper.Bottom-100,140,75)}){
                    Press(dialog,"autoButton");
                    Check(dialog.Automatic && dialog.ContainsFocus,"scroll starts with the controls focused");
                    other.Show();other.Activate();Pump(315);
                    Check(!dialog.ContainsFocus && FocusPaused(dialog) && paper.Wheels==0,
                        "focus loss explains the pause and blocks the next wheel "+Status(dialog));
                    paper.ShowAt(40);Pump(220);
                    Check(FocusPaused(dialog) && paper.Wheels==0,"a late page update preserves the focus hint");
                    other.Close();dialog.Activate();dialog.Focus();Pump(315);
                    Check(dialog.ContainsFocus && FocusPaused(dialog) && paper.Wheels==0,
                        "focus alone never restarts automatic scrolling");
                    Press(dialog,"autoButton");
                    Check(dialog.Automatic,"an explicit press resumes scrolling");
                    Press(dialog,"autoButton");
                }
                using(var shield=new Form{StartPosition=FormStartPosition.Manual,ShowInTaskbar=false,
                    FormBorderStyle=FormBorderStyle.None,TopMost=true,Bounds=new Rectangle(center.X-64,center.Y-64,128,128)}){
                    shield.Show();Application.DoEvents();
                    dialog.Activate();Application.DoEvents();
                    Press(dialog,"autoButton");
                    Check(!dialog.Automatic && paper.Wheels==0,"a changed target cannot receive a wheel message");
                }
                dialog.Close();
            }
            paper.AllowWheel=false;
        }
        static void ModalAuto(Rectangle area,Painter artist)
        {
            // The real editor uses a modal loop. Keep the underlying test
            // control on a second UI thread, just like a different application.
            var ready=new System.Threading.ManualResetEventSlim();
            Paper paper=null;
            IntPtr target=IntPtr.Zero;
            var thread=new System.Threading.Thread(()=>{
                using(var view=new Paper(area)){
                    view.AllowWheel=true;
                    view.Shown+=(s,e)=>{
                        paper=view;target=view.Handle;
                        view.ShowAt(0);
                        ready.Set();
                    };
                    Application.Run(view);
                }
            });
            thread.IsBackground=true;
            thread.SetApartmentState(System.Threading.ApartmentState.STA);
            thread.Start();
            try{
                if(!ready.Wait(5000))throw new TimeoutException("synthetic scroll surface");
                var desk=new ShotDesktop(area);
                var crop=new Rectangle(60,40,area.Width-123,area.Height-217);
                var center=new Point(area.X+crop.X+crop.Width/2,area.Y+crop.Y+crop.Height/2);
                using(var first=(Bitmap)paper.Invoke(new Func<Bitmap>(()=>paper.Page.Clone(
                    new Rectangle(Point.Empty,area.Size),PixelFormat.Format32bppRgb))))
                using(var editor=new ShotEditor(ShotFrame.From(first),desk,new Prefs(),artist.Portrait))
                using(var driver=new Timer{Interval=90}){
                    editor.Show();Application.DoEvents();
                    Mouse(editor,0x201,crop.Left,crop.Top);
                    Mouse(editor,0x200,crop.Right,crop.Bottom);Mouse(editor,0x202,crop.Right,crop.Bottom);
                    bool started=false;
                    int clicks=0;
                    var clock=Stopwatch.StartNew();
                    driver.Tick+=(s,e)=>{
                        if(clock.ElapsedMilliseconds>6500){
                            driver.Stop();Check(false,"modal scroll timed out");editor.CancelCapture();return;
                        }
                        ScrollCapture dialog=null;
                        foreach(Form f in Application.OpenForms)if(f is ScrollCapture)dialog=(ScrollCapture)f;
                        if(dialog==null || !dialog.Visible)return;
                        if(!started){
                            if(dialog.Target!=target || Win.WindowFromPoint(center)!=target){
                                Check(false,"automatic target must be the controlled page");
                                driver.Stop();editor.CancelCapture();return;
                            }
                            Console.WriteLine("Modal start "+Status(dialog));
                            started=true;Press(dialog,"autoButton");
                            Check(dialog.Automatic && dialog.Modal,"automatic mode in modal editor");
                        }else if(!dialog.Automatic){
                            int sent=(int)paper.Invoke(new Func<int>(()=>paper.Wheels));
                            if(ResumeAfterFocusChange(dialog,target,center,sent,ref clicks))return;
                            Console.WriteLine("Modal end "+Status(dialog));driver.Stop();Press(dialog,"done");
                        }
                    };
                    driver.Start();editor.Execute(ShotCommand.Scroll);
                    driver.Stop();
                    int steps=(int)paper.Invoke(new Func<int>(()=>paper.Wheels));
                    Check(!editor.IsDisposed && editor.Visible && steps==4,"modal editor restores after bottom, steps="+steps);
                    if(!editor.IsDisposed){
                        crop.Height+=348;
                        using(var rendered=editor.Document.Render())
                        using(var expected=(Bitmap)paper.Invoke(new Func<Bitmap>(()=>(Bitmap)paper.Page.Clone())))
                            Check(EqualsCrop(rendered,expected,crop),"modal stitch matches document pixels");
                        editor.Close();
                    }
                }
            }
            finally{
                if(paper!=null)paper.BeginInvoke(new Action(paper.Close));
                Check(thread.Join(4000),"secondary UI thread shut down");
                ready.Dispose();
            }
        }
        [STAThread]static int Main(string[] args)
        {
            Win.Init();Application.EnableVisualStyles();
            var area=Screen.PrimaryScreen.WorkingArea;
            area=new Rectangle(area.X+35,area.Y+35,Math.Min(1120,area.Width-70),Math.Min(800,area.Height-70));
            if(area.Height<540 || area.Width<640)throw new InvalidOperationException("Use an interactive display.");
            if(Array.IndexOf(args,"repeat")>=0){
                using(var artist=new Painter())for(int i=0;i<6;i++)ModalAuto(area,artist);
                Console.WriteLine("Repeated modal checks={0} failures={1}",checks,failures);
                return failures>0?1:0;
            }
            using(var artist=new Painter())
            using(var paper=new Paper(area)){
                paper.Show();Application.DoEvents();
                paper.ShowAt(0);
                var box=Rectangle.Inflate(paper.Bounds,-12,-12);
                using(var frame=ShotFrame.Grab(box))
                    Check(EqualsCrop(frame.Image,paper.Page,new Rectangle(12,12,box.Width,box.Height)),"unobstructed synthetic window passes through desktop");
                foreach(var mode in new[]{"normal","undo","overlap","back","cancel"})Trial(paper,artist,mode);
                AutoTrial(paper);
            }
            using(var artist=new Painter())ModalAuto(area,artist);
            Console.WriteLine("Live scroll checks={0} failures={1}",checks,failures);
            return failures>0?1:0;
        }
    }
}
