using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Diagnostics;

namespace Rossi
{
    // One small composited specular patch per open window. No screen reads,
    // unbounded visual walks, timer or CompositionTarget.Rendering hook.
    internal sealed class DeskLight:FrameworkElement
    {
        readonly Grid root;
        readonly List<Border> targets=new List<Border>(5);
        static readonly double[] samples={0,-22,22};
        static readonly DependencyProperty ShapedProperty=DependencyProperty.RegisterAttached(
            "Shaped",typeof(bool),typeof(DeskLight),new PropertyMetadata(false));
        static readonly Point center=new Point(84,63);
        readonly TranslateTransform origin=new TranslateTransform();
        Point at;
        bool night;
        long moved;
        Pen rim,bleed;
        Brush spec;
        public DeskLight(Grid surface){
            root=surface;Width=2*center.X;Height=2*center.Y;
            IsHitTestVisible=false;
            HorizontalAlignment=HorizontalAlignment.Left;VerticalAlignment=VerticalAlignment.Top;
            RenderTransform=origin;ClipToBounds=true;
            Visibility=Visibility.Hidden;
        }
        static Brush Mood(byte r,byte g,byte b,byte alpha,double radiusX,double radiusY){
            var brush=new RadialGradientBrush(Color.FromArgb(alpha,r,g,b),Color.FromArgb(0,r,g,b)){
                MappingMode=BrushMappingMode.Absolute,Center=center,GradientOrigin=center,RadiusX=radiusX,RadiusY=radiusY};
            brush.Freeze();return brush;
        }
        void Palette(bool ink){
            night=ink;
            rim=new Pen(ink?Mood(255,252,247,180,82,60):Mood(255,255,255,255,83,61),1.25);
            bleed=new Pen(ink?Mood(255,247,234,23,67,54):Mood(115,100,87,19,70,52),4.2);
            spec=ink?Mood(255,252,250,16,82,60):Mood(255,255,255,99,82,60);
            rim.Freeze();bleed.Freeze();
        }
        public static void Shape(Border glass){glass.SetValue(ShapedProperty,true);}
        internal void Clear(){
            Visibility=Visibility.Hidden;targets.Clear();moved=0;
        }
        internal void Sweep(Point p,bool dark,bool immediate=false){
            long time=Stopwatch.GetTimestamp();
            if(!immediate && moved!=0 && (time-moved)*48<Stopwatch.Frequency)return;
            moved=time;
            if(!immediate && (p-at).LengthSquared<1 && IsVisible && dark==night)return;
            if(rim==null || dark!=night)Palette(dark);
            at=p;origin.X=p.X-center.X;origin.Y=p.Y-center.Y;
            targets.Clear();
            // Sample the current control and just its immediate neighbours.
            foreach(double y in samples)foreach(double x in samples){
                var node=root.InputHitTest(new Point(p.X+x,p.Y+y)) as Visual;
                while(node!=null && node!=root){
                    if(node is ButtonGlass)break;
                    var b=node as Border;
                    if(b!=null && (bool)b.GetValue(ShapedProperty)){
                        if(!targets.Contains(b) && b.IsVisible)targets.Add(b);
                        break;
                    }
                    node=VisualTreeHelper.GetParent(node) as Visual;
                }
            }
            Visibility=targets.Count==0?Visibility.Hidden:Visibility.Visible;
            InvalidateVisual();
        }
        protected override void OnRender(DrawingContext canvas){
            foreach(var layer in targets){
                if(!root.IsAncestorOf(layer) || !layer.IsVisible)continue;
                var p=layer.TranslatePoint(new Point(0,0),root);
                var rect=new Rect(p.X-origin.X+.6,p.Y-origin.Y+.6,Math.Max(0,layer.ActualWidth-1.2),Math.Max(0,layer.ActualHeight-1.2));
                double r=layer.CornerRadius.TopLeft;
                DependencyObject up=layer;
                bool clip=false;
                while(up!=root && up!=null){
                    if(up is ScrollContentPresenter){
                        var view=(ScrollContentPresenter)up;
                        var q=view.TranslatePoint(new Point(0,0),root);
                        canvas.PushClip(new RectangleGeometry(new Rect(q.X-origin.X,q.Y-origin.Y,view.ActualWidth,view.ActualHeight)));
                        clip=true;break;
                    }
                    up=VisualTreeHelper.GetParent(up);
                }
                canvas.DrawRoundedRectangle(null,bleed,rect,r,r);
                canvas.DrawRoundedRectangle(spec,rim,rect,r,r);
                if(clip)canvas.Pop();
            }
        }
    }
}
