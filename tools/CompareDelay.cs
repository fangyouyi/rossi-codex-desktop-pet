using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Diagnostics;
using System.Threading;
using System.Globalization;
namespace Rossi {
    static class CompareDelay {
        const string Id="00000000-0000-0000-0000-000000000001";
        const string Meta="{\"type\":\"session_meta\",\"payload\":{\"source\":\"desktop\"}}\n";
        static string Line(string kind,string turn) {
            return "{\"timestamp\":\""+DateTime.UtcNow.ToString("o",CultureInfo.InvariantCulture)+
                "\",\"type\":\"event_msg\",\"payload\":{\"type\":\""+kind+"\",\"turn_id\":\""+turn+"\"}}\n";
        }
        static string Name(string name){return "{\"id\":\""+Id+"\",\"thread_name\":\""+name+"\"}\n";}
        static string Day(string root,int age){
            return Directory.CreateDirectory(Path.Combine(root,DateTime.Today.AddDays(-age).ToString("yyyy/MM/dd",CultureInfo.InvariantCulture))).FullName;
        }
        static void StopWatcher(SessionMonitor m) {
            var f=(FileSystemWatcher)typeof(SessionMonitor).GetField("listener",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(m);
            f.EnableRaisingEvents=false;
        }
        static void Await(Func<bool> ok,int ms=3000){
            if(!SpinWait.SpinUntil(ok,ms))throw new Exception("condition timed out");
        }
        static double Time(Action writer,Func<bool> ok,int ms=3000){
            var sw=Stopwatch.StartNew();
            writer();
            Await(ok,ms);
            return sw.Elapsed.TotalMilliseconds;
        }
        static void Title(string folder){
            var root=Path.Combine(folder,"sessions");
            var index=Path.Combine(folder,"session_index.jsonl");
            var chat=Path.Combine(Day(root,0),"rollout-"+Id+".jsonl");
            File.WriteAllText(chat,Meta+Line("task_started","study"));
            File.WriteAllText(index,Name("Old"));
            using(var m=new SessionMonitor(root,"")){
                int changes=0;
                m.Changed+=_=>Interlocked.Increment(ref changes);
                m.Start();
                Await(()=>m.Current.Entries.Any(e=>e.Title=="Old"));
                Thread.Sleep(50);
                int before=m.Current.Revision,wakes=Volatile.Read(ref changes);
                double ms=Time(()=>File.AppendAllText(index,Name("Updated")),()=>m.Current.Entries.Any(e=>e.Title=="Updated"),33000);
                Thread.Sleep(50);
                Console.WriteLine("title_rename_ms={0:F1}  revision_advanced={1}  change_signaled={2}",ms,
                    before!=m.Current.Revision,wakes!=Volatile.Read(ref changes));
            }
        }
        static void Pulses(string folder){
            var root=Path.Combine(folder,"sessions");
            var file=Path.Combine(Day(root,70),"rollout-"+Id+".jsonl");
            File.WriteAllText(file,Meta);
            File.SetLastWriteTimeUtc(file,DateTime.UtcNow.AddDays(-70));
            using(var m=new SessionMonitor(root,""){ShowTitles=false}){
                m.Start();Await(()=>m.Current.Online);
                double[] t=new double[12];
                for(int i=0;i<6;i++){
                    t[i*2]=Time(()=>File.AppendAllText(file,Line("task_started","t"+i)),()=>m.Current.Active==1);
                    t[i*2+1]=Time(()=>File.AppendAllText(file,Line("task_complete","t"+i)),()=>m.Current.Successes==i+1);
                }
                Array.Sort(t);
                Console.WriteLine("writes=12  median_ms={0:F1}  min_ms={1:F1}  max_ms={2:F1}  watcher_events={3}",(t[5]+t[6])/2,t[0],t[11],m.WatchEvents);
            }
        }
        static void Fallback(string folder){
            var root=Path.Combine(folder,"sessions");
            var file=Path.Combine(Day(root,50),"rollout-"+Id+".jsonl");
            File.WriteAllText(file,Meta);
            File.SetLastWriteTimeUtc(file,DateTime.UtcNow.AddHours(-1));
            using(var m=new SessionMonitor(root,""){ShowTitles=false}){
                m.Start();Await(()=>m.Current.Online);StopWatcher(m);
                double open=Time(()=>File.AppendAllText(file,Line("task_started","resumed")),()=>m.Current.Active==1,6000);
                double end=Time(()=>File.AppendAllText(file,Line("task_complete","resumed")),()=>m.Current.Successes==1,2000);
                var sw=Stopwatch.StartNew();
                var second=Path.Combine(Day(root,0),"rollout-new.jsonl");
                File.WriteAllText(second,Meta+Line("task_started","fresh"));
                bool found=SpinWait.SpinUntil(()=>m.Current.Active==1,3600);
                Console.WriteLine("notifications_disabled  warm_reopen_ms={0:F1}  end_ms={1:F1}  new_directory_ms={2}",
                    open,end,found?sw.Elapsed.TotalMilliseconds.ToString("F1"):">3600");
            }
        }
        static int Main(){
            string root=Path.GetFullPath("build/monitor/compare-"+Guid.NewGuid().ToString("N").Substring(0,8));
            Title(Path.Combine(root,"titles"));
            Pulses(Path.Combine(root,"normal"));
            Fallback(Path.Combine(root,"fallback"));
            return 0;
        }
    }
}
