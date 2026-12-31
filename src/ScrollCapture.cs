using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Rossi
{
    // Only the border and controls have a window region. Wheel and touchpad
    // input in the selected rectangle go straight to the underlying application.
    internal sealed class ScrollCapture : Form
    {
        [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);
        [DllImport("user32.dll")] static extern bool SetWindowDisplayAffinity(IntPtr hwnd,uint affinity);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hwnd,out uint pid);
        [DllImport("user32.dll")] static extern bool PostMessage(IntPtr hwnd,int message,IntPtr wp,IntPtr lp);
        readonly Rectangle source,band,bar,undo,done,back,autoButton;
        readonly Point center;
        readonly Timer sample=new Timer{Interval=20};
        readonly bool dark;
        readonly float zoom;
        ScrollStrip strip;
        ShotFrame sampleFrame;
        ScrollChange state;
        bool busy;
        internal IntPtr Target {get;private set;}
        internal bool Automatic {get;private set;}
        int lastSample,lastWheel,wheelHeight;
        uint windowThread,windowProcess;
        const string FocusHint="焦点已切换，点自动继续";
        string paused;
        internal Bitmap Result;
        internal string Error;
        int Px(int n){return Math.Max(1,(int)Math.Round(n*zoom));}
        internal ScrollCapture(Rectangle screen,Rectangle crop,float dpi,bool black)
        {
            Text="洛茜 · 长截图";
            TopMost=true;FormBorderStyle=FormBorderStyle.None;ShowInTaskbar=false;
            StartPosition=FormStartPosition.Manual;AutoScaleMode=AutoScaleMode.None;
            DoubleBuffered=true;
            dark=black;
            source=crop;
            center=new Point(source.X+source.Width/2,source.Y+source.Height/2);
            zoom=Math.Min(dpi,(screen.Width-20f)/524);
            int gap=Px(9),w=Px(524),h=Px(52);
            Rectangle dock=ShotGeometry.Dock(source,new Size(w,h),screen,gap);
            if(dock.IntersectsWith(source)){
                if(screen.Right-source.Right>=w+gap*2)dock.X=source.Right+gap;
                else if(source.Left-screen.Left>=w+gap*2)dock.X=source.Left-gap-w;
            }
            var area=Rectangle.Intersect(screen,Rectangle.Union(dock,Rectangle.Inflate(source,3,3)));
            Bounds=area;
            band=source;band.Offset(-area.X,-area.Y);
            bar=dock;bar.Offset(-area.X,-area.Y);
            autoButton=new Rectangle(bar.Left+Px(232),bar.Top+Px(8),Px(69),Px(36));
            undo=new Rectangle(bar.Left+Px(303),bar.Top+Px(8),Px(64),Px(36));
            back=new Rectangle(bar.Left+Px(369),bar.Top+Px(8),Px(62),Px(36));
            done=new Rectangle(bar.Left+Px(434),bar.Top+Px(8),Px(82),Px(36));
            var region=new Region(Rectangle.Inflate(band,3,3));
            region.Exclude(band);
            using(var path=Glass.Rounded(bar,Px(16)))region.Union(path);
            Region=region;
            sample.Tick+=Tick;
        }
        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            if(bar.IntersectsWith(band) && !SetWindowDisplayAffinity(Handle,0x11)){
                Error="选区外请留出一行工具栏的空间";
                DialogResult=DialogResult.Retry;return;
            }
            Win.DwmFlush();
            Target=Win.WindowFromPoint(center);
            if(Target!=IntPtr.Zero)windowThread=GetWindowThreadProcessId(Target,out windowProcess);
            Sample();
            if(strip!=null)sample.Start();
        }
        bool SameTarget()
        {
            uint pid;
            return Target!=IntPtr.Zero && Target!=Handle && windowThread!=0 &&
                Win.WindowFromPoint(center)==Target && GetWindowThreadProcessId(Target,out pid)==windowThread && pid==windowProcess;
        }
        void Pause(string reason)
        {
            Automatic=false;paused=reason;Invalidate(bar);
        }
        void ToggleScroll()
        {
            if(Automatic){Pause("自动滚动已暂停");return;}
            if(strip==null || state==ScrollChange.Limit)return;
            if(!SameTarget()){Pause("窗口已变化，请手动滚动");return;}
            Automatic=true;paused=null;wheelHeight=0;
            lastWheel=Environment.TickCount;Invalidate(bar);
        }
        // Opt-in only. Post a single wheel step to the original control under
        // the crop center. Never move the pointer or inject system input.
        // Require visible progress in the stitched image before another step.
        void Advance()
        {
            if(!Automatic || busy || strip==null || IsDisposed)return;
            if(state==ScrollChange.Limit || state==ScrollChange.Lost){Pause(null);return;}
            int elapsed=unchecked(Environment.TickCount-lastWheel);
            if(elapsed<240)return;
            if(strip.Height==wheelHeight){
                if(elapsed>=860)Pause("页面未移动，已暂停");
                return;
            }
            if(!ContainsFocus){Pause(FocusHint);return;}
            if(!SameTarget()){Pause("窗口已变化，请手动滚动");return;}
            if(ModifierKeys!=Keys.None){Pause("组合键按下，已暂停");return;}
            int coordinates=(center.X&65535)|((center.Y&65535)<<16);
            if(!PostMessage(Target,0x020a,(IntPtr)(-120<<16),(IntPtr)coordinates)){
                Pause("请在选区内手动滚动");return;
            }
            wheelHeight=strip.Height;lastWheel=Environment.TickCount;
        }
        protected override void OnDeactivate(EventArgs e)
        {
            if(Automatic)Pause(FocusHint);
            base.OnDeactivate(e);
        }
        void Tick(object sender,EventArgs args)
        {
            if(GetAsyncKeyState((int)Keys.Escape)<0 || GetAsyncKeyState((int)Keys.RButton)<0){
                DialogResult=DialogResult.Cancel;return;
            }
            if(GetAsyncKeyState((int)Keys.Enter)<0){Finish();return;}
            if(state!=ScrollChange.Limit && unchecked(Environment.TickCount-lastSample)>=85)Sample();
            Advance();
        }
        void Sample()
        {
            if(busy || IsDisposed)return;
            busy=true;
            lastSample=Environment.TickCount;
            try{
                if(sampleFrame==null)sampleFrame=new ShotFrame(source.Size);
                sampleFrame.Refresh(source.Location);
                if(strip==null)strip=new ScrollStrip(sampleFrame.Image);
                else{
                    var change=strip.Append(sampleFrame.Image);
                    if(change==state && change!=ScrollChange.Added)return;
                    if(change==ScrollChange.Same && state!=ScrollChange.Lost && state!=ScrollChange.Paused)return;
                    state=change;
                    // An in-flight scroll or an occluding window can change
                    // the pixels after deactivation. Keep the reason visible
                    // until the user explicitly resumes.
                    if(paused!=FocusHint)paused=null;
                }
                Invalidate(bar);
            }
            catch(Exception ex){
                Single.Log(ex);sample.Stop();
                Error="无法读取滚动区域，请重新框选";
                DialogResult=DialogResult.Retry;
            }
            finally{busy=false;}
        }
        void Undo()
        {
            if(Automatic)Pause(null);
            if(strip==null || strip.Count<2)return;
            strip.Undo();state=ScrollChange.Paused;paused=null;
            Invalidate(bar);
        }
        void Finish()
        {
            if(strip==null || busy)return;
            Automatic=false;
            sample.Stop();
            if(state!=ScrollChange.Limit)Sample();
            if(Error!=null)return;
            if(sampleFrame!=null){sampleFrame.Dispose();sampleFrame=null;}
            try{Result=strip.Render();DialogResult=DialogResult.OK;}
            catch(Exception ex){Single.Log(ex);Error="长图过大，请分段截图";DialogResult=DialogResult.Retry;}
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g=e.Graphics;g.Clear(ShotUi.Coral);
            g.SmoothingMode=SmoothingMode.AntiAlias;
            g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            Glass.Pill(g,dark?ShotUi.Night:Color.White,bar.Left,bar.Top,bar.Width,bar.Height,Px(16));
            var main=Ink.Text(dark);
            ShotUi.Icon(g,ShotCommand.Scroll,bar.X+Px(23),bar.Y+Px(26),zoom,Ink.Signal(dark));
            string tip=state==ScrollChange.Lost?"重叠不够，往回滚一点":state==ScrollChange.Limit?"已达到拼接上限":
                Automatic?"自动滚动中  ·  空格暂停":paused??(state==ScrollChange.Paused?"已撤销，滚动后继续":"在选区内向下滚动");
            ShotUi.Text(g,tip,new Rectangle(bar.Left+Px(38),bar.Top+Px(3),Px(196),Px(23)),main,13*zoom,true);
            ShotUi.Text(g,source.Width+" × "+(strip==null?source.Height:strip.Height)+" px  ·  "+(strip==null?1:strip.Count)+" 段",
                new Rectangle(bar.Left+Px(38),bar.Top+Px(26),Px(196),Px(21)),Ink.Sub(dark),11.6f*zoom);
            Glass.Pill(g,Ink.Alpha(Ink.Signal(dark),.12f),autoButton.X,autoButton.Y,autoButton.Width,autoButton.Height,Px(13));
            ShotUi.Text(g,Automatic?"暂停":"自动",autoButton,Ink.Signal(dark),13*zoom,true);
            ShotUi.Text(g,"撤销",undo,strip!=null && strip.Count>1?main:Ink.Alpha(main,.4f),13*zoom);
            ShotUi.Text(g,"返回",back,main,13*zoom);
            Glass.Pill(g,Ink.Signal(false),done.X,done.Y,done.Width,done.Height,Px(13));
            ShotUi.Text(g,"完成 ↵",done,Color.White,13*zoom,true);
        }
        protected override bool ProcessCmdKey(ref Message msg,Keys keys)
        {
            if(keys==Keys.Escape){DialogResult=DialogResult.Cancel;return true;}
            if(keys==Keys.Enter){Finish();return true;}
            if(keys==Keys.Space){ToggleScroll();return true;}
            if(keys==(Keys.Control|Keys.Z)){Undo();return true;}
            return base.ProcessCmdKey(ref msg,keys);
        }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            if(e.Button==MouseButtons.Right){DialogResult=DialogResult.Cancel;return;}
            if(e.Button!=MouseButtons.Left)return;
            if(autoButton.Contains(e.Location))ToggleScroll();
            else if(done.Contains(e.Location))Finish();
            else if(undo.Contains(e.Location))Undo();
            else if(back.Contains(e.Location))DialogResult=DialogResult.Retry;
        }
        protected override void Dispose(bool disposing)
        {
            if(disposing){
                sample.Dispose();
                if(strip!=null)strip.Dispose();
                if(sampleFrame!=null)sampleFrame.Dispose();
            }
            base.Dispose(disposing);
        }
    }

    internal sealed partial class ShotEditor
    {
        ScrollCapture scroll;
        void BeginScroll()
        {
            var source=Document.Area;
            if(source.Width<60 || source.Height<90 || (long)source.Width*source.Height>20000000){
                Tell("请框选至少 60 × 90 px 的单屏滚动区域");return;
            }
            var area=MonitorAt(source.Location);
            if(!area.Contains(source)){Tell("长截图请在一块屏幕内框选");return;}
            area.Offset(desktop.Bounds.Location);
            source.Offset(desktop.Bounds.Location);
            Hide();frame.DropPreview();
            try{
                using(scroll=new ScrollCapture(area,source,zoom,prefs.Dark)){
                    var result=scroll.ShowDialog();
                    if(IsDisposed){if(scroll.Result!=null)scroll.Result.Dispose();return;}
                    if(result==DialogResult.Cancel){Close();return;}
                    if(result==DialogResult.OK && scroll.Result!=null){
                        longImage=scroll.Result;
                        Document=new ShotDocument(longImage){Radius=Document.Radius};
                        frame.Dispose();frame=null;
                        FitView(MonitorAt(DocumentOrigin(source)));
                        tool=ShotTool.Select;
                        Selected();
                        Tell("长图已拼好  ·  滚轮缩放，拖动预览");
                    }else if(scroll.Error!=null)Tell(scroll.Error);
                }
            }catch(Exception ex){Single.Log(ex);if(!IsDisposed)Tell("长截图失败，已保留原选区");}
            finally{
                scroll=null;
                if(!IsDisposed){Show();Activate();Invalidate();}
            }
        }
        Point DocumentOrigin(Rectangle screen)
        {
            return new Point(screen.Left-desktop.Bounds.Left,screen.Top-desktop.Bounds.Top);
        }
        internal void CancelCapture()
        {
            if(scroll!=null && !scroll.IsDisposed)scroll.DialogResult=DialogResult.Cancel;
            if(!IsDisposed)Close();
        }
    }
}
