using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace Rossi
{
    internal static class IntentTest
    {
        static int n,fail;
        static void Check(bool pass,string message)
        {
            n++;if(!pass)fail++;Console.WriteLine((pass?"PASS ":"FAIL ")+message);
        }
        static void Hover()
        {
            var gate=new HoverIntent();
            Check(!gate.Want(0,false,false,true,true,false,true,false),"no flash on a pass");
            Check(!gate.Want(.06,false,false,true,true,false,true,false),"hover rejects 60ms crossing");
            Check(gate.Want(.08,false,false,true,true,false,true,false),"pet opens within 80ms");
            Check(gate.Want(.10,true,false,true,false,false,false,false,true),"near miss starts grace");
            Check(gate.Want(.55,true,false,true,false,false,false,false,true),"grace while grazing outside");
            Check(gate.Want(.56,true,false,true,false,false,true,false),"return to corridor resets leave");
            Check(gate.Want(3,true,false,true,false,false,true,false),"crossing card gaps has no time limit");
            Check(gate.Want(3.30,true,false,true,false,false,false,false),"leave now");
            Check(gate.Want(3.42,true,false,true,false,false,false,false),"allow far reversal");
            Check(!gate.Want(3.44,true,false,true,false,false,false,false),"far exit triggers before 140ms");
            Check(!gate.Want(4,false,false,true,false,true,true,false) && gate.Want(4.043,false,false,true,false,true,true,false),"chip opens within 43ms");
            gate.Announce(5);
            Check(gate.Want(7.2,true,false,true,false,false,false,false),"fresh reply gets protected reading time");
            Check(gate.Want(7.3,true,false,true,false,true,true,false) && !gate.Reading,"reading timer yields to pointer");
            gate.Want(7.4,true,false,true,false,false,false,false);
            Check(!gate.Want(7.55,true,false,true,false,false,false,false),"reading ends quickly after mouse leaves");
            Check(gate.Want(10,true,false,true,false,false,false,true) && gate.Want(90,true,false,true,false,false,false,true),"never closes during press");
            Check(gate.Want(110,true,true,true,false,false,false,false),"fixed panel stays open");
            gate.Reset(true);
            Check(!gate.Want(120,false,false,true,true,false,true,false) && !gate.Want(122,false,false,true,true,false,true,false),"close cannot reopen under a stationary pointer");
            gate.Want(123,false,false,true,false,false,false,false);
            Check(!gate.Suppressed,"rearms after leaving");
            Check(!gate.Want(127,false,false,false,true,false,true,false) && !gate.Want(130,false,false,false,true,false,true,false),"click-only mode");
            foreach(int dpi in new[]{1,2,3}){
                var body=new Rectangle(230*dpi,316*dpi,93*dpi,144*dpi);
                var box=new Rectangle(0,20*dpi,332*dpi,247*dpi);
                bool inside=true;
                for(int i=0;i<=80;i++){
                    float f=i/80f;
                    var m=new Point((int)((279*(1-f)+13*f)*dpi),(int)((385*(1-f)+262*f)*dpi));
                    if(!HoverIntent.Safe(m,body,box,dpi))inside=false;
                }
                Check(inside,"diagonal approach to leftmost card @"+dpi);
                Check(HoverIntent.Safe(new Point(336*dpi,254*dpi),body,box,dpi) && !HoverIntent.Safe(new Point(371*dpi,34*dpi),body,box,dpi),"bounded side halo @"+dpi);
                Check(HoverIntent.Safe(new Point(225*dpi,492*dpi),body,new Rectangle(30*dpi,515*dpi,332*dpi,160*dpi),dpi),"inverted corridor @"+dpi);
            }
        }
        static void Messages()
        {
            var prefs=new Prefs();
            var inbox=new Inbox();
            var clock=new ClockState(prefs);
            var w=new Entry{Mode=ActionKind.Working,Title="重构列表",Step="编辑文件",Id="1",Started=WorkTracker.Now-133000,Changes=2,Commands=3,Order=1};
            var a=new Entry{Mode=ActionKind.Waiting,Title="确认主题",Preview="保留雾白吗？",Id="2",Approval=true,Order=2};
            var b=new Entry{Mode=ActionKind.Finished,Title="调整预览",Preview="渲染已完成",Id="3",Order=3};
            var c=new Entry{Mode=ActionKind.Failed,Title="检查测试",Id="4",Order=4};
            using(var glass=new Glass(prefs,inbox,clock)){
                Check(!glass.ShowClosed,"no idle billboard");
                inbox.Update(new WorkInfo{Online=true,Mode=ActionKind.Working,Entries=new[]{w},Active=1});
                Check(glass.ShowClosed && glass.Hint && glass.Width==40,"single quiet hint");
                prefs.ActivityDisplay=1;
                Check(glass.ShowClosed && glass.Head=="编辑文件" && Glass.Details(w).Contains("2 次改动"),"opt-in progress uses step, title, counts");
                prefs.ActivityDisplay=0;
                inbox.Update(new WorkInfo{Online=true,Mode=ActionKind.Reviewing,Entries=new[]{w,new Entry{Mode=ActionKind.Reviewing,Id="x"}},Active=2});
                Check(glass.Hint && glass.Width==52 && glass.ClosedHeight==24,"count for multiple background tasks");
                inbox.Update(new WorkInfo{Online=true,Mode=ActionKind.Waiting,Entries=new[]{w,b,c,a},Waiting=1,Active=2});
                Check(glass.ShowClosed && glass.Lead==a && glass.Head=="需要批准" && inbox.AttentionCount==3,"approval first, simultaneous results counted");
                Check(glass.FirstHeight==62 && !glass.HasPreview,"message content opt-in");
                prefs.ShowPreviews=true;
                Check(glass.FirstHeight==62 && glass.HasPreview,"first-line mode does not enlarge the card");
                prefs.Titles=false;
                Check(!glass.HasPreview && !glass.CompactName.Contains(a.Title),"private mode covers all displays");
                prefs.ActivityDisplay=2;
                Check(!glass.ShowClosed,"on-demand mode suppresses alerts");
                clock.Begin(25);
                Check(glass.ShowClosed && glass.Head=="专注" && glass.CompactName.Contains(":"),"explicit timer does not leak private alerts");
                clock.Cancel();prefs.ActivityDisplay=0;
                inbox.Clear();Check(glass.ShowClosed && inbox.AttentionCount==1 && inbox.Rows.Count==2,"clear only final results");
                inbox.Update(new WorkInfo{Online=true,Mode=ActionKind.Rest,Recent=new[]{b}});
                Check(!glass.ShowClosed && glass.Lead==null && !glass.HasPreview && glass.CompactName=="Codex","no historical title reflected in the default state");
                Check(glass.Hit(250,46,0)==Glass.NewWeb && glass.Hit(60,46,0)==Glass.NewChat,"recent chats never displace new chat buttons by default");
                Check(glass.Hit(180,16,0)==Glass.History && glass.Hit(230,16,0)==Glass.Pin,"empty inbox separates history from pin");
                glass.ShowHistory=true;
                Check(glass.Cards.Count==1 && glass.Cards[0].Historical && !b.Historical && glass.Lead==null,"history is available without exposing titles on the chip");
                Check(glass.Hit(75,44,0)==0 && glass.Hit(230,44,0)==Glass.History,"history supports opening and collapse, never acknowledgement");
                b.Changed++;
                inbox.Update(new WorkInfo{Online=true,Mode=ActionKind.Finished,Entries=new[]{w,a,b},Recent=new[]{b,c},Successes=1,Waiting=1});
                clock.Note("休息一下",5);glass.ResultOnly=true;
                Check(glass.Lead==b && glass.Cards.Count==1 && glass.Head=="新回复" && !glass.Timed && !glass.ShowClosed,"fullscreen shows only a new completion despite other activity and a timer");
                Check(glass.Hit(230,16,0)!=Glass.Pin && glass.Hit(200,43,0)!=Glass.History && glass.Hit(257,16,0)==Glass.Close && glass.Hit(257,43,0)==Glass.ClearRow,"fullscreen allows close and acknowledgement without history or pin");
                inbox.Read(b);
                Check(glass.Cards.Count==0 && glass.Lead==null && glass.Hit(56,42,0)==Glass.Nothing,"last fullscreen acknowledgement cannot turn into launch actions");
                clock.Dismiss();
            }
            Check(Inbox.NewTarget(false)=="codex://threads/new" && Inbox.NewTarget(true)=="https://chatgpt.com/","new Codex and ChatGPT destinations");
            long now=WorkTracker.Now;clock.LastStand=now-45*60000;
            Check(clock.Check(now) && clock.Standing && !clock.Check(now+1),"stand once per interval");
            Check(!clock.Check(now+23000) && !clock.Standing,"stand hint fades without stealing focus");
            prefs.StandMinutes=0;clock.LastStand=now-3600000;
            Check(!clock.Check(now+25000),"standing reminder off");
            Check(Inbox.ShortName(new Entry{Id="10101010-1234-5678-9abc-aaabbbccddee",Title="私密"},false)=="对话 DDEE","anonymized but distinguishable");
        }
        static void Placement()
        {
            var tight=new Rectangle(0,0,1440,700);
            var foot=new Point(1300,490);
            var left=Island.Place(tight,foot,320,1.5f,534,396,236);
            Check(left.X+534<foot.X-120 && tight.Contains(new Rectangle(left,new Size(534,396))),"use the side if vertical room is tight");
            var right=Island.Place(tight,new Point(150,490),320,1.5f,534,396,236);
            Check(right.X>270 && tight.Contains(new Rectangle(right,new Size(534,396))),"mirror side placement on the left edge");
            var above=Island.Place(tight,new Point(720,230),200,1.5f,534,396,236);
            Check(above.Y>=230 && above.Y+396<=700,"opens below near top edge");
            foreach(var area in new[]{new Rectangle(0,0,3840,2080),new Rectangle(0,0,1366,728),new Rectangle(-1920,-670,1920,1040),new Rectangle(0,0,800,560)}){
                foreach(float dpi in new[]{1f,1.25f,1.5f,1.75f,2f,2.5f,3f}){
                    bool ok=true;
                    foreach(int x in new[]{area.Left+68,area.Right-108,area.Left+area.Width/2})
                    foreach(int y in new[]{area.Top+207,area.Bottom-31,area.Top+area.Height/2}){
                        float scale;
                        var r=SettingsFlyout.Place(area,new Point(x,y),(int)(132*dpi),dpi,out scale);
                        if(!area.Contains(r) || r.Height<=0 || r.Width<=0 || scale>dpi)ok=false;
                        if(dpi==2 && area.Width==3840 && x==3732 && y==2049)
                            Check(r.Right<=x-100 && r.Height==990,"right edge @200%, pet remains unobstructed");
                    }
                    Check(ok,"all edges "+area.Width+" @"+dpi);
                }
            }
        }
        static void IslandBehavior()
        {
            var p=new Prefs();
            var tracker=new Inbox();
            var clock=new ClockState(p);
            var motion=new Motion();
            var item=new Entry{Mode=ActionKind.Working,Title="同步代码",Id="work"};
            var reply=new Entry{Mode=ActionKind.Finished,Title="输出预览",Id="finished"};
            var next=new Entry{Mode=ActionKind.Failed,Title="检查导出",Id="failed"};
            var talk=new WorkInfo{Online=true,Mode=ActionKind.Working,Active=1,Entries=new[]{item}};
            tracker.Update(talk);
            var bounds=SystemInformation.VirtualScreen;
            var area=new Rectangle(bounds.Left-5500,bounds.Top-1200,3840,2080);
            var foot=new Point(area.Right-108,area.Bottom-31);
            var head=new Point(foot.X,foot.Y-150);
            var far=Point.Empty;
            using(var ui=new Island(tracker,p,clock,motion,()=>{},()=>{},()=>{}))
            {
                double t=0;
                Action<int,Point> step=(frames,cursor)=>{
                    for(int i=0;i<frames;i++){ui.Update(t,.016,cursor,area,foot,272,2,false,false);t+=.016;Application.DoEvents();}
                };
                step(40,far);Check(ui.Presenting && ui.Hint && !ui.Open && ui.Face.ActualBounds.Width==120,"40 dp quiet glass hint");
                step(60,head);Check(ui.Presenting && ui.Open && !ui.Held && area.Contains(ui.Face.ActualBounds),"pet hover expands at display edge");
                var f=ui.Face.ActualBounds;
                Point route=new Point(f.Left+44,f.Bottom-24);
                step(130,route);Check(ui.Open,"empty bottom margin will not dismiss");
                step(6,far);Check(ui.Open,"brief accidental leave will not dismiss");
                step(45,far);Check(!ui.Open && ui.Presenting && ui.Hint,"unattended task returns to activity hint");
                ui.Pin(true);step(130,far);Check(ui.Open && ui.Held,"fixed by user");
                ui.Pin(false);step(150,head);Check(!ui.Open,"close is respected over pet");
                step(10,far);
                talk.Entries=new[]{item,reply};talk.Revision++;
                tracker.Update(talk);
                step(10,far);Check(ui.Presenting && !ui.Open,"historical reply is not announced");
                ui.Arrived(t);step(55,far);Check(ui.Presenting && ui.Open && !ui.Held && ui.Intent.Reading,"automatic reveal on arrival");
                step(300,far);Check(ui.Open,"automatic reveal allows reading for six seconds");
                step(68,far);Check(!ui.Open && ui.Presenting,"after timeout only unread chip remains");
                p.RevealResults=false;ui.Arrived(t);step(40,far);Check(!ui.Open,"respect disabled reveal");
                p.RevealResults=true;p.ActivityDisplay=2;ui.Arrived(t);step(40,far);Check(!ui.Open && !ui.Presenting,"on-demand suppresses automatic reveal");
                p.ActivityDisplay=0;
                ui.Peek();step(36,head);Check(!ui.Held && ui.Open,"single click is always temporary");
                var thumb=new Point(ui.Face.ActualBounds.Left+(Glass.Pad+Glass.ExpandedW-46)*2,ui.Face.ActualBounds.Top+(Glass.Pad+4+18)*2);
                ui.Press(thumb);ui.Release(thumb);step(40,far);Check(ui.Held && ui.Open,"only explicit pushpin locks");
                ui.Press(thumb);ui.Release(thumb);step(48,far);Check(!ui.Held && !ui.Open,"unpin and leave");
                ui.Arrived(t);step(44,far);step(6,head);step(48,far);Check(!ui.Open,"no residual 6s dwell after handoff");
                ui.Pin(true);step(60,far);
                Point tick=new Point(ui.Face.ActualBounds.Left+(Glass.Pad+Glass.ExpandedW-20)*2,ui.Face.ActualBounds.Top+(Glass.Pad+4+44)*2);
                Check(ui.Face.ActualBounds.Width==592 && ui.Face.ActualBounds.Height==292,"exact post-transition DWM bounds");
                Check(ui.Item(tick)==Glass.ClearRow,"precise acknowledge hit at 200%");
                ui.Press(tick);
                talk.Entries=new[]{item,reply,next};talk.Revision++;tracker.Update(talk);
                ui.Release(tick);Check(tracker.AttentionCount==2,"inbound reorder cannot acknowledge a different result");
                step(50,far);
                tick=new Point(ui.Face.ActualBounds.Left+(Glass.Pad+Glass.ExpandedW-20)*2,ui.Face.ActualBounds.Top+(Glass.Pad+4+44)*2);
                ui.Press(tick);ui.Release(tick);
                Check(tracker.Errors==0 && tracker.Fresh==1 && tracker.Rows.Contains(item),"acknowledge exactly one result");
                ui.Reset();step(50,far);Check(!ui.Open && !ui.Held,"resets after drag");
                ui.Apply(true);ui.Update(t,.016,head,area,foot,272,2,true,false);
                Check(!ui.Native && (Win.GetWindowLong(ui.Face.Handle,-20)&Win.WS_EX_TRANSPARENT)!=0,"passthrough removes backdrop window");
                Check(!SystemInformation.VirtualScreen.IntersectsWith(ui.Face.ActualBounds) && ui.Errors==0,"isolated display with zero window errors");
            }
        }
        [STAThread] static int Main(){
            Win.Init();Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
            Hover();Messages();Placement();IslandBehavior();
            Console.WriteLine("Checks="+n+" failures="+fail);return fail==0?0:1;
        }
    }
}
