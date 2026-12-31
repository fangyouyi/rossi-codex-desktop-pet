using System;
using System.IO;
using System.Runtime.InteropServices;

namespace Rossi.Recording
{
    internal static partial class Tests
    {
        sealed class FailingAudio : IAudioFeed
        {
            internal bool Fail,Disposed,Active;
            internal long StartAt;
            public void Start(long qpc,long sample){StartAt=sample;Active=true;}
            public void Pump(){if(Fail) throw new COMException("fixture endpoint lost",unchecked((int)0x88890004));}
            public void AddTo(float[] data,long offset,int frames){if(Active)data[0]+=.25f;}
            public void Stop(){Active=false;}
            public void Dispose(){Stop();Disposed=true;}
        }
        static void AudioRecoveryTests()
        {
            long time=20*VideoPlan.Second;
            var first=new FailingAudio();var replacement=new FailingAudio();
            int attempts=0;bool outage=false;
            var samples=new float[2048];
            using(var source=new RecoveringInput(()=>{
                ++attempts;
                if(attempts==2) throw new COMException("still missing");
                return attempts==1?first:replacement;
            },down=>outage=down,()=>time)){
                source.Start(time,1234);source.Pump();
                source.AddTo(samples,1234,1024);Check(samples[0]==.25f,"feed initially audible");
                first.Fail=true;
                source.Pump();source.Pump();
                Check(outage && attempts==1 && first.Disposed,"release invalidated source and back off");
                source.AddTo(samples,2258,1024);Check(samples[0]==.25f,"silence while disconnected");
                time+=VideoPlan.Second*3;source.Pump();Check(outage && attempts==2,"defer if absent");
                time+=VideoPlan.Second*3;source.Pump();
                Check(!outage && replacement.StartAt==1234+6*48000,"reconnect on the same timeline");
                source.AddTo(samples,replacement.StartAt,1024);Check(samples[0]==.5f,"sound returns");
                source.Stop();Check(!replacement.Active,"pause stops replacement");
            }
            Check(replacement.Disposed,"replacement released");
            bool startupError=false;
            try {using(var source=new RecoveringInput(()=>{throw new COMException("missing at start");},x=>{})) {}}
            catch(COMException) {startupError=true;}
            Check(startupError,"initial device errors are reported before recording");
        }
        static partial void RunAudio(string which,ref bool ran)
        {
            if(which=="appaudio") {
                ran=true;
                Exception error=null;
                var test=new System.Threading.Thread(()=>{
                    try {
                        using(var process=System.Diagnostics.Process.GetCurrentProcess())
                        using(var device=new AudioDevice(false,100,process.Id)) {
                            Check(device.Format.Rate==48000 && device.Format.Channels==2,"application audio format");
                            var data=new float[2048];
                            for(int cycle=0;cycle<2;cycle++) {
                                device.Start(FrameTimer.Now,0);
                                for(int i=0;i<18;i++) {
                                    System.Threading.Thread.Sleep(15);
                                    device.Pump();
                                }
                                device.AddTo(data,0,1024);
                                device.Stop();
                                double peak=0;
                                foreach(float x in data) peak=Math.Max(peak,Math.Abs(x));
                                Console.WriteLine("Silent test process peak {0}",peak);
                                Check(peak==0,"no other applications heard by the silent test");
                            }
                            Console.WriteLine("PASS app-only WASAPI loopback and resume on our own silent test process");
                        }
                    } catch(Exception e){error=e;}
                });
                test.SetApartmentState(System.Threading.ApartmentState.MTA); test.Start();
                Check(test.Join(7000),"activation timeout");
                if(error!=null) throw new Exception("application WASAPI activation",error);
                return;
            }
            if(which=="device") {
                ran=true;
                using(var speaker=new AudioDevice(false,100)) {
                    Console.WriteLine("WASAPI render endpoint {0} Hz, {1} channel(s), {2} bits. Not started.",speaker.Format.Rate,speaker.Format.Channels,speaker.Format.Bits);
                    Check(speaker.Format.Rate>0,"default speakers can negotiate loopback");
                }
                return;
            }
            if(which!="audio" && which!="unit") return;
            AudioRecoveryTests();
            unsafe {
            var ring=new AudioLane(100);
            var pulse=new short[441];
            for(int i=0;i<pulse.Length;i++) pulse[i]=16384;
            var format=new Wave(44100,1,16,false);
            var zero=100*VideoPlan.Second;
            ring.Reset(zero,0);
            var mix=new float[4800];
            fixed(short* p=pulse) {
                ring.Append((IntPtr)p,pulse.Length,format,zero+100000,false);
                ring.Append((IntPtr)p,pulse.Length,format,zero+300000,false);
            }
            ring.AddTo(mix,0,2400);
            Check(mix[0]==0 && mix[959]==0 && mix[960]==.5f && mix[1919]==.5f && mix[1920]==0,"44.1k mono becomes 48k stereo");
            Check(mix[2879]==0 && mix[2880]==.5f && mix[3840]==0,"silent gap preserves time");
            Array.Clear(mix,0,mix.Length);
            ring.AddTo(mix,0,2400);
            Check(Array.TrueForAll(mix,x=>x==0),"no stale samples on ring wrap");
            ring.Reset(zero+60*VideoPlan.Second,2400);
            fixed(short* p=pulse) ring.Append((IntPtr)p,pulse.Length,format,zero+60*VideoPlan.Second,false);
            ring.AddTo(mix,2400,480);
            Check(mix[0]==.5f && mix[1]==.5f,"paused time removed at 48k");
            Check(AudioMix.Quantize(1.3f)==32767 && AudioMix.Quantize(-2)==-32768 && AudioMix.Quantize(float.NaN)==0,"saturate mixed audio");
            }
            if(which=="unit") return;
            ran=true;
            int count=0;
            using(var runtime=new Hardware())
            using(var output=File.Create(Path.Combine(Output,"tone.aac")))
            using(var audio=new AudioEncoder((bytes,n,sample)=>{
                Check(n>0 && n<8192 && sample==1024L*count,"AAC packet duration");
                int size=n+7;
                byte[] adts={255,241,76,(byte)(128+(size>>11)),(byte)(size>>3),(byte)((size<<5)|31),252};
                output.Write(adts,0,7);output.Write(bytes,0,n);++count;
            })) {
                var block=new short[2048];
                for(int i=0;i<96;i++) {
                    for(int j=0;j<1024;j++) block[j*2]=block[j*2+1]=(short)(8000*Math.Sin(2*Math.PI*997*(1024*i+j)/48000));
                    audio.Write(block);
                }
                audio.Finish();
                Console.WriteLine("AAC-LC 48 kHz, packets={0}, bytes={1}",count,output.Length);
                Check(count>=96 && count<=99 && output.Length>28000,"AAC encoder flushed");
            }
        }
    }
}
