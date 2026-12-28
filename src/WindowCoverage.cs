using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using Windows.Media;
using Windows.Media.Control;
using Playback=Windows.Media.Control.GlobalSystemMediaTransportControlsSessionPlaybackStatus;

namespace Rossi
{
    internal enum CoverageKind { None, Covered, Video }

    // Inspect exactly one foreground window. Never combine tiled windows
    // or use their titles, contents or z-order to infer the application.
    internal static class WindowCoverage
    {
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr window);
        [DllImport("user32.dll")] static extern bool IsZoomed(IntPtr window);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr window,out uint pid);
        [DllImport("dwmapi.dll",EntryPoint="DwmGetWindowAttribute")]
        static extern int ExtendedFrame(IntPtr window,int key,out Win.Bounds frame,int bytes);
        [DllImport("dwmapi.dll",EntryPoint="DwmGetWindowAttribute")]
        static extern int Cloaked(IntPtr window,int key,out int value,int bytes);
        [DllImport("kernel32.dll")] static extern uint GetCurrentProcessId();
        [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(uint access,bool inherit,uint pid);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr handle);
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
        static extern bool QueryFullProcessImageName(IntPtr process,uint flags,StringBuilder path,ref int length);
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
        static extern int GetPackageFamilyName(IntPtr process,ref int length,StringBuilder family);
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
        static extern int GetApplicationUserModelId(IntPtr process,ref int length,StringBuilder id);

        static readonly uint self=GetCurrentProcessId();
        // Cache the app identity only, never any window titles or file paths.
        [ThreadStatic] static IntPtr cachedWindow;
        [ThreadStatic] static uint cachedPid;
        [ThreadStatic] static int checkedAt;
        [ThreadStatic] static bool isCodex;
        [ThreadStatic] static string image,appId;
        [ThreadStatic] static MediaProbe probe;

        internal static bool AppWindow(string cls,int style)
        {
            if((style&(Win.WS_EX_TOOLWINDOW|Win.WS_EX_NOACTIVATE))!=0)return false;
            switch(cls){
                case "Progman": case "WorkerW": case "Shell_TrayWnd":
                case "Shell_SecondaryTrayWnd": case "NotifyIconOverflowWindow":return false;
            }
            return true;
        }

        internal static bool CodexImage(string path,string family)
        {
            if(String.IsNullOrEmpty(path))return false;
            string name=path.Substring(path.LastIndexOf('\\')+1);
            if(String.Equals(name,"Codex.exe",StringComparison.OrdinalIgnoreCase))return true;
            // The Windows Codex package also ships a ChatGPT.exe UI host.
            // A standalone ChatGPT or another Electron app is not exempt.
            if(!String.Equals(name,"ChatGPT.exe",StringComparison.OrdinalIgnoreCase))return false;
            if(!String.IsNullOrEmpty(family))return family.StartsWith("OpenAI.Codex_",StringComparison.OrdinalIgnoreCase);
            return path.IndexOf(@"\WindowsApps\OpenAI.Codex_",StringComparison.OrdinalIgnoreCase)>=0;
        }

        static bool Identify(uint pid)
        {
            image=appId=null;
            const uint QueryLimitedInformation=0x1000;
            IntPtr process=OpenProcess(QueryLimitedInformation,false,pid);
            if(process==IntPtr.Zero)return false;
            try{
                int length=1024;
                var text=new StringBuilder(length);
                if(!QueryFullProcessImageName(process,0,text,ref length)){
                    if(Marshal.GetLastWin32Error()!=122)return false;
                    length=32768;text=new StringBuilder(length);
                    if(!QueryFullProcessImageName(process,0,text,ref length))return false;
                }
                string path=text.ToString(),family=null;
                image=path.Substring(path.LastIndexOf('\\')+1);
                length=256;text=new StringBuilder(length);
                if(GetApplicationUserModelId(process,ref length,text)==0)appId=text.ToString();
                if(path.EndsWith(@"\ChatGPT.exe",StringComparison.OrdinalIgnoreCase)){
                    length=128;text=new StringBuilder(length);
                    if(GetPackageFamilyName(process,ref length,text)==0)family=text.ToString();
                }
                return CodexImage(path,family);
            }
            finally{CloseHandle(process);}
        }

        internal static bool EdgeToEdge(Rectangle monitor,Rectangle frame,bool zoomed,bool caption)
        {
            return frame.Contains(monitor) && !(zoomed && caption);
        }

        internal static bool VideoPlayer(string exe)
        {
            switch((exe??"").ToLowerInvariant()){
                case "vlc.exe": case "mpv.exe": case "mpvnet.exe":
                case "potplayermini64.exe": case "potplayermini.exe":
                case "potplayer.exe": case "potplayer64.exe": case "kmplayer.exe":
                case "mpc-hc.exe": case "mpc-hc64.exe": case "mpc-be.exe": case "mpc-be64.exe":
                case "video.ui.exe": case "microsoft.media.player.exe": case "wmplayer.exe":
                case "dandanplay.exe": case "bilibili.exe": case "qqlive.exe": case "iqiyiclient.exe":
                    return true;
                default:return false;
            }
        }

        internal static bool Matches(string exe,string id,string source)
        {
            if(String.IsNullOrEmpty(source))return false;
            const StringComparison ci=StringComparison.OrdinalIgnoreCase;
            if(source.Equals(id,ci))return true;
            if(String.IsNullOrEmpty(exe))return false;
            if(source.Equals(exe,ci))return true;
            if(!exe.EndsWith(".exe",ci))return false;
            string name=exe.Substring(0,exe.Length-4);
            if(source.Equals(name,ci) || source.StartsWith(name+".",ci))return true;
            switch(name.ToLowerInvariant()){
                case "firefox":return source.Equals("308046B0AF4A39CB",ci) || source.StartsWith("Mozilla.Firefox",ci);
                case "chrome":return source.Equals("Google.Chrome",ci) || source.StartsWith("Google.Chrome.",ci);
                case "msedge":return source.StartsWith("Microsoft.MicrosoftEdge.Stable_",ci);
                default:return false;
            }
        }

        internal static bool VideoSession(string exe,Playback status,MediaPlaybackType? type,bool previous)
        {
            bool playing=status==Playback.Playing;
            if(!playing && status!=Playback.Paused && status!=Playback.Changing)return false;
            if(type==MediaPlaybackType.Video)return true;
            // Chromium uses the Music display properties for web media,
            // including videos. Only use this heuristic for a matching
            // foreground browser covering the entire monitor, not a
            // maximized window or another app playing background audio.
            if(type.HasValue && type!=MediaPlaybackType.Unknown && type!=MediaPlaybackType.Music)return false;
            switch((exe??"").ToLowerInvariant()){
                case "firefox.exe": case "zen.exe":
                    return type!=MediaPlaybackType.Music && (playing || previous);
                case "chrome.exe": case "msedge.exe": case "brave.exe":
                case "opera.exe": case "vivaldi.exe": case "arc.exe":
                case "qqbrowser.exe": case "quark.exe": case "360se.exe": case "360chromex.exe":
                    return playing || previous;
                default:return false;
            }
        }

        // Only poll during actual fullscreen. Keep the WinRT calls off the
        // animation thread. Read playback flags for the matching app only.
        sealed class MediaProbe
        {
            readonly string exe,id;
            GlobalSystemMediaTransportControlsSessionManager manager;
            Task<bool> pending;
            int started;
            bool known,video;
            internal MediaProbe(string exe,string id){this.exe=exe;this.id=id;}

            async Task<bool> Detect()
            {
                try{
                    if(manager==null){
                        // Use IAsyncOperation directly with the system winmd files.
                        var request=GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
                        var ready=new TaskCompletionSource<bool>();
                        request.Completed=(op,status)=>ready.TrySetResult(status==Windows.Foundation.AsyncStatus.Completed);
                        if(await Task.WhenAny(ready.Task,Task.Delay(750))!=ready.Task){request.Cancel();return false;}
                        if(!ready.Task.Result)return false;
                        manager=request.GetResults();
                    }
                    foreach(var session in manager.GetSessions()){
                        if(!Matches(exe,id,session.SourceAppUserModelId))continue;
                        var p=session.GetPlaybackInfo();
                        if(p!=null && VideoSession(exe,p.PlaybackStatus,p.PlaybackType,video))return true;
                    }
                }catch(Exception){manager=null;} // Unavailable service or expired session.
                return false;
            }

            internal bool Video(int now)
            {
                if(pending!=null && pending.IsCompleted){
                    video=pending.Status==TaskStatus.RanToCompletion && pending.Result;
                    known=true;pending=null;
                }
                if(pending==null && (!known || unchecked((uint)(now-started))>=950)){
                    started=now;pending=Task.Run(new Func<Task<bool>>(Detect));
                }
                // Defer briefly on the first sample to avoid a flash over video.
                return video || (!known && unchecked((uint)(now-started))<800);
            }
        }

        internal static bool Blocks(IntPtr window,Rectangle monitor,Rectangle workArea)
        {
            bool edge;
            return Covered(window,monitor,workArea,out edge);
        }

        internal static CoverageKind Classify(IntPtr window,Rectangle monitor,Rectangle workArea,bool checkPlayback=true)
        {
            bool edge;
            if(!Covered(window,monitor,workArea,out edge)){probe=null;return CoverageKind.None;}
            if(!edge || !checkPlayback){probe=null;return CoverageKind.Covered;}
            if(VideoPlayer(image))return CoverageKind.Video;
            if(image==null)return CoverageKind.Covered;
            if(probe==null)probe=new MediaProbe(image,appId);
            return probe.Video(Environment.TickCount)?CoverageKind.Video:CoverageKind.Covered;
        }

        static bool Covered(IntPtr window,Rectangle monitor,Rectangle workArea,out bool edge)
        {
            edge=false;
            if(window==IntPtr.Zero || !IsWindowVisible(window) || Win.IsIconic(window))return false;
            uint pid;
            if(GetWindowThreadProcessId(window,out pid)==0 || pid==0 || pid==self)return false;
            Win.Bounds bounds;
            if(!Win.GetWindowRect(window,out bounds))return false;
            // Cheap rejection before asking the compositor or the process.
            if(!Win.CoversDisplay(monitor,workArea,Rectangle.FromLTRB(bounds.left,bounds.top,bounds.right,bounds.bottom),true))return false;
            Win.Bounds actual;
            if(ExtendedFrame(window,9,out actual,16)==0 && actual.right>actual.left && actual.bottom>actual.top)bounds=actual;
            var frame=Rectangle.FromLTRB(bounds.left,bounds.top,bounds.right,bounds.bottom);
            bool zoomed=IsZoomed(window);
            if(!Win.CoversDisplay(monitor,workArea,frame,zoomed))return false;
            int cloaked;
            if(Cloaked(window,14,out cloaked,4)==0 && cloaked!=0)return false;
            var name=new StringBuilder(96);
            if(Win.GetClassName(window,name,name.Capacity)==0 || !AppWindow(name.ToString(),Win.GetWindowLong(window,-20)))return false;
            int now=Environment.TickCount;
            if(window!=cachedWindow || pid!=cachedPid || unchecked((uint)(now-checkedAt))>=3000){
                string old=image,previousId=appId;
                isCodex=Identify(pid);
                if(window!=cachedWindow || pid!=cachedPid || old!=image || previousId!=appId)probe=null;
                cachedWindow=window;cachedPid=pid;checkedAt=now;
            }
            const int WS_CAPTION=0xc00000;
            edge=EdgeToEdge(monitor,frame,zoomed,(Win.GetWindowLong(window,-16)&WS_CAPTION)==WS_CAPTION);
            return !isCodex;
        }
    }
}
