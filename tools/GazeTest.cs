using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Windows.Forms;
namespace Rossi
{
    static class GazeTest
    {
        static int tests;
        static void Check(bool value,string name){if(!value)throw new Exception(name);Console.WriteLine("PASS "+name);tests++;}
        [STAThread] static void Main(string[] args)
        {
            Win.Init();
            if(args.Length>0){
                var c=new CodexWindow();
                var r=c.Get(1);
                Console.WriteLine("Visible Codex window located = "+(!r.IsEmpty)+" / display scale = "+Screen.PrimaryScreen.Bounds.Width);
                return;
            }
            var eye=new Point(2000,1000);
            var left=new Rectangle(140,70,1200,930);var right=new Rectangle(2540,80,1200,930);
            var a=new Attention();
            for(int i=0;i<70;i++)a.Sample(new Point(3500,1030),eye,1,left,i*.018,.018,true,false);
            Check(a.Focus==Interest.Codex && a.Direction>=12 && a.Direction<=14 && a.FacingLeft,"look toward Codex on the left");
            for(int i=0;i<26;i++)a.Sample(new Point(3600+i,1000),eye,1,left,1.5+i*.018,.018,true,false);
            Check(a.Focus==Interest.Mouse && a.Direction==4 && a.FacingLeft,"pointer has priority across the screen without moving the laptop");
            for(int i=0;i<60;i++)a.Sample(new Point(3625,1000),eye,1,right,4.8+i*.018,.018,true,false);
            Check(a.Focus==Interest.Codex && a.Direction>=2 && a.Direction<=4 && !a.FacingLeft,"return to the repositioned Codex window");
            a.Idle();
            Check(a.Focus==Interest.None && !a.Moving,"disable without residual tilt");
            var flip=new Attention();
            var rSide=new Point(3300,1000);var lSide=new Point(1000,1000);
            const double dt=1.0/143;
            var scene=new Scene{Pose=Pose.Work,Time=.3,Now=.3};
            for(int i=0;i<110;i++){
                flip.Sample(rSide,eye,1,Rectangle.Empty,i*dt,dt,true,false);
                flip.Apply(ref scene,true);
            }
            double last=scene.GazeX,peak=0;int distinct=0;bool lead=false;
            for(int i=0;i<113;i++){
                flip.Sample(lSide,eye,1,Rectangle.Empty,1+i*dt,dt,true,false);
                flip.Apply(ref scene,true);
                double step=Math.Abs(scene.GazeX-last);
                if(step>.0001)distinct++;
                peak=Math.Max(peak,step);last=scene.GazeX;
                if(scene.EyeX<-.45 && scene.GazeX>.1)lead=true;
            }
            Console.WriteLine("Reversal distinct neck positions "+distinct+" peak step "+peak.ToString("0.000"));
            Check(peak<=.13 && scene.GazeX<-.98 && !flip.FacingLeft && distinct>=42,"full-width cursor reversal uses continuous head, keyboard fixed");
            Check(lead,"iris leads the head");
            for(int i=0;i<115;i++){
                flip.Sample(lSide,eye,1,left,4+i*dt,dt,true,false);
                flip.Apply(ref scene,true);
            }
            Check(scene.Continuous && scene.Left && scene.Glance && scene.GazeX<-.7,"turn to Codex without flipping the gaze");
            for(int i=0;i<115;i++){
                flip.Sample(lSide,eye,1,left,6.3+i*dt,dt,true,false);
                flip.Apply(ref scene,true);
            }
            Check(scene.Left && scene.GazeY>.80 && scene.GazeX<-.4 && !scene.Glance,"resume typing toward visible client");
            using(var p=new Painter())
            using(var buf=new Pixels(new Size(192,224)))
            using(var image=new Bitmap(192*4,224*4,PixelFormat.Format32bppArgb))
            using(var g=Graphics.FromImage(image))
            {
                var rightEye=p.lap.EyeAt(eye,4,false);var leftEye=p.lap.EyeAt(eye,4,true);
                Check(eye.X-leftEye.X==rightEye.X-eye.X && rightEye.X-eye.X>=67 && rightEye.X-eye.X<=78 && rightEye.Y==leftEye.Y &&  Math.Abs(eye.Y-rightEye.Y-342)<4,"seated gaze origin matches face at 4x in both orientations");
                var focus=new Attention();var test=new Scene{Pose=Pose.Work,Time=2.0};
                var centre=new Rectangle(eye.X-140,eye.Y-360,280,480);
                for(int frame=0;frame<188;frame++){
                    focus.Sample(rightEye,rightEye,4,centre,3+frame*dt,dt,true,false,eye.X);
                    focus.Apply(ref test,true);
                }
                Check(!focus.FacingLeft && Math.Abs(test.EyeX)<.01 && Math.Abs(test.EyeY)<.01,"cursor between pupils is neutral. Centred Codex cannot trigger a side-to-side turn");
                for(int j=0;j<16;j++){
                    var pos=new Point(eye.X+(int)(1480*Math.Sin(j*Math.PI/8)),eye.Y-(int)(1480*Math.Cos(j*Math.PI/8)));
                    var s=new Scene{Pose=Pose.Work,Time=.63,Now=.64};
                    for(int frame=0;frame<90;frame++){
                        a.Sample(pos,eye,1,Rectangle.Empty,8+j*1.2+frame*dt,dt,true,false);
                        a.Apply(ref s,true);
                    }
                    double horizontal=Math.Sin(j*Math.PI/8),vertical=-Math.Cos(j*Math.PI/8);
                    Check(s.Continuous && s.Attending && a.Direction==j && Math.Abs(s.GazeX-horizontal)<.02 && Math.Abs(s.EyeY-vertical)<.02,"direction "+j);
                    p.Render(buf,s,1);
                    buf.G.Flush();
                    g.DrawImageUnscaled(buf.Image,(j%4)*192,(j/4)*224);
                }
                image.Save("QA/work-gaze.png",ImageFormat.Png);
            }
            Console.WriteLine("Checks="+tests+" failures=0");
        }
    }
}
