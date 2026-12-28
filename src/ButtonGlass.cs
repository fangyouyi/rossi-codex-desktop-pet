using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;

namespace Rossi {
    // Preserve the native WPF button: access keys, keyboard, automation,
    // capture cancellation and the full target area do not move with the glass.
    internal sealed class GlassButton:Button {
        protected override void OnPropertyChanged(DependencyPropertyChangedEventArgs e){
            base.OnPropertyChanged(e);
            if(e.Property==ButtonBase.IsPressedProperty){
                var surface=Content as ButtonGlass;
                if(surface!=null)surface.Press((bool)e.NewValue);
            }
        }
    }
    internal sealed class ButtonGlass:Border {
        [ThreadStatic] static LensCache<BitmapSource> cache;
        static BitmapSource Tile(LensKey k){
            var b=BitmapSource.Create(k.W,k.H,96,96,PixelFormats.Pbgra32,null,LensOptics.Bake(k),4*k.W);
            b.Freeze();return b;
        }
        internal static int Pixels{get{return cache==null?0:cache.Pixels;}}
        internal static int Cached{get{return cache==null?0:cache.Count;}}
        readonly DeskSurface host;
        readonly bool night;
        LensKind type;
        readonly bool day;
        Spring horizontal,vertical,light,depth,choice;
        bool running,hovered,keyboard,related;
        long previous;
        TimeSpan presented;
        internal bool Listening {get{return running;}}
        internal bool SharedLight;
        internal double Intensity{get{return light==null?0:light.Value;}}
        internal double Pressure{get{return depth==null?0:depth.Value;}}
        internal double Position{get{return choice==null?0:choice.Value;}}
        internal LensKind Kind{get{return type;}set{if(type!=value){type=value;InvalidateVisual();}}}
        internal ButtonGlass(DeskSurface owner,bool dark,LensKind kind,double radius,UIElement content=null,bool isDay=false) {
            host=owner;night=dark;type=kind;day=isDay;
            Child=content;CornerRadius=new CornerRadius(radius);
            Background=Brushes.Transparent;
            RenderOptions.SetBitmapScalingMode(this,BitmapScalingMode.Linear);
            IsVisibleChanged+=(o,e)=>{if(!IsVisible)Reset();else InvalidateVisual();};
            Unloaded+=(o,e)=>Reset();
        }
        void Init(){
            if(light!=null)return;
            horizontal=new Spring(53,.94,.07);vertical=new Spring(53,.94,.07);
            light=new Spring(35,.94,.002);depth=new Spring(43,.75,.002);
        }
        internal void Bind(FrameworkElement owner){
            owner.MouseEnter+=(o,e)=>Track(e.GetPosition(this));
            owner.PreviewMouseMove+=(o,e)=>{if(owner.IsMouseOver)Track(e.GetPosition(this));};
            owner.MouseLeave+=(o,e)=>Depart();
            owner.IsEnabledChanged+=(o,e)=>{if(!owner.IsEnabled)Reset();};
            owner.GotKeyboardFocus+=(o,e)=>{
                if(!owner.IsMouseOver || Keyboard.IsKeyDown(System.Windows.Input.Key.Tab)){keyboard=true;Start();}
            };
            owner.LostKeyboardFocus+=(o,e)=>{if(keyboard){keyboard=false;Start();}};
        }
        internal void Pair(FrameworkElement hit,bool second){
            Init();choice=new Spring(29,.84,.001);choice.Snap(second?1:0);
            Bind(hit);
            hit.PreviewMouseLeftButtonDown+=(o,e)=>Press(true);
            hit.PreviewMouseLeftButtonUp+=(o,e)=>Press(false);
            hit.LostMouseCapture+=(o,e)=>Press(false);
            hit.PreviewKeyDown+=(o,e)=>{if(e.Key==System.Windows.Input.Key.Space)Press(true);};
            hit.PreviewKeyUp+=(o,e)=>{if(e.Key==System.Windows.Input.Key.Space)Press(false);};
            hit.LostKeyboardFocus+=(o,e)=>Press(false);
        }
        internal void Slide(bool second){choice.Goal=second?1:0;Start();}
        internal void Related(bool active){
            if(related==active)return;
            related=active;Start();
        }
        internal void Track(Point point){
            if(!IsEnabled || SharedLight)return;
            Init();
            bool fresh=!hovered && light.Value<.005;
            hovered=true;
            double x=Math.Max(0,Math.Min(ActualWidth,point.X)),y=Math.Max(0,Math.Min(ActualHeight,point.Y));
            if(!host.Effects){x=ActualWidth*.5;y=ActualHeight*.5;}
            if(fresh){horizontal.Snap(x);vertical.Snap(y);}
            else if(Math.Abs(x-horizontal.Goal)<.15 && Math.Abs(y-vertical.Goal)<.15 && light.Goal==1)return;
            horizontal.Goal=x;vertical.Goal=y;Start();
        }
        internal void Depart(){if(hovered){hovered=false;Start();}}
        internal void Press(bool down){
            Init();
            if(!hovered){horizontal.Snap(ActualWidth*.5);vertical.Snap(ActualHeight*.5);}
            depth.Goal=down?1:0;Start();
        }
        void Reset(){
            Stop();hovered=keyboard=related=false;
            if(light!=null){light.Snap(0);depth.Snap(0);}
            if(choice!=null)choice.Snap(choice.Goal);
            InvalidateVisual();
        }
        void Start(){
            Init();
            light.Goal=hovered?1:keyboard?.80:related?.55:0;
            if(!host.Effects || !IsVisible || !IsLoaded){
                Stop();Step(2);InvalidateVisual();return;
            }
            if(running || !Moving)return;
            previous=Stopwatch.GetTimestamp();presented=TimeSpan.MinValue;
            running=true;CompositionTarget.Rendering+=Frame;
        }
        void Stop(){
            if(!running)return;
            running=false;CompositionTarget.Rendering-=Frame;
        }
        void Frame(object sender,EventArgs e) {
            var now=((RenderingEventArgs)e).RenderingTime;
            if(presented==now)return;presented=now;
            long time=Stopwatch.GetTimestamp();
            double dt=(double)(time-previous)/Stopwatch.Frequency;previous=time;
            Step(host.Effects && IsVisible?dt:2);
        }
        bool Moving{get{return horizontal.Moving || vertical.Moving || light.Moving || depth.Moving || (choice!=null && choice.Moving);}}
        internal void Step(double dt){
            Init();
            horizontal.Advance(dt);vertical.Advance(dt);light.Advance(dt);depth.Advance(dt);
            if(choice!=null)choice.Advance(dt);
            if(!Moving)Stop();
            InvalidateVisual();
        }
        static RadialGradientBrush Lamp(Point at,byte alpha,double size,double height){
            var c=Color.FromArgb(alpha,255,254,250);
            var brush=new RadialGradientBrush(c,Color.FromArgb(0,255,254,250)){
                Center=at,GradientOrigin=at,RadiusX=size,RadiusY=height,MappingMode=BrushMappingMode.Absolute};
            brush.Freeze();return brush;
        }
        static void Draw(DrawingContext dc,Rect rect,double r,double dpi,bool dark,LensKind style){
            if(cache==null)cache=new LensCache<BitmapSource>(1280*1024,Tile);
            // Bound the raster even on very large monitors and resized cards.
            double scale=Math.Min(dpi,Math.Sqrt(360000/(rect.Width*rect.Height)));
            var key=new LensKey(rect.Width,rect.Height,r,scale,dark,style);
            double px=rect.Width*key.Pad/(key.W-key.Pad*2),py=rect.Height*key.Pad/(key.H-key.Pad*2);
            rect.Inflate(px,py);dc.DrawImage(cache.Get(key),rect);
        }
        protected override void OnRender(DrawingContext dc){
            double w=ActualWidth,h=ActualHeight;
            if(w<=1 || h<=1)return;
            var rect=new Rect(0,0,w,h);
            dc.DrawRectangle(Brushes.Transparent,null,rect);
            double power=Math.Max(0,Math.Min(1,Intensity)),press=Pressure;
            if((type==LensKind.Quiet || type==LensKind.Inset) && power<=0 && press<=0 && !keyboard)return;
            var source=PresentationSource.FromVisual(this);
            double dpi=source==null||source.CompositionTarget==null?1:source.CompositionTarget.TransformToDevice.M11;
            if(day){
                double side=Math.Min(33,Math.Min(w,h));
                rect=new Rect((w-side)/2,(h-side)/2,side,side);
            }
            if(choice!=null){
                Draw(dc,rect,h/2,dpi,night,LensKind.Rail);
                double dx=(w-6)*.5;
                double stretch=Math.Min(5,Math.Abs(choice.Velocity)*.57);
                double left=Math.Max(1,Math.Min(w-dx-1,3+dx*choice.Value));
                rect=new Rect(left,3,dx,h-6);
                rect.Inflate(Math.Min(stretch,Math.Min(left-1,w-1-rect.Right)),-stretch*.065);
            }
            bool wide=type==LensKind.Card || h>52;
            double radius=wide?Math.Min(CornerRadius.TopLeft,rect.Height/2):rect.Height/2;
            if(SystemParameters.HighContrast){
                dc.DrawRoundedRectangle(null,new Pen(host.TextColor,keyboard || hovered || type==LensKind.Selected?2:1),rect,radius,radius);
                return;
            }
            bool quiet=type==LensKind.Quiet || type==LensKind.Inset;
            if(quiet)dc.PushOpacity(Math.Min(1,.86*power+Math.Max(0,press)*.27));
            if(Math.Abs(press)>.0001){
                double dx=Math.Min(2,rect.Width*.024)*press,dy=Math.Min(1.3,rect.Height*.033)*press;
                var small=rect;small.Inflate(-dx,-dy);small.Offset(0,dy*.52);
                dc.PushTransform(new ScaleTransform(small.Width/rect.Width,small.Height/rect.Height,rect.X+.5*rect.Width,rect.Y+.76*rect.Height));
            }
            if(type!=LensKind.Inset)Draw(dc,rect,radius,dpi,night,quiet?LensKind.Soft:type);
            if(power>.001 || press>.001){
                double u=horizontal==null || !hovered && keyboard?w*.5:horizontal.Value;
                double v=vertical==null || !hovered && keyboard?h*.5:vertical.Value;
                var pt=new Point(u,v);
                double strength=Math.Min(1,Math.Max(0,power+press*.15));
                double width=Math.Min(98,Math.Max(32,rect.Width*.68));
                var border=rect;border.Inflate(-.68,-.68);
                double rr=Math.Max(.1,radius-.68);
                if(choice!=null){
                    dc.DrawRoundedRectangle(Lamp(pt,(byte)(strength*(night?28:106)),72,42),
                        new Pen(Lamp(pt,(byte)(strength*137),64,35),1.05),new Rect(.6,.6,w-1.2,h-1.2),h*.5,h*.5);
                }
                var haze=Lamp(pt,(byte)(strength*(night?26:100)),width,52);
                var rim=Lamp(pt,(byte)(strength*(night?178:242)),width*.84,40);
                var reflected=Lamp(new Point(u,rect.Top+rect.Bottom-v),(byte)(strength*(night?48:120)),width*.60,44);
                dc.DrawRoundedRectangle(haze,new Pen(rim,1.13),border,rr,rr);
                dc.DrawRoundedRectangle(null,new Pen(reflected,1.8),border,rr,rr);
                if(press>.001){
                    dc.PushOpacity(Math.Min(1,press)*(night?.072:.061));
                    dc.DrawRoundedRectangle(Brushes.Black,null,border,rr,rr);dc.Pop();
                }
            }
            if(Math.Abs(press)>.0001)dc.Pop();
            if(quiet)dc.Pop();
            if(keyboard){
                var focus=rect;focus.Inflate(-1.3,-1.3);
                dc.PushOpacity(.63);
                dc.DrawRoundedRectangle(null,new Pen(host.TextColor,1.2),focus,Math.Max(0,radius-1),Math.Max(0,radius-1));
                dc.Pop();
            }
        }
    }
}
