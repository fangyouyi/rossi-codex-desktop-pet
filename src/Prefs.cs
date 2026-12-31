using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

namespace Rossi
{
    internal sealed class Prefs
    {
        public int X=int.MinValue,Y=int.MinValue;
        public int Size=180;
        public bool Island=true, Titles=true, Stay=true, Top=true, Fullscreen=true, Eco=false, AutoNap=true;
        public bool Gaze=true, Reminder=false, ShowIdle=false, Dark=false;
        public int FrameLimit=60, FocusLength=ClockState.DefaultFocus, BreakLength=ClockState.DefaultBreak;
        public int LongBreakLength=ClockState.DefaultLongBreak, LongBreakEvery=ClockState.DefaultEvery;
        public int TimerLength,CompletedFocus;
        public bool AutoCycle,LongBreak;
        // 0: compact activity symbol, expand for decisions and results, 1: always show task context, 2: on demand only.
        public int ActivityDisplay=0;
        public int StandMinutes=45;
        public int ShotKey=ShotHotkey.Default,ShotRadius=0;
        // Temporary tool choices live with the running companion only.
        internal ShotStyles LastShotStyles;
        public bool ShotLoupe=true,ShotHide=true,ShotAutoRead=false,ShotMotion=true;
        public bool RevealResults=true,AutoOpen=true,Dim=false,ShowPreviews=false,WatchCodex=true;
        public bool QuietMode {get {return ActivityDisplay==2;}}
        public long FocusUntil, FocusPausedMs, LastBreak;
        public bool ShortBreak;
        public static readonly string DataRoot=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"RossiCompanion");
        internal static string UserSettings { get {return Path.Combine(DataRoot,"preferences.json");} }
        internal bool Recovered {get;private set;}
        internal bool SaveFailed {get;private set;}
        internal static Prefs Read(string path)
        {
            var p=ReadOne(path);
            if(p!=null)return p;
            if(!File.Exists(path) && !File.Exists(path+".bak"))return new Prefs();
            p=ReadOne(path+".bak")??new Prefs();
            // A backup can predate a cancellation or a privacy opt-out.
            p.FocusUntil=p.FocusPausedMs=0;p.TimerLength=p.CompletedFocus=0;
            p.AutoCycle=p.ShortBreak=p.LongBreak=false;
            p.Titles=p.ShowPreviews=false;p.Recovered=true;
            return p;
        }
        static Prefs ReadOne(string path)
        {
            try
            {
                var info=new FileInfo(path);
                if(info.Exists && info.Length<16384 && (info.Attributes&FileAttributes.ReparsePoint)==0)
                {
                    var p=new JavaScriptSerializer().Deserialize<Prefs>(File.ReadAllText(path,new UTF8Encoding(false,true)));
                    if(p==null)return null;
                    p.Size=Math.Max(120,Math.Min(380,p.Size));
                    if(!p.Island){p.Island=true;p.ActivityDisplay=2;p.AutoOpen=false;}
                    if(p.ActivityDisplay<0 || p.ActivityDisplay>2)p.ActivityDisplay=0;
                    if(p.StandMinutes!=0 && p.StandMinutes!=30 && p.StandMinutes!=45 && p.StandMinutes!=60)p.StandMinutes=45;
                    if(p.FrameLimit!=30 && p.FrameLimit!=60) p.FrameLimit=60;
                    if(!ShotHotkey.Valid((System.Windows.Forms.Keys)p.ShotKey))p.ShotKey=0;
                    if(p.ShotRadius!=8 && p.ShotRadius!=16 && p.ShotRadius!=24)p.ShotRadius=0;
                    ClockState.Normalize(p,WorkTracker.Now);
                    if(p.LastBreak<0 || p.LastBreak>WorkTracker.Now) p.LastBreak=0;
                    return p;
                }
            }
            catch(Exception) {}
            return null;
        }
        internal bool Save(string path)
        {
            SaveFailed=true;
            string tmp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                var bytes=new UTF8Encoding(false,true).GetBytes(new JavaScriptSerializer().Serialize(this));
                using(var file=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                    file.Write(bytes,0,bytes.Length);file.Flush(true);
                }
                if(File.Exists(path)){
                    if((File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)return false;
                    var backup=Recovered?path+".damaged-"+Guid.NewGuid().ToString("N"):path+".bak";
                    if(File.Exists(backup) && (File.GetAttributes(backup)&FileAttributes.ReparsePoint)!=0)return false;
                    File.Replace(tmp,path,backup);
                }
                else File.Move(tmp,path);
                Recovered=SaveFailed=false;
                return true;
            }
            catch(Exception) { return false; }
            finally{
                try{if(File.Exists(tmp))File.Delete(tmp);}
                catch(IOException){}catch(UnauthorizedAccessException){}
            }
        }
    }

    // Local acknowledgements live only for this run. They do not mark anything as read in Codex.
    internal sealed class Inbox
    {
        readonly Dictionary<string,long> seen=new Dictionary<string,long>(StringComparer.OrdinalIgnoreCase);
        internal readonly List<Entry> Rows=new List<Entry>();
        internal int Fresh, Errors;
        internal readonly List<Entry> Recent=new List<Entry>();
        // The combined list is only for the explicit history toggle.
        internal readonly List<Entry> Cards=new List<Entry>();
        // Only completions awaiting or currently in a transient alert. Keep
        // their identity across snapshots without keeping stale title text.
        internal readonly List<Entry> Results=new List<Entry>();
        internal int Version {get;private set;}
        internal int AttentionCount {get{return Status.Waiting+Fresh+Errors;}}
        internal WorkInfo Status=new WorkInfo();
        internal void Update(WorkInfo info)
        {
            bool arrived=info.Successes>Status.Successes || info.Failures>Status.Failures;
            var previous=arrived?ResultStamps(Rows):null;
            var queued=Results.Count>0?ResultStamps(Results):null;
            Results.Clear();
            Status=info;
            Rows.Clear();Recent.Clear();Cards.Clear();Version++;
            var included=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            Fresh=Errors=0;
            foreach(var item in info.Entries)
            {
                if(Terminal(item))
                {
                    long stamp;
                    if(seen.TryGetValue(item.Id,out stamp) && stamp>=item.Changed) continue;
                    bool fresh=arrived && (!previous.TryGetValue(item.Id,out stamp) || stamp!=item.Changed);
                    bool pending=queued!=null && queued.TryGetValue(item.Id,out stamp) && stamp==item.Changed;
                    if(fresh || pending)Results.Add(item);
                    if(item.Mode==ActionKind.Finished) Fresh++;
                    else Errors++;
                }
                Rows.Add(item);
                included.Add(item.Id);
            }
            if(Results.Count>1)Results.Sort((a,b)=>b.Changed.CompareTo(a.Changed));
            Rows.Sort((a,b)=>{
                int k=Rank(a).CompareTo(Rank(b));
                if(k!=0) return k;
                k=b.Changed.CompareTo(a.Changed);
                return k!=0?k:a.Order.CompareTo(b.Order);
            });
            Cards.AddRange(Rows);
            foreach(var past in info.Recent){
                if(past.Historical || !included.Add(past.Id))continue;
                var copy=past.AsRecent();
                Recent.Add(copy);
                Cards.Add(copy);
            }
            if(seen.Count>200)
            {
                var drop=new List<string>();
                foreach(var p in seen) if(WorkTracker.Now-p.Value>8*3600000) drop.Add(p.Key);
                foreach(var key in drop) seen.Remove(key);
            }
        }
        static Dictionary<string,long> ResultStamps(List<Entry> entries){
            var stamps=new Dictionary<string,long>(StringComparer.OrdinalIgnoreCase);
            foreach(var item in entries)if(Terminal(item))stamps[item.Id]=item.Changed;
            return stamps;
        }
        internal static bool Terminal(Entry item) {return item.Mode==ActionKind.Finished || item.Mode==ActionKind.Failed;}
        internal static int Rank(Entry item)
        {
            switch(item.Mode) {
                case ActionKind.Waiting:return 0;
                case ActionKind.Failed:return 1;
                case ActionKind.Finished:return 2;
                case ActionKind.Reviewing:return 3;
                default:return 4;
            }
        }
        internal void Read(Entry item)
        {
            if(item!=null && Terminal(item)) seen[item.Id]=item.Changed;
            Update(Status);
        }
        internal void Clear()
        {
            foreach(var item in Rows) if(Terminal(item)) seen[item.Id]=item.Changed;
            Update(Status);
        }
        internal bool HasNotice {get {return Fresh+Errors>0;}}
        internal static string ShortName(Entry e,bool titles)
        {
            if(titles && !String.IsNullOrWhiteSpace(e.Title))return e.Title;
            Guid parsed;
            string code=Guid.TryParseExact(e.Id,"D",out parsed)?e.Id.Substring(32,4).ToUpperInvariant():e.Order.ToString("00");
            return "对话 "+code;
        }
        internal static string NewTarget(bool web){return web?"https://chatgpt.com/":"codex://threads/new";}
        internal static string OpenTarget(Entry e)
        {
            Guid id;
            if(e==null || !Guid.TryParseExact(e.Id,"D",out id) || id==Guid.Empty) return null;
            return "codex://threads/"+id.ToString("D");
        }
    }
}
