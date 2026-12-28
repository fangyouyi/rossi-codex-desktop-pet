using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

namespace Rossi
{
    internal sealed class PromptItem {
        internal const int ContentLimit=524288;
        public string Id="",Title="",Body="";
        public bool Star;
        public List<string> Tags=new List<string>();
        internal PromptItem Copy(){
            var copy=(PromptItem)MemberwiseClone();
            copy.Tags=new List<string>(Tags);return copy;
        }
        public bool Match(string tag,bool stars,string query){
            if(stars && !Star)return false;
            if(!String.IsNullOrEmpty(tag) && !Tags.Exists(x=>DeskBook.Same(x,tag)))return false;
            if(String.IsNullOrWhiteSpace(query))return true;
            foreach(var term in query.Split(new[]{' ','\t','\r','\n','　'},StringSplitOptions.RemoveEmptyEntries)){
                if(term.Length>1 && (term[0]=='#' || term[0]=='＃')){
                    if(!Tags.Exists(x=>DeskBook.Same(x,term.Substring(1))))return false;
                }
                else if(!DeskBook.Contains(Title,term) && !DeskBook.Contains(Body,term) && !Tags.Exists(x=>DeskBook.Contains(x,term)))return false;
            }
            return true;
        }
    }
    internal sealed class NoteItem {
        public string Id="",Title="",Body="";
        public bool Pinned;
        public int? Left,Top;
        public long Modified;
        internal NoteItem Copy(){return (NoteItem)MemberwiseClone();}
    }
    internal sealed class PlanItem {
        public string Id="",Title="",Body="",Day="",Time="",LastAlert="";
        public bool Daily;
        public List<string> Done=new List<string>();
        internal PlanItem Copy(){
            var copy=(PlanItem)MemberwiseClone();
            copy.Done=new List<string>(Done);return copy;
        }
        public bool Occurs(string date){return Daily?String.CompareOrdinal(Day,date)<=0:Day==date;}
        public bool IsDue(DateTime at){
            string key=DeskBook.DateKey(at);
            return Time!="" && Occurs(key) && !Checked(key) && String.CompareOrdinal(Time,at.ToString("HH:mm",CultureInfo.InvariantCulture))<=0;
        }
        public bool Checked(string date){return Done.Contains(date);}
        public void Toggle(string date){
            if(!Occurs(date))throw new ArgumentException("day");
            if(!Done.Remove(date))Done.Add(date);
        }
    }
    internal sealed class DeskBook {
        public int Version=1;
        public List<string> Tags=new List<string>();
        public List<PromptItem> Prompts=new List<PromptItem>();
        public List<NoteItem> Notes=new List<NoteItem>();
        public List<PlanItem> Tasks=new List<PlanItem>();
        // Immutable text can be shared across snapshots. Copy every mutable
        // row and list before editing, then publish only after a durable write.
        internal DeskBook Copy(){
            return new DeskBook{Version=Version,Tags=new List<string>(Tags),
                Prompts=Prompts.ConvertAll(p=>p.Copy()),Notes=Notes.ConvertAll(n=>n.Copy()),Tasks=Tasks.ConvertAll(t=>t.Copy())};
        }
        public static string DateKey(DateTime t){return t.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture);}
        public static bool ParseDay(string text,out DateTime day){
            return DateTime.TryParseExact(text,"yyyy-MM-dd",CultureInfo.InvariantCulture,DateTimeStyles.None,out day) &&
                day.Year>=1900 && day.Year<=2199;
        }
        public static string ParseTime(string text){
            if(String.IsNullOrWhiteSpace(text))return "";
            DateTime dt;
            return DateTime.TryParseExact(text.Trim().Replace('：',':'),new[]{"H:mm","HH:mm","HHmm"},CultureInfo.InvariantCulture,DateTimeStyles.None,out dt)?dt.ToString("HH:mm",CultureInfo.InvariantCulture):null;
        }
        public static string Id(){return Guid.NewGuid().ToString("N");}
        public static bool Same(string a,string b){return String.Equals(a,b,StringComparison.OrdinalIgnoreCase);}
        public static bool Contains(string a,string b){return (a??"").IndexOf(b??"",StringComparison.OrdinalIgnoreCase)>=0;}
        public static string Short(string body,int max){
            var s=(body??"").Trim();
            int n=s.IndexOfAny(new[]{'\r','\n'});if(n>=0)s=s.Substring(0,n);
            if(s.Length<=max)return s;
            int p=max;if(char.IsHighSurrogate(s[p-1]))p--;
            return s.Substring(0,p)+"…";
        }
        public static void Summary(string title,string body,out string heading,out string preview){
            string text=body.Trim();
            heading=title;
            if(String.IsNullOrEmpty(title)){
                int n=text.IndexOfAny(new[]{'\r','\n'});
                // A single untitled paragraph reads once. Split long lines at
                // a grapheme boundary so the rest is still visible below.
                if(n<0)n=text.Length;
                if(n>20){
                    string first=text.Substring(0,Math.Min(n,96));
                    int cut=0;
                    var it=StringInfo.GetTextElementEnumerator(first);
                    while(it.MoveNext() && it.ElementIndex<=20)cut=it.ElementIndex;
                    if(cut>0)n=cut;
                }
                heading=text.Substring(0,n).TrimEnd();
                text=text.Substring(n).TrimStart();
            }
            int last=Math.Min(240,text.Length);
            if(last>0 && char.IsHighSurrogate(text[last-1]))last--;
            preview=text.Substring(0,last);
        }
        public string Tag(string value){
            string key=value.Trim().TrimStart('#').Trim();
            if(key.Length==0 || key.Length>32)throw new ArgumentException("tag");
            var found=Tags.Find(x=>Same(x,key));
            if(found!=null)return found;
            Tags.Add(key);return key;
        }
        public void ChangeTag(string from,string to){
            int i=Tags.FindIndex(x=>Same(x,from));
            if(i<0)return;
            string next=(to??"").Trim();
            bool remove=next.Length==0;
            if(next.Length>32)throw new ArgumentException("tag");
            if(!remove && Tags.Exists(x=>Same(x,next)&& !Same(x,from)))throw new ArgumentException("duplicate");
            if(remove)Tags.RemoveAt(i);else Tags[i]=next;
            foreach(var p in Prompts){
                int k=p.Tags.FindIndex(v=>Same(v,from));
                if(k>=0){if(remove)p.Tags.RemoveAt(k);else p.Tags[k]=next;}
            }
        }
        public List<PlanItem> ListDay(DateTime date){
            var key=DateKey(date);
            return Tasks.Where(x=>x.Occurs(key)).OrderBy(x=>x.Checked(key))
                .ThenBy(x=>x.Time==""?"99:99":x.Time,StringComparer.Ordinal).ToList();
        }
        public List<PlanItem> Due(DateTime now){
            string date=DateKey(now);int mins=now.Hour*60+now.Minute;
            return Tasks.FindAll(t=>{
                if(String.IsNullOrEmpty(t.Time) || !t.Occurs(date) || t.Checked(date) || t.LastAlert==date)return false;
                int when=Int32.Parse(t.Time.Substring(0,2))*60+Int32.Parse(t.Time.Substring(3,2));
                return mins>=when && mins-when<5;
            });
        }
        internal void Validate(){
            if(Version!=1 || Prompts==null || Notes==null || Tasks==null || Tags==null)throw new InvalidDataException();
            var ids=new HashSet<string>();
            foreach(string s in Tags)if(String.IsNullOrWhiteSpace(s) || s.Length>32)throw new InvalidDataException();
            foreach(var p in Prompts)
                if(p==null || String.IsNullOrEmpty(p.Id) || !ids.Add(p.Id) || p.Tags==null || p.Tags.Exists(t=>!Tags.Contains(t)) || p.Title==null || String.IsNullOrWhiteSpace(p.Body))throw new InvalidDataException();
            foreach(var n in Notes)
                if(n==null || String.IsNullOrEmpty(n.Id) || !ids.Add(n.Id) || n.Title==null || n.Body==null)throw new InvalidDataException();
            DateTime dummy;
            foreach(var t in Tasks)
                if(t==null || String.IsNullOrEmpty(t.Id) || !ids.Add(t.Id) || t.Done==null || String.IsNullOrWhiteSpace(t.Title) || t.Body==null ||
                !ParseDay(t.Day,out dummy) || t.Time==null || ParseTime(t.Time)!=t.Time)throw new InvalidDataException();
        }
    }

    // A displayed reminder may be temporarily covered by a timer. Remember
    // only the due IDs and schedules, not a stale copy of the whole book.
    internal sealed class TaskReminder {
        readonly string day;
        readonly Dictionary<string,string> schedules;
        internal TaskReminder(string day,List<PlanItem> rows){
            this.day=day;schedules=rows.ToDictionary(t=>t.Id,t=>t.Time);
        }
        internal string Describe(DeskBook book){
            int count=0;string text="";
            foreach(var row in book.Tasks){
                string time;
                if(!schedules.TryGetValue(row.Id,out time) || row.Time!=time || row.LastAlert!=day ||
                   !row.Occurs(day) || row.Checked(day))continue;
                count++;text=row.Title;
            }
            return count==0?"":count==1?DeskBook.Short(text,12):count+" 项任务";
        }
    }

    // Only this companion owns this separate file. Never include the user's
    // library in a release, a test run, a Codex session or a diagnostic log.
    internal sealed class DeskStore {
        readonly string path;
        internal readonly DeskOptions Options;
        readonly object gate=new object();
        readonly JavaScriptSerializer format=new JavaScriptSerializer{MaxJsonLength=32*1024*1024,RecursionLimit=20};
        volatile DeskBook current;
        public bool Recovered {get;private set;}
        public bool Unavailable {get;private set;}
        public DeskBook Snapshot {get{return current;}}
        internal DeskStore(string folder){
            Options=DeskOptions.Read(folder);
            path=Path.Combine(folder,"desk.json");
            current=new DeskBook();
            if(!File.Exists(path) && !File.Exists(path+".bak"))return;
            try {current=Read(path);}
            catch(Exception){
                try{current=Read(path+".bak");Recovered=true;}
                catch(Exception){Unavailable=true;}
            }
        }
        DeskBook Read(string file){
            var info=new FileInfo(file);
            if(!info.Exists || info.Length>128*1024*1024 || (info.Attributes&FileAttributes.ReparsePoint)!=0)throw new InvalidDataException();
            var json=File.ReadAllText(file,new UTF8Encoding(false,true));
            if(!json.Contains("\"Version\"") || !json.Contains("\"Prompts\"") || !json.Contains("\"Notes\"") || !json.Contains("\"Tasks\""))throw new InvalidDataException();
            var doc=format.Deserialize<DeskBook>(json);
            if(doc==null)throw new InvalidDataException();doc.Validate();return doc;
        }
        internal bool Commit(Action<DeskBook> edit){
            lock(gate){
                if(Unavailable)return false;
                string tmp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
                try{
                    var next=current.Copy();
                    edit(next);next.Validate();
                    byte[] bytes=new UTF8Encoding(false,true).GetBytes(format.Serialize(next));
                    Directory.CreateDirectory(Path.GetDirectoryName(path));
                    using(var stream=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                        stream.Write(bytes,0,bytes.Length);stream.Flush(true);
                    }
                    if(File.Exists(path)){
                        if((File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)throw new IOException();
                        string prior=Recovered?path+".damaged-"+Guid.NewGuid().ToString("N"):path+".bak";
                        File.Replace(tmp,path,prior);
                    }else File.Move(tmp,path);
                    current=next;Recovered=false;return true;
                }
                catch(Exception){return false;}
                finally{try{if(File.Exists(tmp))File.Delete(tmp);}catch(IOException){}catch(UnauthorizedAccessException){}}
            }
        }
        internal string TakeDue(DateTime now){
            TaskReminder reminder;
            return TakeDue(now,out reminder);
        }
        internal string TakeDue(DateTime now,out TaskReminder reminder){
            reminder=null;
            // Called by the animation thread. A concurrent edit can change or
            // complete a due task. Retry on the next library refresh instead.
            if(!Monitor.TryEnter(gate))return "";
            try{
                var due=current.Due(now);
                if(due.Count==0)return "";
                string day=DeskBook.DateKey(now);
                if(!Commit(b=>{foreach(var t in b.Due(now))t.LastAlert=day;}))return "";
                reminder=new TaskReminder(day,due);
                return reminder.Describe(current);
            }finally{Monitor.Exit(gate);}
        }
    }
}
