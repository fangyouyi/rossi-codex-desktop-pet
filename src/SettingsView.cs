using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Text;
using System.Drawing.Drawing2D;

namespace Rossi
{
    // Every control draws and registers its hit area together, in logical
    // coordinates. The same renderer drives the real window and QA previews.
    internal enum Key
    {
        None, Close, New, NewWeb, Inbox, Acknowledge, Reveal, StandOff, Stand30, Stand45, Stand60,
        Codex, Style, Companion, Screenshot, Alerts, Progress, Quiet, AutoLook, Pointer, NoLook,
        Hover, Titles, Preview, White, Black, Size, Fast, Normal, Economy, Top, Full, Dim,
        Focus25, Focus45, Focus50, Break, CustomTimer, PauseTimer, Stop, SkipBreak, Reminder, Roam, Nap, Last, Next, Play, Live,
        Locate, Pass, Hide, Exit, Library,
        CaptureNow, CaptureLater, CaptureShortcut, Loupe, OmitPet, AutoRead, ShotMotion,
        Square, Soft, Rounded, Rounder, Translate, ClosePins, Launch
    }
    internal sealed class SettingsView : IDisposable
    {
        internal const int W=364,H=532,Pad=9,Radius=29;
        internal const float RailX=26,RailEnd=W-26;
        internal const int Choices=16;
        internal static readonly string[] Names={"摸摸头","吃饼干","喝杯茶","走两步","打盹","打招呼","开心跳跃","看鼠标","看资料","操作电脑","等回复","任务完成","沮丧","向左走","向右走","自然待机"};
        internal static readonly Pose[] Actions={Pose.Pat,Pose.Snack,Pose.Tea,Pose.East,Pose.Nap,Pose.Wave,Pose.Jump,Pose.Look,Pose.Check,Pose.Work,Pose.Wait,Pose.Done,Pose.Sad,Pose.West,Pose.East,Pose.Rest};
        internal readonly Dictionary<Key,RectangleF> Targets=new Dictionary<Key,RectangleF>();
        readonly Dictionary<Key,Spring> toggles=new Dictionary<Key,Spring>();
        readonly NativeLenses lenses=new NativeLenses();
        readonly Dictionary<Key,Spring> choices=new Dictionary<Key,Spring>();
        readonly Prefs p;
        readonly Inbox inbox;
        readonly ClockState timer;
        readonly Painter artist;
        readonly Font nameFont=new Font("Microsoft YaHei UI",18.2f,FontStyle.Bold,GraphicsUnit.Pixel);
        readonly Font label=new Font("Microsoft YaHei UI",14f,FontStyle.Regular,GraphicsUnit.Pixel);
        readonly Font bold=new Font("Microsoft YaHei UI",13.4f,FontStyle.Bold,GraphicsUnit.Pixel);
        readonly Font button=new Font("Microsoft YaHei UI",12.5f,FontStyle.Regular,GraphicsUnit.Pixel);
        readonly Font hint=new Font("Microsoft YaHei UI",11.9f,FontStyle.Regular,GraphicsUnit.Pixel);
        readonly Font medium=new Font("Segoe UI Semibold",13,FontStyle.Regular,GraphicsUnit.Pixel);
        readonly StringFormat left=Format(StringAlignment.Near),middle=Format(StringAlignment.Center),right=Format(StringAlignment.Far);
        Graphics g;
        Color main,sub,accent,shadow;
        internal Key Hot,Down;
        internal int Tab,Option;
        internal bool Through,Dimmed,Hidden;
        internal bool ShortcutBusy;
        internal int PinCount;
        internal readonly Spring Indicator=new Spring(26,.86,.001);
        readonly Spring slide=new Spring(23,.93,.002);
        internal bool Moving
        {
            get{
                if(Indicator.Moving || slide.Moving || lenses.Moving)return true;
                foreach(var value in choices.Values)if(value.Moving)return true;
                foreach(var value in toggles.Values)if(value.Moving)return true;
                return false;
            }
        }
        internal SettingsView(Prefs prefs,Inbox items,ClockState clock,Painter sprites)
        {
            p=prefs;inbox=items;timer=clock;artist=sprites;
            slide.Snap(1);
        }
        internal void SetTab(int index,bool snap)
        {
            if(Tab!=index && !snap){slide.Snap(0);slide.Goal=1;}
            Tab=index;
            if(snap){Indicator.Snap(index);slide.Snap(1);}else Indicator.Goal=index;
        }
        internal bool Track(float x,float y){return lenses.Aim(x,y);}
        internal void ClearLight(){lenses.Reset();}
        internal bool Advance(double dt)
        {
            if(p.Eco)dt=2;
            bool change=Indicator.Advance(dt) | slide.Advance(dt) | lenses.Tick((int)Hot,(int)Down,0,dt,p.Eco);
            foreach(var v in choices.Values)change|=v.Advance(dt);
            foreach(var v in toggles.Values)change|=v.Advance(dt);
            return change;
        }
        static StringFormat Format(StringAlignment side)
        {
            return new StringFormat{Alignment=side,LineAlignment=StringAlignment.Center,
                Trimming=StringTrimming.EllipsisCharacter,FormatFlags=StringFormatFlags.NoWrap};
        }
        void Text(string s,Font font,Color ink,float x,float y,float w,StringFormat alignment)
        {
            using(var b=new SolidBrush(ink))g.DrawString(s,font,b,new RectangleF(x,y-15,w,30),alignment);
        }
        void T(string s,Font font,Color ink,float x,float y,float w){Text(s,font,ink,x,y,w,left);}
        void Mid(string s,Font font,Color ink,float x,float y,float w){Text(s,font,ink,x,y,w,middle);}
        void Pill(Color c,float x,float y,float w,float h,float r){Glass.Pill(g,c,x,y,w,h,r);}
        void Rule(float y){Ink.Line(g,Ink.Alpha(main,.115f),.82f,24,y,W-24,y);}
        bool Register(Key key,float x,float y,float w,float h)
        {
            Targets[key]=new RectangleF(x,y,w,h);
            return Hot==key && (Down==Key.None || Down==key);
        }
        internal Key Hit(float x,float y)
        {
            foreach(var item in Targets)if(item.Value.Contains(x,y))return item.Key;
            return Key.None;
        }
        internal static int SizeAt(float x)
        {
            return Math.Min(380,Math.Max(120,(int)Math.Round(120+260*(x-RailX)/(RailEnd-RailX))));
        }
        void Lens(Key id,LensKind kind,float x,float y,float w,float h,float radius){
            lenses.Plate(g,p.Dark,kind,x,y,w,h,radius,(int)id);
        }
        void IconBtn(Key key,string symbol,float x,float y,float size)
        {
            bool on=Register(key,x-16,y-16,32,32);
            Lens(key,LensKind.Quiet,x-14,y-14,28,28,14);
            Ink.Icon(g,symbol,x,y,on?main:sub,size);
        }
        void Button(Key key,string text,string icon,float x,float y,float w,float h,bool strong)
        {
            Register(key,x,y,w,h);
            Color ink=main;
            Lens(key,strong?LensKind.Primary:LensKind.Soft,x,y,w,h,h*.5f);
            if(icon!=null)Ink.Icon(g,icon,x+17,y+h/2,ink,15);
            float offset=icon==null?0:18;
            Mid(text,strong?bold:button,ink,x+offset,y+h/2-.65f,w-offset);
        }
        void Segments(float x,float y,float width,float height,Key first,int picked,params string[] labels)
        {
            lenses.Plate(g,p.Dark,LensKind.Rail,x,y,width,height,height/2);
            float dx=(width-6)/labels.Length;
            Spring slider;
            if(first==Key.Codex)slider=Indicator;
            else if(!choices.TryGetValue(first,out slider)){
                slider=new Spring(30,.86,.001);slider.Snap(picked);choices.Add(first,slider);
            }
            if(p.Eco)slider.Snap(picked);
            else slider.Goal=picked;
            float tab=Math.Max(0,Math.Min(labels.Length-1,(float)slider.Value));
            float grow=Math.Min(Math.Min(dx*tab,dx*(labels.Length-1-tab)),Math.Min(5,.46f*Math.Abs((float)slider.Velocity)));
            lenses.Plate(g,p.Dark,LensKind.Selected,x+3+dx*tab,y+3,dx,height-6,(height-6)/2,(int)first+picked,1,grow);
            lenses.LightOnRail(g,p.Dark,(int)first,labels.Length,x,y,width,height);
            for(int i=0;i<labels.Length;i++)
            {
                Key id=(Key)((int)first+i);
                float l=x+3+dx*i;
                bool on=Register(id,l,y,dx,height);
                bool active=picked==i;
                Mid(labels[i],active?bold:button,active || on?main:sub,l,y+height/2-.75f,dx);
            }
        }
        void Toggle(Key key,string text,float y,bool value,bool enabled,float height=38)
        {
            bool on=enabled && Register(key,16,y-height/2,W-32,height);
            Lens(key,LensKind.Quiet,14,y-height/2+1,W-28,height-2,height/2-1);
            T(text,label,enabled?main:Ink.Alpha(sub,.63f),23,y-.75f,254);
            Spring state;
            if(!toggles.TryGetValue(key,out state)){
                state=new Spring(28,.89,.002);
                state.Snap(value?1:0);toggles.Add(key,state);
            }
            state.Goal=value?1:0;
            float t=(float)Math.Min(1,Math.Max(0,state.Value));
            float x=W-62;
            lenses.Plate(g,p.Dark,LensKind.Rail,x,y-10,38,20,10);
            Pill(Ink.Alpha(main,enabled?.085f:.04f),x,y-10,38,20,10);
            if(t>0)Pill(Ink.Alpha(p.Dark?Color.FromArgb(201,198,194):Color.FromArgb(60,59,58),t),x,y-10,38,20,10);
            Glass.Dot(g,shadow,x+10+18*t,y+.6f,8.4f);
            var fill=p.Dark && t>.52f?Color.FromArgb(49,49,49):Color.FromArgb(254,254,254);
            Glass.Dot(g,fill,x+10+18*t,y,8.1f);
            lenses.Plate(g,p.Dark && t>.52f,LensKind.Soft,x+2+18*t,y-8,16,16,8,(int)key,on?1:.84f);
        }
        internal string HeaderStatus{get{
            if(p.SaveFailed)return "设置未保存";
            return timer.Standing || timer.Finished || timer.Water?timer.Notice:"提示词";
        }}
        void TopBar()
        {
            Register(Key.Library,12,9,124,55);Lens(Key.Library,LensKind.Quiet,12,9,124,55,18);
            Bitmap head=artist.Portrait;
            float k=48f/Math.Max(head.Width,head.Height);
            g.DrawImage(head,new RectangleF(17,13,head.Width*k,head.Height*k));
            T("洛茜",nameFont,main,65,27,85);
            string status=HeaderStatus;
            bool alert=status!="提示词";
            T(status,hint,alert?accent:sub,66,49,80);
            if(!alert)Ink.Icon(g,"next",111,49,sub,11);
            lenses.Plate(g,p.Dark,LensKind.Rail,149,20,164,34,17);
            Register(Key.New,149,18,85,38);Register(Key.NewWeb,234,18,80,38);
            lenses.Plate(g,p.Dark,LensKind.Soft,151,22,82,30,15,(int)Key.New,1,0,false);
            lenses.Plate(g,p.Dark,LensKind.Soft,235,22,76,30,15,(int)Key.NewWeb,1,0,false);
            lenses.LightOnRail(g,p.Dark,(int)Key.New,2,149,20,164,34);
            Ink.Icon(g,"plus",165,37,main,15);
            Mid("Codex",medium,main,173,36.3f,56);
            Mid("ChatGPT",medium,main,234,36.3f,77);
            IconBtn(Key.Close,"close",335,37,18);
            Segments(20,73,W-40,36,Key.Codex,Tab,"Codex","外观","陪伴","截图");
        }
        void Footer(Key key,string icon,string text,float x,bool active)
        {
            bool on=Register(key,x,481,83,43);
            var color=active || (on && key==Key.Exit)?accent:on?main:sub;
            Lens(key,active?LensKind.Selected:LensKind.Quiet,x+1,486,81,34,17);
            float offset=text.Length<=2?19:13;
            Ink.Icon(g,icon,x+offset,503,color,17);
            Mid(text,hint,color,x+offset+9,502,83-offset-13);
        }
        void FocusRow()
        {
            int n=inbox.Rows.Count;
            float width=inbox.HasNotice?241:W-34;
            Register(Key.Inbox,17,126,width,62);
            Lens(Key.Inbox,LensKind.Quiet,16,127,width,60,17);
            if(n>0)ConversationMark.Draw(g,lenses,inbox.Rows[0],p.Dark,41,157,32,1);
            else{
                Glass.Dot(g,Ink.Alpha(main,.074f),41,157,17.5f);
                Ink.Icon(g,"history",41,157,main,18);
            }
            string headline=n==0?"开始一段对话":Inbox.ShortName(inbox.Rows[0],p.Titles);
            string detail=n==0?"从桌面打开 Codex":Glass.Status(inbox.Rows[0])+"  ·  查看对话";
            T(headline,bold,main,66,145,width-88);
            T(detail,hint,n==0?sub:ConversationMark.Label(inbox.Rows[0],p.Dark),66,167,width-85);
            Ink.Icon(g,"next",width-4,157,sub,16);
            if(inbox.HasNotice)Button(Key.Acknowledge,"清除提醒",null,266,141,74,31,false);
        }
        void Work()
        {
            FocusRow();
            Rule(194);
            T("收起时",label,main,23,222,79);
            Segments(116,205,224,34,Key.Alerts,p.ActivityDisplay,"轻提示","常显","按需");
            T("视线",label,main,23,267,85);
            Segments(116,250,224,34,Key.AutoLook,!p.Gaze?2:p.WatchCodex?0:1,"自动","鼠标","关闭");
            Rule(301);
            Toggle(Key.Reveal,"有新结果时自动展开",328,!p.QuietMode && p.RevealResults,!p.QuietMode);
            Toggle(Key.Hover,"悬停展开",370,p.AutoOpen,true);
            Toggle(Key.Titles,"显示对话标题",412,p.Titles,true);
            Toggle(Key.Preview,"预览问题和回复首行",454,p.Titles && p.ShowPreviews,p.Titles);
        }
        void Swatch(Key key,string icon,string name,float x,bool dark)
        {
            bool active=p.Dark==dark;
            bool on=Register(key,x,135,154,60);
            var paper=dark?Color.FromArgb(232,54,54,53):Color.FromArgb(230,253,253,253);
            Color ink=Ink.Text(dark);
            Pill(paper,x,136,154,56,19);
            lenses.Plate(g,dark,active?LensKind.Selected:LensKind.Soft,x,136,154,56,19,(int)key);
            using(var path=Glass.Rounded(new RectangleF(x,136,154,56),19))
            using(var pen=new Pen(Ink.Alpha(main,active?.39f:on?.24f:.08f),active?1.2f:.7f))g.DrawPath(pen,path);
            Ink.Icon(g,icon,x+25,164,ink,21);
            T(name,label,ink,x+45,163,72);
            if(active){
                Glass.Dot(g,ink,x+131,164,9);
                Ink.Icon(g,"tick",x+131,164,paper,13);
            }
        }
        void Appearance()
        {
            Swatch(Key.White,"sun","雾白",22,false);
            Swatch(Key.Black,"moon","墨黑",188,true);
            T("角色大小",label,main,23,224,168);
            Text(p.Size.ToString(),medium,sub,244,224,96,right);
            var k=(p.Size-120)/260f;
            float loc=RailX+k*(RailEnd-RailX);
            bool on=Register(Key.Size,16,239,W-32,32);
            Pill(Ink.Alpha(main,.145f),RailX,253,RailEnd-RailX,4,2);
            Pill(main,RailX,253,Math.Max(2,loc-RailX),4,2);
            Glass.Dot(g,Ink.Alpha(main,.15f),loc,255.7f,10.5f);
            Glass.Dot(g,Color.White,loc,255,9.4f);
            lenses.Plate(g,false,LensKind.Selected,loc-9.4f,245.6f,18.8f,18.8f,9.4f,(int)Key.Size);
            if(on || Down==Key.Size)Glass.Dot(g,Color.FromArgb(55,55,55),loc,255,3.3f);
            T("流畅度",label,main,23,304,90);
            Segments(116,287,224,35,Key.Fast,p.Eco?2:p.FrameLimit==60?0:1,"流畅","均衡","节能");
            T(p.Eco?"减少动画与背景模糊":p.FrameLimit==60?"跟随屏幕，静止时降频":"最高 30 帧，静止时降频",hint,sub,23,343,190);
            Button(Key.Launch,"启动与更新","gear",218,327,123,32,false);
            Toggle(Key.Top,"窗口置顶",378,p.Top,true);
            Toggle(Key.Full,"最大化或全屏时避让（Codex 除外）",416,p.Fullscreen,true);
            Toggle(Key.Dim,"半透明角色",454,Dimmed,true);
        }
        Pixels thumb;
        int shown=-1;
        void ActionSample()
        {
            if(shown!=Option)
            {
                if(thumb==null)thumb=new Pixels(new Size(Painter.W,Painter.H));
                var pose=Actions[Option];
                double t=pose==Pose.Jump?.42:pose==Pose.Wave?.39:pose==Pose.East || pose==Pose.West?0:.77;
                artist.Render(thumb,new Scene{Pose=pose,Time=t,Now=t,Direction=5},1);
                thumb.G.Flush();shown=Option;
            }
            g.DrawImage(thumb.Image,new RectangleF(18,126,76,88));
            IconBtn(Key.Last,"back",108,171,18);
            IconBtn(Key.Next,"next",225,171,18);
            Mid(Names[Option],bold,main,124,159,85);
            Mid((Option+1)+" / "+Choices,medium,sub,124,181,85);
            Button(Key.Play,"播放","play",257,136,82,32,true);
            Button(Key.Live,"跟随任务",null,257,176,82,30,false);
        }
        void Company()
        {
            ActionSample();
            Rule(222);
            T(timer.Active?timer.Title+"  "+timer.Text:p.AutoCycle?"番茄钟 · 自动":"专注与休息",label,main,23,250,120);
            if(timer.Active){
                Button(Key.PauseTimer,timer.Paused?"继续":"暂停",null,148,236,55,28,false);
                Button(Key.Stop,"结束",null,209,236,55,28,false);
            }
            Button(Key.CustomTimer,"自定义",null,270,236,72,28,false);
            if(timer.Active && p.AutoCycle){
                string round=timer.Plan.Round(timer.Kind,p.CompletedFocus);
                var next=timer.NextKind;
                string phase=ClockState.NameOf(next)+" "+timer.Plan.Duration(next)+" 分";
                T((timer.Paused?"已暂停":"自动轮换")+"  "+round+"  ·  接着"+phase,hint,sub,23,294,timer.Breaking?223:315);
                if(timer.Breaking)Button(Key.SkipBreak,"跳过休息",null,253,278,89,32,false);
            }else{
                Button(Key.Focus25,"专注 25 分",null,22,276,74,36,false);
                Button(Key.Focus45,"专注 45 分",null,101,276,74,36,false);
                Button(Key.Focus50,"专注 50 分",null,180,276,74,36,false);
                Button(Key.Break,"休息 "+p.BreakLength+" 分",null,259,276,83,36,false);
            }
            T("提醒站立",label,main,23,343,91);
            Segments(107,326,233,34,Key.StandOff,p.StandMinutes==0?0:p.StandMinutes==30?1:p.StandMinutes==45?2:3,"关","30分","45分","60分");
            Toggle(Key.Reminder,"每 50 分钟提醒喝水",382,p.Reminder,true);
            Toggle(Key.Roam,"空闲时偶尔散步",416,!p.Stay,true);
            Toggle(Key.Nap,"空闲时打盹",454,p.AutoNap,true);
        }
        void CapturePage()
        {
            Button(Key.CaptureNow,"立即截图","camera",22,128,192,43,true);
            Button(Key.CaptureLater,"3 秒后截图","clock",222,128,120,43,false);
            T("全局快捷键",label,main,23,201,115);
            Button(Key.CaptureShortcut,ShotHotkey.Name((System.Windows.Forms.Keys)p.ShotKey),null,137,183,205,36,false);
            T(ShortcutBusy?"快捷键已被占用，点上方按键更换":"按住 Shift 右键点洛茜，也能截图",hint,ShortcutBusy?accent:sub,23,235,314);
            Rule(249);
            Toggle(Key.Loupe,"放大镜与像素色值",267,p.ShotLoupe,true,32);
            Toggle(Key.ShotMotion,"选框过渡动画",299,p.ShotMotion,true,32);
            Toggle(Key.OmitPet,"截图时隐藏洛茜",331,p.ShotHide,true,32);
            Toggle(Key.AutoRead,"选好区域后直接识字",363,p.ShotAutoRead,true,32);
            T("默认圆角",label,main,23,399,88);
            Segments(108,382,233,34,Key.Square,p.ShotRadius/8,"直角","8 px","16 px","24 px");
            Rule(424);
            Button(Key.Translate,"翻译设置","gear",22,434,148,34,false);
            if(PinCount>0)Button(Key.ClosePins,"关闭贴图 ("+PinCount+")","pin",177,434,165,34,false);
            else Mid("本地识别  中 · 英 · 日",hint,sub,177,450,165);
        }
        internal void Paint(Graphics canvas,float scale,bool native)
        {
            Targets.Clear();g=canvas;lenses.Dpi=scale;
            var state=g.Save();
            g.SmoothingMode=SmoothingMode.AntiAlias;
            g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
            g.InterpolationMode=InterpolationMode.HighQualityBicubic;
            g.ScaleTransform(scale,scale);g.TranslateTransform(Pad,Pad);
            main=Ink.Text(p.Dark);sub=Ink.Sub(p.Dark);accent=Ink.Signal(p.Dark);
            shadow=Color.FromArgb(20,25,24,23);
            Glass.Frost(g,new RectangleF(0,0,W,H),Radius,p.Dark,native,false,1);
            TopBar();
            var page=g.Save();
            g.TranslateTransform(0,5*(1-(float)slide.Value));
            if(Tab==0)Work();else if(Tab==1)Appearance();else if(Tab==2)Company();else CapturePage();
            g.Restore(page);
            Rule(477);
            Footer(Key.Locate,"locate","移到此屏",16,false);
            Footer(Key.Pass,"pointer",Through?"恢复":"穿透",99,Through);
            Footer(Key.Hide,Hidden?"eye":"hide",Hidden?"显示":"隐藏",182,Hidden);
            Footer(Key.Exit,"exit","退出",265,false);
            g.Restore(state);g=null;
        }
        public void Dispose()
        {
            lenses.Dispose();if(thumb!=null)thumb.Dispose();
            nameFont.Dispose();label.Dispose();bold.Dispose();button.Dispose();hint.Dispose();medium.Dispose();
            left.Dispose();middle.Dispose();right.Dispose();
        }
    }
}
