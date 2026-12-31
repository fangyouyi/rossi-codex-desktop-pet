using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace Rossi
{
    internal sealed class ReadPane : Panel
    {
        internal readonly TextBox Box;
        readonly bool dark;
        readonly float zoom;
        readonly Rectangle[] buttons=new Rectangle[5];
        int hot=-1,down=-1;
        bool moving,folded;
        Point offset;
        readonly int full;
        string status="正在本机识别…";
        internal event Action<int> Action;
        internal event Action Cancel;
        internal event Action<bool> Selection;
        internal string Selected {get{return Box.SelectedText;}}
        internal string Value {get{return Box.Text;}}
        internal string Choice {get{return Box.SelectionLength>0?Selected:Value;}}
        int Px(float n){return (int)Math.Round(n*zoom);}
        internal ReadPane(Rectangle area,Rectangle monitor,float scale,bool ink)
        {
            dark=ink;DoubleBuffered=true;
            zoom=Math.Min(scale,Math.Min(monitor.Width/405f,monitor.Height/194f));
            float side=Math.Max(monitor.Right-area.Right,area.Left-monitor.Left)/404f;
            float vertical=Math.Max(monitor.Bottom-area.Bottom,area.Top-monitor.Top)/194f;
            // Prefer a full-height side pane. On small or heavily scaled
            // displays use the best free band before falling back to overlap.
            if(side>=Math.Max(.86f,zoom*.68f))zoom=Math.Min(zoom,side);
            else if(Math.Max(side,vertical)>=.86f)zoom=Math.Min(zoom,Math.Max(side,vertical));
            BackColor=dark?ShotUi.Night:Color.FromArgb(251,250,248);
            ForeColor=Ink.Text(dark);
            int w=Px(376),gap=Px(13);
            int h=Math.Min(monitor.Height-2*gap,Px(296));
            int x=area.Right+gap,y=area.Top;
            if(x+w>monitor.Right-gap){
                if(area.Left-w-gap>=monitor.Left)x=area.Left-w-gap;
                else{
                    x=area.Right-w;
                    int below=monitor.Bottom-area.Bottom-2*gap;
                    int above=area.Top-monitor.Top-2*gap;
                    if(Math.Max(below,above)>=Px(165)){
                        h=Math.Min(h,Math.Max(below,above));
                        y=below>=above?area.Bottom+gap:area.Top-h-gap;
                    }else{x=monitor.Right-w-gap;y=monitor.Top+gap;}
                }
            }
            x=ShotGeometry.Fit(x,monitor.Left+gap,monitor.Right-w-gap);
            y=ShotGeometry.Fit(y,monitor.Top+gap,monitor.Bottom-h-gap);
            Bounds=new Rectangle(x,y,w,h);full=h;
            Box=new TextBox{Multiline=true,AcceptsReturn=true,WordWrap=true,ScrollBars=ScrollBars.Vertical,
                BorderStyle=BorderStyle.None,HideSelection=false,BackColor=BackColor,ForeColor=ForeColor,
                Font=new Font("Microsoft YaHei UI",15*zoom,GraphicsUnit.Pixel),
                Bounds=new Rectangle(Px(16),Px(53),w-Px(26),h-Px(113)),ReadOnly=true,
                MaxLength=2000000};
            Box.MouseUp+=(s,e)=>{if(e.Button==MouseButtons.Right && Cancel!=null){Cancel();return;}SelectionUpdated();};
            Box.KeyUp+=(s,e)=>SelectionUpdated();
            Box.MouseMove+=(s,e)=>{if(e.Button==MouseButtons.Left)SelectionUpdated();};
            Box.TextChanged+=(s,e)=>{if(Selection!=null)Selection(true);};
            Controls.Add(Box);
            buttons[0]=new Rectangle(w-Px(42),Px(6),Px(34),Px(34));
            buttons[1]=new Rectangle(w-Px(77),Px(6),Px(34),Px(34));
            buttons[2]=new Rectangle(Px(13),h-Px(46),Px(94),Px(34));
            buttons[3]=new Rectangle(Px(114),h-Px(46),Px(111),Px(34));
            buttons[4]=new Rectangle(Px(232),h-Px(46),Px(131),Px(34));
            Shape();
        }
        void SelectionUpdated(){if(Selection!=null)Selection(false);}
        internal void UpdateCaption(){if(!folded)Invalidate(buttons[4]);}
        void Shape()
        {
            var old=Region;
            using(var path=Glass.Rounded(ClientRectangle,Px(16)))Region=new Region(path);
            if(old!=null)old.Dispose();
        }
        internal void Set(string text,string label)
        {
            status=label;
            Box.Text=text;Box.ReadOnly=false;Box.Select(0,0);Box.Focus();
            Invalidate();
        }
        internal void Status(string label){status=label;Invalidate(new Rectangle(0,0,Width,Px(45)));}
        protected override void OnPaint(PaintEventArgs e)
        {
            var g=e.Graphics;
            g.SmoothingMode=SmoothingMode.AntiAlias;
            g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            var main=ForeColor;
            ShotUi.GlassBox(g,ClientRectangle,Px(16),dark);
            ShotUi.Icon(g,ShotCommand.Read,Px(25),Px(23),zoom,Ink.Signal(dark));
            ShotUi.Text(g,"识字",new Rectangle(Px(37),Px(3),Px(40),Px(39)),main,15*zoom,true);
            ShotUi.Text(g,status,new Rectangle(Px(76),Px(3),Px(214),Px(40)),Ink.Sub(dark),12*zoom);
            for(int i=0;i<buttons.Length;i++){
                if(i>=2 && folded)continue;
                var r=buttons[i];
                if(hot==i || i>=2)Glass.Pill(g,i==4?(hot==i?Ink.Signal(false):Color.FromArgb(217,66,57)):
                    Ink.Alpha(main,hot==i?.14f:.065f),r.X,r.Y,r.Width,r.Height,Px(12));
                if(i<2)Ink.Icon(g,i==0?"close":folded?"plus":"minus",r.X+r.Width/2,r.Y+r.Height/2,main,zoom*19);
                else ShotUi.Text(g,i==2?"AI 翻译":i==3?"合并行复制":Box.SelectionLength>0?"复制所选":"复制全部",
                    r,i==4?Color.White:main,13*zoom,i==4);
            }
            if(!folded)Ink.Line(g,Ink.Alpha(main,.12f),1,Px(14),Px(43),Width-Px(14),Px(43));
        }
        int Hit(Point p)
        {
            for(int i=0;i<buttons.Length;i++)if(buttons[i].Contains(p))return i;
            return -1;
        }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if(e.Button!=MouseButtons.Left)return;
            down=Hit(e.Location);offset=e.Location;moving=down<0 && e.Y<Px(46);
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            if(moving && Parent!=null){
                Left=ShotGeometry.Fit(Left+e.X-offset.X,0,Parent.Width-Width);
                Top=ShotGeometry.Fit(Top+e.Y-offset.Y,0,Parent.Height-Height);
                return;
            }
            int item=Hit(e.Location);
            Cursor=item>=0?Cursors.Hand:e.Y<Px(46)?Cursors.SizeAll:Cursors.Default;
            if(hot!=item){hot=item;Invalidate();}
        }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            moving=false;
            if(e.Button==MouseButtons.Right && Cancel!=null){Cancel();return;}
            if(e.Button!=MouseButtons.Left || down<0 || down!=Hit(e.Location))return;
            int id=down;down=-1;
            if(id==1){
                folded=!folded;Box.Visible=!folded;
                Height=folded?Px(46):full;
                if(Parent!=null)Top=Math.Min(Top,Parent.Height-Height);
                Shape();Invalidate();
            }else if(Action!=null)Action(id);
        }
        protected override void Dispose(bool disposing)
        {
            var font=disposing && Box!=null && !Box.IsDisposed?Box.Font:null;
            base.Dispose(disposing);
            if(font!=null)font.Dispose();
        }
    }

    internal sealed partial class ShotEditor
    {
        internal ReadPane Reader {get;private set;}
        internal event Action<string> Translate;
        ReadPage page;
        CancellationTokenSource task;
        bool selectingText,linked;
        int caret,queuedCopy,rangeStart,rangeEnd;
        bool reading {get{return Reader!=null;}}
        internal void ReadText(bool quick)
        {
            BeginRead();
            if(quick && reading)ReadAction(4);
        }
        async void BeginRead()
        {
            if(reading)return;
            SetTool(ShotTool.Select);
            var watch=Stopwatch.StartNew();
            var pane=new ReadPane(View,MonitorAt(pointer),zoom,prefs.Dark);
            Reader=pane;page=null;
            pane.Action+=ReadAction;pane.Cancel+=Close;pane.Selection+=SyncText;
            Controls.Add(pane);pane.BringToFront();
            var current=task=new CancellationTokenSource();
            Invalidate();
            try{
                var progress=new Progress<string>(info=>{
                    if(task==current && !IsDisposed && queuedCopy==0 && pane.Box.ReadOnly)pane.Status(info);
                });
                var result=await ReaderService.Read(Document.Render(),current.Token,progress);
                if(current!=task || IsDisposed)return;
                page=result;
                var status=result.Lines.Count==0?"未发现文字，请调整选区":
                    (result.SystemReader?"系统语言":result.Lines[0].Vertical?"本机  竖排文字":"本机  中 · 英 · 日")+
                    "   "+watch.ElapsedMilliseconds+" ms";
                pane.Set(result.Text,status);
                SyncText(true);
                Invalidate();
                int action=queuedCopy;queuedCopy=0;
                if(action>0 && result.Lines.Count>0)ReadAction(action);
            }
            catch(OperationCanceledException){}
            catch(Exception ex){
                Single.Log(ex);
                if(task==current && !IsDisposed)pane.Set("","识别不可用，请重选较小区域");
            }
        }
        void StopReading()
        {
            if(task!=null){task.Cancel();task.Dispose();task=null;}
            page=null;linked=selectingText=false;queuedCopy=rangeStart=rangeEnd=0;
            if(Reader!=null){
                var pane=Reader;Reader=null;
                Controls.Remove(pane);pane.Dispose();
            }
        }
        internal static string JoinLines(string text)
        {
            var result=new StringBuilder();
            foreach(string line in text.Split(new[]{'\r','\n'},StringSplitOptions.RemoveEmptyEntries)){
                string s=line.Trim();
                if(s.Length==0)continue;
                if(result.Length>0){
                    char last=result[result.Length-1];
                    if(last<128 && s[0]<128 && char.IsLetterOrDigit(s[0]) && last!='-')result.Append(' ');
                }
                result.Append(s);
            }
            return result.ToString();
        }
        void ReadAction(int action)
        {
            if(action==0){
                StopReading();
                if(longImage!=null){Bar.SizeBadge=SizeBox(View);Bar.TrackCrop(View);}
                Focus();Invalidate();return;
            }
            if(Reader.Box.ReadOnly && (action==3 || action==4)){
                queuedCopy=action;
                Reader.Status(action==3?"识别后合并复制  ·  Esc 取消":"识别后自动复制  ·  Esc 取消");
                return;
            }
            string text=Reader.Choice;
            if(string.IsNullOrWhiteSpace(text)){Tell("还没有可用的文字");return;}
            if(action==2){if(Translate!=null)Translate(text);return;}
            if(clipboard.CopyText(action==3?JoinLines(text):text))Close();
            else Tell("剪贴板忙，请重试");
        }
        bool TextKey(ref Message msg,Keys keys)
        {
            if(keys==(Keys.Control|Keys.C)){ReadAction(4);return true;}
            if(keys==(Keys.Control|Keys.Shift|Keys.C)){ReadAction(3);return true;}
            if(keys==(Keys.Control|Keys.A)){Reader.Box.SelectAll();SyncText(false);return true;}
            return base.ProcessCmdKey(ref msg,keys);
        }
        Point ReadPoint(Point at)
        {
            Point q=SourceAt(at);
            q.Offset(-Document.Area.X,-Document.Area.Y);
            return q;
        }
        // Repaint only the text that enters or leaves the selection. Moving
        // the mouse inside one glyph must not redraw a full desktop frame.
        void DirtyText(int a,int b)
        {
            if(a==b || !linked)return;
            int first=Math.Min(a,b),last=Math.Max(a,b);
            var view=View;
            Rectangle dirty=Rectangle.Empty;
            foreach(var line in page.Lines){
                if(line.Start>=last)break;
                int start=Math.Max(0,first-line.Start),end=Math.Min(line.Text.Length,last-line.Start);
                if(start>=end)continue;
                var highlight=line.Highlight(start,end);
                var r=Rectangle.FromLTRB(view.X+(int)(highlight.Left*viewScale)-2,
                    view.Y+(int)(highlight.Top*viewScale)-2,
                    view.X+(int)Math.Ceiling(highlight.Right*viewScale)+2,
                    view.Y+(int)Math.Ceiling(highlight.Bottom*viewScale)+2);
                dirty=dirty.IsEmpty?r:Rectangle.Union(dirty,r);
            }
            if(!dirty.IsEmpty)Invalidate(dirty);
        }
        void SyncText(bool edited)
        {
            if(Reader==null || Reader.IsDisposed)return;
            if(edited){
                bool match=page!=null && Reader.Value==page.Text;
                if(linked!=match){linked=match;Invalidate(View);}
            }
            int from=Reader.Box.SelectionStart,to=from+Reader.Box.SelectionLength;
            if((from==to)!=(rangeStart==rangeEnd))Reader.UpdateCaption();
            DirtyText(rangeStart,from);DirtyText(rangeEnd,to);
            rangeStart=from;rangeEnd=to;
        }
        void SelectText(int start,int end)
        {
            if(rangeStart==start && rangeEnd==end)return;
            Reader.Box.Select(start,end-start);
            Reader.Box.ScrollToCaret();
            SyncText(false);
        }
        void StartTextSelection(Point at)
        {
            if(page==null || !View.Contains(at))return;
            if(!linked){Tell("文字已修改，请在文本框中选择");return;}
            var q=ReadPoint(at);
            var line=page.Nearest(q);
            if(line==null)return;
            caret=page.Caret(q);
            selectingText=true;Capture=true;
            SelectText(line.Start,line.Start+line.Text.Length);
        }
        void MoveTextSelection(Point at)
        {
            Cursor=View.Contains(at)?Cursors.IBeam:Cursors.Default;
            if(!selectingText || page==null || Math.Abs(at.X-anchor.X)+Math.Abs(at.Y-anchor.Y)<3)return;
            int next=page.Caret(ReadPoint(at));
            SelectText(Math.Min(caret,next),Math.Max(caret,next));
        }
        void EndTextSelection()
        {
            if(!selectingText)return;
            selectingText=false;Capture=false;
            Reader.Box.Focus();SyncText(false);
        }
        void DrawTextSelection(Graphics g)
        {
            if(!linked || !reading)return;
            var view=View;
            var clip=g.VisibleClipBounds;
            using(var highlight=new SolidBrush(Color.FromArgb(90,ShotUi.Coral))){
                foreach(var line in page.Lines){
                    var b=line.Bounds;
                    float y=view.Y+b.Y*viewScale,h=b.Height*viewScale;
                    if(y>clip.Bottom+2 || y+h<clip.Top-2)continue;
                    float left=view.X+b.X*viewScale;
                    var accent=Color.FromArgb(166,ShotUi.Coral);
                    if(line.Vertical)Ink.Line(g,accent,1.3f,left,y,left,y+h);
                    else Ink.Line(g,accent,1.3f,left,y+h,view.X+b.Right*viewScale,y+h);
                    int a=Math.Max(0,rangeStart-line.Start),z=Math.Min(line.Text.Length,rangeEnd-line.Start);
                    if(a<z){
                        var box=line.Highlight(a,z);
                        g.FillRectangle(highlight,view.X+box.X*viewScale,view.Y+box.Y*viewScale,
                            box.Width*viewScale,box.Height*viewScale);
                    }
                }
            }
        }
    }
}
