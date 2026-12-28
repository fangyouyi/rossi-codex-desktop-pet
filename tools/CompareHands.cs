using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;

namespace Rossi
{
    // Compile once with each renderer. The baseline is rendered with the old
    // rig and matching resources, at the exact same time and pixel density.
    internal static class CompareHands
    {
        const int Scale = 5, Width = 100*Scale, Height = 92*Scale;
        static Point Center(Pose pose, int phase)
        {
            switch (pose)
            {
                case Pose.Wait:
                case Pose.Think: return new Point(102,138);
                case Pose.Nap: return new Point(111,147);
                case Pose.Work: return new Point(phase < 2 ? 103 : 89,145);
                case Pose.Wave: return new Point(103,141);
                case Pose.Check: return new Point(phase == 3 ? 87 : 105,143);
                case Pose.Done: return new Point(phase < 2 ? 105 : 96,143);
                case Pose.Tea: return new Point(99,161);
                case Pose.Jump: return new Point(96,137);
                default: return new Point(96,144);
            }
        }
        static void Row(Painter painter, Pixels px, Pose pose, bool baseline)
        {
            string file = pose.ToString().ToLowerInvariant()+".png";
            string old = Path.Combine("build","before",file);
            string dest = Path.Combine("QA","Compare",file);
            using (var prior = baseline ? null : new Bitmap(old))
            using (var sheet = new Bitmap(Width*4,baseline ? Height : Height*2,PixelFormat.Format32bppPArgb))
            using (var canvas = Graphics.FromImage(sheet))
            {
                for (int i=0; i<4; i++)
                {
                    var scene = StyleQA.Key((int)pose,i);
                    painter.Render(px,scene,Scale);
                    px.G.Flush();
                    Point p = Center(pose,i);
                    int x = baseline ? i*Width : i%2*Width*2;
                    int y = baseline ? 0 : i/2*Height;
                    if (!baseline)
                    {
                        canvas.DrawImage(prior,new Rectangle(x,y,Width,Height),new Rectangle(i*Width,0,Width,Height),GraphicsUnit.Pixel);
                        x+=Width;
                    }
                    var crop = new Rectangle(Scale*p.X-Width/2,Scale*p.Y-Height/2,Width,Height);
                    canvas.DrawImage(px.Image,new Rectangle(x,y,Width,Height),crop,GraphicsUnit.Pixel);
                }
                sheet.Save(baseline ? old : dest,ImageFormat.Png);
            }
        }
        [STAThread] static void Main(string[] args)
        {
            Win.Init();
            Directory.CreateDirectory("build/before");
            Directory.CreateDirectory("QA/Compare");
            bool baseline = args.Length==1 && args[0]=="before";
            using (var painter = new Painter())
            using (var px = new Pixels(new Size(Painter.W*Scale,Painter.H*Scale)))
                foreach (Pose pose in Enum.GetValues(typeof(Pose)))
                    Row(painter,px,pose,baseline);
        }
    }
}
