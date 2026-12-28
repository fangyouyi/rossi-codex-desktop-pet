using System;
using System.IO;
using System.Drawing;
using System.Drawing.Imaging;
using System.Drawing.Drawing2D;
using System.Threading;
using System.Windows.Forms;

namespace Rossi {
    sealed class TestBackdrop : Passive {
        protected override void OnPaintBackground(PaintEventArgs e) {
            using(var b=new LinearGradientBrush(ClientRectangle,Color.FromArgb(54,54,54),Color.FromArgb(160,160,160),39f))e.Graphics.FillRectangle(b,ClientRectangle);
            for(int x=0;x<Width;x+=16) e.Graphics.FillRectangle(Brushes.White,x,0,6,Height);
        }
    }
    static class GlassTest {
        static void FlushFrames(int ms) {
            var sw=System.Diagnostics.Stopwatch.StartNew();
            while(sw.ElapsedMilliseconds<ms){Application.DoEvents();Win.DwmFlush();Thread.Sleep(12);}
        }
        [STAThread] static int Main(string[] args) {
            Win.Init();
            Application.EnableVisualStyles();
            var opts=new Prefs();
            var data=new Inbox();
            var timer=new ClockState(opts);
            var now=WorkTracker.Now;
            var demo=new WorkInfo {Mode=ActionKind.Waiting,Online=true,Active=3,Waiting=1, Entries=new[]{
                new Entry { Id="1",Mode=ActionKind.Working, Order=1,Title="重构会话列表",Changed=now-20000 },
                new Entry { Id="2",Mode=ActionKind.Finished, Order=2,Title="导出高清动画",Changed=now-12000 },
                new Entry { Id="3",Mode=ActionKind.Waiting, Order=3,Title="修复登录后白屏",Changed=now },
                new Entry { Id="4",Mode=ActionKind.Reviewing, Order=4,Title="回归测试",Changed=now-1000 }
            }};
            data.Update(demo);
            using(var glass=new Glass(opts,data,timer))
            using(var front=new Layer())
            using(var under=new Acrylic())
            using(var mid=new Acrylic())
            using(var lower=new Acrylic())
            using(var back=new TestBackdrop())
            {
                var screen=Screen.PrimaryScreen.WorkingArea;
                int width=730,height=540;
                Point p=new Point(screen.Left+24,screen.Top+38);
                var previous=Win.GetForegroundWindow();
                bool live=args.Length>0;
                if(live){
                    back.Bounds=new Rectangle(p.X,p.Y,width,height);
                    back.Show();
                    FlushFrames(120);
                }
                for(int i=0;i<2;i++)
                {
                    bool expanded=i==1;
                    int w=expanded?Glass.ExpandedW:glass.Width,h=expanded?glass.FullHeight:Glass.CompactHeight;
                    int factor=live?2:1;
                    Size s=new Size((w+2*Glass.Pad)*factor,(h+2*Glass.Pad+4)*factor);
                    Point q=new Point(p.X+(width-s.Width)/2,p.Y+(height-s.Height)/2);
                    bool blur=live && under.EnableGlass();
                    var g=front.Clear(s);
                    glass.Paint(g,w,h,i,factor,0,-1,blur,.8f);
                    if(!live){
                        front.Surface.Image.Save("QA/island-"+i+".png",ImageFormat.Png);
                        continue;
                    }
                    front.Present(q,255);
                    var layers=new[]{under,mid,lower};
                    for(int j=0;j<(expanded?glass.ShowRows:1);j++){
                        var part=Rectangle.Round(glass.Sheet(j,w,h,i));
                        part=new Rectangle(part.X*factor,part.Y*factor,part.Width*factor,part.Height*factor);
                        part.Offset(q.X+Glass.Pad*factor,q.Y+(Glass.Pad+4)*factor);
                        part.Inflate(-1,-1);
                        layers[j].Under(front,part,Math.Min(part.Height/2,Glass.Corner*factor-1));
                    }
                    FlushFrames(470);
                    Console.WriteLine("glass={0} errors={1} owner={2} foreground_changed={3}",under.Ready,front.Errors,Win.WindowFromPoint(new Point(q.X+68,q.Y+68))==front.Handle,previous!=Win.GetForegroundWindow());
                    bool controlled=true;
                    for(int y=1;y<height;y+=9)for(int x=1;x<width;x+=9){
                        var hwnd=Win.WindowFromPoint(new Point(p.X+x,p.Y+y));
                        if(hwnd!=back.Handle && hwnd!=front.Handle && hwnd!=under.Handle && hwnd!=mid.Handle && hwnd!=lower.Handle)controlled=false;
                    }
                    if(!controlled){Console.WriteLine("Controlled backdrop obscured; skipped.");continue;}
                    using(var b=new Bitmap(width,height))
                    using(var snap=Graphics.FromImage(b)){
                        snap.CopyFromScreen(p,Point.Empty,b.Size);
                        b.Save("QA/clip-live-"+i+".png",ImageFormat.Png);
                    }
                }
                return 0;
            }
        }
    }
}
