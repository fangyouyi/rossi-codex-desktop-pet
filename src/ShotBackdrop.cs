using System;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace Rossi
{
    internal sealed partial class ShotEditor
    {
        Rectangle TipBox(Rectangle monitor)
        {
            int width=Math.Min(monitor.Width-24,Px(500));
            return new Rectangle(monitor.X+(monitor.Width-width)/2,monitor.Bottom-Px(65),width,Px(38));
        }
        readonly ShotFrame.Overlay hoverOverlay=new ShotFrame.Overlay();
        ShotFrame.Overlay OverlayBounds(Rectangle view)
        {
            if(Pixels(canvas)<2800000 || selected || gesture!=Gesture.None || longImage!=null || help || picking || reading || hideBar ||
               label!=null || draft!=null || chosen!=null || Document.HasMarks || !String.IsNullOrEmpty(notice))return null;
            var overlay=hoverOverlay;
            overlay.Pad=Math.Max(Px(6),Document.Radius+4);
            overlay.Goal=animating && pointerTween?View:Rectangle.Empty;
            overlay.CuePad=CuePad;
            overlay.SizeTag=Rectangle.Inflate(SizeBox(view),4,4);
            overlay.Tip=Rectangle.Inflate(TipBox(MonitorAt(pointer)),4,4);
            overlay.Lens=prefs.ShotLoupe?Rectangle.Inflate(LoupeBox(pointer),7,7):Rectangle.Empty;
            return overlay;
        }
    }

    internal sealed partial class ShotFrame
    {
        internal sealed class Overlay
        {
            internal Rectangle SizeTag,Tip,Lens;
            internal Rectangle Goal;
            internal int Pad,CuePad;
        }
        internal static Rectangle CueBounds(Rectangle r,int pad,int i)
        {
            return new Rectangle(((i&1)==0?r.Left:r.Right)-pad,((i&2)==0?r.Top:r.Bottom)-pad,pad*2,pad*2);
        }
        // Large hover changes often alternate between a small row and an
        // almost full-screen window. Present the unmarked centre directly
        // from the frozen DIB. The other DIB retains its dim background;
        // 'occupied' conservatively bounds anything no longer known dim.
        Region occupied;
        Rectangle touched;
        void ResetBackdrop()
        {
            if(occupied!=null){occupied.Dispose();occupied=null;}
            touched=Rectangle.Empty;
        }
        void SimpleChange(Rectangle clip,Rectangle view,Overlay ui,bool full)
        {
            if(ui==null){ResetBackdrop();return;}
            if(!full){
                if(occupied!=null)touched=touched.IsEmpty?clip:Rectangle.Union(touched,clip);
                return;
            }
            ResetBackdrop();
            occupied=new Region(Rectangle.Inflate(view,ui.Pad,ui.Pad));
            if(!ui.Goal.IsEmpty)for(int i=0;i<4;i++)occupied.Union(CueBounds(ui.Goal,ui.CuePad,i));
            occupied.Union(ui.SizeTag);occupied.Union(ui.Tip);
            if(!ui.Lens.IsEmpty)occupied.Union(ui.Lens);
        }
        static bool LargeChange(Rectangle r,RectangleF[] parts)
        {
            const int threshold=890000;
            if((long)r.Width*r.Height<threshold)return false;
            if(parts==null)return true;
            double area=0;
            foreach(var p in parts)area+=p.Width*p.Height;
            return area>=threshold;
        }
        void ComposeMask(Rectangle clip,Region damage,Rectangle view,Overlay ui,out RectangleF[] front,out RectangleF[] back)
        {
            if(occupied==null)occupied=new Region(new Rectangle(Point.Empty,Size));
            if(!touched.IsEmpty){occupied.Union(touched);touched=Rectangle.Empty;}
            var centre=Rectangle.Inflate(view,-ui.Pad,-ui.Pad);
            if(centre.Width<1 || centre.Height<1)centre=Rectangle.Empty;
            using(var identity=new Matrix())
            using(var raw=new Region(centre))
            using(var background=damage==null?new Region(clip):damage.Clone())
            using(var chrome=new Region(Rectangle.Inflate(view,ui.Pad,ui.Pad))){
                raw.Exclude(ui.Tip);raw.Exclude(ui.SizeTag);chrome.Union(ui.Tip);chrome.Union(ui.SizeTag);
                if(!ui.Lens.IsEmpty){raw.Exclude(ui.Lens);chrome.Union(ui.Lens);}
                if(!ui.Goal.IsEmpty)for(int i=0;i<4;i++){
                    var mark=CueBounds(ui.Goal,ui.CuePad,i);
                    if(mark.IntersectsWith(centre))raw.Exclude(mark);
                    if(!view.Contains(mark))chrome.Union(mark);
                }
                raw.Intersect(background);
                background.Exclude(raw);
                front=raw.GetRegionScans(identity);back=background.GetRegionScans(identity);
                chrome.Intersect(background);
                using(var restore=occupied.Clone()){
                    restore.Intersect(background);
                    restore.Union(chrome);
                    foreach(var part in restore.GetRegionScans(identity))Patch(Rectangle.Round(part),view);
                }
                occupied.Exclude(background);
                occupied.Union(chrome);
                // GDI+ otherwise retains the entire history of unions and
                // differences. Keep only non-overlapping spans from this
                // frame so later jumps cost the same as the first few.
                var spans=occupied.GetRegionScans(identity);
                using(var path=new GraphicsPath()){
                    if(spans.Length>0)path.AddRectangles(spans);
                    var compact=new Region(path);
                    occupied.Dispose();occupied=compact;
                }
            }
        }
        static void Present(IntPtr target,IntPtr source,RectangleF[] pieces)
        {
            foreach(var item in pieces){
                var r=Rectangle.Round(item);
                BitBlt(target,r.X,r.Y,r.Width,r.Height,source,r.X,r.Y,Copy);
            }
        }
    }
}
