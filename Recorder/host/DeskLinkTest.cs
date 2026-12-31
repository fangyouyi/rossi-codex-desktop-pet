using System;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Rectangle=System.Drawing.Rectangle;

namespace Rossi
{
    internal static class DeskLinkTest
    {
        static void Assert(bool value,string message)
        {
            if(!value) throw new InvalidOperationException(message);
        }
        static void Flush(DeskWindow w)
        {
            w.UpdateLayout();
            w.Dispatcher.Invoke(DispatcherPriority.ApplicationIdle,new Action(()=>{}));
            w.UpdateLayout();
        }
        static Button Visible(DeskWindow w,string id)
        {
            var b=(Button)w.Elements[id];
            Assert(b.IsVisible && b.ActualWidth>20 && b.IsEnabled,"usable "+id);
            var p=b.TranslatePoint(new Point(b.ActualWidth/2,b.ActualHeight/2),w);
            DependencyObject node=w.InputHitTest(p) as DependencyObject;
            while(node!=null && node!=b) node=VisualTreeHelper.GetParent(node);
            Assert(node==b,"uncovered "+id);
            return b;
        }
        [STAThread]
        static int Main(string[] args)
        {
            try {
                Win.Init();
                bool installed=args[0]=="present";
                Directory.SetCurrentDirectory(AppDomain.CurrentDomain.BaseDirectory);
                Directory.CreateDirectory("QA");
                var lib=DeskSamples.Build();
                foreach(int width in new[]{620,764}) {
                    lib.Options.Width=width;
                    var w=new DeskWindow(lib,width==620,true,true,DeskSamples.Art(),n=>{},()=>{},s=>true,()=>"");
                    try {
                        var v=System.Windows.Forms.SystemInformation.VirtualScreen;
                        var area=new Rectangle(v.Left-5200,v.Top-2400,3840,2064);
                        w.Display(area,new System.Drawing.Point(area.Left+750,area.Bottom-90),2,148,0);
                        Flush(w);
                        if(installed) DeskSamples.Shot(w,"host-"+width,1.5);
                        for(int i=0;i<4;i++) {
                            Visible(w,"tab"+i).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                            Flush(w);
                            Assert(w.TabIndexNow==i,"tab "+i);
                            foreach(var k in new[]{"prefs","pin","close"}) Visible(w,k);
                            Assert(w.Elements.ContainsKey("recorder")==installed,"optional command matches exe presence");
                            if(installed) {
                                var b=Visible(w,"recorder");
                                Assert(AutomationProperties.GetName(b).Contains("录屏"),"readable recorder name");
                                b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                                Assert(w.IsVisible && w.TabIndexNow==i,"no accidental close or navigation");
                            }
                        }
                    } finally {w.Close();}
                }
                Console.WriteLine("PASS optional recorder link "+args[0]+" on all desk tabs, widths 620 and 764");
                return 0;
            } catch(Exception e) {Console.Error.WriteLine(e);return 1;}
        }
    }
}
