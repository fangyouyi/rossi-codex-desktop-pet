using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using Shape=System.Windows.Shapes.Path;
using InKey=System.Windows.Input.Key;

namespace Rossi.Recording
{
    internal sealed partial class RecordWindow
    {
        FrameworkElement Symbol(string name,Brush color,double size)
        {
            string shape;
            switch(name) {
                case "replay":shape="M3 6V11H8 M3.4 11A9 9 0 1 1 5.2 18M10.4 8.2L16.1 12L10.4 15.8Z";break;
                case "record":shape="M21 12A9 9 0 1 1 3 12A9 9 0 1 1 21 12Z";break;
                case "region":shape="M9 4H5Q4 4 4 5V9M15 4H19Q20 4 20 5V9M4 15V19Q4 20 5 20H9M15 20H19Q20 20 20 19V15M9 12H15M12 9V15";break;
                case "window":shape="M5 4H19Q21 4 21 6V18Q21 20 19 20H5Q3 20 3 18V6Q3 4 5 4ZM3 9H21M6 6.5H7";break;
                case "speaker":shape="M3 9H7L12 5V19L7 15H3Z M15.5 8.8Q18.8 12 15.5 15.2 M18.5 5.5Q25 12 18.5 18.5";break;
                case "mic":shape="M9 6A3 3 0 1 1 15 6V12A3 3 0 1 1 9 12Z M5.5 11.5A6.5 6.5 0 0 0 18.5 11.5M12 18V21M9 21H15";break;
                case "pointer":shape="M5 3L20 12L13.8 13.6L10.5 20.2Z M14 14L19 20";break;
                case "history":shape="M3 5V10H8 M3.4 10A9 9 0 1 1 5.2 18M12 7V12L16 14";break;
                case "game":shape="M8 6H16Q19 6 20 10L21.4 17Q21.7 21 18.5 19.2L15.5 16H8.5L5.5 19.2Q2.3 21 2.6 17L4 10Q5 6 8 6Z M6.6 11H10.6M8.6 9V13M14.4 12H14.6M17 10H17.2";break;
                case "film":shape="M3.5 8.8L20.2 5.2L19.6 2.6L3 6ZM3.5 8.8V19Q3.5 21 5.5 21H19Q21 21 21 19V9H3.5M8 5L10 7.5M13 4L15 6.5M10 12L15 15L10 18Z";break;
                case "folder":shape="M3 7Q3 5 5 5H10L12 7.5H19Q21 7.5 21 9.5V17.5Q21 20 18.5 20H5.5Q3 20 3 17.5Z M3 10H21";break;
                case "open":shape="M13 4H20V11M20 4L11 13M9 5H6Q4 5 4 7V18Q4 20 6 20H17Q19 20 19 18V15";break;
                case "delay":shape="M20.5 13.5A8.5 8.5 0 1 1 3.5 13.5A8.5 8.5 0 1 1 20.5 13.5M9.5 2H14.5M12 5V2M18.5 7L20 5.5M12 13.5L15 10";break;
                case "key":shape="M4 5H20Q22 5 22 7V17Q22 19 20 19H4Q2 19 2 17V7Q2 5 4 5Z M6 9H6.2M10 9H10.2M14 9H14.2M18 9H18.2M6 12H6.2M10 12H10.2M14 12H14.2M18 12H18.2M8 15.5H16";break;
                case "recorded":shape="M20 7L10 17L4 11";break;
                case "warn":shape="M12 8V13M12 16V16.2 M10 4L2.5 18Q1.5 20 4 20H20Q22.5 20 21.5 18L14 4Q12 1 10 4Z";break;
                default:return (FrameworkElement)Icon(name,color,size);
            }
            var canvas=new Canvas{Width=24,Height=24};
            canvas.Children.Add(new Shape {Data=Geometry.Parse(shape),Stroke=color,StrokeThickness=name=="recorded"?2.4:1.7,StrokeLineJoin=PenLineJoin.Round,
                StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round});
            if(name=="record") {
                var dot=new System.Windows.Shapes.Ellipse {Width=10,Height=10,Fill=color};
                Canvas.SetLeft(dot,7);Canvas.SetTop(dot,7);canvas.Children.Add(dot);
            }
            return new Viewbox{Width=size,Height=size,Child=canvas,VerticalAlignment=VerticalAlignment.Center};
        }
        Button IconButton(string id,string caption,string glyph,Action click)
        {
            var b=ActionButton(id,caption,Place(Symbol(glyph,sub,17),HorizontalAlignment.Center,VerticalAlignment.Center),click,null,13);
            b.Width=b.Height=32;b.ToolTip=caption;return b;
        }
        Button WithSymbol(string id,string caption,string glyph,Action click,double height)
        {
            var row=Row();row.HorizontalAlignment=HorizontalAlignment.Center;row.Margin=M(13,0,13);
            row.Children.Add(Symbol(glyph,sub,15));
            var text=Txt(caption,12.5,fg);text.Margin=M(6);row.Children.Add(text);
            var b=ActionButton(id,caption,row,click,ink,15);b.Height=height;return b;
        }
        Button RecordButton(string id,string caption,string glyph,string key,Action click)
        {
            var content=Row();content.HorizontalAlignment=HorizontalAlignment.Center;
            content.Children.Add(Symbol(glyph,Brushes.White,22));
            var title=Txt(caption,15,Brushes.White,true);title.Margin=M(8);content.Children.Add(title);
            if(!string.IsNullOrEmpty(key) && key!="已关闭" && key!="快捷键冲突") {
                var lab=Txt(key,11.5,Brushes.White,true);
                var cap=Box(Tone("24000000","24000000"),8,lab);cap.Padding=M(9,3,9,4);cap.Margin=M(14);content.Children.Add(cap);
            }
            var surface=Box(Wash(Tone("E45D50","D6564F"),Tone("C83C34","BD403A"),88),19,content);
            surface.BorderThickness=new Thickness(1);surface.BorderBrush=Wash(Tone("E9FBBDB0","D1FEB4AE"),Tone("66A0231B","83AE2F23"));
            surface.Effect=new DropShadowEffect{Color=Color.FromRgb(142,47,36),ShadowDepth=3,BlurRadius=10,Opacity=dark?.25:.16};
            var button=ActionButton(id,caption,surface,click,null,19,false,LensKind.Inset);
            button.MouseEnter+=(s,e)=>surface.Opacity=.92;
            button.MouseLeave+=(s,e)=>surface.Opacity=1;
            button.PreviewMouseLeftButtonDown+=(s,e)=>surface.Opacity=.82;
            button.PreviewMouseLeftButtonUp+=(s,e)=>surface.Opacity=.94;
            return button;
        }
        void Dismiss()
        {
            keyIndex=-1;
            if(menu==null) return;
            Root.Children.Remove(menu);menu=null;
            foreach(var key in actions.Keys.Where(k=>k.StartsWith("pick",StringComparison.Ordinal)).ToArray()) actions.Remove(key);
        }
        void Pop(FrameworkElement inner,FrameworkElement anchor,double width,double height)
        {
            Dismiss();
            var cover=new Grid {Background=anchor==null?Tone("380F0905","5B000000"):Brushes.Transparent};
            var panel=Put(cover,Box(Wash(Tone("FFFCFBF9","FF444240"),Tone("FFF5F3F0","FF353432"),102),17,inner));
            panel.Width=width;panel.Height=height;
            panel.BorderBrush=Tone("FFFFFFFF","48FFFFFF");panel.BorderThickness=new Thickness(1);
            panel.Effect=new DropShadowEffect {Color=Colors.Black,BlurRadius=24,Opacity=dark?.38:.22,ShadowDepth=4};
            if(anchor!=null) {
                var p=anchor.TranslatePoint(new Point(0,0),Root);
                panel.VerticalAlignment=VerticalAlignment.Top;panel.HorizontalAlignment=HorizontalAlignment.Left;
                double x=Math.Max(12,Math.Min(W-width-14,p.X+anchor.ActualWidth/2-width/2));
                double y=p.Y+anchor.ActualHeight+6;
                if(y+height>H-14) y=p.Y-height-6;
                panel.Margin=M(x,Math.Max(10,y));
            }
            cover.MouseDown+=(s,e)=>{if(e.OriginalSource==cover){e.Handled=true;Dismiss();}};
            menu=cover;Put(Root,cover);Panel.SetZIndex(cover,50);
            MoveIn(panel,0,3,112);
        }
        void Choices(Button anchor,int[] values,int current,Func<int,string> text,Action<int> select,Action custom=null,double width=174)
        {
            var list=new StackPanel{Margin=new Thickness(6)};
            int rows=values.Length+(custom==null?0:1);
            foreach(int v in values) {
                int value=v;
                bool active=value==current;
                var grid=GridOf("* 20","*");grid.Margin=M(12,0,9);
                var label=Put(grid,Txt(text(v),13,active?red:fg,active));
                if(active) Put(grid,Symbol("check",red,16),1);
                var opt=ActionButton("pick"+v,label.Text,grid,()=>{Dismiss();Change(()=>select(value));},active?chosen:null,12);
                opt.Height=34;opt.ToolTip=label.Text;
                list.Children.Add(opt);
            }
            if(custom!=null) {
                var b=Btn("pickCustom","自定义…",()=>{Dismiss();custom();},false,null,34);list.Children.Add(b);
            }
            if(rows>9) Pop(Scroll(list),anchor,width+8,14+34*9);
            else Pop(list,anchor,width,14+34*rows);
        }
        void ResolutionChoices(Button b)
        {
            var size=SourceTarget.Size;
            var limits=Config.Heights.Where(n=>n==0 || n<=Math.Min(size.Width,size.Height) || n==cfg.Height).ToArray();
            Choices(b,limits,cfg.Height,h=>{
                var c=cfg.Copy();c.Height=h;
                return Resolution(h)+"    "+c.Plan(size).Resolution;
            },v=>cfg.Height=v,null,218);
        }
        void QualityChoices(Button b)
        {
            Choices(b,new[]{0,1,2},cfg.Bitrate>0?-1:cfg.Quality,q=>{
                var c=cfg.Copy();c.Quality=q;
                return Qualities[q]+"   ·   "+c.Plan(SourceTarget.Size).Bitrate/1000000+" Mbps";
            },v=>cfg.Quality=v,()=>Number(true),194);
        }
        void Number(bool bitrate)
        {
            int min=bitrate?2:1,max=bitrate?160:1440;
            int initial=bitrate?cfg.Plan(SourceTarget.Size).Bitrate/1000000:Math.Max(1,cfg.LimitMinutes);
            var layout=GridOf("*","26 28 10 36 14 36");layout.Margin=new Thickness(20);
            Put(layout,Txt(bitrate?"自定义码率":"定时停止",15,fg,true));
            var msg=Put(layout,Txt(bitrate?"2–160 Mbps，数值越大文件通常越大":"1–1440 分钟，暂停的时间不计算在内",12,sub),0,1);
            var input=Field("pickValue",initial.ToString(),bitrate?"码率":"分钟",4);
            Put(layout,Input(input,"请输入整数"),0,3);
            var row=Put(layout,GridOf("* 8 *","*"),0,5);
            Action ok=()=>{
                int n;
                if(!int.TryParse(input.Text,out n) || n<min || n>max) {
                    msg.Text="请输入 "+min+"–"+max+" 之间的整数";msg.Foreground=red;input.Focus();return;
                }
                Dismiss();Change(()=>{if(bitrate) cfg.Bitrate=n;else cfg.LimitMinutes=n;});
            };
            Put(row,Btn("pickCancel","取消",Dismiss));Put(row,Btn("pickOK","确定",ok,true),2);
            input.KeyDown+=(s,e)=>{if(e.Key==InKey.Enter){e.Handled=true;ok();}};
            Pop(layout,null,322,194);
            input.Focus();input.SelectAll();
        }
        void SelectScreen(Button button)
        {
            var all=Target.Displays();
            if(all.Count==1) {SetTarget(all[0]);return;}
            Choices(button,Enumerable.Range(0,all.Count).ToArray(),all.FindIndex(t=>t.Device==SourceTarget.Device),n=>{
                var s=all[n];return s.Title+"    "+s.Size.Width+" × "+s.Size.Height;
            },n=>RememberTarget(all[n]),null,232);
        }
    }
}
