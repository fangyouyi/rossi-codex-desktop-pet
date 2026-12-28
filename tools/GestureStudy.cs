using System;
using System.Drawing;
using System.IO;
using System.Drawing.Imaging;

namespace Rossi
{
    // Full-resolution stills from the normal character renderer. The crop
    // follows the pose so small fingertip seams can be checked side by side.
    internal static class GestureStudy
    {
        static readonly Pose[] Poses = {
            Pose.Rest,Pose.East,Pose.Jump,Pose.Wave,Pose.Check,Pose.Tea,Pose.Snack,
            Pose.Wait,Pose.Nap,Pose.Work,Pose.Sad,Pose.Pat
        };
        static readonly double[,] Phases = {
            {0,.4,1.18}, {0,.23,.56}, {.19,.46,.64}, {.12,.37,.5},
            {.0,.28,.71}, {.34,1.56,2.0}, {.01,.414,.83}, {0,1.32,3.56},
            {.0,2.1,3.17}, {.106,.274,.61}, {0,.45,1.6}, {.05,.33,.98}
        };
        static readonly int[,] Centers = {
            {95,160}, {96,160}, {96,151}, {105,145}, {110,153}, {102,165},
            {104,146}, {104,148}, {114,153}, {100,153}, {96,164}, {96,159}
        };
        [STAThread] static void Main(string[] args)
        {
            Win.Init();
            string path = args.Length > 0 ? args[0] : "QA/Detail";
            Directory.CreateDirectory(path);
            const int zoom = 7, sw = zoom*96, sh = zoom*56;
            using (var painter = new Painter())
            using (var px = new Pixels(new Size(Painter.W*zoom,Painter.H*zoom)))
            using (var sheet = new Bitmap(sw*3,sh,PixelFormat.Format32bppPArgb))
            using (var canvas = Graphics.FromImage(sheet))
            {
                for (int i=0; i<Poses.Length; i++)
                {
                    Pose p = Poses[i];
                    if (args.Length > 1 && !args[1].ToLowerInvariant().Contains(p.ToString().ToLowerInvariant())) continue;
                    canvas.Clear(Color.FromArgb(247,245,241));
                    for (int j=0; j<3; j++)
                    {
                        double t = Phases[i,j];
                        Scene s = new Scene {Pose=p,Time=t,Now=t};
                        if (p == Pose.Work || p == Pose.Rest) s.Continuous = true;
                        if (p == Pose.Work) { s.EyeX=s.GazeX=.48f; s.GazeY=s.EyeY=.86f; }
                        painter.Render(px,s,zoom);
                        px.G.Flush();
                        var clip = new Rectangle(Centers[i,0]*zoom-sw/2,Centers[i,1]*zoom-sh/2,sw,sh);
                        canvas.DrawImage(px.Image,new Rectangle(j*sw,0,sw,sh),clip,GraphicsUnit.Pixel);
                    }
                    sheet.Save(Path.Combine(path,p.ToString().ToLowerInvariant()+".png"),ImageFormat.Png);
                }
            }
        }
    }
}
