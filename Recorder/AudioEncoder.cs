using System;
using System.Runtime.InteropServices;

namespace Rossi.Recording
{
    internal sealed class AudioEncoder : Encoder
    {
        const string Audio="73647561-0000-0010-8000-00aa00389b71";
        const string PCM="00000001-0000-0010-8000-00aa00389b71";
        const string AAC="00001610-0000-0010-8000-00aa00389b71";
        internal const int Rate=48000, Block=1024;
        long inputSample,outputSample;
        bool finished;
        readonly Action<byte[],int,long> deliver;
        internal AudioEncoder(Action<byte[],int,long> onSample)
        {
            deliver=onSample;
            IntPtr input=IntPtr.Zero,output=IntPtr.Zero;
            try {
                transform=Native.Create("93af0c51-2275-45d2-a35b-f2ba21caed00","bf94c121-5b05-4e6f-8000-ba598961414d","启动 AAC 编码器");
                input=Type(false);
                output=Type(true);
                Start(input,output);
            } catch {Dispose();throw;}
            finally {Native.Release(ref input); Native.Release(ref output);}
        }
        static IntPtr Type(bool compressed)
        {
            var p=Native.MediaType(Audio,compressed?AAC:PCM);
            try {
                Native.Attribute(p,"37e48bf5-645e-4c5b-89de-ada9e29b696a",2);
                Native.Attribute(p,"5faeeae7-0290-4c31-9e8a-c534f68d9dba",Rate);
                Native.Attribute(p,"f2deb57f-40fa-4764-aa33-ed4f2d1ff669",16);
                Native.Attribute(p,"1aab75c8-cfef-451c-ab95-ac034b8e1731",compressed?24000:Rate*4);
                if(compressed) {
                    Native.Attribute(p,"bfbabe79-7434-4d1c-94f0-72a3b9e17188",0); // raw AAC
                    Native.Attribute(p,"7632f0e6-9538-4d61-acda-ea29c8c14456",0x29);
                } else Native.Attribute(p,"322de230-9eeb-43bd-ab7a-ff412251541d",4);
                return p;
            } catch {Native.Release(ref p);throw;}
        }
        internal void Write(short[] pcm)
        {
            if(finished) throw new InvalidOperationException();
            if(pcm.Length!=Block*2) throw new ArgumentException("AAC 采样长度错误");
            IntPtr sample=Native.Sample(Block*4);
            try {
                var buffer=Native.Buffer(sample);
                try {
                    IntPtr ptr;int max,used;
                    Native.Check(Native.Call<Native.LockBuffer>(buffer,3)(buffer,out ptr,out max,out used),"读取声音缓存");
                    try { Marshal.Copy(pcm,0,ptr,pcm.Length); }
                    finally {Native.Call<Native.Do>(buffer,4)(buffer);}
                    Native.Check(Native.Call<Native.WriteInt>(buffer,6)(buffer,Block*4),"写入声音缓存");
                } finally {Native.Release(ref buffer);}
                long time=inputSample*VideoPlan.Second/Rate;
                Native.Stamp(sample,time,(inputSample+Block)*VideoPlan.Second/Rate-time);
                Push(sample); inputSample+=Block;
                while(Pull()){}
            } finally {Native.Release(ref sample);}
        }
        protected override void Encoded(byte[] bytes,int n,long pts)
        {
            deliver(bytes,n,outputSample);
            outputSample+=Block;
        }
        internal void Finish()
        {
            if(finished) return;
            finished=true;
            Drain();
            while(Pull()){}
            Message(0x10000001,IntPtr.Zero);
        }
    }
}
