using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace Rossi
{
    // Keep the pointer moving right up to the click. A dwell-based selector
    // passes the stationary tests but misses the row on this path.
    static class ShotMotionTest
    {
        static int checks,failures;
        static void Check(bool ok,string label)
        {
            Console.WriteLine((ok?"PASS ":"FAIL ")+label);
            checks++;
            if(!ok)failures++;
        }
        static void Pump(int ms)
        {
            var sw=Stopwatch.StartNew();
            do{Application.DoEvents();if(ms>0)MsgWaitForMultipleObjectsEx(0,IntPtr.Zero,1,0x04ff,4);}while(sw.ElapsedMilliseconds<ms);
        }
        [DllImport("user32.dll")]static extern uint MsgWaitForMultipleObjectsEx(uint count,IntPtr handles,uint wait,uint mask,uint flags);
        static Rectangle Machine(Size size)
        {
            return new Rectangle(SystemInformation.VirtualScreen.Left-800-size.Width,0,size.Width,size.Height);
        }
        static bool Near(Rectangle a,Rectangle b,int fuzz)
        {
            return Math.Abs(a.Left-b.Left)<=fuzz && Math.Abs(a.Top-b.Top)<=fuzz &&
                Math.Abs(a.Right-b.Right)<=fuzz && Math.Abs(a.Bottom-b.Bottom)<=fuzz;
        }
        static Bitmap FilePanel(Size size,bool lines,bool icons)
        {
            var screen=new Bitmap(size.Width,size.Height);
            using(var g=Graphics.FromImage(screen))
            using(var file=new Font("Segoe UI",18,GraphicsUnit.Pixel))
            using(var rule=new SolidBrush(Color.FromArgb(228,230,234))){
                g.Clear(Color.FromArgb(240,241,244));
                g.FillRectangle(Brushes.White,180,110,928,648);
                for(int i=0;i<12;i++){
                    int y=110+i*54;
                    if(lines && i>0)g.FillRectangle(rule,180,y,928,1);
                    if(icons)g.FillRectangle(Brushes.CornflowerBlue,196,y+15,24,24);
                    g.DrawString("Report - "+(130+i)+".png",file,Brushes.Black,235,y+14);
                    g.DrawString("12/08/2026",file,Brushes.DimGray,645,y+14);
                    g.DrawString((i+1)+" MB",file,Brushes.DimGray,960,y+14);
                }
            }
            return screen;
        }
        static void Rows(bool lines,bool icons)
        {
            using(var paper=FilePanel(new Size(1280,850),lines,icons)){
                var desk=new ShotDesktop(Machine(paper.Size),includeWindows:false);
                var window=new Rectangle(18,25,1230,791);
                var panel=new Rectangle(180,110,928,648);
                desk.Windows.Clear();desk.Windows.Add(window);
                using(var e=new ShotEditor(ShotFrame.From(paper),desk,new Prefs(),null)){
                    e.Show();Pump(45);
                    int hits=0,flashes=0,steps=0;
                    for(int i=0;i<12;i++){
                        var want=new Rectangle(180,110+i*54,928,54);
                        for(int k=0;k<6;k++){
                            var point=new Point(285+k*118,want.Top+19+3*k);
                            e.TestMove(point);steps++;
                            if(Near(e.Document.Area,want,2))hits++;
                            if(e.Document.Area==window)flashes++;
                        }
                    }
                    string kind=lines?"separators":"no separators";
                    Check(hits==steps,"continuous movement on rows ("+kind+") "+hits+"/"+steps+" window flashes="+flashes+" last="+e.Document.Area);
                    var next=new Rectangle(180,326,928,54);
                    var q=new Point(848,351);
                    e.TestMove(q);
                    e.TestWheel(120);
                    Check(Near(e.Document.Area,panel,2),"wheel row to list panel ("+kind+") "+e.Document.Area);
                    e.TestMove(new Point(255,301));
                    e.TestMove(new Point(389,313));e.TestMove(new Point(460,341));
                    Check(Near(e.Document.Area,panel,2),"panel stays selected across siblings ("+kind+")");
                    e.TestWheel(120);
                    Check(e.Document.Area==window,"wheel panel to exact window ("+kind+")");
                    e.TestWheel(-120);e.TestWheel(-120);
                    Check(Near(e.Document.Area,next,2),"wheel back to row under pointer ("+kind+") "+e.Document.Area);
                    e.TestMove(new Point(236,553));e.TestMove(new Point(858,398));
                    var expected=new Rectangle(180,380,928,54);
                    e.TestTap();
                    Check(Near(e.Document.Area,expected,2),"fast click locks the new row ("+kind+") "+e.Document.Area);
                    Pump(140);
                    Check(Near(e.Document.Area,expected,2),"no late substitution after click ("+kind+")");
                    e.Close();
                }
            }
        }
        static void MovingCards()
        {
            using(var b=new Bitmap(1610,890)){
                using(var g=Graphics.FromImage(b)){
                    g.Clear(Color.LightSlateGray);
                    g.FillRectangle(Brushes.WhiteSmoke,26,57,1530,790);
                    g.FillRectangle(Brushes.Wheat,140,170,720,475);
                    g.FillRectangle(Brushes.Teal,205,210,130,46);
                    g.FillRectangle(Brushes.Teal,416,210,130,46);
                    g.FillRectangle(Brushes.Orange,1100,234,276,193);
                }
                var desk=new ShotDesktop(Machine(b.Size),includeWindows:false);
                desk.Windows.Add(new Rectangle(26,57,1530,790));
                using(var e=new ShotEditor(ShotFrame.From(b),desk,new Prefs(),null)){
                    e.Show();Pump(50);
                    e.TestMove(new Point(800,500));Pump(180);
                    Check(e.Document.Area==new Rectangle(140,170,720,475),"stationary panel");
                    e.TestMove(new Point(285,229));
                    Check(e.Document.Area==new Rectangle(205,210,130,46),"enter child while moving over its parent "+e.Document.Area);
                    e.TestMove(new Point(478,229));
                    Check(e.Document.Area==new Rectangle(416,210,130,46),"move to sibling without switching to window "+e.Document.Area);
                    Check(e.TestVisibleArea.Contains(478,229),"target at the pointer already visible");
                    for(int i=0;i<4;i++)e.TestWheel(30);
                    Check(e.Document.Area==new Rectangle(140,170,720,475),"four precision wheel deltas select one outer layer");
                    for(int i=0;i<3;i++)e.TestWheel(-40);
                    Check(e.Document.Area==new Rectangle(416,210,130,46),"reverse precision wheel selects one inner layer");
                    e.TestMove(new Point(1349,286));e.TestTap();
                    Check(e.Document.Area==new Rectangle(1100,234,276,193),"click immediately on separate panel "+e.Document.Area);
                    e.Close();
                }
            }
        }
        static void Stripes()
        {
            using(var page=FilePanel(new Size(1280,850),false,false))
            using(var wash=new SolidBrush(Color.FromArgb(245,247,250)))
            using(var font=new Font("Segoe UI",18,GraphicsUnit.Pixel)){
                using(var g=Graphics.FromImage(page)){
                    for(int i=0;i<12;i+=2){
                        int y=110+54*i;
                        g.FillRectangle(wash,180,y,928,54);
                        g.DrawString("Photo "+i,font,Brushes.Black,220,y+11);
                    }
                }
                var desk=new ShotDesktop(Machine(page.Size),includeWindows:false);
                desk.Windows.Add(new Rectangle(0,0,1280,850));
                using(var e=new ShotEditor(ShotFrame.From(page),desk,new Prefs(),null)){
                    e.Show();Pump(30);
                    int hits=0;
                    for(int i=11;i>=0;i--){
                        e.TestMove(new Point(1036,110+54*i+31));
                        if(Near(e.Document.Area,new Rectangle(180,110+54*i,928,54),1))hits++;
                    }
                    Check(hits==12,"alternating fills distinguish all 12 rows, hits="+hits);
                    e.TestWheel(120);
                    Check(Near(e.Document.Area,new Rectangle(180,110,928,648),2),"alternating fills share one panel "+e.Document.Area);
                    e.Close();
                }
            }
        }
        static void Conversations(bool separators,bool time)
        {
            const int pitch=76;
            var pane=new Rectangle(0,74,338,12*pitch);
            using(var page=new Bitmap(1550,1020))
            using(var face=new Font("Microsoft YaHei UI",17,GraphicsUnit.Pixel))
            using(var body=new Font("Microsoft YaHei UI",14,GraphicsUnit.Pixel)){
                using(var g=Graphics.FromImage(page))
                using(var divider=new SolidBrush(Color.FromArgb(223,225,226))){
                    g.Clear(Color.Gainsboro);
                    g.FillRectangle(Brushes.White,pane.Right,pane.Top,page.Width-pane.Right,pane.Height);
                    g.FillRectangle(Brushes.WhiteSmoke,pane);
                    for(int i=0;i<12;i++){
                        int top=pane.Top+i*pitch;
                        if(separators && i>0)g.FillRectangle(divider,75,top,pane.Width-75,1);
                        if(i%2==0)g.FillEllipse(Brushes.LightSeaGreen,16,top+15,46,46);
                        else g.FillRectangle(Brushes.CornflowerBlue,16,top+15,46,46);
                        g.DrawString("Project "+(i+1),face,Brushes.Black,79,top+10);
                        g.DrawString(i%2==0?"准备好了吗":"See you soon",body,Brushes.DimGray,79,top+39);
                        if(time)g.DrawString("11:42",body,Brushes.Gray,272,top+12);
                    }
                }
                var desk=new ShotDesktop(Machine(page.Size),includeWindows:false);desk.Windows.Add(new Rectangle(Point.Empty,page.Size));
                using(var e=new ShotEditor(ShotFrame.From(page),desk,new Prefs(),null)){
                    e.Show();Pump(35);
                    int hits=0,total=0;
                    var label="Conversations separators="+separators+" timestamps="+time;
                    foreach(int i in new[]{2,3,4,5,6,7,8,9,10,11,1,0}){
                        var row=new Rectangle(pane.Left,pane.Top+i*pitch,pane.Width,pitch);
                        foreach(var pos in new[]{new Point(29,28),new Point(122,19),new Point(140,50),new Point(301,34)}){
                            e.TestMove(new Point(pos.X,row.Y+pos.Y));total++;
                            if(Near(e.Document.Area,row,3))hits++;
                        }
                    }
                    Check(hits==total,label+" moving "+hits+"/"+total+" last "+e.Document.Area);
                    e.TestWheel(120);
                    Check(Near(e.Document.Area,pane,2),label+" wheel to pane "+e.Document.Area);
                    e.TestWheel(120);
                    Check(e.Document.Area.Size==page.Size,label+" next wheel to window "+e.Document.Area);
                    e.Close();
                }
            }
        }
        static void Paragraph()
        {
            using(var page=new Bitmap(1130,840))
            using(var font=new Font("Segoe UI",17,GraphicsUnit.Pixel)){
                var panel=new Rectangle(80,132,914,584);
                using(var g=Graphics.FromImage(page)){
                    g.Clear(Color.Gainsboro);g.FillRectangle(Brushes.White,panel);
                    for(int i=0;i<17;i++)
                        g.DrawString("This is a paragraph of one continuous story. The spaces between words are not columns.",
                            font,Brushes.Black,98,152+31*i);
                }
                var desk=new ShotDesktop(Machine(page.Size),includeWindows:false);desk.Windows.Add(new Rectangle(0,0,1130,840));
                using(var e=new ShotEditor(ShotFrame.From(page),desk,new Prefs(),null)){
                    e.Show();Pump(20);
                    int hits=0;
                    for(int i=0;i<17;i++){
                        e.TestMove(new Point(246+i*36,161+31*i));if(Near(e.Document.Area,panel,2))hits++;
                    }
                    Check(hits==17,"a single-column article stays a panel, hits="+hits);
                    e.Close();
                }
            }
        }
        static void Jump()
        {
            var desk=new ShotDesktop(Machine(new Size(3840,2160)),includeWindows:false);
            var a=new Rectangle(105,120,712,963);
            var b=new Rectangle(2970,1350,610,580);
            desk.Windows.Clear();desk.Windows.Add(a);desk.Windows.Add(b);
            using(var page=new Bitmap(3840,2160))
            using(var e=new ShotEditor(ShotFrame.From(page),desk,new Prefs{ShotLoupe=false},null)){
                e.Show();Pump(60);
                e.TestMove(new Point(240,535));e.Update();
                long area=0;
                e.Invalidated+=(s,ev)=>{area+=ev.InvalidRect.Width*ev.InvalidRect.Height;};
                e.TestMove(new Point(3114,1405));
                Check(e.Document.Area==b && e.TestVisibleArea==b,"jump to a distant window without crossing the desktop");
                Check(area>0 && area<1650000,"no invalidation of empty area between two windows, pixels="+area);
                e.Close();
            }
        }
        sealed class CopyProbe:IShotClipboard
        {
            [DllImport("kernel32.dll")]static extern IntPtr GlobalLock(IntPtr handle);
            [DllImport("kernel32.dll")]static extern bool GlobalUnlock(IntPtr handle);
            internal Rectangle Expected;
            internal Bitmap Page;
            internal int Mismatch=-1;
            public bool CopyText(string value){throw new InvalidOperationException("Expected an image");}
            public unsafe bool CopyImage(IntPtr owner,ShotOutput.Prepared data)
            {
                var mem=GlobalLock(data.Legacy);
                if(mem==IntPtr.Zero)return false;
                try{
                    int* header=(int*)mem;
                    if(header[0]!=40 || header[1]!=Expected.Width || header[2]!=Expected.Height)return false;
                    var bits=Page.LockBits(Expected,System.Drawing.Imaging.ImageLockMode.ReadOnly,Page.PixelFormat);
                    try{
                        Mismatch=0;
                        for(int y=0;y<Expected.Height;y++){
                            var source=(int*)((byte*)bits.Scan0+y*bits.Stride);
                            int* copy=header+10+(Expected.Height-y-1)*Expected.Width;
                            for(int x=0;x<Expected.Width;x++)if(((source[x]^copy[x])&0xffffff)!=0)Mismatch++;
                        }
                    }finally{Page.UnlockBits(bits);}
                }finally{GlobalUnlock(data.Legacy);}
                return true;
            }
        }
        static void DirectCopy()
        {
            using(var page=FilePanel(new Size(1280,850),true,true)){
                var desk=new ShotDesktop(Machine(page.Size),includeWindows:false);
                var window=new Rectangle(18,25,1230,791);
                desk.Windows.Clear();desk.Windows.Add(window);
                var targets=new[]{new Rectangle(180,380,928,54),new Rectangle(180,110,928,648),window};
                for(int layer=0;layer<targets.Length;layer++){
                    var clip=new CopyProbe{Page=page,Expected=targets[layer]};
                    using(var e=new ShotEditor(ShotFrame.From(page),desk,new Prefs{ShotRadius=0},null,clip)){
                        e.Show();Pump(30);
                        e.TestMove(new Point(535,259));e.TestMove(new Point(569,406));
                        for(int j=0;j<layer;j++)e.TestWheel(120);
                        e.TestCopy();
                        Check(e.IsDisposed && clip.Mismatch==0,
                            "Ctrl+C without clicking, layer "+layer+" RGB mismatches="+clip.Mismatch);
                    }
                }
            }
        }
        static void FirstFrame()
        {
            using(var image=FilePanel(new Size(2192,1210),true,true)){
                var desk=new ShotDesktop(Machine(image.Size),includeWindows:false);
                desk.Windows.Add(new Rectangle(18,25,1230,791));
                using(var e=new ShotEditor(ShotFrame.From(image),desk,new Prefs(),null)){
                    e.TestPointerBeforeShow(new Point(415,306));
                    e.Show();e.Update();
                    var row=new Rectangle(180,272,928,54);
                    Check(Near(e.Document.Area,row,2) && e.TestVisibleArea==e.Document.Area,
                        "first synchronous paint already follows the row "+e.Document.Area);
                    e.Close();
                }
            }
        }
        static void Caption()
        {
            using(var host=new Form{ShowInTaskbar=false,StartPosition=FormStartPosition.Manual,
                FormBorderStyle=FormBorderStyle.Sizable,Bounds=Machine(new Size(1270,816))}){
                host.Show();host.Update();Pump(45);
                var desk=new ShotDesktop(host.Bounds);
                int y=host.PointToScreen(Point.Empty).Y-host.Top;
                IntPtr root;
                var p=new Point(host.Width/2,y/2+3);
                var expected=desk.WindowAt(p,out root);
                Check(root==host.Handle && y>=20,"real non-client title bar, height="+y);
                using(var page=new Bitmap(host.Width,host.Height)){
                    using(var g=Graphics.FromImage(page)){
                        g.Clear(Color.WhiteSmoke);
                        g.FillRectangle(Brushes.SteelBlue,expected.Left,expected.Top,expected.Width,y-expected.Top);
                        g.FillRectangle(Brushes.White,p.X-160,p.Y-10,320,22);
                    }
                    using(var e=new ShotEditor(ShotFrame.From(page),desk,new Prefs(),null)){
                        e.Show();Pump(40);e.TestMove(p);
                        Check(e.Document.Area==expected,"title bar directly selects window "+e.Document.Area+" vs "+expected);
                        e.TestWheel(-120);Pump(95);
                        Check(e.Document.Area==expected,"decoration never selected as a row");
                        e.Close();
                    }
                }
                host.Close();
            }
        }
        static void NativeList()
        {
            var bounds=Machine(new Size(1420,920));
            using(var host=new Form{ShowInTaskbar=false,StartPosition=FormStartPosition.Manual,FormBorderStyle=FormBorderStyle.None,Bounds=bounds})
            using(var panel=new Panel{Bounds=new Rectangle(152,87,1120,753)})
            using(var list=new ListBox{IntegralHeight=false,Bounds=new Rectangle(42,68,974,478)})
            using(var menuFont=new Font("Segoe UI",21,GraphicsUnit.Pixel))
            using(var paper=new Bitmap(bounds.Width,bounds.Height)){
                host.Controls.Add(panel);panel.Controls.Add(list);list.Font=menuFont;
                for(int i=0;i<25;i++)list.Items.Add("Folder "+i);
                host.Show();host.Update();Pump(80);
                host.DrawToBitmap(paper,host.ClientRectangle);
                var local=host.Bounds;
                var desk=new ShotDesktop(local);
                var origin=list.PointToScreen(Point.Empty);origin.Offset(-local.X,-local.Y);
                var child=list.Bounds;child.Offset(panel.Location);
                using(var e=new ShotEditor(ShotFrame.From(paper),desk,new Prefs(),null)){
                    e.Show();Pump(40);
                    int hits=0,total=0,stable=0;
                    Rectangle expected=Rectangle.Empty;
                    var first=list.GetItemRectangle(0);first.Offset(origin);
                    e.TestMove(new Point(first.X+20,first.Y+12));
                    Pump(280);
                    Check(Near(e.Document.Area,first,2),"native ListBox initial row "+e.Document.Area+" vs "+first);
                    for(int i=1;i<=12;i++){
                        expected=list.GetItemRectangle(i);expected.Offset(origin);
                        for(int j=0;j<5;j++){
                            var q=new Point(expected.X+47+172*j,expected.Y+expected.Height/2);
                            e.TestMove(q);e.Update();Pump(3);
                            total++;
                            if(Near(expected,e.Document.Area,2))hits++;
                            if(Near(expected,e.TestVisibleArea,2))stable++;
                        }
                    }
                    Check(hits>=total*9/10,"native list while moving "+hits+"/"+total+" painted="+stable+" got "+e.Document.Area+" expected "+expected);
                    Check(stable>=total*4/5,"visible box tracks the current native row");
                    e.TestWheel(120);
                    Check(Near(e.Document.Area,child,2),"wheel to native list including its scrollbar "+e.Document.Area+" vs "+child);
                    e.TestWheel(120);
                    Check(Near(e.Document.Area,panel.Bounds,2),"wheel to native pane "+e.Document.Area+" vs "+panel.Bounds);
                    e.TestWheel(120);
                    Check(e.Document.Area==host.ClientRectangle,"wheel to full native window");
                    e.TestWheel(-120);e.TestWheel(-120);e.TestWheel(-120);
                    e.TestMove(new Point(40,780));e.TestMove(new Point(71,755));
                    e.TestMove(new Point(expected.X+625,expected.Y+12));e.TestTap();
                    Check(Near(e.Document.Area,expected,2),"native list click without settling "+e.Document.Area);
                    e.Close();
                }
                host.Close();
            }
        }

        [STAThread]static int Main(string[] args)
        {
            Win.Init();Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
            Control.CheckForIllegalCrossThreadCalls=true;
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
            try{
                MovingCards();
                Rows(true,true);
                Rows(false,true);
                Stripes();
                Conversations(true,true);
                Conversations(false,true);
                Conversations(false,false);
                Paragraph();
                Jump();
                FirstFrame();
                DirectCopy();
                Caption();
                NativeList();
            }catch(Exception err){Console.WriteLine("FAIL "+err);failures++;}
            Console.WriteLine("Motion checks={0} failures={1}",checks,failures);
            return failures>0?1:0;
        }
    }
    internal sealed partial class ShotEditor
    {
        internal Rectangle TestVisibleArea {get{return View;}}
        internal void TestPointerBeforeShow(Point at){pointer=at;}
        internal void TestCopy(){var msg=new Message();ProcessCmdKey(ref msg,Keys.Control|Keys.C);}
        internal void TestMove(Point at){OnMouseMove(new MouseEventArgs(MouseButtons.None,0,at.X,at.Y,0));}
        internal void TestWheel(int delta){OnMouseWheel(new MouseEventArgs(MouseButtons.None,0,pointer.X,pointer.Y,delta));}
        internal void TestTap()
        {
            var click=new MouseEventArgs(MouseButtons.Left,1,pointer.X,pointer.Y,0);
            OnMouseDown(click);OnMouseUp(click);
        }
    }
}
