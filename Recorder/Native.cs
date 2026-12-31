using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace Rossi.Recording
{
    // .NET Framework x64. The slot numbers at each call are from the Windows
    // SDK COM vtables, including IUnknown. Keep native ownership explicit:
    // no GC delay when dropping a captured frame or an encoder surface.
    internal static class Native
    {
        static class Cache<T> where T: class
        {
            [ThreadStatic] internal static Dictionary<IntPtr,T> Table;
        }
        internal static T Call<T>(IntPtr self,int slot) where T: class
        {
            if(self==IntPtr.Zero) throw new InvalidOperationException("设备尚未就绪");
            var fn=Marshal.ReadIntPtr(Marshal.ReadIntPtr(self),slot*IntPtr.Size);
            var cache=Cache<T>.Table;
            if(cache==null) cache=Cache<T>.Table=new Dictionary<IntPtr,T>();
            T call;
            if(!cache.TryGetValue(fn,out call)) {
                call=(T)(object)Marshal.GetDelegateForFunctionPointer(fn,typeof(T));
                cache.Add(fn,call);
            }
            return call;
        }
        internal static void Check(int result,string stage)
        {
            if(result<0) throw new COMException(stage+" (0x"+result.ToString("X8")+")",result);
        }
        internal static IntPtr Query(IntPtr self, Guid id)
        {
            IntPtr p;
            Check(Marshal.QueryInterface(self,ref id,out p),"无法连接 Windows 媒体接口");
            return p;
        }
        internal static void Release(ref IntPtr p)
        {
            var address=p; p=IntPtr.Zero;
            if(address!=IntPtr.Zero) Marshal.Release(address);
        }
        internal delegate int Do(IntPtr obj);
        internal delegate int ReadPointer(IntPtr obj,out IntPtr value);
        internal delegate int WritePointer(IntPtr obj,IntPtr value);
        internal delegate int ReadInt(IntPtr obj,out int value);
        internal delegate int WriteInt(IntPtr obj,int value);
        internal delegate int WriteLong(IntPtr obj,long value);
        internal delegate int ReadLong(IntPtr obj,out long value);
        internal delegate int Interface(IntPtr obj,ref Guid guid,out IntPtr value);
        internal delegate int Indexed(IntPtr obj,int index,out IntPtr value);
        internal delegate int GetString(IntPtr obj,ref Guid guid,out IntPtr value,out int length);
        internal delegate int SetInt(IntPtr obj,ref Guid guid,int value);
        internal delegate int SetLong(IntPtr obj,ref Guid guid,long value);
        internal delegate int SetGuid(IntPtr obj,ref Guid guid,ref Guid value);
        [DllImport("ole32.dll")]
        static extern int CoCreateInstance(ref Guid cls,IntPtr outer,int context,ref Guid iid,out IntPtr result);
        internal static IntPtr Create(string classId,string interfaceId,string stage)
        {
            var cls=new Guid(classId);var iid=new Guid(interfaceId);
            IntPtr result;
            Check(CoCreateInstance(ref cls,IntPtr.Zero,1,ref iid,out result),stage);
            return result;
        }

        [DllImport("mfplat.dll")] internal static extern int MFCreateMediaType(out IntPtr type);
        [DllImport("mfplat.dll")] internal static extern int MFCreateAttributes(out IntPtr attributes,int size);
        [DllImport("mfplat.dll")] internal static extern int MFCreateSample(out IntPtr sample);
        [DllImport("mfplat.dll")] internal static extern int MFCreateMemoryBuffer(int length,out IntPtr buffer);
        internal static IntPtr MediaType(string major,string subtype)
        {
            IntPtr p;
            Check(MFCreateMediaType(out p),"创建媒体格式");
            try {
                GuidAttribute(p,"48eba18e-f8c9-4687-bf11-0a74c9f96a8f",new Guid(major));
                GuidAttribute(p,"f7e34c9a-42e8-4714-b74b-cb29d72c35e5",new Guid(subtype));
                return p;
            } catch { Release(ref p); throw; }
        }
        internal static void GuidAttribute(IntPtr p,string attribute,Guid value)
        {
            var guid=new Guid(attribute);
            Check(Call<SetGuid>(p,24)(p,ref guid,ref value),"设置媒体类型");
        }
        internal static void Attribute(IntPtr p,string attribute,int value)
        {
            var guid=new Guid(attribute);
            Check(Call<SetInt>(p,21)(p,ref guid,value),"设置媒体参数");
        }
        internal static void Pair(IntPtr p,string attribute,int a,int b)
        {
            var guid=new Guid(attribute);
            Check(Call<SetLong>(p,22)(p,ref guid,((long)a<<32)|(uint)b),"设置画面尺寸或帧率");
        }
        internal static string TextAttribute(IntPtr p,string name)
        {
            var guid=new Guid(name);
            IntPtr value; int len;
            if(Call<GetString>(p,13)(p,ref guid,out value,out len)<0) return "";
            try {return Marshal.PtrToStringUni(value,len);}
            finally {Marshal.FreeCoTaskMem(value);}
        }
        internal static IntPtr Sample(int capacity)
        {
            IntPtr sample=IntPtr.Zero,buffer=IntPtr.Zero;
            try {
                Check(MFCreateSample(out sample),"创建媒体样本");
                Check(MFCreateMemoryBuffer(capacity,out buffer),"创建媒体缓存");
                Check(Call<WritePointer>(sample,42)(sample,buffer),"绑定媒体缓存");
                return sample;
            } catch { Release(ref sample); throw; }
            finally { Release(ref buffer); }
        }
        internal static void Stamp(IntPtr sample,long start,long duration)
        {
            Check(Call<WriteLong>(sample,36)(sample,start),"设置时间戳");
            Check(Call<WriteLong>(sample,38)(sample,duration),"设置帧时长");
        }
        internal delegate int LockBuffer(IntPtr self,out IntPtr data,out int capacity,out int used);
        internal static IntPtr Buffer(IntPtr sample)
        {
            IntPtr buffer;
            Check(Call<Indexed>(sample,40)(sample,0,out buffer),"读取帧缓存");
            return buffer;
        }
    }

    // Shared IMFTransform operations. One thread owns all input and output
    // calls for each transform. Compressed data is copied into a reusable
    // managed block, never the uncompressed video pixels.
    internal abstract class Encoder : IDisposable
    {
        [StructLayout(LayoutKind.Sequential)]
        struct OutputInfo { internal int Flags,Size,Alignment; }
        [StructLayout(LayoutKind.Sequential)]
        struct OutputBuffer { internal int Id; internal IntPtr Sample; internal int Status; internal IntPtr Events; }
        delegate int GetOutputInfo(IntPtr self,int id,out OutputInfo info);
        delegate int StreamCall(IntPtr self,int id,IntPtr item,int flags);
        delegate int OutputCall(IntPtr self,int flags,int count,ref OutputBuffer buffer,out int status);
        delegate int SendMessage(IntPtr self,int msg,IntPtr data);
        protected IntPtr transform;
        IntPtr outputSample;
        byte[] packet=new byte[4096];
        protected const int NeedMore=unchecked((int)0xc00d6d72);
        protected void Message(int m,IntPtr data)
        {
            Native.Check(Native.Call<SendMessage>(transform,23)(transform,m,data),"初始化编码器消息 "+m.ToString("X"));
        }
        protected void Start(IntPtr input,IntPtr output)
        {
            Native.Check(Native.Call<StreamCall>(transform,16)(transform,0,output,0),"编码器不支持所选输出规格");
            Native.Check(Native.Call<StreamCall>(transform,15)(transform,0,input,0),"编码器不支持输入格式");
            OutputInfo info;
            Native.Check(Native.Call<GetOutputInfo>(transform,7)(transform,0,out info),"查询编码缓冲区");
            if((info.Flags&0x300)==0) outputSample=Native.Sample(Math.Max(4096,info.Size));
            Message(0x10000000,IntPtr.Zero); // begin streaming
            Message(0x10000003,IntPtr.Zero); // start of stream
        }
        protected void Push(IntPtr sample)
        {
            Native.Check(Native.Call<StreamCall>(transform,24)(transform,0,sample,0),"提交编码帧");
        }
        protected abstract void Encoded(byte[] data,int length,long timestamp);
        protected bool Pull()
        {
            var output=new OutputBuffer { Sample=outputSample };
            int status;
            try {
                int hr=Native.Call<OutputCall>(transform,25)(transform,0,1,ref output,out status);
                if(hr==NeedMore) return false;
                Native.Check(hr,"读取编码帧");
                if(output.Sample==IntPtr.Zero) return false;
                long time;
                if(Native.Call<Native.ReadLong>(output.Sample,35)(output.Sample,out time)<0) time=-1;
                IntPtr buffer;
                Native.Check(Native.Call<Native.ReadPointer>(output.Sample,41)(output.Sample,out buffer),"合并媒体帧");
                int length,max;
                try {
                    IntPtr data;
                    Native.Check(Native.Call<Native.LockBuffer>(buffer,3)(buffer,out data,out max,out length),"读取压缩数据");
                    try {
                        if(length<0 || length>max || length>64*1024*1024) throw new InvalidOperationException("编码帧异常");
                        if(packet.Length<length) packet=new byte[Math.Max(length,packet.Length*2)];
                        if(length!=0) Marshal.Copy(data,packet,0,length);
                    } finally { Native.Call<Native.Do>(buffer,4)(buffer); }
                    if(outputSample!=IntPtr.Zero) Native.Call<Native.WriteInt>(buffer,6)(buffer,0);
                } finally {Native.Release(ref buffer);}
                if(length>0) Encoded(packet,length,time);
                return true;
            } finally {
                if(output.Sample!=outputSample) Native.Release(ref output.Sample);
                Native.Release(ref output.Events);
            }
        }
        protected void Drain()
        {
            Message(0x10000002,IntPtr.Zero);
            Message(1,IntPtr.Zero);
        }
        public virtual void Dispose()
        {
            Native.Release(ref outputSample);
            Native.Release(ref transform);
        }
    }
}
