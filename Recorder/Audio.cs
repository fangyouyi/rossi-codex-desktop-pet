using System;
using System.Runtime.InteropServices;

namespace Rossi.Recording
{
    internal struct Wave
    {
        internal readonly int Rate,Channels,Bits,Align;
        readonly bool floating;
        internal Wave(int rate,int channels,int bits,bool fp)
        {
            if(rate<8000 || rate>384000 || channels<1 || channels>32 ||
               (fp? bits!=32 : bits!=16 && bits!=24 && bits!=32))
                throw new NotSupportedException("当前音频设备格式不受支持，请在 Windows 中选择常用采样率");
            Rate=rate; Channels=channels; Bits=bits; floating=fp; Align=channels*(bits/8);
        }
        internal static Wave From(IntPtr p)
        {
            int kind=(ushort)Marshal.ReadInt16(p,0);
            if(kind==65534 && Marshal.ReadInt16(p,16)>=22) kind=Marshal.ReadInt32(p,24);
            if(kind!=1 && kind!=3) throw new NotSupportedException("设备未提供 PCM 音频");
            var format=new Wave(Marshal.ReadInt32(p,4),Marshal.ReadInt16(p,2),Marshal.ReadInt16(p,14),kind==3);
            if(format.Align!=Marshal.ReadInt16(p,12)) throw new NotSupportedException("设备的采样格式异常");
            return format;
        }
        unsafe float Channel(byte* data,int channel)
        {
            if(floating) return ((float*)data)[channel];
            if(Bits==16) return ((short*)data)[channel]*(1f/32768);
            if(Bits==32) return ((int*)data)[channel]*(1f/2147483648);
            byte* p=data+channel*3;
            return ((p[2]<<24)|(p[1]<<16)|(p[0]<<8))*(1f/2147483648);
        }
        internal unsafe void Read(byte* p,out float left,out float right)
        {
            left=Channel(p,0); right=Channels==1?left:Channel(p,1);
            if(Channels<=2) return;
            if(Channels==3 || Channels>=5) {
                float center=Channel(p,2)*.7071f;
                left+=center;right+=center;
            }
            // Surround pairs. Omit LFE when folding to stereo.
            int back=Channels==4?2:Channels==5?3:4;
            for(int i=back;i+1<Channels;i+=2) {
                left+=Channel(p,i)*.5f;
                right+=Channel(p,i+1)*.5f;
            }
            left*=.65f; right*=.65f;
        }
    }

    // WASAPI packet timestamps share QPC with the video clock. A small fixed
    // ring bridges irregular packet arrivals and the AAC encoder block size.
    // Silence in loopback often means no packets at all.
    internal sealed class AudioLane
    {
        const int Rate=AudioEncoder.Rate;
        const int Capacity=65536, Mask=Capacity-1;
        readonly float[] ring=new float[Capacity*2];
        readonly float gain;
        long epoch,origin,next,discard;
        internal AudioLane(int volume) {gain=volume*.01f;}
        internal void Reset(long qpc,long position)
        {
            epoch=qpc; origin=next=discard=position;
            Array.Clear(ring,0,ring.Length);
        }
        internal unsafe void Append(IntPtr data,int frames,Wave format,long qpc,bool silent)
        {
            if(frames<1 || frames>format.Rate*2) return;
            long t=qpc-epoch;
            long at=origin+(t*Rate+VideoPlan.Second/2)/VideoPlan.Second;
            int count=(int)(((long)frames*Rate+format.Rate/2)/format.Rate);
            if(Math.Abs(at-next)<Rate/400) at=next;
            // Drop packets from before resume or a previous hardware epoch.
            if(at+count<=discard || at>=discard+Capacity) return;
            int begin=(int)Math.Max(0,discard-at);
            int end=(int)Math.Min(count,discard+Capacity-at);
            bool valid=data!=IntPtr.Zero && !silent;
            byte* bytes=(byte*)data;
            for(int i=begin;i<end;i++) {
                int index=2*((int)(at+i)&Mask);
                float l=0,r=0;
                if(valid) {
                    if(format.Rate==Rate) {
                        format.Read(bytes+i*format.Align,out l,out r);
                    } else {
                        double pos=i*(double)format.Rate/Rate;
                        int offset=Math.Min((int)pos,frames-1);
                        float a,b;
                        format.Read(bytes+offset*format.Align,out l,out r);
                        format.Read(bytes+Math.Min(offset+1,frames-1)*format.Align,out a,out b);
                        l+=(a-l)*(float)(pos-offset); r+=(b-r)*(float)(pos-offset);
                    }
                }
                ring[index]=gain*l;
                ring[index+1]=gain*r;
            }
            next=at+count;
        }
        internal void AddTo(float[] mix,long start,int count)
        {
            for(int i=0;i<count;i++) {
                int j=2*((int)(start+i)&Mask);
                mix[i*2]+=ring[j];mix[i*2+1]+=ring[j+1];
                ring[j]=ring[j+1]=0;
            }
            discard=start+count;
        }
    }

    internal interface IAudioFeed : IDisposable
    {
        void Start(long qpc,long sample);
        void Pump();
        void AddTo(float[] samples,long offset,int count);
        void Stop();
    }

    // If a headphone, speaker or microphone disappears mid-session, leave
    // that input silent and retry it without dropping the other tracks.
    // Keep first-open errors visible rather than silently starting muted.
    internal sealed class RecoveringInput : IAudioFeed
    {
        readonly Func<IAudioFeed> open;
        readonly Func<long> clock;
        readonly Action<bool> report;
        IAudioFeed feed;
        bool offline,running,began;
        long origin,epoch,retry;
        internal RecoveringInput(Func<IAudioFeed> create,Action<bool> notify,Func<long> now=null)
        {
            open=create;report=notify;clock=now??(()=>FrameTimer.Now);
            feed=open();
        }
        public void Start(long qpc,long position)
        {
            origin=position;epoch=qpc;running=true;
            if(feed==null){retry=0;Pump();return;}
            try {feed.Start(qpc,position);began=true;}
            catch(COMException){if(!began)throw;Disconnect();}
        }
        void Disconnect()
        {
            if(feed!=null){feed.Dispose();feed=null;}
            retry=clock()+2*VideoPlan.Second;
            if(!offline){offline=true;report(true);}
        }
        public void Pump()
        {
            if(!running) return;
            try {
                if(feed==null) {
                    if(clock()<retry) return;
                    feed=open();
                    long now=clock();
                    feed.Start(now,origin+Math.Max(0,now-epoch)*AudioEncoder.Rate/VideoPlan.Second);
                }
                feed.Pump();
                if(offline){offline=false;report(false);}
            } catch(COMException) {Disconnect();}
              catch(NotSupportedException) {Disconnect();}
              catch(TimeoutException) {Disconnect();}
        }
        public void AddTo(float[] samples,long offset,int count)
        {
            if(feed!=null) feed.AddTo(samples,offset,count);
        }
        public void Stop(){running=false;if(feed!=null)feed.Stop();}
        public void Dispose(){if(feed!=null)feed.Dispose();feed=null;}
    }

    internal sealed class AudioMix : IDisposable
    {
        readonly IAudioFeed first,second;
        readonly AudioEncoder encoder;
        readonly float[] mix=new float[AudioEncoder.Block*2];
        readonly short[] pcm=new short[AudioEncoder.Block*2];
        long cursor;
        int partial;
        bool running;
        internal AudioMix(IAudioFeed a,IAudioFeed b,Action<byte[],int,long> packet)
        {
            first=a; second=b;
            encoder=new AudioEncoder(packet);
        }
        internal void Start(long baseline)
        {
            running=true;
            if(first!=null) first.Start(baseline,cursor);
            if(second!=null) second.Start(baseline,cursor);
        }
        internal static short Quantize(float sample)
        {
            if(float.IsNaN(sample)) return 0;
            if(sample>=.99996948f) return 32767;
            if(sample<=-1f) return -32768;
            return (short)(sample*32768);
        }
        internal void Update(long elapsed,bool stop)
        {
            if(!running) return;
            if(first!=null) first.Pump();
            if(second!=null) second.Pump();
            long end=elapsed*AudioEncoder.Rate/VideoPlan.Second-(stop?0:4800); // 100 ms jitter margin
            while(cursor<end) {
                int n=(int)Math.Min(end-cursor,AudioEncoder.Block-partial);
                if(!stop && n+partial<AudioEncoder.Block) break;
                Array.Clear(mix,0,n*2);
                if(first!=null) first.AddTo(mix,cursor,n);
                if(second!=null) second.AddTo(mix,cursor,n);
                for(int i=0;i<n*2;i++) pcm[partial*2+i]=Quantize(mix[i]);
                partial+=n;cursor+=n;
                if(partial==AudioEncoder.Block) {encoder.Write(pcm);partial=0;}
            }
            if(stop) {
                if(first!=null) first.Stop();
                if(second!=null) second.Stop();
                running=false;
            }
        }
        internal void Finish()
        {
            if(partial!=0) {
                Array.Clear(pcm,partial*2,pcm.Length-partial*2);
                encoder.Write(pcm);partial=0;
            }
            encoder.Finish();
        }
        public void Dispose()
        {
            if(first!=null) first.Dispose();
            if(second!=null) second.Dispose();
            encoder.Dispose();
        }
    }
}
