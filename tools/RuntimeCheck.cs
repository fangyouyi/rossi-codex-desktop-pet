using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;

namespace Rossi
{
    // Small repeatable workloads, never the user's library or sessions.
    internal static class RuntimeCheck
    {
        static int failures,checks;
        static void Check(bool ok,string name){
            checks++;if(!ok)failures++;
            Console.WriteLine((ok?"PASS ":"FAIL ")+name);
        }
        static void Store(string folder){
            var db=new DeskStore(folder);
            var stamp=new DateTime(2026,2,21,14,30,0);
            string key=DeskBook.DateKey(stamp);
            string body=new string('文',1024);
            Check(db.Commit(book=>{
                var tag=book.Tag("样例");
                for(int i=0;i<1200;i++){
                    var p=new PromptItem{Id=DeskBook.Id(),Title="卡片 "+i,Body=body+i};
                    p.Tags.Add(tag);book.Prompts.Add(p);
                }
                book.Notes.Add(new NoteItem{Id=DeskBook.Id(),Title="样例",Body="内容",Pinned=true,Left=-30,Top=42});
                book.Tasks.Add(new PlanItem{Id=DeskBook.Id(),Title="确认",Time="14:30",Day=key,Daily=true});
            }),"create mixed library");
            long size=new FileInfo(Path.Combine(folder,"desk.json")).Length;
            var ms=new double[9];
            for(int i=-1;i<ms.Length;i++){
                var t=Stopwatch.StartNew();
                bool ok=db.Commit(book=>book.Prompts[0].Star=!book.Prompts[0].Star);
                t.Stop();
                if(!ok)throw new IOException("sample change failed");
                if(i>=0)ms[i]=t.Elapsed.TotalMilliseconds;
            }
            Array.Sort(ms);
            Console.WriteLine("1200 prompts, bytes={0}, toggle n=9 p50_ms={1:F2} max_ms={2:F2}",size,ms[4],ms[8]);
            var before=db.Snapshot;
            using(var entered=new ManualResetEvent(false))
            using(var release=new ManualResetEvent(false))
            using(var sampled=new ManualResetEvent(false)){
                bool saved=false;
                var writer=new Thread(()=>{
                    saved=db.Commit(book=>{
                        book.ChangeTag("样例","改名");book.Notes[0].Top=200;book.Tasks[0].Toggle(key);
                        entered.Set();release.WaitOne(4000);
                    });
                });
                writer.Start();
                if(!entered.WaitOne(5000))throw new TimeoutException("writer");
                DeskBook during=null;string alert=null;
                var reader=new Thread(()=>{during=db.Snapshot;alert=db.TakeDue(stamp);sampled.Set();});
                reader.Start();
                bool responsive=sampled.WaitOne(500);
                release.Set();reader.Join();writer.Join();
                Check(responsive && during==before && alert=="","animation thread reads last committed snapshot while writer is blocked");
                Check(saved && before.Prompts[0].Tags[0]=="样例" && before.Notes[0].Top==42 &&
                    !before.Tasks[0].Checked(key) && before.Tags[0]=="样例","nested lists and rows are isolated");
            }
            var after=new DeskStore(folder).Snapshot;
            Check(after.Prompts[0].Tags[0]=="改名" && after.Notes[0].Top==200 && after.Tasks[0].Checked(key) &&
                after.Notes[0].Left==-30 && after.Notes[0].Pinned && after.Tasks[0].Daily,"durable changed and unchanged fields");
            Check(!db.Commit(book=>{book.Notes.Clear();book.Tasks[0].Done.Clear();book.Prompts[0].Tags.Add("未知");}) &&
                db.Snapshot.Tasks[0].Checked(key) && db.Snapshot.Notes.Count==1 && db.Snapshot.Prompts[0].Tags.Count==1,"failed edit cannot leak partial changes");
            Check(db.TakeDue(stamp.AddDays(1))=="确认" && db.TakeDue(stamp.AddDays(1))=="","one reminder after write");
        }
        [StructLayout(LayoutKind.Sequential)]
        struct IO {internal ulong Reads,Writes,Other,ReadBytes,WriteBytes,OtherBytes;}
        [DllImport("kernel32.dll")]static extern bool GetProcessIoCounters(IntPtr handle,out IO counters);
        static void MonitorFiles(string folder){
            var day=DateTime.Today.AddDays(-60);
            string dir=Path.Combine(folder,day.ToString("yyyy/MM/dd",CultureInfo.InvariantCulture));
            Directory.CreateDirectory(dir);
            string path="";
            for(int i=0;i<160;i++){
                path=Path.Combine(dir,"rollout-history-"+i+".jsonl");
                File.WriteAllText(path,"{\"type\":\"session_meta\",\"payload\":{\"source\":\"desktop\"}}\n");
                File.SetLastWriteTime(path,day);
            }
            using(var p=Process.GetCurrentProcess())
            using(var monitor=new SessionMonitor(folder,""){ShowTitles=false}){
                monitor.Start();
                Check(SpinWait.SpinUntil(()=>monitor.RootFiles==160,6000),"160 cold sessions registered");
                Thread.Sleep(500);
                var elapsed=Stopwatch.StartNew();
                IO a,b;
                if(!GetProcessIoCounters(p.Handle,out a))throw new InvalidOperationException("I/O counters");
                long bytes=monitor.ReadBytes;
                Thread.Sleep(4400);
                if(!GetProcessIoCounters(p.Handle,out b))throw new InvalidOperationException("I/O counters");
                Console.WriteLine("idle seconds={0:F2} process_other_io={1} reads={2} new_event_bytes={3}",
                    elapsed.Elapsed.TotalSeconds,b.Other-a.Other,b.Reads-a.Reads,monitor.ReadBytes-bytes);
                Check(bytes==monitor.ReadBytes,"idle history is never reparsed");
                Check(b.Other-a.Other<4400,"quiet history avoids frequent file opens");
                elapsed.Restart();
                File.AppendAllText(path,"{\"timestamp\":\""+DateTime.UtcNow.ToString("o")+"\",\"type\":\"event_msg\",\"payload\":{\"type\":\"task_started\",\"turn_id\":\"again\"}}\n");
                Check(SpinWait.SpinUntil(()=>monitor.Current.Active==1,4800),"reopen historical chat");
                Console.WriteLine("reopen_ms={0:F1} events={1}",elapsed.Elapsed.TotalMilliseconds,monitor.WatchEvents);
            }
        }
        static int Main(){
            string folder=Path.GetFullPath("build/Runtime-"+DeskBook.Id().Substring(0,8));
            Store(folder);MonitorFiles(Path.Combine(folder,"sessions"));
            Console.WriteLine("Checks="+checks+" failures="+failures);
            return failures==0?0:1;
        }
    }
}
