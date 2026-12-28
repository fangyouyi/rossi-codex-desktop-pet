using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Globalization;
using System.Collections.Generic;

namespace Rossi
{
    internal sealed class Glass : IDisposable
    {
        internal const int RowH=60,Top=69,Pad=10,MaxRows=20,ExpandedW=276;
        internal const int CompactHeight=32,Corner=18;
        internal const int Nothing=-1,NewChat=-2,TrackBar=-3,History=-4,Clear=-5,Pin=-6,Close=-7,NewWeb=-8,ClearRow=-100;
        readonly Font title=new Font("Microsoft YaHei UI",14.3f,FontStyle.Bold,GraphicsUnit.Pixel);
        readonly Font summary=new Font("Microsoft YaHei UI",12.5f,FontStyle.Bold,GraphicsUnit.Pixel);
        readonly Font regular=new Font("Microsoft YaHei UI",13.25f,FontStyle.Regular,GraphicsUnit.Pixel);
        readonly Font bold=new Font("Microsoft YaHei UI",12.8f,FontStyle.Bold,GraphicsUnit.Pixel);
        readonly Font small=new Font("Microsoft YaHei UI",11.6f,FontStyle.Regular,GraphicsUnit.Pixel);
        readonly Font digits=new Font("Segoe UI Semibold",14.3f,FontStyle.Regular,GraphicsUnit.Pixel);
        readonly Font tiny=new Font("Segoe UI Semibold",11.5f,FontStyle.Regular,GraphicsUnit.Pixel);
        readonly StringFormat left=Make(StringAlignment.Near),middle=Make(StringAlignment.Center), right=Make(StringAlignment.Far);
        readonly Prefs prefs;
        readonly ClockState clock;
        readonly Inbox inbox;
        internal bool Pinned;
        readonly NativeLenses lenses=new NativeLenses();
        internal bool Moving{get{return lenses.Moving;}}
        internal void ResetLight(){lenses.Reset();}
        internal bool Track(int hot,int down,float x,float y,double dt){
            // Only the controls need a moving light, never the text under it.
            if(hot>NewChat)hot=Nothing;
            if(down>NewChat)down=Nothing;
            if(!prefs.Eco)lenses.Aim(x,y);
            else lenses.Aim(ExpandedW/2,30);
            return lenses.Tick(hot,down,Nothing,dt,prefs.Eco);
        }
        public Glass(Prefs p,Inbox rows,ClockState timer){prefs=p;inbox=rows;clock=timer;}
        Color Fore {get{return Ink.Text(prefs.Dark);}}
        Color Muted {get{return Ink.Sub(prefs.Dark);}}
        Color Signal {get{return Ink.Signal(prefs.Dark);}}
        internal bool ShowHistory,ResultOnly;
        internal List<Entry> Cards {get{return ResultOnly?inbox.Results:ShowHistory?inbox.Cards:inbox.Rows;}}
        // Even during the closing animation the compact strip must never show an old title.
        internal Entry Lead {
            get{
                var current=ResultOnly?inbox.Results:inbox.Rows;
                return current.Count==0?null:current[0];
            }
        }
        internal bool Actionable {get{return ResultOnly?inbox.Results.Count>0:inbox.AttentionCount>0;}}
        internal bool Timed {get{return !ResultOnly && (clock.Notice.Length>0 || clock.Active && (!Actionable || prefs.QuietMode));}}
        internal bool Solo {get{return !clock.Active && inbox.Rows.Count==1;}}
        internal bool Hint {get{return !ResultOnly && prefs.Island && prefs.ActivityDisplay==0 && inbox.Status.Active>0 && !Actionable && !Timed;}}
        internal int ClosedHeight {get{return Hint?16:CompactHeight;}}
        internal bool ShowClosed
        {
            get{
                if(!prefs.Island)return false;
                if(ResultOnly)return false;
                if(Timed || (clock.Active && prefs.QuietMode))return true;
                if(prefs.QuietMode)return false;
                if(Actionable || Hint)return true;
                return prefs.ActivityDisplay==1 && inbox.Status.Active>0;
            }
        }
        static string Cut(string value,int amount)
        {
            if(String.IsNullOrWhiteSpace(value))return "";
            if(value.Length<=amount)return value;
            var chars=StringInfo.ParseCombiningCharacters(value);
            return chars.Length<=amount?value:value.Substring(0,chars[amount])+"…";
        }
        static StringFormat Make(StringAlignment align)
        {
            var f=new StringFormat();
            f.Alignment=align;f.LineAlignment=StringAlignment.Center;
            f.Trimming=StringTrimming.EllipsisCharacter;f.FormatFlags=StringFormatFlags.NoWrap;
            return f;
        }
        internal static GraphicsPath Rounded(RectangleF r,float radius)
        {
            var path=new GraphicsPath();
            float d=Math.Min(Math.Min(r.Width,r.Height),Math.Max(1,radius*2));
            path.AddArc(r.X,r.Y,d,d,180,90);path.AddArc(r.Right-d,r.Y,d,d,270,90);
            path.AddArc(r.Right-d,r.Bottom-d,d,d,0,90);path.AddArc(r.X,r.Bottom-d,d,d,90,90);
            path.CloseFigure();return path;
        }
        internal static void Pill(Graphics g,Color fill,float x,float y,float w,float h,float rad)
        {
            if(w<=0 || h<=0)return;
            using(var b=new SolidBrush(fill))
            using(var path=Rounded(new RectangleF(x,y,w,h),rad))g.FillPath(b,path);
        }
        internal static void Dot(Graphics g,Color c,float x,float y,float r)
        {
            using(var b=new SolidBrush(c))g.FillEllipse(b,x-r,y-r,2*r,2*r);
        }
        void Label(Graphics g,string txt,Font f,Color color,float x,float y,float w,float h,StringFormat align)
        {
            if(w<=0 || String.IsNullOrWhiteSpace(txt))return;
            using(var b=new SolidBrush(color))g.DrawString(txt,f,b,new RectangleF(x,y,w,h),align);
        }
        internal static void Symbol(Graphics g,ActionKind action,float x,float y,Color color)
        {
            using(var pen=new Pen(color,1.85f))
            {
                pen.StartCap=pen.EndCap=LineCap.Round;pen.LineJoin=LineJoin.Round;
                if(action==ActionKind.Working)
                {
                    int[] heights={5,11,16,8,4};
                    for(int i=0;i<5;i++)Pill(g,color,x-9+i*4,y-heights[i]/2f,2.45f,heights[i],1.2f);
                }
                else if(action==ActionKind.Reviewing)
                {
                    g.DrawEllipse(pen,x-7,y-7,11,11);g.DrawLine(pen,x+3,y+3,x+7,y+7);
                }
                else if(action==ActionKind.Finished)
                {
                    g.DrawLines(pen,new[]{new PointF(x-6,y),new PointF(x-1.5f,y+4.5f),new PointF(x+6.5f,y-4.5f)});
                }
                else if(action==ActionKind.Failed || action==ActionKind.Disconnected)
                {
                    g.DrawEllipse(pen,x-7,y-7,14,14);g.DrawLine(pen,x,y-3.5f,x,y);Dot(g,color,x,y+3.3f,1);
                }
                else if(action==ActionKind.Waiting)
                {
                    g.DrawArc(pen,x-7,y-6.5f,14,12,143,305);
                    g.DrawLine(pen,x-5.5f,y+3.4f,x-6.5f,y+7.2f);g.DrawLine(pen,x-6.5f,y+7.2f,x+.3f,y+5.6f);
                    for(int i=-1;i<=1;i++) Dot(g,color,x+i*3.4f,y-.5f,.85f);
                }
                else
                {
                    g.DrawArc(pen,x-7,y-7,14,14,-5,273);g.DrawArc(pen,x-1,y-11,13,11,93,128);
                }
            }
        }
        static string Elapsed(long when,bool age)
        {
            if(when<=0)return "";
            int sec=(int)Math.Min(100000,Math.Max(0,(WorkTracker.Now-when)/1000));
            if(age && sec<60)return "刚刚";
            if(age)return (sec<3600?(sec/60)+" 分钟":(sec/3600)+" 小时")+"前";
            return sec>=3600?(sec/3600)+"时"+((sec/60)%60)+"分":(sec/60)+":"+(sec%60).ToString("00");
        }
        internal static string Describe(ActionKind action)
        {
            switch(action)
            {
                case ActionKind.Waiting:return "等你答复";
                case ActionKind.Finished:return "新回复";
                case ActionKind.Failed:return "需检查";
                case ActionKind.Stopped:return "已停止";
                case ActionKind.Reviewing:return "核对结果";
                case ActionKind.Working:return "执行中";
                case ActionKind.Disconnected:return "未找到本地会话";
                default:return "最近对话";
            }
        }
        internal static string Status(Entry e)
        {
            if(e.Historical && e.Mode==ActionKind.Finished)return "已回复";
            if(e.Mode==ActionKind.Waiting && e.Approval)return "需要批准";
            if(e.Mode==ActionKind.Working){
                if(!String.IsNullOrEmpty(e.Step))return e.Step;
                return e.Started>0?"已开始":"继续任务";
            }
            return Describe(e.Mode);
        }
        internal static string Details(Entry e)
        {
            if(e==null)return "";
            string label=Status(e);
            if(e.Mode==ActionKind.Working && e.Commands+e.Changes>0){
                string changes=e.Changes>0?e.Changes+" 次改动":"";
                string commands=e.Commands>0?e.Commands+" 次命令":"";
                label+="  ·  "+changes+(changes!=""&&commands!=""?"  ·  ":"")+commands;
            }
            bool age=e.Mode!=ActionKind.Working || e.Started==0;
            string time=Elapsed(age?Math.Max(e.StepAt,e.Changed):e.Started,age);
            return time.Length>0?label+"  ·  "+time:label;
        }
        internal string Head
        {
            get
            {
                if(Timed)return clock.Notice.Length>0?clock.Notice:clock.Paused?"已暂停":clock.Title;
                return Lead!=null?Status(Lead):"新建对话";
            }
        }
        internal string CompactName
        {
            get{
                if(Timed)return clock.TaskDue?Cut(clock.TaskTitle,10):clock.Text;
                if(Lead==null)return "Codex";
                return Cut(Inbox.ShortName(Lead,prefs.Titles),10);
            }
        }
        internal int Width
        {
            get{
                if(Hint)return inbox.Status.Active<=1?32:inbox.Status.Active<10?44:inbox.Status.Active<100?51:57;
                int text=0;foreach(char ch in CompactName)text+=ch<128?8:14;
                int more=!Timed && (Actionable?inbox.AttentionCount:inbox.Rows.Count)>1?36:0;
                return Math.Min(269,Math.Max(105,53+text+Head.Length*13+more));
            }
        }
        internal int Capacity=MaxRows;
        internal int ShowRows {get{return Math.Min(Capacity,Math.Max(1,Cards.Count));}}
        internal int FullHeight {get{return FirstHeight+(ShowRows-1)*RowH;}}
        internal int FirstHeight {get{return 62;}}
        internal bool HasPreview {
            get{
                if(!prefs.Titles || !prefs.ShowPreviews)return false;
                foreach(var e in Cards)if(!String.IsNullOrEmpty(e.Preview))return true;
                return false;
            }
        }
        internal int MaxScroll {get{return Math.Max(0,Cards.Count-ShowRows);}}
        internal RectangleF Rail {get{return new RectangleF(ExpandedW+1,7,8,FullHeight-14);}}
        internal RectangleF Thumb(int offset){
            var r=Rail;
            float h=Math.Min(r.Height,Math.Max(20,r.Height*ShowRows/Math.Max(1,Cards.Count)));
            return new RectangleF(r.Left,r.Top+(r.Height-h)*offset/Math.Max(1,MaxScroll),r.Width,h);
        }
        internal int OffsetAt(float y,float grab){
            var r=Rail;
            float free=r.Height-Thumb(0).Height;
            return free<=0?0:Math.Min(MaxScroll,Math.Max(0,(int)Math.Round(MaxScroll*(y-r.Top-grab)/free)));
        }
        internal static float Ease(float x){return x<=0?0:x>=1?1:x*x*(3-2*x);}
        internal float First=-1,Second=-1;
        internal RectangleF Sheet(int index,float w,float h,float amount)
        {
            if(index==0)return new RectangleF(0,0,w,Math.Min(h,ClosedHeight+(FirstHeight-ClosedHeight)*amount));
            float stage=index==1?First:Second;
            if(stage<0)stage=amount;
            float part=Ease((stage-.06f)/.94f);
            float y=FirstHeight+7+RowH*(index-1)-7*(1-part);
            if(part<.05f || h<y+2)return RectangleF.Empty;
            float inset=3*Math.Min(index,2)+(1-part)*9;
            return new RectangleF(inset,y,w-2*inset,Math.Max(1,Math.Min(53*part,h-y)));
        }
        static bool Notice(Entry item){return item!=null && !item.Historical && Inbox.Terminal(item);}
        RectangleF HistoryButton(Entry item,float width){
            if(ResultOnly || inbox.Recent.Count==0)return RectangleF.Empty;
            // The blank inbox leaves its second line entirely to the two launch buttons.
            float end=item==null?66:Notice(item)?40:13;
            float span=inbox.Recent.Count<10?64:70;
            return new RectangleF(width-end-span,item==null?4:32,span,22);
        }
        internal int Hit(float x,float y,int scroll)
        {
            if(MaxScroll>0 && Rail.Contains(x,y))return TrackBar;
            if(x<0 || x>=ExpandedW || y<0 || y>=FullHeight)return Nothing;
            if(y<FirstHeight)
            {
                if(y<32 && x>ExpandedW-32)return Close;
                if(!ResultOnly && y<32 && x>ExpandedW-61)return Pin;
                if(ResultOnly && Cards.Count==0)return Nothing;
                if(HistoryButton(scroll<Cards.Count?Cards[scroll]:null,ExpandedW).Contains(x,y))return History;
                if(Cards.Count==0)return y>=27?(x<ExpandedW/2?NewChat:NewWeb):Nothing;
                if(scroll>=Cards.Count)return Nothing;
                bool done=Notice(Cards[scroll]);
                if(done && y>=32 && x>ExpandedW-36)return ClearRow-scroll;
                return scroll;
            }
            for(int i=1;i<ShowRows && i+scroll<Cards.Count;i++)
            {
                var part=Sheet(i,ExpandedW,FullHeight,1);
                if(part.Contains(x,y))
                    return Notice(Cards[scroll+i]) && x>part.Right-40 ? ClearRow-(scroll+i) : scroll+i;
            }
            return Nothing;
        }
        internal static void Frost(Graphics g,RectangleF area,float rad,bool dark,bool acrylic,bool hover,float opacity)
        {
            if(area.Width<4 || area.Height<4 || opacity<=0)return;
            var r=area;r.Inflate(-.55f,-.55f);
            using(var path=Rounded(r,Math.Min(rad,r.Height*.5f)))
            {
                // One outer contour for the material and the foreground. No rectangular wash.
                for(int i=1;i<5;i++)
                using(var p=new Pen(Ink.Alpha(Color.FromArgb((dark?9:7)-i,30,28,27),opacity),i*1.8f))g.DrawPath(p,path);
                int alpha=acrylic?(dark?182:155):(dark?227:232);
                int tone=dark?(hover?49:36):(hover?255:251);
                if(hover)alpha+=12;
                using(var b=new SolidBrush(Ink.Alpha(Color.FromArgb(alpha,tone,tone,tone),opacity)))g.FillPath(b,path);
                using(var p=new Pen(Ink.Alpha(Color.FromArgb(dark?51:198,Color.White),opacity),.91f))g.DrawPath(p,path);
                if(!dark)
                using(var p=new Pen(Ink.Alpha(Color.FromArgb(24,22,22,21),opacity),.68f)){
                    var outer=r;outer.Inflate(.47f,.47f);
                    using(var edge=Rounded(outer,Math.Min(rad+.48f,outer.Height/2)))g.DrawPath(p,edge);
                }
            }
        }
        void Badge(Graphics g,Entry e,float x,float y,Color ink)
        {
            string key=e==null?"plus":e.Historical?"history":e.Mode==ActionKind.Working?(e.Step=="已更新文件"?"file":"terminal"):
                e.Mode==ActionKind.Waiting?(e.Approval?"shield":"chat"):e.Mode==ActionKind.Finished?"reply":null;
            if(key!=null)Ink.Icon(g,key,x,y,ink,18);else Symbol(g,e.Mode,x,y,ink);
        }
        static bool Needs(Entry e){return e!=null && !e.Historical && (e.Mode==ActionKind.Waiting || Inbox.Terminal(e));}
        // A barely moving ellipsis is enough during ordinary work. Its
        // footprint never depends on the conversation title or its contents.
        void HintDots(Graphics g,float w,float h,float opacity,float phase)
        {
            int count=inbox.Status.Active;
            float cx=count>1?14.75f:w*.5f;
            for(int i=0;i<3;i++){
                float wave=prefs.Eco?.52f:(float)(.5+.5*Math.Cos(phase-i*.93));
                Dot(g,Ink.Alpha(Fore,opacity*(.30f+.55f*wave)),cx+(i-1)*5.9f,h/2+.45f-wave*.9f,1.32f+wave*.31f);
            }
            if(count>1 && w>=40)
                Label(g,count>99?"99+":count.ToString(),tiny,Ink.Alpha(Fore,opacity*.82f),26,h/2-9.5f,w-31,19,middle);
        }
        void Chip(Graphics g,float w,float opacity,float pulse)
        {
            var state=g.Save();g.TranslateTransform(0,-3);
            string head=Head,name=CompactName;
            bool alert=Actionable && !Timed;
            Color main=Ink.Alpha(Fore,opacity),secondary=Ink.Alpha(Muted,opacity),ink=Ink.Alpha(Signal,opacity);
            if(Timed)Ink.Icon(g,clock.Standing?"stand":"focus",20,19,clock.Standing?ink:main,18);
            else if(alert){
                Dot(g,Ink.Alpha(ink,.12f+(float)Math.Cos(pulse)*.035f),18,19,6.4f);
                Dot(g,ink,18,19,3.35f);
            }else Badge(g,Lead,21,19,main);
            int other=(alert?inbox.AttentionCount:inbox.Rows.Count)-1;
            float end=w-14;
            if(!Timed && other>0){
                Pill(g,Ink.Alpha(main,.075f),w-39,9,30,20,10);
                Label(g,other>99?"99+":"+"+other,tiny,main,w-39,8,30,21,middle);end=w-44;
            }
            float start=alert?30:35;
            float chip=head.Length*14f+5;
            Label(g,head,summary,main,start,4,chip,29,left);
            if(name.Length>0 && end>start+chip+11){
                Label(g,name,Timed && !clock.TaskDue?digits:small,secondary,start+chip+3,4,end-start-chip-1,29,right);
            }
            g.Restore(state);
        }
        void Control(Graphics g,int index,string glyph,float x,float y,int hot,float opacity,bool active)
        {
            var color=active?Signal:hot==index?Fore:Muted;
            lenses.Plate(g,prefs.Dark,active?LensKind.Selected:LensKind.Quiet,x-11.5f,y-11.5f,23,23,11.5f,index,opacity);
            Ink.Icon(g,glyph,x,y,Ink.Alpha(color,opacity),17);
        }
        static string TimeLabel(Entry e)
        {
            if((e.Mode==ActionKind.Working || e.Mode==ActionKind.Reviewing) && e.Started>0)
                return Elapsed(e.Started,false);
            if(e.Changed<1 || e.Changed>DateTime.MaxValue.Ticks/TimeSpan.TicksPerMillisecond)return "";
            return new DateTime(e.Changed*TimeSpan.TicksPerMillisecond,DateTimeKind.Utc).ToLocalTime().ToString("HH:mm",CultureInfo.InvariantCulture);
        }
        internal string Caption(Entry e)
        {
            if(prefs.Titles && prefs.ShowPreviews && !String.IsNullOrWhiteSpace(e.Preview))return e.Preview;
            string more="";
            if(e.Changes>0)more="改动 "+e.Changes+" 次";
            if(e.Commands>0 && e.Changes==0)more="执行 "+e.Commands+" 次命令";
            if(e.Mode==ActionKind.Working){
                string changes=e.Changes>0?"  ·  改动 "+e.Changes:"";
                if(e.Commands>0 && Status(e)=="已执行命令")return "已执行 "+e.Commands+" 条命令"+changes;
                string commands=e.Commands>0?"  ·  命令 "+e.Commands:"";
                return Status(e)+changes+commands;
            }
            if(e.Started>0 && e.Changed>e.Started && Inbox.Terminal(e)){
                var sec=(e.Changed-e.Started)/1000;
                string span=sec<60?Math.Max(1,sec)+" 秒":(sec/60)+" 分钟";
                more=(more==""?"":" "+more+"   ·   ")+"用时 "+span;
            }
            return Status(e)+(more==""?"":"   ·   "+more);
        }
        void WriteCard(Graphics g,RectangleF r,int pos,int scroll,int hot,float alpha,bool first)
        {
            if(alpha<=.01f || r.Width<110 || r.Height<20)return;
            var e=pos<Cards.Count?Cards[pos]:null;
            var c=Ink.Alpha(Fore,alpha);var sub=Ink.Alpha(Muted,alpha);
            var accent=Ink.Alpha(Signal,alpha);
            bool controls=first && (hot==scroll || hot==Pin || hot==Close || hot==ClearRow-pos || hot==NewChat || hot==NewWeb || hot==History);
            bool hasButtons=first && (controls || Pinned || ResultOnly);
            float y=r.Top+(first?19.3f:16.2f),second=r.Top+(first?43.3f:36.6f);
            var history=first?HistoryButton(e,r.Width):RectangleF.Empty;
            if(e==null){
                if(ResultOnly)return;
                float room=history.IsEmpty?r.Width-92:history.Left-20;
                Label(g,clock.Notice.Length>0?clock.Notice:"新对话",bold,clock.Notice.Length>0?accent:c,15,3,room,25,left);
                float wide=(r.Width-36)/2;
                for(int i=0;i<2;i++){
                    float x=14+i*(wide+8);
                    int id=i==0?NewChat:NewWeb;
                    lenses.Plate(g,prefs.Dark,LensKind.Soft,x,28,wide,26,13,id,alpha);
                    Label(g,i==0?"Codex":"ChatGPT",digits,c,x,28,wide,25,middle);
                }
            }else{
                bool alert=Needs(e),showMark=Notice(e) && (hot==pos || hot==ClearRow-pos || first);
                float start=r.Left+23;
                bool notice=first && !ResultOnly && clock.Notice.Length>0;
                float room=notice?(hasButtons?138:91):(hasButtons?(ResultOnly?39:66):55);
                if(alert){
                    float cx=r.Left+13;
                    if(e.Mode==ActionKind.Waiting){
                        Dot(g,Ink.Alpha(accent,.14f),cx,y,5.3f);Dot(g,accent,cx,y,2.95f);
                    }else Dot(g,accent,cx,y,2.8f);
                }
                Label(g,Inbox.ShortName(e,prefs.Titles),first?title:regular,c,start,y-13,r.Right-start-room,26,left);
                if(notice)
                    Label(g,clock.Notice,small,accent,r.Right-room+2,y-11,79,22,right);
                else if(!hasButtons)
                    Label(g,TimeLabel(e),tiny,sub,r.Right-55,y-11,40,22,right);
                float end=showMark?40:15;
                if(!history.IsEmpty)end=r.Right-history.Left+5;
                string caption=Caption(e);
                bool snippet=prefs.Titles && prefs.ShowPreviews && !String.IsNullOrEmpty(e.Preview);
                if(snippet){
                    string state=Status(e);
                    float labelW=state.Length*11.3f+5;
                    Label(g,state,small,alert?accent:sub,start,second-11,labelW,22,left);
                    Label(g,caption,small,sub,start+labelW+3,second-11,r.Right-start-end-labelW-3,22,left);
                }else{
                    Label(g,caption,small,alert && e.Mode!=ActionKind.Finished?accent:sub,start,second-11,r.Right-start-end,22,left);
                }
                if(showMark)Control(g,ClearRow-pos,"tick",r.Right-21,second,hot,alpha,false);
            }
            if(!history.IsEmpty){
                var ink=hot==History?c:sub;
                lenses.Plate(g,prefs.Dark,LensKind.Soft,history.X,history.Y,history.Width,history.Height,11,History,alpha);
                Ink.Icon(g,"history",history.X+12,history.Y+11,ink,14);
                Label(g,ShowHistory?"收起":"最近 "+inbox.Recent.Count,small,ink,history.X+18,history.Y,history.Width-21,21,middle);
            }
            if(hasButtons){
                if(!ResultOnly)Control(g,Pin,Pinned?"pinned":"pin",r.Right-46,y,hot,alpha,Pinned);
                Control(g,Close,"close",r.Right-19,y,hot,alpha,false);
            }
        }
        internal void Paint(Graphics g,float w,float h,float open,float dpi,int scroll,int hot,bool acrylic,float pulse)
        {
            g.SmoothingMode=SmoothingMode.AntiAlias;
            g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
            lenses.Dpi=dpi;g.ScaleTransform(dpi,dpi);g.TranslateTransform(Pad,Pad+4);
            scroll=Math.Max(0,Math.Min(scroll,MaxScroll));
            var top=Sheet(0,w,h,open);
            bool micro=Hint && open<.55f;
            Frost(g,top,Corner,prefs.Dark,acrylic,hot==scroll,micro?.83f+.17f*Ease(open/.55f):1);
            float folded=1-Ease((open-.06f)/.36f);
            if(folded>0 && ShowClosed){
                if(micro)HintDots(g,w,top.Height,folded,pulse);
                else if(w>84 && h>24)Chip(g,w,folded*Ease((w-84)/30),pulse);
            }
            float a=Ease((open-.40f)/.48f);
            if(a>.001f){
                var mask=g.Save();
                if(open<.999f)using(var path=Rounded(top,Corner))g.SetClip(path,CombineMode.Intersect);
                WriteCard(g,top,scroll,scroll,hot,a,true);
                g.Restore(mask);
                for(int i=1;i<ShowRows && scroll+i<Cards.Count;i++){
                    var r=Sheet(i,w,h,open);
                    if(r.Width<2 || r.Height<10)continue;
                    int id=scroll+i;
                    Frost(g,r,Corner,prefs.Dark,acrylic,hot==id,Ease((r.Height-8)/35));
                    float alpha=Ease((r.Height-35)/17);
                    if(alpha<.001f)continue;
                    var clip=g.Save();
                    if(r.Height<52.99f)using(var path=Rounded(r,Corner))g.SetClip(path,CombineMode.Intersect);
                    WriteCard(g,r,id,scroll,hot,alpha,false);
                    g.Restore(clip);
                }
            }
            if(open>.99f && MaxScroll>0){
                var r=Rail;var thumb=Thumb(scroll);
                bool over=hot==TrackBar;
                Pill(g,Color.FromArgb(over?192:120,prefs.Dark?Color.Black:Color.White),r.X,r.Y,r.Width,r.Height,4);
                Pill(g,Ink.Alpha(Fore,over?.95f:.76f),thumb.X+1.5f,thumb.Y,thumb.Width-3,thumb.Height,3);
            }
            if(!ResultOnly && clock.Active){
                float n=w-48;Pill(g,Ink.Alpha(Muted,.15f),24,top.Height-3,n,1.65f,1);
                Pill(g,Fore,24,top.Height-3,n*clock.Progress,1.65f,1);
            }
            g.ResetTransform();
        }
        public void Dispose(){lenses.Dispose();regular.Dispose();bold.Dispose();small.Dispose();digits.Dispose();tiny.Dispose();title.Dispose();summary.Dispose();left.Dispose();middle.Dispose();right.Dispose();}
    }
}
