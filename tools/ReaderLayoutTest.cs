using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Threading;
using System.Windows.Forms;

namespace Rossi
{
    // Test different layouts from the uniform four-line quality sample.
    static class ReaderLayoutTest
    {
        static int checks,failures;
        static void Check(bool ok,string what)
        {
            checks++;if(!ok)failures++;
            Console.WriteLine((ok?"PASS ":"FAIL ")+what);
        }
        static ReadPage Read(LocalReader reader,Bitmap b,string name)
        {
            var watch=Stopwatch.StartNew();
            var output=reader.Read(b,CancellationToken.None);
            string summary=output.Text.Replace("\r\n"," / ");
            Console.WriteLine("{0} {1}x{2} {3}ms {4} regions | {5}",name,b.Width,b.Height,watch.ElapsedMilliseconds,
                output.Lines.Count,summary.Length<440?summary:summary.Substring(0,220)+" ... "+summary.Substring(summary.Length-180));
            bool good=true;
            foreach(var r in output.Lines){
                good&=new Rectangle(Point.Empty,b.Size).Contains(r.Bounds) && r.Start>=0 &&
                    output.Text.Substring(r.Start,r.Text.Length)==r.Text && r.Edges.Length==r.Text.Length+1;
                for(int i=1;i<r.Edges.Length;i++)good&=r.Edges[i]>=r.Edges[i-1] && r.Edges[i]<=r.Bounds.Right;
            }
            Check(good,name+" selectable screen coordinates and UTF-16 offsets");
            return output;
        }
        static void Columns(LocalReader reader)
        {
            using(var b=new Bitmap(2770,120))
            using(var font=new Font("Segoe UI",19,GraphicsUnit.Pixel))
            using(var zh=new Font("Microsoft YaHei UI",19,GraphicsUnit.Pixel))
            using(var ja=new Font("Yu Gothic UI",19,GraphicsUnit.Pixel)){
                using(var g=Graphics.FromImage(b)){
                    g.TextRenderingHint=TextRenderingHint.ClearTypeGridFit;
                    g.Clear(Color.FromArgb(31,32,37));
                    for(int i=0;i<3;i++){
                        g.DrawString("Quick start "+(i+1),font,Brushes.White,12,10+i*32);
                        g.DrawString("同步最新消息",zh,Brushes.GhostWhite,1262,10+i*32);
                        g.DrawString("次の電車は東京駅です",ja,Brushes.GhostWhite,2385,10+i*32);
                    }
                }
                var page=Read(reader,b,"Columns");
                Check(page.Lines.Count==9,"three independent fields per row");
                Check(page.Text.Contains("Quick start 2") && page.Text.Contains("同步最新消息") &&
                    page.Text.Contains("次の電車は東京駅です"),"mixed table cells");
                var cell=page.Nearest(new Point(1280,45));
                Check(cell!=null && cell.Text=="同步最新消息","click picks one cell instead of two thousand blank pixels");
            }
        }
        static void Wide(LocalReader reader)
        {
            using(var b=new Bitmap(2770,360,PixelFormat.Format32bppRgb))
            using(var en=new Font("Segoe UI",24,GraphicsUnit.Pixel))
            using(var zh=new Font("Microsoft YaHei UI",23,GraphicsUnit.Pixel))
            using(var ja=new Font("Yu Gothic UI",23,GraphicsUnit.Pixel)){
                var titles=new[]{"The next stop is Kyoto Station","请打开窗口查看最新的系统通知","ご利用ありがとうございます。"};
                using(var g=Graphics.FromImage(b))
                using(var bg=new LinearGradientBrush(new Rectangle(Point.Empty,b.Size),Color.LightSalmon,Color.LightSkyBlue,0f)){
                    g.FillRectangle(bg,0,0,b.Width,b.Height);
                    g.FillRectangle(Brushes.White,777,35,1222,279);
                    g.TextRenderingHint=TextRenderingHint.ClearTypeGridFit;
                    g.DrawString(titles[0],en,Brushes.Black,1220,55);
                    g.DrawString(titles[1],zh,Brushes.Black,1231,132);
                    g.DrawString(titles[2],ja,Brushes.Black,1230,216);
                }
                var page=Read(reader,b,"Wide");
                Check(page.Lines.Count==3,"no duplicate boxes across the vertical seam");
                foreach(var title in titles)Check(page.Text.Contains(title),"unbroken wide title "+title);
            }
        }
        static void Colored(LocalReader reader)
        {
            using(var b=new Bitmap(420,190,PixelFormat.Format32bppRgb))
            using(var f=new Font("Microsoft YaHei UI",24,GraphicsUnit.Pixel)){
                using(var g=Graphics.FromImage(b)){
                    g.Clear(Color.Black);g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
                    g.DrawString("第12页",f,Brushes.Red,12,12);
                    g.DrawString("第 12 页",f,Brushes.Red,12,65);
                    g.DrawString("明天8点出发",f,Brushes.Magenta,12,117);
                }
                var page=Read(reader,b,"Color");
                Check(page.Text.Contains("第12页") && page.Text.Contains("第 12 页") &&
                    page.Text.Contains("明天8点出发"),"distinguish visible spaces on red and magenta labels");
            }
        }
        static void Vertical(LocalReader reader)
        {
            foreach(int columns in new[]{1,2,3})
            using(var b=new Bitmap(columns*54+10,410,PixelFormat.Format32bppRgb))
            using(var f=new Font("Yu Gothic UI",26,GraphicsUnit.Pixel)){
                string[] data={"今日は良い天気です","明日は京都に行きます","駅まで歩きましょう"};
                using(var g=Graphics.FromImage(b)){
                    bool dark=columns==2;
                    g.Clear(dark?Color.FromArgb(35,36,43):Color.White);
                    g.TextRenderingHint=TextRenderingHint.ClearTypeGridFit;
                    for(int i=0;i<columns;i++)for(int j=0;j<data[i].Length;j++)
                        g.DrawString(data[i][j].ToString(),f,dark?Brushes.WhiteSmoke:Brushes.Black,b.Width-48-i*54,14+32*j);
                }
                var page=reader.Read(b,CancellationToken.None);
                Console.WriteLine("Vertical {0} | {1}",columns,page.Text.Replace("\r\n"," / "));
                string expected=String.Join("\r\n",data,0,columns);
                Check(page.Text==expected,"upright Japanese reading order ("+columns+" columns)");
                int left=page.Caret(new Point(b.Width-29,7));
                int right=page.Caret(new Point(b.Width-29,380));
                Check(left==0 && right==data[0].Length,"drag down first column");
                if(columns>1){
                    var middle=page.Nearest(new Point(b.Width-83,97));
                    Check(middle!=null && middle.Text==data[1],"point identifies adjacent column");
                }
            }
        }
        static void NarrowTable(LocalReader reader)
        {
            using(var b=new Bitmap(145,420,PixelFormat.Format32bppRgb))
            using(var f=new Font("Segoe UI",22,GraphicsUnit.Pixel)){
                var labels=new[]{"Cat","Apple","Book","Pen","Paper","Day","Moon","Car","Tree"};
                using(var g=Graphics.FromImage(b)){
                    g.Clear(Color.White);
                    for(int i=0;i<labels.Length;i++)g.DrawString(labels[i],f,Brushes.Black,11,12+i*40);
                }
                var page=Read(reader,b,"Narrow list");
                Check(page.Lines.Count==labels.Length && !page.Lines[0].Vertical && page.Text.Contains("Book\r\nPen"),
                    "portrait list of short words stays horizontal");
            }
        }
        static void Tall(LocalReader reader)
        {
            using(var b=new Bitmap(820,5820,PixelFormat.Format32bppRgb))
            using(var f=new Font("Segoe UI",19,GraphicsUnit.Pixel))
            using(var zh=new Font("Microsoft YaHei UI",21,GraphicsUnit.Pixel))
            using(var ja=new Font("Yu Gothic UI",20,GraphicsUnit.Pixel)){
                int[] tops={57,955,1300,1521,2026,2558,3754,4302,5611};
                using(var g=Graphics.FromImage(b))
                using(var bg=new LinearGradientBrush(new Rectangle(Point.Empty,b.Size),Color.LightSkyBlue,Color.DarkSlateBlue,35f)){
                    g.FillRectangle(bg,0,0,b.Width,b.Height);
                    g.TextRenderingHint=TextRenderingHint.ClearTypeGridFit;
                    for(int i=0;i<tops.Length;i++){
                        var y=tops[i];
                        g.FillRectangle(Brushes.White,40,y,734,155);
                        g.DrawString("Chapter "+(i+1)+"  /  Spring in Kyoto",f,Brushes.Black,91,y+17);
                        g.DrawString("打开地图，查找附近的餐厅。",zh,Brushes.Black,90,y+59);
                        g.DrawString("もう一度試してください。",ja,Brushes.DarkSlateGray,91,y+96);
                    }
                }
                var page=Read(reader,b,"Scrolled");
                Check(page.Lines.Count==tops.Length*3,"overlap has no duplicate or missing lines");
                int hits=0;
                for(int i=0;i<tops.Length;i++){
                    var nearest=page.Nearest(new Point(163,tops[i]+30));
                    if(nearest!=null && Math.Abs(nearest.Bounds.Top-tops[i]-20)<15 &&
                        nearest.Text.Contains("Chapter "+(i+1)))hits++;
                }
                Check(hits==tops.Length,"first through last cards in order ("+hits+"/"+tops.Length+")");
                Check(page.Text.Contains("もう一度試してください") && page.Text.Contains("打开地图"),"Japanese and Chinese on a long page");
            }
        }
        static void Rounded(LocalReader reader)
        {
            using(var b=new Bitmap(560,135)){
                using(var g=Graphics.FromImage(b))
                using(var f=new Font("Segoe UI",22,GraphicsUnit.Pixel)){
                    g.Clear(Color.White);
                    g.DrawString("Rossi travels in Japan",f,Brushes.Black,98,12);
                    g.DrawString("Private 1234",f,Brushes.Black,99,47);
                    g.DrawString("A short note to keep.",f,Brushes.Black,98,98);
                }
                var doc=new ShotDocument(b){Radius=44};
                doc.Add(new ShotMark(ShotTool.Cover,new Point(90,45),Color.Black,4){End=new Point(291,89)});
                using(var image=doc.Render()){
                    var output=Read(reader,image,"Redacted");
                    Check(output.Text.Contains("Rossi travels") && output.Text.Contains("short note"),"keep unmasked rounded text");
                    Check(!output.Text.Contains("1234") && !output.Text.Contains("Private"),"recognize redacted pixels only");
                }
            }
        }
        static void Packed(LocalReader reader)
        {
            using(var b=new Bitmap(870,1300,PixelFormat.Format32bppRgb)){
                using(var g=Graphics.FromImage(b))
                using(var f=new Font("Microsoft YaHei UI",18,GraphicsUnit.Pixel)){
                    g.Clear(Color.White);
                    for(int i=1;i<=44;i++)
                        TextRenderer.DrawText(g,"第 "+i+" 行  Rossi note   明天出发",f,new Point(17,9+(i-1)*29),Color.Black,
                            TextFormatFlags.SingleLine|TextFormatFlags.NoPrefix);
                }
                var output=Read(reader,b,"Paragraph");
                Check(output.Lines.Count==44 && output.Text.Contains("44"),"dense text paragraph all 44 lines");
            }
        }
        [STAThread]static int Main()
        {
            Win.Init();
            using(var reader=new LocalReader()){
                Vertical(reader);NarrowTable(reader);Columns(reader);Wide(reader);
                Colored(reader);Tall(reader);Rounded(reader);Packed(reader);
            }
            Console.WriteLine("Reader layout checks={0} failures={1}",checks,failures);
            return failures>0?1:0;
        }
    }
}
