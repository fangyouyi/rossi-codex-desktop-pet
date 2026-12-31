using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Threading;

namespace Rossi
{
    internal sealed partial class LocalReader
    {
        // Upright CJK type is a sequence of square cells. Only try this on
        // narrow, well-separated columns with a strong common baseline grid.
        // Ordinary pages use their existing projection without another scan.
        ReadPage TryVertical(Bitmap image,List<Rectangle> rows,int[] ink,CancellationToken cancel)
        {
            if(ink==null || rows.Count<4 || rows.Count>480 || image.Height<50 ||
                image.Height<1.13*image.Width || image.Width>1600 || image.Height>8192)return null;
            int[] heights=new int[rows.Count];
            for(int i=0;i<rows.Count;i++)heights[i]=rows[i].Height;
            Array.Sort(heights);
            int typical=heights[heights.Length*3/5];
            if(typical<10 || typical>150)return null;
            // Avoid assigning a word, table row, or a single narrow stroke to a column.
            var spans=new List<Rectangle>();
            int start=-1,last=-1;
            for(int i=0;i<=ink.Length;i++){
                if(i!=ink.Length && ink[i]!=0){
                    if(start<0)start=i;
                    last=i;
                }
                if(start<0 || i!=ink.Length && i-last<Math.Max(3,typical/5))continue;
                int w=last-start+1;
                if(w<typical*.36 || w>typical*1.14 || spans.Count>=12)return null;
                spans.Add(new Rectangle(start,0,w,0));
                start=-1;
            }
            if(spans.Count==0)return null;
            int pitch,origin;
            if(!VerticalPitch(rows,typical,out pitch,out origin))return null;
            var columns=new List<Rectangle>();
            var strips=new List<Rectangle>();
            int pad=Math.Max(2,pitch/8),stride=pitch+2*pad,widest=0;
            foreach(var span in spans){
                int first=int.MaxValue,end=int.MinValue;
                foreach(var r in rows){
                    if(r.Left>=span.Right || r.Right<=span.Left)continue;
                    int cell=(int)Math.Round((r.Y+r.Height*.5-origin)/pitch);
                    first=Math.Min(cell,first);end=Math.Max(cell,end);
                }
                if(end<first || end-first>=52 || pitch<span.Width)return null;
                int n=end-first+1;
                int top=origin+first*pitch-pitch/2;
                int left=span.Left+(span.Width-pitch)/2;
                columns.Add(new Rectangle(left,top,pitch,n*pitch));
                strips.Add(new Rectangle(0,strips.Count*stride,pitch*n,stride));
                widest=Math.Max(widest,n*pitch);
            }
            if(widest<4*pitch || (long)widest*stride*columns.Count>4000000)return null;
            cancel.ThrowIfCancellationRequested();
            var lines=new List<ReadLine>();
            // Place the original upright glyphs in one row per column, using
            // their real pixels. A single batched inference preserves context.
            using(var layout=new Bitmap(widest,strips.Count*stride,PixelFormat.Format32bppRgb)){
                using(var g=Graphics.FromImage(layout)){
                    g.Clear(image.GetPixel(0,0));
                    for(int i=0;i<columns.Count;i++){
                        var column=columns[i];
                        int y=stride*i+pad;
                        for(int x=0;x<column.Height;x+=pitch){
                            g.SetClip(new Rectangle(x,y,pitch,pitch));
                            g.DrawImageUnscaled(image,x-column.X,y-column.Y-x);
                        }
                    }
                }
                Recognize(layout,strips,lines,cancel,null);
            }
            if(lines.Count!=columns.Count)return null;
            foreach(var line in lines){
                var col=columns[line.Bounds.Y/stride];
                int count=col.Height/pitch;
                if(line.Confidence<.74 || Math.Abs(line.Text.Length-count)>Math.Max(1,count/5))return null;
                int cjk=0;
                foreach(char ch in line.Text)
                    if(ch>='\u3000' && ch<='\u30ff' || ch>='\u3400' && ch<='\u9fff')cjk++;
                if(cjk*2<line.Text.Length)return null;
                line.Vertical=true;
                line.Bounds=Rectangle.Intersect(col,new Rectangle(Point.Empty,image.Size));
                for(int j=0;j<line.Edges.Length;j++){
                    int y=col.Y+(count==line.Text.Length?j*pitch:line.Edges[j]);
                    line.Edges[j]=Math.Max(line.Bounds.Top,Math.Min(y,line.Bounds.Bottom));
                }
            }
            return new ReadPage(lines);
        }

        // Sum the circular phases of row centers. Weight by ink extent so a
        // split radical or punctuation cannot easily displace a whole column.
        static bool VerticalPitch(List<Rectangle> rows,int typical,out int pitch,out int origin)
        {
            double best=0;
            pitch=origin=0;
            for(int p=Math.Max(9,typical*7/10);p<=typical*3/2;p++){
                double c=0,s=0,total=0,k=2*Math.PI/p;
                foreach(var r in rows){
                    double a=k*(r.Y+r.Height*.5),weight=Math.Min(r.Height,typical);
                    weight*=weight;
                    c+=Math.Cos(a)*weight;s+=Math.Sin(a)*weight;total+=weight;
                }
                double quality=(c*c+s*s)/(total*total);
                if(quality<=best)continue;
                best=quality;pitch=p;origin=(int)Math.Round(Math.Atan2(s,c)/k);
            }
            return best>.60;
        }
    }
}
