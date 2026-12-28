using System;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using System.Collections.Generic;
using D=System.Drawing;
using DI=System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace Rossi {
    internal sealed partial class DeskWindow {
        internal void FixtureEffects(bool enabled){if(fixture)animations=enabled;}
    }
    internal static class ButtonTest {
        const string PathQA="QA/Buttons/";
        static int checks;
        static void Check(bool ok,string name) {
            checks++;if(!ok)throw new Exception("FAIL "+name);
            Console.WriteLine("PASS "+name);
        }
        static void Flush(int ms=0) {
            var frame=new DispatcherFrame();
            if(ms==0)Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,new Action(()=>frame.Continue=false));
            else {
                var t=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(ms)};
                t.Tick+=(o,e)=>{t.Stop();frame.Continue=false;};t.Start();
            }
            Dispatcher.PushFrame(frame);
        }
        static void Click(DeskSurface w,string name) {
            var b=(Button)w.Elements[name];
            var p=b.TranslatePoint(new Point(b.ActualWidth/2,b.ActualHeight/2),w);
            var v=(DependencyObject)w.InputHitTest(p);
            while(v!=null && v!=b && v is Visual)v=VisualTreeHelper.GetParent(v);
            if(v!=b || !b.IsEnabled || String.IsNullOrWhiteSpace(AutomationProperties.GetName(b)))throw new Exception("button unreachable "+name);
            b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));w.UpdateLayout();Flush();
        }
        static ButtonGlass Find(DeskSurface w,string key){
            var b=(Button)w.Elements[key];
            return (ButtonGlass)b.Content;
        }
        static T Child<T>(DependencyObject parent,Func<T,bool> test) where T:DependencyObject{
            int count=VisualTreeHelper.GetChildrenCount(parent);
            for(int i=0;i<count;i++){
                var c=VisualTreeHelper.GetChild(parent,i);var q=c as T;
                if(q!=null && test(q))return q;
                q=Child<T>(c,test);if(q!=null)return q;
            }
            return null;
        }
        static void Save(BitmapSource src,string path){
            var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(src));
            using(var output=File.Create(PathQA+path+".png"))png.Save(output);
        }
        static void Tiles(){
            int total=0,errors=0;
            foreach(bool night in new[]{false,true})foreach(double dpi in new[]{.9,1,1.25,1.5,1.75,2,2.5,3,4}){
                foreach(var kind in new[]{LensKind.Soft,LensKind.Selected,LensKind.Primary,LensKind.Rail,LensKind.Card}){
                    var key=new LensKey(kind==LensKind.Card?240:83,kind==LensKind.Card?90:32,16,dpi,night,kind);
                    int[] data=LensOptics.Bake(key);
                    if(data[0]!=0 || data[data.Length-1]!=0 || data[key.H/2*key.W+key.W/2]==0)errors++;
                    foreach(int px in data){
                        int a=(int)((uint)px>>24),r=(px>>16)&255,g=(px>>8)&255,b=px&255;
                        if(a<r || r<g || g<b)errors++;
                    }
                    total++;
                }
            }
            Check(errors==0,total+" neutral premultiplied tiles. Clear corners and readable centers from 90% to 400%");
        }
        static void Workspace(bool dark,DeskStore book,D.Rectangle area,ImageSource art) {
            var w=new DeskWindow(book,dark,true,true,art,n=>{},()=>{},s=>true,()=>"");
            string tag=dark?"ink":"mist";
            try{
                w.Display(area,new D.Point(area.Left+760,area.Bottom-80),2,152,0);w.UpdateLayout();Flush();
                Check(w.IsVisible && w.Left<0 && !w.Effects,"offscreen fixture starts in economy mode");
                var launch=Find(w,"newWeb");var create=Find(w,"create");
                Check(Find(w,"all").Kind==LensKind.Selected && launch.Kind==LensKind.Soft &&
                    create.Kind==LensKind.Primary && Find(w,"prefs").Kind==LensKind.Quiet && Find(w,"prompt0").Kind==LensKind.Card,
                    "shared glass hierarchy across filters, launch, actions, icons, prompt cards");
                var row=launch.Child as FrameworkElement;
                Check(row!=null && row.DesiredSize.Width<launch.ActualWidth-3,"ChatGPT label fits narrow sidebar");
                launch.Track(new Point(19,8));launch.Press(true);
                Check(!launch.Listening && launch.Pressure==1 && launch.Intensity==1,"eco press snaps without a rendering listener");
                launch.Depart();launch.Press(false);
                Check(!launch.Listening && launch.Pressure==0 && launch.Intensity==0,"eco release resets immediately");
                w.FixtureEffects(true);
                create.Track(new Point(13,10));create.Press(true);
                bool started=create.Listening;double prev=0,peak=0;int transitions=0;
                for(int i=0;i<57;i++){
                    if(i==8)create.Press(false);
                    if(i<14)create.Track(new Point(12+3*i,8+5*Math.Sin(.2*i)));
                    if(i==16)create.Depart();
                    create.Step(1.0/60);
                    if(Math.Abs(prev-create.Pressure)>.001)transitions++;
                    peak=Math.Max(peak,create.Pressure);prev=create.Pressure;
                }
                Check(started && peak>.9 && peak<1.08 && transitions>8 && !create.Listening && create.Intensity==0 && create.Pressure==0,
                    "continuous press, move, release and detach");
                create.Track(new Point(19,7));Flush(520);
                Check(!create.Listening && create.Intensity>.999,"stationary hover is not redrawn");
                create.Depart();Flush(475);
                Check(!create.Listening && create.Intensity==0,"leave stops WPF composition");
                Click(w,"pin");Check(Find(w,"pin").Kind==LensKind.Selected,"pin state and tint update together");
                Click(w,"pin");Check(Find(w,"pin").Kind==LensKind.Quiet,"unpin returns to quiet");
                create.Press(true);Click(w,"tab1");
                Check(!create.Listening && create.Pressure==0,"unload cancels animation");
                Check(Find(w,"card-0").Kind==LensKind.Inset && Find(w,"card-pin0").Kind==LensKind.Selected,"notes use a single outer rim");
                Click(w,"tab2");string stamp=DeskBook.DateKey(DateTime.Today);
                Check(Find(w,"day-"+stamp).Kind==LensKind.Selected,"selected calendar date");
                Click(w,"tab3");Click(w,"create");
                var pick=Child<ButtonGlass>(w.VisualRoot,l=>l.Kind==LensKind.Selected && l.Position==1);
                Check(pick!=null,"daily default on one continuous surface");
                Click(w,"once");bool bridge=false;
                for(int i=0;i<50;i++){
                    if(i==5)Click(w,"daily");
                    if(i==10)Click(w,"once");
                    pick.Step(1.0/60);
                    if(pick.Position>.03 && pick.Position<.97)bridge=true;
                }
                Check(bridge && pick.Position==0 && !pick.Listening,"one-off/daily reversal settles with no listener");
                Click(w,"daily");pick.Step(2);
                Check(pick.Position==1 && !pick.Listening,"repeat control returns to daily");
                var save=Find(w,"save");save.Press(true);w.Hide();Flush();
                Check(!save.Listening && !pick.Listening,"hidden workspace retains no button listeners");
                Check(ButtonGlass.Pixels<=1280*1024 && ButtonGlass.Cached<=64,"WPF cache bounded");
                Console.WriteLine("Theme={0} shared WPF tiles={1} tile bytes={2}",tag,ButtonGlass.Cached,ButtonGlass.Pixels*4);
            }finally{w.Close();}
        }
        static void Today(bool dark,DeskStore book,D.Rectangle area,Painter artist){
            string tag=dark?"ink":"mist";
            var state=new DeskBridge.Config{Dpi=2,Area=area,Foot=new D.Point(area.Left+750,area.Bottom-90),Black=dark,Economy=true};
            DeskAction callback=DeskAction.Error;
            int focus=0;
            var widget=new TodayPane(book.Options,state,true,(n,plan)=>{callback=n;if(plan!=null)focus=plan.Focus;},(add,id)=>{},(id,day)=>{},()=>{});
            try{
                widget.Update(book.Snapshot,state);widget.UpdateLayout();Flush();
                Check(Find(widget,"focus").Kind==LensKind.Inset && Find(widget,"prompts").Kind==LensKind.Primary && Find(widget,"newWeb").Kind==LensKind.Soft,"today actions and single-rim timer");
                Click(widget,"durations");
                Check(Find(widget,"set25").Kind==LensKind.Selected && Find(widget,"set45").Kind==LensKind.Inset,"default timer highlight");
                Click(widget,"set45");Check(callback==DeskAction.StartFocus && focus==45,"timer one-click works through the new material");
                DeskSamples.Shot(widget,"Buttons/"+tag+"-timer",2);
                Click(widget,"durations");
                using(var sprite=new Pixels(new D.Size(Painter.W*2,Painter.H*2))){
                    artist.Render(sprite,new Scene{Pose=Pose.Wait,Time=.65,Now=.65,Direction=5},2);sprite.G.Flush();
                    var source=new BitmapImage();
                    using(var ms=new MemoryStream()){
                        sprite.Image.Save(ms,DI.ImageFormat.Png);ms.Position=0;
                        source.BeginInit();source.CacheOption=BitmapCacheOption.OnLoad;source.StreamSource=ms;source.EndInit();source.Freeze();
                    }
                    var visual=new DrawingVisual();
                    double h=widget.Height,w=widget.Width,dx=Painter.W+2,dy=Math.Max(0,(Painter.H-h)/2);
                    using(var c=visual.RenderOpen()){
                        c.DrawImage(source,new Rect(0,Math.Max(0,(h-Painter.H)/2),Painter.W,Painter.H));
                        var dest=new Rect(dx,dy,w,h);
                        c.PushClip(new RectangleGeometry(dest,11,11));
                        c.DrawRectangle(new VisualBrush(widget.VisualRoot){Stretch=Stretch.Fill},null,dest);
                        c.Pop();
                    }
                    var q=new RenderTargetBitmap((int)((dx+w)*2),(int)(Math.Max(h,Painter.H)*2),192,192,PixelFormats.Pbgra32);
                    q.Render(visual);Save(q,tag+"-pair");
                }
            }finally{widget.Close();}
        }
        static void CustomTimer(bool dark,D.Rectangle area){
            var state=new DeskBridge.Config{Dpi=2,Area=area,Foot=new D.Point(area.Left+750,area.Bottom-90),Black=dark,Economy=true,Plan=new TimerPlan(5,17,31,6)};
            int commands=0;
            TimerPlan saved=null;
            DeskAction action=DeskAction.Error;
            foreach(string target in new[]{"saveTimer","startFocus","startBreak","startLongBreak","closeTimer"}){
                var dialog=new TimerDialog(state,true,(a,plan)=>{action=a;saved=plan;commands++;});
                dialog.Display(state,null);dialog.UpdateLayout();Flush();
                var work=(TextBox)dialog.Elements["focusMinutes"];
                var pause=(TextBox)dialog.Elements["breakMinutes"];
                var longer=(TextBox)dialog.Elements["longBreakMinutes"];
                var every=(TextBox)dialog.Elements["longBreakEvery"];
                Check(work.Text=="5" && pause.Text=="17" && longer.Text=="31" && every.Text=="6" && !dialog.ShowActivated,"dialog shows all saved durations and interval");
                int n=commands;
                if(target=="saveTimer"){
                    work.Text="0";Click(dialog,target);
                    Check(commands==n && dialog.IsVisible,"invalid focus stays editable");
                    Click(dialog,"autoCycle");Click(dialog,"resetTimer");
                    Check(work.Text=="25" && pause.Text=="5" && longer.Text=="15" && every.Text=="4" &&
                        Find(dialog,"manualCycle").Kind==LensKind.Selected && commands==n,"reset draft only");
                    Click(dialog,"focusMinutesMore");Click(dialog,"breakMinutesLess");
                    Check(work.Text=="26" && pause.Text=="4","increment and decrement custom minutes");
                    work.Text="180";pause.Text="1";Click(dialog,"focusMinutesMore");Click(dialog,"breakMinutesLess");
                    Check(work.Text=="180" && pause.Text=="1","stepper respects the duration bounds");
                    pause.Text="181";Click(dialog,"startBreak");
                    Check(commands==n && dialog.IsVisible,"invalid break blocks start");
                    work.Text="52";pause.Text="8";longer.Text="1800";Click(dialog,"startLongBreak");
                    Check(commands==n && dialog.IsVisible,"pasted four digits do not silently truncate");
                    longer.Text="18";every.Text="13";Click(dialog,"autoCycle");Click(dialog,"saveTimer");
                    Check(commands==n && dialog.IsVisible,"invalid cycle size cannot be saved");
                    every.Text="12";Click(dialog,"longBreakEveryMore");
                    Check(every.Text=="12","cycle interval stepper bounded");
                    every.Text="4";((Button)dialog.Elements["startFocus"]).Focus();dialog.UpdateLayout();Flush();
                    Check(Find(dialog,"autoCycle").Kind==LensKind.Selected,"auto switch visible");
                    DeskSamples.Shot(dialog,"Buttons/"+(dark?"ink":"mist")+"-custom",2);
                }
                work.Text="１８０";pause.Text="1";
                Click(dialog,target);
                Check(!dialog.IsVisible && (target=="closeTimer"?commands==n:commands==n+1 && saved.Focus==180 && saved.Rest==1 &&
                    saved.Auto==(target=="saveTimer") && saved.Every==(saved.Auto?4:6) && saved.LongRest==(saved.Auto?18:31) &&
                    action==(target=="saveTimer"?DeskAction.SaveTimer:target=="startFocus"?DeskAction.StartFocus:target=="startLongBreak"?DeskAction.StartLongBreak:DeskAction.StartBreak)),"commit or cancel "+target);
            }
        }
        static void ControlStrip(bool night){
            string tag=night?"ink":"mist";
            var p=new Prefs{Dark=night};
            var inbox=new Inbox();
            using(var glass=new Glass(p,inbox,new ClockState(p)))
            using(var bmp=new D.Bitmap((Glass.ExpandedW+2*Glass.Pad)*2,(glass.FullHeight+2*Glass.Pad+4)*2,DI.PixelFormat.Format32bppPArgb))
            using(var g=D.Graphics.FromImage(bmp)){
                for(int i=0;i<9;i++)glass.Track(Glass.NewChat,Glass.NewChat,76,40,.016);
                Check(glass.Moving && glass.Hit(76,42,0)==Glass.NewChat && glass.Hit(214,42,0)==Glass.NewWeb,"island buttons match live hit regions");
                glass.Paint(g,Glass.ExpandedW,glass.FullHeight,1,2,0,Glass.NewChat,false,0);
                bmp.Save(PathQA+tag+"-island.png",DI.ImageFormat.Png);
                for(int i=0;i<60;i++)glass.Track(Glass.Nothing,Glass.Nothing,0,0,.016);
                Check(!glass.Moving,"island light detaches");
            }
        }
        static void Native(Painter artist){
            using(var bmp=new D.Bitmap(764,1100,DI.PixelFormat.Format32bppPArgb))
            using(var g=D.Graphics.FromImage(bmp)){
                var p=new Prefs{Dark=true};var inbox=new Inbox();
                var timer=new ClockState(p);
                using(var ui=new SettingsView(p,inbox,timer,artist)){
                    ui.SetTab(2,true);ui.Option=10;ui.Paint(g,2,false);
                    Check(ui.Hit(305,154)==Key.Play && ui.Hit(197,37)==Key.New && ui.Hit(277,37)==Key.NewWeb,"settings play and launch targets");
                    ui.Hot=Key.Stand30;ui.Track(193,340);ui.Down=Key.Stand30;ui.Advance(.016);
                    Check(ui.Moving,"pointer motion and pressure drive native redraw");
                    p.StandMinutes=30;ui.Down=Key.None;
                    g.Clear(D.Color.Transparent);ui.Paint(g,2,false);
                    for(int i=0;i<66;i++)ui.Advance(.016);
                    Check(!ui.Moving,"settings navigation and sub-segments settle");
                    p.BreakLength=180;timer.Begin(180);timer.PauseOrResume();
                    g.Clear(D.Color.Transparent);ui.Paint(g,2,false);
                    Check(ui.Hit(309,249)==Key.CustomTimer && ui.Hit(169,249)==Key.PauseTimer && ui.Hit(218,249)==Key.Stop,"paused settings targets do not overlap");
                    bmp.Save(PathQA+"settings-paused.png",DI.ImageFormat.Png);
                    timer.Apply(new TimerPlan(30,5,180,12,true));p.CompletedFocus=11;
                    timer.PauseOrResume();p.FocusUntil=WorkTracker.Now;timer.Check(p.FocusUntil);
                    Check(timer.Kind==TimerKind.LongBreak && timer.Text=="180:00","long break snapshot uses real current time");
                    g.Clear(D.Color.Transparent);ui.Paint(g,2,false);
                    Check(ui.Hit(305,294)==Key.SkipBreak && ui.Hit(72,294)!=Key.Focus25,"auto break uses an explicit skip control");
                    bmp.Save(PathQA+"settings-auto.png",DI.ImageFormat.Png);
                    timer.Cancel();
                    ui.Hot=Key.None;ui.Advance(2);p.Eco=true;ui.SetTab(0,false);ui.Advance(.016);
                    Check(!ui.Moving && ui.Indicator.Value==0,"energy-saving native press and tab snap");
                }
                using(var tile=new NativeLenses()){
                    long[] cost=new long[240];
                    for(int i=-25;i<cost.Length;i++){
                        float cx=24+(i+30)%101;
                        tile.Aim(cx,16);tile.Tick(1,0,0,1.0/60,false);
                        long t=Stopwatch.GetTimestamp();tile.Plate(g,true,LensKind.Soft,12,12,128,34,17,1);g.Flush();
                        if(i>=0)cost[i]=Stopwatch.GetTimestamp()-t;
                    }
                    Array.Sort(cost);Console.WriteLine("Native 128x34 single hover draw incl. flush, 240 frames, p50={0:F3} ms p95={1:F3} ms",
                        cost[120]*1000.0/Stopwatch.Frequency,cost[228]*1000.0/Stopwatch.Frequency);
                    for(int i=0;i<400;i++)tile.Plate(g,i%2==0,LensKind.Primary,8,8,46+i,32,16);
                    Check(tile.Pixels<=520000 && tile.Count<=64,"400 new widths stay within the native cache limit");
                }
            }
        }
        static void Act(SettingsView ui,Prefs p,int i){
            // 4 seconds of actual settings hit regions and pressure at 60 Hz.
            float x=0,y=0;bool down=false;
            if(i>=10 && i<60){x=266+1.33f*(i-10);y=151+(float)Math.Sin(i*.13)*6;down=i>=28 && i<36;}
            if(i>=60 && i<87){x=321-(i-60)*2.4f;y=190;down=i>=72 && i<79;}
            if(i>=92 && i<162){x=284-(i-92)*1.78f;y=343+(float)Math.Cos(i*.16)*5;down=i>=137 && i<145;}
            if(i==145)p.StandMinutes=30;
            if(i>=162 && i<206){x=175+(i-162)*2.1f;y=343;down=i>=185 && i<191;}
            if(i==191)p.StandMinutes=45;
            ui.Track(x,y);ui.Hot=ui.Hit(x,y);ui.Down=down?ui.Hot:Key.None;
            ui.Advance(1.0/60);
        }
        static void Film(Painter artist){
            Prefs light=new Prefs{Dark=false,StandMinutes=45},dark=new Prefs{Dark=true,StandMinutes=45};
            using(var a=new SettingsView(dark,new Inbox(),new ClockState(dark),artist))
            using(var b=new SettingsView(light,new Inbox(),new ClockState(light),artist))
            using(var frame=new D.Bitmap(1146,826,DI.PixelFormat.Format32bppPArgb))
            using(var g=D.Graphics.FromImage(frame)){
                a.Option=b.Option=10;a.SetTab(2,true);b.SetTab(2,true);
                for(int i=0;i<240;i++){
                    g.Clear(D.Color.Transparent);
                    Act(a,dark,i);Act(b,light,i);
                    a.Paint(g,1.5f,false);var old=g.Save();g.TranslateTransform(573,0);
                    b.Paint(g,1.5f,false);g.Restore(old);g.Flush();
                    frame.Save(PathQA+"press-"+i.ToString("000")+".png",DI.ImageFormat.Png);
                }
                Check(!a.Moving && !b.Moving,"settings film completes at rest");
            }
        }
        [STAThread]static int Main(string[] args){
            try{
                Win.Init();Directory.CreateDirectory(PathQA);Tiles();
                var screen=System.Windows.Forms.SystemInformation.VirtualScreen;
                var area=new D.Rectangle(screen.Left-5200,screen.Top-2400,3840,2064);
                var art=DeskSamples.Art();
                using(var painter=new Painter()){
                    Native(painter);
                    foreach(bool dark in new[]{true,false}){
                        var book=DeskSamples.Build();
                        Workspace(dark,book,area,art);
                        Today(dark,book,area,painter);
                        CustomTimer(dark,area);
                        ControlStrip(dark);
                    }
                    if(args.Length>0 && args[0]=="film")Film(painter);
                }
                Console.WriteLine("Button checks="+checks+" failures=0");return 0;
            }catch(Exception ex){Console.WriteLine(ex);return 1;}
        }
    }
}
