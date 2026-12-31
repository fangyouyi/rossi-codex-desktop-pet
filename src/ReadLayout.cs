using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Threading;

namespace Rossi
{
    // Fast path for the common "a couple of lines in an editor" case.
    // Rows must share a background and have whitespace between baselines.
    // If not, defer to the scene text detector instead of guessing.
    internal static class ReadLayout
    {
        static bool Han(char c){return c>='\u3400' && c<='\u9fff';}
        static bool Digit(char c){return c>='0' && c<='9';}

        // The decoder can ignore a space beside a separator, or between Han
        // characters and numbers. Require a run of actual blank columns.
        // Carry the run's bounds through to text selection on the image.
        internal static unsafe void RestoreSpacing(BitmapData source,ReadLine line)
        {
            var r=line.Bounds;
            var text=new System.Text.StringBuilder(line.Text);
            List<int> edges=null;
            for(int i=text.Length-1;i>0;i--){
                char a=text[i-1],b=text[i];
                if(b=='-' && a>='\u30a1' && a<='\u30fa' && i+1<text.Length &&
                   text[i+1]>='\u3041' && text[i+1]<='\u30fa' &&
                   line.Edges[i+1]-line.Edges[i]>.44*r.Height){
                    text[i]='ー';continue;
                }
                bool separator=a=='·' && Char.IsLetterOrDigit(b) || b=='·' && Char.IsLetterOrDigit(a);
                if(!separator && !(Han(a) && Digit(b) || Digit(a) && Han(b)))continue;
                // Latin lines can be much shorter than their full em box.
                bool latin=separator && (Char.IsLetter(a) && a<128 || Char.IsLetter(b) && b<128);
                int min=Math.Max(latin?6:3,(int)Math.Ceiling((latin?.32:.205)*r.Height));
                int edge=line.Edges[i];
                int left=Math.Max(line.Edges[i-1]+1,edge-2*min);
                // A space inserted at the following boundary may already
                // use part of this character's right margin.
                int right=Math.Min((edges==null?line.Edges[i+1]:edges[i+1])-1,edge+2*min);
                int begin=left,score=int.MaxValue,start=0,end=0;
                for(int x=left;x<=right;x++){
                    bool ink=x==right;
                    byte* p=(byte*)source.Scan0+r.Top*source.Stride+4*x;
                    int blue=p[0],green=p[1],red=p[2];
                    // Contrast can live entirely in the red or blue channel
                    // (e.g. error messages on a black console).
                    for(int y=1;y<r.Height && !ink;y++){
                        p+=source.Stride;
                        int db=p[0]-blue,dg=p[1]-green,dr=p[2]-red;
                        ink=db*db+dg*dg+dr*dr>=3*75*75;
                    }
                    if(!ink)continue;
                    int error=Math.Abs(x+begin-2*edge);
                    if(x-begin>=min && error<=(separator?3:2)*min && error<score){
                        score=error;start=begin;end=x;
                    }
                    begin=x+1;
                }
                if(score==int.MaxValue)continue;
                if(edges==null)edges=new List<int>(line.Edges);
                edges[i]=end;edges.Insert(i,start);
                text.Insert(i,' ');
            }
            line.Text=text.ToString();
            if(edges!=null)line.Edges=edges.ToArray();
        }

        internal static List<Rectangle> Rows(Bitmap image)
        {
            int[] projection;
            return Rows(image,out projection);
        }
        internal static unsafe List<Rectangle> Rows(Bitmap image,out int[] projection)
        {
            projection=null;
            int w=image.Width,h=image.Height;
            var lines=new List<Rectangle>();
            bool rgb=image.PixelFormat==PixelFormat.Format32bppRgb;
            var data=image.LockBits(new Rectangle(0,0,w,h),ImageLockMode.ReadOnly,
                rgb?PixelFormat.Format32bppRgb:PixelFormat.Format32bppArgb);
            try{
                int[] histogram=new int[4096];
                var ink=new int[w];
                int most=0;
                for(int y=0;y<h;y+=3){
                    byte* p=(byte*)data.Scan0+y*data.Stride;
                    for(int x=0;x<w;x+=3,p+=12){
                        if(!rgb && p[3]<128)continue;
                        int k=(p[0]>>4)+(p[1]&240)+((p[2]&240)<<4);
                        if(++histogram[k]>histogram[most])most=k;
                    }
                }
                int b=(most&15)*16+8,g=(most&240)+8,r=(most>>8)*16+8;
                int start=-1,last=-1,left=w,right=0;
                for(int y=0;y<=h+1;y++){
                    int a=w,z=-1;
                    if(y<h){
                        byte* p=(byte*)data.Scan0+y*data.Stride;
                        int total=0;
                        for(int x=0;x<w;x++,p+=4){
                            if(!rgb && p[3]<128)continue;
                            int db=p[0]-b,dg=p[1]-g,dr=p[2]-r;
                            if(db*db+dg*dg+dr*dr<3200)continue;
                            if(x<a)a=x;
                            z=x;total++;ink[x]=y+1;
                        }
                        if(total>w*.85)return null;
                    }
                    if(z>=a){
                        if(start<0)start=y;
                        last=y;left=Math.Min(left,a);right=Math.Max(right,z);
                    }
                    if(start>=0 && y-last>=2){
                        int size=last-start+1;
                        if(size>=4 && right-left>=2){
                            if(size>160 || size>2*(right-left))return null;
                            int mx=Math.Max(3,size/4),my=Math.Max(2,(int)Math.Round(size*.22));
                            int gap=Math.Max(14,(int)Math.Ceiling(1.45*size));
                            int cell=left,prev=left;
                            for(int x=left+1;x<=right+1;x++){
                                if(x<=right && ink[x]<=start)continue;
                                if(x==right+1 || x-prev>gap){
                                    if(prev-cell>size*115)return null;
                                    if(prev-cell>=2)lines.Add(Rectangle.FromLTRB(Math.Max(0,cell-mx),Math.Max(0,start-my),
                                        Math.Min(w,prev+mx+1),Math.Min(h,last+my+1)));
                                    cell=x;
                                }
                                prev=x;
                            }
                        }
                        start=-1;left=w;right=0;
                    }
                }
                projection=ink;
                return lines;
            }
            finally{image.UnlockBits(data);}
        }

        // Interleaved BGRA -> planar BGR [-1,1]. Sample directly from the
        // source, avoiding per-line bitmaps, encodes and file I/O.
        internal static unsafe void Scale(BitmapData image,Rectangle area,float[] output,int offset,int w,int h,int used)
        {
            int plane=w*h;
            int* xs=stackalloc int[used];
            float* weights=stackalloc float[used];
            for(int x=0;x<used;x++){
                float u=Math.Max(0,Math.Min(area.Width-1,(x+.5f)*area.Width/used-.5f));
                xs[x]=((int)u+area.Left)*4;weights[x]=u-(int)u;
            }
            fixed(float* values=output){
                float* start=values+offset;
                for(int y=0;y<h;y++){
                    float v=Math.Max(0,Math.Min(area.Height-1,(y+.5f)*area.Height/h-.5f));
                    int sy=(int)v;
                    float fy=v-sy;
                    byte* top=(byte*)image.Scan0+(area.Top+sy)*image.Stride;
                    byte* bottom=sy+1<area.Height?top+image.Stride:top;
                    for(int x=0;x<used;x++){
                        int i=xs[x],j=i+4<area.Right*4?i+4:i;
                        float fx=weights[x];
                        float* pixel=start+y*w+x;
                        for(int c=0;c<3;c++,i++,j++,pixel+=plane){
                            float p=top[i]+fx*(top[j]-top[i]);
                            float q=bottom[i]+fx*(bottom[j]-bottom[i]);
                            *pixel=(p+fy*(q-p))*(1/127.5f)-1;
                        }
                    }
                }
            }
        }

        internal static unsafe List<Rectangle> Detect(ReaderModel model,Bitmap image,CancellationToken cancel,IProgress<string> progress)
        {
            // Never shrink a whole longshot to one 960px feature map. Keep a
            // shared margin for context, assign each baseline to one tile and
            // join text that crosses the vertical seam between two tiles.
            var lines=new List<Rectangle>();
            var all=new Rectangle(Point.Empty,image.Size);
            int nx=(all.Width+1535)/1536,ny=(all.Height+1535)/1536;
            var format=image.PixelFormat==PixelFormat.Format32bppRgb?PixelFormat.Format32bppRgb:PixelFormat.Format32bppArgb;
            var data=image.LockBits(all,ImageLockMode.ReadOnly,format);
            try{
                for(int y=0;y<ny;y++){
                    int top=y*all.Height/ny,bottom=(y+1)*all.Height/ny;
                    int first=lines.Count;
                    for(int x=0;x<nx;x++){
                        cancel.ThrowIfCancellationRequested();
                        if(progress!=null && nx*ny>1)progress.Report("定位文字  "+(y*nx+x+1)+" / "+(nx*ny)+" 区");
                        var core=Rectangle.FromLTRB(x*all.Width/nx,top,(x+1)*all.Width/nx,bottom);
                        var area=Rectangle.Intersect(all,Rectangle.Inflate(core,128,84));
                        var part=DetectPart(model,data,area,cancel);
                        int prior=lines.Count;
                        foreach(var r in part){
                            int mid=r.Y+r.Height/2;
                            if(mid<top || mid>=bottom || r.Right<=core.Left || r.Left>=core.Right)continue;
                            int i=first;
                            for(;i<prior;i++){
                                var prev=lines[i];
                                var shared=Rectangle.Intersect(prev,r);
                                if(shared.Width<3 || shared.Height<.64*Math.Max(prev.Height,r.Height))continue;
                                lines[i]=Rectangle.Union(prev,r);break;
                            }
                            if(i==prior)lines.Add(r);
                        }
                    }
                }
            }finally{image.UnlockBits(data);}
            return lines;
        }
        static unsafe List<Rectangle> DetectPart(ReaderModel model,BitmapData data,Rectangle area,CancellationToken cancel)
        {
            int edge=Math.Max(area.Width,area.Height);
            double zoom=Math.Min(2,Math.Max(320,Math.Min(960,edge))/(double)edge);
            int w=Math.Max(32,(int)Math.Round(area.Width*zoom/32)*32);
            int h=Math.Max(32,(int)Math.Round(area.Height*zoom/32)*32);
            var tensor=new float[w*h*3];
            Scale(data,area,tensor,0,w,h,w);
            cancel.ThrowIfCancellationRequested();
            var lines=new List<Rectangle>();
            model.Evaluate(tensor,1,w,h,(p,n)=>{
                if(n!=w*h)throw new InvalidOperationException("Unexpected detection output.");
                // Consume each 8-connected foreground component once. The model
                // predicts the interior of the text, so restore a small margin.
                int[] queue=new int[n];
                for(int i=0;i<n;i++){
                    if(p[i]<.3f)continue;
                    int a=w,b=h,c=0,d=0,count=1;
                    float score=p[i];
                    p[i]=0;queue[0]=i;
                    for(int k=0;k<count;k++){
                        int at=queue[k],y=at/w,x=at-y*w;
                        a=Math.Min(a,x);b=Math.Min(b,y);c=Math.Max(c,x);d=Math.Max(d,y);
                        for(int v=Math.Max(0,y-1);v<=Math.Min(h-1,y+1);v++){
                            int end=v*w+Math.Min(w-1,x+1);
                            for(int u=v*w+Math.Max(0,x-1);u<=end;u++){
                                if(p[u]<.3f)continue;
                                score+=p[u];p[u]=0;queue[count++]=u;
                            }
                        }
                    }
                    if(count<8 || c-a<2 || d-b<2 || score/count<.51)continue;
                    double pad=.64*(c-a+1)*(d-b+1)/(c-a+d-b+2);
                    int l=Math.Max(0,(int)((a-pad)*area.Width/w));
                    int t=Math.Max(0,(int)((b-pad)*area.Height/h));
                    int r=Math.Min(area.Width,(int)Math.Ceiling((c+1+pad)*area.Width/w));
                    int s=Math.Min(area.Height,(int)Math.Ceiling((d+1+pad)*area.Height/h));
                    if(r-l>2 && s-t>2)lines.Add(new Rectangle(area.Left+l,area.Top+t,r-l,s-t));
                }
            });
            return lines;
        }
    }
}
