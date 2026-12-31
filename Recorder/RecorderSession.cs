using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace Rossi.Recording
{
    internal static class Disk
    {
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
        static extern bool GetDiskFreeSpaceEx(string folder,out long available,out long total,out long free);
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode)]
        static extern bool GetVolumePathName(string folder,StringBuilder root,int length);
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode)]
        static extern bool GetVolumeInformation(string root,IntPtr volume,int volumeSize,IntPtr serial,
            IntPtr maxName,IntPtr flags,StringBuilder fileSystem,int capacity);
        internal static string FileSystem(string folder)
        {
            var root=new StringBuilder(512);
            var fs=new StringBuilder(261);
            if(!GetVolumePathName(folder,root,root.Capacity)) return "";
            return GetVolumeInformation(root.ToString(),IntPtr.Zero,0,IntPtr.Zero,IntPtr.Zero,IntPtr.Zero,
                fs,fs.Capacity)?fs.ToString():"";
        }
        internal static long FileLimit(string format)
        {
            // Leave headroom for pending hardware output and the final MP4 index.
            if(string.Equals(format,"FAT32",StringComparison.OrdinalIgnoreCase)) return 3840L*1024*1024;
            if(string.Equals(format,"FAT",StringComparison.OrdinalIgnoreCase) ||
               string.Equals(format,"FAT16",StringComparison.OrdinalIgnoreCase)) return 1920L*1024*1024;
            return long.MaxValue;
        }
        internal static long Estimate(VideoPlan plan,long free,long limit)
        {
            return Math.Min(plan.AvailableSeconds(free),limit/(plan.BytesPerHour/3600L));
        }
        internal static long Free(string folder)
        {
            long available,total,free;
            if(!GetDiskFreeSpaceEx(folder,out available,out total,out free)) return -1;
            return available;
        }
        internal static bool CanRecord(long available,VideoPlan plan)
        {
            return available>=VideoPlan.Reserve+plan.BytesPerHour/360; // reserve plus ten seconds
        }
        internal static bool CanExport(long available)
        {
            return available>=VideoPlan.Reserve+ReplayBuffer.Capacity+2*1024*1024;
        }
    }

    // A temporary request for this worker thread only. No power plan changes.
    internal sealed class PowerHold : IDisposable
    {
        [DllImport("kernel32.dll")]
        static extern uint SetThreadExecutionState(uint flags);
        readonly Func<uint,uint> apply;
        uint previous;
        internal bool Failed {get;private set;}
        internal PowerHold(bool enabled,Func<uint,uint> request=null)
        {
            if(!enabled) return;
            apply=request??SetThreadExecutionState;
            previous=apply(0x80000003u);
            Failed=previous==0;
        }
        public void Dispose()
        {
            if(previous==0) return;
            apply(previous|0x80000000u);previous=0;
        }
    }
    internal enum Stage { Preparing, Countdown, Recording, Paused, Saving, Saved, Cancelled, Error }
    internal sealed class RecorderSession : IDisposable
    {
        readonly Config config;
        readonly Target target;
        readonly Thread worker;
        readonly AutoResetEvent wake=new AutoResetEvent(false);
        readonly Func<bool,int,IAudioFeed> feed;
        readonly Func<string,long> free;
        readonly Action changed;
        volatile bool stopping,paused,saveUnavailable;
        volatile Stage stage;
        volatile string hint="";
        volatile string audioWarning="";
        int missing;
        volatile int countdown;
        long elapsed,bytes,written,skipped,unique,fileLimit=long.MaxValue;
        volatile ReplayBuffer replay;
        volatile ReplayResult reported,saved;
        internal readonly bool Replaying;
        internal ReplayResult LastClip {get{return reported;}}
        internal long Buffered {get{var b=replay;return b==null?0:b.Buffered;}}
        internal bool Exporting {get{var b=replay;return b!=null && b.Busy;}}
        public string Path {get;private set;}
        public string EncoderName {get;private set;}
        internal VideoPlan Plan {get;private set;}
        internal Stage Status {get{return stage;}}
        internal string Hint {get{
            if(stage==Stage.Recording || stage==Stage.Paused) {
                if(saveUnavailable) return "目录不可用或空间不足，回录缓存仍在更新。请腾出空间再保存。";
                if(stage==Stage.Recording && audioWarning.Length!=0) return audioWarning;
            }
            return hint;
        }}
        internal bool SaveUnavailable {get{return saveUnavailable;}}
        internal string AudioWarning {get{return audioWarning;}}
        internal int Countdown {get{return countdown;}}
        internal long Elapsed {get{return Interlocked.Read(ref elapsed);}}
        internal long Bytes {get{return Interlocked.Read(ref bytes);}}
        internal long Written {get{return Interlocked.Read(ref written);}}
        internal long Skipped {get{return Interlocked.Read(ref skipped);}}
        internal long Unique {get{return Interlocked.Read(ref unique);}}
        internal bool Done {get{return stage==Stage.Saved || stage==Stage.Error || stage==Stage.Cancelled;}}
        internal RecorderSession(Config options,Target source,Func<bool,int,IAudioFeed> audio,Action notify=null,bool highlight=false,Func<string,long> available=null)
        {
            config=options.Copy();target=source;
            free=available??Disk.Free;
            Replaying=highlight;
            feed=audio ?? ((mic,gain)=>new AudioDevice(mic,gain,
                !mic && !target.Display && config.WindowAudio?target.ProcessId:0));
            changed=notify;
            stage=config.Delay>0?Stage.Countdown:Stage.Preparing;
            countdown=config.Delay;
            worker=new Thread(Run){Name="Rossi video",IsBackground=false};
            worker.SetApartmentState(ApartmentState.MTA);
        }
        internal void Start(){worker.Start();}
        internal void Stop(){stopping=true;wake.Set();}
        internal bool SaveClip()
        {
            var b=replay;
            if(stopping || b==null || (stage!=Stage.Recording && stage!=Stage.Paused)) return false;
            if(!b.Request(Plan.FrameAt(Elapsed))) return false;
            wake.Set();
            return true;
        }
        void ClipCompleted(ReplayResult result)
        {
            if(result.Error==null) saved=result;
            reported=result;
            if(changed!=null) changed();
        }
        internal void Pause()
        {
            // Ask for the opposite of the last acknowledged state. Repeated
            // keys while the capture pool is closing must never turn the end
            // of a take into the end of the entire recording.
            Stage published=stage;
            if(published!=Stage.Recording && published!=Stage.Paused) return;
            bool requested=published==Stage.Recording;
            if(paused==requested || stopping) return;
            paused=requested;
            wake.Set();
        }
        internal bool Join(int milliseconds){return worker.Join(milliseconds);}
        void Update(Stage state,string message)
        {
            hint=message;stage=state;
            if(changed!=null) changed();
        }
        void Run()
        {
            try {
                for(int i=config.Delay;i>0 && !stopping;--i) {
                    countdown=i;Update(Stage.Countdown,"准备录制");
                    wake.WaitOne(1000);
                }
                if(!stopping) {
                    Update(Stage.Preparing,"正在启动录屏");
                    using(var hardware=new Hardware(config.Software)) Record(hardware);
                }
                if(Written==0) Update(Stage.Cancelled,Replaying?"回录已关闭":"已取消录制");
                else Update(Stage.Saved,hint);
            } catch(Exception error) {
                string message=error.Message;
                if(error is UnauthorizedAccessException) message="请检查屏幕捕获权限和保存文件夹的写入权限";
                if(error is IOException && !(error is InvalidDataException)) message="无法写入录像，请检查目录权限、连接和剩余空间";
                Update(Stage.Error,message);
            } finally {
                if(Path!=null && Written==0) {
                    try {if(new FileInfo(Path).Length==0) File.Delete(Path);} catch(Exception){}
                    Path=null;
                }
            }
        }
        void AudioChange(int input,bool down)
        {
            missing=down?(missing|input):(missing&~input);
            audioWarning=missing==0?"":(missing==1?"播放声":missing==2?"麦克风":"两个音源")+"已断开，正在重连，画面仍在录制";
            if(changed!=null) changed();
        }
        AudioMix OpenAudio(Action<byte[],int,long> packet)
        {
            if(!config.Sound) return null;
            IAudioFeed a=null,b=null;
            try {
                if(config.SystemAudio) a=new RecoveringInput(()=>feed(false,config.SystemVolume),down=>AudioChange(1,down));
                if(config.Microphone) b=new RecoveringInput(()=>feed(true,config.MicVolume),down=>AudioChange(2,down));
                return new AudioMix(a,b,packet);
            } catch {
                if(a!=null) a.Dispose();
                if(b!=null) b.Dispose();
                throw;
            }
        }
        void Record(Hardware gpu)
        {
            Directory.CreateDirectory(config.Folder);
            if(!Replaying) fileLimit=Disk.FileLimit(Disk.FileSystem(config.Folder));
            Plan=config.Plan(target.Size);
            long space=free(config.Folder);
            if(Replaying?!Disk.CanExport(space):!Disk.CanRecord(space,Plan))
                throw new InvalidOperationException("保存位置空间不足，请至少留出 1 GB");
            if(stopping) return;
            // Open capture once to discover the physical capture size. On pause
            // all capture objects are released and fresh ones created on resume.
            CaptureSource first=null;
            try {
                first=new CaptureSource(gpu,target,config.Cursor,config.Fps);
                Plan=config.Plan(first.Size);
                if(stopping) return;
                using(var file=Replaying?null:Clips.Create(config.Folder,DateTime.Now))
                using(var cache=Replaying?new ReplayBuffer(Plan,config.Folder,config.ReplaySeconds,ClipCompleted,available:free):null) {
                    replay=cache;
                    Movie movie=null;
                    Action<byte[],int,long> picture,sound;
                    if(cache!=null) {picture=cache.Video;sound=cache.Audio;}
                    else {Path=file.Name;movie=new Movie(file,Plan);picture=movie.Video;sound=movie.Audio;}
                    using(var video=new VideoEncoder(gpu,Plan,picture))
                    using(var audio=OpenAudio(sound))
                    using(var timer=new FrameTimer()) {
                        EncoderName=video.Name;
                        string reason="";
                        Exception fault=null;
                        long end=0;
                        try {
                            while(!stopping) {
                                if(paused) {
                                    Update(Stage.Paused,reason);
                                    while(paused && !stopping) {
                                        if(!target.Valid) {reason="录制目标已关闭";stopping=true;break;}
                                        if(cache!=null) {CheckExportSpace(free(config.Folder));cache.Service(true);}
                                        wake.WaitOne(750);
                                    }
                                    if(stopping) break;
                                    if(target.Minimized) {paused=true;reason="请还原窗口再继续";continue;}
                                    Update(Stage.Preparing,"正在恢复");
                                }
                                var source=first ?? new CaptureSource(gpu,target,config.Cursor,config.Fps);
                                first=null;
                                using(source)
                                using(var hold=new PowerHold(config.KeepAwake)) {
                                    reason=Take(source,timer,video,audio,movie,hold,ref end);
                                }
                                if(!paused) break;
                            }
                        } catch(Exception e) {fault=e;}
                        Update(Stage.Saving,reason);
                        // Best effort finalization on a device or window failure.
                        // Never throw away already completed fragments.
                        try { if(audio!=null) audio.Finish(); } catch(Exception e){if(fault==null)fault=e;}
                        try { video.Finish(); } catch(Exception e){if(fault==null)fault=e;}
                        if(cache!=null) {
                            cache.Service(true);cache.Wait();
                            var last=saved;
                            if(last!=null) {
                                Path=last.Path;
                                Interlocked.Exchange(ref bytes,last.Bytes);
                                Interlocked.Exchange(ref elapsed,last.Duration);
                                Interlocked.Exchange(ref written,last.Frames);
                                Interlocked.Exchange(ref skipped,0);
                                if(string.IsNullOrEmpty(reason)) hint="回录已关闭，显示最近一次保存的片段";
                            } else Interlocked.Exchange(ref written,0);
                            if(reported!=null && reported.Error!=null && fault==null)
                                fault=new InvalidOperationException(reported.Error);
                        } else {
                            if(movie.Frames>0) {
                                movie.Finish(end);
                                Interlocked.Exchange(ref bytes,file.Length);
                            }
                            Interlocked.Exchange(ref written,movie.Frames);
                        }
                        if(fault!=null) throw fault;
                    }
                }
            } finally { replay=null;if(first!=null) first.Dispose(); }
        }

        void CheckExportSpace(long space)
        {
            bool unavailable=!Disk.CanExport(space);
            if(unavailable==saveUnavailable) return;
            saveUnavailable=unavailable;
            if(changed!=null) changed();
        }
        internal static long FrameGrace(long due,long period)
        {
            // Wait only within this frame's budget. A delayed hardware encoder
            // must not be charged another full compositor wait on the next tick.
            return Math.Max(0,Math.Min(100000,period*2/3)+Math.Min(0,due));
        }
        string Take(CaptureSource source,FrameTimer timer,VideoEncoder video,AudioMix audio,Movie movie,PowerHold hold,ref long next)
        {
            long warm=FrameTimer.Now;
            while(!stopping && !source.Poll()) {
                if(source.Closed || target.Minimized || FrameTimer.Now-warm>VideoPlan.Second*5)
                    throw new InvalidOperationException("没有收到画面，请还原窗口或切换为无边框窗口模式");
                timer.Wait(30000);
            }
            if(stopping) return "";
            var waits=new WaitHandle[]{wake,timer};
            long start=FrameTimer.Now;
            long origin=start-Plan.Time(next);
            long check=start+VideoPlan.Second;
            long limit=config.LimitMinutes>0?(long)config.LimitMinutes*60*Plan.Fps:long.MaxValue;
            long resizeStart=0;
            long period=VideoPlan.Second/Plan.Fps;
            bool first=true;
            if(audio!=null) audio.Start(start);
            try {
                while(!stopping && !paused) {
                    long now=FrameTimer.Now;
                    long due=origin+Plan.Time(next)-now;
                    if(due>0) {
                        timer.Arm(due);
                        WaitHandle.WaitAny(waits);
                        continue;
                    }
                    if(next>=limit) return "已到设定时长";
                    if(source.Closed) return "录制目标已关闭";
                    if(target.Minimized) {paused=true;return "目标已最小化，还原后可继续";}
                    long cutoff=now-period*7/4;
                    bool fresh=first || source.Poll(cutoff);
                    if(!fresh && source.Texture!=IntPtr.Zero && now-source.Timestamp<period*2) {
                        // Absorb a late compositor update without spinning or
                        // making a static video wait on every output frame.
                        long grace=FrameGrace(due,period);
                        if(grace>0) {
                            timer.Wait(grace);
                            fresh=source.Poll(cutoff);
                        }
                    }
                    if(source.Texture==IntPtr.Zero) {
                        if(resizeStart==0) resizeStart=now;
                        if(now-resizeStart>VideoPlan.Second*3) return "画面尺寸改变后未恢复";
                        timer.Wait(30000);
                        continue;
                    }
                    resizeStart=0;
                    // A single late tick can be caught up. Substantial stalls
                    // advance the timeline instead of building a latency queue.
                    long number=first || due>-(period*3/2)?next:Math.Max(next,Plan.FrameAt(now-origin));
                    if(number>=limit){next=limit;return "已到设定时长";}
                    if(number>next) Interlocked.Add(ref skipped,number-next);
                    if(fresh) Interlocked.Increment(ref unique);
                    video.Submit(source.Texture,source.Crop,number);
                    next=number+1;
                    Interlocked.Increment(ref written);
                    Interlocked.Exchange(ref elapsed,Plan.Time(next));
                    if(first){first=false;EncoderName=video.Name;Update(Stage.Recording,hold.Failed?"无法保持亮屏，将沿用系统的休眠设置":"");}
                    if(audio!=null) audio.Update(Plan.Time(number),false);
                    if(movie!=null) {
                        long size=movie.TotalBytes;
                        Interlocked.Exchange(ref bytes,size);
                        if(size>=fileLimit) return "已接近此磁盘的单文件上限，录像已保存。长录请选择 NTFS 或 exFAT 磁盘。";
                    }
                    else {replay.Service(false);Interlocked.Exchange(ref bytes,replay.Bytes);}
                    if(now>=check) {
                        check=now+VideoPlan.Second;
                        if(!target.Valid) return "录制目标已关闭";
                        long space=free(config.Folder);
                        if(Replaying) CheckExportSpace(space);
                        else if(space<VideoPlan.Reserve) return "剩余空间不足，已提前保存";
                    }
                }
                return "";
            } finally {
                Interlocked.Exchange(ref elapsed,Plan.Time(next));
                if(audio!=null) audio.Update(Plan.Time(next),true);
            }
        }
        public void Dispose()
        {
            if(worker.IsAlive) {Stop();worker.Join();}
            wake.Dispose();
        }
    }
}
