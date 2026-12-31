using System;
using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;

namespace Rossi
{
    internal sealed partial class ShotEditor
    {
        // Bright area, outline and size tag move as one. Pointer moves also
        // show small corner marks at the committed crop so a quick click
        // never depends on the animation clock.
        Timer tween;
        bool glide,animating,pointerTween;
        Rectangle animationFrom,animatedBox;
        long started,lastFrame;
        int duration;
        Rectangle Outline{get{return animating?animatedBox:View;}}
        int CuePad{get{return Px(12);}}
        void DirtyCue(Rectangle r)
        {
            int pad=CuePad;
            for(int i=0;i<4;i++)Invalidate(ShotFrame.CueBounds(r,pad,i));
        }
        void StopTransition()
        {
            if(!animating)return;
            animating=false;
            tween.Stop();
            DirtyEdges(animatedBox,Document.Area);
        }
        // Interpolate opposite edges together on each axis. If rapid
        // movement would leave the pointer outside the opening, take up
        // just that axis' remaining slack. Never reverse as the pointer
        // moves back within the same destination.
        double horizontal,vertical;
        static double Slack(int low,int high,int a,int b,int cursor)
        {
            int margin=Math.Min(4,(b-a)/5);
            if(cursor<low && low>a)return Math.Max(0,cursor-margin-a)/(double)(low-a);
            if(cursor>=high && high<b)return Math.Max(0,b-1-margin-cursor)/(double)(b-high);
            return 1;
        }
        Rectangle Interpolate(Rectangle start,Rectangle goal,double t)
        {
            if(t>=1)return goal;
            double f=(1-t)*(1-t)*(1-t);
            if(pointerTween && goal.Contains(pointer)){
                horizontal=Math.Min(horizontal,Slack(start.Left,start.Right,goal.Left,goal.Right,pointer.X));
                vertical=Math.Min(vertical,Slack(start.Top,start.Bottom,goal.Top,goal.Bottom,pointer.Y));
            }
            double x=f*horizontal,y=f*vertical;
            return Rectangle.FromLTRB(goal.Left+(int)Math.Round((start.Left-goal.Left)*x),
                goal.Top+(int)Math.Round((start.Top-goal.Top)*y),
                goal.Right+(int)Math.Round((start.Right-goal.Right)*x),
                goal.Bottom+(int)Math.Round((start.Bottom-goal.Bottom)*y));
        }
        void Highlight(Rectangle next,bool wheel=false)
        {
            if(Document.Area==next){
                if(activeTag!=null && activeTag.Levels!=OuterLevels)Invalidate(Rectangle.Inflate(SizeBox(Outline),3,3));
                return;
            }
            var view=View;
            var from=Outline;
            bool ongoing=animating;
            if(from!=view)DirtyCue(view);
            Document.Area=next;
            if((!glide && !wheel) || !IsHandleCreated || !Visible || from.IsEmpty ||
               selected || !Effects || from==next ||
               !wheel && !Rectangle.Inflate(from,Px(680),Px(480)).IntersectsWith(next)){
                if(ongoing)tween.Stop();
                animating=false;
                DirtyEdges(from,next);return;
            }
            if(tween==null){
                tween=new Timer{Interval=10};
                tween.Tick+=(s,e)=>AnimateTarget();
            }
            // Retarget from the current contour. Never enqueue intermediate
            // destinations. The first frame moves even on a very fast sweep.
            long now=Stopwatch.GetTimestamp();
            duration=wheel?96:ongoing && now-lastFrame<Stopwatch.Frequency/55?72:94;
            animationFrom=from;horizontal=vertical=1;
            animating=true;pointerTween=!wheel;
            started=now-Stopwatch.Frequency*(ongoing?5:3)/1000;
            lastFrame=now;
            animatedBox=Interpolate(from,next,(now-started)*1000.0/Stopwatch.Frequency/duration);
            DirtyEdges(from,animatedBox);
            if(animatedBox==next){
                animating=false;
                if(ongoing)tween.Stop();
                return;
            }
            if(pointerTween)DirtyCue(next);
            if(!ongoing)tween.Start();
        }
        void AnimateTarget()
        {
            if(!animating || selected || !tracking || gesture!=Gesture.None || IsDisposed || help){
                if(tween!=null)tween.Stop();
                animating=false;return;
            }
            long now=Stopwatch.GetTimestamp();
            double t=(now-started)*1000.0/Stopwatch.Frequency/duration;
            var old=animatedBox;var goal=Document.Area;
            animatedBox=Interpolate(animationFrom,goal,t);
            lastFrame=now;
            if(animatedBox==goal){animating=false;tween.Stop();}
            if(old==animatedBox)return;
            DirtyEdges(old,animatedBox);
        }
    }
}
