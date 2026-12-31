using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using W=System.Windows;
using Wc=System.Windows.Controls;

namespace Rossi
{
    // Real HWNDs and native providers. Expected bounds come from the source
    // control, independently of the screenshot selector and UI Automation.
    static class ShotControlTest
    {
        static int checks,failures;
        static void Check(bool ok,string label)
        {
            Console.WriteLine((ok?"PASS ":"FAIL ")+label);
            checks++;if(!ok)failures++;
        }
        // The viewer and the provider normally live in separate processes.
        // Exchange only coordinates from these off-screen test controls.
        static bool sender;
        static string SaveBox(Rectangle b){return b.X+","+b.Y+","+b.Width+","+b.Height;}
        static Rectangle ParseBox(string value){
            var numbers=Array.ConvertAll(value.Split(','),Int32.Parse);
            return new Rectangle(numbers[0],numbers[1],numbers[2],numbers[3]);
        }
        static void Proxy()
        {
            var config=new ProcessStartInfo(Application.ExecutablePath,"host"){
                UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardInput=true};
            using(var child=Process.Start(config)){
                try{
                    for(int i=0;i<6;i++){
                        var msg=child.StandardOutput.ReadLineAsync();
                        if(!msg.Wait(8500) || msg.Result==null)throw new TimeoutException("Control fixture");
                        string[] d=msg.Result.Split('|');
                        if(d.Length<4)throw new Exception(msg.Result);
                        var rows=new List<Rectangle>();
                        for(int j=3;j<d.Length;j++)rows.Add(ParseBox(d[j]));
                        Sweep(d[0],ParseBox(d[1]),ParseBox(d[2]),rows);
                        child.StandardInput.WriteLine("next");child.StandardInput.Flush();
                    }
                }finally{child.StandardInput.Close();child.WaitForExit(5000);}
                Check(child.HasExited && child.ExitCode==0,"provider exited");
            }
        }
        static Point Anchor{get{return new Point(SystemInformation.VirtualScreen.Left-1870,0);}}
        [DllImport("user32.dll")]static extern uint MsgWaitForMultipleObjectsEx(uint count,IntPtr handles,uint wait,uint mask,uint flags);
        static void Pump(int ms)
        {
            var sw=Stopwatch.StartNew();
            do{
                Application.DoEvents();
                if(ms!=0)MsgWaitForMultipleObjectsEx(0,IntPtr.Zero,1,0x04ff,4);
            }while(sw.ElapsedMilliseconds<ms);
        }
        static bool Near(Rectangle a,Rectangle b)
        {
            return Math.Abs(a.Left-b.Left)<=3 && Math.Abs(a.Top-b.Top)<=3 &&
                Math.Abs(a.Right-b.Right)<=3 && Math.Abs(a.Bottom-b.Bottom)<=3;
        }
        static void Sweep(string kind,Rectangle bounds,Rectangle pane,List<Rectangle> rows)
        {
            if(sender){
                Console.WriteLine(kind+"|"+SaveBox(bounds)+"|"+SaveBox(pane)+"|"+String.Join("|",rows.ConvertAll(SaveBox)));
                Console.Out.Flush();
                var reply=System.Threading.Tasks.Task.Run(()=>Console.ReadLine());
                var sw=Stopwatch.StartNew();
                while(!reply.IsCompleted && sw.ElapsedMilliseconds<14000)Pump(1);
                if(!reply.IsCompleted || reply.Result!="next")throw new Exception("Fixture control timeout");
                return;
            }
            if(kind=="WPF panes"){AcrossPanes(bounds,pane,rows);return;}
            var desk=new ShotDesktop(bounds);
            // Plain pixels on purpose. Force the geometry provider to make
            // these items selectable, even when they have no visible border.
            using(var image=new Bitmap(bounds.Width,bounds.Height)){
                using(var g=Graphics.FromImage(image))g.Clear(Color.WhiteSmoke);
                if(kind=="Win32 details"){
                    using(var early=new ShotEditor(ShotFrame.From(image),desk,new Prefs(),null)){
                        early.Show();Pump(35);
                        early.ControlMove(new Point(rows[0].Left+45,rows[0].Top+rows[0].Height/2));
                        early.ControlStep(120);
                        var parent=early.Document.Area;
                        Pump(320);
                        Check(early.Document.Area==parent,kind+" a late reply keeps the chosen parent");
                        early.ControlStep(-120);early.ControlStep(-120);
                        Check(Near(early.Document.Area,rows[0]),kind+" late row available without moving the pointer");
                        early.Close();
                    }
                }
                using(var e=new ShotEditor(ShotFrame.From(image),desk,new Prefs(),null)){
                    e.Show();Pump(35);
                    var r=rows[0];
                    var q=new Point(r.Left+38,r.Top+r.Height/2);
                    e.ControlMove(q);
                    var timer=Stopwatch.StartNew();
                    while(timer.ElapsedMilliseconds<1200 && !Near(e.Document.Area,r))Pump(2);
                    Console.WriteLine("{0} initial {1} ms, got={2}, source={3}",kind,timer.ElapsedMilliseconds,e.Document.Area,r);
                    Check(Near(e.Document.Area,r),kind+" initial target");
                    int hits=0,visible=0,total=0,window=0;
                    var times=new List<double>();
                    Rectangle last=Rectangle.Empty;
                    for(int i=1;i<rows.Count;i++){
                        last=rows[i];
                        for(int k=0;k<4;k++){
                            var at=new Point(last.Left+(1+2*k)*last.Width/8,last.Top+last.Height/2);
                            timer.Restart();e.ControlMove(at);e.Update();times.Add(timer.Elapsed.TotalMilliseconds);
                            if(Near(e.Document.Area,last))hits++;
                            if(Near(e.ControlView,last))visible++;
                            if(e.Document.Area==new Rectangle(Point.Empty,bounds.Size))window++;
                            total++;Pump(3);
                        }
                    }
                    times.Sort();
                    Console.WriteLine("{0}: moving {1}/{2}, border {3}, window flashes {4}, median={5:F3} P95={6:F3} ms, got={7}, want={8}",
                        kind,hits,total,visible,window,times[times.Count/2],times[(int)(.95*times.Count)],e.Document.Area,last);
                    Check(hits==total && visible==total,kind+" all visible rows remain selectable during motion");
                    e.ControlStep(120);Pump(120);
                    Check(Near(e.Document.Area,pane),kind+" wheel selects container "+e.Document.Area+" vs "+pane);
                    for(int i=0;i<6 && e.Document.Area.Size!=bounds.Size;i++)e.ControlStep(120);
                    Check(e.Document.Area==new Rectangle(Point.Empty,bounds.Size),kind+" wheel selects whole window "+e.Document.Area+" vs "+bounds.Size);
                    e.ControlStep(-120);
                    for(int i=0;i<6 && !Near(e.Document.Area,last);i++)e.ControlStep(-120);
                    Check(Near(e.Document.Area,last),kind+" reverse wheel to last row");
                    e.ControlMove(q);e.ControlClick();Pump(65);
                    Check(Near(e.Document.Area,r),kind+" immediate click locks sibling "+e.Document.Area);
                    e.Close();
                }
            }
        }
        static void WinList(bool scrolled)
        {
            using(var host=new Form{ShowInTaskbar=false,StartPosition=FormStartPosition.Manual,
                  FormBorderStyle=FormBorderStyle.None,Bounds=new Rectangle(Anchor,new Size(1450,904))})
            using(var box=new ListView{View=View.Details,FullRowSelect=true,Bounds=new Rectangle(112,88,1040,664)})
            using(var font=new Font("Segoe UI",21,GraphicsUnit.Pixel)){
                host.Controls.Add(box);box.Font=font;
                box.Columns.Add("File",640);box.Columns.Add("Date",334);
                box.BeginUpdate();
                for(int i=0;i<(scrolled?1320:42);i++)box.Items.Add("Photo "+i+".png").SubItems.Add("December");
                box.EndUpdate();
                host.Show();host.Update();Pump(55);
                if(scrolled){box.TopItem=box.Items[969];Pump(75);}
                var rows=new List<Rectangle>();
                var at=host.PointToClient(box.PointToScreen(Point.Empty));
                int top=box.TopItem.Index;
                for(int i=0;i<16;i++){var r=box.GetItemRect(top+i);r.Offset(at);rows.Add(r);}
                Sweep(scrolled?"Win32 scrolled 969":"Win32 details",host.Bounds,box.Bounds,rows);
                host.Close();
            }
        }
        static void Tree(bool scrolled)
        {
            using(var host=new Form{ShowInTaskbar=false,StartPosition=FormStartPosition.Manual,
                  FormBorderStyle=FormBorderStyle.None,Bounds=new Rectangle(Anchor,new Size(1450,904))})
            using(var tree=new TreeView{Bounds=new Rectangle(112,88,516,664),FullRowSelect=true,ShowLines=false,ItemHeight=41}){
                host.Controls.Add(tree);
                tree.BeginUpdate();
                for(int i=0;i<(scrolled?545:29);i++)tree.Nodes.Add("Folder "+i);
                tree.EndUpdate();
                host.Show();host.Update();Pump(55);
                if(scrolled){tree.TopNode=tree.Nodes[461];Pump(50);}
                var rows=new List<Rectangle>();
                var at=host.PointToClient(tree.PointToScreen(Point.Empty));
                int first=tree.TopNode.Index;
                for(int i=0;i<14;i++){
                    var r=tree.Nodes[first+i].Bounds;
                    rows.Add(new Rectangle(at.X,at.Y+r.Top,tree.ClientSize.Width,r.Height));
                }
                Sweep(scrolled?"Win32 tree 461":"Win32 tree",host.Bounds,tree.Bounds,rows);
                host.Close();
            }
        }
        static Rectangle LocalBox(W.FrameworkElement c,Point pos)
        {
            var a=c.PointToScreen(new W.Point(0,0));var b=c.PointToScreen(new W.Point(c.ActualWidth,c.ActualHeight));
            return Rectangle.FromLTRB((int)a.X-pos.X,(int)a.Y-pos.Y,(int)b.X-pos.X,(int)b.Y-pos.Y);
        }
        static void WpfList()
        {
            var host=new W.Window{WindowStyle=W.WindowStyle.None,ResizeMode=W.ResizeMode.NoResize,
                WindowStartupLocation=W.WindowStartupLocation.Manual,ShowActivated=false,ShowInTaskbar=false,
                Width=798,Height=506,Left=Anchor.X,Top=Anchor.Y};
            try{
                var page=new Wc.Canvas();host.Content=page;
                var list=new Wc.ListBox{Width=611,Height=412,HorizontalContentAlignment=W.HorizontalAlignment.Stretch};
                Wc.Canvas.SetLeft(list,62);Wc.Canvas.SetTop(list,36);page.Children.Add(list);
                for(int i=0;i<17;i++)list.Items.Add(new Wc.ListBoxItem{Content="Fixture "+i,Height=27+(i%3)*6});
                host.Show();host.UpdateLayout();Pump(90);
                var outer=LocalBox(host,Point.Empty);
                var pane=LocalBox(list,outer.Location);
                var rows=new List<Rectangle>();
                for(int i=0;i<11;i++)rows.Add(LocalBox((Wc.ListBoxItem)list.Items[i],outer.Location));
                Sweep("WPF variable",outer,pane,rows);
            }finally{host.Close();}
        }
        // Each list is below a different Group node. Stop immediately after
        // crossing the separator, while the first response can still be in flight.
        static void AcrossPanes(Rectangle outer,Rectangle pane,List<Rectangle> rows)
        {
            var desk=new ShotDesktop(outer);
            using(var image=new Bitmap(outer.Width,outer.Height))
            using(var e=new ShotEditor(ShotFrame.From(image),desk,new Prefs(),null)){
                e.Show();
                var a=new Point(rows[0].X+45,rows[0].Y+15);
                var b=new Point(rows[1].X+45,rows[1].Y+15);
                e.ControlMove(a);e.ControlMove(b);
                var watch=Stopwatch.StartNew();
                while(!Near(e.Document.Area,rows[1]) && watch.ElapsedMilliseconds<950)Pump(2);
                Check(Near(e.Document.Area,rows[1]),"stopped in second pane after fast crossing "+watch.ElapsedMilliseconds+" ms "+e.Document.Area);
                e.ControlStep(120);
                Check(Near(e.Document.Area,pane),"second pane available on first wheel step");
                e.ControlMove(a);
                watch.Restart();
                while(!Near(e.Document.Area,rows[0]) && watch.ElapsedMilliseconds<950)Pump(2);
                Check(Near(e.Document.Area,rows[0]),"returned to first pane "+watch.ElapsedMilliseconds+" ms "+e.Document.Area);
                int hits=0;
                for(int i=0;i<rows.Count;i++){
                    var r=rows[i];
                    e.ControlMove(new Point(r.X+r.Width/2,r.Y+r.Height/2));
                    if(Near(e.Document.Area,r) && Near(e.ControlView,r))hits++;
                }
                Check(hits==rows.Count,"repeated fast panel crossings "+hits+"/"+rows.Count);
                int before=e.ProviderCalls;
                for(int i=0;i<8;i++){
                    e.ControlMove(new Point(12+75*i,6));
                    Pump(21);
                }
                Check(e.ProviderCalls==before,"background in indexed window needs no more provider calls");
                e.Close();
                IntPtr window;
                var box=desk.WindowAt(b,out window);
                var task=System.Threading.Tasks.Task.Run(()=>ShotControlIndex.CheckScanner(outer.Location,window,box,b));
                watch.Restart();
                while(!task.IsCompleted && watch.ElapsedMilliseconds<2200)Pump(2);
                Check(task.IsCompleted && Near(task.Result,rows[1]),"bounded sibling walk finds the same row");
            }
        }
        static void WpfPanes()
        {
            var host=new W.Window{WindowStyle=W.WindowStyle.None,ResizeMode=W.ResizeMode.NoResize,
                WindowStartupLocation=W.WindowStartupLocation.Manual,ShowActivated=false,ShowInTaskbar=false,
                Width=754,Height=422,Left=Anchor.X,Top=Anchor.Y};
            try{
                var page=new Wc.Canvas();host.Content=page;
                var lists=new Wc.ListBox[2];
                for(int c=0;c<2;c++){
                    var list=lists[c]=new Wc.ListBox{HorizontalContentAlignment=W.HorizontalAlignment.Stretch};
                    var group=new Wc.GroupBox{Width=342,Height=386,Content=list,Header="Pane "+c};
                    Wc.Canvas.SetLeft(group,16+c*370);Wc.Canvas.SetTop(group,13);page.Children.Add(group);
                    for(int i=0;i<13;i++)list.Items.Add(new Wc.ListBoxItem{Content="Entry "+i,Height=26+(i+c)%3*4});
                }
                host.Show();host.UpdateLayout();Pump(60);
                var outer=LocalBox(host,Point.Empty);
                var rows=new List<Rectangle>();
                for(int i=0;i<9;i++)
                    foreach(var list in lists)rows.Add(LocalBox((Wc.ListBoxItem)list.Items[i],outer.Location));
                Sweep("WPF panes",outer,LocalBox(lists[1],outer.Location),rows);
            }finally{host.Close();}
        }
        // No ink in the frozen image. These small hits can only come from
        // geometry reported by the live presentation framework.
        static void WpfActions()
        {
            var host=new W.Window{WindowStyle=W.WindowStyle.None,ResizeMode=W.ResizeMode.NoResize,
                WindowStartupLocation=W.WindowStartupLocation.Manual,ShowActivated=false,ShowInTaskbar=false,
                Width=760,Height=500,Left=Anchor.X,Top=Anchor.Y};
            try{
                var page=new Wc.Canvas();host.Content=page;
                var list=new Wc.ListBox{Width=650,Height=346,HorizontalContentAlignment=W.HorizontalAlignment.Stretch};
                Wc.Canvas.SetLeft(list,44);Wc.Canvas.SetTop(list,92);page.Children.Add(list);
                var edit=new Wc.TextBox{Width=332,Height=40};
                Wc.Canvas.SetLeft(edit,44);Wc.Canvas.SetTop(edit,19);page.Children.Add(edit);
                var names=new List<Wc.TextBlock>();var buttons=new List<Wc.Button>();
                for(int i=0;i<6;i++){
                    var row=new Wc.Canvas{Height=50};
                    var name=new Wc.TextBlock{Text="Fixture "+i,Width=137,Height=24};
                    var button=new Wc.Button{Width=95,Height=32,Content="Open"};
                    Wc.Canvas.SetLeft(name,40);Wc.Canvas.SetTop(name,12);
                    Wc.Canvas.SetLeft(button,466);Wc.Canvas.SetTop(button,9);
                    row.Children.Add(name);row.Children.Add(button);names.Add(name);buttons.Add(button);
                    list.Items.Add(new Wc.ListBoxItem{Content=row,Height=54,Padding=new W.Thickness(0)});
                }
                host.Show();host.UpdateLayout();Pump(45);
                var bounds=LocalBox(host,Point.Empty);
                var pane=LocalBox(list,bounds.Location);
                var box=LocalBox(edit,bounds.Location);
                var desk=new ShotDesktop(bounds);
                using(var image=new Bitmap(bounds.Width,bounds.Height))
                using(var e=new ShotEditor(ShotFrame.From(image),desk,new Prefs(),null)){
                    e.Show();
                    e.ControlMove(new Point(box.X+32,box.Y+19));
                    var timer=Stopwatch.StartNew();
                    while(!Near(e.Document.Area,box) && timer.ElapsedMilliseconds<900)Pump(2);
                    Check(Near(e.Document.Area,box),"WPF exact text input "+e.Document.Area);
                    int actions=0,parents=0,labels=0,revisits=0;
                    long maximum=0;
                    for(int i=0;i<6;i++){
                        var button=LocalBox(buttons[i],bounds.Location);
                        var row=LocalBox((Wc.ListBoxItem)list.Items[i],bounds.Location);
                        var label=LocalBox(names[i],bounds.Location);
                        e.ControlMove(new Point(button.X+25,button.Y+18));
                        timer.Restart();
                        while(!Near(e.Document.Area,button) && timer.ElapsedMilliseconds<380)Pump(2);
                        maximum=Math.Max(maximum,timer.ElapsedMilliseconds);
                        if(Near(e.Document.Area,button))actions++;
                        if(i==0)Console.WriteLine("WPF action at "+button+" got "+e.ControlChain);
                        e.ControlStep(120);
                        if(Near(e.Document.Area,row))parents++;
                        e.ControlStep(-120);
                        e.ControlMove(new Point(label.X+24,label.Y+7));
                        if(Near(e.Document.Area,row)){
                            e.ControlStep(-120);
                            if(Near(e.Document.Area,label))labels++;
                        }
                        e.ControlMove(new Point(8,23));
                    }
                    int before=e.ProviderCalls;
                    for(int i=5;i>=0;i--){
                        var button=LocalBox(buttons[i],bounds.Location);
                        e.ControlMove(new Point(button.X+25,button.Y+18));
                        if(Near(e.Document.Area,button))revisits++;
                    }
                    Check(actions==6,"WPF nested actions "+actions+"/6 max "+maximum+" ms");
                    Check(parents==6,"WPF action to row "+parents+"/6");
                    Check(labels==6,"WPF row to borderless label "+labels+"/6");
                    Check(revisits==6 && before==e.ProviderCalls,"WPF revisits hit the geometry cache "+revisits+"/6 calls "+before+"/"+e.ProviderCalls);
                    e.ControlStep(120);e.ControlStep(120);
                    Check(Near(e.Document.Area,pane),"WPF row to list "+e.ControlChain);
                }
            }finally{host.Close();}
        }
        // Hold the provider on its own UI thread and make sure the capture
        // can still track the pointer, select a different area and exit.
        sealed class SlowPane:Panel
        {
            internal readonly System.Threading.ManualResetEvent Blocked=new System.Threading.ManualResetEvent(false);
            internal readonly System.Threading.ManualResetEvent Release=new System.Threading.ManualResetEvent(false);
            internal volatile bool Ready;
            protected override void WndProc(ref Message msg)
            {
                if(Ready && msg.Msg==0x003d){
                    Blocked.Set();Release.WaitOne(3200);
                }
                base.WndProc(ref msg);
            }
        }
        static void StalledWindow()
        {
            var bounds=new Rectangle(Anchor,new Size(1180,842));
            var box=new Rectangle(48,90,544,570);
            using(var started=new System.Threading.ManualResetEvent(false))
            using(var finished=new System.Threading.ManualResetEvent(false)){
                SlowPane test=null;
                Exception error=null;
                var thread=new System.Threading.Thread(()=>{
                    try{
                        using(var host=new Form{ShowInTaskbar=false,StartPosition=FormStartPosition.Manual,
                            FormBorderStyle=FormBorderStyle.None,Bounds=bounds})
                        using(var panel=new SlowPane{Bounds=box}){
                            host.Controls.Add(panel);test=panel;
                            host.Show();host.Update();Pump(40);
                            panel.Ready=true;started.Set();
                            var sw=Stopwatch.StartNew();
                            while(!finished.WaitOne(0) && sw.ElapsedMilliseconds<8000)Pump(2);
                            panel.Ready=false;host.Close();
                        }
                    }catch(Exception ex){error=ex;started.Set();}
                }){IsBackground=true};
                thread.SetApartmentState(System.Threading.ApartmentState.STA);
                thread.Start();
                try{
                    if(!started.WaitOne(2300) || error!=null)throw new Exception("Slow provider setup",error);
                    var desk=new ShotDesktop(bounds);
                    using(var b=new Bitmap(bounds.Width,bounds.Height))
                    using(var e=new ShotEditor(ShotFrame.From(b),desk,new Prefs{ShotLoupe=false},null)){
                        e.Show();Pump(42);
                        e.ControlMove(new Point(300,230));
                        var watch=Stopwatch.StartNew();
                        while(!test.Blocked.WaitOne(0) && watch.ElapsedMilliseconds<1200)Pump(2);
                        Check(test.Blocked.WaitOne(0),"provider entered WM_GETOBJECT");
                        int hits=0;
                        watch.Restart();
                        for(int i=0;i<96;i++){
                            e.ControlMove(new Point(76+i*5,112+i*5));
                            if(e.Document.Area==box && e.ControlView==box)hits++;
                        }
                        double moving=watch.Elapsed.TotalMilliseconds;
                        Check(hits==96 && moving<880,"pointer while provider is blocked "+hits+"/96, "+moving.ToString("F1")+" ms");
                        e.ControlMove(new Point(900,610));e.ControlClick();
                        var held=e.Document.Area;
                        Check(held.Size==bounds.Size,"leave stalled control and lock another target");
                        watch.Restart();e.Close();
                        Check(e.IsDisposed && watch.ElapsedMilliseconds<320,"editor closed without waiting for provider");
                        test.Release.Set();Pump(80);
                    }
                }finally{
                    if(test!=null)test.Release.Set();
                    finished.Set();
                    if(!thread.Join(2000))throw new TimeoutException("Provider thread did not finish");
                    if(test!=null){test.Blocked.Dispose();test.Release.Dispose();}
                    if(error!=null)throw error;
                }
            }
        }
        [STAThread]static int Main(string[] args)
        {
            Win.Init();Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
            Control.CheckForIllegalCrossThreadCalls=true;
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
            try{
                sender=Array.IndexOf(args,"host")>=0;
                if(Array.IndexOf(args,"separate")>=0)Proxy();
                else{WinList(false);WinList(true);Tree(false);Tree(true);WpfList();WpfPanes();}
                if(!sender){WpfActions();StalledWindow();}
            }catch(Exception err){Console.WriteLine("FAIL "+err);failures++;}
            Console.WriteLine("Control checks={0} failures={1}",checks,failures);
            return failures>0?1:0;
        }
    }
    internal sealed partial class ShotControlIndex
    {
        internal int ProviderCalls{
            get{int calls=0;foreach(var e in entries.Values)calls+=e.Attempts;return calls;}
        }
        internal static Rectangle CheckScanner(Point origin,IntPtr window,Rectangle root,Point p)
        {
            var probe=new ShotControlIndex(origin);
            var item=probe.Describe(window,root);
            // The same fixture through the bounded walker used for browsers.
            item.Batch=false;
            var map=new Map();
            probe.Walk(new Request{Index=probe,Item=item,Point=p,Time=Environment.TickCount},map);
            return map.Hit(p,new List<Rectangle>());
        }
    }
    internal sealed partial class ShotEditor
    {
        internal int ProviderCalls{get{return structure==null?0:structure.ProviderCalls;}}
        internal string ControlChain{get{return Document.Area+" in "+String.Join(" ",targets);}}
        internal Rectangle ControlView {get{return View;}}
        internal void ControlMove(Point at){OnMouseMove(new MouseEventArgs(MouseButtons.None,0,at.X,at.Y,0));}
        internal void ControlStep(int d){OnMouseWheel(new MouseEventArgs(MouseButtons.None,0,pointer.X,pointer.Y,d));}
        internal void ControlClick()
        {
            var e=new MouseEventArgs(MouseButtons.Left,1,pointer.X,pointer.Y,0);
            OnMouseDown(e);OnMouseUp(e);
        }
    }
}
