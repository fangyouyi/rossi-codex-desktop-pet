using System;
using System.Drawing;

namespace Rossi
{
    internal sealed partial class ShotEditor
    {
        bool help;
        static readonly string[] GuideLabels={
            "移动选区","调整大小","选中当前屏幕","重选  /  隐藏工具栏","复制光标处色值","识字  /  识别并复制","滚动长图",
            "矩形  /  椭圆","箭头  /  直线","画笔  /  颜色与大小","序号  /  文字","拖框遮隐私","撤销  /  重做","贴到桌面"};
        static readonly string[] GuideKeys={
            "方向键","Ctrl + 方向键","Ctrl + A","空格  /  Tab","C","O  /  Shift + O","G",
            "R  /  E","A  /  L","P  /  K","N  /  T","B","Ctrl + Z  /  Ctrl + Y","Ctrl + T"};
        void ToggleGuide()
        {
            help=!help;
            if(help)StopTransition();
            HoverRead(false);
            if(!selected && !help){
                SetHover(pointer,true);
                ResolveTargets();
            }
            Invalidate();
        }
        void DrawGuide(Graphics g,Rectangle monitor)
        {
            var state=g.Save();
            bool dark=prefs.Dark;
            const int w=586,h=412;
            float k=Math.Min(zoom,Math.Min((monitor.Width-12f)/w,(monitor.Height-12f)/h));
            using(var mask=new SolidBrush(Color.FromArgb(100,ShotUi.Night)))g.FillRectangle(mask,monitor);
            g.TranslateTransform(monitor.X+(monitor.Width-w*k)/2,monitor.Y+(monitor.Height-h*k)/2);
            g.ScaleTransform(k,k);
            ShotUi.GlassBox(g,new Rectangle(0,0,w,h),23,dark);
            var main=Ink.Text(dark);var muted=Ink.Sub(dark);var accent=Ink.Signal(dark);
            if(portrait!=null)g.DrawImage(portrait,new Rectangle(18,10,41,41));
            ShotUi.Text(g,"截图快捷键",new Rectangle(58,10,96,40),main,17,true);
            ShotUi.Text(g,"F1 或单击收起    ·    右键退出截图",new Rectangle(342,11,227,40),muted,12);
            Ink.Line(g,Ink.Alpha(main,.13f),1,22,60,w-22,60);
            Ink.Line(g,Ink.Alpha(main,.10f),1,w/2,75,w/2,276);
            using(var pen=new SolidBrush(main))
            using(var font=new Font("Microsoft YaHei UI",13,GraphicsUnit.Pixel)){
                for(int i=0;i<GuideKeys.Length;i++){
                    int x=i<7?24:314,y=74+(i%7)*30;
                    g.DrawString(GuideLabels[i],font,pen,x,y+2);
                    var r=new Rectangle(x+132,y,116,24);
                    bool on=i==5 || i==13;
                    Glass.Pill(g,Ink.Alpha(on?accent:main,on?.115f:.055f),r.X,r.Y,r.Width,r.Height,8);
                    ShotUi.Text(g,GuideKeys[i],r,on?accent:main,11.6f,on);
                }
            }
            Ink.Line(g,Ink.Alpha(main,.13f),1,22,296,w-22,296);
            ShotUi.Text(g,"复制   Ctrl+C          另存为   Ctrl+S          直接下载   Ctrl+Shift+S",
                new Rectangle(0,301,w,27),main,13,true);
            ShotUi.Text(g,"框选前    滚轮 ↑ 选外层  ↓ 选细节    ·    加 Ctrl 直达整窗或最小块    ·    Tab 仅窗口",
                new Rectangle(0,332,w,21),muted,12);
            ShotUi.Text(g,"框选后    V 选中标注    ·    拖动移位    ·    双击改字    ·    Delete 删除",
                new Rectangle(0,355,w,21),muted,12);
            ShotUi.Text(g,"按住 Shift 画正圆或对齐直线    ·    滚轮调大小    ·    拖动洛茜头像移动工具栏",
                new Rectangle(0,378,w,21),muted,12);
            g.Restore(state);
        }
    }
}
