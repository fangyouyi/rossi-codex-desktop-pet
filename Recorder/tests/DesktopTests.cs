using System;
using System.IO;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;

namespace Rossi.Recording
{
    internal static partial class Tests
    {
        static void DesktopTests(string which,ref bool ran)
        {
            if(which!="host" && which!="keys" && which!="livehost" && which!="liveclips") return;
            ran=true;
            var c=new Config{SystemAudio=false,Theme=2,Folder=Output,Delay=3};
            var path=Path.Combine(Output,"录屏测试.json");
            using(var saveGate=new System.Threading.ManualResetEvent(which!="liveclips"))
            using(var host=new DesktopRecorder(c,path,true,folder=>{
                if(System.Threading.Thread.CurrentThread.Name=="Rossi highlight" && !saveGate.WaitOne(8000)) return 0;
                return Disk.Free(folder);
            })) {
                host.ShowPanel();
                var view=host.View;
                if(which=="keys"){
                    var handle=new WindowInteropHelper(view).Handle;
                    using(var a=new Shortcuts(handle,pause=>{}))
                    using(var b=new Shortcuts(handle,pause=>{})) {
                        Check(a.Set(false,0x7007a),"register Ctrl Alt Shift F11");
                        Check(!b.Set(true,0x7007a),"busy key detected");
                        Check(a.Set(false,0) && b.Set(true,0x7007a),"release owned key only");
                        Check(b.Set(true,0) && a.SetKey(2,0x7007a) && !b.Set(false,0x7007a),"optional save key owns its binding");
                        Check(a.SetKey(2,0) && b.Set(false,0x7007a),"ending replay releases extra binding");
                    }
                    Check(Indicator.Exclude(handle),"window excluded from display capture");
                    using(var hud=new Indicator()) {
                        Check(Indicator.Exclude(hud.Handle),"click-through status indicator excluded");
                    }
                    return;
                }
                Check(view.IsVisible && !host.Active,"home shown idle");
                Click(view,"profileVideo");
                Check(!Config.Read(path).Game,"settings saved by controls");
                // All operations here use only the synthetic scene or cancel
                // during the countdown. No test can start desktop capture.
                using(var scene=new TestScene(960,540)) {
                    scene.Advance();
                    view.SetTarget(Target.ForWindow(scene.Handle));
                    if(which=="liveclips") {
                        c.Delay=0;
                        Check(!view.SourceTarget.Display && !c.Sound,"no real source in replay panel test");
                        Click(view,"replay");Click(view,"arm");
                        var run=host.Session;
                        Check(run!=null && run.Replaying && !view.IsVisible,"hidden armed game mode");
                        long end=FrameTimer.Now+VideoPlan.Second*14;
                        bool clicked=false,closing=false,paused=false,unpaused=false;
                        while(host.Active && FrameTimer.Now<end) {
                            scene.Advance();
                            PumpHost();
                            if(!host.Active) break;
                            if(run.Elapsed>VideoPlan.Second && !paused) {
                                host.ShowPanel();Click(view,"pause");paused=true;
                            } else if(paused && !unpaused && run.Status==Stage.Paused) {
                                host.ShowPanel();Click(view,"pause");unpaused=true;
                            } else if(unpaused && !clicked && run.Elapsed>=VideoPlan.Second*2) {
                                host.ShowPanel();Click(view,"clip");clicked=true;
                                Click(view,"hide");view.Request(UiCommand.Clip);
                                Check(!view.IsVisible && host.Feedback!=null && host.Feedback.Contains("请稍后再按"),
                                    "busy save gives game feedback even when the panel is hidden");
                                saveGate.Set();host.ShowPanel();
                            } else if(clicked && !closing && run.LastClip!=null) {
                                Click(view,"end");closing=true;
                            }
                            System.Threading.Thread.Sleep(40);
                        }
                        Check(!host.Active && closing && run.Status==Stage.Saved && File.Exists(view.ActiveFile),"save and leave replay without restarting");
                        Click(view,"again");
                        Check(view.Elements.ContainsKey("begin"),"ready for normal recording");
                        Console.WriteLine("PASS full replay panel with pause, save, stop, return");
                        return;
                    }
                    if(which=="livehost") {
                        Check(!view.SourceTarget.Display && !c.Sound,"test only captures synthetic silent window");
                        c.Delay=0;
                        Click(view,"begin");
                        Check(!view.IsVisible && host.Active,"recording hides the control panel");
                        var deadline=FrameTimer.Now+VideoPlan.Second*12;
                        bool paused=false,resumed=false,stopping=false;
                        while(host.Active && FrameTimer.Now<deadline) {
                            scene.Advance();
                            view.Dispatcher.Invoke(DispatcherPriority.ApplicationIdle,new Action(()=>{}));
                            if(!host.Active) break;
                            if(!view.IsVisible) host.ShowPanel();
                            FrameworkElement b;
                            if(view.Elements.TryGetValue("pause",out b)) {
                                var name=System.Windows.Automation.AutomationProperties.GetName(b);
                                if(!paused && name=="暂停") { Click(view,"pause");paused=true; }
                                else if(paused && !resumed && name=="继续录制") { Click(view,"pause");resumed=true; }
                                else if(resumed && !stopping && name=="暂停") { Click(view,"end");stopping=true; }
                            }
                            System.Threading.Thread.Sleep(80);
                        }
                        Check(!host.Active && paused && resumed && stopping,"live panel start pause resume and stop");
                        Check(view.Elements.ContainsKey("watch") && File.Exists(view.ActiveFile) &&
                            new FileInfo(view.ActiveFile).Length>1024,"replay is available");
                        Click(view,"again");Click(view,"recent");
                        Check(view.Elements.ContainsKey("clip0"),"finished clip shown in user history");
                        Click(view,"back");Click(view,"hide");
                        Console.WriteLine("PASS live synthetic session from UI to playable file");
                        return;
                    }
                    Click(view,"window");
                    host.Toggle();
                    Check(!host.Active && view.IsVisible && view.Elements.ContainsKey("filter"),
                        "tray and shortcut cannot start a previous source during window selection");
                    Click(view,"back");
                    Click(view,"replay");
                    host.Toggle();
                    Check(!host.Active && view.IsVisible && view.Elements.ContainsKey("arm"),
                        "replay setup must never start a full recording with its stop key");
                    Click(view,"back");
                    Click(view,"begin");
                    Check(!view.IsVisible && host.Active,"record command leaves game focus alone");
                    host.Toggle();
                    var start=FrameTimer.Now;
                    while(host.Active && FrameTimer.Now-start<2*VideoPlan.Second) {
                        view.Dispatcher.Invoke(DispatcherPriority.ApplicationIdle,new Action(()=>{}));
                        System.Threading.Thread.Sleep(10);
                    }
                    Check(!host.Active && Directory.GetFiles(Output,"*.mp4").Length==0,"cancelled start");
                    host.ShowPanel();
                    Check(view.IsVisible,"restore panel");
                    Click(view,"hide");
                }
                host.ShowPanel();
                Check(!view.SourceTarget.Display && !view.SourceTarget.Valid,"a closed window must never change into full desktop capture");
                host.Toggle();
                Check(!host.Active && view.IsVisible,"unavailable source cannot begin recording");
            }
            using(var host=new DesktopRecorder(Config.Read(path),path,true)) {
                host.ShowPanel();
                Check(!host.View.SourceTarget.Display && !host.View.SourceTarget.Valid,"window selection must be confirmed again after relaunch");
                Check(!File.ReadAllText(path).Contains("synthetic test"),"never store private window titles");
                var display=Target.Displays()[0];
                host.View.SetTarget(display.Cropped(new System.Drawing.Rectangle(100,80,400,200)));
            }
            using(var host=new DesktopRecorder(Config.Read(path),path,true)) {
                host.ShowPanel();
                Check(!host.View.SourceTarget.Valid,"never switch a saved region to full screen");
                host.View.SetTarget(Target.Displays()[0]);
                Check(host.View.SourceTarget.Valid,"explicit full screen selection");
            }
            Console.WriteLine("PASS host, tray routing and isolated settings");
        }
    }
}
