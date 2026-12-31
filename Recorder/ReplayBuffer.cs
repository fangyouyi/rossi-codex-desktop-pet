using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;

namespace Rossi.Recording
{
    internal sealed class ReplayResult
    {
        internal string Path,Error;
        internal long Duration,Bytes,Frames;
    }

    // One capture thread appends compressed, time-stamped packets to a bounded
    // ring. On an explicit request an exporter references that generation of
    // blocks. Reuse a block only after its old contents are no longer needed.
    internal sealed class ReplayBuffer : IDisposable
    {
        internal const int BlockSize=256*1024,DefaultBlocks=256;
        internal const long Capacity=(long)BlockSize*DefaultBlocks;
        struct Packet {internal long Time,Offset;internal int Count;}
        sealed class Snapshot
        {
            internal Packet[] Video,Audio;
            internal byte[][] Blocks;
            internal long First,End,LowBlock;
            internal DateTime Stamp;
        }
        readonly Queue<Packet> video=new Queue<Packet>(),sound=new Queue<Packet>();
        readonly LinkedList<Packet> keys=new LinkedList<Packet>();
        readonly VideoPlan plan;
        readonly Action<ReplayResult> notify;
        readonly Func<string,long> free;
        readonly string folder;
        readonly int seconds;
        readonly byte[][] blocks;
        readonly Stack<byte[]> spare=new Stack<byte[]>();
        byte[] prefix;
        int allocated,busy;
        long cursor,oldestBlock,end,audioEnd,buffered,bytes;
        long wanted=-1;
        volatile Snapshot exporting;
        Thread writer;
        internal long End {get{return end;}}
        internal long Bytes {get{return Interlocked.Read(ref bytes);}}
        internal long Buffered {get{return Interlocked.Read(ref buffered);}}
        internal long Allocated {get{return allocated*(long)BlockSize;}}
        internal long Retained {get{
            var job=exporting;
            long total=Allocated;
            if(job!=null) for(int i=0;i<blocks.Length;i++) {
                var keep=Volatile.Read(ref job.Blocks[i]);
                if(keep!=null && keep!=blocks[i]) total+=BlockSize;
            }
            return total;
        }}
        internal bool Busy {get{return Volatile.Read(ref busy)!=0;}}
        internal ReplayBuffer(VideoPlan settings,string directory,int duration,Action<ReplayResult> completed,int count=DefaultBlocks,Func<string,long> available=null)
        {
            plan=settings;folder=directory;seconds=duration;notify=completed;
            free=available??Disk.Free;
            blocks=new byte[count][];
        }

        byte[] TakeBlock()
        {
            if(spare.Count>0) return spare.Pop();
            ++allocated;return new byte[BlockSize];
        }
        Packet Append(byte[] data,int length,long stamp)
        {
            if(length<=0 || length>(blocks.Length-1)*BlockSize) throw new InvalidDataException("回录帧过大，请降低画质");
            var entry=new Packet{Time=stamp,Offset=cursor,Count=length};
            int copied=0;
            while(copied<length) {
                int index=(int)(cursor/BlockSize%blocks.Length),offset=(int)(cursor%BlockSize);
                int n=Math.Min(length-copied,BlockSize-offset);
                if(blocks[index]==null) blocks[index]=TakeBlock();
                else if(offset==0) {
                    var keep=exporting;
                    if(keep!=null && Volatile.Read(ref keep.Blocks[index])==blocks[index]) {
                        --allocated;blocks[index]=TakeBlock();
                    }
                }
                Buffer.BlockCopy(data,copied,blocks[index],offset,n);
                copied+=n;cursor+=n;
            }
            return entry;
        }
        long ToSound(long frame)
        {
            // Align the first audio packet to the nearest AAC block.
            long unit=(long)plan.Fps*AudioEncoder.Block;
            return (frame*AudioEncoder.Rate+unit/2)/unit*AudioEncoder.Block;
        }
        void Trim()
        {
            // A partial overwrite retires the entire corresponding old block.
            long floor=Math.Max(0,((cursor-1)/BlockSize+1-blocks.Length)*BlockSize);
            while(sound.Count!=0 && sound.Peek().Offset<floor) sound.Dequeue();
            long earliest=end-(long)seconds*plan.Fps;
            while(keys.Count>0 && (keys.First.Value.Offset<floor ||
                (keys.Count>1 && keys.First.Next.Value.Time<=earliest) ||
                (sound.Count>0 && ToSound(keys.First.Value.Time)<sound.Peek().Time))) keys.RemoveFirst();
            long first=keys.Count==0?end:keys.First.Value.Time;
            while(video.Count>0 && video.Peek().Time<first) video.Dequeue();
            long start=ToSound(first);
            while(sound.Count>0 && sound.Peek().Time<start) sound.Dequeue();
            long at=video.Count==0?cursor:video.Peek().Offset;
            if(sound.Count>0) at=Math.Min(at,sound.Peek().Offset);
            // A short or static clip can fit in a handful of pages. Recycle
            // whole pages as soon as both tracks have moved past them, even
            // before wrapping. Never recycle a page held by a pending save.
            oldestBlock=Math.Max(oldestBlock,floor/BlockSize);
            while(oldestBlock<at/BlockSize) {
                int index=(int)(oldestBlock++%blocks.Length);
                var page=blocks[index];
                if(page==null) continue;
                blocks[index]=null;
                var keep=exporting;
                if(keep!=null && Volatile.Read(ref keep.Blocks[index])==page) --allocated;
                else spare.Push(page);
            }
            Interlocked.Exchange(ref bytes,cursor-at);
            Interlocked.Exchange(ref buffered,plan.Time(end-first));
        }
        internal void Video(byte[] data,int length,long frame)
        {
            if(frame<end) throw new InvalidDataException("回录时间戳错误");
            int mark=Movie.StartCode(data,0,length);
            bool key=false,found=false;
            while(mark+3<length) {
                int value=data[mark+3];
                int type=plan.Hevc?(value>>1)&63:value&31;
                if(Movie.IsPicture(type,plan.Hevc)) {
                    found=true;key=Movie.IsKey(type,plan.Hevc);
                    if(prefix==null && key) {
                        // Some drivers include SPS/PPS only at stream start.
                        if(mark>1024*1024) throw new InvalidDataException("回录编码参数过长");
                        prefix=new byte[mark];
                        Buffer.BlockCopy(data,0,prefix,0,mark);
                    }
                    break;
                }
                mark=Movie.StartCode(data,mark+3,length);
            }
            if(!found || prefix==null) throw new InvalidDataException("无法读取编码器返回的回录画面");
            var packet=Append(data,length,frame);
            if(key) keys.AddLast(packet);
            video.Enqueue(packet);end=frame+1;Trim();
        }
        internal void Audio(byte[] data,int length,long sample)
        {
            if(sample!=audioEnd || !plan.Sound) throw new InvalidDataException("回录声音时间戳错误");
            sound.Enqueue(Append(data,length,sample));
            audioEnd=sample+AudioEncoder.Block;
            Trim();
        }

        internal bool Request(long through)
        {
            if(Interlocked.CompareExchange(ref busy,1,0)!=0) return false;
            Interlocked.Exchange(ref wanted,Math.Max(1,through));return true;
        }
        internal void Service(bool flush)
        {
            long through=Interlocked.Read(ref wanted);
            if(through<0 || (!flush && (end<through || (plan.Sound && audioEnd<ToSound(through))))) return;
            Interlocked.Exchange(ref wanted,-1);
            through=Math.Min(end,through);
            if(keys.Count==0 || keys.First.Value.Time>=through ||
               (plan.Sound && (sound.Count==0 || sound.Peek().Time>=ToSound(through)))) {
                Complete(new ReplayResult{Error="回录还没有准备好，请稍后再保存"});return;
            }
            var job=new Snapshot { First=keys.First.Value.Time,End=through,Stamp=DateTime.Now,
                LowBlock=oldestBlock,Video=video.ToArray(),Audio=sound.ToArray(),
                Blocks=(byte[][])blocks.Clone() };
            exporting=job;
            writer=new Thread(()=>Save(job)){Name="Rossi highlight",IsBackground=false,Priority=ThreadPriority.BelowNormal};
            writer.Start();
        }
        static void Read(byte[][] pages,Packet packet,ref byte[] destination,int offset)
        {
            int need=packet.Count+offset;
            if(destination.Length<need) destination=new byte[need];
            long position=packet.Offset;
            for(int i=offset;i<need;) {
                int number=(int)(position/BlockSize%pages.Length),p=(int)(position%BlockSize);
                int n=Math.Min(BlockSize-p,need-i);
                Buffer.BlockCopy(pages[number],p,destination,i,n);
                position+=n;i+=n;
            }
        }
        // Release complete pages as each track is consumed. A slow device
        // can hold at most one extra generation, even during a long flush.
        static void ReleaseReadPages(Snapshot job,int videoIndex,int audioIndex)
        {
            long at=videoIndex<job.Video.Length?job.Video[videoIndex].Offset:long.MaxValue;
            if(audioIndex<job.Audio.Length) at=Math.Min(at,job.Audio[audioIndex].Offset);
            if(at==long.MaxValue) {Array.Clear(job.Blocks,0,job.Blocks.Length);return;}
            while(job.LowBlock<at/BlockSize) {
                int index=(int)(job.LowBlock++%job.Blocks.Length);
                Volatile.Write(ref job.Blocks[index],null);
            }
        }
        void Save(Snapshot job)
        {
            var result=new ReplayResult();
            string file=null;
            try {
                if(!Disk.CanExport(free(folder))) throw new IOException("空间不足");
                using(var stream=Clips.Create(folder,job.Stamp,true)) {
                    file=stream.Name;
                    var movie=new Movie(stream,plan);
                    var temp=new byte[4096];
                    int a=0;long offset=0;
                    for(int i=0;i<job.Video.Length;i++) {
                        var p=job.Video[i];
                        if(p.Time>=job.End) break;
                        while(a<job.Audio.Length && job.Audio[a].Time<ToSound(p.Time)) {
                            var item=job.Audio[a++];
                            Read(job.Blocks,item,ref temp,0);
                            movie.Audio(temp,item.Count,offset);offset+=AudioEncoder.Block;
                        }
                        int extra=p.Time==job.First?prefix.Length:0;
                        Read(job.Blocks,p,ref temp,extra);
                        if(extra>0) Buffer.BlockCopy(prefix,0,temp,0,extra);
                        ReleaseReadPages(job,i+1,a);
                        movie.Video(temp,p.Count+extra,p.Time-job.First);
                    }
                    while(a<job.Audio.Length && job.Audio[a].Time<ToSound(job.End)) {
                        var item=job.Audio[a++];
                        Read(job.Blocks,item,ref temp,0);
                        movie.Audio(temp,item.Count,offset);offset+=AudioEncoder.Block;
                    }
                    Array.Clear(job.Blocks,0,job.Blocks.Length);
                    movie.Finish(job.End-job.First);
                    result.Path=file;result.Duration=plan.Time(job.End-job.First);result.Frames=movie.Frames;result.Bytes=stream.Length;
                }
            } catch(Exception ex) {
                result.Path=null;
                result.Error=ex is IOException || ex is UnauthorizedAccessException?
                    "回录片段未保存，请检查目录和可用空间":"回录保存失败，"+ex.Message;
                if(file!=null) try {if(new FileInfo(file).Length==0) File.Delete(file);}catch(Exception){}
            }
            Complete(result);
        }
        void Complete(ReplayResult result)
        {
            exporting=null;
            if(notify!=null) notify(result);
            Volatile.Write(ref busy,0);
        }
        internal void Wait() {if(writer!=null) writer.Join();}
        public void Dispose()
        {
            Wait();
            Array.Clear(blocks,0,blocks.Length);
            video.Clear();sound.Clear();keys.Clear();spare.Clear();allocated=0;
        }
    }
}
