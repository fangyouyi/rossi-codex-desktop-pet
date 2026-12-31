using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace Rossi.Recording
{
    internal static partial class Tests
    {
        sealed class TestFeed : IAudioFeed
        {
            internal int Starts,Stops;
            internal Action Stopping;
            public void Start(long qpc,long sample){++Starts;}
            public void Pump() {}
            public void AddTo(float[] samples,long offset,int count)
            {
                for(int i=0;i<count;i++) {
                    long n=offset+i;
                    float v=n%48000<4800?(float)(.3*Math.Sin(n*2*Math.PI*997/48000)):0;
                    samples[2*i]+=v;samples[2*i+1]+=v;
                }
            }
            public void Stop(){++Stops;if(Stopping!=null)Stopping();}
            public void Dispose(){}
        }
        static partial void RunSession(string which,ref bool ran)
        {
            if(which=="unit") {
                var power=new System.Collections.Generic.List<uint>();
                Func<uint,uint> flag=state=>{power.Add(state);return 0x80000000u;};
                using(new PowerHold(false,flag)) Check(power.Count==0,"no power change by default");
                using(new PowerHold(true,flag)) Check(power.Count==1 && power[0]==0x80000003u,"keep display and system awake on request");
                Check(power.Count==2 && power[1]==0x80000000u,"restore the worker's prior state after each take");
                using(new PowerHold(true,state=>0u)) Check(power.Count==2,"unsupported hold never blocks a capture");
                var test=new Config().Plan(new Size(1920,1080));
                long period=VideoPlan.Second/test.Fps;
                Check(RecorderSession.FrameGrace(0,period)>0 && RecorderSession.FrameGrace(-period,period)==0,
                    "late output never adds another wait for a compositor frame");
                Check(RecorderSession.FrameGrace(-period/2,period)<period/4,
                    "late frame tolerance shrinks with the remaining budget");
                Check(Disk.CanRecord(VideoPlan.Reserve+100000000,test) && !Disk.CanRecord(VideoPlan.Reserve-1,test),"stop before running out of free space");
                Check(Disk.FileLimit("FAT32")==3840L*1024*1024 && Disk.FileLimit("FAT")<2L*1024*1024*1024,
                    "finalize before a small removable volume rejects the file");
                Check(Disk.FileLimit("ExFat")==long.MaxValue && Disk.FileLimit("NTFS")==long.MaxValue,
                    "do not shorten normal long recordings");
                Check(Disk.FileSystem(Output)==new DriveInfo(Path.GetPathRoot(Output)).DriveFormat,
                    "detect the test volume format");
                Check(Disk.Estimate(test,120*test.BytesPerHour,Disk.FileLimit("FAT32"))<30*60 &&
                      Disk.Estimate(test,test.BytesPerHour+VideoPlan.Reserve,long.MaxValue)==3600,
                    "show realistic recording time on both small and large file systems");
                Check(Scaler.Fit(new Size(1000,1000),new Size(1920,1080))==new Rectangle(420,0,1080,1080),"window resize letterbox");
                Check(Scaler.Fit(new Size(1920,1080),new Size(1920,1080))==new Rectangle(0,0,1920,1080),"identical crop");
                var tiny=new Config().Plan(new Size(64,64));
                Check(tiny.Size==new Size(160,64) && Scaler.Fit(new Size(64,64),tiny.Size)==new Rectangle(48,0,64,64),
                    "pad narrow selections within the video without capturing outside them");
                using(var cancelled=new RecorderSession(new Config{Delay=3,Folder=Output},Target.Displays()[0],null)) {
                    cancelled.Start();cancelled.Stop();
                    Check(cancelled.Join(2000) && cancelled.Status==Stage.Cancelled && cancelled.Path==null,"cancel countdown does not record");
                }
                return;
            }
            if(which=="doublepause" || which=="cpusession") {
                ran=true;
                using(var scene=new TestScene(960,540))
                using(var timer=new FrameTimer())
                using(var flushing=new System.Threading.ManualResetEvent(false))
                using(var release=new System.Threading.ManualResetEvent(false)) {
                    scene.Advance();
                    var target=Target.ForWindow(scene.Handle);
                    var blocked=new TestFeed {Stopping=()=>{flushing.Set();release.WaitOne(3000);}};
                    var options=new Config {Folder=Output,Cursor=false,Software=which=="cpusession"};
                    if(options.Software) options.Fps=30;
                    using(var session=new RecorderSession(options,target,(mic,gain)=>blocked)) {
                        session.Start();
                        long deadline=FrameTimer.Now+VideoPlan.Second*10;
                        int step=0;
                        while(!session.Done && FrameTimer.Now<deadline) {
                            scene.Advance();
                            if(step==0 && session.Elapsed>=VideoPlan.Second/2) {session.Pause();step=1;}
                            if(step==1 && flushing.WaitOne(0)) {
                                session.Pause();release.Set();step=2;
                            }
                            if(step==2 && session.Status==Stage.Paused){session.Pause();step=3;}
                            if(step==3 && session.Elapsed>=VideoPlan.Second) {session.Stop();step=4;}
                            timer.Wait(VideoPlan.Second/60);
                        }
                        if(options.Software) Check(session.EncoderName!=null && session.EncoderName.Contains("CPU 兼容"),"session software mode "+session.Hint);
                        Check(step==4 && blocked.Starts==2 && session.Status==Stage.Saved,
                            "a rapid second pause during device shutdown cannot end the recording");
                        PlayTest(session.Path,true);
                    }
                }
                return;
            }
            bool hour=which=="hour";
            bool fullRate=which=="uhdplay";
            bool uhd=which=="uhd" || which=="uhd60" || which=="game" || hour || fullRate;
            if(which!="session" && which!="timed" && which!="closed" && which!="stress" && !uhd && which!="fast" && which!="soak") return;
            ran=true;
            bool timed=which=="timed" || hour,stress=which=="stress" || which=="soak" || hour,closing=which=="closed";
            int seconds=hour?3600:timed?60:which=="soak"?1800:stress?300:closing?2:7;
            var c=new Config{Folder=Output,LimitMinutes=timed?seconds/60:0,SystemAudio=!closing,Cursor=false};
            if(stress || which=="uhd" || which=="uhd60" || fullRate) c.Select(false);
            if(hour) c.Hevc=true;
            if(which=="uhd60" || fullRate) c.Fps=60;
            if(which=="fast") c.Fps=120;
            var audio=new TestFeed();
            using(var scene=new TestScene(uhd?3840:1920,uhd?2160:1080))
            using(var timer=new FrameTimer()) {
                scene.TopMost=false;
                scene.Advance();
                var target=Target.ForWindow(scene.Handle);
                var s=Target.Displays()[0];
                Console.WriteLine("Display {0}x{1}, {2} Hz, test source {3}",s.Size.Width,s.Size.Height,s.RefreshRate,target.Size);
                using(var session=new RecorderSession(c,target,(mic,gain)=>audio))
                using(var proc=Process.GetCurrentProcess()) {
                    var clock=Stopwatch.StartNew();var cpu=proc.TotalProcessorTime;
                    long paused=0,pauseStart=0,report=0,next=FrameTimer.Now;
                    bool toggled=false,unpaused=false;
                    session.Start();
                    while(!session.Done && clock.ElapsedMilliseconds<(seconds+12)*1000L) {
                        if(!scene.IsDisposed) {
                            if((!stress && !timed) || FrameTimer.Now>=next) scene.Advance();
                            else Application.DoEvents();
                        }
                        if(session.Status==Stage.Recording && !toggled && session.Elapsed>=VideoPlan.Second*2 && which=="session") {
                            toggled=true;session.Pause();
                        }
                        if(session.Status==Stage.Paused && !unpaused) {
                            if(pauseStart==0) {pauseStart=clock.ElapsedMilliseconds;paused=session.Elapsed;}
                            if(clock.ElapsedMilliseconds-pauseStart>=750) {
                                Check(session.Elapsed==paused,"pause freezes recording duration");
                                unpaused=true;session.Pause();
                            }
                        }
                        if(!timed && session.Elapsed>=seconds*VideoPlan.Second) {
                            if(closing && !scene.IsDisposed) scene.Close();
                            if(!closing) session.Stop();
                        }
                        if(clock.ElapsedMilliseconds>=report) {
                            report+=hour?60000:stress?30000:10000;proc.Refresh();
                            Console.WriteLine("at {0:n1}s, frames={1}, misses={2}, memory={3} MiB, private={4} MiB",session.Elapsed/1e7,session.Written,session.Skipped,proc.WorkingSet64>>20,proc.PrivateMemorySize64>>20);
                        }
                        long period=VideoPlan.Second/(hour?6:stress||timed?12:uhd && !fullRate?30:60);
                        next+=period;
                        timer.Wait(Math.Max(10000,next-FrameTimer.Now));
                    }
                    if(!session.Done) { session.Stop(); throw new TimeoutException("session stop"); }
                    Check(session.Join(4000),"worker exited");
                    proc.Refresh();
                    Console.WriteLine("status={0}, hint={1}, output={2}, elapsed={3:f3}s, frames={4}, misses={5}, new={6}, cpu={7:f2}% incl test fixture, memory={8}MiB",
                        session.Status,session.Hint,session.Path,session.Elapsed/1e7,session.Written,session.Skipped,session.Unique,
                        (proc.TotalProcessorTime-cpu).TotalSeconds*100/clock.Elapsed.TotalSeconds/Environment.ProcessorCount,proc.WorkingSet64>>20);
                    Check(session.Status==Stage.Saved,session.Hint);
                    Check(File.Exists(session.Path) && new FileInfo(session.Path).Length>12000,"nonempty MP4");
                    Check(Math.Abs(session.Elapsed/1e7-seconds)<.25,"correct time");
                    if(timed) Check(session.Elapsed==seconds*VideoPlan.Second,"recording time limit is exact");
                    if(which=="session") Check(toggled && unpaused && audio.Starts==2 && audio.Stops==2,"pause stops input");
                    Check(session.Written>seconds*c.Fps*.94,"sustained video rate");
                    if(which=="session") Check(session.Unique>=378,"avoid discarding the next input on equal cadence");
                    if(fullRate) Check(session.Unique>=378,"at least 90% of real-time UHD source updates");
                    Check(session.Unique>=seconds*(hour?5:timed||stress?6:uhd?15:25),"live animation");
                }
            }
        }
    }
}
