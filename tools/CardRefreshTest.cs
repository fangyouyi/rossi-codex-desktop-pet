using System;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Windows.Forms;

namespace Rossi
{
    // Use the normal monitor, frame scheduler, inbox and UpdateLayeredWindow
    // on a synthetic display. No real conversation, clipboard or foreground app.
    internal static class CardRefreshTest
    {
        internal const string Id="00000000-0000-0000-0000-000000000101";
        internal static string file,index;
        internal static int result=2,checks;
        internal static string Line(string type,string more=""){
            return "{\"timestamp\":\""+DateTime.UtcNow.ToString("o",CultureInfo.InvariantCulture)+
                "\",\"type\":\"event_msg\",\"payload\":{\"type\":\""+type+"\",\"turn_id\":\"demo\""+more+"}}\n";
        }
        internal static void Label(string label){
            File.AppendAllText(index,"{\"id\":\""+Id+"\",\"thread_name\":\""+label+"\"}\n");
        }
        [STAThread] static int Main(){
            Win.Init();Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
            var folder=Path.GetFullPath("build/Refresh-"+Guid.NewGuid().ToString("N").Substring(0,8));
            string root=Path.Combine(folder,"sessions");
            string day=Path.Combine(root,DateTime.Today.ToString("yyyy/MM/dd",CultureInfo.InvariantCulture));
            Directory.CreateDirectory(day);
            file=Path.Combine(day,"rollout-"+Id+".jsonl");
            index=Path.Combine(folder,"session_index.jsonl");
            Label("第一次展示");
            File.WriteAllText(file,"{\"type\":\"session_meta\",\"payload\":{\"source\":\"desktop\"}}\n"+Line("task_started"));
            string prefsFile=Path.Combine(folder,"preferences.json");
            new Prefs{Titles=true,Fullscreen=false,WatchCodex=false,AutoOpen=false,StandMinutes=0}.Save(prefsFile);
            using(var app=new Host(prefsFile,root,true)) Application.Run(app);
            Console.WriteLine("Card refresh checks="+checks+" failures="+(result==0?0:1));
            return result;
        }
    }
    internal sealed partial class Host
    {
        int stepRefresh;
        long pixelStamp;
        Stopwatch response;
        double after;
        long TextPixels(){
            var image=panel.Face.Surface.Image;
            // Title or detail area only, excluding the moving elapsed clock.
            long value=0;
            float scale=panel.Face.ActualBounds.Width/(float)(Glass.ExpandedW+Glass.Pad*2);
            int y0=stepRefresh==0?19:46;
            for(int y=(int)(y0*scale);y<(int)((y0+19)*scale);y+=2)
                for(int x=(int)(35*scale);x<(int)(190*scale);x+=2)
                    value=unchecked(31*value+image.GetPixel(x,y).ToArgb());
            return value;
        }
        partial void TestHooks(double now){
            if(now>20 || (response!=null && response.Elapsed.TotalSeconds>4)){
                Console.WriteLine("FAIL refresh timeout in stage "+stepRefresh);ExitThread();return;
            }
            if(!panel.Held)panel.Pin(true);
        }
        partial void PostFrame(double now,Scene scene){
            if(!panel.Face.Visible || (panel.Moving && response==null) || inbox.Cards.Count!=1 || now<.8 || now<after)return;
            var row=inbox.Cards[0];
            string[] names={"rename","edit","command","thinking","search","waiting","answer","done"};
            if(response==null){
                if(stepRefresh==0 && row.Title!="第一次展示")return;
                pixelStamp=TextPixels();
                response=Stopwatch.StartNew();
                if(stepRefresh==0)CardRefreshTest.Label("整理项目");
                else{
                    string[] types={"","FileChange","CommandExecution","Reasoning","WebSearch"};
                    string line=stepRefresh<5?CardRefreshTest.Line("item_completed",",\"item\":{\"type\":\""+types[stepRefresh]+"\"}"):
                        CardRefreshTest.Line(stepRefresh==5?"request_user_input":stepRefresh==6?"user_message":"task_complete");
                    File.AppendAllText(CardRefreshTest.file,line);
                }
                return;
            }
            bool ok=false;
            switch(stepRefresh){
                case 0:ok=row.Title=="整理项目";break;
                case 1:ok=row.Changes==1;break;
                case 2:ok=row.Commands==1;break;
                case 3:ok=row.Step=="思考中" && row.Changes==1 && row.Commands==1;break;
                case 4:ok=row.Step=="查找资料";break;
                case 5:ok=row.Mode==ActionKind.Waiting;break;
                case 6:ok=row.Mode==ActionKind.Working;break;
                case 7:ok=row.Mode==ActionKind.Finished && inbox.Fresh==1;break;
            }
            if(!ok || panel.Dirty || TextPixels()==pixelStamp)return;
            response.Stop();
            Console.WriteLine("PASS write to updated card pixels {0} {1:F1} ms",names[stepRefresh],response.Elapsed.TotalMilliseconds);
            CardRefreshTest.checks++;
            response=null;after=now+.08;
            if(++stepRefresh==8){
                bool safe=!SystemInformation.VirtualScreen.IntersectsWith(panel.Face.ActualBounds);
                CardRefreshTest.result=safe && recoveries==0 && panel.Errors==0 && monitor.ParseErrors==0?0:1;
                ExitThread();
            }
        }
    }
}
