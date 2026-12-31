using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using FontFamily=System.Windows.Media.FontFamily;
using FilePath=System.IO.Path;

namespace Rossi.Recording
{
    internal sealed partial class RecordWindow
    {
        TextBlock Caption(string name)
        {
            var text=Txt(name,12.5,sub,true);text.Margin=M(4,0,0,2);return text;
        }
        Grid Radio(string id,string[] values,int current,Action<int> choose)
        {
            var g=GridOf("* * *","*");g.Margin=new Thickness(3);
            for(int i=0;i<values.Length;i++) {
                int n=i;
                var label=Txt(values[i],13,n==current?fg:sub,n==current);
                label.HorizontalAlignment=HorizontalAlignment.Center;
                Put(g,ActionButton(id+n,values[n],label,()=>Change(()=>choose(n)),n==current?chosen:null,14),n);
            }
            var wrap=new Grid();Put(wrap,Box(ink,20,g));return wrap;
        }
        Grid KeyRow(bool pause)
        {
            var g=GridOf("28 * A","*");g.Margin=M(13,0,7);
            Put(g,Symbol(pause?"pause":"record",sub,17));
            Put(g,Txt(pause?"暂停或继续":"开始或停止",13,fg,true),1);
            var label=Shortcut(pause);
            var b=Put(g,WithSymbol(pause?"pauseKey":"recordKey",label,"key",()=>EditKey(pause),32),2);
            b.VerticalAlignment=VerticalAlignment.Center;return g;
        }
        void EditKey(bool pause,bool clip=false)
        {
            var g=GridOf("*","29 28 24 16 34");g.Margin=new Thickness(20);
            Put(g,Txt(clip?"按下保存回录片段的快捷键":pause?"按下暂停或继续的快捷键":"按下开始或停止的快捷键",15,fg,true));
            Put(g,Txt("可用 Ctrl + Alt + 字母或 F1–F11",12.5,sub),0,1);
            Put(g,Txt("Esc 取消，已被占用的组合不会替换原设置。",12,sub),0,2);
            var row=Put(g,GridOf("A * A 7 A","*"),0,4);
            Put(row,Btn("pickNone","停用",()=>SetKey(0)));
            Put(row,Btn("pickCancel","取消",Dismiss),2);
            Put(row,Btn("pickDefault","恢复默认",()=>SetKey(clip?0x30047:pause?0x30050:0x30052),true),4);
            Pop(g,null,370,175); keyIndex=clip?2:pause?1:0;
        }
        void SetKey(int value)
        {
            bool pause=keyIndex==1,clip=keyIndex==2;
            if(!Shortcuts.Valid(value)){Say("请换个组合，已为截图和常用操作保留部分按键");return;}
            if(value!=0 && ((keyIndex!=0 && value==cfg.ToggleKey) || (!pause && value==cfg.PauseKey) || (!clip && value==cfg.ReplayKey))){
                Say("请为录制、暂停和保存回录选择不同的快捷键");return;
            }
            if(BindKey!=null && !BindKey(keyIndex,value)){Say("这个快捷键已被占用，请换一个");return;}
            Dismiss();
            Change(()=>{if(clip) cfg.ReplayKey=value;else if(pause){cfg.PauseKey=value;PauseBusy=false;}else{cfg.ToggleKey=value;ToggleBusy=false;}});
        }
        Grid Volume(bool microphone)
        {
            var g=GridOf("26 86 * 113","*");g.Margin=M(13,0,6);
            Put(g,Symbol(microphone?"mic":"speaker",sub,17));
            bool application=!SourceTarget.Display && cfg.WindowAudio;
            Put(g,Txt(microphone?"麦克风":application?"应用声":"系统声",13,fg,true),1);
            Put(g,Txt(microphone?"只调节录入音量":application?"所选应用及子进程":"默认输出设备",12,sub),2);
            int now=microphone?cfg.MicVolume:cfg.SystemVolume;
            Button b=null;
            b=Put(g,Btn(microphone?"micVolume":"playVolume",now+" %",()=>{
                var steps=microphone?new[]{20,40,60,80,100,125,150,175,200}:new[]{10,20,30,40,50,60,70,80,90,100};
                Choices(b,steps,now,v=>v+" %",v=>{if(microphone)cfg.MicVolume=v;else cfg.SystemVolume=v;});
            },false,"down",32),3);
            b.VerticalAlignment=VerticalAlignment.Center;return g;
        }
        void Settings()
        {
            var layout=Put(body,GridOf("*","29 100 12 28 100 12 28 40 12 28 40 16 42 10 * 12"));
            var top=Put(layout,GridOf("* A","*"));
            Put(top,Caption("全局快捷键"));
            Put(top,Btn("launch","启动与更新",()=>Request(UiCommand.Launch),false,"gear",27),1);
            var keys=GridOf("*","* 1 *");
            Put(keys,KeyRow(false));Put(keys,Rule(line),0,1);Put(keys,KeyRow(true),0,2);
            Put(layout,Box(tint,17,keys),0,1);
            Put(layout,Caption("录制音量"),0,3);
            var volume=GridOf("*","* 1 *");
            Put(volume,Volume(false));Put(volume,Rule(line),0,1);Put(volume,Volume(true),0,2);
            Put(layout,Box(tint,17,volume),0,4);
            Put(layout,Caption("录制状态提示"),0,6);
            Put(layout,Radio("indicator",new[]{"短暂提示","持续计时","仅托盘"},cfg.Indicator,i=>cfg.Indicator=i),0,7);
            Put(layout,Caption("外观"),0,9);
            Put(layout,Radio("theme",new[]{"跟随洛茜","浅雾白","暖炭灰"},cfg.Theme,i=>cfg.Theme=i),0,10);
            var awake=Put(layout,Switch("awake","录制时保持亮屏","monitor",cfg.KeepAwake,()=>cfg.KeepAwake=!cfg.KeepAwake),0,12);
            awake.ToolTip="仅在录制和回录时请求系统保持唤醒，会增加耗电。暂停或结束后释放。";
            var tips=Put(layout,Txt("暂停后恢复自动息屏，锁屏或手动睡眠会结束录制。开始后面板会收进托盘，点击托盘图标可随时找回。",12,sub),0,14);
            tips.TextWrapping=TextWrapping.Wrap;tips.LineHeight=21;tips.Margin=M(5,0,5);
        }
        Grid ListRow(string title,string detail,string glyph)
        {
            var line1=GridOf("44 *","*");line1.Margin=M(11,0,10);
            var badge=Put(line1,Box(ink,12,Symbol(glyph,sub,18)));
            badge.Width=badge.Height=35;badge.HorizontalAlignment=HorizontalAlignment.Left;
            var text=Put(line1,new StackPanel { VerticalAlignment=VerticalAlignment.Center },1);
            var caption=Txt(title,13.5,fg,true);text.Children.Add(caption);
            var description=Txt(detail,12,sub);description.Margin=M(0,3);text.Children.Add(description);
            return line1;
        }
        FrameworkElement Empty(string caption,string help)
        {
            var s=new StackPanel{HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center,Margin=M(10,0,10,42)};
            s.Children.Add(Face(112,112));
            var head=Txt(caption,15,fg,true);head.Margin=M(0,16);head.HorizontalAlignment=HorizontalAlignment.Center;s.Children.Add(head);
            var detail=Txt(help,12.5,sub);detail.Margin=M(0,8);detail.HorizontalAlignment=HorizontalAlignment.Center;s.Children.Add(detail);
            return s;
        }
        void WindowList()
        {
            var layout=Put(body,GridOf("*","42 10 * 56"));
            var all=fixture?new List<Target>():Target.Windows();
            if(fixture && !SourceTarget.Display && SourceTarget.Valid) all.Add(SourceTarget);
            var field=Field("filter","","搜索窗口",120);
            Put(layout,Input(field,"搜索窗口",true));
            var list=new StackPanel();
            var scroll=Put(layout,Scroll(list),0,2);
            Action fill=()=>{
                list.Children.Clear();
                foreach(var key in actions.Keys.Where(k=>k.StartsWith("source",StringComparison.Ordinal)).ToArray()) actions.Remove(key);
                foreach(var target in all) {
                    if(target.Title.IndexOf(field.Text,StringComparison.OrdinalIgnoreCase)<0) continue;
                    Target item=target;
                    var line1=ListRow(item.Title,item.Size.Width+" × "+item.Size.Height,"window");
                    var b=ActionButton("source"+list.Children.Count,item.Title,line1,()=>{
                        if(!item.Valid || item.Minimized) {Say("窗口已关闭或最小化，请刷新后重试");return;}
                        SetTarget(item);
                    },item.Handle==SourceTarget.Handle?chosen:null,14);
                    b.Height=60;b.ToolTip=item.Title;list.Children.Add(b);
                }
                if(list.Children.Count==0) {
                    var empty=Empty("没有找到窗口","请先还原要录制的窗口，再点刷新");
                    empty.Margin=M(10,85);list.Children.Add(empty);
                }
                scroll.ScrollToHome();
            };
            field.TextChanged+=(s,e)=>fill();fill();
            var foot=Put(layout,GridOf("* 12 A","*"),0,3);
            Put(foot,Txt("只录所选窗口的画面，最小化时会自动暂停。",12,sub));
            Put(foot,Btn("refresh","刷新",WindowListRefresh,false,"repeat",32),2).VerticalAlignment=VerticalAlignment.Center;
            if(!fixture) field.Focus();
        }
        void WindowListRefresh(){Go(Page.Windows);}
        void History()
        {
            var layout=Put(body,GridOf("*","46 8 * 42 8"));
            var controls=Put(layout,GridOf("27 * 6 A","*"));
            Put(controls,Symbol("folder",sub,18));
            Put(controls,Txt(cfg.Folder,12.5,sub),1).ToolTip=cfg.Folder;
            Put(controls,WithSymbol("browse","打开目录","open",()=>Request(UiCommand.OpenFolder),32),3).VerticalAlignment=VerticalAlignment.Center;
            FileInfo[] items=null;
            try {
                var d=new DirectoryInfo(cfg.Folder);
                if(d.Exists) items=d.EnumerateFiles("洛茜 *.mp4").Where(f=>f.Length>0 && f.Extension.Equals(".mp4",StringComparison.OrdinalIgnoreCase))
                    .OrderByDescending(f=>f.Name).Take(30).ToArray();
            } catch(Exception){Say("无法读取保存目录");}
            if(items==null || items.Length==0) {
                Put(layout,Empty("还没有录像","完成录制后，可以在这里回看"),0,2);
                return;
            }
            var list=new StackPanel();
            Put(layout,Scroll(list),0,2);
            foreach(var file in items) {
                FileInfo item=file;
                var row=GridOf("* 39","60");
                var line1=ListRow(FilePath.GetFileNameWithoutExtension(item.Name),SizeLabel(item.Length)+"   ·   MP4","play");
                int index=list.Children.Count;
                Put(row,ActionButton("clip"+index,"播放 "+item.Name,line1,()=>{ActiveFile=item.FullName;Request(UiCommand.Play);},null,14));
                Put(row,IconButton("reveal"+index,"在文件夹中显示","open",()=>{ActiveFile=item.FullName;Request(UiCommand.Reveal);}),1);
                list.Children.Add(row);
            }
            var line2=Put(layout,Txt("显示当前文件夹最近的 30 段录像",12,sub),0,3);line2.HorizontalAlignment=HorizontalAlignment.Center;
        }
        internal void DisplayStatus(Notice notice)
        {
            bool changed=notice==null || status==null || page!=Page.Status || status.State!=notice.State || status.Hint!=notice.Hint;
            if(status==notice) changed=true;
            status=notice;
            if(notice==null || notice.State==Stage.Cancelled) {Go(Page.Home);return;}
            if(changed) Go(Page.Status);
            else UpdateTimes();
        }
        void UpdateTimes()
        {
            if(elapsedText!=null) elapsedText.Text=status.State==Stage.Countdown?status.Countdown.ToString():Clips.Duration(status.Elapsed/VideoPlan.Second);
            if(bytesText!=null) bytesText.Text=SizeLabel(status.Bytes);
            if(framesText!=null) {
                framesText.Text=status.Replaying && Busy()?
                    (status.Buffered/VideoPlan.Second)+" 秒":status.Skipped>0?"跳过 "+status.Skipped+" 帧":status.Written+" 帧";
                if(!status.Replaying) framesText.ToolTip="已写入 "+status.Written+" 帧，收到新画面 "+status.Updated+
                    " 次，跳过 "+status.Skipped+" 个输出时刻。\n画面静止或片源帧率较低时，会沿用上一帧。";
            }
        }
        static string LabelFor(Stage state)
        {
            switch(state) {
                case Stage.Recording:return "正在录制";
                case Stage.Paused:return "已暂停";
                case Stage.Saving:return "正在保存";
                case Stage.Saved:return "录像已保存";
                case Stage.Error:return "录制遇到问题";
                case Stage.Countdown:return "即将开始";
                default:return "正在准备";
            }
        }
        void Live()
        {
            var s=status;
            bool busy=Busy(),error=s.State==Stage.Error,saved=s.State==Stage.Saved,paused=s.State==Stage.Paused;
            bool rolling=s.Replaying && busy;
            var plan=s.Plan??cfg.Plan(SourceTarget.Size);
            ActiveFile=s.File;
            var layout=Put(body,GridOf("*","12 126 12 30 66 28 22 86 16 66 * 50 29"));
            var art=Put(layout,Face(126,126),0,1);
            var glow=Box(new RadialGradientBrush(((SolidColorBrush)Tone("62FFD5B4","46CC7164")).Color,Colors.Transparent),80);
            glow.Width=272;glow.Height=170;glow.Margin=M(0,-22,0,-22);
            Put(layout,glow,0,1);Panel.SetZIndex(art,1);
            var badge=Put(layout,Row(),0,3);badge.HorizontalAlignment=HorizontalAlignment.Center;
            badge.Children.Add(Symbol(error?"warn":saved?"recorded":paused?"pause":"record",coral,18));
            var state=Txt(rolling && s.State==Stage.Recording?"回录中":LabelFor(s.State),16,red,true);state.Margin=M(6);badge.Children.Add(state);
            elapsedText=Put(layout,Txt("",44,fg,true),0,4);
            elapsedText.FontFamily=new FontFamily("Segoe UI Variable Display, Segoe UI");elapsedText.HorizontalAlignment=HorizontalAlignment.Center;
            var name=Put(layout,Txt(saved && !string.IsNullOrEmpty(s.File)?FilePath.GetFileName(s.File):SourceTarget.Title,13,sub),0,5);
            name.HorizontalAlignment=HorizontalAlignment.Center;name.ToolTip=s.File??SourceTarget.Title;
            var stats=GridOf("* 1 * 1 *","*");stats.Margin=M(0,15,0,15);
            Func<int,string,string,TextBlock> stat=(col,key,value)=>{
                var pair=Put(stats,new StackPanel { VerticalAlignment=VerticalAlignment.Center,HorizontalAlignment=HorizontalAlignment.Center },col);
                var v=Txt(value,14,fg,true);v.HorizontalAlignment=HorizontalAlignment.Center;pair.Children.Add(v);
                var k=Txt(key,11.5,sub);k.Margin=M(0,5);k.HorizontalAlignment=HorizontalAlignment.Center;pair.Children.Add(k);return v;
            };
            stat(0,"输出分辨率",plan.Resolution);
            Put(stats,Rule(line,true),1);Put(stats,Rule(line,true),3);
            framesText=stat(2,rolling?"已缓存":plan.Fps+" fps","");bytesText=stat(4,rolling?"缓存用量":"文件大小","");
            Put(layout,Box(tint,19,stats),0,7);
            string detail=s.Hint;
            if(string.IsNullOrWhiteSpace(detail)) {
                detail=saved?cfg.Folder:s.Encoder;
                if(busy && cfg.LimitMinutes>0) detail="录满 "+DurationLabel(cfg.LimitMinutes)+" 后自动停止";
                if(rolling) detail=(cfg.ReplayKey==0?"点击保存片段":("按 "+Shortcuts.Name(cfg.ReplayKey)+" 保存片段"))+"。结束回录时会清空未保存的缓存。";
            }
            var hint=Put(layout,Txt(detail,12.5,error?red:sub),0,9);
            hint.TextAlignment=TextAlignment.Center;hint.TextWrapping=TextWrapping.Wrap;hint.LineHeight=20;hint.ToolTip=detail??"";
            hint.Margin=M(12,0,12);
            bool hasFile=!string.IsNullOrEmpty(s.File) && s.Written>0;
            if(busy) {
                bool running=paused || s.State==Stage.Recording;
                var bar=Put(layout,GridOf(running?(rolling?"114 10 138 10 *":"* 12 *"):"*","*"),0,11);
                if(running) Put(bar,Btn("pause",paused?(rolling?"继续":"继续录制"):"暂停",()=>Request(UiCommand.Pause),false,paused?"play":"pause",50)).ToolTip=Shortcut(true);
                var b=running && rolling?Put(bar,Btn("end","结束回录",()=>Request(UiCommand.Toggle),false,"stop",50),2):
                    Put(bar,RecordButton("end",running?"停止并保存":s.State==Stage.Saving?"正在保存":"取消录制","stop",null,()=>Request(UiCommand.Toggle)),running?2:0);
                if(rolling && running)
                    Put(bar,RecordButton("clip","保存片段","replay",null,()=>Request(UiCommand.Clip)),4).ToolTip=Shortcuts.Name(cfg.ReplayKey);
                b.IsEnabled=s.State!=Stage.Saving;
                b.ToolTip=Shortcut(false);
            } else {
                var bar=Put(layout,GridOf(hasFile?"* 12 * 12 *":"*","*"),0,11);
                Put(bar,Btn("again","返回录屏",()=>{status=null;Go(Page.Home);},false,"prev",50));
                if(hasFile) {
                    Put(bar,WithSymbol("where","打开位置","folder",()=>Request(UiCommand.Reveal),50),2);
                    Put(bar,RecordButton("watch","播放","play",null,()=>Request(UiCommand.Play)),4);
                }
            }
            UpdateTimes();
        }
    }
}
