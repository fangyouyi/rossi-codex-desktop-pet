using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.IO;
using System.Windows.Forms;

namespace Rossi
{
    // Optional documentation fixture. The editor renders a synthetic window
    // outside the desktop. No global input, screen readback or output actions.
    internal static class CaptureDemo
    {
        static readonly Rectangle Window=new Rectangle(86,70,1040,488);
        static readonly Rectangle Card=new Rectangle(132,106,948,412);
        static readonly Rectangle Action=new Rectangle(196,397,181,60);
        static void TextAt(Graphics g,string text,int x,int y,int height,Color color,bool bold=false)
        {
            using(var font=new Font("Microsoft YaHei UI",height,bold?FontStyle.Bold:FontStyle.Regular,GraphicsUnit.Pixel))
            using(var brush=new SolidBrush(color))g.DrawString(text,font,brush,x,y);
        }
        static Bitmap Postcard()
        {
            var page=new Bitmap(1250,760);
            using(var g=Graphics.FromImage(page))
            using(var bg=new LinearGradientBrush(new Rectangle(0,0,page.Width,page.Height),
                Color.FromArgb(192,213,222),Color.FromArgb(245,197,158),28f)){
                g.SmoothingMode=SmoothingMode.AntiAlias;
                g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
                g.FillRectangle(bg,0,0,page.Width,page.Height);
                Glass.Pill(g,Color.FromArgb(235,232,228),Window.X,Window.Y,Window.Width,Window.Height,25);
                Glass.Pill(g,Color.White,Card.X,Card.Y,Card.Width,Card.Height,19);
                var green=Color.FromArgb(30,70,69);
                var muted=Color.FromArgb(75,92,91);
                var accent=Color.FromArgb(221,73,57);
                TextAt(g,"KYOTO   /   01",193,152,20,accent,true);
                TextAt(g,"鸭川的清晨",188,193,47,green,true);
                TextAt(g,"沿河向北走，六点在桥头见。",192,286,24,muted);
                TextAt(g,"朝の京都、鴨川をゆっくり歩く。",192,328,20,muted);
                Glass.Pill(g,accent,Action.X,Action.Y,Action.Width,Action.Height,13);
                ShotUi.Text(g,"查看路线",Action,Color.White,22,true);
                Glass.Pill(g,Color.FromArgb(251,232,209),666,156,353,310,23);
                Glass.Dot(g,Color.FromArgb(237,110,75),875,246,58);
                using(var far=new SolidBrush(Color.FromArgb(115,151,140)))
                using(var near=new SolidBrush(green)){
                    g.FillPolygon(far,new[]{new Point(690,414),new Point(800,267),new Point(943,414)});
                    g.FillPolygon(near,new[]{new Point(743,414),new Point(824,326),new Point(857,365),
                        new Point(921,280),new Point(994,414)});
                }
                for(int j=0;j<3;j++)
                    Ink.Line(g,green,3,731+44*j,424+9*j,953-40*j,424+9*j);
            }
            return page;
        }
        internal static readonly Rectangle Files=new Rectangle(131,189,950,312);
        internal static Rectangle FileRow(int i){return new Rectangle(Files.X,Files.Y+52*i,Files.Width,52);}
        static Bitmap Folder(Image portrait)
        {
            var page=new Bitmap(1250,760);
            var dark=Color.FromArgb(52,48,47);
            var subtle=Color.FromArgb(114,105,102);
            using(var g=Graphics.FromImage(page))
            using(var bg=new LinearGradientBrush(new Rectangle(Point.Empty,page.Size),
                Color.FromArgb(190,210,216),Color.FromArgb(247,203,161),28f)){
                g.SmoothingMode=SmoothingMode.AntiAlias;
                g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
                g.FillRectangle(bg,0,0,page.Width,page.Height);
                for(int i=0;i<5;i++){
                    var r=Rectangle.Inflate(Window,2*i,2*i);
                    Glass.Pill(g,Color.FromArgb(8,74,55,39),r.X,r.Y+5,r.Width,r.Height,24+2*i);
                }
                Glass.Pill(g,Color.FromArgb(247,245,241),Window.X,Window.Y,Window.Width,Window.Height,24);
                g.DrawImage(portrait,new Rectangle(127,91,52,52),0,0,portrait.Width,portrait.Height,GraphicsUnit.Pixel);
                TextAt(g,"旅行手记",188,96,28,dark,true);
                TextAt(g,"/    京都",322,102,22,subtle);
                TextAt(g,"6 个文件",981,104,17,subtle);
                TextAt(g,"文件名",155,156,16,subtle,true);
                TextAt(g,"修改日期",683,156,16,subtle,true);
                TextAt(g,"大小",930,156,16,subtle,true);
                string[] name={"行程清单","鸭川的清晨","散步地图","宇治的午后","旅行开销","回程车票"};
                string[] type={"TXT","PNG","PDF","JPG","CSV","PDF"};
                string[] size={"4 KB","2.4 MB","860 KB","3.1 MB","16 KB","192 KB"};
                var colors=new[]{Color.FromArgb(76,102,147),Color.FromArgb(45,122,114),
                    Color.FromArgb(187,78,58),Color.FromArgb(45,122,114),Color.FromArgb(103,88,142),Color.FromArgb(187,78,58)};
                g.FillRectangle(Brushes.White,Files);
                for(int i=0;i<6;i++){
                    var r=FileRow(i);
                    if(i>0)Ink.Line(g,Color.FromArgb(226,225,221),1,r.Left,r.Y,r.Right-1,r.Y);
                    var tag=new Rectangle(r.Left+24,r.Top+13,46,26);
                    Glass.Pill(g,Color.FromArgb(30,colors[i]),tag.X,tag.Y,tag.Width,tag.Height,6);
                    ShotUi.Text(g,type[i],tag,colors[i],14,true);
                    TextAt(g,name[i],218,r.Y+12,19,dark);
                    TextAt(g,"10 月 "+(12+i)+" 日",683,r.Y+13,17,subtle);
                    TextAt(g,size[i],930,r.Y+13,17,subtle);
                }
            }
            return page;
        }
        [STAThread]
        static void Main(string[] args)
        {
            bool rows=args.Length==2 && args[1]=="rows";
            if((!rows && args.Length!=1) || Directory.Exists(args[0]))throw new ArgumentException("Choose a new frames directory");
            Win.Init();Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
            using(var painter=new Painter())
            using(var page=rows?Folder(painter.Portrait):Postcard()){
                var desktop=new ShotDesktop(new Rectangle(SystemInformation.VirtualScreen.Left-1900,0,page.Width,page.Height),includeWindows:false);
                desktop.Windows.Add(Window);
                using(var editor=new ShotEditor(ShotFrame.From(page),desktop,new Prefs{ShotLoupe=false},painter.Portrait)){
                    editor.Show();
                    try{
                        string output=Directory.CreateDirectory(args[0]).FullName;
                        if(rows)editor.RenderRowSelection(output,Window);
                        else editor.RenderWalkthrough(output,Window,Card,Action);
                    }
                    catch(Exception ex){Console.WriteLine(ex.Message+" "+ex.StackTrace);Environment.ExitCode=1;}
                    editor.Close();
                }
            }
        }
    }

    internal sealed partial class ShotEditor
    {
        int frameIndex;
        string frames;
        void DemoFrame(string caption,int count)
        {
            using(var b=new Bitmap(Width,Height+68)){
                DrawToBitmap(b,ClientRectangle);
                using(var g=Graphics.FromImage(b)){
                    g.SmoothingMode=SmoothingMode.AntiAlias;g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
                    g.FillRectangle(Brushes.WhiteSmoke,0,Height,Width,68);
                    ShotUi.Text(g,caption,new Rectangle(0,Height,Width,68),Ink.Text(false),22,true);
                    int x=pointer.X,y=pointer.Y;
                    using(var path=new GraphicsPath())
                    using(var outline=new Pen(Color.White,4){LineJoin=LineJoin.Round}){
                        path.AddPolygon(new[]{new Point(x,y),new Point(x+23,y+18),new Point(x+12,y+18),
                            new Point(x+17,y+29),new Point(x+11,y+32),new Point(x+6,y+21),new Point(x,y+27)});
                        g.DrawPath(outline,path);g.FillPath(Brushes.Black,path);
                    }
                }
                using(var bytes=new MemoryStream()){
                    b.Save(bytes,System.Drawing.Imaging.ImageFormat.Png);
                    byte[] data=bytes.ToArray();
                    for(int i=0;i<count;i++)
                        File.WriteAllBytes(Path.Combine(frames,(frameIndex++).ToString("D4")+".png"),data);
                }
            }
        }
        Rectangle demoGoal;
        int demoTime;
        // Record the real editor at 50 fps, sampling ten milliseconds of
        // its easing curve per frame. Disk speed must not advance a tween.
        void DemoStep()
        {
            if(Document.Area!=demoGoal){demoGoal=Document.Area;demoTime=0;}
            if(!animating)return;
            demoTime+=10;
            started=Stopwatch.GetTimestamp()-demoTime*Stopwatch.Frequency/1000;
            AnimateTarget();
        }
        void DemoTarget(Rectangle target,string caption)
        {
            if(Document.Area!=target)throw new Exception("Incorrect demonstration target "+Document.Area+" vs "+target);
            for(int i=0;i<12 && animating;i++){
                DemoStep();
                DemoFrame(caption,1);
            }
            if(animating || Outline!=target)throw new Exception("Did not settle on "+target);
            DemoFrame(caption,35);
        }
        void DemoMove(Point to,string caption,int steps)
        {
            Point start=pointer;
            steps*=2;
            for(int i=1;i<=steps;i++){
                double t=i/(double)steps;t=t*t*(3-2*t);
                if(animating){lastFrame=Stopwatch.GetTimestamp();started=lastFrame-demoTime*Stopwatch.Frequency/1000;}
                OnMouseMove(new MouseEventArgs(MouseButtons.None,0,start.X+(int)Math.Round((to.X-start.X)*t),
                    start.Y+(int)Math.Round((to.Y-start.Y)*t),0));
                DemoStep();
                DemoFrame(caption,1);
            }
        }
        void DemoPress(bool up)
        {
            var e=new MouseEventArgs(MouseButtons.Left,1,pointer.X,pointer.Y,0);
            if(up)OnMouseUp(e);else OnMouseDown(e);
        }
        void DemoButton(ShotCommand id,string caption)
        {
            var r=id==ShotCommand.Round?Bar.CornerBox:Bar.Buttons.ContainsKey(id)?Bar.Buttons[id]:Bar.Options[id];
            DemoMove(new Point(r.Left+r.Width/2,r.Top+r.Height/2),caption,9);
            DemoPress(false);DemoPress(true);DemoFrame(caption,14);
        }
        internal void RenderRowSelection(string directory,Rectangle window)
        {
            frames=directory;zoom=1.25f;effects=true;
            pointer=new Point(416,215);SetHover(pointer,true);
            string caption="沿着列表移动，红框跟着换行";
            DemoFrame(caption,26);
            DemoMove(new Point(481,420),caption,28);
            DemoTarget(CaptureDemo.FileRow(4),caption);
            BrowseTargets(pointer,120);DemoTarget(CaptureDemo.Files,"滚轮向上，选中整个列表");
            BrowseTargets(pointer,120);DemoTarget(window,"再向上，选中整扇窗口");
            caption="移动鼠标，向下滚两格回到这一行";
            DemoMove(new Point(269,266),caption,16);
            BrowseTargets(pointer,-120);DemoTarget(CaptureDemo.Files,caption);
            BrowseTargets(pointer,-120);DemoTarget(CaptureDemo.FileRow(1),caption);
            BrowseTargets(pointer,-120);
            var name=Document.Area;
            if(!CaptureDemo.FileRow(1).Contains(name) || name.Width<85 || name.Width>124 || name.Height>34 ||
                !name.Contains(pointer))throw new Exception("Expected filename, got "+name);
            DemoTarget(name,"再向下滚一格，只选文件名");
            BrowseTargets(pointer,120,true);DemoTarget(window,"Ctrl + 滚轮向上，直达整窗");
            BrowseTargets(pointer,-120,true);DemoTarget(name,"Ctrl + 滚轮向下，直达细节");
            DemoFrame("按 Ctrl + C 直接复制选中的区域",70);
            Console.WriteLine("Frames {0}, 50 fps, synthetic files only",frameIndex);
        }
        internal void RenderWalkthrough(string directory,Rectangle window,Rectangle card,Rectangle button)
        {
            // Do not count the first JIT compilation as part of the first
            // simulated animation tick.
            var tick=typeof(ShotEditor).GetMethod("AnimateTarget",
                System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic);
            System.Runtime.CompilerServices.RuntimeHelpers.PrepareMethod(tick.MethodHandle);
            frames=directory;zoom=1.25f;effects=false;pointer=new Point(156,380);
            SetHover(pointer,true);
            effects=true;
            string caption="移到插图上，红框跟着切换";
            DemoFrame(caption,20);
            DemoMove(new Point(726,195),caption,18);
            DemoTarget(new Rectangle(666,156,353,310),caption);
            caption="移到按钮上，选框跟着变形";
            DemoMove(new Point(button.X+87,button.Y+31),caption,18);
            ResolveTargets();
            Console.WriteLine("Chain: "+String.Join(" ",targets));
            DemoTarget(button,caption);
            BrowseTargets(pointer,120);DemoTarget(card,"滚轮向上，选中外层卡片");
            BrowseTargets(pointer,120);DemoTarget(window,"再向上，选中整个窗口");
            BrowseTargets(pointer,-120);DemoTarget(card,"滚轮向下，回到卡片");
            DemoPress(false);DemoPress(true);
            zoom=1.25f;Bar.SizeBadge=SizeBox(View);Bar.Place(View,canvas,zoom);
            DemoFrame("单击锁定选区",32);
            caption="点圆角，移到选项上预览";
            DemoButton(ShotCommand.Round,caption);
            DemoButton(ShotCommand.Corner24,caption);
            caption="选序号和颜色，单击放下";
            DemoButton(ShotCommand.Number,caption);DemoButton(ShotCommand.Swatch5,caption);
            DemoMove(new Point(164,304),caption,13);DemoFrame(caption,12);
            DemoPress(false);DemoPress(true);DemoFrame(caption,22);
            caption="从细尾拖向要强调的位置";
            DemoButton(ShotCommand.Arrow,caption);
            DemoMove(new Point(593,329),caption,11);
            DemoPress(false);DemoMove(new Point(409,420),caption,14);DemoPress(true);
            DemoMove(new Point(554,448),"按 Ctrl + C 复制图片",7);
            if(Document.NextNumber!=2 || Document.Radius!=24 ||
                Document.At(new Point(410,420),ShotTool.Arrow,3)==null)throw new Exception("Missing annotation");
            DemoFrame("按 Ctrl + C 复制图片",78);
            Console.WriteLine("Frames {0}, 50 fps, synthetic card only",frameIndex);
        }
    }
}
