using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace Rossi
{
    // System clipboard is never opened. Optional "display" mode times a real
    // BitBlt and desktop presentation over a generated, disposable test card.
    internal static class CapturePerf
    {
        [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr handle,int msg,IntPtr w,IntPtr l);
        static void Mouse(ShotEditor e,int msg,int x,int y)
        {
            SendMessage(e.Handle,msg,(IntPtr)(msg==0x201?1:0),(IntPtr)(x+(y<<16)));
        }
        static void Report(string name,List<double> samples)
        {
            double first=samples[0];
            samples.RemoveAt(0);
            samples.Sort();int n=samples.Count;
            Console.WriteLine("{0,-28} first {1,7:F2} ms | warm n={2,3} median {3,7:F2} p95 {4,7:F2} max {5,7:F2}",
                name,first,n,samples[n/2],samples[(int)Math.Ceiling(n*.95)-1],samples[n-1]);
        }
        static Bitmap Fixture(Size size)
        {
            var b=new Bitmap(size.Width,size.Height,PixelFormat.Format32bppRgb);
            using(var g=Graphics.FromImage(b))
            using(var bg=new LinearGradientBrush(new Rectangle(Point.Empty,size),Color.FromArgb(222,230,241),Color.FromArgb(248,225,215),40f))
            using(var font=new Font("Microsoft YaHei UI",19,GraphicsUnit.Pixel)){
                g.FillRectangle(bg,0,0,size.Width,size.Height);
                for(int i=0;i<size.Height/26;i++)
                    g.DrawString("洛茜  /  Desktop   ·   テキスト  ·  "+i+"  /  Test 1234567890",font,Brushes.Black,24,26*i);
                g.FillRectangle(Brushes.DarkCyan,120,120,75,83);
            }
            return b;
        }
        static void Editor(Painter painter,Bitmap image,bool display)
        {
            var size=image.Size;
            Rectangle area=new Rectangle(SystemInformation.VirtualScreen.Left-size.Width-1400,0,size.Width,size.Height);
            Form background=null;
            if(display){
                area=Screen.PrimaryScreen.Bounds;
                background=new Form{FormBorderStyle=FormBorderStyle.None,StartPosition=FormStartPosition.Manual,
                    Bounds=area,ShowInTaskbar=false,TopMost=true,BackgroundImage=image,BackgroundImageLayout=ImageLayout.None};
                background.Show();background.Update();Application.DoEvents();Win.DwmFlush();
            }
            var first=new List<double>();var blit=new List<double>();var painted=new List<double>();
            var drag=new List<double>();var hover=new List<double>();var toolbar=new List<double>();
            var p=new Prefs();
            var sw=new Stopwatch();
            try{
                for(int i=0;i<13;i++){
                    sw.Restart();
                    var desk=new ShotDesktop(area,includeWindows:false);
                    desk.Windows.Add(new Rectangle(45,35,size.Width*3/4,size.Height*3/4));
                    double start=sw.Elapsed.TotalMilliseconds;
                    using(var frame=display?ShotFrame.Grab(area):ShotFrame.From(image)){
                        blit.Add(sw.Elapsed.TotalMilliseconds-start);
                        if(display && frame.Image.GetPixel(152,145).ToArgb()!=Color.DarkCyan.ToArgb())
                            throw new InvalidOperationException("Test background is not visible.");
                        using(var e=new ShotEditor(frame,desk,p,painter.Portrait)){
                            e.Show();e.Update();
                            first.Add(sw.Elapsed.TotalMilliseconds);
                            if(display)Win.DwmFlush();
                            painted.Add(sw.Elapsed.TotalMilliseconds);
                            if(i==1){
                                for(int j=0;j<101;j++){
                                    sw.Restart();Mouse(e,0x200,200+j*4,100+j);e.Update();hover.Add(sw.Elapsed.TotalMilliseconds);
                                }
                                Mouse(e,0x201,100,100);
                                for(int j=0;j<101;j++){
                                    sw.Restart();
                                    Mouse(e,0x200,size.Width/2+size.Width*j/250,size.Height/2+size.Height*j/250);
                                    e.Update();drag.Add(sw.Elapsed.TotalMilliseconds);
                                }
                                Mouse(e,0x202,size.Width-300,size.Height-195);e.Update();
                                for(int j=0;j<51;j++){
                                    var id=(ShotCommand)(j%19);
                                    var r=id==ShotCommand.Round?e.Bar.CornerBox:e.Bar.Buttons[id];
                                    sw.Restart();Mouse(e,0x200,r.X+r.Width/2,r.Y+r.Height/2);e.Update();toolbar.Add(sw.Elapsed.TotalMilliseconds);
                                }
                            }
                            e.Close();
                        }
                    }
                    Application.DoEvents();
                    if(display){background.Update();Win.DwmFlush();}
                }
            }finally{if(background!=null)background.Dispose();}
            Console.WriteLine("{0}x{1} {2}",size.Width,size.Height,display?"display":"offscreen");
            Report(display?"Screen BitBlt":"Synthetic DIB",blit);
            Report("Open to Update",first);
            if(display)Report("Open through DwmFlush",painted);
            Report("Move magnifier",hover);Report("Drag big region",drag);Report("Toolbar hover",toolbar);
        }
        static void Render(Bitmap b,int width,int height,bool alpha)
        {
            var doc=new ShotDocument(b){Area=new Rectangle(0,0,width,height),Radius=alpha?16:0};
            var times=new List<double>();
            var sw=new Stopwatch();
            for(int i=0;i<12;i++){
                sw.Restart();
                using(var data=ShotOutput.Prepare(doc))if(data.Legacy==IntPtr.Zero)throw new Exception("No clipboard payload");
                times.Add(sw.Elapsed.TotalMilliseconds);
            }
            Report(width+"x"+height+(alpha?" rounded + encode":" render + DIB"),times);
        }
        static void Memory(string step)
        {
            using(var p=Process.GetCurrentProcess()){
                Console.WriteLine("{0} private={1:F1} MiB WS={2:F1} managed={3:F1} handles={4} GDI={5} USER={6}",
                    step,p.PrivateMemorySize64/1048576.0,p.WorkingSet64/1048576.0,GC.GetTotalMemory(false)/1048576.0,
                    p.HandleCount,Win.GetGuiResources(p.Handle,0),Win.GetGuiResources(p.Handle,1));
            }
        }
        static void Collect(){GC.Collect();GC.WaitForPendingFinalizers();GC.Collect();}
        static void Long(Painter painter)
        {
            var screen=Screen.PrimaryScreen.Bounds;
            var size=screen.Size;
            var desk=new ShotDesktop(screen);
            using(var placeholder=Fixture(size))
            using(var editor=new ShotEditor(ShotFrame.From(placeholder),desk,new Prefs(),painter.Portrait)){
                editor.UseLong(Fixture(new Size(1440,9800)));
                editor.Show();editor.Update();Win.DwmFlush();
                var watch=new Stopwatch();
                var focus=new Point(size.Width/2,size.Height/2);
                var zoom=new List<double>();var pan=new List<double>();var drag=new List<double>();
                for(int i=0;i<16;i++){
                    watch.Restart();
                    editor.TestScale(focus);
                    editor.Update();
                    zoom.Add(watch.Elapsed.TotalMilliseconds);
                }
                Mouse(editor,0x201,focus.X,focus.Y);
                for(int i=1;i<=36;i++){
                    watch.Restart();Mouse(editor,0x200,focus.X+i,focus.Y-i*4);editor.Update();
                    pan.Add(watch.Elapsed.TotalMilliseconds);
                }
                Mouse(editor,0x202,focus.X+36,focus.Y-144);
                editor.Execute(ShotCommand.Arrow);
                Mouse(editor,0x201,focus.X,focus.Y);
                for(int i=1;i<=36;i++){
                    watch.Restart();Mouse(editor,0x200,focus.X+i*6,focus.Y+i);editor.Update();
                    drag.Add(watch.Elapsed.TotalMilliseconds);
                }
                Mouse(editor,0x202,focus.X+216,focus.Y+36);
                if(!editor.Document.CanUndo)throw new Exception("Missing long annotation.");
                editor.Close();
                Report("Long zoom",zoom);Report("Long pan",pan);Report("Long mark",drag);
            }
            using(var pin=new ShotPin(Fixture(new Size(1440,9800)),new Point(screen.X+20,screen.Y+25),0,false)){
                pin.Show();pin.Update();Win.DwmFlush();
                var watch=new Stopwatch();
                var zoom=new List<double>();
                var paint=new List<double>();
                for(int i=0;i<16;i++){
                    watch.Restart();
                    pin.Zoom(new Point(pin.Width/2,pin.Height/2),1.21f);pin.Update();
                    zoom.Add(watch.Elapsed.TotalMilliseconds);
                }
                for(int i=0;i<15;i++){
                    watch.Restart();pin.Invalidate();pin.Update();
                    paint.Add(watch.Elapsed.TotalMilliseconds);
                }
                pin.Close();
                Report("Long pin zoom",zoom);Report("Long pin paint",paint);
            }
        }
        static void Annotation(Painter painter)
        {
            var screen=Screen.PrimaryScreen.Bounds;
            using(var b=Fixture(screen.Size))
            using(var editor=new ShotEditor(ShotFrame.From(b),new ShotDesktop(screen),new Prefs(),painter.Portrait)){
                var view=new Rectangle(70,80,b.Width-140,b.Height*3/4);
                editor.Show();editor.Update();
                editor.Document.Area=view;editor.Execute(ShotCommand.Number);editor.Update();Win.DwmFlush();
                var numbers=new List<double>();var drag=new List<double>();var sizes=new List<double>();
                var time=new Stopwatch();
                for(int i=0;i<48;i++){
                    int x=view.Left+(2*(i%8)+1)*view.Width/16,y=view.Top+(2*(i/8)+1)*view.Height/12;
                    Mouse(editor,0x200,x,y);editor.Update();
                    time.Restart();
                    Mouse(editor,0x201,x,y);editor.Update();
                    Mouse(editor,0x202,x,y);editor.Update();
                    numbers.Add(time.Elapsed.TotalMilliseconds);
                }
                if(editor.Document.NextNumber!=49)throw new Exception("Wrong number sequence.");
                editor.Execute(ShotCommand.Arrow);editor.Update();
                Mouse(editor,0x201,view.Left+15,view.Top+15);editor.Update();
                for(int i=0;i<80;i++){
                    time.Restart();
                    Mouse(editor,0x200,view.Left+100+i*5,view.Top+50+i*3);editor.Update();
                    drag.Add(time.Elapsed.TotalMilliseconds);
                }
                Mouse(editor,0x202,view.Left+480,view.Top+278);editor.Update();
                for(int i=0;i<30;i++){
                    time.Restart();
                    editor.Execute(i%2==0?ShotCommand.Larger:ShotCommand.Smaller);
                    editor.Update();sizes.Add(time.Elapsed.TotalMilliseconds);
                }
                Report("Number press and release",numbers);
                Report("Drag arrow after 48 badges",drag);
                Report("Thickness after 48 badges",sizes);
                Win.DwmFlush();
                if(Win.WindowFromPoint(new Point(screen.Left+view.X+160,screen.Top+view.Y+80))!=editor.Handle)
                    throw new InvalidOperationException("Synthetic annotation surface is not visible.");
                using(var live=ShotFrame.Grab(new Rectangle(screen.Left+view.Left,screen.Top+view.Top,view.Width,view.Height)))
                using(var output=editor.Document.Render()){
                    int mismatches=0,checks=0;
                    for(int y=91;y<view.Height-100;y+=3)for(int x=32;x<view.Width-110;x+=3){
                        var a=live.Image.GetPixel(x,y);var c=output.GetPixel(x,y);
                        if(Math.Abs(a.R-c.R)+Math.Abs(a.G-c.G)+Math.Abs(a.B-c.B)>9)mismatches++;
                        checks++;
                    }
                    Console.WriteLine("Live markup samples={0} differences={1}",checks,mismatches);
                    if(mismatches!=0)throw new Exception("Partial update differs from export");
                }
                int mx=view.Left+7*view.Width/16,my=view.Top+view.Height/12;
                editor.Execute(ShotCommand.Number);editor.Update();
                Mouse(editor,0x201,mx,my);Mouse(editor,0x202,mx,my);editor.Update();
                editor.Execute(ShotCommand.Swatch5);editor.Update();
                var resizing=new List<double>();var rounding=new List<double>();
                for(int i=0;i<30;i++){
                    time.Restart();
                    editor.Execute(i<17?ShotCommand.Larger:ShotCommand.Smaller);editor.Update();
                    resizing.Add(time.Elapsed.TotalMilliseconds);
                }
                Report("Resize selected badge",resizing);
                editor.AssertRepaint("badge",true);
                editor.Execute(ShotCommand.Round);editor.Update();
                for(int i=0;i<40;i++){
                    var r=editor.Bar.Options[ShotCommand.Corner0+i%4];
                    time.Restart();
                    Mouse(editor,0x200,r.Left+r.Width/2,r.Top+r.Height/2);
                    editor.Update();rounding.Add(time.Elapsed.TotalMilliseconds);
                }
                Report("Hover small corner presets",rounding);
                editor.AssertRepaint("corners",false);
                var circle=editor.Bar.Options[ShotCommand.Circle];
                Mouse(editor,0x200,circle.Left+5,circle.Top+5);editor.Update();
                var reset=editor.Bar.Options[ShotCommand.Corner0];
                Mouse(editor,0x200,reset.Left+5,reset.Top+5);editor.Update();
                editor.AssertRepaint("square after circle",false);
                editor.Close();
            }
        }
        static void Reader()
        {
            var samples=new List<double>();
            var watch=new Stopwatch();
            using(var sample=new Bitmap(575,151)){
                using(var g=Graphics.FromImage(sample))
                using(var f=new Font("Microsoft YaHei UI",24,GraphicsUnit.Pixel)){
                    g.Clear(Color.White);
                    g.DrawString("洛茜截图  文字识别  快速复制",f,Brushes.Black,15,15);
                    g.DrawString("Rossi Screen Capture 2026",f,Brushes.Black,15,55);
                    g.DrawString("日本語のテキストをコピーします",f,Brushes.Black,15,95);
                }
                for(int i=0;i<26;i++){
                    watch.Restart();
                    var result=ReaderService.Read((Bitmap)sample.Clone(),CancellationToken.None).GetAwaiter().GetResult();
                    samples.Add(watch.Elapsed.TotalMilliseconds);
                    if(i==0)Console.WriteLine(result.Text.Replace("\r\n"," / "));
                    if(result.Lines.Count<3)throw new Exception("Missing OCR lines");
                }
            }
            Report("Three lines via service",samples);
        }
        static void DragText(Painter painter,bool auto)
        {
            var area=Screen.PrimaryScreen.Bounds;
            using(var b=Fixture(area.Size))
            using(var g=Graphics.FromImage(b))
            using(var f=new Font("Microsoft YaHei UI",24,GraphicsUnit.Pixel)){
                var crop=new Rectangle(86,140,650,190);
                g.FillRectangle(Brushes.White,crop);
                g.DrawString("早上好，今天要去哪里？",f,Brushes.Black,108,155);
                g.DrawString("Choose part of a line, then copy the text.",f,Brushes.Black,108,201);
                g.DrawString("日本語のテキストをコピーします",f,Brushes.Black,108,250);
                g.Flush();
                using(var editor=new ShotEditor(ShotFrame.From(b),new ShotDesktop(area),new Prefs{ShotAutoRead=auto},painter.Portrait)){
                    editor.Show();editor.Update();Win.DwmFlush();
                    Mouse(editor,0x201,crop.Left,crop.Top);
                    Mouse(editor,0x200,crop.Right,crop.Bottom);
                    if(auto){editor.Update();Thread.Sleep(180);}
                    var sw=Stopwatch.StartNew();
                    Mouse(editor,0x202,crop.Right,crop.Bottom);editor.Update();
                    if(!auto){sw.Restart();editor.Execute(ShotCommand.Read);}
                    while(editor.Reader.Box.ReadOnly && sw.ElapsedMilliseconds<6000){
                        Application.DoEvents();Thread.Sleep(1);
                    }
                    editor.Update();
                    if(!editor.Reader.Value.Contains("Choose part"))throw new Exception("Text fixture unreadable");
                    Console.WriteLine("{0} through editable pane {1:F1}ms",auto?"Release after 180 ms drag":"OCR command",sw.Elapsed.TotalMilliseconds);
                    var times=new List<double>();
                    Mouse(editor,0x201,100,167);editor.Update();Application.DoEvents();
                    for(int i=0;i<=120;i++){
                        sw.Restart();
                        Mouse(editor,0x200,118+i*4,216);
                        editor.Update();editor.Reader.Update();editor.Reader.Box.Update();
                        times.Add(sw.Elapsed.TotalMilliseconds);
                    }
                    Mouse(editor,0x202,598,216);
                    if(!editor.Reader.Selected.Contains("Choose part") || !editor.Reader.Selected.Contains("今天") ||
                        editor.Reader.Selected.Contains("日本語"))throw new Exception("Incorrect cross-line drag");
                    Report("Drag to select text",times);
                    editor.Close();
                }
            }
        }
        [STAThread]static int Main(string[] args)
        {
            try{
                Win.Init();Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
                bool display=Array.IndexOf(args,"display")>=0,wait=Array.IndexOf(args,"retire")>=0;
                using(var painter=new Painter()){
                    var avatar=painter.Portrait;
                    Memory("Start");
                    if(Array.IndexOf(args,"select")>=0){DragText(painter,Array.IndexOf(args,"auto")>=0);return 0;}
                    if(Array.IndexOf(args,"long")>=0){Long(painter);return 0;}
                    if(Array.IndexOf(args,"annotate")>=0){Annotation(painter);return 0;}
                    if(display){
                        using(var b=Fixture(Screen.PrimaryScreen.Bounds.Size))Editor(painter,b,true);
                        return 0;
                    }
                    foreach(var size in new[]{new Size(1920,1080),new Size(3840,2160)}){
                        using(var b=Fixture(size)){
                            Editor(painter,b,false);
                            if(size.Width==1920){Render(b,805,411,false);Render(b,805,411,true);}
                            Render(b,size.Width,size.Height,false);Render(b,size.Width,size.Height,true);
                        }
                        Collect();Memory("After "+size.Width);
                    }
                    Reader();Memory("Reader warm");
                    if(wait){Thread.Sleep(21300);Collect();Memory("Reader retired");}
                }
                return 0;
            }
            catch(Exception e){Console.WriteLine(e);return 1;}
        }
    }
    internal sealed partial class ShotFrame
    {
        internal int[] TestPixels()
        {
            GdiFlush();
            var data=new int[Size.Width*Size.Height];
            System.Runtime.InteropServices.Marshal.Copy(buffer.scan,data,0,data.Length);
            return data;
        }
    }
    internal sealed partial class ShotEditor
    {
        internal void AssertRepaint(string stage,bool number)
        {
            if(number && (chosen==null || chosen.Tool!=ShotTool.Number || chosen.Color!=ShotBar.Swatches[5]))
                throw new Exception("Did not edit an existing badge");
            var previous=frame.TestPixels();
            Invalidate();Update();
            var now=frame.TestPixels();
            int changed=0,first=-1;
            for(int i=0;i<now.Length;i++)if(((previous[i]^now[i])&0xffffff)!=0){
                if(first<0)first=i;changed++;
            }
            Console.WriteLine("Full repaint {0} samples={1} differences={2}",stage,now.Length,changed);
            if(changed!=0)throw new Exception("Incremental preview changed at "+(first%Width)+","+(first/Width));
        }
        internal void UseLong(Bitmap source)
        {
            frame.Dispose();frame=null;
            longImage=source;Document=new ShotDocument(source);
            FitView(MonitorAt(pointer));Selected();
        }
        internal void TestScale(Point at){ZoomView(at,1.2f);}
    }
}
