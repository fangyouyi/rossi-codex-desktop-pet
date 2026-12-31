using System;
using System.IO;
using System.Runtime.InteropServices;

namespace Rossi.Recording
{
    // Independent Windows demuxer/decoder. Never present video or play sound.
    internal static partial class Tests
    {
        [StructLayout(LayoutKind.Explicit,Size=24)]
        struct MediaValue {
            [FieldOffset(0)] internal short Type;
            [FieldOffset(8)] internal long Value;
        }
        [DllImport("mfreadwrite.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
        static extern int MFCreateSourceReaderFromURL(string file,IntPtr attrs,out IntPtr source);
        delegate int ConfigureOutput(IntPtr reader,int stream,IntPtr ignored,IntPtr type);
        delegate int MediaDuration(IntPtr reader,int stream,ref Guid attribute,out MediaValue result);
        delegate int SeekTo(IntPtr reader,ref Guid units,ref MediaValue position);
        delegate int NextSample(IntPtr reader,int stream,int control,out int actual,out int flags,out long time,out IntPtr sample);

        static long Receive(IntPtr reader,int stream)
        {
            for(int tries=0;tries<50;tries++) {
                int actual,flags;long time;
                IntPtr sample;
                Native.Check(Native.Call<NextSample>(reader,9)(reader,stream,0,out actual,out flags,out time,out sample),"Windows sample decoding");
                if(sample!=IntPtr.Zero) {
                    try {
                        int count;
                        Native.Check(Native.Call<Native.ReadInt>(sample,39)(sample,out count),"decoded sample data");
                        Check(count>0,"decoded data");
                        return time;
                    } finally {Native.Release(ref sample);}
                }
                if((flags&3)!=0) break;
            }
            throw new InvalidOperationException("no decoded sample");
        }
        static void PlayTest(string file,bool audio)
        {
            using(var runtime=new Hardware()) {
                IntPtr reader=IntPtr.Zero,video=IntPtr.Zero,sound=IntPtr.Zero;
                try {
                    Native.Check(MFCreateSourceReaderFromURL(Path.GetFullPath(file),IntPtr.Zero,out reader),"Windows MP4 reader");
                    Guid id=new Guid("6c990d33-bb8e-477a-8598-0d5d96fcd88a");
                    MediaValue duration;
                    Native.Check(Native.Call<MediaDuration>(reader,12)(reader,-1,ref id,out duration),"Windows duration");
                    Check(duration.Value>0,"video duration");
                    video=Native.MediaType("73646976-0000-0010-8000-00aa00389b71","3231564e-0000-0010-8000-00aa00389b71");
                    Native.Check(Native.Call<ConfigureOutput>(reader,7)(reader,-4,IntPtr.Zero,video),"Windows NV12 decoder");
                    if(audio) {
                        sound=Native.MediaType("73647561-0000-0010-8000-00aa00389b71","00000001-0000-0010-8000-00aa00389b71");
                        Native.Check(Native.Call<ConfigureOutput>(reader,7)(reader,-3,IntPtr.Zero,sound),"Windows PCM decoder");
                    }
                    long first=Receive(reader,-4);
                    long begin=audio?Receive(reader,-3):0;
                    Check(first>=0 && first<VideoPlan.Second/5 && Math.Abs(first-begin)<VideoPlan.Second/4,"audio and video begin together");
                    Console.WriteLine("Windows native decode {0}, duration {1:f3}s, starts {2}/{3}",Path.GetFileName(file),duration.Value/1e7,first,begin);
                    foreach(double position in new[]{.50,.96,.18}) {
                        var dest=new MediaValue{Type=20,Value=(long)(duration.Value*position)};
                        id=Guid.Empty;
                        Native.Check(Native.Call<SeekTo>(reader,8)(reader,ref id,ref dest),"Windows seek");
                        long frame=Receive(reader,-4);
                        long packet=audio?Receive(reader,-3):frame;
                        Console.WriteLine("seek {0:f3}s, decoded video {1:f3}s, audio {2:f3}s",dest.Value/1e7,frame/1e7,packet/1e7);
                        Check(Math.Abs(frame-dest.Value)<4*VideoPlan.Second && Math.Abs(packet-dest.Value)<4*VideoPlan.Second,"Windows index near requested time");
                    }
                } finally {Native.Release(ref video);Native.Release(ref sound);Native.Release(ref reader);}
            }
        }
        static void PlaybackTests(string which,ref bool ran)
        {
            bool mute=which.StartsWith("muted:");
            if(!mute && !which.StartsWith("play:")) return;
            ran=true;
            PlayTest(which.Substring(mute?6:5),!mute);
        }
    }
}
