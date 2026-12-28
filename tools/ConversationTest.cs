using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Windows.Forms;

namespace Rossi
{
    internal static class ConversationTest
    {
        static int n,failed;
        static void Check(bool pass,string label){
            n++;if(!pass)failed++;
            Console.WriteLine((pass?"PASS ":"FAIL ")+label);
        }
        static WorkInfo Cases(int count){
            var entries=new Entry[count];
            string[] names={"核对清单和交付日期","整理桌面布局","准备下周的读书笔记","检查主题与按钮","备份项目文件","核对窗口尺寸","整理快捷键","草拟日程"};
            for(int i=0;i<count;i++){
                entries[i]=new Entry{Id="sample-"+i,Order=i,Title=names[i%names.Length]+(i<names.Length?"":" · "+(i+1)),
                    Changed=WorkTracker.Now-60000*(i+1),Started=WorkTracker.Now-60000*(i+3),Mode=i<2?ActionKind.Finished:ActionKind.Working,
                    Step="编辑文件",Changes=i==2?11:0,Commands=i==2?45:0};
            }
            return new WorkInfo{Online=true,Active=Math.Max(0,count-2),Mode=ActionKind.Working,Entries=entries};
        }
        static void Draw(Glass g,string name,int scroll,int hot){
            using(var bmp=new Bitmap((Glass.ExpandedW+2*Glass.Pad)*2,(g.FullHeight+2*Glass.Pad+4)*2,PixelFormat.Format32bppPArgb))
            using(var drawing=Graphics.FromImage(bmp)){
                g.Paint(drawing,Glass.ExpandedW,g.FullHeight,1,2,scroll,hot,false,0);
                bmp.Save("QA/Buttons/"+name+".png",ImageFormat.Png);
            }
        }
        static void Refresh(){
            var a=Cases(5);
            Func<WorkInfo> clone=()=>{
                var x=Cases(5);
                for(int i=0;i<5;i++){
                    x.Entries[i].Started=a.Entries[i].Started;
                    x.Entries[i].Changed=a.Entries[i].Changed;
                }
                return x;
            };
            Check(Host.SameDisplay(a,clone()),"equivalent publications do not redraw");
            var b=clone();b.Entries[3].Step="查找资料";
            Check(!Host.SameDisplay(a,b),"step-only update");
            b=clone();b.Entries[0].Changed++;
            Check(!Host.SameDisplay(a,b),"new completion in the same conversation");
            b=clone();b.Entries[2].Commands++;
            Check(!Host.SameDisplay(a,b),"counter-only update");
            b=clone();b.Entries[2].Approval=true;
            Check(!Host.SameDisplay(a,b),"approval change");
            b=clone();b.Entries[1].Title="刚刚改名";
            Check(!Host.SameDisplay(a,b),"title-only update");
            b=clone();a.Recent=new[]{a.Entries[0]};b.Recent=new[]{b.Entries[0].AsRecent()};
            Check(!Host.SameDisplay(a,b),"history-only update");
        }
        static void SizeChecks(){
            foreach(var display in new[]{new Rectangle(0,0,3840,2080),new Rectangle(-1920,-200,1920,1040),
                     new Rectangle(-800,0,800,560),new Rectangle(0,0,1366,728),new Rectangle(0,0,1080,3840),new Rectangle(0,0,7680,8640)}){
                foreach(float dpi in new[]{1f,1.25f,1.5f,1.75f,2f,2.5f,3f}){
                    bool fits=true;
                    var s=Math.Min(dpi,(display.Width-10f)/(Glass.ExpandedW+29));
                    foreach(int x in new[]{display.Left+100,display.Right-100,display.Left+display.Width/2})
                    foreach(int y in new[]{display.Top+200,display.Bottom-25,display.Top+display.Height/2}){
                        var foot=new Point(x,y);
                        int rows=Island.Capacity(display,foot,180,s);
                        int height=2+rows*Glass.RowH;
                        int w=(int)Math.Ceiling((Glass.ExpandedW+20)*s);
                        int h=(int)Math.Ceiling((height+24)*s);
                        Point pt=Island.Place(display,foot,180,s,w,h,height);
                        if(rows<1 || (height+30)*s>4096 || !display.Contains(new Rectangle(pt,new Size(w,h))))fits=false;
                    }
                    Check(fits,"display fit "+display.Width+"x"+display.Height+" at "+dpi);
                }
            }
        }
        static void Live(){
            var bounds=SystemInformation.VirtualScreen;
            var area=new Rectangle(bounds.Left-5500,bounds.Top-1200,3840,2080);
            var foot=new Point(area.Right-108,area.Bottom-31);
            var prefs=new Prefs{Dark=true};
            var box=new Inbox();var work=Cases(5);box.Update(work);
            var clock=new ClockState(prefs);
            using(var ui=new Island(box,prefs,clock,new Motion(),()=>{},()=>{},()=>{})){
                double t=0;
                Action<int> step=frames=>{
                    for(int j=0;j<frames;j++){
                        ui.Update(t,.016,Point.Empty,area,foot,300,2,false,false);t+=.016;
                        Application.DoEvents();
                    }
                };
                ui.Apply(false);ui.Pin(true);step(65);
                Check(ui.VisibleRows==5 && ui.ScrollLimit==0 && area.Contains(ui.Face.ActualBounds),"all five in the actual 200% layered window");
                Func<int,int,Point> at=(x,y)=>new Point(ui.Face.ActualBounds.Left+(x+Glass.Pad)*2,ui.Face.ActualBounds.Top+(y+Glass.Pad+4)*2);
                Check(ui.Item(at(20,274))==4,"last card remains clickable");
                Check(ui.Item(at(20,65))==Glass.Nothing,"gap never opens a chat");
                Check(ui.BackdropContains(at(70,90)) && ui.BackdropContains(at(70,275)),"shared background covers the second and final rows");
                Check(!ui.BackdropContains(at(70,125)) && !ui.BackdropContains(at(7,130)),"gaps and rounded corners are excluded");
                ui.Wheel(-120);Check(ui.Scroll==0,"wheel on a short list is harmless");
                box.Update(work=Cases(61));step(24);
                Check(ui.VisibleRows==16 && ui.ScrollLimit==45 && area.Contains(ui.Face.ActualBounds),"long list fits 16 rows at 3840 by 2080, 200%");
                Check(ui.Face.Surface.Size.Height<4096 && ui.Native,"bounded layered bitmap and native surfaces");
                Check(ui.BackdropContains(at(70,935)) && !ui.BackdropContains(at(70,906)),"extended backdrop excludes gap before last row");
                ui.Wheel(-30);ui.Wheel(-30);ui.Wheel(-60);
                Check(ui.Scroll==1,"high-resolution wheel deltas accumulate");
                ui.Wheel(-360);Check(ui.Scroll==4,"ordinary wheel steps advance rows");
                ui.Wheel(12000);Check(ui.Scroll==0,"wheel cannot wrap above first");
                ui.Wheel(-12000);Check(ui.Scroll==45 && ui.Item(at(80,932))==60,"last conversation reachable without wrap");
                ui.Wheel(-120);Check(ui.Scroll==45,"does not wrap below last");
                var bottom=at(281,950);
                Check(ui.Item(bottom)==Glass.TrackBar,"drag starts on the thumb");
                ui.Press(bottom);ui.DragScroll(at(281,-40));ui.Release(at(281,-40));
                Check(ui.Scroll==0,"drag from last to first without a click target");
                ui.Press(at(281,932));ui.Release(at(281,932));
                Check(ui.Scroll==45,"click rail jumps to end");
                ui.Wheel(2400);
                var top=box.Cards[ui.Scroll].Id;
                var more=new Entry[work.Entries.Length+1];
                Array.Copy(work.Entries,more,work.Entries.Length);
                more[more.Length-1]=new Entry{Id="new",Mode=ActionKind.Waiting};
                work.Entries=more;box.Update(work);step(2);
                Check(ui.Scroll==26 && box.Cards[ui.Scroll].Id==top,"new arrivals preserve the scrolled reading position");
                box.Update(Cases(2));step(2);
                Check(ui.Scroll==0 && ui.VisibleRows==2 && ui.Item(at(281,38))==Glass.Nothing,"list shrink removes scrollbar and clamps position");
                ui.Reset();
                work=Cases(5);work.Recent=new[]{work.Entries[0],new Entry{Id="old",Mode=ActionKind.Finished,Title="不主动展开的历史"}};
                box.Update(work);ui.Arrived(t);step(42);
                Check(ui.VisibleRows==5,"automatic result shows only live or unread entries");
                ui.Pin(true);ui.Wheel(-120);step(4);
                Check(ui.VisibleRows==5 && ui.Item(at(230,342))==Glass.Nothing,"pin and wheel never reveal old conversations");
                Action<int,int> click=(x,y)=>{Point p=at(x,y);ui.Press(p);ui.Release(p);step(3);};
                click(200,43);
                Check(ui.VisibleRows==6 && ui.Item(at(230,342))==5,"explicit history control reveals a distinct recent entry");
                click(200,43);
                Check(ui.VisibleRows==5,"history can be collapsed with one click");
                click(200,43);ui.Pin(false);step(48);ui.Pin(true);step(48);
                Check(ui.VisibleRows==5,"close and reopen starts with ongoing and unread only");
                click(200,43);ui.Arrived(t);step(3);
                Check(ui.VisibleRows==5 && ui.Held,"a new alert restores live rows without losing the pin");
                click(255,43);box.Update(work);step(4);
                Check(ui.VisibleRows==4 && box.Fresh==1 && box.Recent.Count==2,"acknowledgement survives refresh and removes the row from view");
                ui.Clear();step(4);
                Check(ui.VisibleRows==3 && box.Fresh==0 && box.Rows[0].Mode==ActionKind.Working,"bulk clear preserves ongoing conversations");
                work.Entries[0].Changed++;box.Update(work);step(4);
                Check(ui.VisibleRows==4 && box.Fresh==1 && box.Recent.Count==1,"a new result from an acknowledged conversation resurfaces");
                work.Entries=new[]{work.Entries[0]};work.Active=0;box.Update(work);step(4);
                click(255,43);step(40);
                Check(!ui.Held && !ui.Open && !ui.Presenting && box.Rows.Count==0,"last acknowledgement closes safely even when pinned");
                ui.Pin(true);step(50);
                Check(ui.VisibleRows==1 && ui.Item(at(64,45))==Glass.NewChat && ui.Item(at(200,45))==Glass.NewWeb,"empty inbox keeps both launch actions");
                click(180,15);
                Check(ui.VisibleRows==2 && ui.Item(at(68,94))==1,"explicit history remains accessible with an empty inbox");
                click(230,43);
                Check(ui.VisibleRows==1 && ui.Item(at(64,45))==Glass.NewChat,"closing history restores empty inbox");
                work=Cases(20);
                work.Recent=new Entry[50];
                for(int i=0;i<50;i++)work.Recent[i]=new Entry{Id="past-"+i,Mode=ActionKind.Stopped};
                box.Update(work);step(3);ui.Wheel(-12000);
                Check(ui.Scroll==4 && ui.ScrollLimit==4,"scrolling to the end cannot expose 50 old conversations");
                click(230,43);
                Check(ui.Scroll==20 && ui.ScrollLimit==54,"opening history jumps to its first row on a crowded screen");
                ui.Wheel(-12000);
                Check(ui.Item(at(40,935))==69 && ui.Item(at(230,43))==Glass.History,"last history item and collapse remain accessible");
                click(230,43);
                Check(ui.Scroll==0 && ui.ScrollLimit==4,"closing long history returns to the top of the active list");
                ui.Reset();box.Update(Cases(110));ui.Pin(true);step(50);
                ui.ScrollBy(94);step(5);
                Check(ui.Item(at(45,935))==109,"index above 100 can be reached");
                Check(ui.Errors==0 && !SystemInformation.VirtualScreen.IntersectsWith(ui.Face.ActualBounds),"all samples are offscreen and error-free");
            }
        }
        [STAThread] static int Main(){
            Win.Init();Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
            var prefs=new Prefs{Dark=true};
            var box=new Inbox();var work=Cases(5);
            box.Update(work);
            using(var g=new Glass(prefs,box,new ClockState(prefs))){
                Check(g.ShowRows==5 && g.MaxScroll==0,"five conversations expand without a pager");
                Check(g.Hit(206,43,0)==0,"former arrow area belongs to the first conversation");
                Check(g.Hit(245,44,0)==Glass.ClearRow,"separate acknowledgement remains available");
                Check(Glass.Details(work.Entries[2]).Contains("编辑文件"),"step still shown when both counters are nonzero");
                Check(g.Caption(work.Entries[2]).Contains("编辑文件") && g.Caption(work.Entries[2]).Contains("45"),"caption retains live status and both counts");
                work.Recent=new[]{work.Entries[0],new Entry{Id="past",Mode=ActionKind.Finished,Title="旧对话"}};
                box.Update(work);
                g.Pinned=true;
                Draw(g,"ink-chats",0,0);
                prefs.Dark=false;Draw(g,"mist-chats",0,0);prefs.Dark=true;
                Check(g.Cards.Count==5 && box.Cards.Count==6 && box.Cards[5].Historical,"recent chats are opt-in");
                Check(g.Hit(200,43,0)==Glass.History && g.Hit(255,43,0)==Glass.ClearRow,"separate history and acknowledge targets");
            }
            var mixed=Cases(7);
            mixed.Successes=1;mixed.Active=1;
            mixed.Recent=mixed.Entries;
            for(int i=1;i<6;i++)mixed.Recent[i].Mode=i==3?ActionKind.Stopped:ActionKind.Finished;
            var running=mixed.Recent[6];running.Commands=17;running.Step="已执行命令";
            mixed.Entries=new[]{mixed.Recent[0],running};
            Array.Resize(ref mixed.Recent,6);
            box=new Inbox();box.Update(mixed);
            using(var g=new Glass(prefs,box,new ClockState(prefs))){
                Check(g.ShowRows==2 && box.Recent.Count==5 && box.Fresh==1,"seven chats collapse to one active and one unread");
                Check(g.Caption(running)=="已执行 17 条命令","no duplicate command count");
                Draw(g,"chat-inbox",0,Glass.Nothing);
                g.ResultOnly=true;
                Check(g.ShowRows==1 && g.Lead==mixed.Entries[0],"only the new completion overlays the foreground app");
                Draw(g,"chat-result",0,Glass.Nothing);
            }
            box.Update(Cases(30));prefs.Dark=false;
            using(var gs=new Glass(prefs,box,new ClockState(prefs))){
                gs.Capacity=7;
                Draw(gs,"chat-scroll",8,Glass.TrackBar);
                Check(gs.Thumb(0).Top==gs.Rail.Top && Math.Abs(gs.Thumb(gs.MaxScroll).Bottom-gs.Rail.Bottom)<.01f,"thumb spans the exact range");
                gs.Capacity=1;
                Check(gs.MaxScroll==29 && gs.OffsetAt(99,5)==29,"a one-row work area still allows navigation");
            }
            Refresh();SizeChecks();Live();
            Console.WriteLine("Checks="+n+" failures="+failed);
            return failed==0?0:1;
        }
    }
}
