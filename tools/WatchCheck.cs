using System;
using System.Text;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Collections.Generic;

namespace Rossi
{
    class WatchCheck
    {
        static int Main(string[] args)
        {
            var proc=Process.GetCurrentProcess();
            string source=args.Length>0?Path.GetFullPath("QA/Activity-"+Guid.NewGuid().ToString("N").Substring(0,5)):SessionMonitor.DefaultRoot();
            string roll="";
            if(args.Length>0){
                string area=Path.Combine(source,DateTime.Today.ToString("yyyy/MM/dd",System.Globalization.CultureInfo.InvariantCulture));
                Directory.CreateDirectory(area);
                roll=Path.Combine(area,"rollout-activity.jsonl");
                File.WriteAllText(roll,"{\"type\":\"session_meta\",\"payload\":{\"source\":\"vscode\"}}\n");
            }
            using(var watch=new SessionMonitor(source,""))
            {
                watch.Start();
                for(int i=0;i<=360;i++){
                    if(roll.Length>0){
                        string message="{\"timestamp\":\""+DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ss.fffZ")+"\",\"ordinal\":1,\"type\":\"event_msg\",\"payload\":{\"type\":\"item_completed\",\"turn_id\":\"a123\",\"item\":{\"type\":\"AgentMessage\"}}}\n";
                        File.AppendAllText(roll,message);
                    }
                    Thread.Sleep(500);
                    if(i%20==0){
                        if(i%120==0){GC.Collect();GC.WaitForPendingFinalizers();GC.Collect();}
                        proc.Refresh();
                        int nw,ni;ThreadPool.GetAvailableThreads(out nw,out ni);
                        Console.WriteLine("{0} s handles={1} threads={2} memory={3:0.0} roots={4} events={5} repair={6} errors={7} workerPool={8}/{9}",
                         i/2,proc.HandleCount,proc.Threads.Count,proc.PrivateMemorySize64/1048576d,watch.RootFiles,watch.WatchEvents,watch.Repairs,watch.ParseErrors,nw,ni);
                    }
                }
            }
            return 0;
        }
    }
}
