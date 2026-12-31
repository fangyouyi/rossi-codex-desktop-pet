using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Windows.Forms;

namespace Rossi
{
    // Compare the DIB presented to a display DC after each change with a
    // fresh full composition. Runs without reading or writing desktop pixels.
    static class ShotMaskTest
    {
        [STAThread] static int Main(string[] args)
        {
            Win.Init();Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
            int failed=0;
            foreach(var size in new[]{new Size(3840,2160),new Size(1730,975)}){
                var desktop=new ShotDesktop(new Rectangle(SystemInformation.VirtualScreen.Left-size.Width-280,0,size.Width,size.Height),includeWindows:false);
                using(var paper=new Bitmap(size.Width,size.Height))
                using(var output=new ShotFrame(size))
                using(var baseline=new ShotFrame(size)){
                    using(var g=Graphics.FromImage(paper))
                    using(var b=new System.Drawing.Drawing2D.LinearGradientBrush(new Rectangle(Point.Empty,size),
                        Color.FromArgb(48,51,57),Color.PaleGreen,37f)){
                        g.FillRectangle(b,0,0,size.Width,size.Height);
                        for(int i=0;i<size.Height;i+=49)g.FillRectangle(Brushes.Orange,137,i,416,23);
                    }
                    // Distinct neighbouring colours reveal even a one-pixel
                    // shift in a magnified cell or its centre crosshair.
                    if(size.Width==1730)for(int y=106;y<198;y++)for(int x=110;x<480;x++)
                        paper.SetPixel(x,y,Color.FromArgb(x*71&255,y*101&255,(x^y)*129&255));
                    using(var e=new ShotEditor(ShotFrame.From(paper),desktop,new Prefs(),null)){
                        e.Show();Application.DoEvents();
                        failed+=e.TestBlits(output,baseline,args.Length>0);
                        if(args.Length==0)failed+=e.TestTransitions(output,baseline);
                        if(args.Length==0 && size.Width==1730)failed+=e.TestLens(output,baseline);
                        if(args.Length==0 && size.Width==3840){
                            failed+=e.TestHistory(output);
                            failed+=e.TestMonitorCrossing();
                        }
                        e.Close();
                    }
                }
            }
            Console.WriteLine("Mask failures="+failed);
            return failed==0?0:1;
        }
    }
    internal sealed partial class ShotFrame
    {
        internal Graphics OutputSurface(){return Graphics.FromHdc(dc);}
        internal static void SyncPixels(){GdiFlush();}
        internal int MaskBytes(){return occupied==null?0:occupied.GetRegionData().Data.Length;}
        internal unsafe int Mismatch(ShotFrame other)
        {
            GdiFlush();
            var a=(uint*)scan;var b=(uint*)other.scan;
            for(int i=0;i<Size.Width*Size.Height;i++)if(((a[i]^b[i])&0xffffff)!=0)return i;
            return -1;
        }
    }
    internal sealed partial class ShotEditor
    {
        // The same two selections have a bounded amount of geometry. GDI+
        // Region.Union/Exclude can retain the entire operation history.
        internal int TestHistory(ShotFrame output)
        {
            int first=0,last=0;
            var samples=new List<double>();
            var timer=new Stopwatch();
            using(var screen=output.OutputSurface()){
                prefs.ShotLoupe=true;Document.Radius=0;
                pointer=new Point(1200,308);
                var row=new Rectangle(210,274,2048,64);
                var window=Rectangle.Inflate(canvas,-36,-44);
                for(int i=0;i<256;i++){
                    Document.Area=i%2==0?window:row;
                    timer.Restart();
                    OnPaint(new PaintEventArgs(screen,canvas));ShotFrame.SyncPixels();
                    if(i>=8)samples.Add(timer.Elapsed.TotalMilliseconds);
                    if(i==7)first=frame.MaskBytes();
                }
                last=frame.MaskBytes();
            }
            bool ok=first>0 && last>0 && last<=first+4096;
            samples.Sort();
            Console.WriteLine("{0} repeated 4K row/window switches=256 active mask bytes after 8/256={1}/{2}, P50={3:F3} P95={4:F3} ms",
                ok?"PASS":"FAIL",first,last,samples[samples.Count/2],samples[(int)(samples.Count*.95)]);
            return ok?0:1;
        }
        internal int TestTransitions(ShotFrame presented,ShotFrame baseline)
        {
            int failures=0,samples=0,animated=0;
            long total=0,maximum=0;
            int w=canvas.Width,h=canvas.Height;
            var crops=new[]{Rectangle.Inflate(canvas,-37,-32),new Rectangle(213,165,w-600,71),
                new Rectangle(213,236,w-600,71),new Rectangle(433,230,130,47),
                new Rectangle(294,90,w/2,h-210),new Rectangle(w-534,h-360,459,194),
                canvas,new Rectangle(235,284,68,31)};
            var updates=new List<Rectangle>();
            InvalidateEventHandler remember=(s,e)=>updates.Add(e.InvalidRect);
            Invalidated+=remember;
            try{
                using(var original=ShotFrame.From(Document.Source))
                using(var surface=presented.OutputSurface())
                using(var truth=baseline.OutputSurface()){
                    foreach(int radius in new[]{0,26}){
                        StopTransition();
                        prefs.ShotLoupe=radius==0;Document.Radius=radius;
                        effects=glide=tracking=true;zoom=w>2300?2:1.25f;
                        Document.Area=crops[0];pointer=new Point(430,188);
                        updates.Clear();updates.Add(canvas);
                        for(int i=0;i<crops.Length*2;i++){
                            var next=crops[i%crops.Length];
                            var old=pointer;
                            pointer=new Point(next.X+next.Width/2,next.Y+next.Height/2);
                            if(prefs.ShotLoupe){
                                updates.Add(Rectangle.Inflate(LoupeBox(old),6,6));
                                updates.Add(Rectangle.Inflate(LoupeBox(pointer),6,6));
                            }
                            Highlight(next,i==6 || i==8 || i==13);
                            int end=i%4==2?21:112;
                            for(int ms=0;ms<=end;ms+=21){
                                if(ms>0){
                                    if(!animating)break;
                                    started=Stopwatch.GetTimestamp()-Stopwatch.Frequency*ms/1000;
                                    AnimateTarget();
                                }
                                if(Document.Area!=next || pointerTween && View!=next)failures++;
                                samples++;
                                using(var dirty=new Region(Rectangle.Empty)){
                                    var box=Rectangle.Empty;
                                    foreach(var r in updates){
                                        var part=Rectangle.Intersect(canvas,r);
                                        if(part.Width<=0 || part.Height<=0)continue;
                                        dirty.Union(part);box=box.IsEmpty?part:Rectangle.Union(box,part);
                                    }
                                    if(ms>0 && pointerTween){
                                        long area=0;
                                        using(var m=new System.Drawing.Drawing2D.Matrix())
                                            foreach(var r in dirty.GetRegionScans(m))area+=(long)(r.Width*r.Height);
                                        maximum=Math.Max(maximum,area);total+=area;animated++;
                                    }
                                    try{
                                        damage=dirty;
                                        if(!box.IsEmpty)OnPaint(new PaintEventArgs(surface,box));
                                    }finally{damage=null;}
                                }
                                original.Paint(truth,canvas,Outline,null,DrawControls);
                                var different=presented.Mismatch(baseline);
                                if(different>=0){
                                    failures++;
                                    if(failures<=6)Console.WriteLine("FAIL morph {0}/{1} at {2},{3} radius={4} view={5} rim={6}",
                                        i,ms,different%w,different/w,radius,View,Outline);
                                }
                                updates.Clear();
                            }
                        }
                    }
                }
            }finally{
                Invalidated-=remember;StopTransition();
            }
            if(animated<25 || maximum*10>Pixels(canvas)*6)failures++;
            Console.WriteLine("{0} morph {1}x{2} RGB comparisons={3} transition frames={4} mean damage={5:P2} peak={6:P2} failures={7}",
                failures==0?"PASS":"FAIL",w,h,samples,animated,total/(double)Math.Max(1,animated)/Pixels(canvas),
                maximum/(double)Pixels(canvas),failures);
            return failures;
        }
        // Compare every pixel to the GDI+ magnifier. A null frame forces
        // fallback to the same source bitmap and the regular drawing path.
        internal int TestLens(ShotFrame output,ShotFrame reference)
        {
            var initial=pointer;float scale=zoom;
            int bad=0,n=0,accelerated=0;
            using(var show=output.OutputSurface())
            using(var truth=reference.OutputSurface()){
                show.SmoothingMode=truth.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                show.InterpolationMode=truth.InterpolationMode=System.Drawing.Drawing2D.InterpolationMode.HighQualityBilinear;
                show.TextRenderingHint=truth.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                var rnd=new Random(832);
                foreach(float factor in new[]{1f,1.1f,1.25f,1.33333f,1.5f,1.75f,2f,2.25f,2.5f,2.75f,3f}){
                    zoom=factor;
                    for(int i=0;i<18;i++){
                        if(i<4)pointer=new Point(i%2==0?0:canvas.Width-1,i/2==0?0:canvas.Height-1);
                        else if(i<8)pointer=new Point(150+100*(i-4),148+i%3*13);
                        else pointer=new Point(rnd.Next(16,canvas.Width-16),rnd.Next(16,canvas.Height-16));
                        show.Clear(Color.SteelBlue);truth.Clear(Color.SteelBlue);
                        Loupe(show);
                        if(i>=4 && lensCells!=null)accelerated++;
                        var save=frame;
                        try{frame=null;Loupe(truth);}
                        finally{frame=save;}
                        show.Flush();truth.Flush();
                        int offset=output.Mismatch(reference);
                        n++;
                        if(offset>=0){
                            bad++;var box=LoupeBox(pointer);
                            if(bad<6)Console.WriteLine("FAIL lens at {0} scale {1} local {2},{3} box={4}",
                                pointer,zoom,offset%canvas.Width-box.Left,offset/canvas.Width-box.Top,box);
                        }
                    }
                }
            }
            zoom=scale;pointer=initial;
            if(accelerated!=154)bad++;
            Console.WriteLine("{0} magnifier 11 scales reference RGB={1}/{2} interior={3}",bad==0?"PASS":"FAIL",n-bad,n,accelerated);
            return bad;
        }
        internal int TestMonitorCrossing()
        {
            var left=new Rectangle(0,0,1770,2160);
            var right=new Rectangle(left.Right,0,canvas.Width-left.Width,2160);
            desktop.Monitors.Clear();desktop.Monitors.Add(left);desktop.Monitors.Add(right);
            desktop.Windows.Clear();desktop.Windows.Add(canvas);
            windowsOnly=true;prefs.ShotLoupe=true;
            pointer=new Point(1300,150);zoom=3;SetHover(pointer,true);
            var oldLens=LoupeBox(pointer);
            var oldBadge=SizeBox(View);
            var oldTip=TipBox(left);
            using(var dirty=new Region(Rectangle.Empty)){
                InvalidateEventHandler remember=(s,e)=>dirty.Union(e.InvalidRect);
                Invalidated+=remember;
                try{OnMouseMove(new MouseEventArgs(MouseButtons.None,0,2550,581,0));}
                finally{Invalidated-=remember;}
                using(var missed=new Region(oldTip))
                using(var g=Graphics.FromImage(Document.Source)){
                    missed.Union(oldLens);missed.Union(oldBadge);
                    missed.Union(TipBox(right));missed.Union(LoupeBox(pointer));missed.Union(SizeBox(View));
                    missed.Exclude(dirty);
                    bool ok=missed.IsEmpty(g);
                    Console.WriteLine((ok?"PASS ":"FAIL ")+"moving across displays clears old tip, loupe and size tag");
                    return ok?0:1;
                }
            }
        }
        internal int TestBlits(ShotFrame presented,ShotFrame baseline,bool perf)
        {
            int width=canvas.Width,height=canvas.Height;
            int failures=0;
            var rects=new[]{
                new Rectangle(180,136,width/2,67),Rectangle.Inflate(canvas,-30,-32),new Rectangle(25,49,328,282),
                new Rectangle(0,0,width,height),new Rectangle(280,72,width/2,height-260),
                new Rectangle(120,42,width-240,50),new Rectangle(560,21,width-592,height-190),
                new Rectangle(width-331,height-310,320,194)};
            zoom=width>2300?2:1.5f;
            var rng=new Random(2391);
            var samples=new List<double>();
            var timer=new Stopwatch();
            using(var original=ShotFrame.From(Document.Source))
            using(var surface=presented.OutputSurface())
            using(var truth=baseline.OutputSurface()){
                var regions=new List<Rectangle>();
                InvalidateEventHandler remember=(s,e)=>regions.Add(e.InvalidRect);
                Invalidated+=remember;
                for(int i=0;i<(perf?92:40);i++){
                    int j=perf?i%2:(i<rects.Length?i:rng.Next(rects.Length));
                    var old=View;var was=pointer;
                    var next=rects[j];
                    pointer=new Point(next.Left+rng.Next(next.Width),next.Top+rng.Next(next.Height));
                    Document.Area=next;
                    regions.Clear();DirtyEdges(old,next);
                    regions.Add(Rectangle.Inflate(LoupeBox(was),6,6));regions.Add(Rectangle.Inflate(LoupeBox(pointer),6,6));
                    if(!perf && i%10==0){
                        Document.Radius=(i/10%2)*24;
                        prefs.ShotLoupe=i<30;
                        regions.Add(canvas);
                    }
                    if(i==0)regions.Add(canvas);
                    using(var changed=new Region(Rectangle.Empty)){
                        var box=Rectangle.Empty;
                        foreach(var raw in regions){
                            var r=Rectangle.Intersect(canvas,raw);
                            if(r.Width<=0 || r.Height<=0)continue;
                            changed.Union(r);box=box.IsEmpty?r:Rectangle.Union(box,r);
                        }
                        damage=changed;
                        timer.Restart();
                        OnPaint(new PaintEventArgs(surface,box));ShotFrame.SyncPixels();
                        if(i>=4)samples.Add(timer.Elapsed.TotalMilliseconds);
                        damage=null;
                    }
                    if(perf)continue;
                    // Bypass any window-specific paint optimization.
                    original.Paint(truth,canvas,View,null,DrawControls);
                    int mismatch=presented.Mismatch(baseline);
                    if(mismatch>=0){
                        failures++;
                        if(failures<6)Console.WriteLine("FAIL frame {0} target={1} pointer={2} RGB mismatch {3},{4}",i,next,pointer,mismatch%width,mismatch/width);
                    }
                }
                Invalidated-=remember;
            }
            samples.Sort();
            Console.WriteLine("{0}x{1} {2} n={3} P50={4:F3} P95={5:F3} max={6:F3} ms failures={7}",width,height,
                perf?"alternating row/window":"full RGB comparison",samples.Count,samples[samples.Count/2],
                samples[(int)(.95*samples.Count)],samples[samples.Count-1],failures);
            return failures;
        }
    }
}
