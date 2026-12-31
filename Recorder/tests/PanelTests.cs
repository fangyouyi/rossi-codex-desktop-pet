using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using System.Windows.Automation;
using Forms=System.Windows.Forms;

namespace Rossi.Recording
{
    internal static partial class Tests
    {
        static void Render(RecordWindow view,string name)
        {
            view.UpdateLayout();
            view.Dispatcher.Invoke(DispatcherPriority.ApplicationIdle,new Action(()=>{}));
            var root=view.VisualRoot;
            int w=(int)root.ActualWidth,h=(int)root.ActualHeight;
            Check(w>100 && h>100,"layout visible");
            var display=new DrawingVisual();
            using(var g=display.RenderOpen()) {
                var rect=new Rect(0,0,w,h);
                g.DrawRectangle(new LinearGradientBrush(Color.FromRgb(211,221,228),Color.FromRgb(188,157,133),65),null,rect);
                g.DrawRectangle(new VisualBrush(root),null,rect);
            }
            var bmp=new RenderTargetBitmap(w*2,h*2,192,192,PixelFormats.Pbgra32);
            bmp.Render(display);
            var encoder=new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bmp));
            using(var f=File.Create(Path.Combine(Output,name+".png"))) encoder.Save(f);
        }
        static void Click(RecordWindow view,string key)
        {
            view.UpdateLayout();
            var b=view.Elements[key] as Button;
            Check(b!=null && b.IsEnabled && b.IsVisible && b.ActualHeight>0,key+" is clickable");
            var center=b.TranslatePoint(new Point(b.ActualWidth/2,b.ActualHeight/2),view);
            Check(center.X>=0 && center.X<view.ActualWidth && center.Y>=0 && center.Y<view.ActualHeight,key+" in bounds");
            var node=view.InputHitTest(center) as DependencyObject;
            while(node!=null && node!=b) node=VisualTreeHelper.GetParent(node);
            Check(node==b,key+" not covered");
            b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        }
        static partial void RunPanel(string which,ref bool ran)
        {
            if(which=="glass") {
                ran=true;
                System.Windows.Media.RenderOptions.ProcessRenderMode=System.Windows.Interop.RenderMode.SoftwareOnly;
                var config=new Config{Theme=1,Folder=Path.Combine(Path.GetPathRoot(Output),"视频","洛茜录屏")};
                var panel=new RecordWindow(config,false){ShowActivated=false,ShowInTaskbar=false};
                try {
                    var desktop=Forms.SystemInformation.VirtualScreen;
                    var handle=new System.Windows.Interop.WindowInteropHelper(panel).EnsureHandle();
                    var x=desktop.Left-2800;var y=desktop.Top-2400;
                    Win.SetWindowPos(handle,IntPtr.Zero,x,y,1000,1240,0x14);
                    panel.Show();
                    PumpHost();
                    Win.Bounds rect;Win.GetWindowRect(handle,out rect);
                    Check(!desktop.IntersectsWith(System.Drawing.Rectangle.FromLTRB(rect.left,rect.top,rect.right,rect.bottom)),"real materials, offscreen window");
                    Console.WriteLine("DWM transient window backdrop accepted: "+panel.Frosted);
                    Check(panel.Frosted,"DWM glass in the interactive session");
                    Check(Indicator.Exclude(handle),"panel affinity with backdrop");
                    Action<string> preview=name=>{
                        PumpHost();System.Threading.Thread.Sleep(270);PumpHost();
                        Render(panel,name);
                    };
                    preview("game");
                    Click(panel,"replay");preview("replay");
                    Click(panel,"back");Click(panel,"profileVideo");preview("film");
                    Click(panel,"settings");preview("mist-settings");
                    Click(panel,"theme2");Click(panel,"back");preview("night");
                    Click(panel,"codec");Click(panel,"pick1");preview("compact");
                    Click(panel,"fps");preview("rates");
                    Click(panel,"pick60");Click(panel,"settings");preview("dark-settings");
                    Check(panel.Frosted,"dark switch retains backdrop");
                    Console.WriteLine("PASS live light and dark DWM visuals");
                } finally {panel.Close();}
                return;
            }
            if(which=="unit") {
                Check(Shortcuts.Valid(0x30052) && Shortcuts.Valid(0x30050),"two global hotkeys");
                Check(!Shortcuts.Valid((int)Forms.Keys.S) && !Shortcuts.Valid((int)(Forms.Keys.Control|Forms.Keys.C)),"avoid ordinary keystrokes");
                Check(!Shortcuts.Valid(0x30053),"leave screenshot hotkey alone");
                Check(Shortcuts.Name(0x30052)=="Ctrl + Alt + R","shortcut label");
                var crop=RegionPicker.Pixels(new Point(230,120),new Point(-4,23),new Size(1920,1080),new System.Drawing.Size(3840,2160));
                Check(crop==new System.Drawing.Rectangle(0,46,460,194),"reverse drag clamps in physical coordinates");
                return;
            }
            if(which!="ui") return;
            ran=true;
            var c=new Config {Folder=Path.Combine(Output,"洛茜录屏"),Theme=1};
            var view=new RecordWindow(c,true);
            var last=UiCommand.None;
            view.Command+=whichCommand=>last=whichCommand;
            try {
                view.Open();
                Render(view,"home");
                Click(view,"replay");Render(view,"replay");
                Click(view,"keep0");Check(c.ReplaySeconds==15,"short replay window");
                Click(view,"keep2");Check(c.ReplaySeconds==60,"one minute replay window");
                Click(view,"keep1");Click(view,"clipKey");Click(view,"pickNone");
                Check(c.ReplayKey==0,"optional save key");
                Click(view,"clipKey");Click(view,"pickDefault");
                Check(c.ReplayKey==0x30047,"restore Ctrl Alt G");
                Click(view,"arm");Check(last==UiCommand.Arm,"only explicit start enables replay");
                var buffer=new Notice {State=Stage.Recording,Replaying=true,Elapsed=895000000,Buffered=305000000,
                    Bytes=47488723,Plan=c.Plan(view.SourceTarget.Size),Written=5369};
                view.DisplayStatus(buffer);Render(view,"armed");
                Click(view,"clip");Check(last==UiCommand.Clip,"save last segment");
                Click(view,"end");Check(last==UiCommand.Toggle,"stop rolling buffer");
                view.DisplayStatus(null);
                Click(view,"profileVideo");Check(!c.Game && !c.Cursor,"film shortcut");
                Click(view,"codec");Click(view,"pick2");
                Check(c.Software && !c.Hevc,"manual H.264 software mode");
                Click(view,"codec");Click(view,"pick0");
                Check(!c.Software && !c.Hevc,"restore automatic H.264 mode");
                Click(view,"codec");Click(view,"pick1");
                Check(c.Hevc,"long recording preset may use HEVC");
                Render(view,"hevc");
                Click(view,"fps");Render(view,"fps");
                Click(view,"pick24");Check(c.Fps==24,"film rate");
                Click(view,"quality");Click(view,"pick0");Check(c.Quality==0,"video quality");
                Click(view,"resolution");Click(view,"pick720");Check(c.Height==720,"output size");
                Click(view,"profileGame");Check(c.Game && c.Fps==60 && c.Cursor && !c.Hevc,"switch back to game profile");
                Click(view,"system");Click(view,"microphone");Click(view,"cursor");
                Check(!c.SystemAudio && c.Microphone && !c.Cursor,"independent inputs");
                Click(view,"folder");Check(last==UiCommand.Folder,"choose movie folder");
                Click(view,"region");Check(last==UiCommand.Region,"choose crop");
                Click(view,"delay");Click(view,"pick3");Check(c.Delay==3,"countdown");
                Click(view,"limit");Click(view,"pick60");Check(c.LimitMinutes==60,"stop timer");
                Click(view,"quality");Click(view,"pickCustom");
                ((TextBox)view.Elements["pickValue"]).Text="32";Click(view,"pickOK");
                Check(c.Bitrate==32,"bitrate override");
                Click(view,"settings");Render(view,"settings");
                Click(view,"launch");Check(last==UiCommand.Launch,"open startup and updates");
                Check(!c.KeepAwake,"retains system sleep policy unless opted in");
                Click(view,"awake");Check(c.KeepAwake,"temporary awake option");
                Click(view,"awake");Check(!c.KeepAwake,"disable the temporary awake option");
                Click(view,"recordKey");Click(view,"pickNone");Check(c.ToggleKey==0,"disconnect shortcut");
                Click(view,"recordKey");Click(view,"pickDefault");Check(c.ToggleKey==0x30052,"restore shortcut");
                Click(view,"theme2");Click(view,"back");
                Render(view,"ink");
                Click(view,"begin");Check(last==UiCommand.Toggle,"record action");
                var state=new Notice {State=Stage.Recording,Elapsed=38270000000L,Bytes=87223456,Written=229620,
                    Encoder="NVIDIA H.264 Encoder MFT",Plan=c.Plan(new System.Drawing.Size(3840,2160))};
                view.DisplayStatus(state);Render(view,"recording");
                Click(view,"pause");Check(last==UiCommand.Pause,"pause callback");
                state.State=Stage.Paused;view.DisplayStatus(state);
                Click(view,"end");Check(last==UiCommand.Toggle,"stop callback");
                state.State=Stage.Saved;state.File=Path.Combine(Output,"洛茜 2026-12-30 18-20-08.mp4");
                view.DisplayStatus(state);Render(view,"saved");
                Click(view,"again");Click(view,"recent");Render(view,"recent");
                Click(view,"back");Click(view,"hide");Check(last==UiCommand.Hide,"minimize to tray");
                using(var scene=new TestScene(960,540)) {
                    scene.Advance();view.SetTarget(Target.ForWindow(scene.Handle));
                    Click(view,"appSound");Click(view,"pick1");
                    Check(c.SystemAudio && c.WindowAudio,"record only the window application");
                    Render(view,"app-sound");
                    Click(view,"appSound");Click(view,"pick2");
                    Check(c.SystemAudio && !c.WindowAudio,"choose all playback");
                    Click(view,"appSound");Click(view,"pick0");
                    Check(!c.SystemAudio,"omit window sound");
                }
                view.Hide();
                view.SetTarget(Target.Displays()[0]);
                view.ToggleBusy=true;
                float scale=Win.Dpi(new System.Windows.Interop.WindowInteropHelper(view).Handle);
                var small=new System.Drawing.Rectangle(Forms.SystemInformation.VirtualScreen.Left-2800,-1600,(int)(640*scale),(int)(400*scale));
                view.Open(small);
                Check(view.ActualHeight<RecordWindow.H,"small work area scales down the controls");
                Click(view,"fps");Click(view,"pick60");Click(view,"codec");Click(view,"pick0");
                Click(view,"busyKey");Click(view,"back");
                Click(view,"begin");Check(last==UiCommand.Toggle,"record action on small screen");
                Console.WriteLine("PASS appearance, hit targets, action routing, independent presets");
            } finally {view.Close();}
        }
    }
}
