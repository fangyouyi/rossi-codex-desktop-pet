using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

namespace Rossi
{
    // Exercise nested targets through the editor, including the direction of
    // the wheel, the remembered target and the crop seen by a fast click.
    static class ShotLayersTest
    {
        static int checks,failures;
        static void Check(bool ok,string label)
        {
            Console.WriteLine((ok?"PASS ":"FAIL ")+label);
            checks++;if(!ok)failures++;
        }
        static bool Near(Rectangle a,Rectangle b,int fuzz=2)
        {
            return Math.Abs(a.Left-b.Left)<=fuzz && Math.Abs(a.Top-b.Top)<=fuzz &&
                Math.Abs(a.Right-b.Right)<=fuzz && Math.Abs(a.Bottom-b.Bottom)<=fuzz;
        }
        static ShotEditor Editor(Bitmap page,Point at,bool effects=false)
        {
            var desk=new ShotDesktop(new Rectangle(SystemInformation.VirtualScreen.Left-200-page.Width,
                0,page.Width,page.Height),includeWindows:false);
            desk.Windows.Add(new Rectangle(Point.Empty,page.Size));
            var e=new ShotEditor(ShotFrame.From(page),desk,new Prefs{ShotLoupe=false},null);
            e.LayerStart(at,effects);
            return e;
        }
        static void Want(ShotEditor e,Rectangle expected,string label,int fuzz=2)
        {
            Check(Near(expected,e.Document.Area,fuzz),label+" expected="+expected+" "+e.Layers);
        }
        static void Nested()
        {
            using(var page=new Bitmap(1340,900))
            using(var g=Graphics.FromImage(page)){
                var window=new Rectangle(Point.Empty,page.Size);
                var work=new Rectangle(0,132,1340,718);
                var pane=new Rectangle(284,132,1056,718);
                var body=new Rectangle(284,260,1056,590);
                var card=new Rectangle(364,327,540,330);
                var button=new Rectangle(493,411,108,40);
                g.Clear(Color.LightSlateGray);
                g.FillRectangle(Brushes.Wheat,work);
                g.FillRectangle(Brushes.White,pane);
                g.FillRectangle(Brushes.WhiteSmoke,body);
                g.FillRectangle(Brushes.Gainsboro,card);
                g.FillRectangle(Brushes.Teal,button);
                var layers=new[]{button,card,body,pane,work,window};
                using(var e=Editor(page,new Point(513,427))){
                    for(int i=0;i<layers.Length;i++){
                        if(i>0)e.LayerWheel(120);
                        Want(e,layers[i],"nested up "+i);
                    }
                    for(int i=layers.Length-2;i>=0;i--){
                        e.LayerWheel(-120);
                        Want(e,layers[i],"nested down "+i);
                    }
                    e.LayerWheel(120);e.LayerWheel(120);
                    e.LayerMove(1000,520);e.LayerMove(544,440);
                    Want(e,body,"keep explicitly selected body over children");
                    e.LayerWheel(-120);
                    Want(e,card,"return to child under cursor");
                    e.LayerKey(Keys.Home);
                    Want(e,window,"Home reaches outermost frame");
                    e.LayerKey(Keys.End);
                    Want(e,button,"End reaches smallest child after custom parent");
                    e.LayerKey(Keys.PageUp);
                    Want(e,card,"PageUp advances one layer");
                    e.LayerKey(Keys.PageDown);
                    Want(e,button,"PageDown moves one layer inward");
                    e.LayerJump(120);
                    Want(e,window,"Control and wheel up jumps to this window");
                    e.LayerJump(-120);
                    Want(e,button,"Control and wheel down returns directly to current child");
                }
            }
            using(var page=new Bitmap(1600,900))
            using(var g=Graphics.FromImage(page)){
                g.Clear(Color.LightSlateGray);
                var panel=new Rectangle(19,28,1562,847);
                g.FillRectangle(Brushes.White,panel);
                using(var e=Editor(page,new Point(500,600))){
                    Want(e,panel,"near-full panel still selectable directly");
                    e.LayerWheel(120);
                    Want(e,new Rectangle(Point.Empty,page.Size),"near-full panel has a window");
                }
            }
        }
        static void ActionRows(bool dark)
        {
            using(var page=new Bitmap(1540,885))
            using(var g=Graphics.FromImage(page))
            using(var face=new Font("Microsoft YaHei UI",16,GraphicsUnit.Pixel)){
                g.SmoothingMode=SmoothingMode.AntiAlias;
                g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
                g.Clear(dark?Color.FromArgb(22,22,22):Color.Gainsboro);
                var pane=new Rectangle(110,110,1000,640);
                g.FillRectangle(dark?Brushes.DimGray:Brushes.White,pane);
                for(int i=0;i<10;i++){
                    var y=pane.Top+i*64;
                    if(i>0)g.FillRectangle(dark?Brushes.DarkGray:Brushes.WhiteSmoke,pane.Left,y,pane.Width,1);
                    g.FillEllipse(Brushes.SteelBlue,130,y+16,32,32);
                    g.DrawString("发送给洛茜 "+i,face,dark?Brushes.White:Brushes.Black,185,y+19);
                    g.DrawString("Project "+i,face,dark?Brushes.White:Brushes.Black,545,y+19);
                    Glass.Pill(g,Color.Tomato,939,y+14,130,36,i%2==0?18:5);
                    g.DrawString("Open",face,Brushes.White,981,y+20);
                }
                using(var e=Editor(page,new Point(725,130))){
                    int rowHits=0,buttonHits=0,back=0,avatar=0,name=0;
                    for(int i=0;i<10;i++){
                        int top=pane.Top+i*64;
                        var row=new Rectangle(pane.Left,top,pane.Width,64);
                        var button=new Rectangle(939,top+14,130,36);
                        e.LayerMove(220,top+30);
                        if(Near(e.Document.Area,row))rowHits++;
                        e.LayerWheel(-120);
                        var label=e.Document.Area;
                        if(label.Left>164 && label.Right<346 && label.Width>60 && label.Height<=36)name++;
                        e.LayerMove(144,top+29);e.LayerWheel(-120);
                        if(Near(e.Document.Area,new Rectangle(130,top+16,32,32),4))avatar++;
                        e.LayerMove(1002,top+33);
                        if(Near(e.Document.Area,button))buttonHits++;
                        e.LayerWheel(120);if(Near(e.Document.Area,row))back++;
                    }
                    var mode="dark="+dark;
                    Check(rowHits==10,mode+" filename defaults to row "+rowHits+"/10");
                    Check(name==10,mode+" downward wheel isolates filename "+name+"/10");
                    Check(avatar==10,mode+" downward wheel isolates avatar "+avatar+"/10");
                    Check(buttonHits==10,mode+" rounded action inside row "+buttonHits+"/10 "+e.Layers);
                    Check(back==10,mode+" action to row "+back+"/10");
                    e.LayerWheel(120);Want(e,pane,mode+" action to row to list");
                    e.LayerMove(995,213);e.LayerWheel(-120);
                    Want(e,new Rectangle(110,174,1000,64),mode+" back to different row");
                    e.LayerWheel(-120);Want(e,new Rectangle(939,188,130,36),mode+" then to its action");
                }
            }
        }

        static void Prose()
        {
            using(var page=new Bitmap(1410,900))
            using(var g=Graphics.FromImage(page))
            using(var face=new Font("Microsoft YaHei UI",19,GraphicsUnit.Pixel)){
                g.Clear(Color.White);
                g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
                for(int k=0;k<2;k++){
                    int y=253+k*221;
                    g.DrawString("Open the project   查看今天的任务",face,Brushes.Black,189,y);
                    g.DrawString("新しいプロジェクトを作成します",face,Brushes.Black,189,y+32);
                    g.DrawString("This is the third line.",face,Brushes.Black,189,y+64);
                }
                using(var e=Editor(page,new Point(275,295))){
                    var all=new Rectangle(Point.Empty,page.Size);
                    var paragraph=e.Document.Area;
                    Check(paragraph.Left>=175 && paragraph.Top>=242 && paragraph.Bottom<=357 &&
                        paragraph.Contains(244,259) && paragraph.Contains(245,328) && paragraph.Width>=270 &&
                        paragraph.Right<540,"plain window to isolated paragraph "+e.Layers);
                    e.LayerWheel(-120);
                    var line=e.Document.Area;
                    Check(line.Width>=228 && line.Height<=33 && line.Contains(239,295) && line.Right<530,
                        "paragraph to line "+e.Layers);
                    e.LayerMove(315,298);
                    Want(e,line,"move within selected text line");
                    e.LayerWheel(120);Want(e,paragraph,"line to paragraph after slight movement");
                    e.LayerMove(288,327);e.LayerWheel(-120);
                    Check(e.Document.Area.Height<=33 && e.Document.Area.Contains(288,327) &&
                        !e.Document.Area.Contains(288,298),"return to other line within same paragraph "+e.Layers);
                    e.LayerWheel(120);Want(e,paragraph,"other line to same paragraph");
                    e.LayerWheel(120);Want(e,all,"paragraph to window");
                    e.LayerMove(253,517);
                    e.LayerWheel(-120);
                    var next=paragraph;next.Offset(0,221);
                    Want(e,next,"return to sibling paragraph");
                    e.LayerKey(Keys.Tab);Want(e,all,"window mode");
                    e.LayerKey(Keys.Tab);Want(e,next,"restore element mode");
                    e.LayerMove(1300,751);e.LayerWheel(-120);
                    Want(e,all,"blank background never invents a target");
                }
            }
        }
        static void InsetDivider()
        {
            using(var page=new Bitmap(1120,745))
            using(var g=Graphics.FromImage(page)){
                var card=new Rectangle(83,67,950,608);
                var art=new Rectangle(210,173,400,390);
                g.SmoothingMode=SmoothingMode.AntiAlias;
                g.Clear(Color.SlateGray);
                Glass.Pill(g,Color.White,card.X,card.Y,card.Width,card.Height,17);
                Glass.Pill(g,Color.Wheat,art.X,art.Y,art.Width,art.Height,20);
                g.FillPolygon(Brushes.Teal,new[]{new Point(238,485),new Point(331,286),
                    new Point(422,387),new Point(463,270),new Point(582,485)});
                g.FillRectangle(Brushes.SteelBlue,278,498,255,3);
                using(var e=Editor(page,new Point(392,229))){
                    int hits=0,total=0;
                    string first="";
                    for(int y=196;y<=542;y+=28)for(int x=232;x<=594;x+=25){
                        e.LayerMove(x,y);
                        if(Near(art,e.Document.Area))hits++;
                        else if(first=="")first=new Point(x,y)+" "+e.Layers;
                        total++;
                    }
                    Check(hits==total,"art with inset horizon "+hits+"/"+total+" "+first);
                    e.LayerWheel(120);Want(e,card,"from illustration to its enclosing card");
                }
                g.FillRectangle(Brushes.SlateGray,art.X,art.Y,art.Width,art.Height);
                g.FillRectangle(Brushes.Wheat,art.X,art.Y,art.Width,222);
                using(var e=Editor(page,new Point(427,274))){
                    Want(e,new Rectangle(art.Left,art.Top,art.Width,222),"a full width divider still offers the inner pane");
                }
            }
        }
        static void Gutters(int x1,int y1)
        {
            using(var page=new Bitmap(1980,1152+2*y1))
            using(var g=Graphics.FromImage(page)){
                var window=new Rectangle(Point.Empty,page.Size);
                g.Clear(Color.SlateGray);
                var pane=new Rectangle(x1,y1,1980-2*x1,1152);
                g.FillRectangle(Brushes.White,pane);
                for(int i=1;i<24;i++)g.FillRectangle(Brushes.Gainsboro,pane.Left,pane.Top+i*48,pane.Width,1);
                foreach(bool inside in new[]{false,true}){
                    foreach(int side in new[]{0,1,2,3}){
                        int hits=0,total=0,rows=0;
                        Point outside=side==0?new Point(pane.Left-1,y1+27):side==1?new Point(pane.Right,y1+27):
                            side==2?new Point(497,pane.Top-1):new Point(497,pane.Bottom);
                        using(var e=Editor(page,inside?new Point(444,y1+27):outside)){
                            string first="";
                            foreach(int gap in new[]{0,1,4,8,17,30,49,63}){
                                for(int j=0;j<10;j++){
                                    if(gap>=(side<2?x1:y1))continue;
                                    int x=side<2?outside.X+(side==0?-gap:gap):256+144*j;
                                    int y=side>=2?outside.Y+(side==2?-gap:gap):y1+27+48*j;
                                    e.LayerMove(x,y);
                                    if(e.Document.Area==window)hits++;
                                    else if(first=="")first=new Point(x,y)+" "+e.Layers;
                                    total++;
                                    e.LayerMove(324,y1+27+j*48);
                                    if(e.Document.Area==new Rectangle(pane.Left,pane.Top+j*48,pane.Width,48))rows++;
                                }
                            }
                            Check(hits==total && rows==total,"margin="+x1+","+y1+" gutter side="+side+" startInside="+inside+
                                " window="+hits+"/"+total+" rows="+rows+"/"+total+" "+first);
                        }
                    }
                }
            }
        }
        static void FastSweep()
        {
            using(var page=new Bitmap(1980,1350))
            using(var g=Graphics.FromImage(page)){
                g.Clear(Color.SlateGray);
                var pane=new Rectangle(110,80,1650,1152);
                g.FillRectangle(Brushes.White,pane);
                for(int i=1;i<24;i++)g.FillRectangle(Brushes.Gainsboro,pane.Left,pane.Top+i*48,pane.Width,1);
                using(var e=Editor(page,new Point(444,107),true)){
                    int n=0,lit=0,correct=0,tweens=0;
                    for(int j=0;j<3;j++){
                        for(int i=0;i<160;i++){
                            int y=88+(j%2==0?i:159-i)*7;
                            var p=new Point(492+i%8,y);
                            var target=new Rectangle(110,80+48*((y-80)/48),1650,48);
                            e.LayerMove(p.X,y);
                            if(e.LayerOutline.Contains(p))lit++;
                            if(e.Document.Area==target)correct++;
                            if(e.InMotion && e.LayerOutline!=e.Document.Area)tweens++;
                            n++;
                        }
                    }
                    Check(correct==n,"rapid rows correct "+correct+"/"+n);
                    Check(lit==n,"pointer remains in travelling bright area "+lit+"/"+n);
                    Check(tweens>n/3,"sweep still has intermediate shapes "+tweens);
                    e.LayerTime(110);
                    Check(!e.InMotion && e.LayerOutline==e.Document.Area,"last row settles with no message backlog");
                    e.LayerMove(1740,109);
                    e.LayerTime(110);
                    e.LayerMove(47,109);
                    Check(e.InMotion && e.Document.Area==new Rectangle(Point.Empty,page.Size) &&
                        e.LayerOutline.Contains(47,109) && e.LayerOutline.Height<page.Height,
                        "long sweep from a row morphs into its own window "+e.Layers+" outline="+e.LayerOutline);
                }
            }
        }
        static void Morph()
        {
            using(var page=new Bitmap(1410,900))
            using(var g=Graphics.FromImage(page)){
                g.Clear(Color.WhiteSmoke);
                var a=new Rectangle(118,121,351,122);
                var b=new Rectangle(505,176,226,264);
                var c=new Rectangle(624,495,416,60);
                g.FillRectangle(Brushes.SteelBlue,a);
                g.FillRectangle(Brushes.Goldenrod,b);
                g.FillRectangle(Brushes.Tomato,c);
                using(var e=Editor(page,new Point(136,141),true)){
                    Want(e,a,"initial crop");
                    Check(!e.InMotion,"no phantom opening animation");
                    e.LayerMove(550,230);
                    Check(e.Document.Area==b && e.InMotion,"moving pointer starts a morph and commits exact crop");
                    var mid=e.LayerTime(27);
                    Check(mid.Left>a.Left && mid.Left<b.Left && mid.Width>b.Width && mid.Width<a.Width &&
                        mid.Height>a.Height && mid.Height<b.Height,"all four edges interpolate "+mid);
                    e.LayerMove(560,235);
                    Check(e.InMotion && e.LayerOutline==mid,"motion within same target does not restart the clock");
                    e.LayerMove(714,525);
                    Check(e.Document.Area==c && e.InMotion,"retarget in flight");
                    e.LayerTap();
                    Check(!e.InMotion && e.Document.Area==c && e.LayerOutline==c,"immediate click settles on newest target");
                }
                using(var e=Editor(page,new Point(136,141),false)){
                    e.LayerMove(615,230);
                    Check(!e.InMotion && e.LayerOutline==b,"reduced motion uses direct selection");
                }
                foreach(var settings in new[]{new Prefs{ShotMotion=false,Eco=false},new Prefs{ShotMotion=true,Eco=true}}){
                    using(var e=Editor(page,new Point(136,141),true)){
                        e.LayerPreferences(settings);
                        e.LayerMove(615,230);
                        Check(!e.InMotion && e.LayerOutline==b,"honour motion setting and Eco="+settings.Eco);
                    }
                }
                using(var e=Editor(page,new Point(136,141),true)){
                    e.LayerMove(570,228);
                    var clock=Stopwatch.StartNew();
                    var shapes=new HashSet<Rectangle>();
                    while(e.InMotion && clock.ElapsedMilliseconds<800){
                        shapes.Add(e.LayerOutline);
                        Application.DoEvents();
                        System.Threading.Thread.Sleep(1);
                    }
                    Check(shapes.Count>=2 && !e.InMotion && e.LayerOutline==b,
                        "real timer animates after pointer stops and settles, shapes="+shapes.Count+" elapsed="+clock.ElapsedMilliseconds+"ms");
                }
            }
        }
        [STAThread]static int Main()
        {
            Win.Init();Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
            try{
                Nested();ActionRows(false);ActionRows(true);Prose();Morph();FastSweep();InsetDivider();
                foreach(int margin in new[]{6,10,16,20,24,32,60,112}){
                    Gutters(margin,margin);Gutters(margin,100);Gutters(135,margin);
                }
            }
            catch(Exception ex){Console.WriteLine("FAIL "+ex);failures++;}
            Console.WriteLine("Layer checks={0} failures={1}",checks,failures);
            return failures==0?0:1;
        }
    }
    internal sealed partial class ShotEditor
    {
        internal void LayerStart(Point at,bool motion)
        {
            pointer=at;effects=motion;Show();Update();
        }
        internal string Layers{get{return "got="+Document.Area+" chain="+String.Join(" ",targets);}}
        internal bool InMotion{get{return animating;}}
        internal void LayerPreferences(Prefs settings){
            prefs.ShotMotion=settings.ShotMotion;prefs.Eco=settings.Eco;effects=null;
        }
        internal Rectangle LayerOutline{get{return animating?animatedBox:View;}}
        internal Rectangle LayerTime(int ms)
        {
            if(animating){started=Stopwatch.GetTimestamp()-ms*Stopwatch.Frequency/1000;AnimateTarget();}
            return LayerOutline;
        }
        internal void LayerMove(int x,int y){OnMouseMove(new MouseEventArgs(MouseButtons.None,0,x,y,0));}
        internal void LayerWheel(int delta){OnMouseWheel(new MouseEventArgs(MouseButtons.None,0,pointer.X,pointer.Y,delta));}
        internal void LayerJump(int delta){BrowseTargets(pointer,delta,true);}
        internal void LayerKey(Keys key){var m=new Message();ProcessCmdKey(ref m,key);}
        internal void LayerTap()
        {
            var hit=new MouseEventArgs(MouseButtons.Left,1,pointer.X,pointer.Y,0);
            OnMouseDown(hit);OnMouseUp(hit);
        }
    }
}
