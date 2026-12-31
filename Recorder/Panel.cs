using System;
using Rectangle=System.Drawing.Rectangle;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using System.Windows.Automation;
using System.Web.Script.Serialization;
using Forms=System.Windows.Forms;
using Brush=System.Windows.Media.Brush;
using Brushes=System.Windows.Media.Brushes;
using Color=System.Windows.Media.Color;
using Point=System.Windows.Point;
using Path=System.IO.Path;
using Image=System.Windows.Controls.Image;
using FontFamily=System.Windows.Media.FontFamily;
using InKey=System.Windows.Input.Key;
using Shape=System.Windows.Shapes.Path;

namespace Rossi.Recording
{
    internal enum UiCommand { None, Toggle, Pause, Hide, Exit, Save, Region, Folder, OpenFolder, Play, Reveal, Arm, Clip, Launch }
    internal sealed class Notice
    {
        internal Stage State;
        internal long Elapsed,Bytes,Written,Skipped,Updated;
        internal bool Replaying;
        internal long Buffered;
        internal string File,Encoder,Hint;
        internal VideoPlan Plan;
        internal int Countdown;
        internal static Notice From(RecorderSession s)
        {
            return new Notice { State=s.Status,Elapsed=s.Elapsed,Bytes=s.Bytes,Written=s.Written,Skipped=s.Skipped,Updated=s.Unique,
                File=s.Path,Encoder=s.EncoderName,Plan=s.Plan,Hint=s.Hint,Countdown=s.Countdown,
                Replaying=s.Replaying,Buffered=s.Buffered };
        }
    }
    internal sealed partial class RecordWindow : DeskSurface
    {
        internal const int W=500,H=620;
        readonly Config cfg;
        internal Target SourceTarget {get;private set;}
        internal string ActiveFile {get;private set;}
        internal event Action<UiCommand> Command;
        internal Func<int,int,bool> BindKey;
        internal bool ToggleBusy,PauseBusy;
        internal bool EditingKey {get{return keyIndex>=0;}}
        internal bool DialogOpen {get;set;}
        internal string StartGuard(bool replay)
        {
            if(page==Page.Windows) return "请先选定要录的窗口，或返回录屏首页";
            if(page==Page.Replay && !replay) return "请点「开启游戏回录」，或返回首页开始普通录制";
            if(menu!=null) return "请先完成当前选择";
            return null;
        }
        enum Page { Home, Settings, Windows, History, Status, Replay }
        Page page;
        Notice status;
        Brush coral,red;
        Grid body;
        FrameworkElement menu;
        int keyIndex=-1;
        readonly DispatcherTimer bannerTimer=new DispatcherTimer {Interval=TimeSpan.FromSeconds(3)};
        Border banner;
        TextBlock elapsedText,bytesText,framesText;
        static BitmapImage Art()
        {
            using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("Rossi.Portrait")) {
                var b=new BitmapImage();b.BeginInit();b.CacheOption=BitmapCacheOption.OnLoad;b.StreamSource=stream;b.EndInit();b.Freeze();return b;
            }
        }
        sealed class RossiPreferences {public bool Dark {get;set;}}
        static bool Theme(Config c)
        {
            if(c.Theme>0) return c.Theme==2;
            try {
                string path=Path.Combine(Path.GetDirectoryName(Config.SettingsPath),"preferences.json");
                if(new FileInfo(path).Length<16384) {
                    var p=new JavaScriptSerializer().Deserialize<RossiPreferences>(File.ReadAllText(path));
                    if(p!=null) return p.Dark;
                }
            } catch(Exception){}
            return false;
        }
        internal RecordWindow(Config config,bool testing):base(Theme(config),testing,testing,Art())
        {
            cfg=config;
            Title="洛茜 · 录屏"; Width=W;Height=H;
            ShowInTaskbar=!testing;
            ((Window)this).Icon=portrait;
            SourceTarget=Target.Initial(cfg);
            bannerTimer.Tick+=(s,e)=>ClearBanner();
            Closed+=(s,e)=>bannerTimer.Stop();
            PreviewKeyDown+=KeyDownHere;
            Deactivated+=(s,e)=>{if(menu!=null) Dismiss();};
            RenderPanel();
        }
        internal void Open(Rectangle? testArea=null)
        {
            if(IsVisible) {if(!fixture)Activate();return;}
            if(page==Page.Home || page==Page.Settings || page==Page.Replay) RenderPanel();
            var handle=new WindowInteropHelper(this).EnsureHandle();
            var screen=Forms.Screen.FromPoint(Forms.Cursor.Position);
            var area=screen.WorkingArea;
            // The hidden window can have the DPI of a different monitor.
            if(!fixture && Forms.Screen.FromHandle(handle).DeviceName!=screen.DeviceName)
                Win.SetWindowPos(handle,IntPtr.Zero,area.Left+12,area.Top+12,0,0,Win.MOVE);
            float scale=Win.Dpi(handle);
            if(fixture) {
                area=testArea??new Rectangle(Forms.SystemInformation.VirtualScreen.Left-3800,-2200,3400,2000);
            }
            int left=area.X+(area.Width-(int)(W*scale))/2,top=area.Y+(area.Height-(int)(H*scale))/2;
            PresentNear(area,area.Location,scale,W,H,0,left,top);
            if(!fixture)MoveIn(body,0,4,140);
        }
        internal void SetTarget(Target value)
        {
            if(value==null) return;
            RememberTarget(value);
            Go(Page.Home);Request(UiCommand.Save);
        }
        void RememberTarget(Target value)
        {
            SourceTarget=value;
            cfg.LastMode=!value.Display?1:value.Region.IsEmpty?0:2;
            if(value.Display) cfg.Monitor=value.Device;
        }
        internal void FolderChanged(){Go(Page.Home);Request(UiCommand.Save);}
        internal void Request(UiCommand cmd) {if(Command!=null) Command(cmd);}
        internal void Say(string message)
        {
            ClearBanner();
            var label=Txt(message,12.5,onSolid,true);
            label.TextWrapping=TextWrapping.Wrap;
            label.TextAlignment=TextAlignment.Center;
            banner=Box(solid,14,label);banner.Padding=M(16,9,16,9);
            banner.MaxWidth=W-52;banner.HorizontalAlignment=HorizontalAlignment.Center;
            banner.VerticalAlignment=VerticalAlignment.Bottom;banner.Margin=M(16,0,16,95);
            banner.IsHitTestVisible=false;
            Put(Root,banner);Panel.SetZIndex(banner,90);MoveIn(banner,0,3);
            bannerTimer.Start();
        }
        void ClearBanner()
        {
            bannerTimer.Stop();
            if(banner!=null){Root.Children.Remove(banner);banner=null;}
        }
        void Go(Page target)
        {
            page=target;
            RenderPanel();
            if(!fixture && IsVisible) MoveIn(body,0,4,125);
        }
        void Change(Action change)
        {
            change();RenderPanel();Request(UiCommand.Save);
        }
        void KeyDownHere(object sender,KeyEventArgs e)
        {
            if(EditingKey) {
                e.Handled=true;
                if(e.Key==InKey.Escape) {Dismiss();return;}
                if(e.Key==InKey.LeftCtrl || e.Key==InKey.RightCtrl || e.Key==InKey.LeftShift || e.Key==InKey.RightShift ||
                    e.Key==InKey.LeftAlt || e.Key==InKey.RightAlt || e.SystemKey==InKey.LeftAlt || e.SystemKey==InKey.RightAlt) return;
                SetKey(Shortcuts.FromKey(e));return;
            }
            if(e.Key!=InKey.Escape) return;
            e.Handled=true;
            if(menu!=null){Dismiss();return;}
            if(page==Page.Home || page==Page.Status) Request(UiCommand.Hide); else Go(Page.Home);
        }
        static string Fps(int value){return value+" fps";}
        static string Resolution(int height){return height==0?"原画":height+"p";}
        static readonly string[] Qualities={"省空间","高清","超清"};
        static string DurationLabel(int minutes)
        {
            if(minutes==0) return "不限时";
            return minutes%60==0?minutes/60+" 小时":minutes+" 分钟";
        }
        static string SizeLabel(long bytes)
        {
            if(bytes<1024*1024*1024) return (bytes/1048576d).ToString("0.0",CultureInfo.InvariantCulture)+" MB";
            return (bytes/1073741824d).ToString("0.00",CultureInfo.InvariantCulture)+" GB";
        }
        static string Remaining(long seconds)
        {
            if(seconds<60) return "不足 1 分钟";
            long hours=seconds/3600,minutes=seconds%3600/60;
            if(hours==0) return minutes+" 分钟";
            if(hours>=24 || minutes==0) return hours+" 小时";
            return hours+" 小时 "+minutes+" 分";
        }
        string Shortcut(bool pause)
        {
            bool busy=pause?PauseBusy:ToggleBusy;
            return busy?"快捷键冲突":Shortcuts.Name(pause?cfg.PauseKey:cfg.ToggleKey);
        }
        void RenderPanel()
        {
            Dismiss(); ClearBanner(); actions.Clear(); Root.Children.Clear();light.Clear();
            elapsedText=bytesText=framesText=null;
            bool night=Theme(cfg);
            if(night!=dark) {PaintTheme(night);ApplyMaterial(fixture);}
            coral=Tone("D54A40","FF897D");red=Tone("B63830","FF9F94");
            var main=Put(Root,GridOf("*","54 *"));main.Margin=M(21,0,21);
            Header(Put(main,GridOf("* A","*")));
            body=Put(main,new Grid(),0,1);
            switch(page) {
                case Page.Home: Home();break;
                case Page.Settings: Settings();break;
                case Page.Status: Live();break;
                case Page.Windows: WindowList();break;
                case Page.History: History();break;
                case Page.Replay: ReplaySetup();break;
            }
        }
        void Header(Grid top)
        {
            top.Background=Brushes.Transparent;DragRegion(top);top.Margin=M(-3,0,-7);
            var left=Put(top,Row());
            bool back=page!=Page.Home && page!=Page.Status;
            if(back) left.Children.Add(Tool("back","返回","prev",()=>Go(Page.Home),fg,29,18));
            else left.Children.Add(Symbol("record",coral,23));
            string heading=page==Page.Settings?"录屏设置":page==Page.Windows?"选择窗口":page==Page.History?"最近录制":
                page==Page.Replay || (page==Page.Status && status.Replaying)?"游戏回录":"洛茜录屏";
            var title=Txt(heading,16,fg,true);title.Margin=M(back?3:8);left.Children.Add(title);
            var right=Put(top,Row(),1);
            if(page==Page.Home) {
                var replay=WithSymbol("replay","游戏回录","replay",()=>Go(Page.Replay),30);
                replay.Margin=M(0,0,8);replay.ToolTip="手动开启后，随时保存刚才的片段";
                right.Children.Add(replay);
                right.Children.Add(IconButton("recent","最近录制","history",()=>Go(Page.History)));
                right.Children.Add(Tool("settings","录屏设置","gear",()=>Go(Page.Settings),sub,32,17));
                var line1=Rule(line,true);line1.Height=14;line1.Margin=M(7,0,7);right.Children.Add(line1);
            }
            right.Children.Add(Tool("hide","收进托盘，保留快捷键","minus",()=>Request(UiCommand.Hide),sub,32,18));
            bool busy=Busy();
            right.Children.Add(Tool("close",busy?"收进托盘，继续录制":"退出录屏","x",()=>Request(busy?UiCommand.Hide:UiCommand.Exit),sub,32,18));
        }
        bool Busy()
        {
            return page==Page.Status && status!=null && status.State!=Stage.Cancelled &&
                status.State!=Stage.Error && status.State!=Stage.Saved;
        }

        void Home()
        {
            var layout=Put(body,GridOf("*","134 16 42 14 68 13 42 14 1 68 42 16 54 *"));
            HeaderArt(Put(layout,new Grid()));
            Profiles(Put(layout,new Grid(),0,2));
            var plan=cfg.Plan(SourceTarget.Size);
            var options=Put(layout,GridOf("* 10 * 10 *","*"),0,4);
            int height=Math.Min(plan.Size.Width,plan.Size.Height);
            var output=cfg.Height>height && SourceTarget.Valid?height+"p 原画":Resolution(cfg.Height);
            Put(options,Select("resolution","分辨率",output,ResolutionChoices));
            Put(options,Select("fps","帧率",Fps(cfg.Fps),b=>Choices(b,Config.Rates,cfg.Fps,Fps,v=>cfg.Fps=v)),2);
            Put(options,Select("quality","画质",cfg.Bitrate>0?cfg.Bitrate+" Mbps":Qualities[cfg.Quality],QualityChoices),4);
            var devices=Put(layout,GridOf("* 10 * 10 *","*"),0,6);
            Put(devices,SourceTarget.Display?
                Switch("system","系统声","speaker",cfg.SystemAudio,()=>cfg.SystemAudio=!cfg.SystemAudio):WindowSound());
            Put(devices,Switch("microphone","麦克风","mic",cfg.Microphone,()=>cfg.Microphone=!cfg.Microphone),2);
            Put(devices,Switch("cursor","鼠标指针","pointer",cfg.Cursor,()=>cfg.Cursor=!cfg.Cursor),4);
            Put(layout,Rule(line),0,8);
            Storage(Put(layout,GridOf("34 * A 4 A","*"),0,9),plan);
            var time=Put(layout,GridOf("* 12 *","*"),0,10);
            Put(time,SmallSelect("delay","倒计时",cfg.Delay==0?"立即开始":cfg.Delay+" 秒","delay",
                b=>Choices(b,Config.Delays,cfg.Delay,v=>v==0?"立即开始":v+" 秒",v=>cfg.Delay=v)));
            Put(time,SmallSelect("limit","定时停止",DurationLabel(cfg.LimitMinutes),"clock",
                b=>Choices(b,new[]{0,5,10,15,30,45,60,90,120,180,240},cfg.LimitMinutes,DurationLabel,v=>cfg.LimitMinutes=v,()=>Number(false))),2);
            Put(layout,RecordButton("begin","开始录制","record",Shortcut(false),()=>Request(UiCommand.Toggle)),0,12);
            var foot=Put(layout,Row(),0,13);foot.HorizontalAlignment=HorizontalAlignment.Center;
            string format="MP4   ·   "+plan.Codec+(plan.Hevc?" 硬件编码":plan.Software?" CPU 兼容":" 自动")+"   ·   "+plan.Bitrate/1000000+" Mbps";
            var pair=Row();pair.Margin=M(9,0,9);
            pair.Children.Add(Txt(format,11.5,sub));
            var arrow=Symbol("down",sub,13);arrow.Margin=M(5);pair.Children.Add(arrow);
            Button codec=null;
            codec=ActionButton("codec","编码格式 "+format,pair,()=>Choices(codec,new[]{0,2,1},cfg.Hevc?1:cfg.Software?2:0,
                v=>v==0?"H.264   ·   自动（硬件优先）":v==2?"H.264   ·   CPU 兼容":"H.265   ·   需硬件编码和 HEVC 播放",
                v=>{cfg.Hevc=v==1;cfg.Software=v==2;},null,290),null,12);
            codec.ToolTip="H.264 自动模式在硬件编码启动失败时改用 CPU。遇到驱动问题可选 CPU 兼容，建议从 720p、30 fps 开始。";
            codec.Height=28;foot.Children.Add(codec);
            if(ToggleBusy || PauseBusy) {
                var warning=Btn("busyKey","快捷键冲突，去设置",()=>Go(Page.Settings),false,null,28);
                warning.Margin=M(7);foot.Children.Add(warning);
            }
        }
        void HeaderArt(Grid parent)
        {
            var glass=Box(Wash(Tone("CCFFF9F4","6D494341"),Tone("A1F7E2DB","504C3936"),18),21);
            glass.BorderBrush=Wash(Tone("FBFFFFFF","43FFFFFF"),Tone("7FC99E91","12FFFFFF"),70);
            glass.BorderThickness=new Thickness(1);
            Put(parent,glass);
            var art=Put(parent,new Grid{IsHitTestVisible=false,ClipToBounds=true});
            var glow=new RadialGradientBrush(((SolidColorBrush)Tone("B5FFCF95","61D98357")).Color,Colors.Transparent) {
                Center=new Point(.78,.65),GradientOrigin=new Point(.78,.65),RadiusX=.36,RadiusY=.76};
            Put(art,Box(glow,21));
            var deco=Put(art,new Canvas{Width=185,Height=130,HorizontalAlignment=HorizontalAlignment.Right});
            AddStar(deco,27,28,9);AddStar(deco,32,87,5);AddStar(deco,161,31,6);AddStar(deco,152,102,10);
            var figure=Put(art,Face(130,130));figure.HorizontalAlignment=HorizontalAlignment.Right;
            figure.Margin=M(0,4,23,0);
            var content=Put(parent,GridOf("*","34 23 11 34"));
            content.Margin=M(20,15,164,14);
            var line1=Put(content,GridOf("A *","*"));
            Put(line1,Symbol(SourceTarget.Display?(SourceTarget.Region.IsEmpty?"monitor":"region"):"window",fg,21));
            var label=Put(line1,Txt(SourceTarget.Title,18,fg,true),1);label.Margin=M(9);label.ToolTip=SourceTarget.Title;
            string dimensions=SourceTarget.Size.Width+" × "+SourceTarget.Size.Height;
            int rate=SourceTarget.RefreshRate;
            string hz=rate>0 && SourceTarget.Region.IsEmpty?"    ·    "+rate+" Hz":"";
            bool ready=SourceTarget.Valid && !SourceTarget.Minimized;
            var details=Put(content,Txt(ready?dimensions+hz:SourceTarget.Minimized?"请先还原窗口":"请在下方重新选择录制来源",12.5,ready?sub:red),0,1);details.Margin=M(1);
            if(ready) details.ToolTip="预计输出  "+cfg.Plan(SourceTarget.Size).Resolution+"   ·   "+Fps(cfg.Fps)+
                (rate!=0 && cfg.Fps>rate?"\n录制帧率高于屏幕刷新率，可能会重复画面。":"");
            var choices=Put(content,GridOf("* 5 * 5 *","*"),0,3);choices.MaxWidth=238;choices.HorizontalAlignment=HorizontalAlignment.Left;
            choices.Width=234;
            Put(choices,ModeButton("screen","全屏",SourceTarget.Display && SourceTarget.Region.IsEmpty,SelectScreen));
            Put(choices,ModeButton("window","窗口",!SourceTarget.Display,b=>Go(Page.Windows)),2);
            Put(choices,ModeButton("region","区域",!SourceTarget.Region.IsEmpty,b=>Request(UiCommand.Region)),4);
        }
        void AddStar(Canvas canvas,double x,double y,double size)
        {
            var star=new Shape {Width=size,Height=size,Stretch=Stretch.Fill,Fill=Tone("F9FFFFFF","B4FFDEC6"),
                Data=Geometry.Parse("M5 0 Q5 5 10 5 Q5 5 5 10 Q5 5 0 5 Q5 5 5 0 Z")};
            Canvas.SetLeft(star,x);Canvas.SetTop(star,y);canvas.Children.Add(star);
        }
        Button ModeButton(string id,string text,bool selected,Action<Button> command)
        {
            var label=Txt(text,12.5,selected?red:sub,selected);label.HorizontalAlignment=HorizontalAlignment.Center;
            Button b=null;
            b=ActionButton(id,text,label,()=>command(b),selected?chosen:null,16);
            b.Height=31;return b;
        }
        void Profiles(Grid holder)
        {
            var glass=Put(holder,new ButtonGlass(this,dark,LensKind.Selected,21,null));
            segmented=holder;glass.SharedLight=false;
            var group=Put(holder,GridOf("* *","*"));group.Margin=M(3,3,3,3);
            for(int i=0;i<2;i++) {
                bool game=i==0,selected=cfg.Game==game;
                string title=game?"游戏流畅":"高清视频";
                var row=Row();row.HorizontalAlignment=HorizontalAlignment.Center;
                row.Children.Add(Symbol(game?"game":"film",selected?fg:sub,18));
                var text=Txt(title,13.5,selected?fg:sub,selected);text.Margin=M(7);row.Children.Add(text);
                Put(group,ActionButton(game?"profileGame":"profileVideo",title,row,()=>{
                    if(cfg.Game!=game) Change(()=>cfg.Select(game));
                },null,18,true),i).ToolTip=game?"游戏和高动态画面，独立记忆分辨率、帧率和画质":"影片和长时间录制，独立记忆参数";
            }
            glass.Pair(group,!cfg.Game);
        }
        FrameworkElement Select(string id,string title,string value,Action<Button> pick)
        {
            var grid=GridOf("*","24 5 39");
            var t=Put(grid,Txt(title,12,sub));t.Margin=M(6);
            var row=GridOf("* 16","*");row.Margin=M(14,0,11);
            Put(row,Txt(value,13.5,fg,true));Put(row,Symbol("down",sub,15),1);
            Button b=null;
            b=Put(grid,ActionButton(id,title+" "+value,row,()=>pick(b),ink,15),0,2);
            b.ToolTip=title+"  ·  "+value;
            return grid;
        }
        Button SmallSelect(string id,string title,string value,string glyph,Action<Button> pick)
        {
            var row=GridOf("24 A * 16","*");row.Margin=M(13,0,11);
            Put(row,Symbol(glyph,sub,17));Put(row,Txt(title,12.5,sub),1);
            var t=Put(row,Txt(value,12.5,fg,true),2);
            t.HorizontalAlignment=HorizontalAlignment.Right;t.Margin=M(3,0,7);
            Put(row,Symbol("down",dim,15),3);
            Button b=null;b=ActionButton(id,title+" "+value,row,()=>pick(b),ink,17);
            return b;
        }
        Button WindowSound()
        {
            int active=!cfg.SystemAudio?0:cfg.WindowAudio?1:2;
            string[] names={"关闭播放声","仅应用声","全部系统声"};
            string[] options={"关闭播放声","只录所选应用及子进程","所有应用的系统声"};
            var row=GridOf("24 * 15","*");row.Margin=M(11,0,10);
            Put(row,Symbol("speaker",active>0?fg:sub,17));
            Put(row,Txt(names[active],12.5,active>0?fg:sub,active>0),1);
            Put(row,Symbol("down",sub,15),2);
            Button button=null;
            button=ActionButton("appSound","窗口播放声 "+options[active],row,()=>Choices(button,new[]{1,2,0},active,v=>options[v],v=>{
                cfg.SystemAudio=v>0;
                if(v>0) cfg.WindowAudio=v==1;
            },null,217),active>0?chosen:ink,16);
            button.ToolTip="仅应用声会排除其他应用，但可能包括同一浏览器的其他标签页";
            return button;
        }
        Button Switch(string id,string title,string glyph,bool on,Action change)
        {
            var group=GridOf("24 * 27","*");group.Margin=M(11,0,10);
            Put(group,Symbol(glyph,on?fg:sub,17));Put(group,Txt(title,12.5,on?fg:sub,on),1);
            var knob=Box(Brushes.White,7);
            knob.Width=knob.Height=12;knob.Margin=new Thickness(2);
            knob.HorizontalAlignment=on?HorizontalAlignment.Right:HorizontalAlignment.Left;
            var bar=Put(group,Box(on?coral:Tone("40817E79","49FFFFFF"),9,knob),2);
            bar.Height=16;
            var button=ActionButton(id,title+(on?" 开":" 关"),group,()=>Change(change),on?chosen:ink,16);
            button.ToolTip=id=="system"?"录制默认输出设备播放的所有声音":id=="microphone"?"混入默认麦克风，可在设置调节音量":"视频里显示鼠标指针";
            return button;
        }
        void Storage(Grid row,VideoPlan plan)
        {
            Put(row,Symbol("folder",sub,22));
            var info=Put(row,new StackPanel{VerticalAlignment=VerticalAlignment.Center},1);
            string folder=cfg.Folder.TrimEnd('\\');
            string name=Path.GetFileName(folder);
            var title=Txt(string.IsNullOrEmpty(name)?cfg.Folder:name,13.5,fg,true);
            title.ToolTip=cfg.Folder;info.Children.Add(title);
            string path=Directory.Exists(cfg.Folder)?cfg.Folder:Path.GetPathRoot(cfg.Folder);
            long free=Disk.Free(path);
            string format=free<0?"":Disk.FileSystem(path);
            long limit=Disk.FileLimit(format);
            string size="约 "+SizeLabel(plan.BytesPerHour)+" / 小时";
            bool low=free>=0 && !Disk.CanRecord(free,plan);
            bool limited=limit!=long.MaxValue;
            string help=low?"空间不足，请更换文件夹":free<0?size:
                (limited?format+"   ·   单段约 ":size+"   ·   可录约 ")+Remaining(Disk.Estimate(plan,free,limit));
            var hint=Txt(help,11.5,(low || limited)?red:sub);
            hint.ToolTip=limited?help+"。此磁盘有单文件大小限制，长录建议使用 NTFS 或 exFAT。":help;
            hint.Margin=M(0,4);
            info.Children.Add(hint);
            var select=Put(row,Btn("folder","更换",()=>Request(UiCommand.Folder),false,null,32),2);
            select.ToolTip="选择保存位置";select.Margin=M(7);
            Put(row,IconButton("openFolder","打开保存文件夹","open",()=>Request(UiCommand.OpenFolder)),4);
        }
    }
}
