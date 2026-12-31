using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using Forms=System.Windows.Forms;

namespace Rossi.Recording
{
    // High word is MOD_ALT/CONTROL/SHIFT (matching WPF ModifierKeys).
    // The third key is only registered while replay is explicitly armed.
    internal sealed class Shortcuts : IDisposable
    {
        [DllImport("user32.dll",SetLastError=true)] static extern bool RegisterHotKey(IntPtr window,int id,uint mods,uint key);
        [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr window,int id);
        readonly IntPtr handle;
        readonly HwndSource source;
        readonly Action<bool> invoke;
        readonly Action saveClip;
        readonly int[] keys=new int[3],ids={420,430,440};
        internal static bool Valid(int key)
        {
            if(key==0) return true;
            int mods=key>>16,v=key&65535;
            if(mods<0 || mods>7 || key==0x30053 || key==0x60053) return false;
            if(v>=112 && v<=122) return !(v==115 && mods==1);
            return (mods==3 || mods==6 || mods==7) && ((v>=65 && v<=90) || (v>=48 && v<=57));
        }
        internal static int FromKey(KeyEventArgs e)
        {
            var key=e.Key==Key.System?e.SystemKey:e.Key;
            return ((int)Keyboard.Modifiers<<16)|KeyInterop.VirtualKeyFromKey(key);
        }
        internal static string Name(int value)
        {
            if(value==0) return "已关闭";
            int mods=value>>16,v=value&65535;
            return ((mods&2)!=0?"Ctrl + ":"")+((mods&1)!=0?"Alt + ":"")+((mods&4)!=0?"Shift + ":"")+
                (v>=48 && v<=57?((char)v).ToString():((Forms.Keys)v).ToString());
        }
        internal Shortcuts(IntPtr hwnd,Action<bool> action,Action clip=null)
        {
            handle=hwnd; invoke=action;saveClip=clip;
            source=HwndSource.FromHwnd(hwnd);
            source.AddHook(Message);
        }
        IntPtr Message(IntPtr window,int message,IntPtr wParam,IntPtr lParam,ref bool handled)
        {
            if(message==0x0312) {
                for(int i=0;i<keys.Length;i++) if(keys[i]!=0 && wParam.ToInt32()==ids[i]) {
                    handled=true;if(i==2){if(saveClip!=null) saveClip();}else invoke(i==1);break;
                }
            }
            return IntPtr.Zero;
        }
        internal bool Set(bool pause,int value)
        {
            return SetKey(pause?1:0,value);
        }
        internal bool SetKey(int i,int value)
        {
            if(!Valid(value)) return false;
            if(keys[i]==value) return true;
            if(value!=0 && Array.IndexOf(keys,value)>=0) return false;
            int next=ids[i]^1;
            if(value!=0 && !RegisterHotKey(handle,next,(uint)((value>>16)|0x4000),(uint)(value&65535))) return false;
            if(keys[i]!=0) UnregisterHotKey(handle,ids[i]);
            ids[i]=next;keys[i]=value;return true;
        }
        public void Dispose()
        {
            for(int i=0;i<keys.Length;i++) if(keys[i]!=0) UnregisterHotKey(handle,ids[i]);
            if(source!=null && !source.IsDisposed) source.RemoveHook(Message);
        }
    }
}
