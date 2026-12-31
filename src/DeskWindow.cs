using System;
using System.IO;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Input;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using System.Windows.Automation;
using System.Windows.Interop;
using System.Runtime.InteropServices;
using System.Globalization;
using InKey=System.Windows.Input.Key;
using Rectangle=System.Drawing.Rectangle;
using Pnt=System.Drawing.Point;

namespace Rossi
{
    internal sealed partial class DeskWindow:DeskSurface
    {
        internal const int W=764,H=552;
        readonly DeskStore store;
        readonly Action changed;
        readonly Action<DeskAction> command;
        readonly Func<string,bool> copy;
        readonly Func<string> paste;
        DeskBook Book{get{return store.Snapshot;}}
        readonly string[] pages={"提示词","便签","日历","每日任务"};
        readonly DispatcherTimer message=new DispatcherTimer();
        readonly DispatcherTimer dateWatch=new DispatcherTimer();
        readonly DispatcherTimer resizeWait=new DispatcherTimer();
        bool placing;
        Grid main,body;
        Border banner;
        internal LiquidTabs lens;
        StackPanel buttons,results;
        TextBox search;
        ScrollViewer list;
        string tag="",query="",noteQuery="";
        bool stars,dirty,opened,pinned,editing;
        DeskBook rendered;
        int tab;
        DateTime day=DateTime.Today,observed=DateTime.Today;
        Action primary,abandon;
        FrameworkElement modal;
        Action dismiss;
        internal int TabIndexNow {get{return tab;}}
        internal bool DirtyEditor {get{return dirty;}}
        internal bool Editor {get{return editing;}}
        internal bool KeepOpen {get{return pinned || dirty || editing || modal!=null;}}
        internal bool Paused;
        internal DeskWindow(DeskStore book,bool black,bool test,bool eco,ImageSource image,Action<DeskAction> onCommand,Action onChange,Func<string,bool> clipboard,Func<string> read)
            :base(black,test,eco,image)
        {
            store=book;changed=onChange;command=onCommand;copy=clipboard;paste=read;
            Title="洛茜 · 提示词";Width=store.Options.Width;Height=store.Options.Height;
            AllowResize();
            resizeWait.Interval=TimeSpan.FromMilliseconds(350);
            resizeWait.Tick+=(s,e)=>RememberSize();
            SizeChanged+=(s,e)=>{
                if(!placing && IsVisible && WindowState==WindowState.Normal){
                    resizeWait.Stop();resizeWait.Start();
                }
            };
            IsVisibleChanged+=(s,e)=>{if(!IsVisible && resizeWait.IsEnabled)RememberSize();};
            copiedDelay.Tick+=(s,e)=>ResetFeedback();
            message.Interval=TimeSpan.FromMilliseconds(1450);
            message.Tick+=(s,e)=>{message.Stop();if(banner!=null)banner.Visibility=Visibility.Collapsed;};
            dateWatch.Interval=TimeSpan.FromSeconds(15);
            dateWatch.Tick+=(s,e)=>{
                var next=DateTime.Today;
                if(next!=observed && !editing && modal==null){
                    if(day==observed)day=next;
                    observed=next;if(tab>1)RenderPage(false);else if(tab==0)RefreshCounter();
                }
            };
            IsVisibleChanged+=(s,e)=>{if(IsVisible)dateWatch.Start();else{dateWatch.Stop();message.Stop();ResetFeedback();}};
            Closed+=(s,e)=>{dateWatch.Stop();message.Stop();};
            PreviewKeyDown+=KeyboardAction;
            Deactivated+=(s,e)=>{
                if(!fixture && !KeepOpen && IsVisible && !Paused && opened)Hide();
            };
        }
        void RememberSize(){
            resizeWait.Stop();
            if(placing || WindowState!=WindowState.Normal || factor<.999)return;
            var settings=store.Options;
            if(Math.Abs(Width-settings.Width)<.5 && Math.Abs(Height-settings.Height)<.5)return;
            settings.Width=Math.Max(620,Width);settings.Height=Math.Max(440,Height);
            settings.Save();
        }
        internal void Display(Rectangle area,Pnt foot,float dpi,int avoid,int page){
            if(IsVisible && !fixture){
                Activate();
                if(!editing && modal==null && page==3)GoToday(false,null);
                else if(!editing && modal==null && page!=tab)SelectTab(page);
                if(!editing && page==0 && search!=null){search.Focus();search.SelectAll();}
                return;
            }
            if(!editing && modal==null && !Paused){
                bool reuse=page==0 && tab==0 && rendered==Book && query.Length==0 && tag.Length==0 && !stars && main!=null;
                if(page==0){tag="";stars=false;query="";}
                if(page==2 || page==3)day=DateTime.Today;
                tab=page;
                if(!reuse)Build();
                else if(list!=null)list.ScrollToHome();
                banner.Visibility=Visibility.Collapsed;
            }
            bool resuming=Paused;
            opened=false;Paused=false;ShowActivated=!fixture && !resuming;
            placing=true;
            try { PresentNear(area,foot,dpi,store.Options.Width,store.Options.Height,avoid); }
            finally { placing=false; }
            ShowActivated=!fixture;
            MoveIn(main,0,7,163);
            Dispatcher.BeginInvoke(DispatcherPriority.Input,new Action(()=>{
                opened=true;
                if(!resuming && IsVisible && !editing && tab==0 && search!=null)search.Focus();
                if(store.Recovered)Flash("已恢复上一版");
                if(store.Unavailable)Flash("资料无法读取，已暂停写入",true);
            }));
        }
        internal void Theme(bool black,bool eco){
            animations=Motion(eco);
            if(black!=dark && !editing && modal==null){PaintTheme(black);Build();}
            ApplyMaterial(eco);
            if(lens!=null)lens.Animate(animations);
        }
        internal void RefreshBook(){
            if(!editing && modal==null && IsVisible){
                if(tab>0)RenderPage(false);
                else RefreshCounter();
            }
        }
        void Build(){
            if(lens!=null)lens.Freeze();
            actions.Clear();Root.Children.Clear();
            main=Put(Root,GridOf("*","56 1 *"));
            string recorder=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"Rossi.Recorder.exe");
            bool installed=File.Exists(recorder);
            var head=Put(main,GridOf(installed?"142 * 142":"111 * 110","*"));
            head.Background=Brushes.Transparent;
            DragRegion(head);
            var logo=Put(head,Row());logo.Margin=M(19);
            logo.Children.Add(Face(35,41));var title=Txt("洛茜",16,fg,true);title.Margin=M(9);logo.Children.Add(title);
            var nav=Put(head,new Grid{Width=LiquidTabs.W,Height=LiquidTabs.H,HorizontalAlignment=HorizontalAlignment.Center,
                Background=Brushes.Transparent},1);
            segmented=nav;
            lens=Put(nav,new LiquidTabs(nav,tab,dark,animations,SelectTab));
            buttons=Put(nav,Row());buttons.Margin=M(3,0,3);
            for(int i=0;i<4;i++){
                int n=i;
                var label=Txt(pages[i],13,tab==i?fg:sub,tab==i);label.HorizontalAlignment=HorizontalAlignment.Center;
                if(SystemParameters.HighContrast)label.Foreground=tab==i?SystemColors.HighlightTextBrush:SystemColors.ControlTextBrush;
                var btn=ActionButton("tab"+i,pages[i],label,()=>SelectTab(n),null,16,true);
                btn.Height=32;btn.Width=LiquidTabs.Pitch;buttons.Children.Add(btn);
            }
            var utilities=Put(head,Place(Row(),HorizontalAlignment.Right,VerticalAlignment.Center),2);utilities.Margin=M(0,0,14);
            if(installed)utilities.Children.Add(RecorderButton(recorder));
            utilities.Children.Add(Tool("prefs","设置","gear",()=>Request(()=>{ClosePanel();command(DeskAction.Settings);}),sub,32,17));
            var pin=Tool("pin",pinned?"取消置顶":"置顶",pinned?"unpin":"pin",()=>{pinned=!pinned;Topmost=pinned;UpdatePin();},pinned?fg:sub,32,17,pinned?chosen:null);
            utilities.Children.Add(pin);
            utilities.Children.Add(Tool("close","关闭","x",()=>Request(ClosePanel),sub,32,18));
            Put(main,Rule(line),0,1);
            body=Put(main,new Grid(),0,2);
            banner=Put(Root,Box(solid,16));banner.VerticalAlignment=VerticalAlignment.Bottom;
            banner.Margin=M(0,0,0,18);banner.HorizontalAlignment=HorizontalAlignment.Center;
            banner.Padding=M(16,8,16,8);banner.IsHitTestVisible=false;banner.Visibility=Visibility.Collapsed;Panel.SetZIndex(banner,10);
            var grip=Put(Root,Place((FrameworkElement)Icon("grip",dim,13),HorizontalAlignment.Right,VerticalAlignment.Bottom));
            grip.Margin=M(0,0,3,3);grip.Opacity=.62;grip.IsHitTestVisible=false;
            RenderPage(false);
        }
        void UpdatePin(){
            FrameworkElement existing;
            if(!actions.TryGetValue("pin",out existing))return;
            var old=(Button)existing;old.ToolTip=pinned?"取消置顶":"置顶";
            AutomationProperties.SetName(old,old.ToolTip.ToString());
            ((ButtonGlass)old.Content).Kind=pinned?LensKind.Selected:LensKind.Quiet;
            ((Border)old.Content).Child=Place((FrameworkElement)Icon(pinned?"unpin":"pin",pinned?warning:sub,17),HorizontalAlignment.Center,VerticalAlignment.Center);
        }
        internal void AskBeforeClose(){Request(ClosePanel);}
        internal void AskBeforeQuit(Action quit){
            if(modal!=null)return;
            Confirm("退出洛茜前保存更改？","保存并退出",()=>{
                if(primary!=null)primary();
                if(!dirty)quit();
            },false,()=>{dirty=false;quit();});
        }
        void ClosePanel(){if(editing&&!dirty)RenderPage(false);if(!pinned)Hide();else{pinned=false;Topmost=false;UpdatePin();Hide();}}
        void SelectTab(int n){
            if(n==tab && !editing)return;
            Request(()=>{
                int old=tab;tab=n;
                if(n>1 && old<2)day=DateTime.Today;
                lens.Select(tab);
                for(int i=0;i<4;i++){
                    var text=(TextBlock)((Border)((Button)buttons.Children[i]).Content).Child;
                    text.FontWeight=n==i?FontWeights.SemiBold:FontWeights.Normal;text.Foreground=SystemParameters.HighContrast?(n==i?SystemColors.HighlightTextBrush:SystemColors.ControlTextBrush):(n==i?fg:sub);
                }
                RenderPage(true,n<old?-1:1);
            });
        }
        void ResetBody(){
            ResetFeedback();light.Clear();body.Children.Clear();
            var remove=new List<string>();
            foreach(string k in actions.Keys)
                if(k!="prefs" && k!="recorder" && k!="pin" && k!="close" && !k.StartsWith("tab",StringComparison.Ordinal))remove.Add(k);
            foreach(var k in remove)actions.Remove(k);
            editing=false;dirty=false;primary=abandon=null;search=null;list=null;results=null;notesGrid=null;matches=null;shown=0;cards=null;editorFooter=null;
        }
        void RenderPage(bool motion,int direction=1){
            ResetBody();rendered=Book;Title="洛茜 · "+pages[tab];
            if(tab==0)PromptPage();
            if(tab==1)NotePage();
            if(tab>1)DayPage();
            if(motion)MoveIn(body,direction*9,0,154);
        }
        void Flash(string value,bool error=false){
            message.Stop();banner.Background=error?warning:solid;
            var text=Txt(value,12.5,error?Brushes.White:onSolid,true);text.MaxWidth=460;
            banner.Child=text;banner.Visibility=Visibility.Visible;
            MoveIn(banner,0,4,105);
            message.Interval=TimeSpan.FromMilliseconds(error?3700:1220);message.Start();
        }
        void Request(Action go){
            if(modal!=null)return;
            if(!dirty){go();return;}
            Confirm("保留更改？","保存",()=>{if(primary!=null)primary();if(!dirty)go();},false,()=>{dirty=false;go();});
        }
        void KeyboardAction(object sender,KeyEventArgs e){
            if(e.Handled || e.Key==InKey.ImeProcessed)return;
            if(e.Key==InKey.Escape){
                if(modal!=null){if(dismiss!=null)dismiss();}
                else if(editing)Request(abandon??(()=>RenderPage(false)));
                else if(search!=null && search.Text.Length!=0)search.Clear();
                else ClosePanel();
                e.Handled=true;return;
            }
            if(modal!=null || (Keyboard.Modifiers&ModifierKeys.Control)==0)return;
            if(e.Key>=InKey.D1 && e.Key<=InKey.D4){
                SelectTab((int)e.Key-(int)InKey.D1);e.Handled=true;return;
            }
            if(e.Key==InKey.Enter && editing && primary!=null){primary();e.Handled=true;}
            if(e.Key==InKey.F && search!=null){search.Focus();search.SelectAll();e.Handled=true;}
            if(e.Key==InKey.N && !editing){OpenNew();e.Handled=true;}
        }
        void OpenNew(){
            if(tab==0)EditPrompt(null,"");
            else if(tab==1)EditNote(null);
            else EditPlan(null);
        }
        bool Save(Action<DeskBook> make){
            if(!store.Commit(make)){Flash("未能保存，原内容已保留",true);return false;}
            changed();return true;
        }
        void Overlay(FrameworkElement view,Action cancel=null){
            var mask=Box(Tone("360F0D0A","5D0B0A08"),0);mask.Child=view;
            modal=mask;main.IsEnabled=false;
            dismiss=()=>{DropOverlay();if(cancel!=null)cancel();};
            mask.MouseLeftButtonDown+=(s,e)=>{if(e.OriginalSource==mask && dismiss!=null)dismiss();};
            Put(Root,mask);MoveIn(view,0,5);
        }
        void DropOverlay(){
            if(modal!=null)Root.Children.Remove(modal);
            modal=null;dismiss=null;main.IsEnabled=true;
        }
        Border Pop(StackPanel layout,int w=318){
            var p=Card(Tone("FAFAF8","393937"),20,layout,20);
            p.Width=w;p.HorizontalAlignment=HorizontalAlignment.Center;p.VerticalAlignment=VerticalAlignment.Center;p.BorderBrush=line;p.BorderThickness=new Thickness(1);
            return p;
        }
        void Confirm(string title,string ok,Action go,bool danger=true,Action discard=null){
            var area=new StackPanel();
            area.Children.Add(Txt(title,15,fg,true));
            var row=Row();row.HorizontalAlignment=HorizontalAlignment.Right;row.Margin=M(0,21);
            if(discard!=null){
                var no=Btn("discard","放弃",()=>{DropOverlay();discard();});no.Margin=M(0,0,24);row.Children.Add(no);
            }
            var cancel=Btn("cancelDialog","取消",DropOverlay);row.Children.Add(cancel);
            var submit=Btn("confirm",ok,()=>{DropOverlay();go();},true);submit.Margin=M(8);
            if(danger){
                var label=(TextBlock)((StackPanel)((Border)submit.Content).Child).Children[0];
                label.Foreground=warning;
            }
            row.Children.Add(submit);area.Children.Add(row);
            Overlay(Pop(area));cancel.Focus();
        }
        internal void GoToday(bool add,string taskId){
            Request(()=>{
                bool redraw=day!=DateTime.Today;
                day=DateTime.Today;
                if(tab!=3 || editing)SelectTab(3);else if(redraw || rendered!=Book)RenderPage(false);
                var item=taskId==null?null:Book.Tasks.Find(t=>t.Id==taskId);
                if(add || item!=null)EditPlan(item,add);
            });
        }
        internal void RefreshTodaySetting(){
            if(IsVisible && !editing && modal==null && (tab==0 || tab==3)){
                double pos=list==null?0:list.VerticalOffset;
                RenderPage(false);
                if(list!=null)list.ScrollToVerticalOffset(pos);
            }
        }
        void SetToday(bool show){
            var options=store.Options;
            options.ShowToday=show;
            if(show)options.FoldToday=false;
            if(!options.Save())Flash("未能保存桌面设置",true);
            changed();
            RenderPage(false);
        }
        void LaunchChat(DeskAction target){
            ClosePanel();
            command(target);
        }
    }
}
