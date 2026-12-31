using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace Rossi
{
    // Retain the native edit control for IME input, selection and shortcuts.
    // Its empty window region keeps the edit chrome completely off the image.
    // The editor draws the pending text with the same glyphs as the export.
    internal sealed class ShotInput : TextBox
    {
        [DllImport("imm32.dll")] static extern IntPtr ImmGetContext(IntPtr hwnd);
        [DllImport("imm32.dll")] static extern bool ImmReleaseContext(IntPtr hwnd,IntPtr context);
        [DllImport("imm32.dll",CharSet=CharSet.Unicode)] static extern int ImmGetCompositionStringW(
            IntPtr input,uint index,byte[] text,int bytes);
        internal string Composition="";
        internal Action Changed;
        internal ShotInput()
        {
            BorderStyle=BorderStyle.None;MaxLength=300;ShortcutsEnabled=true;
            Region=new Region(Rectangle.Empty);
        }
        string Preedit()
        {
            var h=ImmGetContext(Handle);
            if(h==IntPtr.Zero)return "";
            try{
                var buf=new byte[1024];
                int bytes=ImmGetCompositionStringW(h,8,buf,buf.Length);
                return bytes>0 && bytes<=buf.Length?Encoding.Unicode.GetString(buf,0,bytes):"";
            }finally{ImmReleaseContext(Handle,h);}
        }
        protected override void WndProc(ref Message m)
        {
            if(m.Msg==0x317 || m.Msg==0x318)return;
            if(m.Msg==0x10e)Composition="";
            if(m.Msg==0x10f)Composition=(m.LParam.ToInt64()&0x800)!=0?"":Preedit();
            base.WndProc(ref m);
            if(Changed!=null && (m.Msg==0x10e || m.Msg==0x10f || m.Msg==0x100 ||
               m.Msg==0x101 || m.Msg==0xb1 || m.Msg==0x102))Changed();
        }
    }

    internal sealed partial class ShotEditor
    {
        Point labelAnchor,labelOrigin;
        Rectangle labelBounds;
        bool caretVisible;
        Timer blink;
        void BeginLabel(Point p)
        {
            labelOrigin=labelAnchor=SourceAt(p);
            labelBounds=new Rectangle(labelOrigin,Size.Empty);
            label=new ShotInput();
            UpdateLabelStyle();
            Controls.Add(label);label.BringToFront();label.Focus();
            label.Changed=OnEditText;
            label.TextChanged+=(s,e)=>OnEditText();
            if(blink==null){
                blink=new Timer{Interval=530};
                blink.Tick+=(s,e)=>{if(label!=null){caretVisible=!caretVisible;DirtyLabel();}};
            }
            OnEditText();
        }
        void UpdateLabelStyle()
        {
            var old=label.Font;
            float px=Math.Max(8,Math.Min(480,ShotMark.FontSize(thickness)*viewScale));
            if(old.Unit!=GraphicsUnit.Pixel || old.Size!=px){
                int first=label.SelectionStart,length=label.SelectionLength;
                label.Font=new Font("Microsoft YaHei UI",px,FontStyle.Bold,GraphicsUnit.Pixel);
                if(old.Unit==GraphicsUnit.Pixel)old.Dispose();
                label.Select(first,length);
            }
            label.ForeColor=ink;
            label.Location=new Point(viewOrigin.X+(int)(labelOrigin.X*viewScale),viewOrigin.Y+(int)(labelOrigin.Y*viewScale));
            label.Width=Math.Max(16,View.Right-label.Left);
            if(blink!=null && label.Parent!=null)OnEditText();
        }
        void DirtyLabel()
        {
            if(IsDisposed || Disposing)return;
            var r=Rectangle.Ceiling(new RectangleF(viewOrigin.X+labelBounds.Left*viewScale,
                viewOrigin.Y+labelBounds.Top*viewScale,labelBounds.Width*viewScale,labelBounds.Height*viewScale));
            Invalidate(Rectangle.Inflate(r,8,8));
        }
        void OnEditText()
        {
            if(label==null || blink==null || label.IsDisposed || IsDisposed || Disposing)return;
            caretVisible=true;blink.Stop();blink.Start();DirtyLabel();
            using(var g=Graphics.FromHwnd(IntPtr.Zero))
            using(var font=new Font("Microsoft YaHei UI",thickness,FontStyle.Bold,GraphicsUnit.Pixel)){
                g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
                int w=(int)Math.Ceiling(WidthTo(g,label.Text+label.Composition,font))+4;
                int h=(int)Math.Ceiling(font.GetHeight(g))+3;
                labelOrigin.X=ShotGeometry.Fit(labelAnchor.X,Document.Area.X,Document.Area.Right-w);
                labelOrigin.Y=ShotGeometry.Fit(labelAnchor.Y,Document.Area.Y,Document.Area.Bottom-h);
                labelBounds=new Rectangle(labelOrigin,new Size(Math.Max(10,w),h));
                label.Location=new Point(viewOrigin.X+(int)(labelOrigin.X*viewScale),viewOrigin.Y+(int)(labelOrigin.Y*viewScale));
            }
            DirtyLabel();
        }
        static float WidthTo(Graphics g,string text,Font font)
        {
            if(text.Length==0)return 0;
            using(var fmt=StringFormat.GenericTypographic){
                fmt.FormatFlags|=StringFormatFlags.MeasureTrailingSpaces;
                return g.MeasureString(text,font,PointF.Empty,fmt).Width;
            }
        }
        bool LabelHit(Point p,bool whole)
        {
            if(!Rectangle.Inflate(labelBounds,4,4).Contains(p))return false;
            label.Focus();
            if(whole){label.SelectAll();return true;}
            string text=label.Text;
            using(var g=Graphics.FromHwnd(IntPtr.Zero))
            using(var font=new Font("Microsoft YaHei UI",thickness,FontStyle.Bold,GraphicsUnit.Pixel)){
                int left=0,right=text.Length;
                while(left<right){
                    int n=(left+right)/2;
                    if(WidthTo(g,text.Substring(0,n+1),font)<p.X-labelOrigin.X)left=n+1;else right=n;
                }
                if(left<text.Length && Char.IsLowSurrogate(text[left]))left++;
                label.Select(left,0);
            }
            OnEditText();return true;
        }
        void DrawLiveLabel(Graphics g)
        {
            int first=label.SelectionStart,amount=label.SelectionLength;
            string text=label.Text,composing=label.Composition;
            var state=g.Save();
            try{
                g.SetClip(Document.Area,CombineMode.Intersect);
                g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
                using(var font=new Font("Microsoft YaHei UI",thickness,FontStyle.Bold,GraphicsUnit.Pixel))
                using(var brush=new SolidBrush(ink)){
                    float x=labelOrigin.X+WidthTo(g,text.Substring(0,first),font);
                    float y=labelOrigin.Y,h=font.GetHeight(g);
                    if(amount>0 && composing.Length==0){
                        float w=WidthTo(g,text.Substring(first,amount),font);
                        using(var selection=new SolidBrush(Color.FromArgb(82,62,139,255)))
                            g.FillRectangle(selection,x,y,w,h);
                    }
                    if(composing.Length>0){
                        text=text.Remove(first,amount).Insert(first,composing);
                        float w=WidthTo(g,composing,font);
                        Ink.Line(g,ink,1,x,y+h-1,x+w,y+h-1);x+=w;
                    }
                    using(var fmt=StringFormat.GenericTypographic)g.DrawString(text,font,brush,labelOrigin,fmt);
                    if(amount==0 && caretVisible){
                        Ink.Line(g,ShotMark.Contrast(ink),3,x,y+1,x,y+h-1);
                        Ink.Line(g,ink,1.5f,x,y+1,x,y+h-1);
                    }
                }
            }finally{g.Restore(state);}
        }
        void FinishLabel(bool save)
        {
            if(label==null)return;
            if(blink!=null)blink.Stop();
            if(save){
                ShotMark replacement=String.IsNullOrWhiteSpace(label.Text)?null:
                    new ShotMark(ShotTool.Label,labelOrigin,ink,thickness){Text=label.Text};
                if(editingLabel!=null)Document.Replace(editingLabel,replacement);
                else if(replacement!=null)Document.Add(replacement);
            }
            editingLabel=null;
            var box=label;label=null;box.Changed=null;
            var font=box.Font;
            Controls.Remove(box);box.Dispose();font.Dispose();
            if(!IsDisposed && !Disposing)Invalidate();
        }
    }
}
