using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Text;
using System.Windows.Forms;

namespace Rossi
{
    // Pixel-only fixtures. Each editor is outside the visible desktop and
    // has an explicit window rectangle with no native provider.
    static class ShotListTest
    {
        static int checks,failures,matches,positions,panes;
        static void Check(bool ok,string label)
        {
            checks++;
            if(!ok){Console.WriteLine("FAIL "+label);failures++;}
        }
        static Rectangle Machine(Size size)
        {
            return new Rectangle(SystemInformation.VirtualScreen.Left-800-size.Width,0,size.Width,size.Height);
        }
        static bool Near(Rectangle a,Rectangle b,int fuzz)
        {
            return Math.Abs(a.Left-b.Left)<=fuzz && Math.Abs(a.Top-b.Top)<=fuzz &&
                Math.Abs(a.Right-b.Right)<=fuzz && Math.Abs(a.Bottom-b.Bottom)<=fuzz;
        }
        static void Compact(int factor,bool arrow,int selected,bool hollow,bool mono)
        {
            float k=factor/100f;
            int pitch=(int)Math.Round(24*k);
            var pane=new Rectangle(0,(int)Math.Round(64*k),(int)Math.Round(304*k),20*pitch);
            bool dark=(factor%50)==0;
            using(var page=new Bitmap((int)(908*k),(int)(596*k)))
            using(var font=new Font("Segoe UI",13,GraphicsUnit.Pixel))
            using(var g=Graphics.FromImage(page))
            using(var bg=new SolidBrush(dark?Color.FromArgb(37,37,38):Color.FromArgb(245,246,248)))
            using(var active=new SolidBrush(dark?Color.FromArgb(32,66,101):Color.FromArgb(216,232,254))){
                g.Clear(dark?Color.FromArgb(52,52,54):Color.Gainsboro);
                g.FillRectangle(dark?Brushes.Black:Brushes.White,pane.Right,pane.Top,page.Width-pane.Width,pane.Height);
                g.FillRectangle(bg,pane);
                g.ScaleTransform(k,k);
                for(int i=0;i<20;i++){
                    int y=64+24*i;
                    if(selected==i)g.FillRectangle(active,0,y,304,24);
                    int x=18+(i%7==0?0:i%4==0?30:15);
                    if(arrow && i%7==0){
                        using(var pen=new Pen(dark?Color.Silver:Color.DarkSlateGray,1))
                            g.DrawLines(pen,new[]{new Point(x-13,y+10),new Point(x-9,y+14),new Point(x-5,y+10)});
                    }
                    var brush=mono?(dark?Brushes.Silver:Brushes.DimGray):
                        i%7==0?Brushes.Goldenrod:i%3==0?Brushes.MediumSeaGreen:Brushes.CornflowerBlue;
                    if(hollow){
                        using(var stroke=new Pen(((SolidBrush)brush).Color,1))
                            g.DrawRectangle(stroke,x,y+4,14,15);
                        g.FillRectangle(brush,x+3,y+8,8,2);
                        g.FillRectangle(brush,x+3,y+12,6,2);
                    }else if(i%7==0){
                        g.FillRectangle(brush,x,y+6,16,12);
                        g.FillRectangle(brush,x,y+4,8,2);
                    }else{
                        g.FillRectangle(brush,x,y+4,14,16);
                        g.FillRectangle(bg,x+3,y+10,7,2);
                    }
                    string name=i%7==0?"assets":i%2==0?"Report "+i+".md":"photo-"+(201+i)+".png";
                    g.DrawString(name,font,dark?Brushes.WhiteSmoke:Brushes.Black,x+22,y+3);
                }
                var rows=new List<Rectangle>();
                for(int i=0;i<20;i++)rows.Add(new Rectangle(0,pane.Top+pitch*i,pane.Width,pitch));
                InspectRows(page,pane,rows,"Compact "+factor+"% arrow="+arrow+" selected="+selected+
                    " outline="+hollow+" monochrome="+mono);
            }
        }
        static void Variable(bool boxed)
        {
            var rows=new List<Rectangle>();
            int y=78,x=boxed?92:0;
            foreach(int h in new[]{48,76,48,48,72,51,50,74,82,48,73,48}){
                rows.Add(new Rectangle(x,y,542,h));y+=h;
            }
            var pane=Rectangle.FromLTRB(x,78,x+542,y);
            using(var page=new Bitmap(1280,y+55))
            using(var font=new Font("Segoe UI",15,GraphicsUnit.Pixel))
            using(var g=Graphics.FromImage(page)){
                g.Clear(Color.Gainsboro);
                if(!boxed)g.FillRectangle(Brushes.WhiteSmoke,pane.Right,pane.Top,page.Width-pane.Width,pane.Height);
                g.FillRectangle(Brushes.White,pane);
                int n=0;
                foreach(var row in rows){
                    if(n>0)g.FillRectangle(Brushes.Gainsboro,x,row.Top,pane.Width,1);
                    g.FillEllipse(Brushes.LightSeaGreen,x+12,row.Top+9,30,30);
                    g.DrawString("Notes from session "+(++n),font,Brushes.Black,x+52,row.Top+12);
                    if(row.Height>60)g.DrawString("An extra line with a description",font,Brushes.Gray,x+52,row.Top+38);
                }
                InspectRows(page,pane,rows,"Wrapped rows boxed="+boxed);
            }
        }
        static void InspectRows(Bitmap page,Rectangle pane,List<Rectangle> rows,string label)
        {
            var desk=new ShotDesktop(Machine(page.Size),includeWindows:false);
            desk.Windows.Add(new Rectangle(Point.Empty,page.Size));
            using(var e=new ShotEditor(ShotFrame.From(page),desk,new Prefs(),null)){
                e.Show();Application.DoEvents();
                int hits=0,total=0;
                string misses="";
                foreach(var row in rows){
                    foreach(int x in new[]{row.Left+23,row.Left+99,row.Right-14}){
                        e.ListMove(new Point(x,row.Top+row.Height/2));total++;
                        if(Near(e.Document.Area,row,2) && Near(e.ListBorder,row,2))hits++;
                        else if(misses.Length<180)misses+=" at "+x+","+row.Y+" got "+e.Document.Area;
                    }
                }
                matches+=hits;positions+=total;
                Check(hits==total,label+" "+hits+"/"+total+misses);
                e.ListWheel(120);
                if(Near(e.Document.Area,pane,2))panes++;
                Check(Near(e.Document.Area,pane,2),label+" wheel to pane "+e.Document.Area);
                e.Close();
            }
        }
        static void Prose()
        {
            // Repeat the same leading words to give any false alignment
            // its best chance. No file glyphs or independent columns here.
            int probes=0,bad=0;
            string[] samples={
                "A new article with no other columns begins here.",
                "An old clock and the end of the working day.",
                "I can see the leaves through the glass.",
                "It was raining on our first day in Rome.",
                "We wrote these lines to see how the page wraps.",
                "This is an ordinary line of English text.",
                "Help me understand this interesting fact.",
                "To go there I would take the bus.",
                "In a small city with a bridge by the lake,",
                "Do you remember our first trip together?",
                "My first morning here felt warm and bright.",
                "the quick brown fox jumped over the blue fence.",
                "Hi everyone, today we have an update.",
                "12 items remain in our afternoon update.",
                "1. This page has a few different sections.",
                "一段简单的测试文本，看看有没有被误切成很多段。",
                "我 只 希望 正常 文字 在 窗口 里面 保持 原样。",
                "ロッシのスクリーンショットを試しています。",
                "例 この文章の最初に文字があります。",
                "この文は自然な段落で選択されるべきです。",
                "If (index >= 8) return files[index];",
                "var value = items.AsEnumerable().ToArray();"};
            foreach(string name in new[]{"Segoe UI","Consolas","Microsoft YaHei UI","Arial"})
            foreach(int width in new[]{310,550})
            foreach(float size in new[]{12f,14,16,18,21})
            foreach(float k in new[]{1f,1.5f,2f})
            foreach(bool dark in new[]{false,true}){
                using(var font=new Font(name,size,GraphicsUnit.Pixel))
                using(var image=new Bitmap((int)(width*k),(int)(418*k))){
                    int pitch=(int)Math.Round(size*1.65);
                    for(int i=0;i<samples.Length;i++){
                        using(var g=Graphics.FromImage(image)){
                            g.ScaleTransform(k,k);
                            g.Clear(dark?Color.FromArgb(36,36,36):Color.White);
                            if(i%3==0)g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
                            for(int j=0;j<10;j++)
                                g.DrawString(samples[i]+j,font,dark?Brushes.Gainsboro:Brushes.Black,13,22+pitch*j);
                        }
                        using(var frame=ShotFrame.From(image)){
                            var at=new Point((int)(142*k),(int)((22+4*pitch+size*.6f)*k));
                            var hits=frame.Locate(new Rectangle(Point.Empty,image.Size),at,new List<Rectangle>());
                            foreach(var hit in hits){
                                if(!hit.Contains(at) || hit.Height>(int)(pitch*k*2))continue;
                                if(++bad<=5)Console.WriteLine("False row {0} {1} size={2} scale={3} dark={4} {5}",
                                    i,name,size,k,dark,hit);
                                break;
                            }
                            probes++;
                        }
                    }
                }
            }
            Check(bad==0,"prose mistaken for rows");
            Console.WriteLine("Prose probes={0} false rows={1}",probes,bad);
        }
        [STAThread]static int Main()
        {
            Win.Init();Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
            Control.CheckForIllegalCrossThreadCalls=true;
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
            try{
                foreach(bool mono in new[]{false,true}){
                    matches=positions=panes=0;
                    foreach(int factor in new[]{100,125,150,175,200,225})
                    foreach(bool arrow in new[]{false,true})
                    foreach(int row in new[]{0,6,19})
                    foreach(bool hollow in new[]{false,true})Compact(factor,arrow,row,hollow,mono);
                    Console.WriteLine("Compact {0} rows={1}/{2} panes={3}/72",mono?"gray":"color",matches,positions,panes);
                }
                matches=positions=panes=0;
                Variable(false);Variable(true);
                Console.WriteLine("Wrapped rows={0}/{1} panes={2}/2",matches,positions,panes);
                Prose();
            }catch(Exception err){Console.WriteLine("FAIL "+err);failures++;}
            Console.WriteLine("List checks={0} failures={1}",checks,failures);
            return failures>0?1:0;
        }
    }
    internal sealed partial class ShotEditor
    {
        internal Rectangle ListBorder{get{return View;}}
        internal void ListMove(Point at){OnMouseMove(new MouseEventArgs(MouseButtons.None,0,at.X,at.Y,0));}
        internal void ListWheel(int delta){OnMouseWheel(new MouseEventArgs(MouseButtons.None,0,pointer.X,pointer.Y,delta));}
    }
}
