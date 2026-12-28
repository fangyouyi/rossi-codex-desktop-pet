using System;
using System.IO;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Drawing.Drawing2D;
using System.Reflection;

namespace Rossi
{
    internal enum Pose
    {
        Rest, East, West, Wave, Jump, Sad, Wait, Work, Check, Done, Nap, Tea, Snack, Pat, Look, Carry, Think
    }
    internal struct Scene
    {
        internal Pose Pose;
        internal double Time, Now;
        internal float Lean, GazeX, GazeY;
        internal int Direction;
        internal bool FootBlend, Glance, Attending, Left;
        internal float WalkAmount,EyeX,EyeY;
        internal bool Continuous;
    }

    internal sealed class Sprite : IDisposable
    {
        // Unused expressions and alternate views cost a file offset, not an
        // unpacked full-size bitmap. The resource stays in the executable.
        Bitmap decoded;
        readonly long start;
        readonly int count;
        internal Bitmap Image{
            get{
                if(decoded==null){
                    using(var stream=typeof(Sprite).Assembly.GetManifestResourceStream("rossi.sprites"))
                    using(var reader=new BinaryReader(stream)){
                        stream.Position=start;
                        using(var m=new MemoryStream(reader.ReadBytes(count),false))
                        using(var loaded=new Bitmap(m)){
                            var pixels=new Bitmap(loaded.Width,loaded.Height,PixelFormat.Format32bppPArgb);
                            try{
                                using(var g=Graphics.FromImage(pixels)){
                                    g.CompositingMode=CompositingMode.SourceCopy;
                                    g.DrawImage(loaded,new Rectangle(0,0,pixels.Width,pixels.Height),0,0,loaded.Width,loaded.Height,GraphicsUnit.Pixel);
                                }
                                decoded=pixels;
                            }catch{pixels.Dispose();throw;}
                        }
                    }
                }
                return decoded;
            }
        }
        internal float Width,Height;
        // One stable texture filter for all joint angles. Pre-shrink only on size changes.
        [ThreadStatic] internal static float ScreenScale;
        Bitmap filtered;
        internal bool Seam;
        [ThreadStatic] internal static Raster Active;
        readonly Texture texture=new Texture();
        Bitmap cached;
        int previous;
        internal Bitmap Level(float scale)
        {
            int width=(int)Math.Ceiling(Width*ScreenScale*scale*1.31f);
            if(width>=Image.Width-3)return Image;
            if(filtered!=null && width==previous)return filtered;
            int height=Math.Max(1,(int)Math.Round(width*Height/Width));
            var dest=new Bitmap(Math.Max(1,width),height,PixelFormat.Format32bppPArgb);
            using(var g=Graphics.FromImage(dest))
            {
                g.CompositingMode=CompositingMode.SourceCopy;
                g.PixelOffsetMode=PixelOffsetMode.Half;
                // Bicubic negative lobes can leave a pale line across an opaque joint.
                g.InterpolationMode=Seam?InterpolationMode.HighQualityBilinear:InterpolationMode.HighQualityBicubic;
                g.DrawImage(Image,new Rectangle(0,0,dest.Width,dest.Height),0,0,Image.Width,Image.Height,GraphicsUnit.Pixel);
            }
            if(filtered!=null)filtered.Dispose();filtered=dest;previous=width;
            return dest;
        }
        internal Sprite(Bitmap part,float width,float height)
        {
            decoded=part;Width=width;Height=height;
        }
        internal Sprite(BinaryReader r)
        {
            Width=r.ReadSingle();Height=r.ReadSingle();
            count=r.ReadInt32();start=r.BaseStream.Position;
            if(count<1 || count>4000000 || count>r.BaseStream.Length-start)throw new InvalidDataException("Invalid picture length.");
            r.BaseStream.Seek(count,SeekOrigin.Current);
        }
        internal void At(Graphics g,float x,float y,float pivotX,float pivotY,float scale,float degrees)
        {
            if(Active!=null)
            {
                Bitmap src=Level(scale);
                if(src!=cached){texture.Load(src);cached=src;}
                Active.Blit(this,texture,x,y,pivotX,pivotY,scale,degrees);
                return;
            }
            var state=g.Save();
            g.TranslateTransform(x,y);
            if(degrees!=0)g.RotateTransform(degrees);
            var box=new RectangleF(-pivotX*scale,-pivotY*scale,Width*scale,Height*scale);
            g.DrawImage(Level(scale),box);
            g.Restore(state);
        }
        public void Dispose(){if(filtered!=null)filtered.Dispose();if(decoded!=null)decoded.Dispose();}
    }

    // Each moving piece is drawn from the original native PNG. All visible
    // transforms are rigid joints. There is no pixel warp or frame cross-fade.
    internal sealed class Painter : IDisposable
    {
        internal const int W=192,H=224;
        internal const float Boot=207;
        const double Tau=Math.PI*2;
        internal const double StepCycle=1.12;
        readonly Dictionary<string,Sprite> art=new Dictionary<string,Sprite>();
        readonly Sprite[] faces=new Sprite[12],looks=new Sprite[16];
        static readonly int[] bearings={1,15,2,3,7,6,14,11,10,13,9,8,4,12,5,0};
        readonly Sprite dress,cape,tail,front,back,sit,curl;
        readonly GestureRig gestures;
        readonly HeadRig rig;
        internal readonly LapRig lap;
        internal readonly ComfortRig comfort;
        internal Bitmap Portrait {get{return faces[0].Image;}}
        internal Painter()
        {
            using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("rossi.sprites"))
            {
                if(stream==null)throw new InvalidDataException("Missing sprite atlas.");
                using(var r=new BinaryReader(stream))
                while(stream.Position<stream.Length)
                {
                    string name=r.ReadString();
                    art.Add(name,new Sprite(r){Seam=name.StartsWith("palm",StringComparison.Ordinal) || name.StartsWith("arm",StringComparison.Ordinal) || name.StartsWith("nest",StringComparison.Ordinal) || name.StartsWith("read",StringComparison.Ordinal) || (name.StartsWith("lap",StringComparison.Ordinal) && !name.StartsWith("lapHead",StringComparison.Ordinal))});
                }
            }
            for(int i=0;i<12;i++)faces[i]=art["head"+i];
            for(int i=0;i<16;i++)looks[i]=art["look"+i];
            rig=new HeadRig(looks[1]);
            lap=new LapRig(art);
            comfort=new ComfortRig(art);
            dress=art["dress"];cape=art["cape"];tail=art["tail"];
            front=art["leg"];back=art["back"];sit=art["serveKnees"];curl=art["curl"];
            gestures=new GestureRig(art);
        }
        static float Wave(double phase){return (float)Math.Sin(phase*Tau);}
        static float Clamp(double v){return (float)Math.Min(1,Math.Max(0,v));}
        static float Ramp(double t){float u=Clamp(t);return u*u*(3-2*u);}
        static float Bell(double t,double start,double rise,double hold,double fall)
        {
            return Ramp((t-start)/rise)*(1-Ramp((t-start-rise-hold)/fall));
        }
        static int Blink(double time)
        {
            double s=(time+.65)%10.9;
            if(s>7.78)s-=7.78;else if(s>4.53)s-=4.53;else if(s>4.21)s-=4.21;else if(s>1.74)s-=1.74;
            return s<.043?1:s<.137?2:s<.18?1:0;
        }
        internal static bool NearBlink(double t)
        {
            double a=(t+.65)%10.9;
            return a<.27 || a>10.72 || (a>1.53&&a<2.0) || (a>3.99&&a<4.8) || (a>7.57&&a<8.04);
        }
        static void Sole(Graphics g,Sprite p,bool far,float hip,float target,float y,float lift)
        {
            float dx=far?90f:20f,dy=far?233f:235f;
            float scale=far?.131f:.139f;
            float length=(float)Math.Sqrt(dx*dx+dy*dy)*scale;
            float delta=Math.Max(-.90f,Math.Min(.90f,(target-hip)/length));
            float angle=(float)((Math.Atan2(dx,dy)-Math.Asin(delta))*180/Math.PI);
            angle+=lift*1.35f;
            p.At(g,target,y-lift,far?133:65,far?246:248,scale,angle);
        }
        void Leg(Graphics g,bool far,double phase,float x,float y,float amount,float jump)
        {
            float u=(float)(phase%1);
            // Contact occupies slightly over half a stride. The returning foot
            // lifts after toe-off and descends before the next heel strike.
            float progress=Clamp((u-.54)/.46);
            float step=u<.54f?1-2*u/.54f:-1+2*Ramp(progress);
            float lift=amount*5.5f*(float)Math.Pow(Math.Sin(Math.PI*progress),2);
            float hip=(far?1:-1)*(6-4.7f*amount);
            float idle=far?10:-9;
            float foot=idle+(step*16.25f+(far?2:-2)-idle)*amount;
            foot+=jump*(far?7:-9);
            Sole(g,far?back:front,far,hip+x,foot+x,y,lift+(far?1.5f:4)*jump);
        }
        static void Spark(Graphics g,float x,float y,float d,Color tone)
        {
            if(d<.07f)return;
            using(var b=new SolidBrush(tone))
            {
                g.FillPolygon(b,new[]{new PointF(x,y-d*1.28f),new PointF(x+d*.28f,y-d*.28f),new PointF(x+d,y),new PointF(x+d*.28f,y+d*.28f),new PointF(x,y+d*1.28f),new PointF(x-d*.28f,y+d*.28f),new PointF(x-d,y),new PointF(x-d*.28f,y-d*.28f)});
            }
        }
        static void Heart(Graphics g,float x,float y,float size)
        {
            if(size<=.05f)return;
            var state=g.Save();g.TranslateTransform(x,y);g.RotateTransform(13);g.ScaleTransform(size,size);
            using(var p=new GraphicsPath())
            using(var b=new SolidBrush(Color.FromArgb(241,90,105)))
            using(var pen=new Pen(Color.FromArgb(244,255,245,241),.145f))
            {
                p.AddBezier(0,-.33f,-.7f,-1.35f,-1.85f,-.25f,0,1);
                p.AddBezier(0,1,1.85f,-.25f,.7f,-1.35f,0,-.33f);
                g.DrawPath(pen,p);g.FillPath(b,p);
            }
            g.Restore(state);
        }
        readonly Raster raster=new Raster();
        // Initialize the keying pose into the app's existing back buffer
        // before the first window is visible. No extra frame timer or bitmap.
        internal void PrimeTyping(Pixels pixels,float scale,bool both){
            var scene=new Scene{Pose=Pose.Work,Continuous=true,GazeX=.48f,GazeY=.86f,EyeX=.48f,EyeY=.86f};
            Render(pixels,scene,scale);
            if(both){
                scene.Left=true;scene.GazeX=scene.EyeX=-.48f;
                Render(pixels,scene,scale);
            }
        }
        internal void Render(Pixels pixels,Scene scene,float scale)
        {
            raster.Begin(pixels,scale);Sprite.Active=raster;
            try{Draw(pixels.G,scene,scale);}
            finally{Sprite.Active=null;}
        }
        internal void Draw(Graphics g,Scene scene,float scale)
        {
            g.SmoothingMode=SmoothingMode.AntiAlias;g.PixelOffsetMode=PixelOffsetMode.Half;
            Sprite.ScreenScale=scale;
            g.InterpolationMode=InterpolationMode.Bilinear;
            var initial=g.Save();
            g.ScaleTransform(scale,scale);g.TranslateTransform(W/2,0);
            double t=scene.Time,now=scene.Now;
            Pose pose=scene.Pose;
            if(pose==Pose.Work){lap.Draw(g,scene);g.Restore(initial);return;}
            if(pose==Pose.Nap){comfort.Nest(g,scene);g.Restore(initial);return;}
            if(pose==Pose.Wait || pose==Pose.Think){comfort.Read(g,scene);g.Restore(initial);return;}
            if(pose==Pose.Done){
                if(t<1.72)pose=Pose.Check;
                else {pose=Pose.Jump;t-=1.72;}
            }
            bool walking=pose==Pose.East || pose==Pose.West;
            bool left=pose==Pose.West || (scene.Left && (pose==Pose.Look || pose==Pose.Check || pose==Pose.Rest));
            bool tea=pose==Pose.Tea, seated=tea;
            bool food=pose==Pose.Snack;
            bool checking=pose==Pose.Check;
            bool sad=pose==Pose.Sad, happy=pose==Pose.Pat;
            bool greet=pose==Pose.Wave;
            float sign=left?-1:1;
            double step=(t/StepCycle+.5)%1;
            float stride=walking?(scene.FootBlend?scene.WalkAmount:1f):0f;
            float swing=Wave(step+.25)*stride;
            float breath=Wave(now/3.52-.17);
            float lift=0,jump=0;
            if(pose==Pose.Jump)
            {
                float u=Clamp((t-.17)/.58);
                jump=4*u*(1-u);
                lift=jump*14.6f;
            }
            float lean=scene.Lean;
            float bounce=walking?.96f*Wave(2*step-.25f):0;
            float down=sad?4.1f*Ramp(t/.57):0;
            float foot=Boot-lift;
            float carry=pose==Pose.Carry?1f:0f;
            float baseY=foot-70f+down-bounce*.82f-breath*.85f;
            float seatLift=16.3f;
            float jaw=baseY+(seated?seatLift:0)-breath*.46f;
            float nod=checking?Bell(t%3.15,1.16,.15,.06,.21):0;
            float sip=tea?Bell(t%4.7,1.22,.6,.85,.51):0;
            float taste=food?Bell(t,.24,.37,.79,.35):0;
            float wink=happy?Bell(t,.05,.09,.61,.15):0;
            float x=walking?.9f*Wave(step-.11):.32f*Wave(now/4.28);
            float bodyTilt=walking?-2+1.36f*Wave(step):.72f*breath;
            int blink=Blink(now),face=blink;
            if(walking && left)face=blink==2?9:3;
            if(greet)face=t>.35 && t<1.25?5:4;
            if(pose==Pose.Jump)face=t<.12?1:t<.82?5:4;
            if(happy)face=wink>.2?10:5;
            if(carry>0)face=7;
            if(sad)face=8;
            if(checking)face=t%3.15<1.15f?6:nod>.4?5:4;
            if(tea)face=sip>.52f?11:(t%4.7)>2.98?5:0;
            if(food)face=taste>.46f?5:4;

            float tilt=lean+(walking?.98f*Wave(step-.11)-.6f:1.15f*Wave(now/5.9+.08f));
            if(sad)tilt+=8*Ramp(t/.56);
            if(greet || happy)tilt-=5.1f*Bell(t,.02,.27,.65,.38);
            if(tea)tilt-=5*sip;
            if(checking)tilt+=3.2f+nod*5;
            bool articulated=scene.Continuous && Sprite.Active!=null && (pose==Pose.Look || pose==Pose.Rest || checking);
            bool watching=articulated || pose==Pose.Look || (scene.Attending && checking);
            if(articulated){
                tilt=tilt*.54f+scene.GazeX*6.25f;
                jaw+=scene.GazeY*4.05f;
            }
            else if(watching){tilt=(tilt*.58f)+scene.GazeX*4.8f;jaw+=scene.GazeY*2.6f;}
            jaw+=nod*2.75f+(sad?2.5f:0);
            if(pose==Pose.Jump)jaw+=2.7f*Bell(t,.0,.1,.02,.095)+2.9f*Bell(t,.70,.09,.01,.13);
            // Draw rear items first. Only the body changes handedness. The red-blue
            // cord on the hood always stays on the viewer's left.
            var side=g.Save();
            if(left)g.ScaleTransform(-1,1);
            if(Sprite.Active!=null)Sprite.Active.Side=sign;
            float collar=baseY+(seated?seatLift:0);
            float armY=collar+10.4f;
            float sway=Wave(now/2.56);
            if(!seated){
                tail.At(g,x-3,baseY+34,305,68,.154f,3+sway*8.4f+stride*Wave(step-.15)*8+jump*8);
                cape.At(g,x-7,baseY+4,354,36,.143f,1.2f+sway*3.7f+stride*(8+5.8f*Wave(step*2-.27))+4*jump);
            }
            else cape.At(g,x-6,collar+3,354,36,.14f,4+1.4f*sway);
            if(!greet && !checking && !tea && !food)
                gestures.Far(g,x+15.1f,armY,20-28*swing-44*jump+3*breath+carry*14);
            if(food)gestures.Far(g,x+15.5f,armY+1,31+7*taste);
            if(!seated)
            {
                Leg(g,true,(step+.5)%1,x,foot,stride,jump);
                Leg(g,false,step,x,foot,stride,jump);
            }
            dress.At(g,x,collar-2.1f,154,5,.145f,bodyTilt+lean*.45f);
            if(!checking && !tea && !food)
                gestures.Near(g,x-13,armY,-13+32*swing+26*jump+3.1f*Wave(now/3.15)+carry*8,
                    4.6f*stride*Wave(step+.1)+2*breath);
            if(seated)
            {
                sit.At(g,x+13,Boot,187,250,.128f,-1.2f);
                curl.At(g,x-15,Boot-4,181,305,.14f,-10+sway*1.3f);
            }
            g.Restore(side);
            if(Sprite.Active!=null)Sprite.Active.Side=1;
            float faceX=x*sign+sign*.15f+lean*.27f;
            if(articulated){
                float lid=HeadRig.Lid(now);
                if(checking)lid=Math.Max(lid,nod);
                rig.Draw(Sprite.Active,faceX+scene.GazeX*2.55f,jaw,tilt,scene.EyeX,scene.EyeY,lid);
            }
            else if(watching && (blink!=2 || !scene.Attending)) {
                int id=bearings[(scene.Direction+16)%16];
                // The spare upward drawing looks to her right. Just west of
                // north use the front drawing with the live head inclination.
                if(scene.Direction==15)id=1;
                if(scene.Direction==1 && scene.GazeX<.33f)id=0;
                looks[id].At(g,faceX+scene.GazeX*2,jaw,138+scene.GazeX*12,240,.466f,tilt);
            }
            else {
                if(watching && blink==2)face=left?9:2;
                bool reverse=face==3||face==9;
                faces[face].At(g,faceX,jaw,reverse?180:216,face>=6?393:390,face==3?.297f:.303f,tilt);
            }
            var hands=g.Save();
            if(left && !walking){
                g.ScaleTransform(-1,1);if(Sprite.Active!=null)Sprite.Active.Side=-1;
            }
            if(greet)gestures.Wave(g,x+16,armY+1,Wave(t/.54),Wave(t/.54-.1));
            if(checking)gestures.Inspect(g,x,armY,Bell(t%3.15,0,.25,.69,.34),Wave(t/.92));
            if(tea)gestures.Drink(g,x,armY,sip);
            if(food)gestures.Eat(g,x,armY,taste);
            g.Restore(hands);
            if(Sprite.Active!=null){Sprite.Active.Side=1;Sprite.Active.Flush();}
            if(greet)Spark(g,55,armY-20,3f*Bell(t,.15,.24,.17,.25),Color.FromArgb(255,202,97));
            if(happy || food)
            {
                float appear=Bell(t,.03,.24,.64,.61);
                Heart(g,49+Wave(t/2)*2,73-23*Clamp(t/1.45),7.4f*appear);
                Heart(g,61,86-22*Clamp(t/1.42),4.5f*Bell(t,.24,.21,.51,.44));
            }
            if(pose==Pose.Jump){
                Spark(g,-57,115-15*jump,5.3f*jump,Color.FromArgb(255,199,104));
                Spark(g,61,88-13*jump,4.9f*jump,Color.FromArgb(255,202,109));
            }
            g.Restore(initial);
        }
        internal static float TypingStrength(double t){return 1-Bell(t%TypingRig.Period,6.13,.28,.59,.39);}
        public void Dispose(){foreach(var pair in art)pair.Value.Dispose();art.Clear();}
    }
}
