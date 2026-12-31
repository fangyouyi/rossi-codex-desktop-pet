using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace Rossi
{
    // The owner's image can be a tiny thumbnail or a circle. Controls in a
    // separate non-activating window remain usable at every image scale.
    internal sealed class PinActions : Form
    {
        readonly float scale;
        readonly bool dark;
        readonly string[] labels;
        readonly ShotCommand[] commands;
        readonly Action<ShotCommand> invoke;
        int hot=-1,pressed=-1;
        int Px(int n){return (int)Math.Round(n*scale);}
        internal PinActions(float dpi,bool black,bool floating,ShotCommand[] list,Action<ShotCommand> action)
        {
            dark=black;scale=dpi;commands=list;invoke=action;
            labels=new[]{floating?"取消置顶":"置顶","识字","复制","保存","删除"};
            AutoScaleMode=AutoScaleMode.None;StartPosition=FormStartPosition.Manual;
            ShowInTaskbar=false;FormBorderStyle=FormBorderStyle.None;
            TopMost=floating;DoubleBuffered=true;Cursor=Cursors.Hand;
            ClientSize=new Size(Px(314),Px(61));
            using(var curve=Glass.Rounded(ClientRectangle,Px(15)))Region=new Region(curve);
            BackColor=dark?ShotUi.Night:Color.FromArgb(251,250,248);
            Text="洛茜 · 贴图操作";
        }
        protected override bool ShowWithoutActivation {get{return true;}}
        protected override CreateParams CreateParams{
            get{var p=base.CreateParams;p.ExStyle|=Win.WS_EX_TOOLWINDOW|0x08000000;return p;}
        }
        Rectangle Button(int id){return new Rectangle(Px(7+60*id),Px(5),Px(60),Px(51));}
        int Hit(Point p)
        {
            for(int i=0;i<commands.Length;i++)if(Button(i).Contains(p))return i;
            return -1;
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;
            g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            var main=Ink.Text(dark);
            ShotUi.GlassBox(g,ClientRectangle,Px(15),dark);
            for(int i=0;i<commands.Length;i++){
                var box=Button(i);
                bool remove=commands[i]==ShotCommand.Close;
                var color=remove?Ink.Signal(dark):main;
                if(i==hot || remove)Glass.Pill(g,Ink.Alpha(color,i==hot?.16f:.08f),box.Left+1,box.Top,box.Width-2,box.Height,Px(11));
                ShotUi.Icon(g,commands[i],box.Left+Px(30),box.Top+Px(15),scale,color);
                ShotUi.Text(g,labels[i],new Rectangle(box.Left,box.Top+Px(25),box.Width,Px(23)),color,12*scale,remove);
            }
        }
        protected override void OnMouseMove(MouseEventArgs e){int i=Hit(e.Location);if(hot!=i){hot=i;Invalidate();}}
        protected override void OnMouseLeave(EventArgs e){hot=-1;Invalidate();}
        protected override void OnMouseDown(MouseEventArgs e){pressed=Hit(e.Location);}
        protected override bool ProcessCmdKey(ref Message msg,Keys key)
        {
            if(key==Keys.Delete || key==Keys.Escape){invoke(ShotCommand.Close);return true;}
            return base.ProcessCmdKey(ref msg,key);
        }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            int selected=pressed;pressed=-1;
            if(e.Button==MouseButtons.Right)invoke(ShotCommand.Close);
            else if(e.Button==MouseButtons.Left && selected>=0 && selected==Hit(e.Location))invoke(commands[selected]);
        }
    }
}
