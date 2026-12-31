using System;
using System.Collections.Generic;
using System.Drawing;

namespace Rossi
{
    // A ruled table has dozens of valid rectangles sharing the same sides.
    // The useful targets are a row and its container, not every possible
    // combination of two rules. Build this index once on the frozen image.
    internal sealed partial class ShotFrame
    {
        sealed class Bands
        {
            internal Rectangle Pane;
            internal int[] Limits;
            internal bool At(Point p,List<Rectangle> hits,out Rectangle row)
            {
                row=Rectangle.Empty;
                if(!Pane.Contains(p) || p.Y<Limits[0] || p.Y>=Limits[Limits.Length-1])return false;
                int k=Array.BinarySearch(Limits,p.Y);
                if(k<0)k=~k-1;
                row=Rectangle.FromLTRB(Pane.Left,Limits[k],Pane.Right,Limits[k+1]);
                hits.Add(row);
                hits.Add(Pane);
                return true;
            }
        }
        sealed class Lines
        {
            internal readonly Dictionary<Rectangle,Rectangle[]> Splits=new Dictionary<Rectangle,Rectangle[]>();
            internal readonly List<Bands> Groups=new List<Bands>();
            internal readonly HashSet<Rectangle> Segments=new HashSet<Rectangle>();
            internal readonly HashSet<Rectangle> Tried=new HashSet<Rectangle>();
        }
        readonly Dictionary<Rectangle,Lines> layouts=new Dictionary<Rectangle,Lines>();
        internal List<Rectangle> Locate(Rectangle root,Point p,List<Rectangle> controls)
        {
            Rectangle row;
            return LocateTargets(root,p,controls,out row);
        }
        internal List<Rectangle> LocateTargets(Rectangle root,Point p,List<Rectangle> controls,out Rectangle row)
        {
            row=Rectangle.Empty;
            root=Rectangle.Intersect(root,new Rectangle(Point.Empty,Size));
            var result=new List<Rectangle>(5);
            if(!root.Contains(p) || scan==IntPtr.Zero)return result;
            Lines layout;
            if(!layouts.TryGetValue(root,out layout)){
                if(layouts.Count==20)layouts.Clear();
                layouts.Add(root,layout=new Lines());
            }
            var full=root;
            root=Section(root,p,layout,result);
            if(root!=full)result.Add(root);
            foreach(var set in layout.Groups)if(set.At(p,result,out row))return result;
            if(root!=full && root.Width>=116 && layout.Segments.Add(root)){
                var rules=FindRules(root,root);
                if(rules!=null){
                    foreach(var part in rules)layout.Groups.Add(part);
                    foreach(var part in rules)if(part.At(p,result,out row))return result;
                }
            }
            var visual=root==full?Panels(root,p):Cards(root,p);
            if(root==full && visual.Count>2){
                int open=0;
                foreach(var box in visual)
                    if(box.Left==root.Left || box.Right==root.Right || box.Top==root.Top || box.Bottom==root.Bottom)open++;
                // Repeated rounded cards can vote for many rectangles that
                // reach the edge of the window. Prefer actual closed contours
                // with matching endpoints over combinations of separate tiles.
                if(open>=3){
                    var closed=Cards(root,p);
                    if(closed.Count!=0)visual=closed;
                }
            }
            // Look first in a clearly bounded panel. Native panes also delimit
            // owner-drawn rows whose background merges with the application.
            int budget=2;
            for(int i=0;i<=visual.Count+controls.Count && budget>0;i++){
                Rectangle box=i<visual.Count?visual[i]:i<visual.Count+controls.Count?
                    controls[controls.Count-1-(i-visual.Count)]:root;
                box=Rectangle.Intersect(root,box);
                if(box.Width<116 || box.Height<16 || !box.Contains(p))continue;
                var span=Rectangle.FromLTRB(box.Left,root.Top,box.Right,root.Bottom);
                if(layout.Segments.Count>=150 || layout.Tried.Count>=150 || layout.Groups.Count>=36)break;
                if(layout.Segments.Add(span)){
                    var rails=FindRules(span,root);
                    if(rails!=null){
                        foreach(var part in rails)layout.Groups.Add(part);
                        foreach(var part in rails)if(part.At(p,result,out row))return result;
                    }
                    budget--;
                }
                if(box.Width<140 || box.Height<76 || box.Width*7<box.Height || box.Height>6400)continue;
                if(!layout.Tried.Add(box))continue;
                var gaps=FindGaps(box);
                if(gaps!=null){
                    layout.Groups.Add(gaps);
                    if(gaps.At(p,result,out row))return result;
                }
                budget--;
            }
            if(root!=full)
                visual.RemoveAll(r=>r.Left==root.Left || r.Right==root.Right || r.Top==root.Top || r.Bottom==root.Bottom);
            else for(int i=visual.Count-1;i>=0;i--){
                for(int j=0;j<visual.Count;j++){
                    if(i==j || !InsetSplit(visual[i],visual[j]))continue;
                    visual.RemoveAt(i);break;
                }
            }
            if(result.Count==0)return visual;
            result.AddRange(visual);
            return result;
        }
        // A line across an illustration can look like the bottom of a
        // smaller pane. Where both candidates share side rails, require
        // an interior divider to reach them. Lists are resolved first.
        bool InsetSplit(Rectangle inner,Rectangle parent)
        {
            if(!parent.Contains(inner))return false;
            if(inner.Left==parent.Left && inner.Right==parent.Right){
                int a=inner.Left+Math.Min(8,inner.Width/6),b=inner.Right-1-Math.Min(8,inner.Width/6);
                if(inner.Top-parent.Top>6 && !Boundary(a,inner.Top,false) && !Boundary(b,inner.Top,false))return true;
                if(parent.Bottom-inner.Bottom>6 && !Boundary(a,inner.Bottom,false) && !Boundary(b,inner.Bottom,false))return true;
            }
            if(inner.Top==parent.Top && inner.Bottom==parent.Bottom){
                int a=inner.Top+Math.Min(8,inner.Height/6),b=inner.Bottom-1-Math.Min(8,inner.Height/6);
                if(inner.Left-parent.Left>6 && !Boundary(inner.Left,a,true) && !Boundary(inner.Left,b,true))return true;
                if(parent.Right-inner.Right>6 && !Boundary(inner.Right,a,true) && !Boundary(inner.Right,b,true))return true;
            }
            return false;
        }
        bool Rule(Rectangle span,int y)
        {
            int misses=0;
            for(int j=1;j<=11;j++){
                int x=span.Left+span.Width*j/12;
                if(!Boundary(x,y,false) && ++misses>2)return false;
            }
            // Some checklists leave the leading icon column undivided.
            // The 9/11 votes above and the continuous centre below still
            // have to agree before accepting an inset separator.
            if(!Supported(false,y,span.Left,span.Right)){
                // Both ends inset usually means a narrower panel sitting
                // inside this window. Let its own side rails determine width.
                if(!Boundary(span.Left+span.Width/12,y,false) &&
                   !Boundary(span.Right-1-span.Width/12,y,false))return false;
                if(!Supported(false,y,span.Left+span.Width/8,span.Right-span.Width/8))return false;
            }
            // An indented divider is common. A blank interval in its middle
            // is a gutter between cards, not a single row.
            int gap=0,step=Math.Max(2,span.Width/180);
            for(int x=span.Left+span.Width/7;x<span.Right-span.Width/8;x+=step){
                if(Boundary(x,y,false))gap=0;
                else if((gap+=step)>Math.Max(7,span.Width/80))return false;
            }
            return true;
        }
        bool Rail(Rectangle box,Rectangle root,int x)
        {
            if(x==root.Left || x==root.Right)return true;
            int hits=0;
            for(int j=1;j<18;j++)if(Boundary(x,box.Top+box.Height*j/18,true))hits++;
            return hits>=11;
        }
        // On the open side of a proposed list find the common end of two
        // different separators. Trim to it only with an actual vertical
        // rail: an ordinary indented divider may start after an icon.
        int ListSide(Rectangle box,Rectangle root,int a,int b,bool right)
        {
            int border=right?box.Right:box.Left;
            if(border!=(right?root.Right:root.Left))return border;
            for(int i=0;i<box.Width/4;i++){
                int x=right?border-1-i:border+i;
                if(!Boundary(x,a,false) || !Boundary(x,b,false))continue;
                int edge=right?x+1:x;
                return i>3 && Rail(box,root,edge)?edge:border;
            }
            return border;
        }
        Rectangle ListBounds(Rectangle span,Rectangle root,List<int> seams,int start,int end)
        {
            var box=Rectangle.FromLTRB(span.Left,seams[start],span.Right,seams[end]);
            if(end-start<3)return box;
            int a=seams[start+1],b=seams[end-1];
            return Rectangle.FromLTRB(ListSide(box,root,a,b,false),box.Top,ListSide(box,root,a,b,true),box.Bottom);
        }
        List<Bands> FindRules(Rectangle span,Rectangle root)
        {
            var seams=new List<int>(20);
            int last=span.Top;
            seams.Add(last);
            for(int y=span.Top+1;y<span.Bottom;y++){
                if(!Rule(span,y))continue;
                if(y-last>3)seams.Add(y);
                last=y;
                if(seams.Count>480)return null;
            }
            if(span.Bottom-last>3)seams.Add(span.Bottom);
            var wrapped=Wrapped(span,root,seams);
            if(wrapped!=null)return new List<Bands>{wrapped};
            List<Bands> groups=null;
            for(int i=0;i+3<seams.Count;i++){
                int pitch=seams[i+1]-seams[i];
                if(pitch<16 || pitch>240 || pitch>span.Width/2)continue;
                int j=i+2;
                while(j<seams.Count && Math.Abs(seams[j]-seams[j-1]-pitch)<=Math.Max(2,pitch/14))j++;
                if(j-i<4){
                    // Three consecutive inset rules can describe four rows:
                    // the list often has no rule at its outer two edges.
                    if(j-i!=3 || i==0 || j==seams.Count || seams[i]-pitch<span.Top ||
                       seams[j-1]+pitch>span.Bottom || span!=root ||
                       !HasContent(span,seams[i]-pitch,seams[i]) ||
                       !HasContent(span,seams[j-1],seams[j-1]+pitch))continue;
                    var gaps=seams.GetRange(i,3);
                    gaps.Insert(0,seams[i]-pitch);
                    gaps.Add(seams[j-1]+pitch);
                    if(groups==null)groups=new List<Bands>();
                    groups.Add(new Bands{Pane=span,Limits=gaps.ToArray()});
                    i=j-2;continue;
                }
                var panel=ListBounds(span,root,seams,i,j-1);
                if(!Rail(panel,root,panel.Left) || !Rail(panel,root,panel.Right))continue;
                if(groups==null)groups=new List<Bands>();
                groups.Add(new Bands{Pane=panel,Limits=seams.GetRange(i,j-i).ToArray()});
                i=j-2;
            }
            return groups;
        }

        // Wrapped descriptions can make consecutive rows different heights.
        // Require both sides, visible separators and content in each band.
        Bands Wrapped(Rectangle span,Rectangle root,List<int> seams)
        {
            if(seams.Count<7 || seams.Count>200)return null;
            int a=0,b=seams.Count-1;
            if(!HasContent(span,seams[a],seams[a+1]))a++;
            if(!HasContent(span,seams[b-1],seams[b]))b--;
            if(b-a<6)return null;
            // A heading above an inset list can contain text too. Check its
            // own rails: votes from the rows below must not turn it into
            // an unusually tall first row. The same applies to a footer.
            if(seams[a]==root.Top){
                var header=Rectangle.FromLTRB(span.Left,seams[a],span.Right,seams[a+1]);
                if(!Rail(header,root,span.Left) || !Rail(header,root,span.Right))a++;
            }
            if(seams[b]==root.Bottom){
                var footer=Rectangle.FromLTRB(span.Left,seams[b-1],span.Right,seams[b]);
                if(!Rail(footer,root,span.Left) || !Rail(footer,root,span.Right))b--;
            }
            if(b-a<6)return null;
            int min=Int32.MaxValue,max=0;
            for(int i=a;i<b;i++){
                int h=seams[i+1]-seams[i];
                if(h<18 || h>240 || h*2>span.Width)return null;
                min=Math.Min(min,h);max=Math.Max(max,h);
                if(max*2>min*5)return null;
            }
            if(max-min<=Math.Max(3,min/10))return null;
            var box=ListBounds(span,root,seams,a,b);
            if(!Rail(box,root,box.Left) || !Rail(box,root,box.Right))return null;
            for(int i=a;i<b;i++)if(!HasContent(box,seams[i],seams[i+1]))return null;
            return new Bands{Pane=box,Limits=seams.GetRange(a,b-a+1).ToArray()};
        }

        bool HasContent(Rectangle span,int a,int b)
        {
            int hits=0;
            for(int y=a+3;y<b-3;y+=3)for(int x=span.Left+5;x<span.Right-5;x+=4)
                if(Boundary(x,y,true) && ++hits>=12)return true;
            return false;
        }

        // For borderless lists require repeated, aligned baselines AND distinct
        // columns separated by wide whitespace. A paragraph on its own is not
        // a list. Only aggregate positions are kept; no text or OCR is needed.
        struct Stripe
        {
            internal int Top,Bottom,Left,Right,Split;
            internal bool Icon;
            internal int Mid {get{return (Top+Bottom+1)/2;}}
        }
        unsafe bool SeparateLabel(int x,Rectangle box,int top,int bottom)
        {
            // A large letter can also make a dense square shape. Look for
            // a shorter label or two distinct lines next to the icon.
            int height=bottom-top+1,end=Math.Min(box.Right-5,x+Math.Max(120,height*6));
            int first=-1,last=-1;
            for(int y=top;y<=bottom;y++){
                int* src=(int*)scan+y*Size.Width;
                int bg=src[box.Left+3];
                for(int i=x;i<end;i++){
                    if(Similar(src[i],bg))continue;
                    if(first<0)first=y;
                    if(last>=0 && y-last>Math.Max(3,height/12))return true;
                    last=y;break;
                }
            }
            return first>=0 && height*5>=(last-first+1)*6;
        }
        unsafe bool EmptyGap(Stripe row,int start,int end,Rectangle box,int step)
        {
            // Verify a proposed column gap at native resolution. A coarse
            // scan can otherwise step over the strokes of a small word.
            int pad=Math.Min(step+1,(end-start)/4);
            for(int y=row.Top;y<=row.Bottom;y++){
                int* src=(int*)scan+y*Size.Width;
                for(int x=start+pad;x<=end-pad;x++)
                    if(!Similar(src[x],src[box.Left+3]))return false;
            }
            return true;
        }
        // Compact file lists have small square glyphs and can change
        // indentation on every line. Check the shape at pixel resolution
        // only when there is a separate label to its right.
        unsafe bool SmallIcon(ref Stripe row,int right,int step,Rectangle box,int label)
        {
            int w=right-row.Left+1,h=row.Bottom-row.Top+1;
            if(w<9 || w>54 || h<9 || h>57 || w*2<h || w>2*h ||
               row.Left-box.Left>box.Width/3 || step>5)return false;
            int x0=Math.Max(box.Left+3,row.Left-step),x1=Math.Min(box.Right-2,right+step);
            int d=w*2/3+2,top=Math.Max(box.Top+2,row.Mid-d),bottom=Math.Min(box.Bottom-2,row.Mid+d);
            int topInk=0,bottomInk=0,left=x1,edge=x0;
            int ink=0,color=0,vote=0,side=0,wide=0,first=-1,last=0;
            for(int y=top;y<=bottom;y++){
                int* src=(int*)scan+y*Size.Width;
                int bg=src[box.Left+3],dots=0,a=x1,b=x0;
                for(int x=x0;x<=x1;x++){
                    int c=src[x];
                    if(Similar(c,bg))continue;
                    dots++;a=Math.Min(a,x);b=x;
                    if(vote==0){color=c;vote=1;}else vote+=Similar(c,color)?1:-1;
                }
                if(dots==0)continue;
                if(first<0){first=y;topInk=dots;}
                bottomInk=dots;left=Math.Min(left,a);edge=Math.Max(edge,b);
                last=y;ink+=dots;
                if(b-a+1>=w*4/5)side++;
                if(dots>=w*4/5)wide++;
            }
            int height=last-first+1;
            if(first<0 || height<10 || height*5<3*w || height*5>8*w || side*2<height)return false;
            bool solid=ink*5>=w*height*3;
            bool outline=side*4>=height*3 && wide>=2;
            if((!solid && !outline) || vote*3<ink)return false;
            int r=(color>>16)&255,g=(color>>8)&255,bv=color&255;
            bool vivid=Math.Max(r,Math.Max(g,bv))-Math.Min(r,Math.Min(g,bv))>=44;
            if(!vivid){
                if(vote*4<ink*3 || !outline)return false;
                int width=edge-left+1;
                if(ink*5<width*height*4 &&
                    (Math.Min(topInk,bottomInk)*5<width*4 || !SeparateLabel(label,box,first,last)))return false;
            }
            row.Top=first;row.Bottom=last;
            return true;
        }
        unsafe bool LeadingIcon(Stripe row,int right,Rectangle box)
        {
            // A narrow conversation list may have no rules or date column.
            // Look for a dense, almost square leading shape, not the spaces
            // between words in a line of prose.
            int w=right-row.Left+1,h=row.Bottom-row.Top+1;
            if(w<22 || h<26 || w*5<h*3 || w*3>h*4 || row.Left-box.Left>box.Width/5)return false;
            int samples=0,ink=0;
            for(int y=row.Top;y<=row.Bottom;y+=3){
                int* src=(int*)scan+y*Size.Width;
                for(int k=1;k<=4;k++){
                    samples++;
                    if(!Similar(src[row.Left+w*k/5],src[box.Left+3]))ink++;
                }
            }
            return ink*5>=samples*3;
        }
        unsafe void FinishStripe(List<Stripe> rows,Stripe row,Rectangle box,int step)
        {
            // Whitespace has to span the full ink height. Looking at just
            // the ascenders of a text line makes ordinary words look like
            // separate columns.
            int last=row.Left,run=last;
            for(int x=row.Left+step;x<=row.Right;x+=step){
                bool ink=false;
                for(int y=row.Top;y<=row.Bottom;y+=2){
                    int* src=(int*)scan+y*Size.Width;
                    if(!Similar(src[x],src[box.Left+3])){ink=true;break;}
                }
                if(!ink)continue;
                if(x-last>=Math.Max(5,step*2) && last-run<54){
                    var candidate=row;candidate.Left=run;
                    if(SmallIcon(ref candidate,last,step,box,x)){
                        row=candidate;row.Icon=true;row.Split=x;break;
                    }
                    if(run!=row.Left && SmallIcon(ref row,last,step,box,x)){
                        row.Icon=true;row.Split=x;break;
                    }
                    // Skip at most one small expander before the file icon.
                    int lead=last-row.Left+1;
                    if(run==row.Left && lead>=5 && lead<=row.Bottom-row.Top+1)run=x;
                }
                if((x-last>=Math.Max(36,box.Width/15) && last-row.Left>=step*2 && EmptyGap(row,last,x,box,step)) ||
                    (x-last>=Math.Max(9,step*3) && LeadingIcon(row,last,box) && SeparateLabel(x,box,row.Top,row.Bottom))){
                    row.Split=x;break;
                }
                last=x;
            }
            // A thin top stroke may have looked like a separate stripe
            // until the full-res scan recovered the icon's actual bounds.
            if(row.Icon && rows.Count>0 && rows[rows.Count-1].Top>=row.Top-2)rows.RemoveAt(rows.Count-1);
            rows.Add(row);
        }
        unsafe List<Stripe> Stripes(Rectangle box)
        {
            var rows=new List<Stripe>();
            var row=new Stripe{Left=Int32.MaxValue};
            int step=Math.Max(2,(box.Width+199)/200),x0=box.Left+5,end=box.Right-5;
            // Sample narrow sidebars at full horizontal resolution. A
            // one-pixel icon outline can fall between two samples.
            if(box.Width<=760 && box.Height*3>=box.Width*2)step=1;
            for(int y=box.Top+3;y<box.Bottom-3;y+=2){
                int* src=(int*)scan+y*Size.Width;
                int bg=src[x0],vote=1;
                for(int k=1;k<=8;k++){
                    int color=src[x0+(end-x0)*k/8];
                    if(vote==0){bg=color;vote=1;}else vote+=Similar(color,bg)?1:-1;
                }
                int first=-1,last=-1,black=0;
                for(int x=x0;x<end;x+=step){
                    if(Similar(src[x],bg))continue;
                    if(first<0)first=x;
                    last=x;black++;
                }
                if(black<2 || black*step>box.Width*2/3)continue;
                if(row.Bottom!=0 && y-row.Bottom>5){
                    FinishStripe(rows,row,box,step);
                    if(rows.Count>280)return null;
                    row=new Stripe{Left=Int32.MaxValue};
                }
                if(row.Bottom==0)row.Top=y;
                row.Bottom=y;
                row.Left=Math.Min(first,row.Left);row.Right=Math.Max(last,row.Right);
            }
            if(row.Bottom!=0)FinishStripe(rows,row,box,step);
            return rows;
        }
        Bands FindGaps(Rectangle box)
        {
            var rows=Stripes(box);
            if(rows==null || rows.Count<4)return null;
            int start=0,count=0;
            for(int i=0;i+3<rows.Count;i++){
                var first=rows[i];
                if(first.Split==0)continue;
                int step=rows[i+1].Mid-first.Mid;
                if(step<18 || step>196 || first.Bottom-first.Top>step*.8)continue;
                int j=i+1;
                while(j<rows.Count){
                    var row=rows[j];var prev=rows[j-1];
                    bool icons=row.Icon && first.Icon &&
                        Math.Abs((row.Split-row.Left)-(first.Split-first.Left))<=Math.Max(8,step/3);
                    if(Math.Abs(row.Mid-prev.Mid-step)>Math.Max(3,step/9) ||
                       !icons && Math.Abs(row.Left-first.Left)>Math.Max(10,box.Width/65) ||
                       !icons && Math.Abs(row.Split-first.Split)>Math.Max(15,box.Width/45) ||
                       row.Bottom-row.Top>step*.8 || row.Top-prev.Bottom<step/5)break;
                    j++;
                }
                if(j-i>count){count=j-i;start=i;}
                if(j-i>3)i=j-2;
            }
            if(count<4)return null;
            var upper=rows[start];var lower=rows[start+count-1];
            int pitch=(int)Math.Round((lower.Mid-upper.Mid)/(count-1.0));
            var breaks=new int[count+1];
            // Use observed midpoints to avoid accumulating rounding error
            // on long lists and fractional display scales.
            breaks[0]=upper.Mid-pitch/2;breaks[count]=lower.Mid+(pitch+1)/2;
            for(int j=1;j<count;j++)breaks[j]=(rows[start+j-1].Mid+rows[start+j].Mid)/2;
            int pad=Math.Max(3,pitch/5);
            bool firstCut=upper.Top<=box.Top+5 && breaks[0]<box.Top-3;
            bool lastCut=lower.Bottom>=box.Bottom-6 && breaks[count]>box.Bottom+3;
            if(!firstCut && !lastCut && Math.Abs(box.Height-count*pitch)<=pad && Math.Abs(box.Top-breaks[0])<=pad)
                for(int j=0;j<=count;j++)breaks[j]=box.Top+(int)Math.Round(box.Height*j/(double)count);
            if(!firstCut && breaks[0]<box.Top-pad || !lastCut && breaks[count]>box.Bottom+pad)return null;
            breaks[0]=Math.Max(box.Top,breaks[0]);breaks[count]=Math.Min(box.Bottom,breaks[count]);
            return new Bands{Pane=box,Limits=breaks};
        }
    }
}
