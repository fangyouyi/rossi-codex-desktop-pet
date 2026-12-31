using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Rossi
{
    // A message-only window, with no hooks or key polling. Reserve the new
    // shortcut before releasing the old one so conflicts are harmless.
    internal sealed class ShotHotkey : NativeWindow,IDisposable
    {
        [DllImport("user32.dll",SetLastError=true)] static extern bool RegisterHotKey(IntPtr hwnd,int id,uint mods,uint key);
        [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr hwnd,int id);
        internal const int Default=(int)(Keys.Control|Keys.Alt|Keys.S);
        internal Keys Current {get;private set;}
        internal int Id {get;private set;}
        readonly Action pressed;
        internal ShotHotkey(Action action)
        {
            pressed=action;
            CreateHandle(new CreateParams{Caption="Rossi.Capture",Parent=new IntPtr(-3)});
        }
        internal static bool Valid(Keys keys)
        {
            var code=keys&Keys.KeyCode;
            var mods=keys&Keys.Modifiers;
            if(keys==Keys.None)return true;
            if((mods&~(Keys.Control|Keys.Shift|Keys.Alt))!=0 || code==Keys.F12)return false;
            if(keys==(Keys.Alt|Keys.F4) || keys==(Keys.Alt|Keys.Space))return false;
            if(mods==(Keys.Control|Keys.Shift) && (code==Keys.S || code==Keys.C || code==Keys.Z))return false;
            if(code>=Keys.F1 && code<=Keys.F24 || code==Keys.PrintScreen)return true;
            if((mods&(Keys.Control|Keys.Alt))==0)return false;
            if(mods==Keys.Control && (code==Keys.A || code==Keys.C || code==Keys.V || code==Keys.X ||
                code==Keys.S || code==Keys.Z || code==Keys.Y || code==Keys.T || code==Keys.W))return false;
            return code>=Keys.A && code<=Keys.Z || code>=Keys.D0 && code<=Keys.D9 ||
                code>=Keys.NumPad0 && code<=Keys.NumPad9 || code==Keys.Space ||
                code>=Keys.OemSemicolon && code<=Keys.Oemtilde || code>=Keys.OemOpenBrackets && code<=Keys.OemQuotes;
        }
        internal static string Name(Keys keys)
        {
            if(keys==Keys.None)return "未启用";
            var code=keys&Keys.KeyCode;
            string label=code>=Keys.D0 && code<=Keys.D9?((char)code).ToString():
                code==Keys.PrintScreen?"PrtSc":new KeysConverter().ConvertToString(code);
            return ((keys&Keys.Control)!=0?"Ctrl + ":"")+((keys&Keys.Alt)!=0?"Alt + ":"")+
                ((keys&Keys.Shift)!=0?"Shift + ":"")+label;
        }
        internal bool Change(Keys keys)
        {
            if(!Valid(keys))return false;
            if(Current==keys)return true;
            int next=Id==41?42:41;
            if(keys!=Keys.None){
                uint mods=0x4000u | ((keys&Keys.Control)!=0?2u:0) |
                    ((keys&Keys.Alt)!=0?1u:0) | ((keys&Keys.Shift)!=0?4u:0);
                if(!RegisterHotKey(Handle,next,mods,(uint)(keys&Keys.KeyCode)))return false;
            }
            if(Current!=Keys.None)UnregisterHotKey(Handle,Id);
            Id=next;Current=keys;
            return true;
        }
        protected override void WndProc(ref Message m)
        {
            if(m.Msg==0x312 && m.WParam==(IntPtr)Id && Current!=Keys.None){pressed();return;}
            base.WndProc(ref m);
        }
        public void Dispose()
        {
            if(Handle==IntPtr.Zero)return;
            Change(Keys.None);
            DestroyHandle();
        }
    }

    internal sealed class ShortcutDialog : Form
    {
        readonly Func<Keys,bool> apply;
        readonly bool dark;
        readonly float zoom;
        string hint="可用 Ctrl 或 Alt 组合键，也可直接按 F1–F11";
        string name;
        internal ShortcutDialog(Keys current,bool ink,Point at,float dpi,Func<Keys,bool> bind)
        {
            dark=ink;apply=bind;zoom=dpi;
            name=ShotHotkey.Name(current);
            Text="洛茜 · 截图快捷键";
            StartPosition=FormStartPosition.Manual;FormBorderStyle=FormBorderStyle.None;
            AutoScaleMode=AutoScaleMode.None;TopMost=true;ShowInTaskbar=false;
            var area=Screen.FromPoint(at).WorkingArea;
            Size=new Size((int)(362*zoom),(int)(185*zoom));
            Location=new Point(ShotGeometry.Fit(at.X-Width/2,area.Left,area.Right-Width),
                               ShotGeometry.Fit(at.Y-Height/2,area.Top,area.Bottom-Height));
            DoubleBuffered=true;
            BackColor=dark?Color.FromArgb(37,37,38):Color.FromArgb(249,248,246);
        }
        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            int round=2;
            Win.DwmSetWindowAttribute(Handle,33,ref round,4);
            Activate();
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g=e.Graphics;
            g.SmoothingMode=SmoothingMode.AntiAlias;
            g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            g.ScaleTransform(zoom,zoom);
            using(var center=new StringFormat{Alignment=StringAlignment.Center,LineAlignment=StringAlignment.Center})
            using(var title=new Font("Microsoft YaHei UI",16,FontStyle.Bold,GraphicsUnit.Pixel))
            using(var body=new Font("Microsoft YaHei UI",12,GraphicsUnit.Pixel))
            using(var main=new SolidBrush(Ink.Text(dark)))
            using(var muted=new SolidBrush(Ink.Sub(dark)))
            using(var accent=new SolidBrush(Ink.Signal(dark))){
                g.DrawString("按下新的截图快捷键",title,main,181,30,center);
                Glass.Pill(g,Ink.Alpha(main.Color,.065f),32,53,298,50,16);
                g.DrawString(name,title,accent,181,77,center);
                g.DrawString(hint,body,main,181,126,center);
                g.DrawString("退格键停用   ·   Esc 或右键取消",body,muted,181,155,center);
            }
        }
        protected override bool ProcessCmdKey(ref Message msg,Keys key)
        {
            var code=key&Keys.KeyCode;
            if(code==Keys.Escape || key==(Keys.Alt|Keys.F4)){Close();return true;}
            if(code==Keys.ControlKey || code==Keys.Menu || code==Keys.ShiftKey)return true;
            if(code==Keys.Back)key=Keys.None;
            if(!ShotHotkey.Valid(key))hint="请用 Ctrl 或 Alt 加字母，避开常用的编辑快捷键";
            else if(!apply(key)){name=ShotHotkey.Name(key);hint="快捷键已被占用，原设置已保留。请换一组";}
            else{DialogResult=DialogResult.OK;Close();return true;}
            Invalidate();return true;
        }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            if(e.Button==MouseButtons.Right)Close();
            base.OnMouseUp(e);
        }
    }
}
