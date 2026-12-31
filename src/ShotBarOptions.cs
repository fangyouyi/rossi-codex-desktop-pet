using System;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace Rossi
{
    internal sealed partial class ShotBar
    {
        internal Rectangle CornerBox;
        internal Rectangle SizeBadge;
        Rectangle crop;
        float k;
        internal ShotTool PanelTool;
        static readonly int[] letters={12,16,24,32,48};
        static readonly int[] numbers={16,24,32,48,64};
        internal static int[] Choices(ShotTool tool)
        {
            return tool==ShotTool.Number?numbers:tool==ShotTool.Label?letters:Thickness;
        }
        internal static int LimitSize(ShotTool tool,int value)
        {
            if(tool==ShotTool.Label)return ShotGeometry.Fit(value,8,240);
            if(tool==ShotTool.Number)return ShotGeometry.Fit(value,12,200);
            return ShotGeometry.Fit(value,1,48);
        }
        internal static string MeasureLabel(ShotTool tool)
        {
            return tool==ShotTool.Number?"直径":tool==ShotTool.Label?"字号":"笔宽";
        }
        internal static bool IsCorner(ShotCommand id){return id>=ShotCommand.Corner0 && id<=ShotCommand.Circle;}
        internal int RadiusPreview(int value){return Menu==ShotCommand.Round && IsCorner(Hot)?Corners[Hot-ShotCommand.Corner0]:value;}
        internal void TrackCrop(Rectangle next)
        {
            if(crop==next)return;
            crop=next;PlaceOptions(Menu);
        }
        int Opt(float v){return (int)Math.Round(k*v);}
        Rectangle Slot(int x,int width)
        {
            return Rectangle.FromLTRB(PopupBox.Left+Opt(x),PopupBox.Top+Opt(4),
                PopupBox.Left+Opt(x+width),PopupBox.Bottom-Opt(4));
        }
        static int Overlap(Rectangle a,Rectangle b)
        {
            var c=Rectangle.Intersect(a,b);return c.Width*c.Height;
        }
        // Place the radius control next to a vertical edge, preferring free
        // space outside the crop. Full-screen crops keep it inside the edge.
        void PlaceCorner()
        {
            int w=Px(74),h=Px(33),gap=Px(7);
            var area=Rectangle.Intersect(crop,monitor);
            if(area.IsEmpty)area=monitor;
            int outsideRight=area.Right+gap,outsideLeft=area.Left-gap-w;
            bool right=outsideRight+w<=monitor.Right-gap,left=outsideLeft>=monitor.Left+gap;
            int targetX=right?outsideRight:left?outsideLeft:area.Right-w-gap;
            int targetY=area.Top+gap;
            var main=Rectangle.Inflate(Bounds,3,3);
            var menu=PopupBox.IsEmpty?Rectangle.Empty:Rectangle.Inflate(PopupBox,3,3);
            int above=area.Top-gap-h;
            if(!left && !right && above>=monitor.Top+gap)targetY=above;
            int free=Int32.MaxValue;
            foreach(int x in new[]{targetX,outsideLeft,outsideRight,area.Left+gap,area.Right-gap-w,monitor.Right-w-gap,monitor.Left+gap}){
                foreach(int y in new[]{targetY,main.Bottom+gap,main.Top-h-gap,menu.Bottom+gap,menu.Top-gap-h,
                                    SizeBadge.Bottom+gap,area.Bottom-gap-h,monitor.Top+gap,monitor.Bottom-h-gap}){
                    var r=new Rectangle(ShotGeometry.Fit(x,monitor.Left+gap,monitor.Right-w-gap),
                        ShotGeometry.Fit(y,monitor.Top+gap,monitor.Bottom-h-gap),w,h);
                    int score=Overlap(r,main)+Overlap(r,menu)+Overlap(r,SizeBadge);
                    if(score<free){free=score;CornerBox=r;}
                    if(score==0)return;
                }
            }
        }
        void PlaceOptions(ShotCommand menu)
        {
            Options.Clear();Menu=menu;PopupBox=Rectangle.Empty;
            int gap=Math.Max(3,Px(4));
            if(menu==ShotCommand.Color || menu==ShotCommand.Measure){
                bool colors=menu==ShotCommand.Color;
                int width=colors?477:340;
                k=Math.Min(Scale,(monitor.Width-2f*gap)/width);
                int down=monitor.Bottom-Bounds.Bottom-2*gap,up=Bounds.Top-monitor.Top-2*gap;
                bool below=Bounds.Top>=crop.Bottom || Bounds.Bottom>crop.Top && down>=up;
                if((below?down:up)<Math.Max(31,k*25))below=!below;
                k=Math.Min(k,Math.Max(.55f,(below?down:up)/41f));
                int w=Opt(width),h=Opt(41);
                int x=ShotGeometry.Fit(Bounds.Left+(Bounds.Width-w)/2,monitor.Left+gap,monitor.Right-w-gap);
                int y=below?Bounds.Bottom+gap:Bounds.Top-h-gap;
                PopupBox=new Rectangle(x,y,w,h);
                if(colors){
                    if(PanelTool!=ShotTool.Cover){
                        Options[ShotCommand.Smaller]=Slot(39,26);
                        Options[ShotCommand.Measure]=Slot(65,53);
                        Options[ShotCommand.Larger]=Slot(118,26);
                    }
                    for(int i=0;i<10;i++)Options[ShotCommand.Swatch0+i]=Slot(154+i*25,25);
                    Options[ShotCommand.Custom]=Slot(406,32);Options[ShotCommand.Picker]=Slot(438,32);
                }
                else for(int i=0;i<5;i++)Options[ShotCommand.Fine+i]=Slot(10+64*i,64);
            }
            PlaceCorner();
            if(menu!=ShotCommand.Round)return;
            k=Math.Min(Scale,(monitor.Width-gap*2f)/300);
            int ww=Opt(300),hh=Opt(42);
            int left=CornerBox.Left>=crop.Right?CornerBox.Left:CornerBox.Right-ww;
            left=ShotGeometry.Fit(left,monitor.Left+gap,monitor.Right-ww-gap);
            // If the horizontal list would cover the crop, keep the choices
            // beside the image in a column instead. Leave both edges clear.
            if((CornerBox.Left>=crop.Right || CornerBox.Right<=crop.Left) &&
               left<crop.Right && left+ww>crop.Left){
                int height=Opt(158);
                foreach(int y in new[]{CornerBox.Bottom+gap,CornerBox.Top-gap-height}){
                    var column=new Rectangle(CornerBox.Left,y,CornerBox.Width,height);
                    if(!monitor.Contains(column) || column.IntersectsWith(Bounds) || column.IntersectsWith(SizeBadge))continue;
                    PopupBox=column;
                    for(int i=0;i<Corners.Length;i++)
                        Options[ShotCommand.Corner0+i]=Rectangle.FromLTRB(column.Left+Opt(4),y+Opt(4+30*i),
                            column.Right-Opt(4),y+Opt(34+30*i));
                    return;
                }
            }
            int best=Int32.MaxValue;
            foreach(int y in new[]{CornerBox.Bottom+gap,CornerBox.Top-gap-hh,Bounds.Top-gap-hh,
                                    Bounds.Bottom+gap,monitor.Top+gap,monitor.Bottom-gap-hh}){
                var r=new Rectangle(left,ShotGeometry.Fit(y,monitor.Top+gap,monitor.Bottom-hh-gap),ww,hh);
                int score=4*(Overlap(r,CornerBox)+Overlap(r,Bounds))+Overlap(r,SizeBadge);
                if(score<best){best=score;PopupBox=r;}
                if(score==0)break;
            }
            for(int i=0;i<Corners.Length;i++)Options[ShotCommand.Corner0+i]=Slot(5+i*58,58);
        }
        void DrawOptions(Graphics g,bool dark,ShotTool tool,Color ink,int size,ShotDocument doc)
        {
            var accent=Ink.Signal(dark);
            var main=Ink.Text(dark);
            var small=Ink.Sub(dark);
            var chip=CornerBox;
            int radius=RadiusPreview(doc.Radius);
            bool active=radius>0 || Hot==ShotCommand.Round || Menu==ShotCommand.Round;
            ShotUi.GlassBox(g,chip,Px(12),dark);
            var color=active?accent:main;
            if(active)Glass.Pill(g,Ink.Alpha(accent,.12f),chip.X+2,chip.Y+2,chip.Width-4,chip.Height-4,Px(11));
            ShotUi.Icon(g,ShotCommand.Round,chip.X+Px(17),chip.Y+chip.Height/2,.91f*Scale,color);
            int shown=Math.Min(radius,Math.Min(doc.Area.Width,doc.Area.Height)/2);
            ShotUi.Text(g,radius==0?"圆角":radius==32768?"全圆":shown+" px",
                new Rectangle(chip.X+Px(28),chip.Top,chip.Width-Px(32),chip.Height),color,(shown>999?9.4f:11.6f)*Scale,active);
            if(Options.Count==0)return;
            ShotUi.GlassBox(g,PopupBox,Opt(14),dark);
            if(Menu==ShotCommand.Color){
                if(tool==ShotTool.Cover)ShotUi.Text(g,"拖框盖住隐私内容",Slot(4,141),main,12.4f*k,true);
                else{
                    ShotUi.Text(g,MeasureLabel(tool),Slot(6,33),small,12*k,true);
                    var r=Slot(39,105);
                    Glass.Pill(g,Ink.Alpha(main,.06f),r.X,r.Y,r.Width,r.Height,Opt(10));
                }
                var sep=Slot(149,1);Ink.Line(g,Ink.Alpha(main,.17f),1,sep.Left,sep.Top+Opt(5),sep.Left,sep.Bottom-Opt(5));
            }
            foreach(var pair in Options){
                var id=pair.Key;var r=pair.Value;
                bool swatch=id>=ShotCommand.Swatch0 && id<=ShotCommand.Swatch9;
                bool preset=id>=ShotCommand.Fine && id<=ShotCommand.Bold;
                bool chosen=swatch && Swatches[id-ShotCommand.Swatch0].ToArgb()==ink.ToArgb() ||
                    preset && Choices(tool)[id-ShotCommand.Fine]==size ||
                    IsCorner(id) && Corners[id-ShotCommand.Corner0]==doc.Radius;
                if(!swatch && (Hot==id || chosen))
                    Glass.Pill(g,Ink.Alpha(chosen?accent:main,chosen?.14f:.09f),r.X+1,r.Y+1,r.Width-2,r.Height-2,Opt(8));
                float x=r.X+r.Width*.5f,y=r.Y+r.Height*.5f;
                if(swatch){
                    var fill=Swatches[id-ShotCommand.Swatch0];
                    float dot=(Hot==id?10:8.7f)*k;
                    Glass.Dot(g,Ink.Alpha(main,.24f),x,y,dot+.6f*k);
                    Glass.Dot(g,fill,x,y,dot);
                    if(chosen){
                        using(var pen=new Pen(ShotMark.Contrast(fill),Math.Max(1.5f,1.8f*k))){
                            pen.StartCap=pen.EndCap=LineCap.Round;pen.LineJoin=LineJoin.Round;
                            g.DrawLines(pen,new[]{new PointF(x-4*k,y),new PointF(x-k,y+3*k),new PointF(x+4*k,y-3*k)});
                        }
                    }
                }
                else if(id==ShotCommand.Custom || id==ShotCommand.Picker)ShotUi.Icon(g,id,x,y,k,main);
                else if(id==ShotCommand.Smaller || id==ShotCommand.Larger){
                    Ink.Line(g,main,1.5f*k,x-4.8f*k,y,x+4.8f*k,y);
                    if(id==ShotCommand.Larger)Ink.Line(g,main,1.5f*k,x,y-4.8f*k,x,y+4.8f*k);
                }
                else{
                    string value;
                    if(preset){
                        int n=Choices(tool)[id-ShotCommand.Fine];
                        value=n+" px";
                        if(tool!=ShotTool.Number && tool!=ShotTool.Label){
                            Glass.Dot(g,chosen?accent:main,r.Left+11*k,y,Math.Max(.75f,n*.5f)*k);
                            r.X+=Opt(17);r.Width-=Opt(17);
                        }
                    }
                    else if(IsCorner(id))value=id==ShotCommand.Corner0?"直角":id==ShotCommand.Circle?"全圆":Corners[id-ShotCommand.Corner0]+" px";
                    else{
                        value=size+" px";
                        float px=r.Right-5*k;
                        Ink.Line(g,small,1.35f*k,px-3*k,y-1*k,px,y+2*k);
                        Ink.Line(g,small,1.35f*k,px,y+2*k,px+3*k,y-1*k);
                        r.Width-=Opt(8);
                    }
                    float font=id==ShotCommand.Measure && size>=100?10.7f:12.5f;
                    ShotUi.Text(g,value,r,chosen?accent:main,font*k,chosen || id==ShotCommand.Measure);
                }
            }
        }
    }
}
