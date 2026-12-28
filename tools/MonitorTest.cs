using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using System.Threading;

namespace Rossi
{
    // Synthetic date folders only. These tests never touch CODEX_HOME.
    static class MonitorTest
    {
        const string Header="{\"type\":\"session_meta\",\"payload\":{\"source\":\"desktop\"}}\n";
        const string Id="00000000-0000-0000-0000-000000000001";
        static int checks,failures;
        static void Check(bool ok,string what){
            ++checks;
            if(!ok)++failures;
            Console.WriteLine((ok?"PASS ":"FAIL ")+what);
        }
        static bool Within(Func<bool> condition,int ms,string what){
            var time=Stopwatch.StartNew();
            bool ok=SpinWait.SpinUntil(condition,ms);
            Check(ok,what+" ("+time.ElapsedMilliseconds+" ms)");
            return ok;
        }
        static string Line(string type,string turn){
            return "{\"timestamp\":\""+DateTime.UtcNow.ToString("o",CultureInfo.InvariantCulture)+
                "\",\"type\":\"event_msg\",\"payload\":{\"type\":\""+type+"\",\"turn_id\":\""+turn+"\"}}\n";
        }
        static string Title(string name){
            return "{\"id\":\""+Id+"\",\"thread_name\":\""+name+"\"}\n";
        }
        static string Folder(string root,DateTime day){
            return Directory.CreateDirectory(Path.Combine(root,day.ToString("yyyy/MM/dd",CultureInfo.InvariantCulture))).FullName;
        }
        static bool Named(SessionMonitor m,string name){
            return Array.Exists(m.Current.Entries,e=>e.Id==Id && e.Title==name);
        }
        static void VerifyTitles(string folder){
            var root=Path.Combine(folder,"sessions");
            var index=Path.Combine(folder,"session_index.jsonl");
            var chat=Path.Combine(Folder(root,DateTime.Today),"rollout-"+Id+".jsonl");
            File.WriteAllText(chat,Header+Line("task_started","open"));
            var initial=new StringBuilder();
            for(int j=0;j<1700;j++)initial.Append(Title("History "+j));
            initial.Append(Title("Before"));
            File.WriteAllText(index,initial.ToString());
            using(var m=new SessionMonitor(root,"")){
                int changes=0;
                m.Changed+=x=>Interlocked.Increment(ref changes);
                m.Start();
                if(!Within(()=>Named(m,"Before"),3500,"initial title"))return;
                int revision=m.Current.Revision, count=Volatile.Read(ref changes);
                long before=Interlocked.Read(ref m.IndexBytes);
                Check(before>100000,"large title fixture");
                File.AppendAllText(index,Title("Renamed"));
                Within(()=>Named(m,"Renamed") && m.Current.Revision>revision && Volatile.Read(ref changes)>count,1650,
                    "index-only rename wakes card host");
                byte[] later=Encoding.UTF8.GetBytes(Title("中文标题"));
                int split=later.Length-5;
                using(var f=new FileStream(index,FileMode.Append,FileAccess.Write,FileShare.ReadWrite))f.Write(later,0,split);
                Thread.Sleep(240);
                Check(Named(m,"Renamed"),"partial title keeps last valid label");
                using(var f=new FileStream(index,FileMode.Append,FileAccess.Write,FileShare.ReadWrite))f.Write(later,split,later.Length-split);
                Within(()=>Named(m,"中文标题"),1650,"split UTF-8 index row completed");
                long delta=Interlocked.Read(ref m.IndexBytes)-before;
                Check(delta>0 && delta<1024,"incremental index refresh parsed "+delta+" bytes");
                File.WriteAllText(index,Title("Reset"));
                Within(()=>Named(m,"Reset"),1650,"index replacement");
                m.ShowTitles=false;
                Within(()=>Named(m,null),1200,"private mode clears names");
                File.WriteAllText(index,Title("Hidden"));
                Thread.Sleep(260);
                Check(Named(m,null),"private mode ignores new titles");
                m.ShowTitles=true;
                Within(()=>Named(m,"Hidden"),1650,"opt-in loads current names");
                File.Delete(index);
                Within(()=>Named(m,null),1650,"removed title index clears stale label");
                File.WriteAllText(index,Title("Returned"));
                Within(()=>Named(m,"Returned"),1650,"recreated title index");
                var watcher=(FileSystemWatcher)typeof(SessionMonitor).GetField("titleListener",
                    BindingFlags.Instance|BindingFlags.NonPublic).GetValue(m);
                if(watcher!=null)watcher.EnableRaisingEvents=false;
                File.AppendAllText(index,Title("Recovery"));
                Within(()=>Named(m,"Recovery"),2000,"title refresh if OS notifications fail");
                long total=Interlocked.Read(ref m.IndexBytes);
                Thread.Sleep(1240);
                Check(total==Interlocked.Read(ref m.IndexBytes),"unchanged title data is not parsed twice");
            }
        }
        static void VerifyRecovery(string folder){
            var root=Path.Combine(folder,"sessions");
            var chat=Path.Combine(Folder(root,DateTime.Today.AddDays(-90)),"rollout-"+Id+".jsonl");
            var warm=Path.Combine(Path.GetDirectoryName(chat),"rollout-resumed.jsonl");
            File.WriteAllText(chat,Header);
            File.SetLastWriteTime(chat,DateTime.Today.AddDays(-90));
            File.WriteAllText(warm,Header);
            File.SetLastWriteTimeUtc(warm,DateTime.UtcNow.AddHours(-1));
            using(var m=new SessionMonitor(root,""){ShowTitles=false}){
                m.Start();
                if(!Within(()=>m.Current.Online,3500,"old chat found on boot"))return;
                File.AppendAllText(chat,Line("task_started","start"));
                Within(()=>m.Current.Active==1,950,"new write in old folder");
                // Simulate a lost OS notification without changing the public monitor surface.
                var watch=(FileSystemWatcher)typeof(SessionMonitor).GetField("listener",
                    BindingFlags.Instance|BindingFlags.NonPublic).GetValue(m);
                watch.EnableRaisingEvents=false;
                File.AppendAllText(chat,Line("task_complete","start"));
                Within(()=>m.Current.Successes==1 && m.Current.Active==0,650,"active chat without notification");
                File.AppendAllText(warm,Line("task_started","warm"));
                Within(()=>m.Current.Active==1,1450,"recent chat in old directory without notification");
                File.AppendAllText(warm,Line("task_complete","warm"));
                Within(()=>m.Current.Successes==2,750,"recent chat completion delivered once");
                var today=Folder(root,DateTime.Today);
                var second=Path.Combine(today,"rollout-new.jsonl");
                File.WriteAllText(second,Header+Line("task_started","fresh"));
                Within(()=>m.RootFiles==3 && m.Current.Active==1,2950,"today's new directory without notification");
                File.AppendAllText(second,Line("task_complete","fresh"));
                Within(()=>m.Current.Successes==3,850,"recovered file followed normally");
                Check(m.Repairs==0 && m.ParseErrors==0,"no watcher restart or parser faults");
            }
        }
        static void VerifyLock(string folder){
            var root=Path.Combine(folder,"sessions");
            var path=Path.Combine(Folder(root,DateTime.Today),"rollout-"+Id+".jsonl");
            File.WriteAllText(path,Header+Line("task_started","held"));
            using(var m=new SessionMonitor(root,""){ShowTitles=false}){
                using(var held=new FileStream(path,FileMode.Open,FileAccess.Write,FileShare.None)){
                    m.Start();
                    if(!Within(()=>m.Watching,2500,"watcher starts with locked file"))return;
                    Thread.Sleep(90);
                }
                Within(()=>m.Current.Active==1 && m.Current.Online,950,"temporary sharing violation recovers");
                File.AppendAllText(path,Line("task_complete","held"));
                Within(()=>m.Current.Successes==1,950,"recovered completion counted once");
            }
        }
        static int Main(){
            string dir=Path.GetFullPath("build/monitor/"+Guid.NewGuid().ToString("N").Substring(0,8));
            VerifyTitles(Path.Combine(dir,"titles"));
            VerifyRecovery(Path.Combine(dir,"recovery"));
            VerifyLock(Path.Combine(dir,"locks"));
            Console.WriteLine("Monitor checks="+checks+" failures="+failures);
            return failures==0?0:1;
        }
    }
}
