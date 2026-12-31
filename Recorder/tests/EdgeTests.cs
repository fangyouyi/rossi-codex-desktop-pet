using System;
using System.Drawing;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.IO;
using System.Windows.Forms;

namespace Rossi.Recording
{
    internal static partial class Tests
    {
        [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr handle,int cmd);
        static void Edges(string which,ref bool ran)
        {
            if(which=="crops" || which=="limits" || which=="limits265" || which=="cpulimits") {
                ran=true;
                using(var gpu=new Hardware())
                using(var image=new Pattern(gpu,new Size(3840,2160))) {
                    var rects=which=="crops"?
                        new[]{new Rectangle(1920,540,1280,720),new Rectangle(2847,803,927,697),new Rectangle(101,91,621,1001)}:
                        new[]{new Rectangle(0,0,64,64),new Rectangle(0,0,66,68),new Rectangle(0,0,128,96),
                        new Rectangle(0,0,128,128),new Rectangle(0,0,144,144),new Rectangle(0,0,156,96),
                        new Rectangle(0,0,160,64),new Rectangle(0,0,160,90),new Rectangle(0,0,160,128),
                        new Rectangle(0,0,160,160),new Rectangle(0,0,192,64),new Rectangle(0,0,96,192),
                        new Rectangle(0,0,192,108),new Rectangle(0,0,1080,1920),new Rectangle(0,0,3440,1440)};
                    int i=0,invalid=0;
                    foreach(var rect in rects) {
                        var cfg=new Config{Game=false,SystemAudio=false,Hevc=which=="limits265",Software=which=="cpulimits"};
                        var plan=cfg.Plan(rect.Size);
                        string path=Path.Combine(Output,which+(++i)+".mp4");
                        Console.WriteLine("Encode {0} -> {1} {2}",rect,plan.Resolution,path);
                        try {using(var file=new FileStream(path,FileMode.CreateNew,FileAccess.ReadWrite,FileShare.Read)) {
                            var movie=new Movie(file,plan);
                            using(var encoder=new VideoEncoder(gpu,plan,movie.Video)) {
                                for(int j=0;j<31;j++) encoder.Submit(image.Texture,rect,j);
                                encoder.Finish();movie.Finish(31);
                            }
                            Check(movie.Frames==31,"all region samples");
                        }} catch(COMException ex) {
                            Console.WriteLine("unsupported {0} {1}",plan.Resolution,ex.Message);++invalid;continue;
                        }
                        if(which=="crops") PlayTest(path,false);
                    }
                    Check(invalid==0,"all valid output sizes must encode");
                }
                return;
            }
            if(which=="monitorinit") {
                ran=true;
                var monitor=Target.Displays()[0];
                var rect=new Rectangle(101,119,642,370);
                using(var gpu=new Hardware())
                using(var source=new CaptureSource(gpu,monitor.Cropped(rect),false,60)) {
                    Check(source.Crop==rect && source.Texture==IntPtr.Zero && source.Timestamp==0,"monitor configured but never polled or started");
                }
                return;
            }
            if(which!="minimized" && which!="resize" && which!="recycle") return;
            ran=true;
            var cfg1=new Config {Folder=Output,Cursor=false};
            bool repeat=which=="recycle",minimize=which=="minimized";
            using(var scene=new TestScene(1280,720))
            using(var timer=new FrameTimer())
            using(var me=Process.GetCurrentProcess()) {
                long mem=0,handles=0,gpuMem=0;
                for(int i=0;i<(repeat?14:1);i++) {
                    scene.Advance();
                    var target=Target.ForWindow(scene.Handle);
                    long deadline=FrameTimer.Now+VideoPlan.Second*13;
                    int step=0;long pausedAt=0;
                    cfg1.Hevc=(i&1)==1;
                    bool replay=repeat && i%3==1;
                    using(var session=new RecorderSession(cfg1,target,(mic,gain)=>new TestFeed(),null,replay)) {
                        session.Start();
                        while(!session.Done && FrameTimer.Now<deadline) {
                            if(step!=1 || !minimize) scene.Advance();else Application.DoEvents();
                            if(minimize) {
                                if(step==0 && session.Elapsed>=VideoPlan.Second) {
                                    ShowWindow(scene.Handle,7);step=1;
                                    Check(target.Minimized,"fixture minimized without activation");
                                }
                                if(step==1 && session.Status==Stage.Paused) {
                                    if(pausedAt==0) pausedAt=FrameTimer.Now;
                                    if(FrameTimer.Now-pausedAt>=VideoPlan.Second/2) {
                                        ShowWindow(scene.Handle,4);Application.DoEvents();
                                        Check(!target.Minimized,"fixture restored without focus");
                                        session.Pause();step=2;
                                    }
                                }
                            } else if(!repeat) {
                                if(step==0 && session.Elapsed>=VideoPlan.Second){scene.Reshape(720,1080);step=1;}
                                if(step==1 && session.Elapsed>=VideoPlan.Second*2){scene.Reshape(1799,840);step=2;}
                                if(step==2 && session.Elapsed>=VideoPlan.Second*3){scene.Reshape(1280,720);step=3;}
                            }
                            if(session.Elapsed>=(repeat?VideoPlan.Second/3:minimize?VideoPlan.Second*2:VideoPlan.Second*4)) session.Stop();
                            timer.Wait(VideoPlan.Second/45);
                        }
                        Check(session.Join(4000),"device session ended");
                        Check(session.Status==(replay?Stage.Cancelled:Stage.Saved),"end "+which+" "+session.Status+" "+session.Hint);
                        if(!repeat) {
                            Check(step==(minimize?2:3),which+" transitions");
                            PlayTest(session.Path,true);
                        }
                        Console.WriteLine("Cycle {0} frames {1}, new {2}, missed {3}, elapsed {4:F3}s",i+1,session.Written,session.Unique,session.Skipped,session.Elapsed/1e7);
                    }
                    if(repeat) {
                        GC.Collect();GC.WaitForPendingFinalizers();
                        me.Refresh();
                        long usage=Dedicated();
                        Console.WriteLine("Private={0}MiB, working={1}MiB, handles={2}, local GPU={3}MiB",
                            me.PrivateMemorySize64>>20,me.WorkingSet64>>20,me.HandleCount,usage>>20);
                        if(i==4){mem=me.PrivateMemorySize64;handles=me.HandleCount;gpuMem=usage;}
                        if(i==13){
                            Check(me.HandleCount-handles<50,"repeated capture handle budget");
                            Check(me.PrivateMemorySize64-mem<64*1024*1024,"repeated capture private memory");
                            Check(usage-gpuMem<12L*1024*1024,"GPU allocator released on stop");
                        }
                    }
                }
            }
        }
    }
}
