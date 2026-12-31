using System;
using System.Diagnostics;
using System.Threading;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace Rossi.Recording
{
    // Process-local timer. A 1 ms Thread.Sleep may actually sleep for one
    // 15.6 ms scheduler tick. Do not change the system timer resolution.
    internal sealed class FrameTimer : WaitHandle
    {
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
        static extern SafeWaitHandle CreateWaitableTimerEx(IntPtr attributes,string name,int flags,int access);
        [DllImport("kernel32.dll",SetLastError=true)]
        static extern bool SetWaitableTimer(SafeWaitHandle timer,ref long due,int period,IntPtr callback,IntPtr arg,bool resume);
        internal FrameTimer()
        {
            SafeWaitHandle=CreateWaitableTimerEx(IntPtr.Zero,null,2,0x100002);
            if(SafeWaitHandle.IsInvalid) throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
        }
        internal static long Now {
            get {
                long ticks=Stopwatch.GetTimestamp(), freq=Stopwatch.Frequency;
                return freq==VideoPlan.Second?ticks:(ticks/freq)*VideoPlan.Second+(ticks%freq)*VideoPlan.Second/freq;
            }
        }
        internal void Arm(long duration)
        {
            long relative=-Math.Max(1,duration);
            if(!SetWaitableTimer(SafeWaitHandle,ref relative,0,IntPtr.Zero,IntPtr.Zero,false))
                throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
        }
        internal void Wait(long duration)
        {
            if(duration<=0) return;
            Arm(duration);
            WaitOne();
        }
    }
}
