using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;

namespace Rossi
{
    // One worker owns all offsets and task state. FileSystemWatcher handlers only
    // enqueue paths. No UI work or full chat deserialization on the watcher thread.
    internal sealed class SessionMonitor : IDisposable
    {
        internal sealed class Tail
        {
            public long Offset;
            public bool Ready, Child, SkipPartial;
            public int PrefixLength;
            public byte[] Prefix;
            public long NextPoll, Changed, BootEnd;
            public int Errors;
            public int Anchor;
        }

        readonly Dictionary<string,Tail> tails = new Dictionary<string,Tail>(StringComparer.OrdinalIgnoreCase);
        readonly Dictionary<string,string> titles = new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        readonly object sync = new object();
        readonly HashSet<string> dirty = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        readonly AutoResetEvent wake = new AutoResetEvent(false);
        readonly WorkTracker tracker = new WorkTracker();
        readonly byte[] buffer = new byte[65536];
        readonly string root, selected, titleFile;
        readonly Thread worker;
        readonly long started = WorkTracker.Now;
        volatile bool stopping, repair, titleRepair;
        FileSystemWatcher listener, titleListener;
        long nextScan, nextSweep, nextDiscovery, nextArchive;
        long nextTitles, nextTitleWatch, indexedAt=-1, indexedLength, indexOffset;
        int indexAnchor, titleDirty;
        readonly Dictionary<string,long> observedDays=new Dictionary<string,long>(StringComparer.OrdinalIgnoreCase);
        volatile WorkInfo current = new WorkInfo { Mode=ActionKind.Disconnected };
        internal WorkInfo Current { get { return current; } }
        internal long ReadBytes, IndexBytes;
        internal volatile int RootFiles, WatchEvents, Repairs, ParseErrors;
        internal volatile bool Watching;
        internal volatile bool ShowTitles=true,ShowPreviews;
        bool previewsEnabled;
        internal event Action<WorkInfo> Changed;

        internal SessionMonitor(string path, string only)
        {
            root=new DirectoryInfo(path).FullName;
            string parent=Path.GetDirectoryName(root.TrimEnd(Path.DirectorySeparatorChar,Path.AltDirectorySeparatorChar));
            titleFile=String.IsNullOrEmpty(parent)?null:Path.Combine(parent,"session_index.jsonl");
            selected=only ?? "";
            worker = new Thread(Loop) { IsBackground=true, Name="Rossi local session events", Priority=ThreadPriority.BelowNormal };
        }

        internal static string DefaultRoot()
        {
            string parent = Environment.GetEnvironmentVariable("CODEX_HOME");
            if (String.IsNullOrEmpty(parent)) parent = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),".codex");
            return Path.Combine(parent,"sessions");
        }

        internal void Start() { worker.Start(); }
        bool Matches(string path)
        {
            string name=Path.GetFileName(path);
            return name.StartsWith("rollout-",StringComparison.OrdinalIgnoreCase)
                && name.EndsWith(".jsonl",StringComparison.OrdinalIgnoreCase)
                && (selected.Length==0 || name.EndsWith(selected+".jsonl",StringComparison.OrdinalIgnoreCase));
        }
        void Notice(object sender, FileSystemEventArgs e)
        {
            if (stopping || !Matches(e.FullPath)) return;
            lock(sync)
            {
                if (stopping) return;
                if (dirty.Count<1024) dirty.Add(e.FullPath); else repair=true;
                WatchEvents++;
                wake.Set();
            }
        }
        void WatchError(object sender, ErrorEventArgs e)
        {
            lock(sync) { if (!stopping) {repair=true;wake.Set();} }
        }
        void Reconnect()
        {
            if (listener!=null) listener.Dispose();
            listener=null; Watching=false;
            if (!Directory.Exists(root)) return;
            listener = new FileSystemWatcher(root,"*.jsonl");
            listener.IncludeSubdirectories=true;
            listener.NotifyFilter=NotifyFilters.FileName | NotifyFilters.Size | NotifyFilters.LastWrite;
            listener.InternalBufferSize=32768;
            listener.Changed+=Notice; listener.Created+=Notice; listener.Renamed+=Notice;
            listener.Error+=WatchError;
            listener.EnableRaisingEvents=true;
            Watching=true;
        }

        static IEnumerable<DirectoryInfo> Dated(DirectoryInfo root,int digits)
        {
            if(!root.Exists || (root.Attributes&FileAttributes.ReparsePoint)!=0) yield break;
            foreach(var sub in root.EnumerateDirectories()){
                int value;
                if(sub.Name.Length==digits && Int32.TryParse(sub.Name,out value) &&
                   (sub.Attributes&FileAttributes.ReparsePoint)==0) yield return sub;
            }
        }
        // A newly moved directory or a lost Created notification need not wait
        // for the archive scan. Check directory metadata, not every historical file.
        void Discover(long now)
        {
            nextDiscovery=now+1250;
            var local=DateTime.Today;
            var utc=DateTime.UtcNow.Date;
            if(observedDays.Count>4)observedDays.Clear();
            InspectDay(local);
            if(local!=utc)InspectDay(utc);
        }
        void InspectDay(DateTime day)
        {
            var dir=new DirectoryInfo(Path.Combine(root,day.ToString("yyyy/MM/dd",System.Globalization.CultureInfo.InvariantCulture)));
            try
            {
                if(!dir.Exists || (dir.Attributes&FileAttributes.ReparsePoint)!=0){observedDays.Remove(dir.FullName);return;}
                long previous,stamp=dir.LastWriteTimeUtc.Ticks;
                if(observedDays.TryGetValue(dir.FullName,out previous) && previous==stamp)return;
                foreach(var file in dir.EnumerateFiles("rollout-*.jsonl")){
                    if(stopping)return;
                    if(!Matches(file.FullName))continue;
                    Tail t;
                    if(!tails.TryGetValue(file.FullName,out t))
                        Update(file.FullName,true,false,file.LastWriteTimeUtc.Ticks/TimeSpan.TicksPerMillisecond);
                    else if(t.Ready && !t.Child && file.Length!=t.Offset)Update(file.FullName,false);
                }
                observedDays[dir.FullName]=stamp;
            }
            catch(IOException){}catch(UnauthorizedAccessException){}
        }
        void Scan(long now)
        {
            // Watch every date subtree, including old chats resumed today. Keep
            // startup bounded, and accept new writes regardless of creation date.
            nextScan=now+120000;
            if (!Directory.Exists(root)) return;
            var list = new List<FileInfo>();
            if(now>=nextArchive || selected.Length>0)
            {
                nextArchive=now+20*60000;
                foreach(var year in Dated(new DirectoryInfo(root),4))
                foreach(var month in Dated(year,2))
                foreach(var day in Dated(month,2))
                {
                    if(stopping)return;
                    foreach(var file in day.EnumerateFiles("rollout-*.jsonl"))
                        if(Matches(file.FullName))list.Add(file);
                }
            }
            else
            {
                for(int day=0;day<3;day++){
                    var when=DateTime.Today.AddDays(-day);
                    var dir=new DirectoryInfo(Path.Combine(root,when.ToString("yyyy/MM/dd",System.Globalization.CultureInfo.InvariantCulture)));
                    if(!dir.Exists || (dir.Attributes & FileAttributes.ReparsePoint)!=0)continue;
                    list.AddRange(dir.EnumerateFiles("rollout-*.jsonl").Where(f=>Matches(f.FullName)));
                }
            }
            int parents=0;
            foreach(var f in list.OrderByDescending(i=>i.LastWriteTimeUtc).Take(1600))
            {
                if (stopping) break;
                Tail tail;
                if (!tails.TryGetValue(f.FullName,out tail))
                    tail=Update(f.FullName,true,false,f.LastWriteTimeUtc.Ticks/TimeSpan.TicksPerMillisecond);
                else if(tail.Ready && !tail.Child && f.Length!=tail.Offset)
                    tail=Update(f.FullName,false);
                if (tail.Ready && !tail.Child && ++parents>=160 && f.LastWriteTimeUtc<DateTime.UtcNow.AddHours(-8))break;
            }
        }

        static FileStream Open(string path)
        {
            return new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete,4096,FileOptions.SequentialScan);
        }
        // A rotation may replace the file with a longer file in one operation.
        // Remember only a short numerical fingerprint at the previous end.
        int Fingerprint(FileStream f,long end)
        {
            int length=(int)Math.Min(40,end);
            f.Position=end-length;
            int count=f.Read(buffer,0,length);
            int x=17;
            for(int i=0;i<count;i++) x=unchecked(x*31+buffer[i]);
            return x;
        }

        Tail Update(string path,bool initial,bool notified=false,long lastWrite=0)
        {
            Tail t;
            long now=WorkTracker.Now;
            if (!tails.TryGetValue(path,out t)) tails[path]=t=new Tail();
            if (t.Child) return t;
            try
            {
                if (!t.Ready && (File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0) {t.Child=true;return t;}
                using (var f=Open(path))
                {
                    long length=f.Length;
                    if (length<t.Offset || (t.Ready && t.Offset>0 && (length!=t.Offset || notified) && Fingerprint(f,t.Offset)!=t.Anchor))
                    {
                        t=new Tail(); tails[path]=t; f.Position=0;
                    }
                    if (!t.Ready)
                    {
                        int n=f.Read(buffer,0,Math.Min(buffer.Length,8192));
                        int end=Array.IndexOf<byte>(buffer,10,0,n);
                        if (end<0 && n<8192) {t.NextPoll=now+240;return t;}
                        string header=Encoding.UTF8.GetString(buffer,0,end<0?n:end);
                        t.Child=Envelope.IsChild(header);
                        t.Ready=true;
                        if (t.Child) { t.Prefix=null;return t; }
                        t.Prefix=new byte[2048];
                        t.BootEnd=initial?length:0;
                        t.Changed=initial && lastWrite>0?Math.Min(lastWrite,now):now;
                        t.Offset=Math.Max(0,length-128*1024);
                        if(t.Offset>0){f.Position=t.Offset-1;t.SkipPartial=f.ReadByte()!=10;}
                    }
                    if (length>t.Offset)
                    {
                        f.Position=t.Offset;
                        long stop=Math.Min(length,t.Offset+4*1024*1024);
                        while (t.Offset<stop && !stopping)
                        {
                            int count=f.Read(buffer,0,(int)Math.Min(buffer.Length,stop-t.Offset));
                            if (count<=0) break;
                            Consume(path,t,count);
                            t.Offset+=count;
                            Interlocked.Add(ref ReadBytes,count);
                        }
                        t.Anchor=Fingerprint(f,t.Offset);
                        if (!initial) t.Changed=now;
                        if (t.Offset<length)
                        {
                            lock(sync) { dirty.Add(path);wake.Set(); }
                        }
                    }
                }
                t.Errors=0;
                // On Windows a writer may keep a handle open while notifications
                // and LastWriteTime lag. Test file length, without reparsing bytes.
                // Watcher events always bypass this fallback. Poll actively
                // written sessions quickly, stagger cold files over ~3-4 s.
                long age=now-t.Changed;
                // A quiet thread may still be open on screen. Give sessions
                // within the display history a faster fallback than archives.
                int poll=tracker.Busy(path) || age<15000 ? 140 :
                    age<120000 ? 285 : age<8L*3600000 ? 650 :
                    2700+Math.Abs(path.GetHashCode()%1200);
                t.NextPoll=now+poll;
            }
            catch (FileNotFoundException) { tails.Remove(path); }
            catch (DirectoryNotFoundException) { tails.Remove(path); }
            catch (Exception ex)
            {
                if (!(ex is IOException) && !(ex is UnauthorizedAccessException)) throw;
                t.Errors++; t.NextPoll=now+Math.Min(30000,150L<<Math.Min(8,t.Errors-1));
            }
            return t;
        }

        void Consume(string path,Tail t,int count)
        {
            int i=0;
            while (i<count)
            {
                int e=Array.IndexOf<byte>(buffer,10,i,count-i);
                int available=(e<0?count:e)-i;
                if(!t.SkipPartial && t.Prefix.Length<8192 && t.PrefixLength+available>t.Prefix.Length)
                    Array.Resize(ref t.Prefix,8192);
                int amount=Math.Min(available,t.Prefix.Length-t.PrefixLength);
                if (!t.SkipPartial && amount>0)
                {
                    Buffer.BlockCopy(buffer,i,t.Prefix,t.PrefixLength,amount);
                    t.PrefixLength+=amount;
                }
                if (e<0) break;
                if (!t.SkipPartial && t.PrefixLength>0)
                {
                    try
                    {
                        string kind,turn;
                        long at;
                        string header=Encoding.UTF8.GetString(t.Prefix,0,t.PrefixLength);
                        if (Envelope.Parse(header,out kind,out turn,out at))
                        {
                            string preview=ShowPreviews && ShowTitles && (kind=="end" || kind=="ask")?Envelope.PreviewLine(header,kind):"";
                            tracker.Accept(path,kind,turn,at,t.Offset+e<t.BootEnd && at<started,preview);
                        }
                    }
                    catch (System.Text.RegularExpressions.RegexMatchTimeoutException) { ParseErrors++; }
                }
                Array.Clear(t.Prefix,0,t.PrefixLength);
                t.PrefixLength=0;t.SkipPartial=false;i=e+1;
            }
        }

        // Index updates are independent of rollout writes. The lightweight
        // parent watcher only wakes the existing worker; polling still covers
        // held handles, unsupported watchers, and transient sharing violations.
        void TitleNotice(object sender,FileSystemEventArgs e)
        {
            lock(sync){if(!stopping){Interlocked.Exchange(ref titleDirty,1);wake.Set();}}
        }
        void TitleError(object sender,ErrorEventArgs e)
        {
            lock(sync){if(!stopping){titleRepair=true;wake.Set();}}
        }
        void StopTitles()
        {
            if(titleListener!=null){titleListener.Dispose();titleListener=null;}
            nextTitleWatch=nextTitles=0;
        }
        void StartTitles(long now)
        {
            if(titleRepair){titleRepair=false;StopTitles();}
            if(titleListener!=null || now<nextTitleWatch)return;
            nextTitleWatch=now+30000;
            try{
                titleListener=new FileSystemWatcher(Path.GetDirectoryName(titleFile),Path.GetFileName(titleFile));
                titleListener.NotifyFilter=NotifyFilters.FileName|NotifyFilters.Size|NotifyFilters.LastWrite;
                titleListener.Changed+=TitleNotice;titleListener.Created+=TitleNotice;
                titleListener.Renamed+=TitleNotice;titleListener.Deleted+=TitleNotice;
                titleListener.Error+=TitleError;titleListener.EnableRaisingEvents=true;
            }
            catch(Exception ex){
                if(!(ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException))throw;
                if(titleListener!=null)titleListener.Dispose();
                titleListener=null;
            }
        }
        void ForgetTitles()
        {
            titles.Clear();indexedAt=-1;indexedLength=indexOffset=0;
        }
        void Names(long now)
        {
            if(selected=="test" || titleFile==null)return;
            StartTitles(now);
            bool notified=Interlocked.Exchange(ref titleDirty,0)!=0;
            if(!notified && now<nextTitles)return;
            nextTitles=now+950;
            try
            {
                var fi=new FileInfo(titleFile);
                if(!fi.Exists || (fi.Attributes&FileAttributes.ReparsePoint)!=0){ForgetTitles();return;}
                using(var f=Open(titleFile))
                {
                    long length=f.Length,stamp=fi.LastWriteTimeUtc.Ticks;
                    if(length==indexedLength && indexedAt==stamp &&
                        (!notified || Fingerprint(f,length)==indexAnchor))return;
                    bool append=length>indexedLength && indexedLength>0 && titles.Count<12000 &&
                        Fingerprint(f,indexedLength)==indexAnchor;
                    long from=Math.Max(append?indexOffset:0,length-512*1024);
                    f.Position=from;
                    int size=(int)(length-from);
                    var data=size<=buffer.Length?buffer:new byte[size];
                    for(int pos=0;pos<size;){
                        int got=f.Read(data,pos,size-pos);
                        if(got==0)throw new EndOfStreamException();
                        pos+=got;
                    }
                    Interlocked.Add(ref IndexBytes,size);
                    if(!append)titles.Clear();
                    var json=new System.Web.Script.Serialization.JavaScriptSerializer{MaxJsonLength=8192};
                    // Retain the byte offset of the final incomplete line so a
                    // split JSON row or UTF-8 character can finish on the next write.
                    int begin=0;
                    if(size>=3 && data[0]==239 && data[1]==187 && data[2]==191)begin=3;
                    for(int i=begin;i<size && !stopping;i++){
                        if(data[i]!=10 && i!=size-1)continue;
                        int count=(data[i]==10?i:i+1)-begin;
                        if(count>=10 && count<=32768 && data[begin]=='{'){
                            try{
                                string line=Encoding.UTF8.GetString(data,begin,count);
                                var row=json.Deserialize<Dictionary<string,string>>(line);
                                string id,title;
                                if(row!=null && row.TryGetValue("id",out id) && !String.IsNullOrEmpty(id)
                                   && row.TryGetValue("thread_name",out title) && !String.IsNullOrWhiteSpace(title)){
                                    title=title.Replace('\r',' ').Replace('\n',' ').Replace('\t',' ').Trim();
                                    titles[id]=title.Substring(0,Math.Min(70,title.Length));
                                }
                            }
                            catch(ArgumentException){}catch(InvalidOperationException){}
                        }
                        if(data[i]==10)begin=i+1;
                    }
                    indexAnchor=Fingerprint(f,length);
                    indexOffset=from+begin;
                    indexedAt=stamp;indexedLength=length;
                }
            }
            catch(Exception ex){
                // A malformed or temporarily locked optional title index must
                // never tear down monitoring for the conversations themselves.
                if(ex is OutOfMemoryException || ex is StackOverflowException)throw;
                nextTitles=now+(ex is IOException || ex is UnauthorizedAccessException?230:3000);
            }
        }
        static bool LabelsChanged(Entry[] a,Entry[] b)
        {
            if(a.Length!=b.Length)return true;
            for(int i=0;i<a.Length;i++)
                if(a[i].Id!=b[i].Id || a[i].Title!=b[i].Title || a[i].Preview!=b[i].Preview)return true;
            return false;
        }
        void Publish(bool online)
        {
            var previous=current;
            if(previewsEnabled && (!ShowPreviews || !ShowTitles))tracker.ForgetPreviews();
            previewsEnabled=ShowTitles && ShowPreviews;
            var next=tracker.Snapshot(online);
            if(ShowTitles && (next.Entries.Length>0 || next.Recent.Length>0))
            {
                Names(WorkTracker.Now);
                foreach(var item in next.Entries.Concat(next.Recent))
                {
                    string title;
                    if(titles.TryGetValue(item.Id,out title))item.Title=title;
                }
            }
            else{
                if(titleListener!=null)StopTitles();
                if(!ShowTitles && indexedAt!=-1){ForgetTitles();nextTitles=0;}
            }
            if(previous.Revision==next.Revision &&
                (LabelsChanged(previous.Entries,next.Entries) || LabelsChanged(previous.Recent,next.Recent)))
                next.Revision=++tracker.Revision;
            current=next;
            if(previous.Mode!=next.Mode || previous.Revision!=next.Revision || previous.Active!=next.Active || previous.Online!=next.Online)
            {
                var handler=Changed;
                if(handler!=null && !stopping)handler(next);
            }
        }

        void Loop()
        {
            while(!stopping)
            {
                try
                {
                    long now=WorkTracker.Now;
                    if (repair || !Watching || now>=nextScan)
                    {
                        if (repair || !Watching || !Directory.Exists(root))
                        {
                            if(repair) Repairs++;
                            repair=false;nextArchive=0;
                            Reconnect();
                        }
                        if (Watching) Scan(now);
                    }
                    if (Watching)
                    {
                        List<string> files;
                        lock(sync) { files=dirty.ToList();dirty.Clear(); }
                        foreach(string file in files) Update(file,false,true);
                        bool discover=now>=nextDiscovery;
                        if(discover)Discover(now);
                        if(now>=nextSweep || discover || (RootFiles==0 && files.Count>0))
                        {
                            foreach(var key in tails.Where(k=>!k.Value.Child && k.Value.NextPoll<=now).Select(k=>k.Key).ToArray())
                                Update(key,false);
                            RootFiles=tails.Values.Count(t=>!t.Child && t.Ready && t.Errors<4);
                            nextSweep=now+320;
                            if (tails.Count>800)
                                foreach(var old in tails.Where(p=>(p.Value.Child || now-p.Value.Changed>7200000) && !tracker.Busy(p.Key)).Take(180).Select(p=>p.Key).ToArray())
                                    tails.Remove(old);
                        }
                    }
                    Publish(Watching && RootFiles>0);
                    if(current.Active>0 || now-current.LastEvent<15000)nextSweep=Math.Min(nextSweep,now+160);
                }
                catch (Exception ex)
                {
                    if (ex is OutOfMemoryException || ex is StackOverflowException) throw;
                    repair=true; Watching=false; Publish(false);
                }
                if(!stopping){
                    // Coalesce cascades of notifications without an extra sleep
                    // after every timeout or missing a scheduled catch-up sweep.
                    int delay=Watching?(int)Math.Max(1,Math.Min(320,nextSweep-WorkTracker.Now)):1000;
                    if(wake.WaitOne(delay) && Watching && !stopping)Thread.Sleep(10);
                }
            }
            if (listener!=null) listener.Dispose();
            StopTitles();
        }

        public void Dispose()
        {
            lock(sync) { stopping=true;wake.Set(); }
            if (!worker.IsAlive || worker.Join(1800)) wake.Dispose();
        }
    }
}
