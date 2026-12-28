using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Collections.Generic;
namespace Rossi
{
    static class LapQA
    {
        static Scene Set(double t,double now,float ex,float ey,bool left){
            return new Scene{Time=t,Now=now,Pose=Pose.Work,GazeX=ex,GazeY=ey,EyeX=ex,EyeY=ey,Continuous=true,Attending=true,Left=left};
        }
        static Scene Key(double t){return Set(t,t,.48f,.86f,false);}
        static void Series(Painter p,Pixels px,int dim,int cols,int cropX,int cropY,int width,int height,Scene[] states,string filename,int ratio=1){
            using(var sheet=new Bitmap(cols*width*ratio,(int)Math.Ceiling((float)states.Length/cols)*height*ratio,PixelFormat.Format32bppArgb))
            using(var canvas=Graphics.FromImage(sheet)){
                canvas.Clear(Color.FromArgb(243,242,240));canvas.InterpolationMode=InterpolationMode.HighQualityBicubic;
                canvas.PixelOffsetMode=PixelOffsetMode.Half;
                for(int j=0;j<states.Length;j++){
                    p.Render(px,states[j],dim);px.G.Flush();
                    canvas.DrawImage(px.Image,new Rectangle(j%cols*width*ratio,j/cols*height*ratio,width*ratio,height*ratio),new Rectangle(states[j].Left?px.Size.Width-cropX-width:cropX,cropY,width,height),GraphicsUnit.Pixel);
                }
                sheet.Save("QA/"+filename+".png",ImageFormat.Png);
            }
        }
        [STAThread]static void Main(string[] args){
            Win.Init();
            using(var p=new Painter()){
                int dim=5;var work=new List<Scene>();
                string target=args.Length==0?"all":args[0];if(args.Length>1)p.lap.ratio=float.Parse(args[1],CultureInfo.InvariantCulture);
                using(var px=new Pixels(new Size(Painter.W*dim,Painter.H*dim))){
                    if(target=="all" || target=="hands"){
                        foreach(double t in new[]{0,.066,.12,.18,.25,.28,.334,.378,.44,.514,.59,6.71})work.Add(Key(t));
                        Series(p,px,dim,3,393,725,252,119,work.ToArray(),"registration",2);
                    }
                    if(target=="all" || target=="lower"){
                        work.Clear();foreach(double t in new[]{.01,.7,1.57,2.62,4.8,6.76})work.Add(Key(t));
                        Series(p,px,dim,2,126,692,654,360,work.ToArray(),"balance");
                    }
                    if(target=="all" || target=="eyes"){
                        work.Clear();foreach(float y in new[]{-.95f,0,.86f})foreach(float x in new[]{-1f,-.1f,.48f,1f})work.Add(Set(.78,.72,x,y,false));
                        Series(p,px,dim,4,339,470,328,192,work.ToArray(),"lap-gaze");
                        work.Clear();foreach(double t in new[]{1.09,1.106,1.119,1.135,1.144,1.173,1.23,1.273})work.Add(Set(1.23,t,.48f,.86f,false));
                        Series(p,px,dim,3,364,494,315,145,work.ToArray(),"lap-blink");
                    }
                }
                using(var px=new Pixels(new Size(Painter.W*3,Painter.H*3))){
                    if(target=="all" || target=="body"){
                        Series(p,px,3,3,51,43,453,617,new[]{Key(.9),Set(2.1,2.09,-.55f,.78f,true),Set(6.68,6.68,-1,-.62f,false)},"lap-orient");
                    }
                }
                if(target=="all" || target=="tiny"){
                    using(var px=new Pixels(new Size(192,224))){
                        Series(p,px,1,5,0,0,192,224,new[]{new Scene{Time=.4,Now=.4,Pose=Pose.Rest},Key(.33),Set(1,.7,-.42f,.88f,true),new Scene{Time=.4,Now=.4,Pose=Pose.Check},new Scene{Time=2.35,Now=.75,Pose=Pose.Wait}},"lap-tiny");
                    }
                }
            }
        }
    }
}