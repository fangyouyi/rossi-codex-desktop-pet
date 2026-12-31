using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Rossi.Recording
{
    internal sealed partial class RecordWindow
    {
        void ReplaySetup()
        {
            var plan=cfg.Plan(SourceTarget.Size);
            var layout=Put(body,GridOf("*","133 16 27 42 15 27 98 16 88 * 52 34"));
            var hero=Put(layout,new Grid{ClipToBounds=true});
            var panel=Box(Wash(Tone("CCFFF9F4","6D494341"),Tone("A1F7E2DB","504C3936"),18),21);
            panel.BorderBrush=Tone("B2FFFFFF","34FFFFFF");panel.BorderThickness=new Thickness(1);
            Put(hero,panel);
            var art=Put(hero,Face(130,130));art.HorizontalAlignment=HorizontalAlignment.Right;art.Margin=M(0,3,16);
            var star=Put(hero,new Canvas{Width=175,Height=126,HorizontalAlignment=HorizontalAlignment.Right,IsHitTestVisible=false});
            AddStar(star,24,25,10);AddStar(star,137,98,8);
            var info=Put(hero,GridOf("*","32 7 24 22 22"));info.Margin=M(20,12,155);
            Put(info,Txt("留住刚才的精彩瞬间",18,fg,true));
            var title=Put(info,Txt(SourceTarget.Title+"   ·   "+plan.Resolution,12.5,sub),0,2);
            title.ToolTip=SourceTarget.Title;
            string source=!cfg.SystemAudio?"播放声关":!SourceTarget.Display && cfg.WindowAudio?"仅应用声":"系统声";
            if(cfg.Microphone) source+=" + 麦克风";
            Put(info,Txt(plan.Codec+"   ·   "+plan.Fps+" fps   ·   "+source,12.5,sub),0,3);
            Put(info,Txt(cfg.LimitMinutes>0?"定时结束   ·   "+DurationLabel(cfg.LimitMinutes):"手动结束   ·   不限时",12,sub),0,4);
            Put(layout,Caption("回录时长"),0,2);
            var times=new[]{15,30,60};
            Put(layout,Radio("keep",new[]{"最近 15 秒","最近 30 秒","最近 60 秒"},
                Array.IndexOf(times,cfg.ReplaySeconds),i=>cfg.ReplaySeconds=times[i]),0,3);
            Put(layout,Caption("回录快捷键"),0,5);
            var keys=GridOf("*","* 1 *");
            var action=Put(keys,GridOf("28 * A","*"));action.Margin=M(13,0,7);
            Put(action,Symbol("replay",sub,17));
            Put(action,Txt("保存片段",13,fg,true),1);
            Put(action,WithSymbol("clipKey",Shortcuts.Name(cfg.ReplayKey),"key",()=>EditKey(false,true),32),2).VerticalAlignment=VerticalAlignment.Center;
            Put(keys,Rule(line),0,1);
            var stop=Put(keys,GridOf("28 * A","*"),0,2);stop.Margin=M(13,0,20);
            Put(stop,Symbol("stop",sub,17));Put(stop,Txt("结束回录",13,fg,true),1);
            var stopKey=Put(stop,Txt(ToggleBusy || cfg.ToggleKey==0?"面板或托盘":Shortcut(false),12.5,sub),2);
            stopKey.ToolTip="与开始或停止录制共用快捷键，可在录屏设置中更改";
            Put(layout,Box(tint,17,keys),0,6);
            int seconds=(int)(ReplayBuffer.Capacity*3600/plan.BytesPerHour);
            string estimate=seconds<cfg.ReplaySeconds?"按当前码率约能保留 "+Math.Max(1,seconds)+" 秒。":"实际时长随画面和关键帧变化。";
            var notes=Put(layout,Txt("开启后持续采集画面和所选声音，按保存才生成视频。结束时清空缓存。循环缓存最多 64 MiB，保存时会临时多用内存。"+estimate,12.5,sub),0,8);
            notes.TextWrapping=TextWrapping.Wrap;notes.LineHeight=22;notes.Margin=M(5,0,5);
            Put(layout,RecordButton("arm","开启游戏回录","replay",null,()=>Request(UiCommand.Arm)),0,10);
            var folder=Put(layout,Txt("保存到   "+cfg.Folder,11.5,sub),0,11);
            folder.HorizontalAlignment=HorizontalAlignment.Center;folder.Margin=M(10,0,10);folder.ToolTip=cfg.Folder;
        }
    }
}
