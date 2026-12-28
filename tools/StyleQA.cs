using System;
using System.IO;
using System.Drawing;
using System.Drawing.Imaging;
using System.Drawing.Drawing2D;
namespace Rossi {
  // Visual contact sheets. A deliberately varied phase for each action, not
  // copies of the same expressive key frame, always through Painter.Render.
  static class StyleQA {
    static readonly double[,] time={
      {.05,1.18,2.02,3.08}, {0,.14,.28,.86},{0,.14,.28,.86},{.10,.41,.67,1.43},
      {.03,.19,.463,.91},{0,.24,.68,1.03},{.02,1.17,1.47,4.1},{.15,.42,1.46,3.2},
      {.04,.72,1.38,2.25},{.73,1.35,2.21,2.84},{.08,2.1,3.17,3.42},{.34,1.53,2.05,3.33},
      {.02,.47,.86,1.57},{0,.23,.64,1.31},{.09,.55,1.46,3.05},{.18,.79,1.80,2.2},
      {.06,1.3,3.2,4.65}
    };
    internal static Scene Key(int i,int j){
      Pose p=(Pose)i;
      double t=time[i,j],r=Math.PI*.5*j;
      float ax=(float)Math.Sin(r),ay=-(float)Math.Cos(r);
      Scene s=new Scene{Pose=p,Time=t,Now=t,Direction=j*4};
      if(p==Pose.Carry)s.Lean=(float)Math.Sin(r+.55)*5;
      if(p==Pose.Work){
        s.Continuous=true;s.Left=j>=2;s.EyeX=s.GazeX=(s.Left?-1:1)*.48f;s.GazeY=s.EyeY=.86f;
      }
      if(p==Pose.Look || p==Pose.Think || p==Pose.Rest){
        s.Continuous=true;s.Attending=p!=Pose.Rest;
        if(p!=Pose.Rest){s.GazeX=s.EyeX=ax;s.GazeY=s.EyeY=ay;s.Left=ax<-.1f;}
      }
      if(p==Pose.Check && j==3){s.Left=true;s.Continuous=true;s.GazeX=s.EyeX=-.32f;s.GazeY=s.EyeY=.93f;}
      return s;
    }
    static void Snap(Painter painter,string folder,int i,float scale){
      int w=(int)Math.Ceiling(Painter.W*scale),h=(int)Math.Ceiling(Painter.H*scale);
      using(var px=new Pixels(new Size(w,h)))
      using(var output=new Bitmap(w*4,h,PixelFormat.Format32bppPArgb))
      using(var g=Graphics.FromImage(output)){
        for(int j=0;j<4;j++){
          var s=Key(i,j);
          painter.Render(px,s,scale);px.G.Flush();g.DrawImageUnscaled(px.Image,w*j,0);
        }
        output.Save(Path.Combine(folder,((Pose)i).ToString().ToLowerInvariant()+".png"),ImageFormat.Png);
      }
    }
    static void Icons(Painter painter,string folder){
      // A small contact sheet for the gallery, so opening it doesn't decode
      // seventeen full sheets just to show the thumbnails.
      int[] ids={6,10,7,8,0,14,1,2,3,13,4,15,11,12,5,9};
      int[] phases={2,2,1,1,0,1,0,0,1,1,2,3,2,2,2,2};
      using(var px=new Pixels(new Size(384,448)))
      using(var sheet=new Bitmap(384,448,PixelFormat.Format32bppPArgb))
      using(var g=Graphics.FromImage(sheet)){
        g.InterpolationMode=InterpolationMode.HighQualityBicubic;
        g.PixelOffsetMode=PixelOffsetMode.Half;
        for(int i=0;i<ids.Length;i++){
          painter.Render(px,Key(ids[i],phases[i]),2);px.G.Flush();
          g.DrawImage(px.Image,new Rectangle((i%4)*96,(i/4)*112,96,112),0,0,384,448,GraphicsUnit.Pixel);
        }
        sheet.Save(Path.Combine(folder,"thumbnails.png"),ImageFormat.Png);
      }
    }
    [STAThread] static int Main(string[] args){
      Win.Init();
      string folder="QA/"+(args.Length>0?args[0]:"Style");
      Directory.CreateDirectory(folder);
      int count=0;
      using(var artist=new Painter()){
        if(args.Length<=1)Icons(artist,folder);
        for(int i=0;i<time.GetLength(0);i++){
          if(args.Length>1 && !args[1].ToLowerInvariant().Contains(((Pose)i).ToString().ToLowerInvariant()))continue;
          Snap(artist,folder,i,2f);count+=4;
        }
      }
      Console.WriteLine("Rendered {0} action samples.",count);return 0;
    }
  }
}