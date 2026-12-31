using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Collections.Generic;

namespace Rossi
{
    // Exercise image-only selection, independently of window handles and MSAA.
    // Every input is drawn locally. No live desktop or clipboard access.
    internal static class ShotTargetTest
    {
        static readonly Random dice=new Random(91);
        static int checks,failed;
        static void Check(bool value,string note)
        {
            checks++;
            if(!value)failed++;
            Console.WriteLine((value?"PASS ":"FAIL ")+note);
        }
        static bool Near(Rectangle a,Rectangle b)
        {
            return Math.Abs(a.Left-b.Left)<=2 && Math.Abs(a.Right-b.Right)<=2 &&
                Math.Abs(a.Top-b.Top)<=2 && Math.Abs(a.Bottom-b.Bottom)<=2;
        }
        static void Nested(string kind,int radius)
        {
            int probes=0,found=0,missed=0,extra=0,actual=0;
            var controls=new List<Rectangle>();
            var watch=new Stopwatch();
            foreach(int dpi in new[]{100,125,150,175,200,250})
            using(var b=new Bitmap(1200,720)){
                var root=new Rectangle(Point.Empty,b.Size);
                var tile=new Rectangle(243,215,124*dpi/100,36*dpi/100);
                var card=new Rectangle(84,69,890,470);
                var ink=Color.FromArgb(28,107,210);
                var fill=kind=="dark"?Color.FromArgb(33,34,35):Color.White;
                using(var g=Graphics.FromImage(b)){
                    g.SmoothingMode=SmoothingMode.AntiAlias;
                    g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
                    g.Clear(kind=="dark"?Color.FromArgb(18,18,18):Color.FromArgb(244,242,240));
                    Glass.Pill(g,fill,card.X,card.Y,card.Width,card.Height,18);
                    if(kind=="border"){
                        using(var path=Glass.Rounded(tile,radius*dpi/100))
                        using(var pen=new Pen(Color.DimGray,1))g.DrawPath(pen,path);
                    }
                    else if(kind=="photo"){
                        for(int y=0;y<tile.Height;y++)for(int x=0;x<tile.Width;x++)
                            b.SetPixel(x+tile.X,y+tile.Y,Color.FromArgb(dice.Next(240),dice.Next(230),dice.Next(180)));
                    }
                    else{
                        if(kind=="dark")ink=Color.FromArgb(45,47,50);
                        Glass.Pill(g,ink,tile.X,tile.Y,tile.Width,tile.Height,radius*dpi/100f);
                    }
                    if(kind!="photo")ShotUi.Text(g,"确认修改",tile,kind=="border"?Color.Black:Color.White,14*dpi/100f,true);
                }
                using(var frame=ShotFrame.From(b)){
                    watch.Start();
                    for(int y=1;y<=6;y++)for(int x=1;x<=12;x++){
                        var at=new Point(tile.X+tile.Width*x/13,tile.Y+tile.Height*y/7);
                        var boxes=frame.Panels(root,at);
                        probes++;
                        if(boxes.Exists(r=>Near(r,tile)))found++;
                        if(!boxes.Exists(r=>Near(r,card)))missed++;
                        if(boxes.Exists(r=>!Near(r,card) && !Near(r,tile)))extra++;
                        var chain=frame.Locate(root,at,controls);
                        if(chain.Exists(r=>Near(r,card)) && chain.Exists(r=>Near(r,tile)) &&
                            !chain.Exists(r=>!Near(r,card) && !Near(r,tile)))actual++;
                    }
                    watch.Stop();
                }
            }
            Check(probes==432 && found==probes && missed==0 && extra==0,
                String.Format("Nested {0} radius={1} hits={2}/{3} missed-parents={4} extra={5} {6:F1}ms",
                    kind,radius,found,probes,missed,extra,watch.Elapsed.TotalMilliseconds));
            Check(actual==probes,"Full selection "+kind+" radius="+radius+" chains="+actual+"/"+probes);
        }
        static void Layout()
        {
            int probes=0,misses=0;
            for(int i=0;i<3000;i++){
                int w=dice.Next(380,4500),h=dice.Next(330,2400);
                var screen=new Rectangle(0,0,w,h);
                var dpi=new[]{1f,1.25f,1.5f,1.75f,2f,2.25f,2.5f,3f}[i%8];
                int x=dice.Next(0,w-10),y=dice.Next(0,h-10);
                var view=new Rectangle(x,y,dice.Next(1,w-x),dice.Next(1,h-y));
                var bar=new ShotBar();
                bar.Place(view,screen,dpi);
                if(i%2==1)bar.Move(dice.Next(-w,w),dice.Next(-h,h));
                foreach(var cmd in new[]{ShotCommand.Color,ShotCommand.Round,ShotCommand.Measure}){
                    probes++;bar.Open(cmd);
                    bool ok=screen.Contains(bar.Bounds) && screen.Contains(bar.CornerBox) && screen.Contains(bar.PopupBox) &&
                        !bar.Bounds.IntersectsWith(bar.PopupBox) && !bar.CornerBox.IntersectsWith(bar.Bounds) &&
                        !bar.CornerBox.IntersectsWith(bar.PopupBox);
                    foreach(var item in bar.Options){
                        var r=item.Value;
                        ok&=screen.Contains(r) && bar.Hit(new Point(r.Left+r.Width/2,r.Top+r.Height/2))==item.Key;
                    }
                    if(!ok){
                        if(misses<4)Console.WriteLine("Layout "+cmd+" "+screen+" dpi "+dpi+" "+bar.Bounds+" "+bar.PopupBox+" "+bar.CornerBox);
                        misses++;
                    }
                }
            }
            Check(misses==0,"Style placement cases="+probes+" clipped or overlapping controls="+misses);
        }
        static void Inspect(ShotFrame frame,string content)
        {
            var bounds=new Rectangle(Point.Empty,frame.Size);
            int falseHits=0,rawHits=0;
            var controls=new List<Rectangle>();
            var times=new List<double>();
            var watch=new Stopwatch();
            for(int i=0;i<80;i++){
                var p=new Point(dice.Next(0,bounds.Width),dice.Next(0,bounds.Height));
                if(frame.Panels(bounds,p).Count>0)rawHits++;
                watch.Restart();
                var matches=frame.Locate(bounds,p,controls);
                times.Add(watch.Elapsed.TotalMilliseconds);
                if(matches.Count!=0){
                    if(falseHits==0)Console.WriteLine("At "+p+" detected "+String.Join(" ",matches));
                    falseHits++;
                }
            }
            times.Sort();
            Check(rawHits==0,"Raw panels "+content+" false="+rawHits);
            Check(falseHits==0,String.Format("Background {0} probes=80 false={1} median={2:F3} p95={3:F3}ms",
                content,falseHits,times[40],times[75]));
        }
        static unsafe void Noise()
        {
            using(var page=new Bitmap(3840,2160)){
                using(var g=Graphics.FromImage(page))
                using(var f=new Font("Microsoft YaHei UI",19,GraphicsUnit.Pixel))
                using(var bg=new LinearGradientBrush(new Rectangle(Point.Empty,page.Size),Color.MistyRose,Color.AliceBlue,31f)){
                    g.FillRectangle(bg,0,0,page.Width,page.Height);
                    g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
                    for(int row=0;row<60;row++)for(int col=0;col<8;col++)
                        g.DrawString("洛茜  文字 | Japan 今日の予定　1234 / "+row,f,Brushes.Black,col*470,32+row*35);
                }
                using(var frame=ShotFrame.From(page))Inspect(frame,"dense text");
                using(var frame=new ShotFrame(page.Size)){
                    var pix=frame.Image.LockBits(new Rectangle(Point.Empty,page.Size),
                        System.Drawing.Imaging.ImageLockMode.WriteOnly,frame.Image.PixelFormat);
                    try{
                        uint value=93;
                        for(int y=0;y<page.Height;y++){
                            uint* line=(uint*)((byte*)pix.Scan0+y*pix.Stride);
                            for(int x=0;x<page.Width;x++){
                                value=unchecked(value*1664525u+1013904223u);
                                line[x]=value>>8;
                            }
                        }
                    }finally{frame.Image.UnlockBits(pix);}
                    Inspect(frame,"4K noise");
                }
            }
        }
        static void IndexedEdges()
        {
            var rng=new Random(711);
            using(var page=new Bitmap(3840,2160))
            using(var g=Graphics.FromImage(page))
            using(var f=new Font("Microsoft YaHei UI",19,GraphicsUnit.Pixel)){
                foreach(var variant in new[]{"blank","text","cards"}){
                    g.Clear(Color.WhiteSmoke);
                    if(variant=="text"){
                        for(int i=0;i<61;i++)for(int j=0;j<8;j++)
                            g.DrawString("This is a document with no row borders - "+i,f,Brushes.Black,47+j*458,112+i*32);
                    }else if(variant=="cards"){
                        g.SmoothingMode=SmoothingMode.AntiAlias;
                        for(int j=0;j<12;j++)for(int i=0;i<10;i++){
                            int y=18+j*178,x=26+i*380;
                            var color=Color.FromArgb(rng.Next(50,252),rng.Next(50,252),rng.Next(50,252));
                            Glass.Pill(g,color,x,y,347,162,rng.Next(35));
                            g.DrawString("窗口  English  日本語  "+i,f,Brushes.White,x+13,y+15);
                            Glass.Pill(g,Color.White,x+28,y+86,118,44,rng.Next(22));
                        }
                        // Short sides on phase boundaries and tight gutters.
                        for(int i=0;i<24;i++){
                            g.FillRectangle(Brushes.DimGray,21+i*43,2001+i%9,32,13+i);
                            g.FillRectangle(Brushes.Tomato,3310+i%17,19+i*52,14+i,34);
                        }
                    }
                    g.Flush();
                    using(var frame=ShotFrame.From(page)){
                        int differences=0,total=0;
                        var timings=new long[2];
                        for(int i=0;i<520;i++){
                            int x=i<260?90+i*6:rng.Next(3840);
                            int y=i<260?24+i*8:rng.Next(2160);
                            if(i<32){x=i%2==0?i:3839-i;y=i%3==0?i:2159-i;}
                            var scope=i%3==0?Rectangle.Intersect(new Rectangle(0,0,3840,2160),
                                new Rectangle(x-375,y-280,798,675)):new Rectangle(0,0,3840,2160);
                            var p=new Point(x,y);
                            foreach(bool vertical in new[]{true,false})
                            foreach(int step in new[]{-1,1}){
                                total++;
                                if(!frame.CompareEdges(scope,p,vertical,step,i%2,timings))differences++;
                            }
                        }
                        Check(differences==0,String.Format("4K {0} indexed edge lists {1}/{2} reference={3:F1} indexed={4:F1} ms",
                            variant,total-differences,total,timings[0]*1000.0/Stopwatch.Frequency,timings[1]*1000.0/Stopwatch.Frequency));
                    }
                }
            }
        }
        [STAThread]static int Main()
        {
            Win.Init();
            Layout();
            foreach(string kind in new[]{"normal","dark","border","photo"})
                foreach(int radius in new[]{0,5,8,13,18})if(radius==0 || kind!="photo")Nested(kind,radius);
            Noise();
            IndexedEdges();
            Console.WriteLine("Shot target checks={0} failures={1}",checks,failed);
            return failed==0?0:1;
        }
    }
    internal sealed partial class ShotFrame
    {
        internal bool CompareEdges(Rectangle bounds,Point p,bool vertical,int step,int first,long[] ticks)
        {
            List<int> reference=null;
            for(int i=0;i<2;i++){
                int mode=first^i;
                edgeProbes=mode==0?0:4;
                long before=Stopwatch.GetTimestamp();
                var actual=Fences(bounds,p,vertical,step);
                ticks[mode]+=Stopwatch.GetTimestamp()-before;
                if(reference==null){reference=actual;continue;}
                if(reference.Count!=actual.Count)return false;
                for(int j=0;j<reference.Count;j++)if(reference[j]!=actual[j])return false;
            }
            return true;
        }
    }
}
