using System;
using System.IO;
using System.Globalization;
using System.Drawing;
using System.Text;
using System.Web.Script.Serialization;

namespace Rossi.Recording
{
    // Independent profiles prevent a 24 fps movie or a hidden pointer from
    // becoming the next game's settings. Never store window titles/handles.
    internal sealed class Preset
    {
        public int Fps = 30, Height, Quality = 2, Bitrate;
        public bool Cursor = false, Hevc = false, Software = false;
        internal Preset Copy(){return (Preset)MemberwiseClone();}
        public static Preset GameDefaults()
        {
            return new Preset { Fps=60, Height=1080, Quality=1, Cursor=true };
        }
        internal void Normalize(bool game)
        {
            if(Hevc) Software=false;
            if(Array.IndexOf(Config.Rates,Fps)<0) Fps=game?60:30;
            if(Array.IndexOf(Config.Heights,Height)<0) Height=game?1080:0;
            if(Quality<0 || Quality>2) Quality=game?1:2;
            if(Bitrate<2 || Bitrate>160) Bitrate=0;
        }
    }
    internal sealed class Config
    {
        internal static readonly int[] Rates = { 24, 25, 30, 48, 50, 60, 90, 120 };
        internal static readonly int[] Heights = { 0, 2160, 1440, 1080, 900, 720, 540 };
        internal static readonly int[] Delays = { 0, 3, 5, 10 };
        internal static string DefaultFolder {
            get {
                var root=Environment.GetFolderPath(Environment.SpecialFolder.MyVideos);
                if(string.IsNullOrEmpty(root)) root=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),"Videos");
                return Path.Combine(root,"洛茜录屏");
            }
        }
        internal static string SettingsPath {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"RossiCompanion","recorder.json"); }
        }
        public Preset Play=Preset.GameDefaults(), Video=new Preset();
        public bool Game=true, SystemAudio=true, Microphone=false, WindowAudio=true;
        public bool KeepAwake=false;
        public int Delay=0, LimitMinutes=0, Theme=0;
        public int Indicator=0, LastMode=0;
        public int SystemVolume=100, MicVolume=100;
        public string Folder=DefaultFolder, Monitor="";
        // 0: follow Rossi, 1: mist, 2: ink.
        public int ToggleKey=0x30052, PauseKey=0x30050;
        public int ReplaySeconds=30, ReplayKey=0x30047;
        Preset Current { get { return Game ? Play : Video; } }
        internal int Fps { get { return Current.Fps; } set { Current.Fps=value; } }
        internal int Height { get { return Current.Height; } set { Current.Height=value; } }
        internal int Quality { get { return Current.Quality; } set { Current.Quality=value; Current.Bitrate=0; } }
        internal int Bitrate { get { return Current.Bitrate; } set { Current.Bitrate=value; } }
        internal bool Cursor { get { return Current.Cursor; } set { Current.Cursor=value; } }
        internal bool Hevc { get { return Current.Hevc; } set { Current.Hevc=value; if(value) Current.Software=false; } }
        internal bool Software { get { return Current.Software; } set { Current.Software=value; if(value) Current.Hevc=false; } }
        internal bool Sound { get { return SystemAudio || Microphone; } }
        internal void Select(bool game) { Game=game; }
        internal VideoPlan Plan(Size source) { return new VideoPlan(this,source); }
        internal Config Copy()
        {
            var c=(Config)MemberwiseClone();
            c.Play=Play.Copy();
            c.Video=Video.Copy();
            return c;
        }
        internal static Config Read(string file)
        {
            try {
                var f=new FileInfo(file);
                if(!f.Exists || f.Length>16384 || (f.Attributes&FileAttributes.ReparsePoint)!=0) return new Config();
                var c=new JavaScriptSerializer().Deserialize<Config>(File.ReadAllText(file, new UTF8Encoding(false,true)));
                if(c==null) return new Config();
                if(c.Play==null) c.Play=Preset.GameDefaults();
                if(c.Video==null) c.Video=new Preset();
                c.Play.Normalize(true); c.Video.Normalize(false);
                if(Array.IndexOf(Delays,c.Delay)<0) c.Delay=0;
                if(c.LimitMinutes<0 || c.LimitMinutes>1440) c.LimitMinutes=0;
                if(c.Theme<0 || c.Theme>2) c.Theme=0;
                if(c.Indicator<0 || c.Indicator>2) c.Indicator=0;
                if(c.LastMode<0 || c.LastMode>2) c.LastMode=1;
                if(!Shortcuts.Valid(c.ToggleKey)) c.ToggleKey=0x30052;
                if(!Shortcuts.Valid(c.PauseKey)) c.PauseKey=0x30050;
                if(!Shortcuts.Valid(c.ReplayKey)) c.ReplayKey=0x30047;
                if(c.ReplaySeconds!=15 && c.ReplaySeconds!=30 && c.ReplaySeconds!=60) c.ReplaySeconds=30;
                if(c.SystemVolume<1 || c.SystemVolume>100) c.SystemVolume=100;
                if(c.MicVolume<1 || c.MicVolume>200) c.MicVolume=100;
                if(!Clips.ValidFolder(c.Folder)) c.Folder=DefaultFolder;
                return c;
            } catch(Exception) { return new Config(); }
        }
        internal void Save(string file)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            var temp=file+"."+Guid.NewGuid().ToString("N")+".tmp";
            try {
                using(var output=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None)) {
                    byte[] data=Encoding.UTF8.GetBytes(new JavaScriptSerializer().Serialize(this));
                    output.Write(data,0,data.Length); output.Flush(true);
                }
                if(File.Exists(file)) {
                    if((File.GetAttributes(file)&FileAttributes.ReparsePoint)!=0) throw new IOException("无法更新重定向的设置文件");
                    File.Replace(temp,file,null);
                } else File.Move(temp,file);
            } finally {
                try { File.Delete(temp); } catch(IOException){} catch(UnauthorizedAccessException){}
            }
        }
    }

    internal sealed class VideoPlan
    {
        internal const long Second=10000000;
        internal const long Reserve=768L*1024*1024;
        internal readonly Size Size;
        internal readonly int Fps, Bitrate;
        internal readonly bool Sound, Game, Hevc, Software;
        // Extremely high pixel rates need more encoder headroom. This hint
        // never changes the requested frame rate, resolution or bitrate.
        internal int QualitySpeed {
            get {return Game?25:(long)Size.Width*Size.Height*Fps>=3840L*2160*48?30:65;}
        }
        internal string Codec {get{return Hevc?"H.265":"H.264";}}
        internal readonly long BytesPerHour;

        internal VideoPlan(Config c, Size source)
        {
            if(source.Width<2 || source.Height<2) throw new ArgumentException("这个窗口现在没有可录制的画面");
            Fps=c.Fps; Sound=c.Sound; Game=c.Game; Hevc=c.Hevc; Software=!Hevc && c.Software;
            int w=source.Width & ~1, h=source.Height & ~1;
            double scale=Math.Min(1,4096.0/Math.Max(w,h));
            if(c.Height>0) scale=Math.Min(scale,c.Height/(double)Math.Min(w,h));
            // Keep the proportions on portrait displays and ultrawides.
            // Narrow GPU inputs need a minimum encoded canvas. Pad the output
            // only, leaving the capture rectangle strictly inside the selection.
            Size=new Size(Math.Max(160,(int)Math.Round(w*scale/2)*2),Math.Max(64,(int)Math.Round(h*scale/2)*2));
            double ratio=Size.Width*(double)Size.Height/(1920*1080);
            double mbps=(c.Quality==0 ? 6 : c.Quality==1 ? 12 : 19)*Math.Pow(ratio,.82)*Math.Pow(Fps/30.0,.74);
            if(Hevc) mbps*=.70;
            Bitrate=(c.Bitrate>0 ? c.Bitrate : Math.Max(2,Math.Min(160,(int)Math.Round(mbps))))*1000000;
            BytesPerHour=(Bitrate+(Sound?192000:0))*450L;
        }
        internal long AvailableSeconds(long bytes)
        {
            return Math.Max(0,bytes-Reserve)/(BytesPerHour/3600L);
        }
        internal long Time(long index) { return index*Second/Fps; }
        internal long FrameAt(long ticks) { return (ticks*Fps+Second/2)/Second; }
        internal string Resolution { get {return Size.Width+" × "+Size.Height;} }
    }

    internal static class Clips
    {
        internal static bool ValidFolder(string folder)
        {
            if(string.IsNullOrWhiteSpace(folder) || folder.Length>207 ||
               folder.IndexOfAny(Path.GetInvalidPathChars())>=0) return false;
            string root=Path.GetPathRoot(folder);
            if(string.IsNullOrEmpty(root) || root.Length<3) return false;
            if(root.StartsWith(@"\\",StringComparison.Ordinal)) {
                return !root.StartsWith(@"\\?\",StringComparison.Ordinal) &&
                    !root.StartsWith(@"\\.\",StringComparison.Ordinal) &&
                    root.Trim('\\').IndexOf('\\')>0;
            }
            return root.Length==3 && root[1]==':' && (root[2]=='\\' || root[2]=='/');
        }
        internal static FileStream Create(string folder, DateTime stamp,bool replay=false)
        {
            if(!ValidFolder(folder)) throw new IOException("请选一个路径较短的保存文件夹");
            Directory.CreateDirectory(folder);
            string name="洛茜 "+stamp.ToString("yyyy-MM-dd HH-mm-ss",CultureInfo.InvariantCulture)+(replay?" 回录":"");
            for(int n=0;n<1000;n++) {
                string path=Path.Combine(folder,name+(n==0?"":" ("+n+")")+".mp4");
                try { return new FileStream(path,FileMode.CreateNew,FileAccess.ReadWrite,FileShare.Read,131072,FileOptions.SequentialScan); }
                catch(IOException) { if(!File.Exists(path)) throw; }
            }
            throw new IOException("同名录像太多，请另选保存目录");
        }
        internal static string Duration(long seconds)
        {
            return string.Format(CultureInfo.InvariantCulture,"{0:00}:{1:00}:{2:00}",seconds/3600,seconds/60%60,seconds%60);
        }
    }
}
