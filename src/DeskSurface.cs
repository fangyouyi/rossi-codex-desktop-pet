using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Threading;
using System.Windows.Shell;
using System.Windows.Automation;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Rectangle=System.Drawing.Rectangle;
using Pnt=System.Drawing.Point;
using Shape=System.Windows.Shapes.Path;
using InKey=System.Windows.Input.Key;

namespace Rossi
{
    // The library and notes use a normal input window on a separate STA. This
    // gives native IME, text selection and keyboard navigation without asking
    // the passive pet or its reminder windows to take keyboard focus.
    internal abstract class DeskSurface : Window
    {
        protected bool dark,animations;
        internal bool Effects{get{return animations;}}
        internal Brush TextColor{get{return fg;}}
        protected Brush fg,sub,dim,line,ink,raised,tint,chosen,warning,solid,onSolid,soft;
        protected Border Sheet;
        internal readonly DeskLight light;
        protected FrameworkElement segmented;
        protected bool Motion(bool eco){return !eco && !SystemParameters.HighContrast && SystemParameters.ClientAreaAnimation && (RenderCapability.Tier>>16)>0;}
        protected Grid Root;
        protected readonly bool fixture;
        protected readonly Dictionary<string,FrameworkElement> actions=new Dictionary<string,FrameworkElement>();
        internal IDictionary<string,FrameworkElement> Elements {get{return actions;}}
        internal FrameworkElement VisualRoot {get{return Sheet;}}
        protected ImageSource portrait;
        internal bool Frosted;
        protected double factor=1;
        static Brush B(string hex){
            var b=new SolidColorBrush((Color)ColorConverter.ConvertFromString("#"+hex));b.Freeze();return b;
        }
        protected Brush Tone(string day,string night){return B(dark?night:day);}
        protected static Thickness M(double l,double t=0,double r=0,double b=0){return new Thickness(l,t,r,b);}
        protected static Duration Ms(double d){return new Duration(TimeSpan.FromMilliseconds(d));}
        protected static Grid GridOf(string columns,string rows){
            var g=new Grid();
            foreach(string n in columns.Split(' '))g.ColumnDefinitions.Add(new ColumnDefinition{Width=Unit(n)});
            foreach(string n in rows.Split(' '))g.RowDefinitions.Add(new RowDefinition{Height=Unit(n)});
            return g;
        }
        static GridLength Unit(string s){return s=="*"?new GridLength(1,GridUnitType.Star):s=="A"?GridLength.Auto:new GridLength(Int32.Parse(s));}
        protected static T Put<T>(Panel p,T child,int c=0,int r=0) where T:FrameworkElement{
            Grid.SetColumn(child,c);Grid.SetRow(child,r);p.Children.Add(child);return child;
        }
        protected static T Place<T>(T view,HorizontalAlignment h,VerticalAlignment v) where T:FrameworkElement{
            view.HorizontalAlignment=h;view.VerticalAlignment=v;return view;
        }
        protected static StackPanel Row(){return new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};}
        protected static Border Box(Brush paint,double radius,UIElement content=null){
            return new Border{Background=paint,CornerRadius=new CornerRadius(radius),Child=content,SnapsToDevicePixels=true};
        }
        protected static Border Rule(Brush paint,bool vertical=false){
            return vertical?new Border{Width=1,Background=paint}:new Border{Height=1,Background=paint};
        }
        protected TextBlock Txt(string value,double size=13,Brush color=null,bool bold=false){
            return new TextBlock{Text=value??"",Foreground=color??fg,FontSize=size,FontWeight=bold?FontWeights.SemiBold:FontWeights.Normal,
                VerticalAlignment=VerticalAlignment.Center,TextTrimming=TextTrimming.CharacterEllipsis,TextWrapping=TextWrapping.NoWrap};
        }
        protected Border Face(double width,double height){
            var a=new Image{Source=portrait,Stretch=Stretch.Uniform,Width=width,Height=height};
            RenderOptions.SetBitmapScalingMode(a,BitmapScalingMode.HighQuality);
            return Box(Brushes.Transparent,0,a);
        }
        protected new UIElement Icon(string name,Brush color,double size=16){
            string path;
            switch(name){
                case "up":path="M5 15L12 8L19 15";break;
                case "play":path="M7 4L20 12L7 20Z";break;
                case "pause":path="M8 5V19M16 5V19";break;
                case "stop":path="M6 6H18V18H6Z";break;
                case "skip":path="M5 5L15 12L5 19ZM19 5V19";break;
                case "grip":path="M4 20L20 4M12 20L20 12";break;
                case "monitor":path="M5 4H19Q21 4 21 6V15Q21 17 19 17H5Q3 17 3 15V6Q3 4 5 4ZM12 17V21M8 21H16";break;
                case "plus":path="M12 5V19M5 12H19";break;
                case "minus":path="M5 12H19";break;
                case "x":path="M6 6L18 18M18 6L6 18";break;
                case "arrow":path="M9 5L16 12L9 19";break;
                case "prev":path="M15 5L8 12L15 19";break;
                case "down":path="M5 9L12 16L19 9";break;
                case "check":path="M4 12L10 18L20 6";break;
                case "pin":path="M15 3L21 9M16 4L9 8L5 8L16 19L16 15L20 8M10 14L3 21";break;
                case "unpin":path="M15 3L21 9M16 4L12 6M6 8L16 18M16 13L20 8M10 14L3 21M3 3L21 21";break;
                case "gear":path="M10 2H14L15 4.6L17 5.6L19.7 5.2L21.7 8.7L19.8 11V13L21.7 15.3L19.7 18.8L17 18.4L15 19.4L14 22H10L9 19.4L7 18.4L4.3 18.8L2.3 15.3L4.2 13V11L2.3 8.7L4.3 5.2L7 5.6L9 4.6Z M15.4 12A3.4 3.4 0 1 1 8.6 12A3.4 3.4 0 1 1 15.4 12";break;
                case "star":path="M12 2.7L15 8.8L21.7 9.7L16.8 14.4L18 21L12 17.9L6 21L7.2 14.4L2.3 9.7L9 8.8Z";break;
                case "all":path="M4 4H20V20H4Z M4 9H20M9 9V20";break;
                case "tag":path="M3 4Q3 3 4 3H12L21 12L12 21L3 12Z M8.4 7.8A.6 .6 0 1 1 7.2 7.8A.6 .6 0 1 1 8.4 7.8";break;
                case "hash":path="M10 4L7 20M17 4L14 20M4 9H21M3 15H20";break;
                case "edit":path="M5 14L16 3Q17 2 18 3L21 6Q22 7 21 8L10 19L3 21Z M14 5L19 10";break;
                case "search":path="M17.6 10.5A7.1 7.1 0 1 1 3.4 10.5A7.1 7.1 0 1 1 17.6 10.5M15.8 15.8L21 21";break;
                case "note":path="M5 3H19Q21 3 21 5V14L14 21H5Q3 21 3 19V5Q3 3 5 3ZM14 21V14H21M8 8H16M8 12H12";break;
                case "paste":path="M9 5H6Q4 5 4 7V19Q4 21 6 21H18Q20 21 20 19V7Q20 5 18 5H15 M9 2.8H15V7H9Z M8 12H16M8 16H13";break;
                case "copy":path="M11 8H19Q21 8 21 10V19Q21 21 19 21H11Q9 21 9 19V10Q9 8 11 8ZM15 4.6Q15 3 13 3H5Q3 3 3 5V14Q3 16 5.5 16";break;
                case "chat":path="M8 20L4 22L4.9 17Q2 14 2.5 10Q3 3 12 3Q21.5 3 21.5 11.5Q21.5 20 12 20Z M8 11.5H16M12 7.5V15.5";break;
                case "trash":path="M3 6H21M9 6V3H15V6 M5.5 6L7 21H17L18.5 6 M10 10V17M14 10V17";break;
                case "calendar":path="M5 5H19Q21 5 21 7V19Q21 21 19 21H5Q3 21 3 19V7Q3 5 5 5ZM8 3V7M16 3V7M3 10H21M8 15H10";break;
                case "repeat":path="M4 10V8Q4 6 7 6H19M16 3L19 6L16 9 M20 14V16Q20 18 17 18H5 M8 15L5 18L8 21";break;
                case "clock":path="M21 12A9 9 0 1 1 3 12A9 9 0 1 1 21 12M12 7V12L16 14";break;
                case "bell":path="M4 17Q6 15 6 10Q6 4 12 4Q18 4 18 10Q18 15 20 17ZM10 20Q12 22 14 20";break;
                default:path="M6 12H18";break;
            }
            var c=new Canvas{Width=24,Height=24};
            c.Children.Add(new Shape{Data=Geometry.Parse(path),Stroke=color,StrokeThickness=1.78,StrokeLineJoin=PenLineJoin.Round,StrokeEndLineCap=PenLineCap.Round,StrokeStartLineCap=PenLineCap.Round,Fill=(name=="star" && color==warning) || name=="play" || name=="stop"?color:null});
            return new Viewbox{Width=size,Height=size,Child=c,VerticalAlignment=VerticalAlignment.Center};
        }
        protected void PaintTheme(bool isDark){
            dark=isDark;fg=Tone("282725","F6F4F0");sub=Tone("63615E","C4C2BD");dim=Tone("7C7974","A6A39D");
            line=Tone("170C0905","20FFFFFF");ink=Tone("0C2F2215","12FFFFFF");raised=Tone("E6FFFFFF","15FFFFFF");tint=Tone("5FFFFFFF","0BFFFFFF");
            chosen=Tone("F8FFFFFF","24FFFFFF");warning=Tone("B3382D","FF9789");soft=Tone("15C6422D","22F38A72");
            solid=Tone("302F2D","F1F0EC");onSolid=Tone("FFFFFF","282723");
            Foreground=fg;
            if(Sheet!=null)SetGlass();
        }
        protected Brush Wash(Brush top,Brush bottom,double angle=90){
            var paint=new LinearGradientBrush(((SolidColorBrush)top).Color,((SolidColorBrush)bottom).Color,angle);
            paint.Freeze();return paint;
        }
        protected Border TaskMark(bool done,bool late,double size){
            if(done){
                var check=new ButtonGlass(this,dark,LensKind.Primary,size*.5,Icon("check",fg,size*.74));
                check.Width=check.Height=size;check.HorizontalAlignment=HorizontalAlignment.Center;
                check.VerticalAlignment=VerticalAlignment.Center;return check;
            }
            return new Border{Width=size,Height=size,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center,
                BorderBrush=late?warning:dim,BorderThickness=new Thickness(1.16),CornerRadius=new CornerRadius(size*.5)};
        }
        protected void Lip(Border box){
            // Preserve content insets. The lens draws its own rim.
            box.BorderThickness=new Thickness(.85);
        }
        protected void SetGlass(){
            Sheet.Background=Frosted?Wash(Tone("B8F9F8F6","AB343432"),Tone("C4F0EFEC","BC222220"),116)
                :Wash(Tone("F5F4F1","30302E"),Tone("EAE9E6","242422"),116);
            Sheet.BorderBrush=Wash(Tone("F7FFFFFF","49FFFFFF"),Tone("507A7773","1FFFFFFF"),112);
        }
        protected DeskSurface(bool isDark,bool test,bool eco,ImageSource image){
            fixture=test;portrait=image;
            animations=Motion(eco);
            WindowStyle=WindowStyle.None;ResizeMode=ResizeMode.NoResize;ShowInTaskbar=false;
            WindowStartupLocation=WindowStartupLocation.Manual;ShowActivated=!test;Left=-10000;Top=-10000;
            Background=Brushes.Transparent;
            FontFamily=new FontFamily("Microsoft YaHei UI, Segoe UI");FontSize=13;UseLayoutRounding=true;SnapsToDevicePixels=true;
            TextOptions.SetTextFormattingMode(this,TextFormattingMode.Display);
            TextOptions.SetTextRenderingMode(this,TextRenderingMode.Grayscale);
            PaintTheme(isDark);
            Root=new Grid();
            var stack=new Grid{ClipToBounds=true};stack.Children.Add(Root);
            light=Put(stack,new DeskLight(Root));
            Sheet=Box(Brushes.Transparent,0,stack);
            PreviewMouseMove+=(o,e)=>{
                if(!animations || e.LeftButton!=MouseButtonState.Released)return;
                if(segmented!=null && segmented.IsMouseOver){if(light.IsVisible)light.Clear();return;}
                light.Sweep(e.GetPosition(Root),dark);
            };
            MouseLeave+=(o,e)=>light.Clear();
            PreviewMouseLeftButtonDown+=(o,e)=>light.Clear();
            PreviewMouseWheel+=(o,e)=>light.Clear();
            SizeChanged+=(o,e)=>light.Clear();
            IsVisibleChanged+=(o,e)=>{if(!IsVisible)light.Clear();};
            Sheet.BorderThickness=new Thickness(1);
            SetGlass();Content=Sheet;
            WindowChrome.SetWindowChrome(this,new WindowChrome{
                CaptionHeight=0,CornerRadius=new CornerRadius(0),GlassFrameThickness=new Thickness(-1),ResizeBorderThickness=new Thickness(0),UseAeroCaptionButtons=false});
            SourceInitialized+=(o,e)=>{
                var handle=new WindowInteropHelper(this).Handle;
                var source=HwndSource.FromHwnd(handle);
                if(source!=null && source.CompositionTarget!=null)source.CompositionTarget.BackgroundColor=Colors.Transparent;
                ApplyMaterial(eco);
            };
            // Compact neutral scrollbar. Framework focus and IME behavior are left intact.
            var res=(ResourceDictionary)XamlReader.Parse(@"<ResourceDictionary xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'>
              <Style TargetType='{x:Type ScrollBar}'><Setter Property='Width' Value='7'/><Setter Property='MinWidth' Value='7'/>
              <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='{x:Type ScrollBar}'>
               <Grid Background='Transparent'><Track Name='PART_Track' IsDirectionReversed='True' Orientation='Vertical'>
                <Track.DecreaseRepeatButton><RepeatButton Command='ScrollBar.PageUpCommand' Opacity='0'/></Track.DecreaseRepeatButton>
                <Track.Thumb><Thumb MinHeight='18'><Thumb.Template><ControlTemplate TargetType='{x:Type Thumb}'><Border Background='#806E6D6A' CornerRadius='3' Margin='1,0'/></ControlTemplate></Thumb.Template></Thumb></Track.Thumb>
                <Track.IncreaseRepeatButton><RepeatButton Command='ScrollBar.PageDownCommand' Opacity='0'/></Track.IncreaseRepeatButton>
               </Track></Grid></ControlTemplate></Setter.Value></Setter></Style></ResourceDictionary>");
            Resources.MergedDictionaries.Add(res);
        }
        protected void AllowResize(){
            ResizeMode=ResizeMode.CanResize;
            WindowChrome.GetWindowChrome(this).ResizeBorderThickness=new Thickness(6);
        }
        internal void ApplyMaterial(bool eco){
            animations=Motion(eco);
            if(!animations)light.Clear();
            var h=new WindowInteropHelper(this).Handle;
            if(h==IntPtr.Zero)return;
            int mode=dark?1:0,radius=2,kind=eco?1:3;
            Win.DwmSetWindowAttribute(h,20,ref mode,4);
            Win.DwmSetWindowAttribute(h,33,ref radius,4);
            Frosted=Win.DwmSetWindowAttribute(h,38,ref kind,4)==0 && !eco && !SystemParameters.HighContrast;
            SetGlass();
        }
        protected void DragRegion(UIElement region){
            region.MouseLeftButtonDown+=(o,e)=>{
                if(e.Handled||fixture||e.LeftButton!=MouseButtonState.Pressed)return;
                var node=e.OriginalSource as DependencyObject;
                while(node!=null && node!=region){
                    if(node is ButtonBase || node is TextBoxBase)return;
                    if(!(node is Visual))return;
                    node=VisualTreeHelper.GetParent(node);
                }
                try{DragMove();}catch(InvalidOperationException){}
            };
        }
        protected Border Card(Brush brush,double r,UIElement body,double pad=0){
            var wrap=Box(brush,r,body);wrap.Padding=new Thickness(pad);return wrap;
        }
        protected Button ActionButton(string id,string name,UIElement child,Action invoke,Brush normal=null,double radius=10,bool unified=false,LensKind? style=null,bool day=false){
            LensKind kind=style??(normal==null?LensKind.Quiet:normal==solid?LensKind.Primary:
                normal==chosen || normal==soft?LensKind.Selected:LensKind.Soft);
            Border body=unified?Box(Brushes.Transparent,radius,child):new ButtonGlass(this,dark,kind,radius,child,day);
            var template=new ControlTemplate(typeof(Button)){VisualTree=new FrameworkElementFactory(typeof(ContentPresenter))};
            var btn=new GlassButton{Content=body,HorizontalContentAlignment=HorizontalAlignment.Stretch,VerticalContentAlignment=VerticalAlignment.Stretch,
                BorderThickness=new Thickness(0),Background=Brushes.Transparent,Cursor=Cursors.Hand,Template=template};
            if(id!=null)actions[id]=btn;
            AutomationProperties.SetName(btn,name);
            // Segmented controls own their shared light. All others bind a
            // local surface without changing native input or automation.
            if(!unified)((ButtonGlass)body).Bind(btn);
            btn.Click+=(o,e)=>{e.Handled=true;invoke();};
            return btn;
        }
        protected Button Tool(string id,string name,string icon,Action invoke,Brush color=null,double size=30,double symbol=16,Brush background=null){
            var button=ActionButton(id,name,Place((FrameworkElement)Icon(icon,color??sub,symbol),HorizontalAlignment.Center,VerticalAlignment.Center),invoke,background,size*.32);
            button.ToolTip=name;ToolTipService.SetInitialShowDelay(button,550);
            button.Width=button.Height=size;return button;
        }
        protected Button Launcher(string key,string name,Action run,bool small=false){
            var row=Row();row.HorizontalAlignment=HorizontalAlignment.Center;
            row.Children.Add(Icon("plus",sub,small?12:14));
            var text=Txt(name,small?11.15:12.5,fg,true);text.Margin=M(small?2:4);row.Children.Add(text);
            var b=ActionButton(key,"新建 "+name+" 对话",row,run,ink,small?10:12);
            b.Height=small?32:34;Lip((Border)b.Content);b.ToolTip="新建 "+name+" 对话";
            return b;
        }
        protected Button Btn(string id,string name,Action invoke,bool primary=false,string icon=null,double height=34){
            Brush color=fg;
            var row=Row();row.HorizontalAlignment=HorizontalAlignment.Center;row.Margin=M(14,0,14);
            if(icon!=null)row.Children.Add(Icon(icon,color,15));
            var label=Txt(name,12.5,color,primary);if(icon!=null)label.Margin=M(5);row.Children.Add(label);
            var b=ActionButton(id,name,row,invoke,primary?solid:ink,Math.Min(13,height/2));b.Height=height;
            if(primary)Lip((Border)b.Content);
            return b;
        }
        protected ScrollViewer Scroll(FrameworkElement content){
            return new ScrollViewer{Content=content,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,
                HorizontalContentAlignment=HorizontalAlignment.Stretch,PanningMode=PanningMode.VerticalOnly,Focusable=false};
        }
        protected TextBox Field(string id,string initial,string hint,int limit,bool multi=false){
            var f=new TextBox{Text=initial??"",BorderThickness=new Thickness(0),Background=Brushes.Transparent,Foreground=fg,SelectionBrush=dim,
                SelectionOpacity=.38,CaretBrush=fg,MaxLength=limit,Padding=M(0),AcceptsReturn=multi,AcceptsTab=false,FontSize=13.5,
                VerticalContentAlignment=multi?VerticalAlignment.Top:VerticalAlignment.Center,HorizontalContentAlignment=HorizontalAlignment.Stretch,
                TextWrapping=multi?TextWrapping.Wrap:TextWrapping.NoWrap,VerticalScrollBarVisibility=multi?ScrollBarVisibility.Auto:ScrollBarVisibility.Hidden,
                HorizontalScrollBarVisibility=ScrollBarVisibility.Hidden,IsUndoEnabled=true};
            if(multi)TextBlock.SetLineHeight(f,22);
            if(id!=null)actions[id]=f;
            AutomationProperties.SetName(f,hint);
            return f;
        }
        protected Border Input(TextBox field,string hint,bool search=false,Brush bg=null){
            var grid=GridOf(search?"24 *":"0 *","*");
            if(search)Put(grid,Place((FrameworkElement)Icon("search",dim,16),HorizontalAlignment.Left,VerticalAlignment.Center));
            var label=Put(grid,Txt(hint,13,dim),1);label.IsHitTestVisible=false;
            if(field.AcceptsReturn){label.VerticalAlignment=VerticalAlignment.Top;label.Margin=M(2,2);}
            Put(grid,field,1);
            label.Visibility=field.Text.Length==0?Visibility.Visible:Visibility.Hidden;
            field.TextChanged+=(o,e)=>label.Visibility=field.Text.Length==0?Visibility.Visible:Visibility.Hidden;
            var box=Box(bg??ink,11,grid);DeskLight.Shape(box);
            box.BorderThickness=new Thickness(1);box.BorderBrush=Brushes.Transparent;
            box.Padding=field.AcceptsReturn?M(11,10,8,9):M(11,0,8,0);
            field.GotKeyboardFocus+=(o,e)=>box.BorderBrush=Tone("574F4B44","65E7E5DC");
            field.LostKeyboardFocus+=(o,e)=>box.BorderBrush=Brushes.Transparent;
            box.MouseLeftButtonDown+=(o,e)=>{if(!field.IsKeyboardFocusWithin)field.Focus();};
            if(!field.AcceptsReturn)box.Height=36;
            return box;
        }
        protected void MoveIn(FrameworkElement view,double dx=0,double dy=6,int ms=148){
            if(!animations)return;
            var t=new TranslateTransform();view.RenderTransform=t;
            var curve=new CubicEase{EasingMode=EasingMode.EaseOut};
            if(dx!=0)t.BeginAnimation(TranslateTransform.XProperty,new DoubleAnimation(dx,0,Ms(ms)){EasingFunction=curve});
            if(dy!=0)t.BeginAnimation(TranslateTransform.YProperty,new DoubleAnimation(dy,0,Ms(ms)){EasingFunction=curve});
            view.BeginAnimation(OpacityProperty,new DoubleAnimation(.28,1,Ms(ms*.83)){EasingFunction=curve});
        }
        protected void PresentNear(Rectangle area,Pnt foot,float dpi,double width,double height,int avoid,int? left=null,int? top=null){
            double availW=Math.Max(100,area.Width/dpi-20),availH=Math.Max(100,area.Height/dpi-20);
            if(ResizeMode==ResizeMode.CanResize){
                width=Math.Max(620,Math.Min(width,availW));
                height=Math.Max(440,Math.Min(height,availH));
            }
            factor=Math.Max(.35,Math.Min(1,Math.Min(availW/width,availH/height)));
            if(ResizeMode==ResizeMode.CanResize){
                MinWidth=620*factor;MinHeight=440*factor;
            }
            Width=width*factor;Height=height*factor;
            Sheet.LayoutTransform=new ScaleTransform(factor,factor);
            int w=(int)Math.Round(Width*dpi),h=(int)Math.Round(Height*dpi),gap=(int)(10*dpi);
            int x=left??(foot.X+avoid+w+gap<area.Right?foot.X+avoid:foot.X-avoid-w);
            int y=top??(foot.Y-h+gap);
            x=Math.Max(area.Left+gap,Math.Min(x,area.Right-w-gap));y=Math.Max(area.Top+gap,Math.Min(y,area.Bottom-h-gap));
            var handle=new WindowInteropHelper(this).EnsureHandle();
            Win.SetWindowPos(handle,IntPtr.Zero,x,y,w,h,0x0014);
            Show();
            Win.SetWindowPos(handle,IntPtr.Zero,x,y,w,h,0x0014);
            if(!fixture && ShowActivated)Activate();
        }
    }
}
