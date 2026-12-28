using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Rossi
{
    internal enum ActionKind
    {
        Rest, Working, Waiting, Reviewing, Finished, Failed, Stopped, Disconnected
    }

    internal sealed class Entry
    {
        public string Id;
        public ActionKind Mode;
        public long Changed;
        public int Order;
        public string Title;
        public long Started,StepAt;
        public int Changes,Commands;
        public string Step,Preview;
        public bool Approval,Historical;
        internal Entry AsRecent(){var old=(Entry)MemberwiseClone();old.Historical=true;return old;}
    }

    internal sealed class WorkInfo
    {
        public Entry[] Entries = new Entry[0], Recent = new Entry[0];
        public ActionKind Mode;
        public int Active, Waiting, Reviews, Successes, Failures;
        public long LastEvent;
        public bool Online;
        public int Revision;
        public string LastReason = "";
        public long LastChange;
        public string Label
        {
            get
            {
                switch (Mode)
                {
                    case ActionKind.Working: return "正在工作";
                    case ActionKind.Waiting: return "等你回复";
                    case ActionKind.Reviewing: return "核对结果";
                    case ActionKind.Finished: return "任务完成";
                    case ActionKind.Failed: return "任务出错";
                    case ActionKind.Stopped: return "已中断";
                    case ActionKind.Disconnected: return "等待本地会话";
                    default: return "空闲";
                }
            }
        }
    }

    // Match only protocol fields in the beginning of a line. In particular, never
    // treat strings inside a command, chat message, or tool result as events.
    internal static class Envelope
    {
        // A line may be much longer than the monitor's prefix. Read only the
        // requested direct member, in any order, without decoding message text
        // or requiring the rest of a long reply to be present.
        static int White(string text,int i){
            while(i<text.Length && (Char.IsWhiteSpace(text[i]) || text[i]=='\ufeff'))i++;
            return i;
        }
        static int QuoteEnd(string text,int i){
            while(++i<text.Length){
                if(text[i]=='"')return i;
                if(text[i]=='\\')i++;
            }
            return text.Length;
        }
        static int Field(string text,int obj,string name){
            if(obj<0 || obj>=text.Length || text[obj]!='{')return -1;
            int i=White(text,obj+1);
            while(i<text.Length && text[i]=='"'){
                int start=i+1,end=QuoteEnd(text,i);
                i=White(text,end+1);
                if(i>=text.Length || text[i]!=':')return -1;
                i=White(text,i+1);
                if(i>=text.Length)return -1;
                if(end-start==name.Length && String.CompareOrdinal(text,start,name,0,name.Length)==0)return i;
                int depth=0;
                while(i<text.Length){
                    char c=text[i];
                    if(c=='"')i=QuoteEnd(text,i);
                    else if(c=='{' || c=='[')depth++;
                    else if(c=='}' || c==']'){if(depth==0)return -1;depth--;}
                    else if(c==',' && depth==0)break;
                    i++;
                }
                i=White(text,i+1);
            }
            return -1;
        }
        static string TokenAt(string text,int i){
            if(i<0 || text[i]!='"')return "";
            int end=QuoteEnd(text,i);
            return end==text.Length || end-i>97?"":text.Substring(i+1,end-i-1);
        }
        static string Token(string text,int obj,string name){return TokenAt(text,Field(text,obj,name));}
        static readonly Regex Id=new Regex("^[A-Za-z0-9_-]{1,96}$",RegexOptions.CultureInvariant);
        static readonly Regex Date=new Regex("^[0-9T:.+Z-]{16,40}$",RegexOptions.CultureInvariant);
        static bool ReadId(string text,int obj,string name,out string value){
            int i=Field(text,obj,name);
            value=TokenAt(text,i);
            if(i<0 || (i+4<=text.Length && String.CompareOrdinal(text,i,"null",0,4)==0))return true;
            // A truncated id is not a license to complete the current turn.
            return Id.IsMatch(value);
        }
        internal static bool IsChild(string header) {
            int payload=Field(header,White(header,0),"payload");
            return Field(header,Field(header,payload,"source"),"subagent")>=0;
        }

        // Only when explicitly enabled: the first line from a completed reply,
        // or the actual question. Never infer it from a command or a work log.
        static string Snippet(string text,int obj,string key,int max){
            int i=Field(text,obj,key);
            if(i<0 || text[i]!='"')return "";
            int end=i+1,limit=Math.Min(end+max,text.Length);
            while(end<limit && text[end]!='"'){
                int next=end+1;
                if(text[end]=='\\')next+=next<limit && text[next]=='u'?5:1;
                if(next>limit)break;
                end=next;
            }
            return Decode(text.Substring(i+1,end-i-1));
        }
        static string Decode(string escaped){
            if(escaped.Length==0)return "";
            try {return new System.Web.Script.Serialization.JavaScriptSerializer().Deserialize<string>("\""+escaped+"\"")??"";}
            catch(ArgumentException){return "";}catch(InvalidOperationException){return "";}
            catch(FormatException){return "";}
        }
        internal static string PreviewLine(string header,string code)
        {
            string raw="";
            int payload=Field(header,White(header,0),"payload");
            if(code=="end")raw=Snippet(header,payload,"last_agent_message",580);
            if(code=="ask"){
                string arg=Snippet(header,payload,"arguments",1400);
                string request=arg.Length>0?arg:header;
                int obj=arg.Length>0?White(arg,0):payload;
                int structured=Field(request,obj,"arguments");
                if(structured>=0 && request[structured]=='{')obj=structured;
                int questions=Field(request,obj,"questions");
                if(questions>=0 && request[questions]=='[')obj=White(request,questions+1);
                raw=Snippet(request,obj,"question",480);
                if(raw.Length==0)raw=Snippet(request,obj,"title",480);
            }
            foreach(string line in raw.Split('\n','\r'))
            {
                string p=line.Trim(' ','\t','*','-','#','>','_','\u200b').Replace("**","").Replace("\t"," ");
                if(p.StartsWith("Codex · GPT")){
                    int trim=p.IndexOfAny(new[]{'\u3000','\u2014','|'},11);
                    p=trim>0?p.Substring(trim+1).Trim():"";
                }
                if(p.Length<2 || p.StartsWith("!") || p.StartsWith("\x60\x60\x60") || p.Contains("://") || p.Contains(":\\") || p.Contains("]("))continue;
                if(p.Length>90)p=p.Substring(0,Char.IsHighSurrogate(p[89])?89:90)+"…";
                return p;
            }
            return "";
        }
        public static bool Parse(string header, out string code, out string turn, out long utc)
        {
            code = ""; turn = ""; utc = 0;
            int top=White(header,0);
            string kind=Token(header,top,"type");
            if(kind!="event_msg" && kind!="response_item")return false;
            int payload=Field(header,top,"payload");
            string ev=Token(header,payload,"type");
            if (kind == "response_item")
            {
                if (ev != "function_call" && ev != "custom_tool_call") return false;
                string name = Token(header,payload,"name");
                if (name == "request_user_input" || name == "request_user_input_async") code = "ask";
                else if(name=="exec_command")code="executing";
                else if(name=="apply_patch")code="editing";
                else return false;
            }
            else
            {
                switch (ev)
                {
                    case "task_started": case "turn_started": code = "start"; break;
                    case "task_complete": case "turn_completed": code = "end"; break;
                    case "turn_aborted": case "task_aborted": code = "stop"; break;
                    case "error": case "turn_failed": code = "fault"; break;
                    case "entered_review_mode": code = "review"; break;
                    case "exited_review_mode": code = "review_end"; break;
                    case "request_user_input": case "request_user_input_async": code="ask"; break;
                    case "exec_approval_request": case "apply_patch_approval_request":
                    case "request_permissions": code = "approval"; break;
                    case "user_message": case "approval_response": case "request_permissions_response":
                    case "request_user_input_response": case "request_user_input_async_response": code = "answer"; break;
                    case "token_count": code = "pulse"; break;
                    case "agent_reasoning": code="thinking"; break;
                    case "agent_message": code=Token(header,payload,"phase")=="final_answer"?"pulse":"update"; break;
                    // Only item_completed counts a command or file change. Older
                    // and newer progress signals may coexist in a single file.
                    case "exec_command_begin": code="executing";break;
                    case "exec_command_end": code="executed";break;
                    case "patch_apply_begin": code="editing";break;
                    case "patch_apply_end": code="edited";break;
                    case "item_completed": case "item_started":
                        int it=Field(header,payload,"item");
                        string item=Token(header,it,"type");
                        if(item.Length==0)return false;
                        if (item == "UserMessage" || item == "userMessage") code = "answer";
                        else if (item == "EnteredReviewMode" || item == "enteredReviewMode") code = "review";
                        else if (item == "ExitedReviewMode" || item == "exitedReviewMode") code = "review_end";
                        else if (item=="FileChange" || item=="fileChange")code=ev=="item_completed"?"edit":"editing";
                        else if (item=="CommandExecution" || item=="commandExecution")code=ev=="item_completed"?"command":"executing";
                        else if (item=="WebSearch" || item=="webSearch")code="search";
                        else if (item=="ImageView" || item=="imageView")code="image";
                        else if (item=="McpToolCall" || item=="mcpToolCall")code="tool";
                        else if (item=="Reasoning" || item=="reasoning")code="thinking";
                        else if ((item=="AgentMessage" || item=="agentMessage") && Token(header,it,"phase")!="final_answer")code="update";
                        else code = "pulse";
                        break;
                    default: return false;
                }
            }
            string root;
            if(!ReadId(header,payload,"turn_id",out turn) || !ReadId(header,payload,"root_turn_id",out root))return false;
            if (root.Length != 0 && turn.Length != 0 && root != turn) return false;
            string stamp=Token(header,top,"timestamp");
            DateTime moment;
            if (!Date.IsMatch(stamp) || !DateTime.TryParse(stamp, CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out moment)) return false;
            utc = moment.Ticks / TimeSpan.TicksPerMillisecond;
            return true;
        }
    }

    internal sealed class WorkTracker
    {
        internal class TaskState
        {
            internal long Updated, Changed,Started,StepAt;
            internal int Changes,Commands;
            internal string Step="",Preview="";
            internal bool Approval;
            internal int Order;
            internal bool Tell;
            internal string Turn = "";
            internal ActionKind Mode;
            internal bool InReview;
            Queue<string> retired;
            internal bool Retired(string turn){return turn.Length>0 && retired!=null && retired.Contains(turn);}
            internal void Retire(string turn){
                if(turn.Length==0 || Retired(turn))return;
                if(retired==null)retired=new Queue<string>(8);
                if(retired.Count==8)retired.Dequeue();
                retired.Enqueue(turn);
            }
            internal bool Active { get { return Mode == ActionKind.Working || Mode == ActionKind.Waiting || Mode == ActionKind.Reviewing; } }
            internal void Begin(string turn,long started){
                if(Turn!=turn)Retire(Turn);
                Turn=turn;Started=started;StepAt=0;Step=Preview="";Changes=Commands=0;
                Approval=Tell=InReview=false;
                Mode=ActionKind.Working;
            }
        }

        readonly Dictionary<string,TaskState> tasks = new Dictionary<string,TaskState>(StringComparer.OrdinalIgnoreCase);
        internal int Revision, Successes, Failures;
        int nextOrder;
        internal long LastSignal, LastChange;
        internal string Reason = "";
        internal ActionKind Recent;
        internal long RecentUntil;
        long recentAt;
        string recentKey="";
        // Events from several files can arrive out of order, including in the
        // same millisecond. A cancellation must not mask a simultaneous error.
        static int Importance(ActionKind m) {return m==ActionKind.Failed?3:m==ActionKind.Finished?2:1;}
        internal static long Now { get { return DateTime.UtcNow.Ticks / TimeSpan.TicksPerMillisecond; } }
        internal const long Stale = 45 * 60 * 1000;
        internal const int RecentLimit = 50;
        internal bool Busy(string key)
        {
            TaskState state;
            return tasks.TryGetValue(key, out state) && state.Active;
        }

        internal void ForgetPreviews(){
            bool changed=false;
            foreach(var s in tasks.Values){
                if(!String.IsNullOrEmpty(s.Preview))changed=true;
                s.Preview="";
            }
            if(changed)Revision++;
        }
        public void Accept(string key, string code, string turn, long at, bool history,string preview="")
        {
            string step="";
            switch(code){
                case "command":case "executed": step="已执行命令";break;
                case "executing":step="执行命令";break;
                case "edit":case "edited":step="已更新文件";break;
                case "editing":step="编辑文件";break;
                case "search":step="查找资料";break;
                case "image":step="查看图片";break;
                case "tool":step="调用工具";break;
                case "update":step="有进度更新";break;
                case "thinking":step="思考中";break;
            }
            string source=code;
            if(step.Length!=0)code="pulse";
            if(code=="approval")code="ask";
            TaskState s;
            long now = Now;
            if (at < now - 8L*3600000 || at > now + 30000) return;
            if (!tasks.TryGetValue(key, out s)) tasks[key] = s = new TaskState { Order=++nextOrder };
            if (s.Updated > at + 4000) return;
            bool same = turn.Length == 0 || s.Turn==turn || (s.Turn.Length==0 && (s.Updated==0 || s.Active));
            var old = s.Mode;
            if (!same && s.Active && code != "start") return;
            // A late record for another turn must not take ownership of this
            // thread, even when it falls inside the normal clock-skew window.
            if(!same && at<s.Updated)return;
            if(s.Retired(turn))return;
            if(at<s.Changed && (code=="ask" || code=="answer" || code=="review" || code=="review_end"))return;
            // A scan can start after the first line of a new turn. A fresh,
            // identified event can replace a completed turn, never a live one.
            if(!s.Active && code!="start" && code!="pulse" && (!same || code=="ask" || code=="review"))
                s.Begin(turn,0);
            if (code == "start")
            {
                if (turn.Length!=0 && s.Turn==turn && s.Started!=0) return;
                if (s.Turn == turn && s.Updated >= at && s.Updated != 0) return;
                s.Begin(turn,at);
            }
            else if (code == "end" || code == "stop" || code == "fault")
            {
                if (s.Updated != 0 && same && !s.Active) return;
                s.Retire(turn.Length>0?turn:s.Turn);
                s.Preview=preview;s.Approval=false;
                s.InReview = false;
                s.Mode = code == "stop" ? ActionKind.Stopped : code == "fault" ? ActionKind.Failed : ActionKind.Finished;
                if (!history && now-at < 30000)
                {
                    s.Tell = code!="stop";
                    if (code == "end") Successes++;
                    if (code == "fault") Failures++;
                    bool together=recentKey!=key && Math.Abs(at-recentAt)<=24;
                    if ((together && Importance(s.Mode)>Importance(Recent)) ||
                        (at>=recentAt && (!together || Importance(s.Mode)>=Importance(Recent))))
                    {
                        Recent = s.Mode;
                        recentAt = at;
                        recentKey = key;
                        RecentUntil = now + (code == "end" ? 3800 : 4600);
                    }
                }
            }
            else if (code == "ask") {s.Mode = ActionKind.Waiting;s.Preview=preview;s.Approval=source=="approval";}
            else if (code == "review" || code == "review_end")
            {
                s.InReview = code == "review";
                s.Mode = s.InReview ? ActionKind.Reviewing : ActionKind.Working;
            }
            else if (code == "answer"){
                if(!s.Active)s.Begin(turn,0);
                if(old==ActionKind.Waiting){s.Step="继续任务";s.StepAt=at;}
                s.Mode = s.InReview ? ActionKind.Reviewing : ActionKind.Working;s.Preview="";s.Approval=false;
            }
            else if (code == "pulse")
            {
                // On restart the start marker can be far outside the tail window.
                // A dated turn-specific heartbeat is sufficient to resume it.
                if (!s.Active && (s.Updated == 0 || !same) && turn.Length>0 && now-at < 180000)
                    s.Begin(turn,0);
                else if (!s.Active) return;
                if(step.Length>0 && at>=s.StepAt && s.Mode!=ActionKind.Waiting){
                    if(source=="command")s.Commands++;
                    if(source=="edit")s.Changes++;
                    s.StepAt=at;s.Step=step;Revision++;
                }
            }
            if (turn.Length > 0) s.Turn = turn;
            s.Updated = Math.Max(s.Updated, at);
            LastSignal = Math.Max(LastSignal, at);
            if (old != s.Mode || code == "start" || code=="ask" || !same)
            {
                s.Changed=at;
                Revision++;
                if (at >= LastChange) { Reason = code; LastChange = at; }
            }
        }

        public WorkInfo Snapshot(bool online)
        {
            long now = Now;
            var v = new WorkInfo { Online = online, LastEvent=LastSignal, LastChange=LastChange, LastReason=Reason,
                Successes=Successes, Failures=Failures, Revision=Revision };
            var expired = new List<string>();
            var rows = new List<Entry>(); var recent=new List<Entry>();
            foreach (var pair in tasks)
            {
                TaskState s = pair.Value;
                long limit = (s.Mode==ActionKind.Waiting || !s.Active) ? 8L*3600000 : Stale;
                if (now - s.Updated > limit) { expired.Add(pair.Key); continue; }
                if (s.Active || s.Mode==ActionKind.Finished || s.Mode==ActionKind.Stopped || s.Mode==ActionKind.Failed)
                {
                    var file = System.IO.Path.GetFileNameWithoutExtension(pair.Key);
                    var id = file.Substring(Math.Max(0,file.Length-36));
                    var entry=new Entry {Id=id,Mode=s.Mode,Changed=s.Changed,Order=s.Order,Started=s.Started,StepAt=s.StepAt,
                        Preview=s.Preview,Step=s.Step,Changes=s.Changes,Commands=s.Commands,Approval=s.Approval};
                    if(s.Active || s.Tell)rows.Add(entry);
                    if(!s.Active)recent.Add(entry);
                }
                if (s.Active) v.Active++;
                if (s.Mode == ActionKind.Waiting) v.Waiting++;
                if (s.Mode == ActionKind.Reviewing) v.Reviews++;
            }
            recent.Sort((x,y)=>x.Changed==y.Changed?x.Order.CompareTo(y.Order):y.Changed.CompareTo(x.Changed));
            if(recent.Count>RecentLimit)recent.RemoveRange(RecentLimit,recent.Count-RecentLimit);
            v.Entries=rows.ToArray();v.Recent=recent.ToArray();
            foreach (var key in expired) tasks.Remove(key);
            if(expired.Count>0)v.Revision=++Revision;
            if (!online) v.Mode = ActionKind.Disconnected;
            else if (v.Waiting != 0) v.Mode = ActionKind.Waiting;
            else if (v.Reviews != 0) v.Mode = ActionKind.Reviewing;
            else if (v.Active != 0) v.Mode = ActionKind.Working;
            else if (now < RecentUntil) v.Mode = Recent;
            else v.Mode = ActionKind.Rest;
            return v;
        }
    }
}
