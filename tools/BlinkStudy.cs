using System;
using System.Drawing;
using System.Drawing.Imaging;
namespace Rossi
{
    static class BlinkStudy
    {
        [STAThread] static void Main(string[] args)
        {
            Win.Init();
            const int z=6, w=92*z, h=43*z;
            double[] times={.30,1.109,1.129,1.178};
            using (var painter=new Painter())
            using (var px=new Pixels(new Size(Painter.W*z,Painter.H*z)))
            using (var sheet = new Bitmap(w*2,h*times.Length,PixelFormat.Format32bppPArgb))
            using (var canvas=Graphics.FromImage(sheet))
            {
                for(int i=0;i<times.Length;i++)for(int task=0;task<2;task++)
                {
                    var pose=task==0?Pose.Wait:Pose.Work;
                    var s=new Scene {Pose=pose,Time=.03,Now=times[i],Continuous=true};
                    painter.Render(px,s,z);px.G.Flush();
                    var clip=new Rectangle((task==0?56:59)*z,(task==0?95:96)*z,w,h);
                    canvas.DrawImage(px.Image,new Rectangle(w*task,h*i,w,h),clip,GraphicsUnit.Pixel);
                }
                sheet.Save("QA/blink-"+args[0]+".png",ImageFormat.Png);
            }
        }
    }
}
