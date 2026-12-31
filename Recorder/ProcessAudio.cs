using System;
using System.Runtime.InteropServices;
using System.Threading;

namespace Rossi.Recording
{
    [ComVisible(true),Guid("41d949ab-9862-444a-80f6-c261334da5eb"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IAudioReady
    {
        [PreserveSig] int ActivateCompleted(IntPtr operation);
    }

    [ComVisible(true),Guid("94ea2b94-e9cc-49e0-c0ff-ee64ca8f5b90"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IAgileObject { }

    // Windows process loopback includes the selected process and children,
    // independently of the physical playback endpoint. It must never revert
    // to endpoint loopback if activation fails.
    [ComVisible(true),ClassInterface(ClassInterfaceType.None)]
    public sealed class ProcessAudio : IAudioReady, IAgileObject
    {
        [StructLayout(LayoutKind.Explicit,Size=24)]
        struct ActivationBlob
        {
            [FieldOffset(0)] public short Kind;
            [FieldOffset(8)] public int Size;
            [FieldOffset(16)] public IntPtr Data;
        }
        [DllImport("mmdevapi.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
        static extern int ActivateAudioInterfaceAsync(string path,ref Guid id,ref ActivationBlob parameters,
            [MarshalAs(UnmanagedType.Interface)] IAudioReady ready,out IntPtr operation);
        delegate int Result(IntPtr operation,out int status,out IntPtr client);
        bool complete;
        public int ActivateCompleted(IntPtr ignored)
        {
            lock(this) {complete=true;Monitor.PulseAll(this);}
            return 0;
        }
        internal static unsafe IntPtr Open(int process,Guid id)
        {
            const string info="无法单独录制该应用的声音，请选择系统声或关闭声音";
            if(process<=0) throw new ArgumentException(info);
            var ready=new ProcessAudio();
            IntPtr operation=IntPtr.Zero,result=IntPtr.Zero;
            // AUDIOCLIENT_ACTIVATION_TYPE_PROCESS_LOOPBACK, PID, INCLUDE_TARGET_PROCESS_TREE
            int* fields=stackalloc int[3];
            fields[0]=1;fields[1]=process;fields[2]=0;
            var blob=new ActivationBlob {Kind=65,Size=12,Data=(IntPtr)fields};
            try {
                Native.Check(ActivateAudioInterfaceAsync(@"VAD\Process_Loopback",ref id,ref blob,ready,out operation),info);
                lock(ready) {
                    if(!ready.complete && !Monitor.Wait(ready,4000)) throw new TimeoutException(info);
                }
                int status;
                Native.Check(Native.Call<Result>(operation,3)(operation,out status,out result),info);
                Native.Check(status,info);
                return Native.Query(result,id);
            } finally {
                Native.Release(ref result);
                Native.Release(ref operation);
                GC.KeepAlive(ready);
            }
        }
    }
}
