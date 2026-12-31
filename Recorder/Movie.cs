using System;
using System.IO;
using System.Collections.Generic;

namespace Rossi.Recording
{
    // ISO BMFF, AVC or HEVC without reordered pictures, AAC-LC stereo. During capture
    // the file is a valid fragmented MP4. On close, write a classic sample
    // index and commit a single 64-bit mdat header over the fragment boxes.
    // Never copy a whole movie or keep all its samples in RAM.
    internal sealed class Movie
    {
        readonly FileStream output;
        readonly VideoPlan plan;
        readonly Track video=new Track(1);
        readonly Track sound;
        byte[] vps,sps,pps;
        long slot,previous=-1;
        bool finished;
        internal int Parts {get;private set;}
        internal int Frames {get;private set;}
        internal long TotalBytes {get {return output.Position+video.Data.Length+(sound==null?0:sound.Data.Length);}}
        internal Movie(FileStream file,VideoPlan options)
        {
            output=file;
            plan=options;
            if(options.Sound) sound=new Track(2);
        }

        internal static int StartCode(byte[] b,int from,int end)
        {
            // Search Annex B for 00 00 01. Four-byte start codes are handled
            // by stripping trailing zero bytes from the preceding NAL.
            for(int i=from+2;i<end;) {
                if(b[i]>1) i+=3;
                else if(b[i]==1 && b[i-1]==0 && b[i-2]==0) return i-2;
                else i++;
            }
            return end;
        }
        internal static bool IsPicture(int type,bool hevc){return hevc?type<=31:type==1 || type==5;}
        internal static bool IsKey(int type,bool hevc){return hevc?type>=16 && type<=21:type==5;}
        internal void Video(byte[] bytes,int length,long frame)
        {
            if(finished || frame<=previous) throw new InvalidDataException("视频时间戳不连续");
            int start=StartCode(bytes,0,length);
            bool added=false;
            while(start<length) {
                int pos=start+3;
                start=StartCode(bytes,pos,length);
                int end=start;
                while(end>pos && bytes[end-1]==0) --end;
                if(pos==end) continue;
                int type=plan.Hevc?(bytes[pos]>>1)&63:bytes[pos]&31;
                if(plan.Hevc?type>=32 && type<=34:type==7 || type==8) {
                    if(type==32) Parameters(ref vps,bytes,pos,end-pos);
                    else if(type==7 || type==33) Parameters(ref sps,bytes,pos,end-pos);
                    else Parameters(ref pps,bytes,pos,end-pos);
                    continue;
                }
                if(!IsPicture(type,plan.Hevc)) continue;
                bool key=IsKey(type,plan.Hevc);
                if(!added) {
                    if(previous<0) {
                        if(sps==null || sps.Length<4 || pps==null || (plan.Hevc && vps==null) || !key)
                            throw new InvalidDataException("编码器没有返回标准的 "+plan.Codec+" 关键帧");
                        Begin();
                    } else {
                        video.CompleteSample(frame-previous);
                        // Bound the live data even if a driver ignores GOP hints.
                        if(key || video.Data.Length>=8*1024*1024 || video.Count>=plan.Fps*3) FlushPart();
                    }
                    if(video.Count==0) video.Key=key;
                    previous=frame; added=true; ++Frames;
                }
                int n=end-pos;
                video.WriteLength(n);
                video.Data.Write(bytes,pos,n);
            }
            if(!added) throw new InvalidDataException("不支持的 "+plan.Codec+" 帧格式");
        }
        static void Parameters(ref byte[] dest,byte[] src,int start,int count)
        {
            if(dest!=null) return;
            if(count>65535 || count<2) throw new InvalidDataException("视频编码参数长度错误");
            dest=new byte[count];Buffer.BlockCopy(src,start,dest,0,count);
        }
        internal void Audio(byte[] bytes,int length,long sample)
        {
            if(finished || sound==null || sample!=sound.End) throw new InvalidDataException("声音时间戳不连续");
            sound.Data.Write(bytes,0,length);
            sound.CompleteSample(AudioEncoder.Block);
            if(sound.Data.Length>2*1024*1024) throw new IOException("画面编码停滞，已停止录制");
        }
        void Begin()
        {
            var box=new Boxes(output);
            long f=box.Begin("ftyp");
            box.Id("isom");box.U32(512);box.Id("isom");box.Id("iso6");box.Id(plan.Hevc?"hvc1":"avc1");box.Id("mp41");
            box.End(f);
            slot=box.Position;
            box.U32(16);box.Id("free");box.U64(0);
            using(var header=new MemoryStream()) {
                Header(new Boxes(header),null);
                output.Write(header.GetBuffer(),0,(int)header.Length);
            }
        }
        void FlushPart()
        {
            if(video.Count==0) return;
            bool audio=sound!=null && sound.Count!=0;
            using(var scratch=new MemoryStream(8192)) {
                var b=new Boxes(scratch);
                long root=b.Begin("moof");
                long h=b.Full("mfhd",0);
                b.U32(++Parts);b.End(h);
                video.Fragment(b);if(audio) sound.Fragment(b);
                b.End(root);
                long payload=b.Position+8;
                long offset=output.Position;
                video.Offset(b,offset,payload);
                if(audio) sound.Offset(b,offset,payload+video.Data.Length);
                output.Write(scratch.GetBuffer(),0,(int)scratch.Length);
                var data=new Boxes(output);
                data.U32(8+video.Data.Length+(audio?sound.Data.Length:0));data.Id("mdat");
                video.Commit(output);if(audio) sound.Commit(output);
                output.Flush();
            }
        }
        internal void Finish(long endFrame)
        {
            if(finished) return;
            finished=true;
            if(previous<0) return;
            video.CompleteSample(Math.Max(1,endFrame-previous));
            FlushPart();
            if(sound!=null && sound.Chunks.Count==0) throw new InvalidDataException("未收到可用的音频数据");
            long end=output.Position;
            using(var reader=new FileStream(output.Name,FileMode.Open,FileAccess.Read,FileShare.ReadWrite,4096,FileOptions.RandomAccess))
                Header(new Boxes(output),reader);
            long tail=output.Position;
            // Until this final commit the earlier moov+moof chain remains
            // addressable, including during a partial index write.
            var box=new Boxes(output);
            output.Position=slot+8; box.U64(end-slot); output.Flush(true);
            output.Position=slot; box.U64(0x000000016d646174L); // 1, 'mdat'
            output.Flush(true);
            output.Position=tail;
        }

        void Header(Boxes b,FileStream reader)
        {
            bool fragment=reader==null;
            long duration=fragment?0:video.Milliseconds(plan.Fps);
            if(!fragment && sound!=null) duration=Math.Max(duration,sound.Milliseconds(AudioEncoder.Rate));
            long root=b.Begin("moov");
            long mv=b.Full("mvhd",0x1000000);
            b.Zeros(16);b.U32(1000);b.U64(duration);
            b.U32(65536);b.U16(256);b.Zeros(10);b.Matrix();b.Zeros(24);b.U32(sound==null?2:3);b.End(mv);
            WriteTrack(b,video,reader);
            if(sound!=null) WriteTrack(b,sound,reader);
            if(fragment) {
                long mvex=b.Begin("mvex");
                video.Defaults(b);
                if(sound!=null) sound.Defaults(b);
                b.End(mvex);
            }
            b.End(root);
        }
        void WriteTrack(Boxes b,Track t,FileStream reader)
        {
            bool isVideo=t==video, fragment=reader==null;
            int rate=isVideo?plan.Fps:AudioEncoder.Rate;
            long trak=b.Begin("trak"),tk=b.Full("tkhd",0x1000007);
            b.Zeros(16);b.U32(t.Id);b.U32(0);b.U64(fragment?0:t.Milliseconds(rate));
            b.Zeros(12);b.U16(isVideo?0:256);b.U16(0);b.Matrix();
            b.U32(isVideo?plan.Size.Width<<16:0);b.U32(isVideo?plan.Size.Height<<16:0);b.End(tk);
            long mdia=b.Begin("mdia"),md=b.Full("mdhd",0x1000000);
            b.Zeros(16);b.U32(rate);b.U64(fragment?0:t.End);b.U16(0x55c4);b.U16(0);b.End(md);
            long handler=b.Full("hdlr",0);
            b.U32(0);b.Id(isVideo?"vide":"soun");b.Zeros(12);b.Id(isVideo?(plan.Hevc?"HEVC":"AVC "):"AAC ");b.U8(0);b.End(handler);
            long minf=b.Begin("minf");
            long mh=b.Full(isVideo?"vmhd":"smhd",isVideo?1:0);b.Zeros(isVideo?8:4);b.End(mh);
            long dinf=b.Begin("dinf"),dref=b.Full("dref",0);
            b.U32(1);b.End(b.Full("url ",1));b.End(dref);b.End(dinf);
            long stbl=b.Begin("stbl"),stsd=b.Full("stsd",0);
            b.U32(1);
            if(isVideo) Picture(b);else Aac(b);
            b.End(stsd);
            t.Index(b,reader);
            b.End(stbl);b.End(minf);b.End(mdia);b.End(trak);
        }
        void Picture(Boxes b)
        {
            long entry=b.Begin(plan.Hevc?"hvc1":"avc1");
            b.Zeros(6);b.U16(1);b.Zeros(16);b.U16(plan.Size.Width);b.U16(plan.Size.Height);
            b.U32(0x480000);b.U32(0x480000);b.U32(0);b.U16(1);b.Zeros(32);b.U16(24);b.U16(65535);
            if(plan.Hevc) Hevc(b); else Avc(b);
            long color=b.Begin("colr");b.Id("nclx");b.U16(1);b.U16(1);b.U16(1);b.U8(0);b.End(color);
            b.End(entry);
        }
        void Avc(Boxes b)
        {
            long setup=b.Begin("avcC");
            b.U8(1);b.U8(sps[1]);b.U8(sps[2]);b.U8(sps[3]);b.U8(255);b.U8(225);
            b.U16(sps.Length);b.Bytes(sps);
            b.U8(1);b.U16(pps.Length);b.Bytes(pps);
            if(sps[1]==100) {b.U8(253);b.U8(248);b.U8(248);b.U8(0);}
            b.End(setup);
        }
        void Hevc(Boxes b)
        {
            // Main 8-bit 4:2:0. The first 12 profile_tier_level bytes are
            // shared with hvcC after removal of SPS emulation prevention.
            long setup=b.Begin("hvcC");
            b.U8(1);
            int copied=0,zeros=0;
            for(int i=3;i<sps.Length && copied<12;i++) {
                int value=sps[i];
                if(zeros>=2 && value==3){zeros=0;continue;}
                zeros=value==0?zeros+1:0;
                b.U8(value);++copied;
            }
            if(copied!=12) throw new InvalidDataException("显卡返回的 H.265 参数不完整");
            int layers=((sps[2]>>1)&7)+1;
            b.U16(0xf000);b.U8(0xfc);b.U8(0xfd);b.U8(0xf8);b.U8(0xf8);
            b.U16(0);b.U8((layers<<3)|((sps[2]&1)<<2)|3);
            b.U8(3);
            foreach(var nal in new[]{vps,sps,pps}) {
                b.U8(0x80|((nal[0]>>1)&63));b.U16(1);b.U16(nal.Length);b.Bytes(nal);
            }
            b.End(setup);
        }
        static void Aac(Boxes b)
        {
            long entry=b.Begin("mp4a");
            b.Zeros(6);b.U16(1);b.Zeros(8);b.U16(2);b.U16(16);b.U32(0);b.U16(AudioEncoder.Rate);b.U16(0);
            long setup=b.Full("esds",0);
            b.U8(3);b.U8(25);b.U16(2);b.U8(0);
            b.U8(4);b.U8(17);b.U8(0x40);b.U8(0x15);b.U8(0);b.U16(4096);
            b.U32(192000);b.U32(192000);
            b.U8(5);b.U8(2);b.U16(0x1190); // AudioSpecificConfig LC, 48kHz, stereo
            b.U8(6);b.U8(1);b.U8(2);
            b.End(setup);b.End(entry);
        }

        struct Chunk { internal long Offset,Sizes; internal int Count,First; internal bool Key; }
        struct Run { internal int Count,Delta; }
        sealed class Track
        {
            internal readonly int Id;
            internal readonly MemoryStream Data=new MemoryStream();
            internal readonly List<Chunk> Chunks=new List<Chunk>();
            readonly List<int> lengths=new List<int>(),durations=new List<int>();
            readonly List<Run> runs=new List<Run>();
            internal long End;
            internal bool Key=true;
            int committed,lastSize;
            long begin,offsetPos,sizesPos;
            internal int Count {get{return lengths.Count;}}
            internal Track(int id){Id=id;}
            internal long Milliseconds(int rate){return (End*1000+rate-1)/rate;}
            internal void WriteLength(int n)
            {
                Data.WriteByte((byte)(n>>24));Data.WriteByte((byte)(n>>16));Data.WriteByte((byte)(n>>8));Data.WriteByte((byte)n);
            }
            internal void CompleteSample(long duration)
            {
                int delta=checked((int)duration);
                if(delta<1 || Data.Length==lastSize) throw new InvalidDataException("媒体数据不完整");
                lengths.Add((int)Data.Length-lastSize);lastSize=(int)Data.Length;
                durations.Add(delta);End+=delta;
                int i=runs.Count-1;
                if(i>=0 && runs[i].Delta==delta) {
                    var r=runs[i];++r.Count;runs[i]=r;
                } else runs.Add(new Run{Count=1,Delta=delta});
            }
            internal void Defaults(Boxes b)
            {
                long trex=b.Full("trex",0);
                b.U32(Id);b.U32(1);b.U32(Id==1?1:1024);b.U32(0);b.U32(Id==1?0x1010000:0x2000000);
                b.End(trex);
            }
            internal void Fragment(Boxes b)
            {
                long traf=b.Begin("traf"),tfhd=b.Full("tfhd",0x20028);
                b.U32(Id);b.U32(Id==1?1:1024);b.U32(Id==1?0x1010000:0x2000000);b.End(tfhd);
                long tfdt=b.Full("tfdt",0x1000000);b.U64(begin);b.End(tfdt);
                long trun=b.Full("trun",Id==1?0x305:0x201);
                b.U32(Count);offsetPos=b.Position;b.U32(0);
                if(Id==1) b.U32(Key?0x2000000:0x1010000);
                sizesPos=b.Position;
                for(int n=0;n<Count;n++) {
                    if(Id==1) b.U32(durations[n]);
                    b.U32(lengths[n]);
                }
                b.End(trun);b.End(traf);
            }
            internal void Offset(Boxes b,long pos,long payload)
            {
                b.Patch(offsetPos,payload);
                Chunks.Add(new Chunk{Offset=pos+payload,Sizes=pos+sizesPos,First=committed+1,Count=Count,Key=Key});
            }
            internal void Commit(Stream output)
            {
                output.Write(Data.GetBuffer(),0,(int)Data.Length);
                Data.SetLength(0);
                committed+=Count; begin=End; lastSize=0;
                lengths.Clear();durations.Clear();
            }
            internal void Index(Boxes b,FileStream reader)
            {
                bool full=reader!=null;
                long times=b.Full("stts",0);
                b.U32(full?runs.Count:0);
                if(full) foreach(var r in runs) {b.U32(r.Count);b.U32(r.Delta);}
                b.End(times);
                if(full && Id==1) {
                    long sync=b.Full("stss",0);int count=0;
                    foreach(var chunk in Chunks) if(chunk.Key) ++count;
                    b.U32(count);foreach(var chunk in Chunks) if(chunk.Key) b.U32(chunk.First);
                    b.End(sync);
                }
                long groups=b.Full("stsc",0);
                b.U32(full?Chunks.Count:0);
                if(full) for(int i=0;i<Chunks.Count;i++) {b.U32(i+1);b.U32(Chunks[i].Count);b.U32(1);}
                b.End(groups);
                long sizes=b.Full("stsz",0);
                b.U32(0);b.U32(full?committed:0);
                if(full) {
                    // Read just the tiny trun tables, not the media payload.
                    // At 60 fps / 2 s per GOP we retain ~1800 chunk offsets
                    // per hour, not 216,000 individual frame records.
                    byte[] scratch=new byte[8192];
                    int stride=Id==1?8:4;
                    foreach(var chunk in Chunks) {
                        reader.Position=chunk.Sizes;
                        int bytes=chunk.Count*stride;
                        if(scratch.Length<bytes) scratch=new byte[bytes];
                        for(int done=0;done<bytes;) {
                            int got=reader.Read(scratch,done,bytes-done);
                            if(got==0) throw new EndOfStreamException();
                            done+=got;
                        }
                        for(int j=stride-4;j<bytes;j+=stride) b.Four(scratch,j);
                    }
                }
                b.End(sizes);
                long offsets=b.Full("co64",0);b.U32(full?Chunks.Count:0);
                if(full) foreach(var chunk in Chunks) b.U64(chunk.Offset);
                b.End(offsets);
            }
        }

        sealed class Boxes
        {
            readonly Stream stream;
            readonly byte[] zero=new byte[32];
            internal Boxes(Stream sink){stream=sink;}
            internal long Position {get{return stream.Position;}}
            internal void U8(int n){stream.WriteByte((byte)n);}
            internal void U16(int n){U8(n>>8);U8(n);}
            internal void U32(long n){U16((int)(n>>16));U16((int)n);}
            internal void U64(long n){U32(n>>32);U32(n);}
            internal void Id(string id){foreach(char c in id) U8(c);}
            internal void Zeros(int count){stream.Write(zero,0,count);}
            internal void Bytes(byte[] data){stream.Write(data,0,data.Length);}
            internal void Four(byte[] data,int pos){stream.Write(data,pos,4);}
            internal void Matrix(){U32(65536);Zeros(12);U32(65536);Zeros(12);U32(0x40000000);}
            internal long Begin(string type){long at=Position;U32(0);Id(type);return at;}
            internal long Full(string type,int flags){long pos=Begin(type);U32(flags);return pos;}
            internal void Patch(long pos,long value){long end=Position;stream.Position=pos;U32(value);stream.Position=end;}
            internal void End(long pos){Patch(pos,Position-pos);}
        }
    }
}
