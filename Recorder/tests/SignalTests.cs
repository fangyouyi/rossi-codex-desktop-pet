using System;
using System.Diagnostics;
using System.Threading;
using System.Runtime.InteropServices;

namespace Rossi.Recording
{
    internal static partial class Tests
    {
        // Optional, self process only. Route an extremely small float signal
        // through our own stream, well below 16-bit resolution. No changes to
        // mixer volume, no other application capture, no stored audio.
        [StructLayout(LayoutKind.Sequential,Pack=2)]
        struct FloatWave {
            public short Type,Channels;
            public int Rate,BytesPerSecond;
            public short Align,Bits,Extra;
        }
        [StructLayout(LayoutKind.Sequential)]
        struct WaveHeader {
            public IntPtr Data;
            public int Bytes,Recorded;
            public IntPtr User;
            public int Flags,Loops;
            public IntPtr Next,Reserved;
        }
        [DllImport("winmm.dll")] static extern int waveOutOpen(out IntPtr handle,int device,ref FloatWave fmt,IntPtr callback,IntPtr instance,int flags);
        [DllImport("winmm.dll")] static extern int waveOutPrepareHeader(IntPtr handle,IntPtr header,int size);
        [DllImport("winmm.dll")] static extern int waveOutWrite(IntPtr handle,IntPtr header,int size);
        [DllImport("winmm.dll")] static extern int waveOutReset(IntPtr handle);
        [DllImport("winmm.dll")] static extern int waveOutUnprepareHeader(IntPtr handle,IntPtr header,int size);
        [DllImport("winmm.dll")] static extern int waveOutClose(IntPtr handle);
        static unsafe void SignalLoop()
        {
            var data=new float[48000]; // 500 ms, 2 channels, approximately -132 dBFS
            for(int n=0;n<24000;n++) {
                data[2*n]=n%96<48?2.38e-7f:-2.38e-7f;
                data[2*n+1]=-data[2*n];
            }
            var fmt=new FloatWave { Type=3,Channels=2,Rate=48000,BytesPerSecond=384000,Align=8,Bits=32 };
            using(var me=Process.GetCurrentProcess())
            using(var input=new AudioDevice(false,100,me.Id)) {
                Check(me.Id>0 && input.Format.Bits==32,"float app loopback");
                IntPtr output;
                Check(waveOutOpen(out output,-1,ref fmt,IntPtr.Zero,IntPtr.Zero,0)==0,"open synthetic float stream");
                fixed(float* ptr=data) {
                    var h=new WaveHeader {Data=(IntPtr)ptr,Bytes=data.Length*4};
                    IntPtr header=(IntPtr)(&h);
                    try {
                        Check(waveOutPrepareHeader(output,header,sizeof(WaveHeader))==0,"prepare synthetic float stream");
                        long start=FrameTimer.Now;
                        input.Start(start,0);
                        Check(waveOutWrite(output,header,sizeof(WaveHeader))==0,"start synthetic float stream");
                        while(FrameTimer.Now-start<VideoPlan.Second) {
                            Thread.Sleep(10);
                            input.Pump();
                        }
                        input.Stop();
                        var back=new float[96000];
                        input.AddTo(back,0,48000);
                        double max=0,energy=0,average=0;
                        int received=0;
                        for(int i=0;i<back.Length;i+=2) {
                            if(Math.Abs(back[i])>1e-10) ++received;
                            max=Math.Max(max,Math.Abs(back[i]));
                            energy+=back[i]*back[i];
                            average+=Math.Abs(back[i]+back[i+1]);
                        }
                        Console.WriteLine("Own float signal active samples={0} peak={1:e3} mono sum={2:e3} energy={3:e3}",received,max,average,energy);
                        Check(max<.000004 && received>15000 && energy>0,"isolated nonzero app signal");
                        Check(average<.00002,"opposite stereo channels preserved");
                    } finally {
                        waveOutReset(output);
                        waveOutUnprepareHeader(output,header,sizeof(WaveHeader));
                        waveOutClose(output);
                    }
                }
            }
        }
        static void SignalTests(string which,ref bool ran)
        {
            if(which!="signal") return;
            ran=true;
            Exception error=null;
            var thread=new Thread(()=>{try{SignalLoop();}catch(Exception ex){error=ex;}});
            thread.SetApartmentState(ApartmentState.MTA);thread.Start();
            Check(thread.Join(7500),"signal timeout");
            if(error!=null) throw new Exception("isolated app signal",error);
        }
    }
}
