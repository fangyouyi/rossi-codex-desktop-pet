using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
namespace Rossi {
 static class WaitQA{
   [STAThread]static int Main(string[] args){
     Win.Init(); Directory.CreateDirectory("QA/Wait");
     string label=args.Length==0?"now":args[0];
     using(var painter=new Painter()){
       using(var px=new Pixels(new Size(777,906))){
         double[] times={.01,.45,1.32,3.38,4.56,7.29,16.24,32.7,1.178,1.128,1.25,.05,.05,.05,.05,.05,.05,.05,.05,.05,.05,.05,.05,.05,.05,.05,.05};
         if (label.StartsWith("gaze"))for(int i=11;i<times.Length;i++)times[i]=2.3;
         for(int n=0;n<times.Length;n++){
           var t=times[n];
           float u=(float)((n-11)*Math.PI/8);
           float x=n>=11?(float)Math.Sin(u):n==0?0:.25f,y=n>=11?-(float)Math.Cos(u):n==0?0:-.43f;
           painter.Render(px,new Scene{Pose=Pose.Wait,Now=n>=8?t:t+13.5,Time=t,Attending=true,Continuous=true,GazeX=x,GazeY=y,EyeX=x,EyeY=y},380f*2/188f);
           px.G.Flush();
           px.Image.Save("QA/Wait/"+label+"-"+n+".png",ImageFormat.Png);
         }
       }
     }
     return 0;
   }
 }
}