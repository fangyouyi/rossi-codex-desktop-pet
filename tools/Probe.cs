using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;

namespace Rossi
{
    static class Probe
    {
        static int tests;
        static void Check(bool valid, string label)
        {
            if(!valid) throw new Exception(label);
            tests++;
        }
        static void WaitFor(Func<bool> condition,string label)
        {
            Stopwatch watch=Stopwatch.StartNew();
            while(watch.ElapsedMilliseconds<5000 && !condition()) Thread.Sleep(20);
            Check(condition(),label);
            Console.WriteLine("{0,-30} {1} ms",label,watch.ElapsedMilliseconds);
        }
        static string Line(string type,string id,string outer="event_msg",string extra="")
        {
            return "{\"timestamp\":\""+DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ss.fffZ",CultureInfo.InvariantCulture)
             +"\",\"ordinal\":4,\"type\":\""+outer+"\",\"payload\":{\"type\":\""+type+"\",\"turn_id\":\""+id+"\""+extra+"}}\n";
        }
        static void Write(FileStream f,string line)
        {
            byte[] data=Encoding.UTF8.GetBytes(line);
            f.Write(data,0,data.Length);
            f.Flush();
        }
        static void Protocol(long at)
        {
            string code,turn;long moment;
            string time=new DateTime(at*TimeSpan.TicksPerMillisecond,DateTimeKind.Utc).ToString("o",CultureInfo.InvariantCulture);
            string outer="{\"type\":\"event_msg\",\"metadata\":{\"type\":\"error\",\"turn_id\":\"other\"},\"payload\":";
            string suffix=",\"offset\":17,\"timestamp\":\""+time+"\"}";
            var start=outer+"{\"turn_id\":\"main\",\"type\":\"turn_started\"}"+suffix;
            Check(Envelope.Parse(start,out code,out turn,out moment) && code=="start" && turn=="main" && moment==at,
                "independent outer and payload order, exact turn and time");
            var indexed=outer+"{\"type\":\"item_started\",\"item\":{\"id\":\"test\",\"type\":\"commandExecution\"},\"turn_id\":\"main\"}"+suffix;
            Check(Envelope.Parse(indexed,out code,out turn,out moment) && code=="executing" && turn=="main",
                "reordered nested item");
            Check(!Envelope.Parse(outer+"{\"data\":[{\"type\":\"task_complete\"}],\"type\":\"unknown\"}"+suffix,out code,out turn,out moment),
                "ignore nested protocol lookalikes");
            Check(!Envelope.Parse(Line("function_call","main","response_item",",\"context\":{\"name\":\"request_user_input\"},\"name\":\"other\""),out code,out turn,out moment),
                "function name only comes from the call itself");
            Check(!Envelope.Parse(Line("task_complete","sub","event_msg",",\"root_turn_id\":\"main\""),out code,out turn,out moment),
                "sub-turn completion stays excluded");
            Check(!Envelope.Parse(Line("request_user_input","sub","event_msg",",\"root_turn_id\":\"main\""),out code,out turn,out moment),
                "sub-turn request cannot take over an idle conversation");
            Check(Envelope.IsChild("{\"type\":\"session_meta\",\"payload\":{\"source\":{\"other\":null,\"subagent\":{}}}}") &&
                !Envelope.IsChild("{\"type\":\"session_meta\",\"payload\":{\"data\":{\"source\":{\"subagent\":{}}},\"source\":\"desktop\"}}"),
                "read only the direct session source");
            var nested=Line("task_complete","main","event_msg",",\"metadata\":{\"last_agent_message\":\"wrong\"},\"last_agent_message\":\"actual\"");
            Check(Envelope.PreviewLine(nested,"end")=="actual","preview uses the direct result only");
            Check(Envelope.PreviewLine(Line("request_user_input","main","event_msg",",\"arguments\":{\"questions\":[{\"title\":\"input?\"}]}"),"ask")=="input?",
                "structured question arguments");
            var escaped=Line("task_complete","main","event_msg",",\"last_agent_message\":\""+new string('X',579)+"\\n\"");
            Check(Envelope.PreviewLine(escaped,"end").StartsWith("XX"),"preview ending on an escape stays readable");
            var invalid=Line("task_complete","main","event_msg",",\"last_agent_message\":\"bad \\uXXXX escape\"");
            Check(Envelope.PreviewLine(invalid,"end")=="","an invalid Unicode escape must not restart monitoring");
            Check(Envelope.Parse(Line("item_completed","main","event_msg",",\"item\":{\"type\":\"agentMessage\",\"phase\":\"commentary\"}"),out code,out turn,out moment)
                && code=="update","lower camel-case agent progress");
            Check(Envelope.Parse(Line("agent_message","main","event_msg",",\"phase\":\"final_answer\""),out code,out turn,out moment)
                && code=="pulse","final answer still waits for the terminal marker");
            Check(Envelope.Parse(Line("function_call","main","response_item",",\"name\":\"exec_command\""),out code,out turn,out moment)
                && code=="executing","tool activity before the matching item event");
            Check(Envelope.Parse(Line("request_user_input_async","main"),out code,out turn,out moment)
                && code=="ask","asynchronous event input");
            Check(Envelope.Parse(Line("request_user_input_async_response","main"),out code,out turn,out moment)
                && code=="answer","asynchronous reply");
            string big=Line("task_complete","main","event_msg",",\"last_agent_message\":\""+new string('X',20000)+"\"");
            Check(Envelope.Parse(big.Substring(0,2048),out code,out turn,out moment) && code=="end" && turn=="main",
                "prefix of a large reply remains sufficient");
            string wide=outer+"{\"padding\":\""+new string('A',4800)+"\",\"turn_id\":\"main\",\"type\":\"task_complete\"}"+suffix;
            Check(Envelope.Parse(wide,out code,out turn,out moment) && code=="end" && turn=="main","fields beyond the old 2 KiB prefix");
            string trimmed=Line("task_complete","stale-turn");
            Check(!Envelope.Parse(trimmed.Substring(0,trimmed.IndexOf("stale-turn",StringComparison.Ordinal)+3),out code,out turn,out moment),
                "a truncated turn id must not complete the active turn");
            Check(!Envelope.Parse("{\"timestamp\":\""+time+"\",\"type\":\"other\",\"payload\":{\"type\":\"task_started\"}}",out code,out turn,out moment),
                "ignore unsupported outer kinds");
            var changes=new WorkTracker();
            changes.Accept("file","start","one",at,false);
            changes.Accept("file","command","one",at+1,false);
            changes.Accept("file","start","one",at+2,false);
            Check(changes.Snapshot(true).Entries[0].Commands==1,"a duplicate start does not reset progress");
            changes.Accept("file","approval","one",at+3,false);
            int revision=changes.Snapshot(true).Revision;
            changes.Accept("file","ask","one",at+4,false,"question");
            var current=changes.Snapshot(true);
            Check(current.Revision!=revision && !current.Entries[0].Approval && current.Entries[0].Changed==at+4 &&
                current.Entries[0].Preview=="question","waiting for a different request wakes the UI");
            changes.ForgetPreviews();
            Check(changes.Snapshot(true).Revision!=current.Revision && changes.Snapshot(true).Entries[0].Preview=="",
                "clearing visible snippets refreshes cards");
            changes.Accept("file","answer","one",at+5,false);
            changes.Accept("file","end","one",at+6,false);
            changes.Accept("file","end","two",at+7,false);
            Check(changes.Successes==2 && changes.Snapshot(true).Recent[0].Changed==at+7 &&
                changes.Snapshot(true).Recent[0].Commands==0,"missed start can recover from a new completion on an idle thread");
            changes.Accept("file","ask","three",at+8,false,"later");
            Check(changes.Snapshot(true).Waiting==1 && changes.Snapshot(true).Entries[0].Preview=="later",
                "new input request with a missing start on an idle thread");
            changes.Accept("file","answer","three",at+10,false);
            changes.Accept("file","approval","three",at+9,false);
            Check(changes.Snapshot(true).Waiting==0,"an older prompt cannot undo the user's reply");
            changes.Accept("file","command","three",at+11,false);
            changes.Accept("file","end","three",at+12,false);
            changes.Accept("file","ask","",at+13,false);
            Check(changes.Snapshot(true).Waiting==1 && changes.Snapshot(true).Entries[0].Commands==0,
                "a question without an id clears statistics from the previous reply");
            var first=changes.Snapshot(true).Entries[0];
            changes.Accept("file","end","three",at+14,false);
            Check(changes.Snapshot(true).Waiting==1 && changes.Snapshot(true).Entries[0].Changed==first.Changed,
                "a delayed terminal event does not affect this anonymous request");
            changes.Accept("file","answer","four",at+15,false);
            changes.Accept("file","executing","four",at+16,false);
            changes.Accept("file","executed","four",at+17,false);
            changes.Accept("file","command","four",at+18,false);
            Check(changes.Snapshot(true).Entries[0].Commands==1,"do not double count legacy progress and an item completion");
            int before=changes.Snapshot(true).Revision;
            foreach(var itemType in new[]{"Reasoning","reasoning"}){
                var line=Line("item_completed","four","event_msg",",\"item\":{\"type\":\""+itemType+"\",\"text\":\"not for display\"}");
                Check(Envelope.Parse(line,out code,out turn,out moment) && code=="thinking"
                    && Envelope.PreviewLine(line,code)=="","reasoning item exposes status only "+itemType);
                changes.Accept("file",code,turn,at+19,false);
            }
            var thinking=changes.Snapshot(true);
            Check(thinking.Revision>before && thinking.Entries[0].Step=="思考中" && thinking.Entries[0].Preview==""
                && thinking.Entries[0].Commands==1 && thinking.Entries[0].Changes==0,"thinking replaces the old step and preserves counters");
            Check(Envelope.Parse(Line("agent_reasoning","four"),out code,out turn,out moment) && code=="thinking","agent reasoning status");
            changes.Accept("file","approval","four",at+20,false);
            changes.Accept("file","thinking","four",at+21,false);
            Check(changes.Snapshot(true).Waiting==1 && changes.Snapshot(true).Entries[0].Approval,
                "reasoning does not override pending decisions");
            changes.Accept("file","answer","four",at+22,false);
            changes.Accept("file","search","four",at+23,false);
            changes.Accept("file","ask","four",at+24,false,"choice");
            changes.Accept("file","answer","four",at+25,false);
            var continued=changes.Snapshot(true).Entries[0];
            Check(continued.Mode==ActionKind.Working && continued.Step=="继续任务" && continued.StepAt==at+25 &&
                continued.Preview=="" && !continued.Approval && continued.Commands==1 && continued.Changes==0,
                "answer replaces the earlier step without resetting counts");
            var many=new WorkTracker();
            for(int i=0;i<64;i++){
                many.Accept("file"+i,"start","t"+i,at+i,false);
                many.Accept("file"+i,"end","t"+i,at+i+1,i%2==0);
                many.Accept("working"+i,"start","t"+i,at+i,false);
            }
            var list=many.Snapshot(true);
            Check(list.Active==64 && list.Successes==32 && list.Entries.Length==96,
                "no limit on working threads and pending replies");
            Check(list.Recent.Length==50 && list.Recent[0].Id=="file63" && list.Recent[49].Id=="file14",
                "50 most recent conversations available independently");
        }
        static void Cases(string dir)
        {
            var when=WorkTracker.Now-220;
            Protocol(when);
            foreach(var order in new[]{"abc","acb","bac","bca","cab","cba"})
            {
                var tracker=new WorkTracker();
                foreach(var k in order)tracker.Accept(k.ToString(),"start","t"+k,when-30,false);
                foreach(var k in order)tracker.Accept(k.ToString(),k=='a'?"end":k=='b'?"fault":"stop","t"+k,when,false);
                var latest=tracker.Snapshot(true);
                Check(latest.Active==0 && latest.Mode==ActionKind.Failed && latest.Successes==1 && latest.Failures==1,
                    "same-time failure precedence "+order);
            }
            Console.WriteLine("6 simultaneous completion orders passed");
            string code,turn; long moment;
            string question=Line("function_call","qa","response_item",",\"name\":\"request_user_input_async\",\"arguments\":\"{\\\"questions\\\":[{\\\"title\\\":\\\"保留快捷键吗？\\\"}]}\"");
            string done=Line("task_complete","qa","event_msg",",\"last_agent_message\":\"**Codex · GPT-6**\\n\\n**修复成功。**\\n更多信息\"");
            Check(Envelope.Parse(question,out code,out turn,out moment) && code=="ask" && Envelope.PreviewLine(question,code)=="保留快捷键吗？","actual escaped async question");
            Check(Envelope.Parse(done,out code,out turn,out moment) && code=="end" && Envelope.PreviewLine(done,code)=="修复成功。","first ordinary line");
            Check(Envelope.PreviewLine(Line("task_complete","qa","event_msg",",\"last_agent_message\":\"[文档](https://example.test)\""),"end")=="","no links in first-line preview");
            Check(!Envelope.Parse(Line("message","qa","response_item",",\"input\":\"request_user_input\""),out code,out turn,out moment),"ignore quoted question");
            var advanced=new WorkTracker();
            advanced.Accept("job","start","qa",when,true);
            string[] types={"CommandExecution","FileChange","WebSearch","ImageView","McpToolCall"};
            string[] signals={"command","edit","search","image","tool"};
            for(int j=0;j<types.Length;j++){
                string item=Line("item_completed","qa","event_msg",",\"item\":{\"type\":\""+types[j]+"\"}");
                Check(Envelope.Parse(item,out code,out turn,out moment) && code==signals[j],"operation "+types[j]);
                advanced.Accept("job",code,turn,moment,false);
            }
            var entry=advanced.Snapshot(true).Entries[0];
            Check(entry.Commands==1 && entry.Changes==1 && entry.Step=="调用工具","step, command, change counters");
            Check(Envelope.Parse(Line("exec_approval_request","qa"),out code,out turn,out moment) && code=="approval","approval metadata");
            advanced.Accept("job","approval","qa",moment,false);
            advanced.Accept("job","update","qa",moment,false);
            Check(advanced.Snapshot(true).Entries[0].Approval && advanced.Snapshot(true).Waiting==1,"activity does not clear pending approval");
            advanced.Accept("job","answer","qa",moment,false);
            Check(!advanced.Snapshot(true).Entries[0].Approval && advanced.Snapshot(true).Waiting==0,"approval resolved");
            advanced.Accept("job","end","qa",moment,false,"ok");
            Check(advanced.Snapshot(true).Recent[0].Preview=="ok","recent reply");
            advanced.ForgetPreviews();
            Check(advanced.Snapshot(true).Recent[0].Preview=="","clear snippets on privacy change");
            advanced.Accept("job","start","new",moment+2,false);
            Check(advanced.Snapshot(true).Entries[0].Changes==0 && advanced.Snapshot(true).Entries[0].Commands==0,"counts reset for new turn");
            advanced.Accept("job","start","qa",moment-2000,false);
            advanced.Accept("job","fault","qa",moment+3,false);
            Check(advanced.Snapshot(true).Active==1 && advanced.Failures==0 &&
                advanced.Snapshot(true).Entries[0].Started==moment+2,"out-of-order earlier turn cannot replace an active one");
            advanced.Accept("job","command","new",moment+5,false);
            advanced.Accept("job","end","new",moment+6,false,"prior reply");
            advanced.Accept("job","answer","new",moment+7,false);
            Check(advanced.Snapshot(true).Active==0,"old answer cannot reopen a completed turn");
            advanced.Accept("job","pulse","recovered",moment+8,false);
            var resumed=advanced.Snapshot(true).Entries[0];
            Check(resumed.Mode==ActionKind.Working && resumed.Commands==0 && resumed.Changes==0 && resumed.Preview=="" &&
                resumed.Step=="" && resumed.Started==0,"a new heartbeat without a start has no stale metadata");
            advanced.Accept("job","end","recovered",moment+9,false,"previous");
            advanced.Accept("job","answer","following",moment+10,false);
            Check(advanced.Snapshot(true).Active==1 && advanced.Snapshot(true).Entries[0].Preview=="","answer for a new turn can recover activity safely");
            advanced.Accept("job","end","following",moment+11,false);
            advanced.Accept("job","pulse","recovered",moment+12,false);
            Check(advanced.Snapshot(true).Active==0,"late heartbeat from an earlier completed turn cannot reactivate a chat");
            advanced.Accept("job","start","qa",moment+13,false);
            Check(advanced.Snapshot(true).Active==0,"delayed duplicate start cannot reopen a retired turn");
            advanced.Accept("job","pulse","genuinely-new",moment+14,false);
            Check(advanced.Snapshot(true).Active==1,"unseen turn still recovers without a start marker");
            Directory.CreateDirectory(dir);
            string day=Path.Combine(dir,DateTime.Today.ToString("yyyy/MM/dd",CultureInfo.InvariantCulture));
            Directory.CreateDirectory(day);
            string file=Path.Combine(day,"rollout-a.jsonl");
            string other=Path.Combine(day,"rollout-b.jsonl");
            string agent=Path.Combine(day,"rollout-c.jsonl");
            string hdr="{\"type\":\"session_meta\",\"payload\":{\"source\":\"vscode\"}}\n";
            File.WriteAllText(file,hdr);
            File.WriteAllText(agent,"{\"type\":\"session_meta\",\"payload\":{\"source\":{\"subagent\":{}}}}\n"+Line("task_started","c"));
            using(var m=new SessionMonitor(dir,""))
            using(var a=new FileStream(file,FileMode.Append,FileAccess.Write,FileShare.ReadWrite|FileShare.Delete))
            {
                m.Start();
                WaitFor(()=>m.Current.Online,"monitor online");
                Check(m.Current.Mode==ActionKind.Rest,"skip child");
                Write(a,Line("task_started","a"));
                WaitFor(()=>m.Current.Mode==ActionKind.Working,"new turn on held-open file");
                Write(a,Line("item_completed","a","event_msg",",\"padding\":\""+new string('P',4096)+"\",\"item\":{\"type\":\"Reasoning\"}"));
                WaitFor(()=>Array.Exists(m.Current.Entries,e=>e.Step=="思考中"),"live reasoning status after a long field");
                File.WriteAllText(other,hdr+Line("task_started","b"));
                WaitFor(()=>m.Current.Active==2,"concurrent turns");
                Write(a,Line("function_call","a","response_item",",\"name\":\"request_user_input_async\""));
                WaitFor(()=>m.Current.Mode==ActionKind.Waiting,"pending input");
                Write(a,Line("token_count","a"));
                File.AppendAllText(other,Line("task_complete","b"));
                WaitFor(()=>m.Current.Active==1 && m.Current.Waiting==1,"other thread finishes");
                Write(a,Line("item_completed","a","event_msg",",\"item\":{\"type\":\"UserMessage\"}"));
                WaitFor(()=>m.Current.Mode==ActionKind.Working,"real answer form");
                Write(a,Line("entered_review_mode","a"));
                WaitFor(()=>m.Current.Mode==ActionKind.Reviewing,"entered review");
                Write(a,Line("exited_review_mode","a"));
                WaitFor(()=>m.Current.Mode==ActionKind.Working,"exit review");
                Write(a,Line("message","a","response_item",",\"content\":\""+new string('X',600000)+"\""));
                Write(a,Line("turn_aborted","old"));
                string end=Line("task_complete","a");
                Write(a,end.Substring(0,end.Length-3));
                Thread.Sleep(150);
                Check(m.Current.Mode==ActionKind.Working,"partial line / stale turn");
                Write(a,end.Substring(end.Length-3));
                WaitFor(()=>m.Current.Mode==ActionKind.Finished,"finish after split write");
                Check(m.Current.Successes==2,"count once");
                Write(a,Line("task_complete","a"));
                Write(a,Line("task_started","new"));
                Write(a,Line("turn_aborted","new"));
                WaitFor(()=>m.Current.Mode==ActionKind.Stopped,"user cancels");
                File.WriteAllText(other,hdr+Line("task_started","another")+Line("error","another")+Line("task_complete","another"));
                WaitFor(()=>m.Current.Mode==ActionKind.Failed,"truncate and report error");
                Check(m.Current.Successes==2 && m.Current.Failures==1,"no duplicate end");
                string fake=Line("agent_message","another","event_msg",",\"message\":\"task_started request_user_input\"");
                File.AppendAllText(other,fake);
                Write(a,Line("task_started","next"));
                Write(a,Line("task_complete","old"));
                WaitFor(()=>m.Current.Active==1 && m.Current.Mode==ActionKind.Working,"ignore obsolete completion");
                string cold=Path.Combine(dir,DateTime.Today.AddDays(-60).ToString("yyyy/MM/dd",CultureInfo.InvariantCulture));
                Directory.CreateDirectory(cold);
                string past=Path.Combine(cold,"rollout-reopened.jsonl");
                File.WriteAllText(past,hdr+Line("task_started","oldhistory"));
                WaitFor(()=>m.Current.Active==2,"resume two-month-old chat");
                Write(a,Line("task_complete","next"));
                File.AppendAllText(past,Line("task_complete","oldhistory"));
                WaitFor(()=>m.Current.Active==0,"both finish");
                Check(m.Current.Successes==4 && m.Current.Failures==1,"all live end events counted once");
                using(var restarted=new SessionMonitor(dir,""))
                {
                    restarted.Start();
                    WaitFor(()=>restarted.Current.Online,"restart connected");
                    Thread.Sleep(170);
                    Check(restarted.Current.Active==0 && restarted.Current.Successes==0 && restarted.Current.Failures==0,"no stale alerts on restart");
                    File.AppendAllText(past,Line("task_started","oldhistory2"));
                    WaitFor(()=>restarted.Current.Active==1,"old session restored at startup");
                    Check(restarted.RootFiles==3,"only primary threads registered");
                }
                File.AppendAllText(past,Line("turn_aborted","oldhistory2"));
                Check(m.Current.Recent.Length>0,"recent conversations available");
                m.ShowPreviews=true;m.ShowTitles=true;
                Write(a,Line("task_started","qa"));
                Write(a,Line("function_call","qa","response_item",",\"name\":\"request_user_input_async\",\"arguments\":\"{\\\"questions\\\":[{\\\"title\\\":\\\"保留快捷键吗？\\\"}]}\""));
                WaitFor(()=>Array.Exists(m.Current.Entries,e=>e.Mode==ActionKind.Waiting && e.Preview=="保留快捷键吗？"),"live opt-in preview");
                m.ShowTitles=false;
                WaitFor(()=>!Array.Exists(m.Current.Entries,e=>!String.IsNullOrEmpty(e.Preview)),"live clear on private mode");
                Write(a,Line("request_user_input_response","qa"));
                Write(a,Line("task_complete","qa","event_msg",",\"last_agent_message\":\"not visible\""));
                WaitFor(()=>m.Current.Active==0 && m.Current.Successes==5,"end with privacy enabled");
                Check(!Array.Exists(m.Current.Entries,e=>!String.IsNullOrEmpty(e.Preview)),"no new preview leak");
                Check(m.ParseErrors==0,"no decode errors");
                Console.WriteLine("Assertions {0}. Watch events {1}. Parse errors {2}",tests,m.WatchEvents,m.ParseErrors);
            }
        }

        static int Main(string[] args)
        {
            try
            {
                if(args[0]=="test") { Cases(Path.GetFullPath(args[1])); return 0; }
                string selected=args[0]=="this" ? Environment.GetEnvironmentVariable("CODEX_THREAD_ID") : "";
                using(var m = new SessionMonitor(SessionMonitor.DefaultRoot(),selected))
                {
                    m.Changed+=(v)=> {
                        string line=DateTime.UtcNow.ToString("HH:mm:ss.fff")+"  "+v.Mode+" active="+v.Active+" waiting="+v.Waiting+" event="+v.LastReason;
                        Console.WriteLine(line);
                        if(args.Length>2) File.AppendAllText(args[2],line+Environment.NewLine);
                    };
                    m.Start();
                    for(int j=0;j<int.Parse(args[1]);j++)
                    {
                        Thread.Sleep(1000);
                        if(j==0 || j%10==9)
                        {
                            var v=m.Current;
                            string line=DateTime.UtcNow.ToString("HH:mm:ss.fff")+"  "+v.Mode+" roots="+m.RootFiles+" live_age_ms="+(WorkTracker.Now-v.LastEvent)+" watcher="+m.WatchEvents+" bytes="+m.ReadBytes+" errors="+m.ParseErrors;
                            Console.WriteLine(line);
                            if(args.Length>2) File.AppendAllText(args[2],line+Environment.NewLine);
                        }
                    }
                }
                return 0;
            }
            catch(Exception e) {Console.WriteLine(e.ToString());return 1;}
        }
    }
}
