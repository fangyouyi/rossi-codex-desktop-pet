using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Rossi
{
    internal static class CaptureTest
    {
        static int failed,checks;
        static void Check(bool ok,string label)
        {
            checks++;
            if(!ok){failed++;Console.WriteLine("FAIL "+label);}
        }
        static void Geometry()
        {
            var desktop=new Rectangle(-1920,-200,3840,1280);
            var selection=new Rectangle(-800,110,560,310);
            Check(ShotGeometry.Drag(new Point(-240,420),new Point(-800,110),desktop,false)==selection,
                "inverse drag on a monitor to the left");
            Check(ShotGeometry.Drag(new Point(-50,10),new Point(2010,-400),desktop,false)==
                new Rectangle(-50,-200,1970,210),"cross-display crop clamps to physical bounds");
            Check(ShotGeometry.Drag(new Point(0,0),new Point(70,110),desktop,true)==
                new Rectangle(0,0,70,70),"square constraint");
            Check(ShotGeometry.Move(selection,-2500,-900,desktop)==new Rectangle(-1920,-200,560,310),"move never truncates");
            var edge=ShotGeometry.Hit(selection,new Point(-243,419),6);
            Check(edge==(Edge.Right|Edge.Bottom),"corner handle");
            Check(ShotGeometry.Resize(selection,edge,20,50,desktop)==new Rectangle(-800,110,580,360),"two-axis resize");
            Check(ShotGeometry.Resize(selection,Edge.Left,750,0,desktop).Width>=1,"handle stays nonempty");
            Check(ShotGeometry.Hit(selection,new Point(-601,205),6)==Edge.Move,"inside moves");
            Check(ShotGeometry.SnapLine(Point.Empty,new Point(150,9))==new Point(150,0),"horizontal line snapping");
            var circle=new ShotMark(ShotTool.Ellipse,new Point(21,12),Color.Red,3);
            circle.Continue(new Point(151,161),true,new Rectangle(0,0,120,60));
            Check(circle.End.X-circle.Start.X==circle.End.Y-circle.Start.Y && circle.End.Y==59,
                "Shift circle stays round when dragged beyond the crop");
            var arrow=new ShotMark(ShotTool.Arrow,new Point(60,20),Color.Red,3);
            arrow.Continue(new Point(20,-15),true,new Rectangle(0,0,120,60));
            Check(arrow.End==new Point(40,0),"snapped diagonal stays at 45 degrees at crop boundary");
            var monitors=new[]{new Rectangle(-1480,0,1480,910),new Rectangle(0,0,1920,1080)};
            var windows=new[]{new Rectangle(-100,50,270,632),new Rectangle(10,30,800,700)};
            Check(ShotGeometry.Window(new Point(65,220),windows,monitors)==windows[0],"front window wins");
            Check(ShotGeometry.Window(new Point(-450,18),windows,monitors)==monitors[0],"desktop selects current monitor");
            var dock=ShotGeometry.Dock(new Rectangle(-200,810,199,100),new Size(620,52),monitors[0],9);
            Check(monitors[0].Contains(dock) && dock.Bottom<=801,"toolbar flips up on a negative monitor");
        }
        static void Drawing()
        {
            using(var b=new Bitmap(400,245,PixelFormat.Format32bppRgb)){
                using(var g=Graphics.FromImage(b))g.Clear(Color.White);
                b.SetPixel(40,35,Color.FromArgb(21,140,172));
                var doc=new ShotDocument(b){Area=new Rectangle(40,35,300,180)};
                using(var plain=doc.Render()){
                    Check(plain.Size==new Size(300,180) && plain.GetPixel(0,0).ToArgb()==Color.FromArgb(21,140,172).ToArgb(),
                        "lossless selection and exact offset");
                }
                doc.Radius=18;
                doc.Add(new ShotMark(ShotTool.Line,new Point(70,75),Color.Red,4){End=new Point(200,75)});
                doc.Add(new ShotMark(ShotTool.Ellipse,new Point(90,108),Color.Blue,4){End=new Point(200,190)});
                doc.Add(new ShotMark(ShotTool.Number,new Point(270,80),Color.DarkGreen,24));
                doc.Add(new ShotMark(ShotTool.Number,new Point(270,140),Color.DarkGreen,24));
                Check(doc.NextNumber==3,"automatic consecutive numbering");
                doc.Undo();
                Check(doc.NextNumber==2 && doc.CanRedo,"undo releases the last number");
                doc.Redo();
                Check(doc.NextNumber==3 && !doc.CanRedo,"redo restores the same number");
                using(var crop=doc.Render()){
                    Check(crop.GetPixel(0,0).A==0 && crop.GetPixel(299,0).A==0 &&
                          crop.GetPixel(299,179).A==0 && crop.GetPixel(0,179).A==0,"four transparent corners");
                    Check(crop.GetPixel(65,40).G<30 && crop.GetPixel(65,40).R>220,"colored line exported");
                    Check(crop.GetPixel(105,73).R<30 && crop.GetPixel(105,73).B>220,"ellipse exported");
                    Check(crop.GetPixel(222,105).R<100,"badge exported");
                    Check(crop.GetPixel(18,0).A==255 && crop.GetPixel(150,179).A==255,"no translucent straight edges");
                    using(var ms=new MemoryStream()){
                        crop.Save(ms,ImageFormat.Png);ms.Position=0;
                        using(var loaded=new Bitmap(ms))Check(loaded.GetPixel(0,0).A==0 && loaded.GetPixel(150,90).A==255,"PNG retains transparency");
                    }
                }
                doc.Undo();
                doc.Add(new ShotMark(ShotTool.Cover,new Point(60,52),Color.Black,3){End=new Point(243,132)});
                using(var crop=doc.Render())Check(!doc.CanRedo && crop.GetPixel(65,40).ToArgb()==Color.Black.ToArgb(),"redaction overwrites text and discards redo");
                Check(b.GetPixel(105,75).ToArgb()==Color.White.ToArgb(),"source never modified");
                doc.Area=new Rectangle(0,0,1,1);
                using(var dot=doc.Render())Check(dot.GetPixel(0,0).A==255,"one pixel export");
            }
        }
        static int InkHeight(Bitmap b,int x)
        {
            int h=0;
            for(int y=0;y<b.Height;y++)if(b.GetPixel(x,y).R>180)h++;
            return h;
        }
        static void MarkStyles()
        {
            using(var page=new Bitmap(330,152)){
                using(var g=Graphics.FromImage(page))g.Clear(Color.Black);
                var arrows=new ShotDocument(page);
                arrows.Add(new ShotMark(ShotTool.Arrow,new Point(12,72),Color.Red,5){End=new Point(306,72)});
                using(var b=arrows.Render()){
                    int tail=InkHeight(b,32),mid=InkHeight(b,147),front=InkHeight(b,246);
                    Check(tail<mid && mid<front && front>=8,"filled arrow continuously widens toward its head");
                    int widest=0;
                    for(int i=251;i<306;i++)widest=Math.Max(widest,InkHeight(b,i));
                    Check(widest>front*2 && InkHeight(b,307)==0,"prominent arrow shoulder and precise point");
                }
                var nums=new ShotDocument(page);
                nums.Add(new ShotMark(ShotTool.Number,new Point(65,70),Color.Red,24));
                nums.Add(new ShotMark(ShotTool.Number,new Point(235,70),Color.Red,54));
                using(var b=nums.Render()){
                    Check(Math.Abs(InkHeight(b,65)-24)<=4 && Math.Abs(InkHeight(b,235)-54)<=4,
                        "number size is badge diameter in source pixels");
                }
                Check(ShotMark.FontSize(32)==32 && ShotMark.FontSize(17)==17,"font pixels are independent of stroke settings");
                var labels=new ShotDocument(page);
                labels.Add(new ShotMark(ShotTool.Label,new Point(25,30),Color.Red,24){Text="Hi"});
                using(var b=labels.Render()){
                    int above=0,below=0;
                    for(int y=0;y<b.Height;y++)for(int x=0;x<b.Width;x++)
                        if(b.GetPixel(x,y).R>100){if(y>66)below++;else above++;}
                    Check(above>10 && below==0 && b.GetPixel(26,31).G==0,"24 px lettering has no background or oversized glyphs");
                }
            }
        }
        static void RoundedAction()
        {
            var bounds=new Rectangle(86,70,1040,488);
            var card=new Rectangle(132,106,948,412);
            var action=new Rectangle(196,397,181,60);
            using(var b=new Bitmap(1250,760)){
                using(var g=Graphics.FromImage(b)){
                    g.Clear(Color.LightGray);
                    g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                    g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                    var red=Color.FromArgb(221,73,57);
                    Glass.Pill(g,Color.FromArgb(235,232,228),bounds.X,bounds.Y,bounds.Width,bounds.Height,25);
                    Glass.Pill(g,Color.White,card.X,card.Y,card.Width,card.Height,19);
                    using(var f=new Font("Microsoft YaHei UI",23,GraphicsUnit.Pixel)){
                        g.DrawString("沿河向北走，六点在桥头见。",f,Brushes.DarkSlateGray,192,286);
                        g.DrawString("朝の京都、鴨川をゆっくり歩く。",f,Brushes.DarkSlateGray,192,328);
                    }
                    Glass.Pill(g,red,action.X,action.Y,action.Width,action.Height,13);
                    ShotUi.Text(g,"查看路线",action,Color.White,22,true);
                    Glass.Pill(g,Color.FromArgb(251,232,209),666,156,353,310,23);
                }
                using(var frame=ShotFrame.From(b)){
                    int probes=0,exact=0;
                    var time=System.Diagnostics.Stopwatch.StartNew();
                    for(int y=398;y<457;y+=3)for(int x=197;x<377;x+=3){
                        var c=b.GetPixel(x,y);
                        if(c.R<=c.G+40 && !(y>405 && y<448 && x>220 && x<350))continue;
                        probes++;
                        var boxes=frame.Panels(bounds,new Point(x,y));
                        if(boxes.Count==2 && boxes.Contains(card) && boxes.Contains(action))exact++;
                    }
                    Console.WriteLine("Rounded control on a nested card: {0}/{1} exact chains, {2} ms",
                        exact,probes,time.ElapsedMilliseconds);
                    Check(probes>1100 && probes==exact,"rounded anti-aliased button stays selected across text and corners");
                }
            }
        }
        static void VisualTargets()
        {
            RoundedAction();
            var bounds=new Rectangle(0,0,1300,720);
            using(var b=new Bitmap(bounds.Width,bounds.Height)){
                var card=new Rectangle(158,79,836,486);
                var action=new Rectangle(192,306,240,65);
                using(var g=Graphics.FromImage(b)){
                    g.Clear(Color.FromArgb(28,29,31));
                    Glass.Pill(g,Color.FromArgb(39,40,43),card.Left,card.Top,card.Width,card.Height,15);
                    Glass.Pill(g,Color.FromArgb(53,55,59),action.Left,action.Top,action.Width,action.Height,9);
                }
                using(var f=ShotFrame.From(b)){
                    var targets=f.Panels(bounds,new Point(282,336));
                    Check(targets.Contains(card) && targets.Contains(action),"detect nested low-contrast dark panels "+String.Join(" / ",targets));
                    Check(f.Panels(bounds,new Point(1,0)).Count==0 && f.Panels(bounds,new Point(1299,719)).Count==0,
                        "desktop corners stay within the frozen buffer");
                    Check(f.Panels(new Rectangle(-80,-20,1600,920),new Point(-10,0)).Count==0,"clamp clipped monitor and reject out-of-frame pointer");
                }
                using(var g=Graphics.FromImage(b)){
                    g.Clear(Color.White);
                    using(var font=new Font("Segoe UI",22,FontStyle.Regular,GraphicsUnit.Pixel))
                        for(int i=0;i<12;i++)g.DrawString("IIII  ABC  Tokyo  |  File  |  Reading  "+i,font,Brushes.Black,123,42+i*36);
                }
                using(var f=ShotFrame.From(b)){
                    int caught=0;
                    for(int i=0;i<30;i++)if(f.Panels(bounds,new Point(130+i*8,121)).Count!=0)caught++;
                    Check(caught==0,"text strokes do not form fake buttons, false hits="+caught);
                }
                var rand=new Random(95);
                using(var g=Graphics.FromImage(b)){
                    for(int i=0;i<6000;i++){
                        using(var brush=new SolidBrush(Color.FromArgb(rand.Next(255),rand.Next(255),rand.Next(255))))
                            g.FillEllipse(brush,rand.Next(0,b.Width),rand.Next(0,b.Height),rand.Next(15,95),rand.Next(8,66));
                    }
                }
                using(var f=ShotFrame.From(b)){
                    int caught=0;var time=Stopwatch.StartNew();
                    for(int j=0;j<50;j++)if(f.Panels(bounds,new Point(310+j*12,228+j*2)).Count!=0)caught++;
                    Check(caught==0,"irregular textures do not become rectangles, false hits="+caught);
                    Console.WriteLine("50 textured panel probes {0:F2}ms",time.Elapsed.TotalMilliseconds);
                }
            }
        }
        static void FirstFrame()
        {
            var screen=new Rectangle(0,0,1920,1080);
            var inner=new Rectangle(281,197,836,462);
            var other=new Rectangle(895,118,792,657);
            using(var sample=new Bitmap(screen.Width,screen.Height))
            using(var output=new Bitmap(screen.Width,screen.Height)){
                using(var g=Graphics.FromImage(sample))g.Clear(Color.Coral);
                foreach(var initial in new[]{screen,inner,other}){
                    using(var frame=ShotFrame.From(sample)){
                        frame.PrepareFirstPaint(initial);
                        using(var g=Graphics.FromImage(output))frame.Paint(g,screen,inner);
                        Check(output.GetPixel(320,225).ToArgb()==Color.Coral.ToArgb() &&
                            output.GetPixel(1332,475).R<200 && output.GetPixel(25,810).R<200,
                            "first paint uses current selection despite initial view "+initial);
                        frame.DropPreview();
                        using(var g=Graphics.FromImage(output))frame.Paint(g,screen,other);
                        Check(output.GetPixel(1332,475).ToArgb()==Color.Coral.ToArgb() &&
                            output.GetPixel(320,225).R<200,"rebuilt preview uses pristine frame");
                    }
                }
                bool clean=true;
                for(int i=0;i<12;i++){
                    using(var frame=ShotFrame.From(sample)){
                        frame.PrepareFirstPaint(inner);
                        if(i%2==0){
                            frame.DropPreview();
                            clean&=frame.Image.GetPixel(1866,1066).ToArgb()==Color.Coral.ToArgb();
                        }
                    }
                }
                Check(clean,"rapid cancel joins in-flight pixels before buffer disposal");
            }
        }
        static void Frames()
        {
            FirstFrame();
            using(var sample=new Bitmap(250,120)){
                using(var g=Graphics.FromImage(sample))g.Clear(Color.FromArgb(200,140,80));
                sample.SetPixel(32,17,Color.Lime);
                sample.SetPixel(70,90,Color.Cyan);
                using(var frame=ShotFrame.From(sample))
                using(var painted=new Bitmap(250,120)){
                    using(var g=Graphics.FromImage(painted))
                        frame.Paint(g,new Rectangle(0,0,250,120),new Rectangle(20,15,45,55));
                    Check(painted.GetPixel(32,17).ToArgb()==Color.Lime.ToArgb(),"original bright selection");
                    Check(painted.GetPixel(10,10).R<160 && painted.GetPixel(10,10).R>60,"dim outside");
                    Check(frame.Image.GetPixel(70,90).ToArgb()==Color.Cyan.ToArgb(),"mask does not change source");
                    var doc=new ShotDocument(frame.Image){Area=new Rectangle(20,15,45,55),Radius=9};
                    using(var output=doc.Render()){
                        Check(output.GetPixel(12,2).ToArgb()==Color.Lime.ToArgb(),"DIB selection rendered opaque");
                        int bytes=45*55*4;
                        IntPtr mem=Marshal.AllocHGlobal(bytes+124);
                        try{
                            ShotOutput.WriteDib(output,mem,true);
                            Check(Marshal.ReadInt32(mem,0)==124 && Marshal.ReadInt32(mem,4)==45 && Marshal.ReadInt32(mem,8)==55,
                                "BITMAPV5HEADER dimensions");
                            Check(Marshal.ReadInt32(mem,124+(52*45+12)*4)==Color.Lime.ToArgb(),"clipboard is bottom up BGRA");
                            Check(Marshal.ReadInt32(mem,124)==0,"alpha cleared in clipboard corner");
                            ShotOutput.WriteDib(output,mem,false);
                            Check(Marshal.ReadInt32(mem,0)==40 && (Marshal.ReadInt32(mem,40)&0xffffff)==0xffffff,
                                "legacy DIB fallback flattens on white");
                        }finally{Marshal.FreeHGlobal(mem);}
                        string folder=Path.GetFullPath("build");
                        string path=ShotOutput.SaveNew(output,folder);
                        string other=ShotOutput.SaveNew(output,folder);
                        try{
                            Check(path!=other && File.Exists(path) && File.Exists(other),"rapid saves never overwrite");
                            ShotOutput.Save(output,path);
                            using(var saved=new Bitmap(path))Check(saved.GetPixel(0,0).A==0 && saved.GetPixel(12,2).ToArgb()==Color.Lime.ToArgb(),
                                "atomic PNG replacement");
                        }finally{File.Delete(path);File.Delete(other);}
                    }
                }
            }
        }
        static void LongPreview()
        {
            using(var page=new Bitmap(120,12000,PixelFormat.Format32bppRgb))
            using(var dest=new Bitmap(320,330,PixelFormat.Format32bppRgb))
            using(var tile=new ShotFrame(dest.Size))
            using(var g=Graphics.FromImage(dest)){
                using(var h=Graphics.FromImage(page)){
                    h.Clear(Color.LightGray);
                    h.FillRectangle(Brushes.Teal,20,11033,40,30);
                    h.FillRectangle(Brushes.Coral,20,11063,40,30);
                }
                var view=new Rectangle(10,-44000,480,48000);
                tile.Preview(g,new Rectangle(Point.Empty,dest.Size),page,view,b=>{});
                Check(dest.GetPixel(112,146).ToArgb()==Color.Teal.ToArgb() &&
                    dest.GetPixel(112,300).ToArgb()==Color.Coral.ToArgb(),
                    "4x preview far down a 12,000px tall image");
                view.Y-=120;
                tile.Preview(g,new Rectangle(91,150,60,80),page,view,b=>{});
                Check(dest.GetPixel(112,146).ToArgb()==Color.Teal.ToArgb() &&
                    dest.GetPixel(112,165).ToArgb()==Color.Coral.ToArgb(),"dirty preview paints only the changed region");
            }
            using(var b=new Bitmap(220,150,PixelFormat.Format32bppRgb)){
                using(var g=Graphics.FromImage(b))g.Clear(Color.Teal);
                using(var frame=ShotFrame.From(b))
                using(var doc=new ScrollStrip(frame.Image)){
                    using(var g=Graphics.FromImage(frame.Image))g.Clear(Color.Coral);
                    using(var output=doc.Render())Check(output.GetPixel(10,10).ToArgb()==Color.Teal.ToArgb(),
                        "a retained first scroll frame is independent of the capture buffer");
                }
            }
        }
        static Bitmap Slice(Bitmap content,int top,int height,int offset)
        {
            const int footer=22;
            var b=new Bitmap(content.Width,height);
            using(var g=Graphics.FromImage(b)){
                g.DrawImageUnscaled(content,0,top-offset);
                g.FillRectangle(Brushes.Teal,0,0,b.Width,top);
                g.FillRectangle(Brushes.Coral,0,height-footer,b.Width,footer);
            }
            return b;
        }
        static void Scrolling()
        {
            const int head=39,h=361;
            using(var page=new Bitmap(445,2100))
            using(var f=new Font("Microsoft YaHei UI",16,GraphicsUnit.Pixel)){
                var rng=new Random(431);
                using(var g=Graphics.FromImage(page)){
                    g.Clear(Color.White);
                    for(int i=1;i<72;i++){
                        g.DrawString("洛茜     第 "+i+" 条记录  ·  "+rng.Next()+" / "+rng.Next(),f,Brushes.Black,12,i*28);
                        g.FillRectangle(Brushes.RosyBrown,5,i*28+24,10+i*5,1);
                    }
                }
                using(var first=Slice(page,head,h,0))
                using(var strip=new ScrollStrip(first)){
                    Check(strip.Append(first)==ScrollChange.Same && strip.Height==h,"no movement adds no duplicate");
                    int offset=0;
                    foreach(int delta in new[]{119,92,183,17,111,162}){
                        offset+=delta;
                        using(var next=Slice(page,head,h,offset))
                            Check(strip.Append(next)==ScrollChange.Added && strip.Height==h+offset,"stitch displacement "+delta);
                    }
                    using(var skip=Slice(page,head,h,offset+650))
                        Check(strip.Append(skip)==ScrollChange.Lost && strip.Height==h+offset,"no overlap leaves the strip untouched");
                    using(var result=strip.Render())
                    using(var expected=Slice(page,head,h+offset,0)){
                        bool exact=expected.Size==result.Size;
                        for(int y=0;exact && y<expected.Height;y++)
                            for(int x=0;x<expected.Width;x+=4)
                                if(expected.GetPixel(x,y)!=result.GetPixel(x,y)){exact=false;break;}
                        Check(exact,"every sampled pixel matches the original, header and footer appear once");
                    }
                    strip.Undo();
                    Check(strip.Height==h+offset-162,"longshot rollback");
                    using(var next=Slice(page,head,h,offset))
                        Check(strip.Append(next)==ScrollChange.Added && strip.Height==h+offset,"resume after undo");
                }
                using(var first=Slice(page,head,h,0))
                using(var strip=new ScrollStrip(first))
                using(var next=Slice(page,head,h,119)){
                    using(var g=Graphics.FromImage(next))g.FillRectangle(Brushes.Gold,430,90,15,100);
                    Check(strip.Append(next)==ScrollChange.Added && strip.Height==480,"moving scrollbar ignored");
                    strip.Undo();
                    Check(strip.Append(next)!=ScrollChange.Added && strip.Append(next)!=ScrollChange.Added &&
                        strip.Height==h,"undo survives repeated timer ticks and finish on the same frame");
                    using(var moved=Slice(page,head,h,90))
                        Check(strip.Append(moved)==ScrollChange.Added && strip.Height==h+90,"resume when the user actually scrolls");
                }
            }
        }
        static void Translation()
        {
            Uri endpoint;
            Check(!TranslationOptions.Endpoint("",out endpoint) &&
                  !TranslationOptions.Endpoint("http://example.com/v1",out endpoint) &&
                  !TranslationOptions.Endpoint("file:///D:/tmp",out endpoint) &&
                  !TranslationOptions.Endpoint("https://a:b@example.org/test",out endpoint) &&
                  !TranslationOptions.Endpoint("https://example.org/v1?token=private",out endpoint),"no insecure remote endpoints or embedded credentials");
            Check(TranslationOptions.Endpoint("http://127.0.0.1:11434/v1",out endpoint) && endpoint.AbsolutePath=="/v1/chat/completions",
                  "local model server may use loopback HTTP");
            Check(TranslationOptions.Endpoint("https://example.com/api/v1/chat/completions",out endpoint) &&
                  endpoint.AbsolutePath=="/api/v1/chat/completions","preserve complete endpoint");
            var options=new TranslationOptions{Address="https://example.com/v1",Model="mock-local",Token="this-is-a-synthetic-key"};
            string body=options.Payload("朝の京都\nhello");
            var parsed=new System.Web.Script.Serialization.JavaScriptSerializer().DeserializeObject(body) as System.Collections.Generic.Dictionary<string,object>;
            var messages=(object[])parsed["messages"];
            var item=(System.Collections.Generic.Dictionary<string,object>)messages[1];
            Check(messages.Length==2 && (string)item["content"]=="朝の京都\nhello" && !body.Contains(options.Token) && !body.Contains("image"),
                "only the chosen string is sent, excluding credentials and pixels from the body");
            Check(TranslationOptions.Parse("{\"choices\":[{\"message\":{\"content\":\"早晨的京都\"}}]}")=="早晨的京都",
                "read translation with no automatic actions");
            Check(ShotEditor.JoinLines("中文\r\n测试\r\nここです")=="中文测试ここです" &&
                  ShotEditor.JoinLines("On the\r\nriver")=="On the river","join Chinese and Japanese without spurious spaces");
        }
        [DllImport("kernel32.dll")] static extern IntPtr GlobalLock(IntPtr handle);
        [DllImport("kernel32.dll")] static extern bool GlobalUnlock(IntPtr handle);
        [DllImport("kernel32.dll")] static extern UIntPtr GlobalSize(IntPtr handle);
        [DllImport("gdi32.dll")] static extern int SetDIBitsToDevice(IntPtr dc,int x,int y,int width,int height,
            int sx,int sy,int start,int rows,IntPtr source,IntPtr header,uint mode);
        // Let the Windows image consumer decode the exact handles offered
        // to the clipboard, without replacing anything on the user's desktop.
        static void ClipboardPayload()
        {
            // Both exact-block and partial-block endings, very narrow crops and
            // random partial alpha values must survive a Windows PNG decode.
            foreach(var size in new[]{new Size(1,1),new Size(207,79),new Size(8191,3),new Size(731,432)}){
                using(var noisy=new Bitmap(size.Width,size.Height,PixelFormat.Format32bppArgb)){
                    var rng=new Random(122);
                    var pixels=new byte[4*size.Width*size.Height];
                    rng.NextBytes(pixels);
                    var data=noisy.LockBits(new Rectangle(Point.Empty,size),ImageLockMode.WriteOnly,noisy.PixelFormat);
                    Marshal.Copy(pixels,0,data.Scan0,pixels.Length);
                    noisy.UnlockBits(data);
                    int bytes=ClipboardPng.ByteCount(size.Width,size.Height);
                    IntPtr memory=Marshal.AllocHGlobal(bytes+16);
                    try{
                        Marshal.WriteInt32(memory,bytes,0x01234567);
                        ClipboardPng.Write(noisy,memory,IntPtr.Zero,IntPtr.Zero);
                        Check(Marshal.ReadInt32(memory,bytes)==0x01234567,"PNG fits exact allocation");
                        var array=new byte[bytes];Marshal.Copy(memory,array,0,bytes);
                        using(var s=new MemoryStream(array))using(var pasted=new Bitmap(s)){
                            bool pixelsMatch=pasted.Size==size;
                            for(int y=0;y<pasted.Height;y++)
                                for(int x=0;x<pasted.Width;x+=5){
                                    var a=noisy.GetPixel(x,y);var b=pasted.GetPixel(x,y);
                                    if(a.ToArgb()!=b.ToArgb() && (a.A!=0 || b.A!=0))pixelsMatch=false;
                                }
                            Check(pixelsMatch,"lossless clipboard alpha and color "+size);
                        }
                    }finally{Marshal.FreeHGlobal(memory);}
                }
            }
            using(var image=new Bitmap(817,320,PixelFormat.Format32bppArgb)){
                using(var g=Graphics.FromImage(image))g.Clear(Color.DarkCyan);
                image.SetPixel(23,78,Color.FromArgb(128,255,0,0));
                using(var p=new ShotOutput.Prepared(image,new Rectangle(Point.Empty,image.Size),true)){
                    var legacy=GlobalLock(p.Legacy);var alpha=GlobalLock(p.V5);
                    try{
                        var i=4*((image.Height-1-78)*image.Width+23);
                        Check(Marshal.ReadInt32(legacy,40+i)==Color.FromArgb(255,127,127).ToArgb(),
                            "parallel legacy DIB flattens partial alpha onto white");
                        Check(Marshal.ReadInt32(alpha,124+i)==Color.FromArgb(128,255,0,0).ToArgb(),
                            "parallel V5 DIB preserves partial alpha");
                    }finally{GlobalUnlock(p.Legacy);GlobalUnlock(p.V5);}
                }
            }
            using(var image=new Bitmap(1001,10000,PixelFormat.Format32bppArgb)){
                using(var g=Graphics.FromImage(image))g.Clear(Color.DarkBlue);
                ShotDocument.Round(image,24);
                using(var p=new ShotOutput.Prepared(image,new Rectangle(Point.Empty,image.Size),true)){
                    Check(p.Png!=IntPtr.Zero && p.Legacy!=IntPtr.Zero && p.V5==IntPtr.Zero,
                        "large rounded clips fit in two full-size payloads");
                    var legacy=GlobalLock(p.Legacy);
                    try{
                        Check(Marshal.ReadInt32(legacy,40)==Color.White.ToArgb() &&
                            Marshal.ReadInt32(legacy,40+400)==Color.DarkBlue.ToArgb(),"large clip corner and body");
                    }finally{GlobalUnlock(p.Legacy);}
                }
            }
            using(var image=new Bitmap(200,140,PixelFormat.Format32bppRgb)){
                using(var g=Graphics.FromImage(image))g.Clear(Color.DarkBlue);
                image.SetPixel(66,33,Color.Gold);
                var doc=new ShotDocument(image){Area=new Rectangle(53,20,117,71)};
                foreach(var radius in new[]{0,9}){
                    doc.Radius=radius;
                    using(var payload=ShotOutput.Prepare(doc)){
                        Check(payload.Legacy!=IntPtr.Zero,"DIB published for every crop");
                        IntPtr q=GlobalLock(payload.Legacy);
                        try{
                            using(var pasted=new Bitmap(117,71,PixelFormat.Format32bppRgb)){
                                using(var g=Graphics.FromImage(pasted)){
                                    var dc=g.GetHdc();
                                    try{Check(SetDIBitsToDevice(dc,0,0,117,71,0,0,0,71,IntPtr.Add(q,40),q,0)==71,"Windows DIB consumer accepted every row");}
                                    finally{g.ReleaseHdc(dc);}
                                }
                                Check(pasted.GetPixel(13,13).ToArgb()==Color.Gold.ToArgb() &&
                                    pasted.GetPixel(0,0).ToArgb()==(radius==0?Color.DarkBlue:Color.White).ToArgb(),
                                    "copy from non-origin odd-sized rectangle through native DIB consumer");
                            }
                        }finally{GlobalUnlock(payload.Legacy);}
                        if(radius==0)Check(payload.Png==IntPtr.Zero && payload.V5==IntPtr.Zero,"plain crop skips encoders");
                        else{
                            Check(payload.Png!=IntPtr.Zero && payload.V5!=IntPtr.Zero,"transparent formats present");
                            var bytes=new byte[(int)GlobalSize(payload.Png).ToUInt32()];
                            IntPtr data=GlobalLock(payload.Png);
                            try{Marshal.Copy(data,bytes,0,bytes.Length);}finally{GlobalUnlock(payload.Png);}
                            using(var stream=new MemoryStream(bytes))using(var png=new Bitmap(stream))
                                Check(png.GetPixel(0,0).A==0 && png.GetPixel(13,13).ToArgb()==Color.Gold.ToArgb(),"transparent clipboard PNG round trip");
                        }
                    }
                }
            }
        }
        [STAThread]
        static int Main()
        {
            Win.Init();
            Geometry();
            Drawing();
            MarkStyles();
            VisualTargets();
            Frames();
            LongPreview();
            Scrolling();
            Translation();
            ClipboardPayload();
            Check(ShotStartup.PrepareCore(),"first capture methods resolved and prepared");
            Console.WriteLine("Capture checks={0} failures={1}",checks,failed);
            return failed==0?0:1;
        }
    }
}
