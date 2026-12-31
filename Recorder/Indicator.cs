using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Rossi.Recording
{
    // Short, click-through feedback for global shortcuts. If the compositor
    // cannot exclude our HUD from capture, use only the tray icon.
    internal sealed class Indicator : Layer
    {
        [DllImport("user32.dll")] static extern bool SetWindowDisplayAffinity(IntPtr window,int affinity);
        [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr handle);
        internal static bool Exclude(IntPtr hwnd){return SetWindowDisplayAffinity(hwnd,0x11);}
        bool? excluded;
        string prior;
        protected override CreateParams CreateParams {
            get {var cp=base.CreateParams;cp.ExStyle|=Win.WS_EX_TRANSPARENT;return cp;}
        }
        protected override void WndProc(ref Message m)
        {
            if(m.Msg==0x84) {m.Result=new IntPtr(-1);return;}
            base.WndProc(ref m);
        }
        internal static Icon Dot(bool paused)
        {
            using(var bmp=new Bitmap(32,32))
            using(var g=Graphics.FromImage(bmp))
            using(var brush=new SolidBrush(paused?Color.FromArgb(231,154,50):Color.FromArgb(222,53,47))) {
                g.SmoothingMode=SmoothingMode.AntiAlias;
                g.FillEllipse(Brushes.White,1,1,30,30);
                g.FillEllipse(brush,3,3,26,26);
                if(paused) {g.FillRectangle(Brushes.White,10,10,4,12);g.FillRectangle(Brushes.White,18,10,4,12);}
                else g.FillRectangle(Brushes.White,11,11,10,10);
                IntPtr p=bmp.GetHicon();
                try {using(var icon=Icon.FromHandle(p)) return (Icon)icon.Clone();}
                finally {DestroyIcon(p);}
            }
        }
        internal void ShowText(string label,Target source,bool pause)
        {
            if(!excluded.HasValue)excluded=Exclude(Handle);
            if(excluded!=true || string.IsNullOrEmpty(label)) {Hide();return;}
            if(Visible && label==prior) return;
            prior=label;
            var screen=source.Display?Screen.FromRectangle(source.Bounds):Screen.FromHandle(source.Handle);
            var area=screen.WorkingArea;
            float dpi=Win.Dpi(Handle);
            int width=(int)(Math.Max(125,61+label.Length*12)*dpi),height=(int)(39*dpi);
            var g=Clear(new Size(width,height));
            g.SmoothingMode=SmoothingMode.AntiAlias;g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
            float edge=height-2;
            using(var path=new GraphicsPath())
            using(var paint=new SolidBrush(Color.FromArgb(230,41,39,38)))
            using(var border=new Pen(Color.FromArgb(80,255,255,255),dpi*.7f))
            using(var color=new SolidBrush(pause?Color.FromArgb(255,194,103):Color.FromArgb(251,103,93)))
            using(var font=new Font("Microsoft YaHei UI",13*dpi,FontStyle.Bold,GraphicsUnit.Pixel))
            using(var align=new StringFormat{LineAlignment=StringAlignment.Center,Alignment=StringAlignment.Center}) {
                path.AddArc(1,1,edge,edge,90,180);path.AddArc(width-edge-1,1,edge,edge,270,180);path.CloseFigure();
                g.FillPath(paint,path);g.DrawPath(border,path);
                g.FillEllipse(color,15*dpi,(height-9*dpi)*.5f,9*dpi,9*dpi);
                g.DrawString(label,font,Brushes.White,new RectangleF(27*dpi,0,width-36*dpi,height),align);
            }
            Present(new Point(area.Right-width-(int)(19*dpi),area.Top+(int)(20*dpi)),255);
        }
    }
}
