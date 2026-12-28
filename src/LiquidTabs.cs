using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Rossi {
    // One transparent WPF surface across all four controls. Text and the
    // actual accessible buttons are independent layers in front of the lens.
    // Only our own rail material is sampled. No screen capture or global hook.
    internal sealed partial class LiquidTabs:FrameworkElement{
        internal const double W=330,H=38,Pitch=81,First=43.5;
        internal static double Middle(int n){return First+n*Pitch;}
        struct Spring{
            internal double x,v,goal;
            internal void Reset(double at){x=goal=at;v=0;}
            // Closed form response. Re-targeting preserves position and velocity.
            internal bool Next(double dt,double k,double loss,double epsilon){
                double a=x-goal,b=(v+loss*a)/k;
                double c=Math.Cos(k*dt),s=Math.Sin(k*dt),e=Math.Exp(-loss*dt);
                double f=a*c+b*s;
                x=goal+f*e;v=((b*c-a*s)*k-loss*f)*e;
                if(Math.Abs(x-goal)<epsilon && Math.Abs(v)<epsilon*24){Reset(goal);return false;}
                return true;
            }
        }
        Spring center,lightX,lightY,active,push,stretch;
        readonly FrameworkElement region;
        readonly Action<int> go;
        readonly bool night;
        bool motion,running,down,dragging,inside,transfer;
        double originX;
        int selection;
        long last;
        TimeSpan presentation;
        internal bool Listening{get{return running;}}
        internal double Center{get{return center.x;}}
        internal double Halo{get{return lightX.x;}}
        internal double Energy{get{return active.x;}}
        internal double Stretch{get{return stretch.x;}}
        internal int Painted{get;private set;}
        internal bool MotionEnabled{get{return motion;}}
        internal LiquidTabs(FrameworkElement owner,int selected,bool ink,bool animate,Action<int> change){
            region=owner;go=change;night=ink;selection=selected;motion=animate;
            Width=W;Height=H;SnapsToDevicePixels=false;UseLayoutRounding=false;
            IsHitTestVisible=false;
            RenderOptions.SetBitmapScalingMode(this,BitmapScalingMode.Linear);
            Reset();
            owner.MouseEnter+=(o,e)=>Track(e.GetPosition(region));
            owner.PreviewMouseMove+=(o,e)=>Track(e.GetPosition(region));
            owner.MouseLeave+=(o,e)=>Depart();
            owner.PreviewMouseLeftButtonDown+=(o,e)=>{
                if(!motion || e.Handled || e.ChangedButton!=MouseButton.Left)return;
                var pt=e.GetPosition(region);
                if(pt.Y<3||pt.Y>H-3||pt.X<3||pt.X>W-3)return;
                Press(pt);
            };
            owner.PreviewMouseLeftButtonUp+=(o,e)=>{
                if(!down)return;
                bool consume=dragging;
                var pt=e.GetPosition(region);
                // Ordinary clicks and keyboard input stay with WPF Button.
                // A dragged selection commits only when released on the strip.
                if(consume)e.Handled=true;
                int release=Release(pt);
                if(consume && region.IsMouseCaptured)region.ReleaseMouseCapture();
                if(release>=0)go(release);
            };
            owner.LostMouseCapture+=(o,e)=>{
                if(!down || transfer || region.IsMouseCaptured)return;
                if(Mouse.Captured!=null && region.IsMouseCaptureWithin)return;
                CancelPress();
            };
            owner.PreviewMouseMove+=(o,e)=>{
                if(down && dragging && !region.IsMouseCaptured && e.LeftButton==MouseButtonState.Pressed){
                    try{transfer=true;if(!region.CaptureMouse())CancelPress();}finally{transfer=false;}
                }
            };
            owner.PreviewKeyDown+=(o,e)=>{
                if(e.Key==System.Windows.Input.Key.Escape && down){
                    CancelPress();if(region.IsMouseCaptured)region.ReleaseMouseCapture();e.Handled=true;
                }
            };
            IsVisibleChanged+=(o,e)=>{if(!IsVisible){Stop();Reset();}else InvalidateVisual();};
            Unloaded+=(o,e)=>{Stop();Reset();};
        }
        void Reset(){
            inside=down=dragging=false;
            center.Reset(Middle(selection));lightX.Reset(center.x);lightY.Reset(H*.5);
            active.Reset(0);push.Reset(0);stretch.Reset(0);
        }
        internal void Animate(bool enabled){
            if(enabled==motion)return;
            motion=enabled;Stop();Reset();InvalidateVisual();
        }
        internal void Select(int next){
            selection=Math.Max(0,Math.Min(3,next));
            center.goal=Middle(selection);
            if(!motion || !IsVisible){Reset();InvalidateVisual();return;}
            if(!inside)lightX.goal=center.goal;
            Wake();
        }
        static double Limit(double t,double a,double b){return t<a?a:t>b?b:t;}
        internal void Track(Point p){
            if(!motion)return;
            bool visible=p.X>=0 && p.X<=W && p.Y>=0 && p.Y<=H;
            double x=Limit(p.X,2,W-2),y=Limit(p.Y,2,H-2);
            if(!inside && active.x<.006 && !down){lightX.Reset(x);lightY.Reset(y);}
            inside=visible;
            active.goal=visible?1:0;
            lightX.goal=x;lightY.goal=y;
            if(down){
                if(Math.Abs(p.X-originX)>5)dragging=true;
                if(dragging){
                    double goal=Limit(x,First,Middle(3));
                    center.goal=goal+.047*(x-goal);
                }
            }
            Wake();
        }
        internal void Press(Point p){
            if(!motion)return;
            down=true;dragging=false;originX=p.X;Track(p);push.goal=1;Wake();
        }
        internal int Release(Point p){
            bool choose=dragging && p.X>=0 && p.X<=W && p.Y>=-4 && p.Y<=H+4;
            CancelPress();
            if(!inside)Depart();
            return choose?(int)Limit(Math.Floor((p.X-3)/Pitch),0,3):-1;
        }
        void CancelPress(){
            dragging=down=false;push.goal=0;center.goal=Middle(selection);Wake();
        }
        internal void Depart(){
            inside=false;active.goal=0;
            if(!down)push.goal=0;
            Wake();
        }
        internal bool Step(double elapsed){
            double dt=Limit(elapsed,0,.064);
            bool more=center.Next(dt,dragging?20:22,dragging?53:32,.01);
            more|=lightX.Next(dt,14,76,.035);
            more|=lightY.Next(dt,14,63,.035);
            more|=active.Next(dt,13,32,.0016);
            more|=push.Next(dt,down?18:28,down?48:25,.0016);
            // Complete the approach with the trailing edge. Never flash a
            // second selection even when direction changes midway.
            stretch.goal=Limit(Math.Abs(center.v)/1950,0,1);
            more|=stretch.Next(dt,25,49,.0016);
            return more;
        }
        internal void Freeze(){Stop();}
        void Wake(){
            if(!motion || running || !IsVisible || !IsLoaded)return;
            last=Stopwatch.GetTimestamp();presentation=TimeSpan.MinValue;running=true;
            CompositionTarget.Rendering+=OnFrame;
        }
        void Stop(){
            if(!running)return;
            CompositionTarget.Rendering-=OnFrame;running=false;
        }
        void OnFrame(object sender,EventArgs args){
            if(!motion || !IsVisible || !IsLoaded){Stop();return;}
            var frame=args as RenderingEventArgs;
            if(frame!=null){
                if(presentation==frame.RenderingTime)return;
                presentation=frame.RenderingTime;
            }
            long now=Stopwatch.GetTimestamp();
            bool more=Step((now-last)/(double)Stopwatch.Frequency);last=now;
            InvalidateVisual();if(!more)Stop();
        }
        protected override void OnRender(DrawingContext c){
            if(SystemParameters.HighContrast){
                c.DrawRoundedRectangle(SystemColors.ControlBrush,new Pen(SystemColors.ActiveBorderBrush,1),new Rect(.5,1.5,W-1,H-3),17,17);
                c.DrawRoundedRectangle(SystemColors.HighlightBrush,null,new Rect(Middle(selection)-40,4,80,H-8),15,15);return;
            }
            var origin=PresentationSource.FromVisual(this);
            double scale=origin!=null && origin.CompositionTarget!=null?origin.CompositionTarget.TransformToDevice.M11:1;
            RenderPlate(Limit(scale,1.5,2.5));Painted++;
            c.DrawImage(bitmap,new Rect(0,0,W,H));
        }
    }
}