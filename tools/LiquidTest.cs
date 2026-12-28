using System;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Controls;
using System.Windows.Threading;
using System.Diagnostics;
using System.Collections.Generic;
using System.Windows.Input;
using Pnt=System.Drawing.Point;
using RectI=System.Drawing.Rectangle;
namespace Rossi {
 static class LiquidTest{
    static int tests;
    static void Check(bool okay,string name){tests++;if(!okay)throw new Exception("FAIL "+name);Console.WriteLine("PASS "+name);}
    static void Flush(){
       var f=new DispatcherFrame();
       Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,new Action(()=>f.Continue=false));
       Dispatcher.PushFrame(f);
    }
    static void Run(int ms){
       var f=new DispatcherFrame();
       var stop=new DispatcherTimer(){Interval=TimeSpan.FromMilliseconds(ms)};
       stop.Tick+=(o,e)=>{stop.Stop();f.Continue=false;};stop.Start();Dispatcher.PushFrame(f);
    }
    static void Choose(DeskWindow w,int n){
       var btn=(Button)w.Elements["tab"+n];
       btn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    }
    static class Film{
       internal static DrawingVisual canvas;
       internal static void Init(Visual view,bool ink){
          canvas=new DrawingVisual();
          using(var c=canvas.RenderOpen()){
             c.DrawRectangle(new SolidColorBrush(ink?Color.FromRgb(50,49,48):Color.FromRgb(244,243,241)),null,new Rect(0,0,360,58));
             var offset=VisualTreeHelper.GetOffset(view);
             var b=new VisualBrush(view){ViewboxUnits=BrushMappingMode.Absolute,Viewbox=new Rect(offset.X,offset.Y,330,38),Stretch=Stretch.Fill,AlignmentX=AlignmentX.Left,AlignmentY=AlignmentY.Top};
             c.DrawRectangle(b,null,new Rect(15,10,330,38));
          }
       }
       internal static BitmapSource Snap(){
          var q=new RenderTargetBitmap(720,116,192,192,PixelFormats.Pbgra32);
          q.Render(canvas);return q;
       }
       internal static void Save(BitmapSource q,string label){
          var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(q));
          using(var f=File.Create("QA/Liquid/"+label+".png"))png.Save(f);
       }
    }
    static void Scene(DeskWindow w,bool night,bool all){
       var lens=w.lens;
       string label=night?"ink":"mist";
       var nav=(FrameworkElement)VisualTreeHelper.GetParent(lens);
       Film.Init(nav,night);
       lens.Animate(true);
       w.UpdateLayout();Flush();
       int n=all?240:90;
       double last=lens.Center;
       int moving=0,errors=0;
       for(int i=0;i<n;i++){
          if(i>=8 && i<=47)lens.Track(new Point(29+(i-8)*2.41,8+Math.Sin(i*.15)*6+9));
          if(i==48)lens.Press(new Point(124,19));
          if(i==54){lens.Release(new Point(124,18));Choose(w,1);}
          if(i>=67 && i<=90)lens.Track(new Point(124+(i-67)*6.91,11+Math.Sin(i*.21)*6));
          if(i==91)lens.Press(new Point(284,19));
          if(i==96){lens.Release(new Point(284,18));Choose(w,3);}
          if(i==126)lens.Press(new Point(283,20));
          if(i>126 && i<172){
              double a=(i-126)/45.0;
              lens.Track(new Point(284-239*(a*a*(3-2*a)),19+Math.Sin(i*.15)*7));
          }
          if(i==172){int pick=lens.Release(new Point(45,17));Check(pick==0,"drag reaches first tab");Choose(w,pick);}
          if(i==180)lens.Depart();
          if(i==192)Choose(w,2);
          if(i==197)Choose(w,1);
          if(i==201)Choose(w,0);
          lens.Freeze();
          lens.Step(1.0/60);
          lens.InvalidateVisual();w.UpdateLayout();Flush();
          if(Math.Abs(lens.Center-last)>.15)moving++;
          if(lens.Center<36 || lens.Center>295 || Double.IsNaN(lens.Center) || Math.Abs(lens.Center-last)>82)errors++;
          last=lens.Center;
          if(all || i==0 || i==33 || i==57 || i==60 || i==77)Film.Save(Film.Snap(),label+"-"+i.ToString("000"));
       }
       Check(moving>4 && errors==0,"bounded selection motion, consecutive frame sampling");
       Check(!lens.Listening,"deterministic film completed");
       if(all)Check(w.TabIndexNow==0 && Math.Abs(lens.Center-LiquidTabs.First)<.15,"rapid reversal settles");
    }
    static void Performance(DeskWindow w){
       var lens=w.lens;
       lens.Animate(true);
       long[] times=new long[300];int count=0;
       double sum=0;
       for(int i=-25;i<times.Length;i++){
           var p=new Point(165+153*Math.Cos(i*.035),18+13*Math.Sin(i*.082));lens.Track(p);
           if(i%40==0)lens.Select((i/40)%4);
           lens.Freeze();
           long when=Stopwatch.GetTimestamp();lens.Step(1.0/60);lens.RenderPlate(2);
           long span=Stopwatch.GetTimestamp()-when;
           if(i>=0){times[i]=span;sum+=span;count++;}
       }
       Array.Sort(times);
       double f=1000.0/Stopwatch.Frequency;
       Console.WriteLine("Liquid draw 2x {0} pixels, {1} frames, mean {2:F3} ms, p50 {3:F3} ms, p95 {4:F3} ms, p99 {5:F3} ms",lens.PixelCount,count,sum*f/count,times[150]*f,times[285]*f,times[297]*f);
       Check(lens.PixelCount==330*38*4,"only the segmented rail has a drawing buffer");
       lens.Select(0);lens.Depart();Run(820);
       Check(!lens.Listening,"detaches from composition after motion");
       int before=lens.Painted;Run(350);
       Check(lens.Painted==before,"no redraws after settling");
       lens.Press(new Point(46,18));lens.Track(new Point(253,17));Check(lens.Release(new Point(358,16))<0,"outside drag cancels");
       lens.Animate(false);lens.Select(3);lens.Track(new Point(65,18));Run(60);
       Check(Math.Abs(lens.Center-286.5)<.1&&!lens.Listening,"energy-saving static mode");
       lens.Animate(true);lens.Select(1);lens.Track(new Point(200,13));Run(25);w.Hide();Run(30);
       Check(!lens.Listening,"hidden window releases composition hook");
    }
    [STAThread]static int Main(string[] args){
      try{
       Win.Init();Directory.CreateDirectory("QA/Liquid");
       Console.WriteLine("WPF rendering tier "+(RenderCapability.Tier>>16)+", client animations "+SystemParameters.ClientAreaAnimation);
       foreach(bool dark in new[]{true,false}){
          var w=new DeskWindow(DeskSamples.Build(),dark,true,true,DeskSamples.Art(),n=>{},()=>{},s=>true,()=>"");
          var virtualArea=System.Windows.Forms.SystemInformation.VirtualScreen;
          var area=new RectI(virtualArea.Left-5200,virtualArea.Top-2400,3840,2064);
          try{
            w.Display(area,new Pnt(area.Left+750,area.Bottom-90),2,148,0);
            w.UpdateLayout();Flush();
            Check(w.IsVisible && w.Left<0,"offscreen workspace, synthetic data");
            Scene(w,dark,args.Length>0 && args[0]=="film");
            Performance(w);
          } finally {w.Close();}
       }
       Console.WriteLine("Checks="+tests+" failures=0");return 0;
      }catch(Exception e){Console.WriteLine(e);return 1;}
    }
 }
}