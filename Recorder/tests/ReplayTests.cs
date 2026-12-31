using System;
using System.IO;
using System.Drawing;
using System.Collections.Generic;

namespace Rossi.Recording
{
    internal static partial class Tests
    {
        static void ReplayTests(string which,ref bool ran)
        {
            if(which=="unit") {
                var c=new Config { SystemAudio=false };
                Check(c.ReplaySeconds==30 && c.ReplayKey==0x30047,"explicit replay defaults");
                var small=c.Plan(new Size(320,180));
                using(var cache=new ReplayBuffer(small,Output,15,null)) {
                    var packet=new byte[768];
                    packet[2]=1;packet[packet.Length-1]=3;
                    for(int j=0;j<9600;j++) {
                        packet[3]=(byte)(j%60==0?0x65:0x41);
                        cache.Video(packet,packet.Length,j);
                    }
                    Check(cache.Buffered>=15*VideoPlan.Second && cache.Buffered<16*VideoPlan.Second,
                        "low-motion replay retains its time window");
                    Console.WriteLine("15 s low-motion cache after 160 s = {0:N0} bytes allocated",cache.Allocated);
                    Check(cache.Allocated<=5*ReplayBuffer.BlockSize,
                        "reuse blocks beyond the replay interval without filling the entire cap");
                }
                using(var buffer=new ReplayBuffer(small,Output,15,null,4)) {
                    var packet=new byte[80000];
                    packet[2]=1;packet[packet.Length-1]=3;
                    for(int j=0;j<5400;j++) {
                        packet[3]=(byte)(j%5==0?0x65:0x41);
                        buffer.Video(packet,packet.Length,j);
                        if(j%120==0) Check(buffer.Allocated<=4*ReplayBuffer.BlockSize && buffer.Bytes<=buffer.Allocated,
                            "bounded compressed ring during repeated wraps");
                    }
                    Check(buffer.Buffered>0 && buffer.Buffered<VideoPlan.Second,"eviction starts at next independently decodable key");
                    Check(buffer.End==5400 && !buffer.Busy,"buffer position");
                }
                return;
            }
            if(which=="lowspace" || which=="lowreplay") {
                ran=true;
                bool replay=which=="lowreplay";
                var cfg1=new Config{Folder=Output,Cursor=false};
                int low=0;
                Func<string,long> space=location=>System.Threading.Volatile.Read(ref low)==0?
                    VideoPlan.Reserve*3:VideoPlan.Reserve-1;
                using(var scene=new TestScene(960,540))
                using(var timer=new FrameTimer()) {
                    scene.Advance();
                    using(var session=new RecorderSession(cfg1,Target.ForWindow(scene.Handle),(mic,gain)=>new TestFeed(),null,replay,space)) {
                        long deadline=FrameTimer.Now+VideoPlan.Second*12;
                        int step=0;
                        ReplayResult first=null,failed=null;
                        session.Start();
                        while(!session.Done && FrameTimer.Now<deadline) {
                            scene.Advance();
                            if(step==0 && session.Elapsed>VideoPlan.Second/3) {
                                if(replay) Check(session.SaveClip(),"save before the disk fills");
                                step=1;
                            }
                            if(step==1 && (!replay || (session.LastClip!=null && !session.Exporting))) {
                                first=session.LastClip;
                                System.Threading.Volatile.Write(ref low,1);
                                step=2;
                            }
                            if(step==2 && replay && session.SaveUnavailable) {
                                Check(session.Hint.Contains("空间") && session.SaveClip(),"warn without discarding the ring");
                                step=3;
                            }
                            if(step==3 && session.LastClip!=first && !session.Exporting) {
                                failed=session.LastClip;
                                Check(failed.Error!=null && failed.Path==null,"a blocked save is never reported as successful");
                                System.Threading.Volatile.Write(ref low,0);
                                step=4;
                            }
                            if(step==4 && !session.SaveUnavailable) {
                                Check(session.SaveClip(),"continue the existing replay after space returns");
                                step=5;
                            }
                            if(step==5 && session.LastClip!=failed && !session.Exporting) {session.Stop();step=6;}
                            timer.Wait(VideoPlan.Second/60);
                        }
                        Check(session.Status==Stage.Saved && step==(replay?6:2),"low disk behavior "+which+" "+session.Hint);
                        if(replay) Check(session.Path!=first.Path && File.Exists(first.Path) &&
                            session.LastClip.Duration>first.Duration,"earlier and recovered saves remain accessible");
                        else Check(session.Hint.Contains("剩余空间不足") && session.Elapsed<3*VideoPlan.Second,"finalize early without filling the volume");
                        PlayTest(session.Path,true);
                    }
                }
                return;
            }
            if(which=="instant" || which=="discard"){
                ran=true;
                var destination=Directory.CreateDirectory(Path.Combine(Output,which)).FullName;
                var config=new Config {Folder=destination,Fps=60,ReplaySeconds=15,Cursor=false};
                using(var scene=new TestScene(1280,720))
                using(var timer=new FrameTimer()) {
                    scene.Advance();
                    var source=Target.ForWindow(scene.Handle);
                    using(var session=new RecorderSession(config,source,(mic,gain)=>new TestFeed(),null,true)) {
                        Check(session.Replaying && !session.SaveClip(),"replay explicitly armed");
                        long deadline=FrameTimer.Now+VideoPlan.Second*15;
                        long next=FrameTimer.Now;bool requested=false,second=false;
                        session.Start();
                        while(!session.Done && FrameTimer.Now<deadline) {
                            scene.Advance();
                            if(session.Elapsed>2*VideoPlan.Second && !requested) {
                                Check(session.Buffered>0 && session.Path==null && Directory.GetFiles(destination,"*.mp4").Length==0,"no movie until requested");
                                requested=true;
                                if(which=="discard") session.Stop();
                                else Check(session.SaveClip(),"request first replay");
                            }
                            if(session.Elapsed>4*VideoPlan.Second && requested && !second && which=="instant") {
                                second=true;
                                Check(session.LastClip!=null && session.LastClip.Error==null && File.Exists(session.LastClip.Path),"first replay saved during recording");
                                Check(session.SaveClip(),"request right before stop");
                                session.Stop();
                            }
                            next+=VideoPlan.Second/30;timer.Wait(next-FrameTimer.Now);
                        }
                        Check(session.Join(4000),"replay thread closed");
                        var files=Directory.GetFiles(destination,"*.mp4");
                        if(which=="discard") Check(session.Status==Stage.Cancelled && files.Length==0,"discard only unsaved buffer");
                        else {
                            Check(session.Status==Stage.Saved && files.Length==2 && File.Exists(session.Path),"finish pending export before stop");
                            foreach(var path in files) PlayTest(path,true);
                        }
                        Console.WriteLine("PASS live replay session "+which+" files="+files.Length);
                    }
                }
                return;
            }
            bool slow=which=="replayslow";
            if(which!="replay" && which!="replay265" && which!="replaymute" && which!="cpureplay" && !slow) return;
            ran=true;
            var folder=Directory.CreateDirectory(Path.Combine(Output,which)).FullName;
            var cfg=new Config{Folder=folder,Fps=30,Height=720,Hevc=which=="replay265",Software=which=="cpureplay",SystemAudio=which!="replaymute"};
            var plan=cfg.Plan(new Size(1280,720));
            var clips=new List<ReplayResult>();
            using(var release=new System.Threading.ManualResetEvent(!slow))
            using(var gpu=new Hardware())
            using(var pattern=new Pattern(gpu,plan.Size))
            using(var cache=new ReplayBuffer(plan,folder,5,result=>clips.Add(result),12,
                location=>release.WaitOne(12000)?Disk.Free(location):0))
            using(var video=new VideoEncoder(gpu,plan,cache.Video))
            using(var sound=plan.Sound?new AudioEncoder(cache.Audio):null) {
                if(cfg.Software) Check(video.Name.Contains("CPU 兼容"),"forced software replay with a video-capable device");
                var pulse=new short[2048];
                int samples=0;
                for(int n=0;n<550;n++) {
                    pattern.Animate(n);
                    if(n!=124 && n!=451) video.Submit(pattern.Texture,new Rectangle(Point.Empty,plan.Size),n);
                    if(sound!=null) while(samples+1024<(n+1)*1600) {
                        for(int i=0;i<1024;i++) pulse[i*2]=pulse[i*2+1]=(short)(Math.Sin((samples+i)*.13)*2048);
                        sound.Write(pulse);samples+=1024;
                    }
                    if(n==247 || n==495){
                        if(n==247) Check(Directory.GetFiles(folder,"*.mp4").Length==0,"no file before the first save request");
                        else {
                            if(slow) {
                                long cap=12L*ReplayBuffer.BlockSize;
                                Console.WriteLine("While delayed, ring = {0}, ring plus export = {1}",cache.Allocated,cache.Retained);
                                Check(cache.Busy && cache.Retained>cache.Allocated && cache.Retained<=2*cap,
                                    "outstanding writer holds only the pages it still needs");
                            }
                            release.Set();cache.Wait();
                            Check(cache.Retained==cache.Allocated,"export releases all references");
                        }
                        Check(cache.Request(n+1) && !cache.Request(n+1),"one export at a time");
                    }
                    cache.Service(false);
                }
                video.Finish();if(sound!=null) sound.Finish();
                cache.Service(true);cache.Wait();
                Check(clips.Count==2,"two saved replays");
                Check(cache.Allocated<=12*ReplayBuffer.BlockSize,"compressed replay budget");
                Check(cache.Buffered>0 && cache.Buffered<8*VideoPlan.Second,"keyframe aligned duration");
            }
            foreach(var clip in clips) {
                Check(clip.Error==null,clip.Error);
                Check(File.Exists(clip.Path) && new FileInfo(clip.Path).Length==clip.Bytes,"saved replay file");
                Check(clip.Duration>=VideoPlan.Second*5 && clip.Duration<=VideoPlan.Second*8,"saved clip covers requested interval");
                PlayTest(clip.Path,plan.Sound);
            }
            Console.WriteLine("PASS rolling "+plan.Codec+" highlights "+(plan.Sound?"with audio":"silent"));
        }
    }
}
