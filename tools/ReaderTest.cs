using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Diagnostics;
using System.Threading;

namespace Rossi
{
    // Local, synthetic fixtures only. Never give the reader real desktop contents.
    internal static class ReaderTest
    {
        static int failures;
        static void Check(bool ok,string label)
        {
            Console.WriteLine((ok?"PASS ":"FAIL ")+label);
            if(!ok)failures++;
        }
        static readonly string[] Sample={
            "洛茜截图 文字识别 快速复制",
            "Rossi Screen Capture 2026",
            "日本語のテキストをコピーします"
        };
        internal static Bitmap Page(float size,bool dark,string[] lines)
        {
            int spacing=(int)Math.Ceiling(size*1.65);
            int w=(int)Math.Ceiling(size*19.5);
            var b=new Bitmap(w,spacing*lines.Length+18,PixelFormat.Format32bppRgb);
            using(var g=Graphics.FromImage(b))
            using(var zh=new Font("Microsoft YaHei UI",size,GraphicsUnit.Pixel))
            using(var ja=new Font("Yu Gothic UI",size,GraphicsUnit.Pixel))
            using(var en=new Font("Segoe UI",size,GraphicsUnit.Pixel)){
                g.Clear(dark?Color.FromArgb(37,38,43):Color.White);
                g.TextRenderingHint=TextRenderingHint.ClearTypeGridFit;
                for(int i=0;i<lines.Length;i++){
                    string s=lines[i];
                    g.DrawString(s,s.IndexOf('の')>=0 || s.IndexOf('で')>=0?ja:s[0]<'一'?en:zh,
                        dark?Brushes.White:Brushes.Black,11,8+i*spacing);
                }
            }
            return b;
        }
        static string Compact(string s){return s.Replace("\r","").Replace("\n","").Replace(" ","");}
        [STAThread]
        static int Main(string[] args)
        {
            Win.Init();
            if(Array.IndexOf(args,"system")>=0){
                var engine=Windows.Media.Ocr.OcrEngine.TryCreateFromUserProfileLanguages();
                if(engine==null){Console.WriteLine("No Windows OCR language installed. Skipping fallback.");return 0;}
                string language=engine.RecognizerLanguage.LanguageTag;
                Console.WriteLine("Windows OCR language "+language);
                string[] card=language.StartsWith("zh")?new[]{"快速复制文字","文字识别"}:
                    language.StartsWith("ja")?new[]{"日本語のテキスト","画面を確認します"}:
                    new[]{"Rossi Screen Capture","Verify the text."};
                foreach(int size in new[]{16,32})
                using(var b=Page(size,false,card)){
                    var result=System.Threading.Tasks.Task.Run(()=>ReaderService.WindowsRead(b,CancellationToken.None)).Result;
                    Console.WriteLine(result.Text.Replace("\r\n"," / "));
                    Check(result.SystemReader && result.Lines.Count>=1,"system reader available");
                    foreach(var line in result.Lines){
                        var r=line.Bounds;
                        int start=result.Caret(new Point(r.Left,r.Top+r.Height/2));
                        int end=result.Caret(new Point(r.Right,r.Top+r.Height/2));
                        Check(start==line.Start && end==line.Start+line.Text.Length &&
                            new Rectangle(Point.Empty,b.Size).Contains(r),"fallback row selection");
                    }
                    if(language.StartsWith("zh") || language.StartsWith("ja") || language.StartsWith("en"))
                        Check(Compact(result.Text)==Compact(String.Join("",card)),"system reader sample at "+size+" px");
                }
                using(var b=new Bitmap(740,5580)){
                    using(var g=Graphics.FromImage(b))
                    using(var caption=Page(26,false,card)){
                        g.Clear(Color.White);
                        g.DrawImageUnscaled(caption,12,30);
                        g.DrawImageUnscaled(caption,12,2762);
                        g.DrawImageUnscaled(caption,12,5400);
                    }
                    var result=System.Threading.Tasks.Task.Run(()=>ReaderService.WindowsRead(b,CancellationToken.None)).Result;
                    foreach(var line in result.Lines)Console.WriteLine("y={0} {1}",line.Bounds.Y,line.Text);
                    Check(result.Lines.Count==6 && result.Lines[5].Bounds.Y>5400,"system reader on long image with text crossing tile boundary");
                }
                return failures==0?0:1;
            }
            using(var b=Page(24,false,Sample)){
                var sw=Stopwatch.StartNew();
                using(var instance=new LocalReader()){
                    Console.WriteLine("Load {0:0.00} ms",sw.Elapsed.TotalMilliseconds);
                    for(int i=0;i<3;i++){
                        sw.Restart();
                        var result=instance.Read(b,CancellationToken.None);
                        var text=result.Text;
                        Console.WriteLine("Read {0:0.00} ms | {1}",sw.Elapsed.TotalMilliseconds,text.Replace("\r\n"," / "));
                        if(i==0){
                            foreach(var sample in Sample)Check(Compact(text).Contains(Compact(sample)),sample);
                            Check(result.Lines.Count==3,"three selectable rows on a mixed-language page");
                            foreach(var row in result.Lines){
                                var r=row.Bounds;
                                int y=r.Top+r.Height/2;
                                int a=result.Caret(new Point(r.Left-10,y)),z=result.Caret(new Point(r.Right+10,y));
                                Check(text.Substring(a,z-a)==row.Text,"horizontal selection stays in its row");
                                bool sorted=row.Edges.Length==row.Text.Length+1;
                                for(int j=1;j<row.Edges.Length;j++)sorted&=row.Edges[j]>=row.Edges[j-1];
                                Check(sorted,"editable text and screen caret offsets agree");
                            }
                        }
                    }
                    using(var tiny=Page(15,true,Sample)){
                        string text=instance.Read(tiny,CancellationToken.None).Text;
                        foreach(var sample in Sample)Check(Compact(text).Contains(Compact(sample)),"dark "+sample);
                    }
                    var pairs=new[]{"下午 5 点再出发","下午5点再出发","第 12 页","第12页","メールのデータをコピーする","ID-25-ABC"};
                    using(var contrast=Page(22,false,pairs)){
                        var result=instance.Read(contrast,CancellationToken.None);
                        Console.WriteLine(result.Text.Replace("\r\n"," / "));
                        foreach(var line in pairs)Check(result.Text.Contains(line),"spacing and punctuation "+line);
                    }
                    var captions=new[]{"洛茜·旅行","洛茜 · 旅行","英国·伦敦","英国 · 伦敦","2025·年终报告","2025 · 年终报告"};
                    using(var labels=Page(24,false,captions)){
                        var page=instance.Read(labels,CancellationToken.None);
                        Console.WriteLine(page.Text.Replace("\r\n"," / "));
                        Check(page.Text==String.Join("\r\n",captions),"distinguish a name from spaced UI separators");
                        bool good=true;
                        foreach(var row in page.Lines)for(int i=1;i<row.Edges.Length;i++)good&=row.Edges[i]>=row.Edges[i-1];
                        Check(good,"restored separator spaces keep ordered selectable edges");
                    }
                    using(var blank=new Bitmap(175,59)){
                        using(var g=Graphics.FromImage(blank))g.Clear(Color.White);
                        var page=instance.Read(blank,CancellationToken.None);
                        Check(page.Lines.Count==0 && page.Text=="" && page.Caret(Point.Empty)==0,"empty screenshot");
                        bool canceled=false;
                        try{instance.Read(blank,new CancellationToken(true));}
                        catch(OperationCanceledException){canceled=true;}
                        Check(canceled,"canceled before model evaluation");
                    }
                    using(var card=new Bitmap(650,250)){
                        using(var g=Graphics.FromImage(card)){
                            g.Clear(Color.FromArgb(83,114,170));
                            g.FillRectangle(Brushes.MediumPurple,120,0,138,250);
                            g.FillRectangle(Brushes.DarkSlateBlue,485,0,145,250);
                            g.DrawImageUnscaled(b,45,50);
                        }
                        string text=instance.Read(card,CancellationToken.None).Text;
                        foreach(var sample in Sample)Check(Compact(text).Contains(Compact(sample)),"varied background "+sample);
                    }
                }
            }
            return failures==0?0:1;
        }
    }
}
