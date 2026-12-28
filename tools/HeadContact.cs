using System;
using System.Drawing;
using System.Drawing.Imaging;
namespace Rossi
{
    internal static class HeadContact
    {
        static void Main(){
            using(var p=new Painter())
            using(var b=new Pixels(new Size(192*3,224*3)))
            using(var sample=new Bitmap(5*313,4*240,PixelFormat.Format32bppArgb))
            using(var zoom=new Bitmap(3*390,2*246,PixelFormat.Format32bppArgb))
            using(var detail=Graphics.FromImage(zoom))
            using(var g=Graphics.FromImage(sample)){
                g.Clear(Color.FromArgb(212,210,205));
                detail.Clear(Color.FromArgb(219,217,212));
                for(int i=0;i<20;i++){
                    double x=i<5?(i-2)*.5:i<10?0:-.16;
                    double y=i<5?0:i<10?(i-7)*.5:0;
                    double now=i<10?.73:(1.09+(i-10)*.022);
                    var s=new Scene{Pose=Pose.Work,Time=.4,Now=now,Continuous=true,GazeX=(float)x,GazeY=(float)y,EyeX=(float)x,EyeY=(float)y};
                    p.Render(b,s,3);b.G.Flush();
                    g.DrawImage(b.Image,new Rectangle(i%5*313,i/5*240,312,240),92,170,390,300,GraphicsUnit.Pixel);
                    int j=i==0?0:i==2?1:i==4?2:i==11?3:i==12?4:i==14?5:-1;
                    if(j>=0)detail.DrawImage(b.Image,new Rectangle(j%3*390,j/3*246,389,246),172,262,241,152,GraphicsUnit.Pixel);
                }
                sample.Save("QA/head-contact.png",ImageFormat.Png);zoom.Save("QA/eye-detail.png",ImageFormat.Png);
            }
        }
    }
}