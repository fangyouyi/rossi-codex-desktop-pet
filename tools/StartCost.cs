using System;
using System.Drawing;
using System.Diagnostics;
using System.Reflection;
using System.Collections.Generic;
namespace Rossi {
    static class StartCost {
        static int Decoded(Painter app,out long memory){
            var art=(Dictionary<string,Sprite>)typeof(Painter).GetField("art",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(app);
            var field=typeof(Sprite).GetField("decoded",BindingFlags.Instance|BindingFlags.NonPublic);
            memory=0;int count=0;
            foreach(var value in art.Values){
                var img=field.GetValue(value) as Bitmap;
                if(img==null)continue;
                count++;memory+=img.Width*img.Height*4;
            }
            return count;
        }
        static double Tick(Stopwatch w,Painter p,Pixels pix,float scale,Pose pose,bool other){
            var frame=new Scene{Pose=pose,Time=.215,Now=.46,Continuous=true,EyeX=other?-.48f:.48f,EyeY=.86f,GazeX=other?-.48f:.48f,GazeY=.86f,Left=other};
            w.Restart();p.Render(pix,frame,scale);pix.G.Flush();w.Stop();return w.Elapsed.TotalMilliseconds;
        }
        [STAThread]static int Main(string[] args){
            Win.Init();
            var w=new Stopwatch();
            foreach(float zoom in new[]{760f/188,240f/188}){
                w.Start();
                using(var p=new Painter())
                using(var pix=new Pixels(new Size((int)Math.Ceiling(192*zoom),(int)Math.Ceiling(224*zoom)))){
                    w.Stop();
                    long bytes=0;int loaded=Decoded(p,out bytes);
                    Console.WriteLine("Zoom {0:F2}, initial sprites {1}, source MiB {2:F2}.",zoom,loaded,bytes/1048576.0);
                    if(loaded>4)return 1;
                    w.Restart();p.PrimeTyping(pix,zoom,true);w.Stop();
                    Console.WriteLine("First-use preparation before showing the window, both sides: {0:F2} ms.",w.Elapsed.TotalMilliseconds);
                    bool worked=false;
                    foreach(Pose state in new[]{Pose.Rest,Pose.Work,Pose.Work,Pose.Check,Pose.Done,Pose.Wait,Pose.Nap,Pose.Wave}){
                        bool other=state==Pose.Work && worked;
                        worked|=state==Pose.Work;
                        var first=Tick(w,p,pix,zoom,state,other);
                        loaded=Decoded(p,out bytes);
                        var dt=new List<double>();for(int i=0;i<61;i++)dt.Add(Tick(w,p,pix,zoom,state,other));
                        dt.Sort();
                        Console.WriteLine("{0} facing {1}. First {2:F2} ms. Median {3:F2} ms. p95 {4:F2} ms. Total {5} layers / {6:F2} MiB.",state,other?"left":"right",first,dt[30],dt[57],loaded,bytes/1048576.0);
                        if(Decoded(p,out bytes)!=loaded)return 1;
                    }
                }
            }
            return 0;
        }
    }
}