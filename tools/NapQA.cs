using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
namespace Rossi {
 static class NapQA{
   [STAThread]static int Main(string[] args){
     Win.Init(); Directory.CreateDirectory("QA/Nap");
     string label=args.Length==0?"now":args[0];
     using(var painter=new Painter()){
       using(var px=new Pixels(new Size(777,906))){
         double[] times={.01,.45,1.32,3.38,4.56,7.29,16.24,32.7};
         for(int n=0;n<times.Length;n++){
           var t=times[n];
           painter.Render(px,new Scene{Pose=n==7?Pose.Tea:Pose.Nap,Now=t+13.5,Time=t},380f*2/188f);
           px.G.Flush();
           px.Image.Save("QA/Nap/"+label+"-"+n+".png",ImageFormat.Png);
         }
       }
     }
     return 0;
   }
 }
}