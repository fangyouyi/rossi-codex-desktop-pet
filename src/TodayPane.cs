using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Interop;
using System.Windows.Threading;
using Rectangle=System.Drawing.Rectangle;
using Pnt=System.Drawing.Point;

namespace Rossi
{
    // The desktop view owns no task model or focus deadline. Edits are sent
    // to DeskStore and the existing clock on the pet thread respectively.
    internal sealed class TodayPane:DeskSurface
    {
        internal const int W=282;
        readonly DeskOptions options;
        readonly DeskCommand command;
        readonly Action<bool,string> open;
        readonly Action<string,string> toggle;
        readonly Action update;
        readonly DispatcherTimer tick=new DispatcherTimer();
        readonly DispatcherTimer moved=new DispatcherTimer();
        DeskBridge.Config cfg;
        DeskBook book;
        bool choosing,live,placing,eco;
        int spotX,spotY;
        double targetHeight;
        TextBlock digits;
        Border bar;
        ScrollViewer tasks;
        List<string> previousOrder=new List<string>();
        string stamp="";
        internal bool Running {get{return cfg!=null && (cfg.FocusUntil>0 || cfg.PausedMs>0);}}
        internal string ClockText {get{return digits==null?"":digits.Text;}}
        internal TodayPane(DeskOptions view,DeskBridge.Config state,bool test,DeskCommand run,Action<bool,string> edit,
            Action<string,string> check,Action changed):base(state.Black,test,state.Economy,null){
            options=view;command=run;open=edit;toggle=check;update=changed;
            Title="洛茜 · 今天";ShowActivated=false;Topmost=options.PinToday;Width=W;Height=144;
            SourceInitialized+=(s,e)=>{
                IntPtr handle=new WindowInteropHelper(this).Handle;
                Win.SetWindowLong(handle,-20,Win.GetWindowLong(handle,-20)|Win.WS_EX_NOACTIVATE|Win.WS_EX_TOOLWINDOW);
            };
            tick.Interval=TimeSpan.FromSeconds(1);
            tick.Tick+=(s,e)=>RefreshClock();
            IsVisibleChanged+=(s,e)=>{
                if(IsVisible)RefreshClock();
                else {tick.Stop();if(moved.IsEnabled)SavePlace();}
            };
            moved.Interval=TimeSpan.FromMilliseconds(260);
            moved.Tick+=(s,e)=>SavePlace();
            LocationChanged+=(s,e)=>{
                if(live && !placing && IsVisible && !fixture){moved.Stop();moved.Start();}
            };
            Closing+=(s,e)=>{if(live && moved.IsEnabled)SavePlace();tick.Stop();moved.Stop();live=false;};
        }
        void SavePlace(){
            moved.Stop();
            if(!live || fixture || placing)return;
            Win.Bounds rect;
            if(!Win.GetWindowRect(new WindowInteropHelper(this).Handle,out rect))return;
            if(rect.left==spotX && rect.top==spotY)return;
            options.TodayX=spotX=rect.left;
            options.TodayY=spotY=rect.top;
            if(!options.Save())command(DeskAction.Error);
        }
        void Remember(){
            if(!options.Save())command(DeskAction.Error);
            update();
        }
        void Locate(){
            if(moved.IsEnabled)SavePlace();
            var area=cfg.Area;
            var dpi=cfg.Dpi;
            int gap=(int)(16*dpi);
            int left=options.TodayX??(area.Right-(int)(W*dpi)-gap);
            int top=options.TodayY??(area.Top+gap);
            if(!fixture && options.TodayX.HasValue && options.TodayY.HasValue){
                var monitor=System.Windows.Forms.Screen.FromPoint(new Pnt(left,top));
                if(monitor.Bounds.Contains(left,top))area=monitor.WorkingArea;
            }
            placing=true;
            try{
                PresentNear(area,cfg.Foot,dpi,W,targetHeight,0,left,top);
                Win.Bounds rect;
                if(Win.GetWindowRect(new WindowInteropHelper(this).Handle,out rect)){spotX=rect.left;spotY=rect.top;}
                live=true;
            }finally{placing=false;}
        }
        internal void Update(DeskBook model,DeskBridge.Config state,bool force=false){
            var now=DateTime.Now;
            var items=model.ListDay(now.Date);
            string day=DeskBook.DateKey(now);
            if(state.FocusUntil>0 || state.PausedMs>0 || options.FoldToday)choosing=false;
            var next=day+"|"+state.Black+"|"+state.Economy+"|"+state.ClockStamp+
                "|"+options.FoldToday+"|"+options.PinToday+"|"+choosing+"|"+items.FindAll(t=>t.IsDue(now)).Count;
            bool geometry=cfg==null || state.Area!=cfg.Area || Math.Abs(state.Dpi-cfg.Dpi)>.001;
            cfg=state;
            if(dark!=state.Black || eco!=state.Economy || !live){
                eco=state.Economy;animations=Motion(eco);
                PaintTheme(state.Black);ApplyMaterial(eco);
            }
            if(!force && book==model && stamp==next){
                if(!IsVisible || geometry)Locate();
                return;
            }
            double offset=tasks==null || !stamp.StartsWith(day,StringComparison.Ordinal)?0:tasks.VerticalOffset;
            double before=targetHeight;
            book=model;stamp=next;Topmost=options.PinToday;
            light.Clear();actions.Clear();Root.Children.Clear();bar=null;digits=null;tasks=null;
            bool compact=options.FoldToday;
            int lines=Math.Min(4,items.Count);
            int listH=lines*33;
            int focusH=choosing?122:41;
            targetHeight=compact?52:52+listH+focusH+56;
            var grid=Put(Root,GridOf("*",compact?"*":"46 "+listH+" 6 "+focusH+" *"));
            grid.Margin=M(12,0,12);
            int done=items.FindAll(t=>t.Checked(day)).Count;
            var head=Put(grid,GridOf(compact?"A * 101 29":"A * 28 28 28 28","*"));
            head.Background=Brushes.Transparent;head.Margin=M(0,0,-4);
            DragRegion(head);
            var label=Row();label.Margin=M(5,0,7);
            label.Children.Add(Txt("今天",16,fg,true));
            var progress=Txt(items.Count>0?done+" / "+items.Count:now.ToString("M 月 d 日"),11.8,sub);
            progress.Margin=M(9,2);label.Children.Add(progress);
            var title=Put(head,ActionButton("openToday","查看今天",label,()=>open(false,null)));
            title.Height=32;title.ToolTip="查看每日任务";
            if(!compact){
                Put(head,Tool("addToday","添加任务","plus",()=>open(true,null),fg,28,17),2);
                Put(head,Tool("pinToday",options.PinToday?"取消置顶":"置顶","pin",()=>{
                    options.PinToday=!options.PinToday;Remember();
                },options.PinToday?warning:sub,28,15,options.PinToday?chosen:null),3);
                Put(head,Tool("hideToday","收起桌面任务","x",()=>{options.ShowToday=false;Remember();},sub,28,16),5);
            }
            Put(head,Tool("foldToday",compact?"展开":"折叠",compact?"down":"up",()=>{
                choosing=false;options.FoldToday=!options.FoldToday;Remember();
            },sub,28,15),compact?3:4);
            if(compact){
                Put(head,FocusRow(true),2);
            }else{
                if(lines>0){
                    var panel=new StackPanel();
                    tasks=Put(grid,Scroll(panel),0,1);
                    int i=0;
                    foreach(var item in items){
                        var line=TaskRow(item,i,day,now);
                        int was=animations && items.Count<72?previousOrder.IndexOf(item.Id):-1;
                        if(was>=0 && i!=was && Math.Abs(i-was)<=5 && before==targetHeight){
                            var travel=new TranslateTransform();line.RenderTransform=travel;
                            travel.BeginAnimation(TranslateTransform.YProperty,new DoubleAnimation((was-i)*33,0,Ms(188)){
                                EasingFunction=new CubicEase{EasingMode=EasingMode.EaseOut},FillBehavior=FillBehavior.Stop});
                            line.BeginAnimation(OpacityProperty,new DoubleAnimation(.47,1,Ms(164)){FillBehavior=FillBehavior.Stop});
                        }
                        panel.Children.Add(line);i++;
                    }
                    if(offset>0)tasks.ScrollToVerticalOffset(offset);
                }
                Put(grid,FocusRow(false),0,3);
                var launch=Put(grid,GridOf("72 6 * 6 89","*"),0,4);launch.Margin=M(0,2,0,6);
                var titleText=Txt("提示词",12.3,fg,true);titleText.HorizontalAlignment=HorizontalAlignment.Center;
                var primary=Put(launch,ActionButton("prompts","打开提示词",titleText,()=>command(DeskAction.Prompts),solid,11));
                primary.Height=34;Lip((Border)primary.Content);
                Put(launch,Launcher("newCodex","Codex",()=>command(DeskAction.NewCodex)),2);
                Put(launch,Launcher("newWeb","ChatGPT",()=>command(DeskAction.NewWeb)),4);
            }
            previousOrder=items.ConvertAll(t=>t.Id);
            if(!IsVisible || geometry || before!=targetHeight)Locate();
            RefreshClock();
            if(before!=targetHeight)MoveIn(grid,0,compact?-2:3,134);
        }
        Grid TaskRow(PlanItem item,int index,string day,DateTime now){
            bool done=item.Checked(day),late=item.IsDue(now);
            var row=GridOf("29 *","33");
            var mark=TaskMark(done,late,16);
            Put(row,ActionButton("done"+index,(done?"撤销完成 ":"完成 ")+item.Title,mark,()=>toggle(item.Id,day)));
            var info=GridOf("* A","*");info.Margin=M(4,0,5);
            var label=Put(info,Txt(item.Title,13,done?dim:fg));
            if(done)label.TextDecorations=TextDecorations.Strikethrough;
            var time=Put(info,Txt(item.Time,12,late?warning:dim,late),1);time.Margin=M(9);
            var edit=Put(row,ActionButton("task"+index,item.Title,info,()=>open(false,item.Id)),1);
            edit.ToolTip=item.Title+(late?"  ·  已到时间":"");
            return row;
        }
        FrameworkElement FocusRow(bool compact){
            var holder=GridOf("*",compact?"*":choosing?"41 41 40":"41");
            var plan=cfg.Plan;
            bool skip=Running && plan.Auto && cfg.Kind!=TimerKind.Focus;
            var row=GridOf(compact?"*":!Running?"* 54 31":skip?"* 29 29 31":"* 29 31","*");
            var surface=Put(holder,new ButtonGlass(this,dark,LensKind.Soft,19,row));
            surface.Height=compact?30:39;
            surface.BorderThickness=new Thickness(.75);
            bool frozen=cfg.PausedMs>0;
            string label=Running?(ClockState.NameOf(cfg.Kind)+" "+plan.Round(cfg.Kind,cfg.CompletedFocus)).Trim():
                plan.Auto?"番茄钟 · 自动":"番茄钟";
            if(!compact && Running){
                bar=Box(frozen?dim:warning,2);
                bar.Height=2;bar.HorizontalAlignment=HorizontalAlignment.Left;bar.VerticalAlignment=VerticalAlignment.Bottom;
                bar.Margin=M(16,0,0,1);bar.IsHitTestVisible=false;Put(holder,bar);
            }
            var line=GridOf(compact?"19 *":"19 * A","*");line.Margin=compact?M(8,0,6):M(10,0,6);
            Put(line,(FrameworkElement)Icon(!Running || frozen?"play":"pause",Running && !frozen?warning:fg,compact?13:15));
            if(!compact)Put(line,Txt(label,skip?12:12.7,fg,true),1);
            digits=Put(line,Txt("",compact?12:13,Running?fg:sub,Running),compact?1:2);
            digits.HorizontalAlignment=compact?HorizontalAlignment.Center:HorizontalAlignment.Right;
            var action=Running?DeskAction.ToggleTimer:DeskAction.StartFocus;
            string description=Running?(frozen?"继续":"暂停")+label:"开始 "+plan.Focus+" 分钟专注";
            var play=Put(row,ActionButton("focus",description,line,
                ()=>command(action,action==DeskAction.StartFocus?plan:null),null,13,false,LensKind.Inset));
            play.ToolTip=description;
            if(!compact){
                Action edit=()=>{
                    if(choosing){choosing=false;Update(book,cfg,true);}
                    command(DeskAction.CustomTimer);
                };
                if(Running){
                    Put(row,Tool("customTimer","自定义下一段时长","gear",edit,sub,28,15),1);
                    if(skip)Put(row,Tool("skipBreak","跳过休息，开始专注","skip",()=>command(DeskAction.SkipBreak),fg,28,16),2);
                    Put(row,Tool("stopClock",plan.Auto?"结束整组计时":"结束计时","stop",()=>command(DeskAction.StopTimer),sub,29,14),skip?3:2);
                }else{
                    var text=Txt("自定义",12.3,fg,true);text.HorizontalAlignment=HorizontalAlignment.Center;
                    var custom=Put(row,ActionButton("customTimer","自定义番茄钟",text,edit,ink,11),1);
                    custom.Height=28;custom.ToolTip="设置时长与自动轮换";
                    Put(row,Tool("durations","快捷时长与休息",choosing?"up":"down",()=>{
                        choosing=!choosing;Update(book,cfg,true);
                    },sub,31,15),2);
                }
                if(choosing){
                    var strip=Put(holder,new Grid{Height=34,Background=Brushes.Transparent},0,1);
                    var rail=Put(strip,new ButtonGlass(this,dark,LensKind.Rail,17));
                    rail.IsHitTestVisible=false;rail.Bind(strip);
                    var optionsRow=Put(strip,new UniformGrid{Columns=3,Margin=new Thickness(3)});
                    foreach(int min in new[]{25,45,50}){
                        int n=min;
                        var name=Txt("专注 "+n+" 分",12,n==plan.Focus?fg:sub,n==plan.Focus);
                        name.HorizontalAlignment=HorizontalAlignment.Center;
                        var btn=ActionButton("set"+n,"开始专注 "+n+" 分钟",name,()=>command(DeskAction.StartFocus,plan.WithFocus(n)),null,14,false,n==plan.Focus?LensKind.Selected:LensKind.Inset);
                        ((ButtonGlass)btn.Content).SharedLight=true;btn.Margin=M(.3);
                        optionsRow.Children.Add(btn);
                    }
                    var other=Put(holder,GridOf("* 6 *","*"),0,2);
                    Put(other,Btn("startBreak","短休息 "+plan.Rest+" 分钟",
                        ()=>command(DeskAction.StartBreak,plan),false,null,32));
                    Put(other,Btn("startLongBreak","长休息 "+plan.LongRest+" 分钟",
                        ()=>command(DeskAction.StartLongBreak,plan),false,null,32),2);
                }
            }
            return holder;
        }
        // The deadline lives on the host. Only text and a two-pixel progress
        // indicator are updated each second. Nothing ticks when hidden or idle.
        void RefreshClock(){
            tick.Stop();
            if(cfg==null || digits==null)return;
            if(!Running){digits.Text=cfg.Plan.Focus+" 分钟";return;}
            long left=ClockState.RemainingMs(cfg.FocusUntil,cfg.PausedMs);
            int n=(int)((left+999)/1000);
            digits.Text=ClockState.FormatTime(n);
            if(bar!=null)bar.Width=220*ClockState.ElapsedFraction(left,cfg.TimerLength);
            if(IsVisible && cfg.PausedMs==0 && left>0){
                tick.Interval=TimeSpan.FromMilliseconds(16+(left-1)%1000);
                tick.Start();
            }
        }
    }
}
