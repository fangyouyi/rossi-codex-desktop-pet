using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Rossi
{
    // Keep the source at native resolution. Zooming and opacity only affect
    // this view, never the pixels offered to Save or Copy.
    internal sealed class ShotPin : Form
    {
        readonly Bitmap original;
        readonly int radius;
        readonly bool dark;
        readonly Timer message=new Timer{Interval=1550};
        readonly ShotCommand[] commands={ShotCommand.Pin,ShotCommand.Read,ShotCommand.Copy,ShotCommand.Save,ShotCommand.Close};
        internal event Action<ShotPin,Bitmap,int,bool> ReadOriginal;
        Point shift,down,position;
        bool held,panning,tools,saving,moved;
        PinActions actions;
        int hot=-1,press=-1;
        float dpi;
        string hint;
        internal float Factor {get;private set;}
        int Px(int n){return (int)Math.Round(n*dpi);}
        protected override bool ShowWithoutActivation {get{return true;}}
        protected override CreateParams CreateParams{
            get{var p=base.CreateParams;p.ExStyle|=Win.WS_EX_TOOLWINDOW;return p;}
        }
        internal ShotPin(Bitmap image,Point at,int corner,bool ink)
        {
            original=image;radius=corner;dark=ink;
            Text="洛茜 · 贴图";TopMost=true;ShowInTaskbar=false;
            FormBorderStyle=FormBorderStyle.None;StartPosition=FormStartPosition.Manual;
            AutoScaleMode=AutoScaleMode.None;DoubleBuffered=true;
            Location=at;
            dpi=Win.Dpi(Handle);
            var area=Screen.FromPoint(at).WorkingArea;
            Factor=FitScale(area);
            Arrange(area,at);
            message.Tick+=(s,e)=>{message.Stop();hint=null;Invalidate();};
        }
        float FitScale(Rectangle area)
        {
            return Math.Min(1,Math.Min((area.Width-30f)/original.Width,(area.Height-30f)/original.Height));
        }
        int ScaledWidth {get{return Math.Max(1,(int)Math.Round(original.Width*Factor));}}
        int ScaledHeight {get{return Math.Max(1,(int)Math.Round(original.Height*Factor));}}
        void ClampPan()
        {
            shift.X=ShotGeometry.Fit(shift.X,Math.Min(0,Width-ScaledWidth),0);
            shift.Y=ShotGeometry.Fit(shift.Y,Math.Min(0,Height-ScaledHeight),0);
        }
        void Arrange(Rectangle area,Point at)
        {
            var size=new Size(Math.Max(1,Math.Min(area.Width-10,ScaledWidth)),Math.Max(1,Math.Min(area.Height-10,ScaledHeight)));
            Bounds=ShotGeometry.Move(new Rectangle(at,size),0,0,area);
            ClampPan();
            var old=Region;
            int corner=radius>0 && Width==ScaledWidth && Height==ScaledHeight?(int)(radius*Factor):0;
            if(corner>0 && Width>2 && Height>2)
                using(var path=Glass.Rounded(ClientRectangle,corner))Region=new Region(path);
            else Region=null;
            if(old!=null)old.Dispose();
            Invalidate();
        }
        internal void Recover()
        {
            CloseActions();
            var area=Screen.FromRectangle(Bounds).WorkingArea;
            Factor=Math.Min(Factor,FitScale(area));Arrange(area,Location);
        }
        internal void Zoom(Point at,float multiplier)
        {
            CloseActions();
            var focus=PointToScreen(at);
            var screen=Screen.FromPoint(focus).WorkingArea;
            float before=Factor;
            Factor=Math.Max(Math.Min(FitScale(screen),.1f),Math.Min(Math.Min(8,30000f/original.Width),Factor*multiplier));
            float change=Factor/before;
            int x=(int)Math.Round((at.X-shift.X)*change),y=(int)Math.Round((at.Y-shift.Y)*change);
            Arrange(screen,new Point(focus.X-x,focus.Y-y));
            shift=new Point(focus.X-Left-x,focus.Y-Top-y);
            ClampPan();
            Note(Math.Round(Factor*100)+"%");
        }
        void Note(string text)
        {
            hint=text;message.Stop();message.Start();Invalidate();
        }
        float ToolScale {get{return Math.Min(dpi,Math.Min((Width-6)/176f,(Height-4)/48f));}}
        int Tp(int n){return (int)Math.Round(n*Math.Max(.82f,ToolScale));}
        Rectangle Toolbar {get{return new Rectangle(Width-Tp(177),Tp(7),Tp(170),Tp(38));}}
        int Hit(Point p)
        {
            if(!tools || ToolScale<.82f || !Toolbar.Contains(p))return -1;
            return ShotGeometry.Fit((p.X-Toolbar.Left-Tp(5))/Tp(32),0,commands.Length-1);
        }
        void CloseActions()
        {
            if(actions==null)return;
            var bar=actions;actions=null;
            if(!bar.IsDisposed)bar.Dispose();
        }
        void ToggleActions()
        {
            if(actions!=null){CloseActions();return;}
            tools=false;hot=-1;Invalidate(Toolbar);
            var screen=Screen.FromRectangle(Bounds).WorkingArea;
            var shelf=new PinActions(dpi,dark,TopMost,commands,InvokeAction);
            var box=ShotGeometry.Dock(Bounds,shelf.Size,screen,Px(6));
            if(!screen.IntersectsWith(Bounds))box.Location=new Point(Left,Top-shelf.Height-Px(5));
            shelf.Bounds=box;
            // Show(owner) can synchronously deactivate its owner even when
            // the shelf does not take focus. Publish only once it is visible.
            try{shelf.Show(this);actions=shelf;}
            catch{shelf.Dispose();throw;}
        }
        void InvokeAction(ShotCommand action)
        {
            CloseActions();
            switch(action){
                case ShotCommand.Pin:TopMost=!TopMost;Note(TopMost?"已置顶":"已取消置顶");break;
                case ShotCommand.Read:Recognize((ModifierKeys&Keys.Shift)!=0);break;
                case ShotCommand.Copy:CopyImage();break;
                case ShotCommand.Save:SaveImage(false);break;
                case ShotCommand.Close:Close();break;
            }
        }
        protected override void OnDeactivate(EventArgs e)
        {
            CloseActions();
            base.OnDeactivate(e);
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g=e.Graphics;
            g.Clear(dark?ShotUi.Night:Color.White);
            var view=new Rectangle(shift.X,shift.Y,ScaledWidth,ScaledHeight);
            if(ScaledHeight>30000 || (radius==0 && Factor!=1 && (long)original.Width*original.Height>1000000)){
                var dc=g.GetHdc();
                try{ShotFrame.DrawScaled(dc,e.ClipRectangle,original,view,Height);}
                finally{g.ReleaseHdc(dc);}
                if(radius>0)using(var path=Glass.Rounded(view,radius*Factor))
                using(var outside=new Region(ClientRectangle))
                using(var fill=new SolidBrush(dark?ShotUi.Night:Color.White)){
                    outside.Exclude(path);g.FillRegion(fill,outside);
                }
            }
            else if(Factor==1)g.DrawImageUnscaled(original,shift);
            else{
                g.InterpolationMode=Factor>2?InterpolationMode.NearestNeighbor:InterpolationMode.Bilinear;
                g.PixelOffsetMode=PixelOffsetMode.Half;
                g.DrawImage(original,view,new Rectangle(Point.Empty,original.Size),GraphicsUnit.Pixel);
            }
            g.SmoothingMode=SmoothingMode.AntiAlias;
            g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            if(tools && ToolScale>=.82f){
                var r=Toolbar;
                ShotUi.GlassBox(g,r,Tp(12),dark);
                for(int i=0;i<commands.Length;i++){
                    int x=r.X+Tp(21+32*i),y=r.Y+Tp(19);
                    if(i==hot)Glass.Dot(g,Ink.Alpha(Ink.Text(dark),.1f),x,y,Tp(14));
                    ShotUi.Icon(g,commands[i],x,y,ToolScale,i==0 && TopMost?Ink.Signal(dark):Ink.Text(dark));
                }
            }
            if(hint!=null && Width>Px(48)){
                int width=Math.Min(Width-Px(8),Px(24+hint.Length*13));
                var box=new Rectangle((Width-width)/2,Math.Max(0,Height-Px(42)),width,Px(32));
                Glass.Pill(g,Color.FromArgb(236,ShotUi.Night),box.X,box.Y,box.Width,box.Height,Px(12));
                ShotUi.Text(g,hint,box,Color.White,dpi*12);
            }
        }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            if(e.Button!=MouseButtons.Left)return;
            if(!ContainsFocus && SystemInformation.VirtualScreen.IntersectsWith(Bounds)){Activate();Focus();}
            press=Hit(e.Location);
            if(press>=0)return;
            panning=(ModifierKeys&Keys.Shift)!=0;
            held=true;moved=e.Clicks>1;Capture=true;down=PointToScreen(e.Location);
            position=panning?shift:Location;
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            if(held){
                var p=PointToScreen(e.Location);
                if(!moved && Math.Abs(p.X-down.X)+Math.Abs(p.Y-down.Y)<Math.Max(3,Px(2)))return;
                moved=true;CloseActions();
                Point to=new Point(position.X+p.X-down.X,position.Y+p.Y-down.Y);
                if(panning){shift=to;ClampPan();Invalidate();}
                else Location=to;
                return;
            }
            bool previous=tools;
            tools=actions==null && ToolScale>=.82f && e.Y<Tp(52);
            int hover=Hit(e.Location);
            if(previous!=tools || hover!=hot){hot=hover;Invalidate(Toolbar);}
            Cursor=hover>=0?Cursors.Hand:Cursors.SizeAll;
        }
        protected override void OnMouseLeave(EventArgs e)
        {
            if(!held){tools=false;hot=-1;Invalidate(Toolbar);}
        }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            if(e.Button==MouseButtons.Right){Close();return;}
            if(e.Button!=MouseButtons.Left)return;
            bool tap=held && !panning && !moved;
            if(held && !panning && moved){
                var area=Screen.FromRectangle(Bounds).WorkingArea;
                int x=Math.Min(Width,Px(58)),y=Math.Min(Height,Px(32));
                Location=new Point(ShotGeometry.Fit(Left,area.Left+x-Width,area.Right-x),
                    ShotGeometry.Fit(Top,area.Top+y-Height,area.Bottom-y));
            }
            held=false;Capture=false;
            if(press>=0 && press==Hit(e.Location))InvokeAction(commands[press]);
            else if(tap)ToggleActions();
            press=-1;
        }
        protected override void OnMouseDoubleClick(MouseEventArgs e)
        {
            if(e.Button==MouseButtons.Left && Hit(e.Location)<0){
                moved=true;CloseActions();
                float target=Factor==1?FitScale(Screen.FromControl(this).WorkingArea):1;
                Zoom(e.Location,target/Factor);
            }
        }
        protected override void OnMouseWheel(MouseEventArgs e)
        {
            CloseActions();
            if((ModifierKeys&Keys.Control)!=0){
                Opacity=Math.Max(.2,Math.Min(1,Opacity+.1*Math.Sign(e.Delta)));
                Note("不透明度  "+Math.Round(Opacity*100)+"%");
            }else if((ModifierKeys&Keys.Shift)!=0){
                shift.Y+=Math.Sign(e.Delta)*Height/5;ClampPan();Invalidate();
            }else Zoom(e.Location,e.Delta>0?1.12f:1/1.12f);
        }
        void Recognize(bool quick)
        {
            if(saving || ReadOriginal==null)return;
            tools=false;hot=-1;Invalidate(Toolbar);
            try{ReadOriginal(this,original,radius,quick);}
            catch(Exception ex){Single.Log(ex);Note("无法打开识字");}
        }
        async void CopyImage()
        {
            if(saving)return;
            saving=true;
            try{
                bool ok;
                if(radius>0 && ShotOutput.LargeAlpha(original.Size)){
                    using(var data=await ShotOutput.PrepareAlpha((Bitmap)original.Clone())){
                        if(IsDisposed)return;
                        ok=data.Commit(Handle);
                    }
                }else ok=ShotOutput.Copy(Handle,original,radius>0);
                Note(ok?"原图已复制":"剪贴板忙，请重试");
            }
            catch(Exception ex){Single.Log(ex);if(!IsDisposed)Note("复制失败");}
            finally{saving=false;}
        }
        async void SaveImage(bool quick)
        {
            if(saving)return;
            saving=true;
            try{
                string path=quick?null:ShotOutput.Choose(this);
                if(!quick && path==null || IsDisposed)return;
                using(var copy=(Bitmap)original.Clone()){
                    await Task.Run(()=>{
                        if(quick)ShotOutput.SaveNew(copy,ShotOutput.Downloads());
                        else ShotOutput.Save(copy,path);
                    });
                }
                if(!IsDisposed)Note(quick?"已保存到下载文件夹":"已保存");
            }
            catch(Exception ex){Single.Log(ex);if(!IsDisposed)Note("保存失败");}
            finally{saving=false;}
        }
        protected override bool ProcessCmdKey(ref Message msg,Keys keys)
        {
            switch(keys){
                case Keys.Delete:case Keys.Escape:Close();return true;
                case Keys.O:case Keys.Shift|Keys.O:Recognize((keys&Keys.Shift)!=0);return true;
                case Keys.Control|Keys.C:CopyImage();return true;
                case Keys.Control|Keys.S:SaveImage(false);return true;
                case Keys.Control|Keys.Shift|Keys.S:SaveImage(true);return true;
                case Keys.Control|Keys.D0:Zoom(new Point(Width/2,Height/2),1/Factor);return true;
            }
            return base.ProcessCmdKey(ref msg,keys);
        }
        protected override void Dispose(bool disposing)
        {
            if(disposing){CloseActions();message.Dispose();original.Dispose();}
            base.Dispose(disposing);
        }
    }
}
