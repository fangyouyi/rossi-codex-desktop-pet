using System;
using System.Collections.Generic;
using System.Drawing;
namespace Rossi {
    internal sealed class LapRig{
        readonly Sprite head,body,under,sleeve,nearLeg,farLeg,nearBoot,farBoot,tail,belt,skirt,keys,skin;
        readonly TypingRig hands;
        readonly LapEyes face,turned;
        internal float ratio=.905f;
        internal float Unit{get{return 180f/(510+802*ratio);}}
        internal const float OriginX=565,OriginY=1297;
        // Use the midpoint of the two drawn irises, not the head bounding
        // box: the slanted hood and her ears extend well above her eyes.
        internal Point EyeAt(Point foot,float scale,bool left){
            float x=(599-OriginX+(699-599)*ratio)*Unit;
            float y=(OriginY-809+(809-699)*ratio)*Unit;
            return new Point(foot.X+(int)Math.Round((left?-x:x)*scale),foot.Y-(int)Math.Round(y*scale));
        }
        internal LapRig(Dictionary<string,Sprite> art){
            sleeve=art["lapSleeve"];head=art["lapHead"];body=art["lapBase"];under=art["lapShoulder"];
            nearBoot=art["lapNearBoot"];farBoot=art["lapFarBoot"];
            nearLeg=art["lapNearLeg"];farLeg=art["lapFarLeg"];tail=art["lapTail"];
            skin=art["lapSkin"];belt=art["lapBelt"];skirt=art["lapSkirt"];keys=art["lapKeyboard"];
            hands=new TypingRig(art);face=new LapEyes(head,art["lapBlink"]);turned=new LapEyes(art["lapHeadLeft"],art["lapBlink"]);
        }
        static float Wave(double turn){return (float)Math.Sin(turn*2*Math.PI);}
        internal void Draw(Graphics g,Scene s){
            float size=Unit;
            const float cx=599,cy=809;
            float x=-OriginX*size,y=Painter.Boot-OriginY*size;
            float dx=x+cx*size,dy=y+cy*size;
            double time=s.Time;
            float breath=Wave(time/3.7-.17),swing=Wave(time/(7.4/3)-.045),pause=1-Painter.TypingStrength(time);
            var state=g.Save();
            if(s.Left)g.ScaleTransform(-1,1);
            if(Sprite.Active!=null)Sprite.Active.Side=s.Left?-1:1;
            // The seat, hips and computer share one fixed anchor. The lower
            // legs pivot independently at the knees. Only the tail trails.
            tail.At(g,x+419*size,y+1051*size,207,28,size,-3.75f+2.94f*Wave(time/3.7-.08)+.89f*swing);
            float swingFar=-1.4f*swing+.62f*breath+1.5f*pause;
            float swingNear=2.9f*Wave(time/(7.4/3)-.19)+.76f*breath+1.3f*pause;
            farLeg.At(g,x+750*size,y+1095*size,48,33,size,swingFar);
            farBoot.At(g,x+750*size,y+1095*size,8+16.4f,-56+22.2f,size,swingFar);
            nearLeg.At(g,x+689*size,y+1102*size,109,28,size,swingNear);
            nearBoot.At(g,x+689*size,y+1102*size,109-6.65f,-18+14.5f,size,swingNear);
            under.At(g,dx-.8f,dy-2.38f,150,9,size*1.193f,-2);
            // These are clean underlaps sampled from the same bodice, pleats
            // and keys. A lifted finger can expose the key beneath it.
            belt.At(g,x+499*size,y+971*size,0,0,size*2.03f,0);
            skirt.At(g,x+574*size,y+994*size,0,0,size*1.72f,0);
            skirt.At(g,x+643*size,y+994*size,0,0,size*1.83f,0);
            skin.At(g,x+655*size,y+965*size,0,0,size*1.32f,0);
            body.At(g,x+100*size,y+795*size,0,0,size,0);
            keys.At(g,x+599*size,y+1028*size,0,0,size,0);
            keys.At(g,x+637*size,y+1023*size,0,0,size,0);
            keys.At(g,x+675*size,y+1018*size,0,0,size,0);
            sleeve.At(g,dx-93*size,dy+109*size,61,54,size*1.03f,-4);
            hands.Draw(g,time,size,x,y);
            float eyeX=(s.Left?-1:1)*s.GazeX,eyeY=s.GazeY;
            float turn=1.05f+.68f*breath+1.88f*(eyeX-.48f)+.78f*(eyeY-.68f)-1.8f*pause;
            float hx=dx+.36f*breath+.84f*(eyeX-.48f),hy=dy+.43f-.72f*breath+.96f*(eyeY-.68f)-.46f*pause;
            if(Sprite.Active!=null){
                float gx=s.Continuous?s.EyeX*(s.Left?-1:1):.48f,gy=s.Continuous?s.EyeY:.86f;
                (s.Left?turned:face).Draw(Sprite.Active,hx,hy,size*ratio,turn,gx,gy,HeadRig.Lid(s.Now));
            }else head.At(g,hx,hy,cx-200,cy,size*ratio,turn);
            g.Restore(state);
            if(Sprite.Active!=null){Sprite.Active.Side=1;Sprite.Active.Flush();}
        }
    }
}