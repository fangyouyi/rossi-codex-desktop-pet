using System;
using System.Runtime.InteropServices;

namespace Rossi.Recording
{
    // Shared-mode capture only. No changes to mixer levels or system devices.
    internal sealed class AudioDevice : IAudioFeed
    {
        delegate int DefaultEndpoint(IntPtr self,int flow,int role,out IntPtr device);
        delegate int Activate(IntPtr self,ref Guid iid,int clsctx,IntPtr paramsPtr,out IntPtr output);
        delegate int Initialize(IntPtr self,int share,int flags,long buffer,long period,IntPtr format,IntPtr session);
        delegate int GetBuffer(IntPtr self,out IntPtr samples,out int frames,out int flags,out long position,out long qpc);
        readonly bool microphone;
        readonly int process;
        readonly AudioLane lane;
        IntPtr devices,client,capture;
        bool active;
        long nextCheck;
        string id;
        internal Wave Format {get;private set;}
        string Label {get{return microphone?"麦克风":process>0?"应用声":"系统声";}}
        internal AudioDevice(bool mic,int gain,int application=0)
        {
            microphone=mic;
            process=application;
            if(process<0 || (mic && process!=0)) throw new ArgumentException("音源不正确");
            lane=new AudioLane(gain);
            try {
                if(process==0) devices=Native.Create("bcde0395-e52f-467c-8e3d-c4579291692e","a95664d2-9614-4f35-a746-de8db63617e6","连接 Windows 音频服务");
                Connect();
            } catch { Dispose(); throw; }
        }
        void Connect()
        {
            var audioId=new Guid("1cb9ad4c-dbfa-4c32-b178-c2f568a703b2");
            var streamId=new Guid("c8adbd64-e71e-48a0-a4de-185c395cd317");
            IntPtr endpoint=IntPtr.Zero,format=IntPtr.Zero,name=IntPtr.Zero;
            try {
                if(process>0) {
                    bool running=active;Disconnect();
                    client=ProcessAudio.Open(process,audioId);
                    nextCheck=long.MaxValue;
                    // Float32 stereo avoids adding 16-bit dither during silence.
                    format=Marshal.AllocCoTaskMem(18);
                    Marshal.WriteInt16(format,0,3);Marshal.WriteInt16(format,2,2);
                    Marshal.WriteInt32(format,4,48000);Marshal.WriteInt32(format,8,384000);
                    Marshal.WriteInt16(format,12,8);Marshal.WriteInt16(format,14,32);Marshal.WriteInt16(format,16,0);
                    Format=Wave.From(format);
                    Native.Check(Native.Call<Initialize>(client,3)(client,0,unchecked((int)0x80020000),4000000,0,format,IntPtr.Zero),
                        "无法单独录制该应用的声音，请选择系统声或关闭声音");
                    Native.Check(Native.Call<Native.Interface>(client,14)(client,ref streamId,out capture),"无法连接应用声");
                    if(running) Begin();
                    return;
                }
                Native.Check(Native.Call<DefaultEndpoint>(devices,4)(devices,microphone?1:0,0,out endpoint),
                    "找不到"+Label+"设备，请检查连接或关闭该音源");
                Native.Check(Native.Call<Native.ReadPointer>(endpoint,5)(endpoint,out name),"识别"+Label+"设备");
                string current=Marshal.PtrToStringUni(name);
                nextCheck=FrameTimer.Now+VideoPlan.Second*2;
                if(id==current && capture!=IntPtr.Zero) return;
                bool restart=active;
                Disconnect();
                Native.Check(Native.Call<Activate>(endpoint,3)(endpoint,ref audioId,23,IntPtr.Zero,out client),"无法打开"+Label+"，请检查设备权限");
                Native.Check(Native.Call<Native.ReadPointer>(client,8)(client,out format),"读取"+Label+"格式");
                Format=Wave.From(format);
                Native.Check(Native.Call<Initialize>(client,3)(client,0,microphone?0:0x20000,4000000,0,format,IntPtr.Zero),
                    "无法初始化"+Label+"，请检查独占模式或访问权限");
                Native.Check(Native.Call<Native.Interface>(client,14)(client,ref streamId,out capture),"无法连接"+Label);
                id=current;
                if(restart) Begin();
            } finally {
                if(name!=IntPtr.Zero) Marshal.FreeCoTaskMem(name);
                if(format!=IntPtr.Zero) Marshal.FreeCoTaskMem(format);
                Native.Release(ref endpoint);
            }
        }
        void Begin()
        {
            Native.Check(Native.Call<Native.Do>(client,10)(client),"无法开始录制"+Label);
            active=true;
        }
        public void Start(long qpc,long sample)
        {
            if(FrameTimer.Now>=nextCheck) Connect();
            lane.Reset(qpc,sample);
            Begin();
        }
        public void Stop()
        {
            if(active && client!=IntPtr.Zero) {
                Native.Call<Native.Do>(client,11)(client);
                Native.Call<Native.Do>(client,12)(client);
                active=false;
            }
        }
        public void Pump()
        {
            if(!active) return;
            if(FrameTimer.Now>=nextCheck) Connect();
            for(int i=0;i<64;i++) {
                IntPtr data;int count,flags;long position,stamp;
                int hr=Native.Call<GetBuffer>(capture,3)(capture,out data,out count,out flags,out position,out stamp);
                if(hr==0x08890001) return; // AUDCLNT_S_BUFFER_EMPTY
                if(hr==unchecked((int)0x88890004) || hr==unchecked((int)0x88890026)) {
                    id=null;Connect();return;
                }
                Native.Check(hr,Label+"连接中断");
                try {
                    if((flags&4)!=0 || stamp<=0) stamp=FrameTimer.Now-(long)count*VideoPlan.Second/Format.Rate;
                    lane.Append(data,count,Format,stamp,(flags&2)!=0);
                } finally { Native.Call<Native.WriteInt>(capture,4)(capture,count); }
            }
        }
        public void AddTo(float[] samples,long offset,int count){lane.AddTo(samples,offset,count);}
        void Disconnect()
        {
            Stop();
            Native.Release(ref capture);Native.Release(ref client);
        }
        public void Dispose() { Disconnect();Native.Release(ref devices); }
    }
}
