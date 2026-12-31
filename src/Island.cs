using System;
using System.Drawing;
using System.Windows.Forms;
using System.Diagnostics;
using System.ComponentModel;

namespace Rossi
{
    // Only actual pixels of the pet or the chip can start a hover. Once
    // expanded, the whole route to the far corners of the stack is safe.
    internal sealed class HoverIntent
    {
        internal const double NearGrace=.46,FarGrace=.135,AutoRead=6.0,PetDelay=.075,ChipDelay=.042;
        internal bool Suppressed;
        double entered=-1,left=-1,protectUntil=-1;
        internal bool Pending {get{return entered>=0 || left>=0;}}
        internal bool Reading {get{return protectUntil>=0;}}
        internal void Reset(bool block){entered=left=protectUntil=-1;Suppressed=block;}
        internal void Announce(double now){Reset(false);protectUntil=now+AutoRead;}
        internal static bool Safe(Point mouse,Rectangle body,Rectangle stack,float dpi)
        {
            int pad=(int)Math.Ceiling(8*dpi);
            body.Inflate(pad,pad);
            if(body.Contains(mouse))return true;
            if(stack.IsEmpty)return false;
            stack.Inflate(pad,pad);
            if(stack.Contains(mouse))return true;
            if(stack.Left>body.Right || stack.Right<body.Left){
                int x0=body.Left+body.Width/2,x1=stack.Left>body.Right?stack.Left:stack.Right;
                if(mouse.X<Math.Min(x0,x1) || mouse.X>Math.Max(x0,x1))return false;
                double u=(mouse.X-x0)/(double)(x1-x0);
                return mouse.Y>=body.Top+(stack.Top-body.Top)*u && mouse.Y<=body.Bottom+(stack.Bottom-body.Bottom)*u;
            }
            int y0=body.Top+body.Height/2;
            int y1=stack.Bottom<=y0?stack.Bottom:stack.Top;
            if(y0==y1 || mouse.Y<Math.Min(y0,y1) || mouse.Y>Math.Max(y0,y1))return false;
            double t=(mouse.Y-y0)/(double)(y1-y0);
            return mouse.X>=body.Left+(stack.Left-body.Left)*t && mouse.X<=body.Right+(stack.Right-body.Right)*t;
        }
        internal static bool Near(Point m,Rectangle body,Rectangle stack,float dpi)
        {
            int pad=(int)Math.Ceiling(48*dpi);
            return Rectangle.Inflate(body,pad,pad).Contains(m) || (!stack.IsEmpty && Rectangle.Inflate(stack,pad,pad).Contains(m));
        }
        internal bool Want(double now,bool opening,bool held,bool auto,bool onPet,bool onChip,bool safe,bool pressing,bool near=false)
        {
            if(!safe && !onPet && !onChip)Suppressed=false;
            if(held || pressing){entered=left=protectUntil=-1;return held || opening;}
            if(opening)
            {
                entered=-1;
                if(safe || onPet || onChip){left=protectUntil=-1;return true;}
                if(protectUntil>now)return true;
                protectUntil=-1;
                if(left<0)left=now;
                if(now-left<(near?NearGrace:FarGrace))return true;
                left=-1;return false;
            }
            left=protectUntil=-1;
            if(!auto || Suppressed || !(onPet||onChip)){entered=-1;return false;}
            if(entered<0)entered=now;
            if(now-entered<(onChip?ChipDelay:PetDelay))return false;
            entered=-1;return true;
        }
    }

    // Only the glass inside each floating row receives a DWM backdrop. The
    // hit area, padding and inter-row spaces have no shared window background.
    internal sealed class Island : IDisposable
    {
        internal readonly Layer Face=new Layer();
        readonly Acrylic[] panes={new Acrylic(),new Acrylic()};
        readonly Rectangle[] secondary=new Rectangle[Glass.MaxRows-1];
        internal bool BackdropContains(Point at){
            var area=panes[1].ActualBounds;
            return panes[1].Visible && panes[1].Region!=null && panes[1].Region.IsVisible(at.X-area.X,at.Y-area.Y);
        }
        readonly Motion motion;
        readonly Spring compact=new Spring(26,.94,.045),foldHeight=new Spring(32,.97,.035);
        readonly Spring enter=new Spring(24,.90,.002);
        readonly Glass glass;
        readonly Inbox inbox;
        readonly Prefs prefs;
        readonly ClockState clock;
        readonly Action wake;
        readonly Action menu;
        readonly Action changed;
        internal bool Held,Dirty=true,Presenting,Native;
        internal int Scroll, Hot=-1;
        internal int VisibleRows {get{return glass.ShowRows;}}
        internal int ScrollLimit {get{return glass.MaxScroll;}}
        int wheelRemainder,displayVersion=-1;
        string scrollAnchor;
        float thumbGrab;
        internal int Errors {get{return Face.Errors;}}
        int pressed=-1, lastClock=-1, lastRows=-1;
        long downStamp;
        double lastRefresh=-10,nextMark,nextBreathe,lastFrame;
        float width,height,dpi=1;
        string mouseDownId="",cachedNote="";
        Point origin;
        bool lastEnabled;
        int cachedRevision=-1;
        ActionKind lastMode;
        internal Island(Inbox items,Prefs settings,ClockState timer,Motion model,Action request,Action showMenu,Action change)
        {
            inbox=items;prefs=settings;clock=timer;motion=model;wake=request;menu=showMenu;changed=change;
            glass=new Glass(prefs,inbox,clock);
            Face.Text="洛茜 · Codex";
            Face.Cursor=Cursors.Hand;
            Face.MouseEnter+=(s,e)=>wake();
            Face.MouseMove+=(s,e)=>wake();
            Face.MouseLeave+=(s,e)=>wake();
            Face.MouseDown+=Down;
            Face.MouseUp+=Up;
            Face.Wheel+=Wheel;
            Face.MouseMove+=(s,e)=>{if(pressed==Glass.TrackBar && Face.Capture)DragScroll(Cursor.Position);};
            foreach(var pane in panes){
                pane.MouseEnter+=(s,e)=>wake();
                pane.MouseLeave+=(s,e)=>wake();
            }
        }
        internal void Pulse(double now){Dirty=true;wake();}
        internal void Clear(){inbox.Clear();AfterRead(0);}
        void AfterRead(int offset){
            glass.ShowHistory=false;
            SetScroll(offset);
            if(glass.Cards.Count==0){
                // Do not turn a second click on the last checkmark into New Chat.
                Reset();Intent.Reset(true);
            }
            Dirty=true;changed();wake();
        }
        internal Action ShowTasks;
        internal IntPtr PetHandle;
        internal readonly HoverIntent Intent=new HoverIntent();
        internal const int Chip=-30;
        internal int Item(Point p)
        {
            if(!motion.Opening)return glass.ShowClosed?Chip:Glass.Nothing;
            if(motion.Reached<.92f)return glass.ResultOnly?Glass.Nothing:Chip;
            return glass.Hit((p.X-origin.X)/dpi-Glass.Pad,(p.Y-origin.Y)/dpi-Glass.Pad-4,Scroll);
        }
        double pendingResult=-1;
        internal bool ShowingResult {get{return glass.ResultOnly;}}
        bool CanAnnounce {get{return !prefs.QuietMode && prefs.Island && prefs.RevealResults;}}
        internal void Arrived(double now)
        {
            // Existing history is never announced. If the user is interacting
            // with the settings or dragging the pet, queue only a recent result.
            if(CanAnnounce && inbox.HasNotice)pendingResult=now;
            else {pendingResult=-1;inbox.Results.Clear();}
            Dirty=true;wake();
        }
        // This is the only surface allowed over a maximized foreground app.
        // The pet, task reminders and normal hover behavior remain suspended.
        internal bool CoveredResult(double now,bool covered,bool video,bool suppress)
        {
            if(suppress || !CanAnnounce || inbox.Results.Count==0){
                if(glass.ResultOnly)Reset();
                pendingResult=-1;inbox.Results.Clear();
                return false;
            }
            if(!covered || video){
                if(glass.ResultOnly)Reset();
                // Keep an unseen completion eligible throughout the movie.
                if(video && pendingResult>=0)pendingResult=now;
                return false;
            }
            if(pendingResult>=0){
                if(!glass.ResultOnly){
                    Reset();
                    glass.ResultOnly=true;
                    Face.TopMost=true;
                    foreach(var surface in panes)surface.TopMost=true;
                }
                pendingResult=-1;SetScroll(0);motion.Open(true);
                Intent.Announce(now);Dirty=true;
            }
            if(glass.ResultOnly && !motion.Opening)Reset();
            return glass.ResultOnly;
        }
        internal void Peek()
        {
            if(Held){Unpin();return;}
            Intent.Reset(false);motion.Open(true);
            glass.ShowHistory=false;SetScroll(0);Dirty=true;wake();
        }
        internal void FromOutside(double now){Preview();Intent.Announce(now);}
        internal void Preview()
        {
            Intent.Reset(false);motion.Open(true);glass.ShowHistory=false;SetScroll(0);Dirty=true;wake();
        }
        void ShowResult(double now,bool pass,bool inside)
        {
            if(pendingResult<0)return;
            inbox.Results.Clear();
            if(pass || prefs.QuietMode || !prefs.RevealResults || !inbox.HasNotice || now-pendingResult>20){
                pendingResult=-1;return;
            }
            pendingResult=-1;
            if(!glass.ShowHistory && (Held || (motion.Opening && inside)))return;
            int focus=0;long latest=0;
            for(int i=0;i<inbox.Rows.Count;i++){
                var e=inbox.Rows[i];
                if(Inbox.Terminal(e) && e.Changed>=latest){focus=i;latest=e.Changed;}
            }
            // A spontaneous notification must not expose old titles on screen.
            if(pressed==Glass.History)pressed=Glass.Nothing;
            glass.ShowHistory=false;
            SetScroll(focus<glass.ShowRows?0:focus);
            motion.Open(true);Intent.Announce(now);Dirty=true;
        }
        internal void Pin(bool value)
        {
            Held=glass.Pinned=value;
            if(!value || !motion.Opening)glass.ShowHistory=false;
            motion.Open(value);
            Intent.Reset(!value);
            Dirty=true;wake();
        }
        internal void Unpin()
        {
            Held=glass.Pinned=false;Intent.Reset(false);Dirty=true;wake();
        }
        internal void Wheel(int delta)
        {
            if(delta==0)return;
            if(!motion.Opening){Preview();return;}
            if(glass.MaxScroll==0){wheelRemainder=0;return;}
            if(Math.Sign(delta)!=Math.Sign(wheelRemainder))wheelRemainder=0;
            wheelRemainder+=delta;
            int step=wheelRemainder/120;
            wheelRemainder%=120;
            if(step!=0)ScrollBy(-step);
        }
        internal void ScrollBy(int by)
        {
            int before=Scroll;
            SetScroll(Scroll+by);
            if(Scroll!=before){Dirty=true;wake();}
        }
        void SetScroll(int index){
            Scroll=Math.Max(0,Math.Min(index,glass.MaxScroll));
            scrollAnchor=Scroll==0?null:glass.Cards[Scroll].Id;
        }
        float RowY(Point p){return (p.Y-origin.Y)/dpi-Glass.Pad-4;}
        internal void DragScroll(Point p){
            if(pressed!=Glass.TrackBar)return;
            ScrollBy(glass.OffsetAt(RowY(p),thumbGrab)-Scroll);
        }
        void FitList(Rectangle area,Point foot,int visualHeight,float scale){
            int count=Capacity(area,foot,visualHeight,scale);
            if(count==glass.Capacity && displayVersion==inbox.Version)return;
            glass.Capacity=count;
            if(inbox.Recent.Count==0)glass.ShowHistory=false;
            int target=Scroll;
            if(scrollAnchor!=null && displayVersion!=inbox.Version && pressed!=Glass.TrackBar){
                int at=glass.Cards.FindIndex(e=>e.Id==scrollAnchor);
                if(at>=0)target=at;
            }
            SetScroll(target);displayVersion=inbox.Version;Dirty=true;
        }
        Entry At(int item)
        {
            int i=item<=Glass.ClearRow?Glass.ClearRow-item:item;
            return i>=0 && i<glass.Cards.Count?glass.Cards[i]:null;
        }
        internal void Press(Point p)
        {
            pressed=Item(p);Dirty=true;
            if(pressed==Glass.TrackBar){
                var thumb=glass.Thumb(Scroll);float y=RowY(p);
                thumbGrab=y>=thumb.Top && y<=thumb.Bottom?y-thumb.Top:thumb.Height/2;
                DragScroll(p);wake();return;
            }
            var e=At(pressed);
            mouseDownId=e!=null?e.Id:"";
            downStamp=e!=null?e.Changed:0;
            wake();
        }
        internal void Release(Point p)
        {
            int key=pressed;
            if(key==Glass.TrackBar)DragScroll(p);
            pressed=Glass.Nothing;Dirty=true;
            if(key==Glass.Nothing || key==Glass.TrackBar)return;
            if(key==Chip){
                if(Face.ActualBounds.Contains(p)){
                    if(clock.TaskDue && ShowTasks!=null){clock.DismissTask();ShowTasks();return;}
                    Preview();
                }
                return;
            }
            if(Item(p)!=key)return;
            if(key==Glass.Pin){if(Held)Unpin();else Pin(true);return;}
            if(key==Glass.Close){Pin(false);return;}
            if(key==Glass.History){
                glass.ShowHistory=!glass.ShowHistory;
                SetScroll(glass.ShowHistory && inbox.Rows.Count>=glass.ShowRows?inbox.Rows.Count:0);
                wheelRemainder=0;
                // The taller stack may move to the other side of the pet.
                if(!Held && glass.ShowHistory)Intent.Announce(lastFrame);
                Dirty=true;wake();return;
            }
            if(key==Glass.NewChat || key==Glass.NewWeb){OpenNew(key==Glass.NewWeb);return;}
            var e=At(key);
            if(e==null || mouseDownId!=e.Id || downStamp!=e.Changed)return;
            if(key<=Glass.ClearRow){
                if(!e.Historical && Inbox.Terminal(e)){
                    inbox.Read(e);AfterRead(Scroll);
                }
            }
            else if(key>=0)OpenChat(e);
        }
        void Down(object sender,MouseEventArgs e)
        {
            if(e.Button==MouseButtons.Left)Press(Cursor.Position);
        }
        void Up(object sender,MouseEventArgs e)
        {
            if(e.Button==MouseButtons.Right){menu();return;}
            if(e.Button==MouseButtons.Left)Release(Cursor.Position);
        }
        internal void OpenNew(bool web=false){Launch(Inbox.NewTarget(web),null);}
        internal void OpenChat(Entry item){Launch(Inbox.OpenTarget(item),item);}
        void Launch(string target,Entry item)
        {
            bool ok=false;
            if(target!=null)
            {
                try{
                    using(var p=Process.Start(new ProcessStartInfo{FileName=target,UseShellExecute=true,ErrorDialog=false})){}
                    ok=true;
                }catch(Win32Exception){}catch(InvalidOperationException){}
            }
            if(ok)
            {
                if(item!=null && !item.Historical)inbox.Read(item);
                Pin(false);
            }
            else clock.Note("请在 Codex 打开",6);
            Dirty=true;changed();wake();
        }
        internal void Hide()
        {
            if(Face.Visible)Face.Hide();
            foreach(var b in panes)if(b.Visible)b.Hide();
            enter.Snap(0);Presenting=Native=false;Dirty=true;
        }
        internal void Reset()
        {
            if(glass.ResultOnly){
                glass.ResultOnly=false;
                if(pendingResult<0)inbox.Results.Clear();
                Face.TopMost=prefs.Top;
                foreach(var surface in panes)surface.TopMost=prefs.Top;
            }
            Pin(false);SetScroll(0);wheelRemainder=0;
            pressed=Hot=-1;glass.ResetLight();Intent.Reset(false);
            motion.Width.Snap(0);motion.List.Snap(0);motion.Follow.Snap(0);motion.Last.Snap(0);
            Hide();
        }
        internal void Apply(bool pass)
        {
            Face.TopMost=prefs.Top;
            Face.Passthrough(pass);
            foreach(var b in panes){
                b.TopMost=prefs.Top;b.Theme(prefs.Dark);
                if(pass && b.Visible)b.Hide();
            }
            Dirty=true;
        }
        internal bool Hint {get{return glass.Hint;}}
        internal bool Open {get{return motion.Opening || motion.PanelMoving;}}
        internal bool Moving {get{return motion.PanelMoving || (Presenting && (compact.Moving || foldHeight.Moving || enter.Moving || glass.Moving));}}
        internal bool Tracking {get{return Intent.Pending;}}
        internal static int Capacity(Rectangle area,Point foot,int visualHeight,float dpi)
        {
            // Keep text at native scale. Use the whole height only if we can
            // move to the side without covering the pet. Also respect the DIB limit.
            int gap=(int)Math.Ceiling(visualHeight*.41f+5*dpi);
            int side=Math.Max(foot.X-area.Left,area.Right-foot.X)-gap;
            int room=area.Height;
            if(side<Math.Ceiling((Glass.ExpandedW+2*Glass.Pad)*dpi)){
                int vertical=Math.Max(foot.Y-visualHeight-area.Top,area.Bottom-foot.Y);
                if(vertical>=92*dpi)room=Math.Min(room,vertical);
            }
            int available=(int)Math.Floor(Math.Min(4095,room-8)/dpi)-32;
            return Math.Max(1,Math.Min(Glass.MaxRows,available/Glass.RowH));
        }
        internal static Point Place(Rectangle monitor,Point foot,int visualHeight,float dpi,int w,int h,int fullHeight)
        {
            int x=foot.X-w/2;
            int top=foot.Y-visualHeight;
            int roomAbove=top-monitor.Top,roomBelow=monitor.Bottom-foot.Y;
            int reserve=(int)Math.Ceiling((fullHeight+28)*dpi);
            int y=top-h+(int)Math.Round(2*dpi);
            if(roomAbove<reserve){
                if(roomBelow>=reserve)y=foot.Y+(int)Math.Round(dpi);
                else{
                    // A tall pet on a short monitor can leave too little space
                    // above AND below. Choose the clearer side before expanding.
                    int space=(int)Math.Ceiling(visualHeight*.41f+5*dpi);
                    int widest=(int)Math.Ceiling((Glass.ExpandedW+2*Glass.Pad)*dpi);
                    int a=foot.X-monitor.Left-space,b=monitor.Right-foot.X-space;
                    if(Math.Max(a,b)>=widest){
                        x=a>=b?foot.X-space-w:foot.X+space;
                        y=top+(visualHeight-h)/2;
                    }else if(roomBelow>roomAbove)y=foot.Y+(int)Math.Round(dpi);
                }
            }
            return new Point(Math.Max(monitor.Left,Math.Min(monitor.Right-w,x)),
                Math.Max(monitor.Top,Math.Min(monitor.Bottom-h,y)));
        }
        internal void Update(double now,double dt,Point mouse,Rectangle monitor,Point anchor,int visualHeight,float scale,bool pass,bool disabled)
        {
            lastFrame=now;
            if(disabled || !prefs.Island){
                if(Presenting || Open || Held)Reset();
                return;
            }
            scale=Math.Max(.5f,Math.Min(scale,Math.Min((monitor.Width-10f)/(Glass.ExpandedW+29),(monitor.Height-10f)/92)));
            FitList(monitor,anchor,visualHeight,scale);
            int half=(int)Math.Ceiling(visualHeight*.43);
            var petArea=new Rectangle(anchor.X-half,anchor.Y-visualHeight,half*2,visualHeight+(int)(5*scale));
            var stack=Presenting?Rectangle.Round(new RectangleF(origin.X+Glass.Pad*dpi,origin.Y+(Glass.Pad+4)*dpi,width*dpi,height*dpi)):Rectangle.Empty;
            if(Presenting && motion.Opening && glass.MaxScroll>0)stack.Width+=(int)Math.Ceiling(Glass.Pad*dpi);
            bool near=Presenting && !pass && stack.Contains(mouse);
            bool body=!glass.ResultOnly && !pass && petArea.Contains(mouse);
            if(near && !motion.Opening && Win.WindowFromPoint(mouse)!=Face.Handle)near=false;
            if(body && PetHandle!=IntPtr.Zero && !motion.Opening && Win.WindowFromPoint(mouse)!=PetHandle)body=false;
            bool safe=glass.ResultOnly?near:HoverIntent.Safe(mouse,petArea,stack,scale);
            // Capture can be cancelled by a desktop switch or an unrelated dialog.
            // A missed button-up must not turn a temporary peek into a permanent one.
            if(pressed!=Glass.Nothing && !Face.Capture && (Control.MouseButtons&MouseButtons.Left)==0){
                pressed=Glass.Nothing;mouseDownId="";
            }
            ShowResult(now,pass,body || near || safe);
            bool want=Intent.Want(now,motion.Opening,Held,prefs.AutoOpen && !pass,body,near && !clock.TaskDue,safe,pressed!=Glass.Nothing,HoverIntent.Near(mouse,petArea,stack,scale));
            if(want!=motion.Opening){
                if(want){glass.ShowHistory=false;SetScroll(0);wheelRemainder=0;}
                motion.Open(want);Dirty=true;
            }
            if(!glass.ShowClosed && !Open){
                if(Presenting)Hide();
                return;
            }
            enter.Goal=1;
            if(enter.Advance(dt))Dirty=true;
            if(Scroll>glass.MaxScroll)SetScroll(glass.MaxScroll);
            if(lastRows!=glass.Cards.Count || lastMode!=inbox.Status.Mode || cachedRevision!=inbox.Status.Revision || cachedNote!=clock.Notice){
                lastRows=glass.Cards.Count;lastMode=inbox.Status.Mode;cachedRevision=inbox.Status.Revision;cachedNote=clock.Notice;Dirty=true;
            }
            if(motion.Opening && now>nextMark){Dirty=true;nextMark=now+1;}
            if(clock.Active && lastClock!=clock.Remain){lastClock=clock.Remain;Dirty=true;}
            if(lastEnabled!=clock.Active){lastEnabled=clock.Active; Dirty=true;}
            if(motion.Tick(dt))Dirty=true;
            if(!motion.Opening && !glass.ShowClosed && motion.Reached<.025f && motion.Span<.025f){
                // The remaining fade is down to the last alpha step. Do not
                // keep a window alive while the lower row springs settle.
                motion.Width.Snap(0);motion.List.Snap(0);motion.Follow.Snap(0);motion.Last.Snap(0);
                Hot=Glass.Nothing;SetScroll(0);glass.ShowHistory=false;glass.ResetLight();Hide();return;
            }
            if(motion.Span<.05f && !motion.Opening){
                if(Scroll!=0){SetScroll(0);Dirty=true;}
                glass.ShowHistory=false;wheelRemainder=0;
            }
            int newHot=near?Item(mouse):-1;
            if(newHot!=Hot){Dirty=true;Hot=newHot;}
            if(glass.Track(Hot,pressed,(mouse.X-origin.X)/dpi-Glass.Pad,(mouse.Y-origin.Y)/dpi-Glass.Pad-4,dt))Dirty=true;
            if(scale!=dpi){dpi=scale;Dirty=true;}
            float open=motion.Reached;
            if(!Presenting){compact.Snap(glass.Width);foldHeight.Snap(glass.ClosedHeight);}
            if(glass.Hint && !prefs.Eco && open<.35 && now>=nextBreathe &&
                glass.Lead!=null && glass.Lead.Mode==ActionKind.Working){Dirty=true;nextBreathe=now+.072;}
            foldHeight.Goal=glass.ClosedHeight;
            if(foldHeight.Advance(dt))Dirty=true;
            compact.Goal=glass.Width;
            if(compact.Advance(dt))Dirty=true;
            float requestedW=(float)(compact.Value+(Glass.ExpandedW-compact.Value)*motion.Span);
            float requestedH=(float)(foldHeight.Value+(glass.FullHeight-foldHeight.Value)*open);
            glass.First=(float)motion.Follow.Value;glass.Second=(float)motion.Last.Value;
            if(width!=requestedW || height!=requestedH){width=requestedW;height=requestedH;Dirty=true;}
            int w=(int)Math.Ceiling((width+Glass.Pad*2)*dpi), h=(int)Math.Ceiling((height+Glass.Pad*2+4)*dpi);
            var next=Place(monitor,anchor,visualHeight,dpi,w,h,glass.FullHeight);
            next.Y=Math.Min(monitor.Bottom-h,next.Y+(int)Math.Round((1-enter.Value)*6*dpi));
            bool moved=next!=origin;
            origin=next;
            bool reband=Face.CheckBand(glass.ResultOnly || prefs.Top);
            if(!Dirty && !moved && !reband && now-lastRefresh<8)return;
            // No per-pixel backdrop under click-through windows. Do not leave an
            // invisible rectangle that could intercept clicks meant for the desktop.
            bool native=!pass && !prefs.Eco && panes[0].EnableGlass();
            if(native!=Native){Dirty=true;Native=native;}
            int sheets=open>.52f?glass.ShowRows:1;
            float opacity=glass.ShowClosed?Glass.Ease((float)enter.Value):Glass.Ease(open*1.65f);
            if(Dirty || !Face.Visible){
                // Size the backing store for the transition only once. Keep the hit
                // surface at the actual size, including when the island is closing.
                var reserve=Open?new Size((int)Math.Ceiling((Glass.ExpandedW+2*Glass.Pad+9)*dpi),
                     (int)Math.Ceiling((glass.FullHeight+2*Glass.Pad+10)*dpi)):new Size(w,h);
                var g=Face.Clear(new Size(w,h),reserve);
                glass.Paint(g,width,height,open,dpi,Scroll,Hot,native,(float)(now*3.6%10000));
                Face.Present(origin,(byte)Math.Round(255*opacity));
                Dirty=false;
            }else if(moved)Face.Go(origin);
            int others=0;
            int corner=Math.Max(1,(int)Math.Round(Glass.Corner*dpi)-1);
            for(int i=0;i<sheets;i++)
            {
                RectangleF piece=glass.Sheet(i,width,height,open);
                if(!native || opacity<.86f || piece.Height<(i==0?14:50))
                {
                    if(i==0 && panes[0].Visible)panes[0].Hide();
                    continue;
                }
                Rectangle rect=Rectangle.Round(new RectangleF(origin.X+(Glass.Pad+piece.X)*dpi,origin.Y+(Glass.Pad+4+piece.Y)*dpi,piece.Width*dpi,piece.Height*dpi));
                rect.Inflate(-1,-1);
                if(i>0){secondary[others++]=rect;continue;}
                var b=panes[0];
                if(reband || !b.Visible || b.ActualBounds!=rect || now-lastRefresh>8)b.Under(Face,rect,Math.Min(rect.Height/2,corner));
            }
            panes[1].UnderRows(Face,secondary,others,corner,reband || now-lastRefresh>8);
            lastRefresh=now;Presenting=true;
        }
        public void Dispose(){foreach(var b in panes)b.Dispose();Face.Dispose();glass.Dispose();}
    }
}
