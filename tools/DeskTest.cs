using System;
using System.IO;
using System.Threading;
using System.Diagnostics;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using Pnt=System.Drawing.Point;
using Rectangle=System.Drawing.Rectangle;
namespace Rossi
{
    static class DeskTest
    {
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern IntPtr SendMessage(IntPtr wnd,uint msg,IntPtr w,IntPtr l);
        static int FrameAt(DeskWindow window,double x,double y){
            var point=window.PointToScreen(new Point(x,y));
            int data=(((int)point.Y & 65535)<<16)|((int)point.X & 65535);
            return (int)SendMessage(new WindowInteropHelper(window).Handle,0x84,IntPtr.Zero,(IntPtr)data);
        }
        static int count,failed;
        static DeskWindow w;
        static DeskStore db;
        static DeskAction callback;
        static int changes;
        static string copied="";
        static string sample="主题\n    保留空格与换行 🐾   ";
        static void Check(bool ok,string label){
            count++;Console.WriteLine((ok?"PASS ":"FAIL ")+label);
            if(!ok)failed++;
        }
        static void Flush(){
            w.UpdateLayout();
            var frame=new DispatcherFrame();
            Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,new Action(()=>frame.Continue=false));
            Dispatcher.PushFrame(frame);
            w.UpdateLayout();
        }
        static void Click(string k){
            var btn=(Button)w.Elements[k];
            if(!btn.IsEnabled || !btn.IsVisible || btn.ActualHeight<1 || btn.ActualWidth<1)
                throw new InvalidOperationException("unavailable "+k);
            var center=btn.TranslatePoint(new Point(btn.ActualWidth*.50,btn.ActualHeight*.50),w);
            var node=w.InputHitTest(center) as DependencyObject;
            while(node!=null && node!=btn && node is Visual)node=VisualTreeHelper.GetParent(node);
            if(node!=btn)throw new InvalidOperationException("unreachable "+k+" at "+center);
            btn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Flush();
        }
        static void Type(string k,string t){var f=(TextBox)w.Elements[k];f.Text=t;Flush();}
        static void KeyToSearch(System.Windows.Input.Key key){
            var input=(TextBox)w.Elements["search"];
            var call=new KeyEventArgs(Keyboard.PrimaryDevice,PresentationSource.FromVisual(w),Environment.TickCount,key){RoutedEvent=Keyboard.KeyDownEvent};
            input.RaiseEvent(call);Flush();
        }
        static bool Has(string key){return w.Elements.ContainsKey(key) && w.Elements[key].IsVisible;}
        static string Get(string k){return ((TextBox)w.Elements[k]).Text;}
        static void Shot(string name){Flush();DeskSamples.Shot(w,name,1.5);}
        static void Show(DeskStore store,bool dark){
            db=store;copied="";callback=DeskAction.Error;
            w=new DeskWindow(db,dark,true,true,DeskSamples.Art(),n=>callback=n,()=>changes++,s=>{copied=s;return true;},()=>sample);
            var r=System.Windows.Forms.SystemInformation.VirtualScreen;
            var area=new Rectangle(r.Left-5200,r.Top-2400,3840,2064);
            var anchor=new Pnt(area.Left+750,area.Bottom-90);
            w.Display(area,anchor,2,148,0);Flush();
            Win.Bounds box;
            Win.GetWindowRect(new WindowInteropHelper(w).Handle,out box);
            Check(w.IsVisible && !r.IntersectsWith(Rectangle.FromLTRB(box.left,box.top,box.right,box.bottom)),"isolated live tool window");
        }
        static void Resize(){
            string folder="QA/Resize-"+DeskBook.Id().Substring(0,7);
            var source=new DeskStore(folder);
            source.Commit(b=>{
                for(int n=0;n<22;n++)b.Prompts.Add(new PromptItem{Title="足够长的标题供窄屏测试 "+n,Body="示例",Id=DeskBook.Id()});
            });
            Show(source,true);
            double right=w.ActualWidth,bottom=w.ActualHeight;
            int end=FrameAt(w,right-2,bottom-2),edge=FrameAt(w,2,130),client=FrameAt(w,18,130);
            Check(w.ResizeMode==ResizeMode.CanResize && end==17 && edge==10 && client==1,"live Windows bottom-right / left / content hit tests "+end+" "+edge+" "+client);
            w.Width=1048;w.Height=625;Flush();
            Check(w.Elements["prompt0"].TranslatePoint(new Point(0,0),w).Y==w.Elements["prompt2"].TranslatePoint(new Point(0,0),w).Y,"wide layout reflows into three columns");
            Click("close");w.Close();
            Show(new DeskStore(folder),true);
            Check(Math.Abs(w.Width-1048)<2 && Math.Abs(w.Height-625)<2,"saved size survives a fresh application window");
            w.Width=570;w.Height=357;Flush();
            Check(w.Width>=620 && w.Height>=440,"minimum size enforced");
            Click("tab2");Click("create");Click("after60");Click("save");Check(w.Editor,"small layout required fields validate");
            Click("cancel");Click("tab0");Click("desktopToday");Check(!db.Options.ShowToday,"hide desktop tasks from sidebar");
            Click("desktopToday");Check(db.Options.ShowToday,"restore desktop tasks from sidebar");
            Click("toToday");Click("next");w.GoToday(true,null);Flush();
            Check(w.Editor && Get("date")==DeskBook.DateKey(DateTime.Now),"desktop new task always chooses today");
            Type("title","隔离任务");Click("save");Check(!db.Snapshot.Tasks[0].Daily,"quick add defaults to a one-off");
            Click("tab0");Click("mod-0");Type("content","还没有保存");w.GoToday(true,null);Flush();
            Check(Has("cancelDialog") && w.DirtyEditor,"desktop shortcuts protect a draft");
            Click("cancelDialog");Check(Get("content")=="还没有保存","decline navigation without losing text");Click("cancel");
            Click("newCodex");Check(callback==DeskAction.NewCodex,"one-click main Codex shortcut");w.Close();
        }
        static void Exercise(){
            string folder="QA/Personal-"+DeskBook.Id().Substring(0,7);
            Show(new DeskStore(folder),true);
            Check(db.Snapshot.Prompts.Count==0 && w.TabIndexNow==0,"right click target starts at clean prompt library");
            Shot("desk-empty");
            Click("addTag");Type("tagName","研发");Click("saveTag");
            Check(db.Snapshot.Tags.Count==1,"create tag");
            Click("create");Type("title","多行测试");Type("content",sample);
            Type("newTag","学习");Click("attachTag");Click("save");
            Check(db.Snapshot.Prompts.Count==1 && db.Snapshot.Prompts[0].Tags.Count==2,"current tag and extra tag");
            Click("prompt0");
            Check(copied==db.Snapshot.Prompts[0].Body && copied.Contains("    保留空格") && copied.EndsWith("   ") && !w.Editor,"copy the exact saved body without opening editor");
            var hold=copied;Click("mod-0");Type("content","改动");Click("cancel");
            Check(copied==hold && db.Snapshot.Prompts[0].Body==hold,"editing is separate from copy and cancellable");
            Click("fav-0");Click("stars");
            Check(Has("prompt0") && db.Snapshot.Prompts[0].Star,"favorite filter");
            Type("search","学习 空格");Check(Has("prompt0"),"search by tag and body");
            copied="";KeyToSearch(System.Windows.Input.Key.Enter);
            Check(copied==hold && !w.Editor,"Enter copies first filtered match");
            Type("search","没有这个关键字");Check(!Has("prompt0"),"no stale copy target when filter is empty");
            copied="";KeyToSearch(System.Windows.Input.Key.Enter);
            Check(copied=="","Enter with no match never copies stale text");
            Type("search","");Click("tag0");Click("tag-edit0");Type("tagName","开发");Click("saveTag");
            Check(db.Snapshot.Prompts[0].Tags.Contains("开发"),"rename tag");
            Click("tag-edit0");Click("removeTag");Click("confirm");
            Check(db.Snapshot.Prompts.Count==1 && db.Snapshot.Tags.Count==1,"remove only the selected tag");
            Click("clipboard");Check(Get("content").Contains("换行") && w.Editor,"explicit clipboard import opens draft");Click("cancel");
            Click("mod-0");Type("content","修改后");Click("tab1");Check(Has("discard"),"guard unsaved edits");Click("cancelDialog");Click("save");
            Check(new DeskStore(folder).Snapshot.Prompts[0].Body=="修改后","persist edited prompt");
            Click("tab1");Click("create");Type("title","今日便签");Type("content","准备回归测试");Click("pinNote");Click("save");
            Check(db.Snapshot.Notes.Count==1 && db.Snapshot.Notes[0].Pinned,"desktop pin persisted");
            Click("card-copy0");Check(copied.Contains("回归测试"),"copy desktop note");
            Click("card-pin0");Check(!db.Snapshot.Notes[0].Pinned,"unpin keeps note");
            Click("card-0");Type("content","明天检查");Click("save");
            Check(new DeskStore(folder).Snapshot.Notes[0].Body=="明天检查","edit and restore note");
            Click("tab2");Click("next");Click("prior");Click("today");
            Click("create");Type("title","校对");Type("time","99:99");Click("save");
            Check(w.Editor && db.Snapshot.Tasks.Count==0,"invalid time stays editable");
            Type("time","9:15");Click("save");
            Check(db.Snapshot.Tasks[0].Time=="09:15" && !db.Snapshot.Tasks[0].Daily,"calendar makes a one-off");
            Click("viewTasks");Click("create");Type("title","站立活动");Click("save");
            Check(db.Snapshot.Tasks[1].Daily && db.Snapshot.ListDay(DateTime.Today).Count==2,"tasks default to daily");
            Click("task-done0");Check(db.Snapshot.Tasks[0].Checked(DeskBook.DateKey(DateTime.Today)),"complete by single click");
            Click("next");
            Check(Has("task0") && !Has("task1") && db.Snapshot.ListDay(DateTime.Today.AddDays(1)).Count==1,"daily reset and one-off cutoff");
            Click("task0");Click("delete");Click("cancelDialog");Click("cancel");
            Check(db.Snapshot.Tasks.Count==2,"cancel series deletion");
            Click("viewCalendar");Check(w.TabIndexNow==2,"calendar and daily tasks share date");
            Click("tab0");Click("newWeb");Check(callback==DeskAction.NewWeb && !w.IsVisible,"direct ChatGPT command");
            Check(changes>9,"all saved changes reported");w.Close();
        }
        static void LargeLibrary(){
            var large=new DeskStore("QA/Large-"+DeskBook.Id().Substring(0,8));
            string longBody=new String('模',150000)+"\r\n  找到最后一条  ";
            Check(large.Commit(b=>{
                for(int i=0;i<1200;i++){
                    var x=new PromptItem{Id=DeskBook.Id(),Title="资料 "+i,Body=i==1199?longBody:"保留行末空格  \n   示例 "+i};
                    string label=b.Tag("标签 "+i%8);x.Tags.Add(label);b.Prompts.Add(x);
                }
            }),"fixture with 1,200 entries");
            var timer=Stopwatch.StartNew();Show(large,false);
            Console.WriteLine("Warm layout with 1,200 entries and avatar decode {0} ms",timer.ElapsedMilliseconds);
            Check(Has("prompt0") && Has("prompt17") && !Has("prompt18"),"defer rows outside first batch");
            var scroller=(DependencyObject)w.Elements["prompt0"];
            while(!(scroller is ScrollViewer))scroller=VisualTreeHelper.GetParent(scroller);
            ((ScrollViewer)scroller).ScrollToEnd();Flush();
            var sw=(ScrollViewer)scroller;
            Console.WriteLine("After scroll realized={0} at {1} of {2} (viewport {3})",System.Linq.Enumerable.Count(w.Elements.Keys,k=>k.StartsWith("prompt")),sw.VerticalOffset,sw.ScrollableHeight,sw.ViewportHeight);
            Check(Has("prompt35") && !Has("prompt36"),"continue on scroll");
            sw.ScrollToEnd();Flush();
            Check(Has("prompt53") && !Has("prompt54"),"a second end-scroll appends just one more batch");
            timer.Restart();Type("search","标签 7 找到最后");
            Console.WriteLine("Filter and layout {0} ms",timer.ElapsedMilliseconds);
            Check(db.Snapshot.Prompts[1199].Match("",false,Get("search")),"full query received");
            Check(Has("prompt0") && !Has("prompt1"),"search beyond loaded rows and preview text");
            Click("prompt0");
            Check(copied==longBody,"150k character body, CRLF and trailing whitespace copied without truncation");
            Type("search","标签 4");Click("prompt0");
            Check(copied.EndsWith("示例 4"),"no stale copy after filter change");
            Click("mod-0");Type("content","未保存");Click("prefs");Click("discard");
            Check(callback==DeskAction.Settings && !w.IsVisible && !w.Editor,"settings from draft after explicit discard");
            w.Close();
        }
        static void DailyPreview(string mode,bool dark){
            var r=System.Windows.Forms.SystemInformation.VirtualScreen;
            var area=new Rectangle(r.Left-5200,r.Top-2400,3840,2064);
            var state=new DeskBridge.Config{Dpi=2,Area=area,Foot=new Pnt(area.Left+750,area.Bottom-90),Black=dark,Economy=true};
            DeskAction command=DeskAction.Error;
            int focus=0,rest=0,opened=0;
            var store=DeskSamples.Build();
            TodayPane widget=null;
            Action render=()=>{widget.Update(store.Snapshot,state);widget.UpdateLayout();Flush();};
            widget=new TodayPane(store.Options,state,true,(n,plan)=>{command=n;if(plan!=null){focus=plan.Focus;rest=plan.Rest;}},(add,id)=>opened=add?2:id!=null?3:1,
                (id,day)=>{store.Commit(b=>b.Tasks.Find(t=>t.Id==id).Toggle(day));render();},()=>render());
            render();
            Win.Bounds bounds;
            Win.GetWindowRect(new WindowInteropHelper(widget).Handle,out bounds);
            Check(!r.IntersectsWith(Rectangle.FromLTRB(bounds.left,bounds.top,bounds.right,bounds.bottom)) && widget.Topmost && !widget.ShowActivated,"desktop widget has its own pin and stays outside the real desktop in tests");
            Action<string> tap=id=>{
                var btn=(Button)widget.Elements[id];
                var point=btn.TranslatePoint(new Point(btn.ActualWidth*.5,btn.ActualHeight*.5),widget);
                var n=widget.InputHitTest(point) as DependencyObject;
                while(n!=null && n!=btn && n is Visual)n=VisualTreeHelper.GetParent(n);
                if(n!=btn)throw new Exception("widget hit test "+id);
                btn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Flush();widget.UpdateLayout();
            };
            DeskSamples.Shot(widget,mode+"-today",2);
            tap("openToday");Check(opened==1,"today title opens today");
            tap("addToday");Check(opened==2,"plus directly enters task editor");
            tap("task0");Check(opened==3,"task text directly edits");
            var task=store.Snapshot.ListDay(DateTime.Today)[0];
            tap("done0");
            Check(store.Snapshot.Tasks.Find(t=>t.Id==task.Id).Checked(DeskBook.DateKey(DateTime.Today)),"check from desktop");
            tap("done"+store.Snapshot.ListDay(DateTime.Today).FindIndex(t=>t.Id==task.Id));
            Check(!store.Snapshot.Tasks.Find(t=>t.Id==task.Id).Checked(DeskBook.DateKey(DateTime.Today)),"uncheck from desktop");
            tap("prompts");Check(command==DeskAction.Prompts,"prompt library directly from desktop widget");
            tap("newCodex");Check(command==DeskAction.NewCodex,"Codex one click from desktop");
            tap("newWeb");Check(command==DeskAction.NewWeb,"ChatGPT one click from desktop");
            Check(widget.Elements.ContainsKey("customTimer"),"custom timer visible with no expansion");
            tap("focus");Check(command==DeskAction.StartFocus && focus==25,"one click focus starts default interval");
            tap("durations");tap("set45");Check(command==DeskAction.StartFocus && focus==45,"long focus direct choice");
            tap("startBreak");Check(command==DeskAction.StartBreak && rest==5,"break direct choice");
            tap("startLongBreak");Check(command==DeskAction.StartLongBreak,"long break direct choice");
            Check(widget.Elements.ContainsKey("customTimer"),"custom timer entry in duration menu");
            tap("customTimer");Check(command==DeskAction.CustomTimer,"open editor explicitly");
            foreach(int n in new[]{1,2,3,4,5,6,7,180}){
                state.Plan=new TimerPlan(n,180);render();
                tap("focus");Check(command==DeskAction.StartFocus && focus==n,"minute value cannot trigger another action "+n);
            }
            tap("durations");tap("startBreak");
            Check(command==DeskAction.StartBreak && rest==180,"break quick choice uses saved length");
            state.Plan=new TimerPlan();state.TimerLength=25;
            state.FocusUntil=WorkTracker.Now+18*60000+42000;render();
            DeskSamples.Shot(widget,mode+"-focus",2);
            Check(widget.Running && widget.ClockText.StartsWith("18:"),"countdown from actual deadline");
            tap("focus");Check(command==DeskAction.ToggleTimer,"pause command");
            state.FocusUntil=0;state.PausedMs=68000;render();
            tap("foldToday");Check(widget.Height==52 && widget.ClockText=="01:08","collapsed view keeps paused countdown");
            DeskSamples.Shot(widget,mode+"-fold",2);
            tap("focus");Check(command==DeskAction.ToggleTimer,"resume in folded state");
            state.PausedMs=10800000;state.TimerLength=180;render();
            Check(widget.ClockText=="180:00","three digits while folded");
            tap("foldToday");
            tap("customTimer");Check(command==DeskAction.CustomTimer,"adjust next phase while paused");
            state.Kind=TimerKind.LongBreak;state.CompletedFocus=12;state.Plan=new TimerPlan(180,180,180,12,true);render();
            Check(widget.Elements.ContainsKey("skipBreak") && widget.ClockText=="180:00","long break at maximum plan size");
            DeskSamples.Shot(widget,"Buttons/"+mode+"-cycle",2);
            tap("skipBreak");Check(command==DeskAction.SkipBreak,"skip break from widget");
            state.Kind=TimerKind.Focus;state.CompletedFocus=0;render();
            Check(!widget.Elements.ContainsKey("skipBreak"),"cannot skip a focus");
            tap("stopClock");Check(command==DeskAction.StopTimer,"stop without going to settings");
            tap("pinToday");Check(!widget.Topmost,"independent pin toggle");
            tap("hideToday");Check(!store.Options.ShowToday,"close has a durable setting");
            widget.Close();
        }
        static void Preview(){
            foreach(bool dark in new[]{false,true}){
                Show(DeskSamples.Build(),dark);
                string mode=dark?"ink":"mist";
                Shot(mode+"-library");
                var eighth=w.Elements["prompt7"];var last=eighth.TranslatePoint(new Point(0,eighth.ActualHeight),w);
                Check(last.Y<w.ActualHeight && w.Elements["prompt7"].ActualWidth>200,"eight complete cards within default window");
                var first=w.Elements["prompt0"];
                var pt=first.TranslatePoint(new Point(first.ActualWidth+1,first.ActualHeight-8),((FrameworkElement)w.Content));
                w.light.Sweep(pt,dark,true);Shot(mode+"-shine");w.light.Clear();
                Type("search","#写作 伏笔");Check(Has("prompt0") && !Has("prompt1"),"tag-exact lookup plus body term");
                Type("search","#写");Check(!Has("prompt0"),"tag-exact lookup rejects ambiguous prefix");Type("search","");
                Click("mod-0");Shot(mode+"-edit");Click("cancel");
                Click("tab1");Shot(mode+"-notes");Click("tab2");Shot(mode+"-calendar");Click("tab3");Shot(mode+"-tasks");Click("create");Type("title","复核交付清单");Click("after30");Shot(mode+"-time");Check(Get("time").Length==5,"quick local time");Click("after0");Check(Get("time")=="","clear reminder");Click("cancel");DailyPreview(mode,dark);
                Click("pin");Check(w.Topmost,"optional workspace pin");Click("pin");
                Click("prefs");Check(callback==DeskAction.Settings && !w.IsVisible,"settings shortcut");w.Close();
                int n=0;
                var sticky=new Sticky(db.Snapshot.Notes[0],dark,true,true,id=>n=1,id=>n=2,(id,x,y)=>{});
                DeskSamples.Shot(sticky,mode+"-sticky",2);
                ((Button)sticky.Elements["edit"]).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Check(n==1,"edit from pinned note");
                ((Button)sticky.Elements["unpin"]).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Check(n==2,"dismiss from pinned note");
                sticky.Close();
            }
        }
        [STAThread] static int Main(){
            try{
                Win.Init();
                Exercise();Resize();LargeLibrary();Preview();
                Console.WriteLine("Checks="+count+" failures="+failed+" (isolated clipboard and URL receivers)");
                return failed==0?0:1;
            }catch(Exception ex){Console.WriteLine(ex);return 1;}
        }
    }
}
