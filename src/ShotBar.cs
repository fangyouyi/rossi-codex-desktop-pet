using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;

namespace Rossi
{
    internal enum ShotCommand {
        Select,Box,Ellipse,Arrow,Line,Pen,Number,Label,Cover,
        Color,Round,Undo,Redo,Read,Scroll,Pin,Save,Close,Copy,
        Swatch0,Swatch1,Swatch2,Swatch3,Swatch4,Swatch5,Swatch6,Swatch7,Swatch8,Swatch9,
        Custom,Picker,Smaller,Measure,Larger,Fine,Light,Normal,Medium,Bold,
        Corner0,Corner8,Corner16,Corner24,Circle,
        None,Move,Panel
    }

    internal static class ShotUi
    {
        internal static readonly Color Coral=Color.FromArgb(232,79,69);
        internal static readonly Color Night=Color.FromArgb(38,37,39);
        internal static void GlassBox(Graphics g,Rectangle r,int radius,bool dark)
        {
            // A near-opaque underlay keeps text legible over both light and
            // dark screenshots. Use the same contour as the rest of Rossi.
            Glass.Pill(g,dark?Color.FromArgb(180,Night):Color.FromArgb(190,252,251,250),
                r.X+1,r.Y+1,r.Width-2,r.Height-2,radius);
            Glass.Frost(g,r,radius,dark,false,false,1);
        }
        internal static void Text(Graphics g,string s,RectangleF r,Color color,float px,bool bold=false)
        {
            using(var f=new Font("Microsoft YaHei UI",px,bold?FontStyle.Bold:FontStyle.Regular,GraphicsUnit.Pixel))
            using(var b=new SolidBrush(color))
            using(var fmt=new StringFormat{Alignment=StringAlignment.Center,LineAlignment=StringAlignment.Center,
                Trimming=StringTrimming.EllipsisCharacter,FormatFlags=StringFormatFlags.NoWrap})
                g.DrawString(s,f,b,r,fmt);
        }
        internal static void Icon(Graphics g,ShotCommand id,float cx,float cy,float zoom,Color color)
        {
            var state=g.Save();
            g.SmoothingMode=SmoothingMode.AntiAlias;
            g.TranslateTransform(cx,cy);g.ScaleTransform(zoom,zoom);
            using(var p=new Pen(color,1.65f)){
                p.LineJoin=LineJoin.Round;p.StartCap=p.EndCap=LineCap.Round;
                switch(id){
                    case ShotCommand.Select:Ink.Icon(g,"pointer",0,0,color,20);break;
                    case ShotCommand.Box:g.DrawRectangle(p,-7,-6,14,12);break;
                    case ShotCommand.Ellipse:g.DrawEllipse(p,-7,-7,14,14);break;
                    case ShotCommand.Arrow:
                        using(var fill=new SolidBrush(color))
                            g.FillPolygon(fill,ShotMark.ArrowShape(new PointF(-8,8),new PointF(8,-8),1.7f));
                        break;
                    case ShotCommand.Line:
                        g.DrawLine(p,-6,5,6,-5);Glass.Dot(g,color,-6,5,1.9f);Glass.Dot(g,color,6,-5,1.9f);break;
                    case ShotCommand.Pen:
                        g.DrawBezier(p,-8,4,-1,-19,3,-3,-2,3);g.DrawBezier(p,-2,3,-8,12,4,1,8,5);break;
                    case ShotCommand.Number:
                        g.DrawEllipse(p,-8,-8,16,16);
                        g.DrawLines(p,new[]{new PointF(-2,-2),new PointF(.5f,-4),new PointF(.5f,4)});break;
                    case ShotCommand.Label:g.DrawLine(p,-6,-6,6,-6);g.DrawLine(p,0,-6,0,7);g.DrawLine(p,-3,7,3,7);break;
                    case ShotCommand.Cover:
                        g.DrawBezier(p,-9,0,-5,-7,5,-7,9,0);g.DrawBezier(p,-9,0,-5,7,5,7,9,0);
                        Glass.Dot(g,color,0,0,2.2f);
                        g.DrawLine(p,-7,8,7,-8);break;
                    case ShotCommand.Round:
                        using(var path=Glass.Rounded(new RectangleF(-7,-7,14,14),4.6f))g.DrawPath(p,path);
                        g.DrawLine(p,-3,-3,1,-3);g.DrawLine(p,-3,-3,-3,1);break;
                    case ShotCommand.Undo:case ShotCommand.Redo:
                        if(id==ShotCommand.Redo)g.ScaleTransform(-1,1);
                        g.DrawLines(p,new[]{new Point(-3,-7),new Point(-7,-3),new Point(-3,1)});
                        g.DrawLine(p,-7,-3,1,-3);g.DrawBezier(p,1,-3,8,-3,8,6,1,6);break;
                    case ShotCommand.Read:
                        for(int i=0;i<4;i++){g.DrawLine(p,-8,-4,-8,-8);g.DrawLine(p,-8,-8,-4,-8);g.RotateTransform(90);}
                        g.DrawLine(p,-4,-4,4,-4);g.DrawLine(p,0,-4,0,5);break;
                    case ShotCommand.Scroll:
                        g.DrawRectangle(p,-7,-8,14,16);g.DrawLine(p,0,-5,0,4);
                        g.DrawLines(p,new[]{new Point(-3,1),new Point(0,4),new Point(3,1)});break;
                    case ShotCommand.Pin:Ink.Icon(g,"pin",0,0,color,21);break;
                    case ShotCommand.Save:
                        g.DrawLine(p,0,-8,0,3);
                        g.DrawLines(p,new[]{new Point(-4,-1),new Point(0,3),new Point(4,-1)});
                        g.DrawLines(p,new[]{new Point(-7,4),new Point(-7,7),new Point(7,7),new Point(7,4)});break;
                    case ShotCommand.Copy:
                        g.DrawLines(p,new[]{new Point(-5,3),new Point(-7,3),new Point(-7,-7),new Point(3,-7),new Point(3,-5)});
                        using(var path=Glass.Rounded(new RectangleF(-3,-3,10,10),1.5f))g.DrawPath(p,path);break;
                    case ShotCommand.Close:Ink.Icon(g,"close",0,0,color,22);break;
                    case ShotCommand.Picker:
                        g.DrawLines(p,new[]{new Point(-7,7),new Point(-6,2),new Point(2,-6),new Point(6,-2),new Point(-2,6),new Point(-7,7)});
                        g.DrawLine(p,0,-8,8,0);g.DrawLine(p,5,-5,7,-7);break;
                    case ShotCommand.Custom:Ink.Icon(g,"plus",0,0,color,17);break;
                }
            }
            g.Restore(state);
        }
    }

    internal sealed partial class ShotBar
    {
        internal static readonly Color[] Swatches={Color.FromArgb(239,48,45),Color.FromArgb(255,137,0),Color.FromArgb(255,211,0),
            Color.FromArgb(0,171,80),Color.FromArgb(0,180,211),Color.FromArgb(30,111,244),Color.FromArgb(137,69,218),
            Color.FromArgb(235,63,138),Color.White,Color.FromArgb(24,24,26)};
        internal static readonly int[] Thickness={1,2,4,7,12};
        internal static readonly int[] Corners={0,8,16,24,32768};
        static readonly string[] Tips={
            "移动选区或选中标注  V","矩形  R","椭圆  E · Shift 正圆","渐宽箭头  A","直线  L · Shift 吸附","画笔  P",
            "序号  N","文字  T","遮隐私  B · 拖框盖住内容","颜色与大小  K","圆角","撤销  Ctrl+Z","重做  Ctrl+Y",
            "识字  O · 识别并复制  Shift+O","滚动长截图  G","贴到桌面  Ctrl+T","另存为  Ctrl+S · 下载  Ctrl+Shift+S","退出  Esc","复制  Ctrl+C"
        };
        internal readonly Dictionary<ShotCommand,Rectangle> Buttons=new Dictionary<ShotCommand,Rectangle>();
        internal readonly Dictionary<ShotCommand,Rectangle> Options=new Dictionary<ShotCommand,Rectangle>();
        readonly List<Rectangle> dividers=new List<Rectangle>();
        internal Rectangle Bounds,PopupBox;
        internal ShotCommand Hot=ShotCommand.None,Menu=ShotCommand.None;
        Rectangle monitor;
        internal float Scale;
        internal int Px(float v){return (int)Math.Round(v*Scale);}
        Rectangle At(Rectangle root,int x,int y,int w,int h)
        {
            return Rectangle.FromLTRB(root.X+Px(x),root.Y+Px(y),root.X+Px(x+w),root.Y+Px(y+h));
        }
        internal void Place(Rectangle area,Rectangle screen,float zoom)
        {
            monitor=screen;crop=area;
            bool wrap=screen.Width<773*zoom+16;
            int w=wrap?389:773,h=wrap?86:48;
            // Leave room on either side for the style strip and the radius
            // control even when a short display has a high scaling factor.
            Scale=Math.Min(zoom,Math.Min((screen.Width-16f)/w,(screen.Height-16f)/(h+196)));
            Bounds=ShotGeometry.Dock(area,new Size(Px(w),Px(h)),monitor,Math.Min(8,Px(8)));
            Buttons.Clear();dividers.Clear();
            int x=7,y=7;
            Add(ShotCommand.Move,ref x,y,35);
            Divide(ref x,y);
            for(int i=0;i<=8;i++)Add((ShotCommand)i,ref x,y,33);
            Add(ShotCommand.Color,ref x,y,34);
            if(wrap){x=7;y+=38;}else Divide(ref x,y);
            Add(ShotCommand.Undo,ref x,y,32);
            Add(ShotCommand.Redo,ref x,y,32);
            Divide(ref x,y);
            Add(ShotCommand.Read,ref x,y,62);
            Add(ShotCommand.Scroll,ref x,y,62);
            Add(ShotCommand.Pin,ref x,y,33);
            Add(ShotCommand.Save,ref x,y,33);
            Divide(ref x,y);
            Add(ShotCommand.Close,ref x,y,32);
            Add(ShotCommand.Copy,ref x,y,71);
            int end=x+7;
            // Each row uses the same spacing. Center the shorter second row.
            if(wrap){
                int extra=(w-end)/2;
                for(var cmd=ShotCommand.Undo;cmd<=ShotCommand.Copy;cmd++){
                    var r=Buttons[cmd];r.Offset(Px(extra),0);Buttons[cmd]=r;
                }
                for(int k=1;k<dividers.Count;k++){var r=dividers[k];r.Offset(Px(extra),0);dividers[k]=r;}
            }
            Open(ShotCommand.None);
        }
        void Divide(ref int x,int y)
        {
            dividers.Add(At(Bounds,x+4,y+7,1,20));x+=9;
        }
        void Add(ShotCommand cmd,ref int x,int y,int width)
        {
            Buttons[cmd]=At(Bounds,x,y,width,34);x+=width;
        }
        internal void Move(int dx,int dy)
        {
            var next=ShotGeometry.Move(Bounds,dx,dy,monitor);
            int x=next.X-Bounds.X,y=next.Y-Bounds.Y;
            Bounds=next;
            foreach(var key in new List<ShotCommand>(Buttons.Keys)){
                var r=Buttons[key];r.Offset(x,y);Buttons[key]=r;
            }
            for(int k=0;k<dividers.Count;k++){var r=dividers[k];r.Offset(x,y);dividers[k]=r;}
            Open(Menu);
        }
        internal void Open(ShotCommand menu)
        {
            PlaceOptions(menu);
        }
        internal ShotCommand Hit(Point p)
        {
            if(CornerBox.Contains(p))return ShotCommand.Round;
            foreach(var item in Options)if(item.Value.Contains(p))return item.Key;
            foreach(var item in Buttons)if(item.Value.Contains(p))return item.Key;
            if(Bounds.Contains(p) || PopupBox.Contains(p))return ShotCommand.Panel;
            return ShotCommand.None;
        }
        internal void Draw(Graphics g,bool dark,Bitmap portrait,ShotTool tool,Color ink,int thickness,
                           ShotDocument doc,bool longImage)
        {
            if(!Buttons.ContainsKey(Hot) && !g.IsVisible(Bounds) && !g.IsVisible(CornerBox) &&
                (PopupBox.IsEmpty || !g.IsVisible(PopupBox)))return;
            var main=Ink.Text(dark);
            var accent=Ink.Signal(dark);
            ShotUi.GlassBox(g,Bounds,Px(17),dark);
            foreach(var div in dividers)Ink.Line(g,Ink.Alpha(main,.14f),1,div.X,div.Top,div.X,div.Bottom);
            foreach(var item in Buttons){
                var id=item.Key;var r=item.Value;
                float cx=r.X+r.Width*.5f,cy=r.Y+r.Height*.5f;
                if(id==ShotCommand.Move){
                    if(portrait!=null){
                        float k=Px(33)/(float)Math.Max(portrait.Width,portrait.Height);
                        g.DrawImage(portrait,cx-portrait.Width*k/2,cy-portrait.Height*k/2,portrait.Width*k,portrait.Height*k);
                    }
                    continue;
                }
                bool on=(int)id==(int)tool || id==Menu || id==ShotCommand.Color && Menu==ShotCommand.Measure;
                bool muted=id==ShotCommand.Undo && !doc.CanUndo || id==ShotCommand.Redo && !doc.CanRedo ||
                    id==ShotCommand.Scroll && longImage;
                var fg=muted?Ink.Alpha(main,.28f):on?accent:main;
                bool primary=id==ShotCommand.Copy;
                if(primary || on || Hot==id && !muted){
                    var fill=primary?(Hot==id?Color.FromArgb(199,54,49):Color.FromArgb(218,68,59)):
                        on?Ink.Alpha(accent,.135f):Ink.Alpha(main,.09f);
                    Glass.Pill(g,fill,r.X+1,r.Y+1,r.Width-2,r.Height-2,Px(primary?12:10));
                }
                if(id==ShotCommand.Color){
                    Glass.Dot(g,Ink.Alpha(main,.35f),cx,cy,10*Scale);
                    Glass.Dot(g,ink,cx,cy,9*Scale);
                }
                else if(id==ShotCommand.Read || id==ShotCommand.Scroll || primary){
                    if(primary)fg=Color.White;
                    ShotUi.Icon(g,id,r.X+Px(primary?19:15),cy,Scale,fg);
                    ShotUi.Text(g,primary?"复制":id==ShotCommand.Read?"识字":"长图",
                        new RectangleF(r.X+Px(primary?28:23),r.Y,r.Width-Px(primary?34:25),r.Height),fg,13*Scale,primary);
                }else ShotUi.Icon(g,id,cx,cy,Scale,fg);
            }
            DrawOptions(g,dark,tool,ink,thickness,doc);
            if(!Buttons.ContainsKey(Hot))return;
            string tip=Hot==ShotCommand.Move?"拖动工具栏":Tips[(int)Hot];
            var hover=Buttons[Hot];
            int tw=Math.Min(monitor.Width-10,Px(tip.Length*11+24));
            int tx=ShotGeometry.Fit(hover.X+hover.Width/2-tw/2,monitor.Left+4,monitor.Right-tw-4);
            int top=Bounds.Top,bottom=Bounds.Bottom;
            if(Options.Count>0 && Menu!=ShotCommand.Round){top=Math.Min(top,PopupBox.Top);bottom=Math.Max(bottom,PopupBox.Bottom);}
            int ty=bottom+Px(38)<monitor.Bottom?bottom+Px(6):top-Px(36);
            if(ty<monitor.Top)return;
            var label=new Rectangle(tx,ty,tw,Px(30));
            Glass.Pill(g,Color.FromArgb(241,ShotUi.Night),tx,ty,tw,label.Height,Px(10));
            ShotUi.Text(g,tip,label,Color.White,12*Scale);
        }
    }
}
