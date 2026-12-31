using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace Rossi
{
    // Exercise the published application screenshots, including gradients,
    // actual text and shadows. Expected boxes are in source pixels.
    static class ShotSurfaceTest
    {
        static int checks,failures;
        static void Check(bool ok,string s)
        {
            if(!ok)failures++;checks++;Console.WriteLine((ok?"PASS ":"FAIL ")+s);
        }
        static bool Near(Rectangle a,Rectangle b,int d)
        {
            return Math.Abs(a.Left-b.Left)<=d && Math.Abs(a.Top-b.Top)<=d &&
                Math.Abs(a.Right-b.Right)<=d && Math.Abs(a.Bottom-b.Bottom)<=d;
        }
        static void Surface(string theme,string tab)
        {
            string path=Path.Combine("QA",theme+"-"+tab+".png");
            using(var image=new Bitmap(path)){
                var host=new Rectangle(SystemInformation.VirtualScreen.Left-1790,90,image.Width,image.Height);
                var desk=new ShotDesktop(host,includeWindows:false);
                var window=new Rectangle(Point.Empty,image.Size);
                desk.Windows.Clear();desk.Windows.Add(window);
                using(var e=new ShotEditor(ShotFrame.From(image),desk,new Prefs(),null)){
                    e.Show();Application.DoEvents();
                    bool tasks=tab=="tasks";
                    string prefix=theme+" "+tab;
                    int changed=0;
                    for(int y=35;y<810;y+=17)for(int x=10;x<1135;x+=7)
                        if(image.GetPixel(x,y).ToArgb()!=e.Document.Source.GetPixel(x,y).ToArgb())changed++;
                    Check(changed==0,prefix+" fixture preserved at physical pixel scale, mismatches="+changed);
                    int divider=tasks?306:264;
                    var sidebar=new Rectangle(0,87,divider,741);
                    var body=new Rectangle(divider,87,1146-divider,741);
                    int sideHits=0;
                    foreach(int y in new[]{219,286,384,470,615}){
                        // The library has five individually selectable tag
                        // rows in the middle of the sidebar.
                        var expected=sidebar;
                        if(!tasks && y>=282 && y<582)
                            expected=new Rectangle(0,282+(y-282)/60*60,divider,60);
                        if(Near(e.SurfaceAt(16,y),expected,4))sideHits++;
                    }
                    Check(sideHits==5,prefix+" left pane "+sideHits+"/5 "+e.Trace);
                    if(!tasks){
                        int tags=0;
                        for(int i=0;i<5;i++)foreach(int x in new[]{42,84,188,221})
                            if(Near(e.SurfaceAt(x,312+60*i),new Rectangle(0,282+60*i,divider,60),3))tags++;
                        Check(tags==20,prefix+" sidebar rows "+tags+"/20");
                        e.SurfaceUp();
                        Check(Near(e.Document.Area,sidebar,4),prefix+" wheel from tag row to sidebar "+e.Trace);
                    }
                    var q=tasks?new Point(714,727):new Point(702,392);
                    var actual=e.SurfaceAt(q.X,q.Y);
                    Check(Near(actual,body,4),prefix+" right pane "+e.Trace);
                    if(tasks){
                        int points=0,hits=0;
                        for(int j=0;j<4;j++){
                            var row=new Rectangle(306,203+(int)Math.Round(j*103.5),840,104);
                            foreach(var at in new[]{new Point(352,48),new Point(417,34),new Point(600,56),
                                new Point(810,22),new Point(1070,67)}){
                                points++;
                                if(Near(e.SurfaceAt(at.X,row.Y+at.Y),row,5))hits++;
                            }
                        }
                        Check(hits==points,prefix+" task rows "+hits+"/"+points+" "+e.Trace);
                    }else{
                        int points=0,hits=0,changes=0;
                        for(int j=0;j<4;j++)for(int col=0;col<2;col++){
                            var card=new Rectangle(294+col*415,186+(int)Math.Round(j*154.5),400,140);
                            Rectangle initial=Rectangle.Empty;
                            foreach(var at in new[]{new Point(64,30),new Point(53,88),new Point(112,112),
                                new Point(302,54),new Point(340,115)}){
                                points++;
                                var hit=e.SurfaceAt(card.X+at.X,card.Y+at.Y);
                                if(Near(hit,card,5))hits++;
                                if(initial==Rectangle.Empty)initial=hit;
                                else if(initial!=hit){
                                    if(changes<4)Console.WriteLine("Shift "+initial+" to "+hit);
                                    changes++;
                                }
                            }
                        }
                        Check(hits==points,prefix+" cards "+hits+"/"+points+" "+e.Trace);
                        Check(changes==0,prefix+" no edge movement inside a card, changes="+changes);
                    }
                    e.SurfaceUp();
                    Check(Near(e.Document.Area,body,5),prefix+" row/card to containing pane "+e.Trace);
                    e.SurfaceUp();
                    Check(e.Document.Area==window,prefix+" whole window with no phantom parents "+e.Trace);
                    e.Close();
                }
            }
        }
        static void LocalScreens(string mode)
        {
            foreach(var view in new[]{"notes","calendar"}){
                using(var b=new Bitmap(Path.Combine("QA",mode+"-"+view+".png"))){
                    var desk=new ShotDesktop(new Rectangle(SystemInformation.VirtualScreen.Left-1930,20,b.Width,b.Height),includeWindows:false);
                    var whole=new Rectangle(Point.Empty,b.Size);
                    desk.Windows.Add(whole);
                    using(var e=new ShotEditor(ShotFrame.From(b),desk,new Prefs(),null)){
                        e.Show();Application.DoEvents();
                        if(view=="notes"){
                            var card=new Rectangle(35,188,344,238);
                            Check(Near(e.SurfaceAt(130,284),card,5),mode+" note card "+e.Trace);
                            e.SurfaceDown();
                            Check(Near(e.Document.Area,new Rectangle(54,253,200,81),5),mode+" note paragraph "+e.Trace);
                            e.SurfaceDown();
                            Check(Near(e.Document.Area,new Rectangle(54,280,200,26),5),mode+" note line "+e.Trace);
                            e.SurfaceUp();e.SurfaceUp();
                            Check(Near(e.Document.Area,card,5),mode+" return to note "+e.Trace);
                            Check(Near(e.SurfaceAt(236,139),new Rectangle(34,111,913,51),4),mode+" search field");
                            Check(Near(e.SurfaceAt(1042,139),new Rectangle(964,111,148,53),5),mode+" new note action");
                            Check(Near(e.SurfaceAt(51,43),new Rectangle(31,12,51,63),4),mode+" small header picture "+e.Trace);
                            Check(Near(e.SurfaceAt(1003,43),new Rectangle(989,29,29,29),4),mode+" settings icon "+e.Trace);
                            e.SurfaceUp();
                            Check(Near(e.Document.Area,new Rectangle(0,0,b.Width,87),3),mode+" icon to toolbar");
                            e.SurfaceAt(346,398);e.SurfaceDown();
                            Check(Near(e.Document.Area,new Rectangle(324,374,44,46),6),mode+" inset pin "+e.Trace);
                        }else{
                            int hits=0;
                            for(int j=0;j<4;j++){
                                var expected=new Rectangle(491,202+(int)Math.Round(j*103.5),655,104);
                                foreach(int x in new[]{539,630,782,1090}){
                                    var at=e.SurfaceAt(x,expected.Top+47);
                                    if(Near(at,expected,4))hits++;
                                }
                            }
                            Check(hits==16,mode+" inset checklist "+hits+"/16 "+e.Trace);
                            e.SurfaceUp();
                            Check(Near(e.Document.Area,new Rectangle(491,87,655,741),4),mode+" checklist to pane");
                            e.SurfaceUp();
                            Check(e.Document.Area==whole,mode+" calendar window");
                        }
                    }
                }
            }
        }
        static void Stacked()
        {
            using(var image=new Bitmap(Path.Combine("QA","Buttons","chat-scroll.png")))
            using(var page=new Bitmap(image.Width,image.Height)){
                using(var g=Graphics.FromImage(page)){
                    g.Clear(Color.SlateGray);
                    g.DrawImage(image,0,0,image.Width,image.Height);
                }
                var desk=new ShotDesktop(new Rectangle(SystemInformation.VirtualScreen.Left-1790,110,image.Width,image.Height),includeWindows:false);
                var window=new Rectangle(Point.Empty,image.Size);
                desk.Windows.Clear();desk.Windows.Add(window);
                using(var e=new ShotEditor(ShotFrame.From(page),desk,new Prefs(),null)){
                    e.Show();Application.DoEvents();
                    int hits=0,points=0,levels=0;
                    for(int i=0;i<7;i++){
                        var tile=i==0?new Rectangle(20,28,554,125):i==1?new Rectangle(26,166,541,107):
                            new Rectangle(32,286+(i-2)*120,529,107);
                        foreach(int y in new[]{tile.Top+25,tile.Top+tile.Height/2,tile.Bottom-26})
                        foreach(int x in new[]{97,183,375,498}){
                            points++;
                            if(Near(e.SurfaceAt(x,y),tile,4))hits++;
                            if(e.SurfaceLevels==2)levels++;
                        }
                    }
                    Check(hits==points,"individual stacked cards "+hits+"/"+points+" "+e.Trace);
                    Check(levels==points,"no crops combining adjacent cards "+levels+"/"+points);
                    e.SurfaceUp();
                    Check(e.Document.Area==window,"single wheel step from card to containing window "+e.Trace);
                    e.Close();
                }
            }
        }
        [STAThread]static int Main()
        {
            Win.Init();Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
            try{
                foreach(var mode in new[]{"ink","mist"}){
                    Surface(mode,"tasks");Surface(mode,"library");
                    LocalScreens(mode);
                }
                Stacked();
            }catch(Exception ex){Console.WriteLine("FAIL "+ex);failures++;}
            Console.WriteLine("Surface checks={0} failures={1}",checks,failures);
            return failures==0?0:1;
        }
    }
    internal sealed partial class ShotEditor
    {
        internal Rectangle SurfaceAt(int x,int y)
        {
            OnMouseMove(new MouseEventArgs(MouseButtons.None,0,x,y,0));return Document.Area;
        }
        internal string Trace {get{return Document.Area+" / "+String.Join(" ",targets);}}
        internal int SurfaceLevels {get{return targets.Count;}}
        internal void SurfaceUp(){OnMouseWheel(new MouseEventArgs(MouseButtons.None,0,pointer.X,pointer.Y,120));}
        internal void SurfaceDown(){OnMouseWheel(new MouseEventArgs(MouseButtons.None,0,pointer.X,pointer.Y,-120));}
    }
}
