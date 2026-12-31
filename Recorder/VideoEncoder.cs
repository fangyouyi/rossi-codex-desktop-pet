using System;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;

namespace Rossi.Recording
{
    internal sealed class VideoEncoder : Encoder
    {
        [StructLayout(LayoutKind.Sequential)]
        struct TypeFilter { internal Guid Major,Subtype; }
        [StructLayout(LayoutKind.Explicit,Size=24)]
        struct Variant { [FieldOffset(0)] internal ushort Type; [FieldOffset(8)] internal int Value; }
        delegate int SetCodec(IntPtr self,ref Guid id,ref Variant value);
        [DllImport("mfplat.dll")] static extern int MFTEnumEx(Guid category,int flags,IntPtr input,ref TypeFilter output,out IntPtr items,out int count);
        internal string Name {get;private set;}
        readonly Hardware hardware;
        readonly VideoPlan plan;
        readonly Action<byte[],int,long> deliver;
        readonly FrameTimer wait=new FrameTimer();
        Scaler scaler;
        SoftwareScaler cpu;
        IntPtr activation,events,control;
        const string Video="73646976-0000-0010-8000-00aa00389b71";
        const string H264="34363248-0000-0010-8000-00aa00389b71";
        const string H265="43564548-0000-0010-8000-00aa00389b71";
        string Compressed {get{return plan.Hevc?H265:H264;}}
        const string NV12="3231564e-0000-0010-8000-00aa00389b71";
        const int NoEvent=unchecked((int)0xc00d3e80);
        int credits;
        long sent,received;
        bool finished;

        internal VideoEncoder(Hardware hardware,VideoPlan settings,Action<byte[],int,long> onSample)
        {
            plan=settings; deliver=onSample; this.hardware=hardware;
            try {
                if(plan.Software || hardware.Manager==IntPtr.Zero) OpenSoftware();
                else {
                    try {Open(true);}
                    catch(COMException) {OpenSoftware();}
                    catch(InvalidOperationException) {OpenSoftware();}
                }
            } catch {Dispose();throw;}
        }
        void OpenSoftware()
        {
            // Never change the codec after creating the MP4 or replay buffer.
            if(plan.Hevc) throw new InvalidOperationException("H.265 硬件编码不可用，请在开始录制下方改选 H.264 自动或 CPU 兼容");
            ReleaseCodec();
            try {Open(false);}
            catch(COMException e) {
                throw new InvalidOperationException("无法启动 H.264 软件编码，请检查 Windows 媒体功能或改用 720p、30 fps。"+e.Message,e);
            }
        }
        void Open(bool accelerated)
        {
            IntPtr attrs=IntPtr.Zero,output=IntPtr.Zero,input=IntPtr.Zero;
            try {
                if(accelerated) {
                    Name=Activate();
                    Native.Check(Native.Call<Native.ReadPointer>(transform,8)(transform,out attrs),"读取显卡编码参数");
                    Native.Attribute(attrs,"e5666d6b-3422-4eb6-a421-da7db1f8e207",1); // async unlock
                    Native.Attribute(attrs,"9c27891a-ed7a-40e1-88e8-b22727a024ee",1); // low latency
                    Message(2,hardware.Manager);
                    events=Native.Query(transform,new Guid("2cd0bd52-bcd5-4b89-b62c-eadc0c031e7d"));
                } else {
                    // CLSID_CMSH264EncoderMFT is synchronous and accepts system-memory NV12.
                    transform=Native.Create("6ca50344-051a-4ded-9779-a43305165e35","bf94c121-5b05-4e6f-8000-ba598961414d","启动 Windows H.264 编码器");
                    Name="H.264 · CPU 兼容（Windows 软件编码）";
                }
                Guid api=new Guid("901db4c7-31ce-41a2-85dc-8fa0bf41b8da");
                if(Marshal.QueryInterface(transform,ref api,out control)>=0) {
                    Option("9c27891a-ed7a-40e1-88e8-b22727a024ee",-1,true);
                    Option("8d390aac-dc5c-4200-b57f-814d04babab2",0); // no B frames
                    Option("95f31b26-95a4-41aa-9303-246a7fc6eef1",plan.Fps*2);
                    Option("98332df8-03cd-476b-89fa-3f9e442dec9f",accelerated?plan.QualitySpeed:0);
                    Option("1c0608e9-370c-4710-8a58-cb6181c42423",1); // constrained VBR
                    Option("f7222374-2144-4815-b550-a37f8e12ee52",plan.Bitrate);
                    Option("9651eae4-39b9-4ebf-85ef-d7f444ec7465",plan.Bitrate*3/2);
                }
                output=Format(true);
                input=Format(false);
                if(accelerated) scaler=new Scaler(hardware,plan,input);
                else cpu=new SoftwareScaler(hardware,plan.Size);
                Start(input,output);
            } finally {Native.Release(ref input); Native.Release(ref output); Native.Release(ref attrs);}
        }

        // Enumerate registered hardware MFTs without filtering by GPU vendor.
        string Activate()
        {
            var id=new Guid("f79eac7d-e545-4387-bdee-d647d7bde42a");
            var filter=new TypeFilter { Major=new Guid(Video), Subtype=new Guid(Compressed) };
            IntPtr list; int count;
            Native.Check(MFTEnumEx(id,0x44,IntPtr.Zero,ref filter,out list,out count),"查找硬件 "+plan.Codec+" 编码器");
            try {
                var iid=new Guid("bf94c121-5b05-4e6f-8000-ba598961414d");
                int last=0;
                for(int i=0;i<count;i++) {
                    var item=Marshal.ReadIntPtr(list,i*IntPtr.Size);
                    last=Native.Call<Native.Interface>(item,33)(item,ref iid,out transform);
                    if(last>=0) {
                        activation=item; Marshal.AddRef(activation);
                        return Native.TextAttribute(item,"314ffbae-5b41-4c95-9c19-4e7d586face3");
                    }
                }
                Native.Check(last,"无法启动显卡编码器，请关闭其他录屏软件或更新显卡驱动");
                throw new InvalidOperationException(plan.Hevc?"未找到硬件 H.265 编码器，请切换回 H.264":"未找到硬件 H.264 编码器，请检查显卡驱动和 Windows 媒体功能");
            } finally {
                for(int i=0;i<count;i++) Marshal.Release(Marshal.ReadIntPtr(list,i*IntPtr.Size));
                Marshal.FreeCoTaskMem(list);
            }
        }
        void Option(string name,int value,bool flag=false)
        {
            var guid=new Guid(name);
            var v=new Variant { Type=(ushort)(flag?11:19),Value=value };
            // Optional driver hints, with output media type as the baseline.
            Native.Call<SetCodec>(control,9)(control,ref guid,ref v);
        }
        IntPtr Format(bool output)
        {
            IntPtr p=Native.MediaType(Video,output?Compressed:NV12);
            try {
                Native.Pair(p,"1652c33d-d6b2-4012-b834-72030849a37d",plan.Size.Width,plan.Size.Height);
                Native.Pair(p,"c459a2e8-3d2c-4e44-b132-fee5156c7bb0",plan.Fps,1);
                Native.Pair(p,"c6376a1e-8d0a-4027-be45-6d9a0ad39bb6",1,1);
                Native.Attribute(p,"e2724bb8-e676-4806-b4b2-a8d6efb44ccd",2);
                Native.Attribute(p,"5fb0fce9-be5c-4935-a811-ec838f8eed93",5); // Rec.709
                Native.Attribute(p,"dbfbe4d7-0740-4ee0-8192-850ab0e21935",2);
                Native.Attribute(p,"3e23d450-2c75-4d25-a00e-b91670d12327",1);
                Native.Attribute(p,"c21b8ee5-b956-4071-8daf-325edf5cab11",2);
                if(output) {
                    Native.Attribute(p,"20332624-fb0d-4d9e-bd0d-cbf6786c102e",plan.Bitrate);
                    Native.Attribute(p,"ad76a80b-2d5c-4e0b-b375-64e520137036",plan.Hevc?1:100);
                }
                return p;
            } catch { Native.Release(ref p); throw; }
        }

        // IMFMediaEventGenerator. Nonblocking reads before each frame avoid
        // polling while idle. Only backpressure and final drain may wait.
        int Next()
        {
            IntPtr mediaEvent;
            int hr=Native.Call<Native.Indexed>(events,3)(events,1,out mediaEvent);
            if(hr==NoEvent) return 0;
            Native.Check(hr,"等待显卡事件");
            try {
                int type,status;
                Native.Check(Native.Call<Native.ReadInt>(mediaEvent,33)(mediaEvent,out type),"读取编码事件");
                Native.Check(Native.Call<Native.ReadInt>(mediaEvent,35)(mediaEvent,out status),"读取编码状态");
                Native.Check(status,"硬件编码失败，请检查显卡驱动或降低录制规格");
                if(type==601) ++credits;
                if(type==602) Pull();
                return type;
            } finally { Native.Release(ref mediaEvent); }
        }
        internal void Submit(IntPtr texture,Rectangle rect,long frame)
        {
            if(finished) throw new InvalidOperationException("录像已结束");
            // Some drivers defer the first allocation or format check until
            // the first surface. Once a frame is accepted, never mix streams.
            if(cpu!=null || sent!=0) {WriteFrame(texture,rect,frame);return;}
            try {WriteFrame(texture,rect,frame);return;}
            catch(COMException) {OpenSoftware();}
            catch(TimeoutException) {OpenSoftware();}
            WriteFrame(texture,rect,frame);
        }
        void WaitForInput()
        {
            long start=Stopwatch.GetTimestamp();
            while(true) {
                while(Next()!=0) {}
                if(credits>0) break;
                if(Stopwatch.GetTimestamp()-start>5*Stopwatch.Frequency) throw new TimeoutException("显卡编码超时，请降低分辨率或帧率");
                wait.Wait(4500);
            }
        }
        void WriteFrame(IntPtr texture,Rectangle rect,long frame)
        {
            if(cpu==null) WaitForInput();
            var sample=cpu==null?scaler.Convert(texture,rect):cpu.Convert(texture,rect);
            try {
                long time=plan.Time(frame);
                Native.Stamp(sample,time,plan.Time(frame+1)-time);
                Push(sample); ++sent;
                if(cpu==null) --credits;
                else while(Pull()) {}
            } finally {Native.Release(ref sample);}
        }
        long lastFrame=-1;
        protected override void Encoded(byte[] data,int length,long timestamp)
        {
            long frame=timestamp<0?received:plan.FrameAt(timestamp);
            if(frame<=lastFrame) throw new InvalidOperationException("编码器返回了非顺序画面，请切换编码模式");
            deliver(data,length,frame);
            lastFrame=frame;
            ++received;
        }
        internal void Finish()
        {
            if(finished) return;
            finished=true;
            if(sent==0) return;
            Drain();
            if(cpu!=null) while(Pull()) {}
            else WaitForDrain();
            Message(0x10000001,IntPtr.Zero);
            if(sent!=received) throw new InvalidOperationException("编码器未返回全部画面，已保留收到的录像");
        }
        void WaitForDrain()
        {
            long start=Stopwatch.GetTimestamp();
            while(true) {
                int type=Next();
                if(type==603) break;
                if(Stopwatch.GetTimestamp()-start>8*Stopwatch.Frequency) throw new TimeoutException("等待最后几帧超时");
                if(type==0) wait.Wait(5000);
            }
        }
        void ReleaseCodec()
        {
            Native.Release(ref events);
            Native.Release(ref control);
            base.Dispose();
            if(activation!=IntPtr.Zero) Native.Call<Native.Do>(activation,34)(activation);
            Native.Release(ref activation);
            if(scaler!=null) {scaler.Dispose();scaler=null;}
            if(cpu!=null) {cpu.Dispose();cpu=null;}
        }
        public override void Dispose()
        {
            ReleaseCodec();
            wait.Dispose();
        }
    }
}
