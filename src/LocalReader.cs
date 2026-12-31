using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Text;
using System.Threading;

namespace Rossi
{
    internal sealed class ReadLine
    {
        internal Rectangle Bounds;
        internal int Start;
        internal string Text;
        internal float Confidence;
        internal bool Vertical;
        // One flow-axis boundary per UTF-16 code unit plus the final edge.
        internal int[] Edges;
        internal Rectangle Highlight(int a,int b)
        {
            return Vertical?Rectangle.FromLTRB(Bounds.Left,Edges[a],Bounds.Right,Edges[b]):
                Rectangle.FromLTRB(Edges[a],Bounds.Top,Edges[b],Bounds.Bottom);
        }
    }

    internal sealed class ReadPage
    {
        internal readonly List<ReadLine> Lines;
        internal readonly string Text;
        internal bool SystemReader;
        internal ReadPage(List<ReadLine> lines)
        {
            Lines=lines;
            if(lines.Count>0 && lines[0].Vertical){
                lines.Sort((a,b)=>b.Bounds.Right.CompareTo(a.Bounds.Right));
                var vertical=new StringBuilder();
                foreach(var line in lines){
                    if(vertical.Length!=0)vertical.Append("\r\n");
                    line.Start=vertical.Length;
                    vertical.Append(line.Text);
                }
                Text=vertical.ToString();return;
            }
            lines.Sort((a,b)=>a.Bounds.Top.CompareTo(b.Bounds.Top));
            var s=new StringBuilder();
            for(int i=0;i<lines.Count;){
                int j=i+1;
                var first=lines[i].Bounds;
                while(j<lines.Count && lines[j].Bounds.Top<first.Top+first.Height*.46)j++;
                lines.Sort(i,j-i,Horizontal.Instance);
                for(int k=i;k<j;k++){
                    if(s.Length!=0)s.Append(k==i?"\r\n":" ");
                    lines[k].Start=s.Length;
                    s.Append(lines[k].Text);
                }
                i=j;
            }
            Text=s.ToString();
        }
        sealed class Horizontal : IComparer<ReadLine>
        {
            internal static readonly Horizontal Instance=new Horizontal();
            public int Compare(ReadLine a,ReadLine b){return a.Bounds.Left.CompareTo(b.Bounds.Left);}
        }
        internal ReadLine Nearest(Point p)
        {
            ReadLine match=null;
            long best=long.MaxValue;
            foreach(var line in Lines){
                var b=line.Bounds;
                long dx=Math.Max(0,Math.Max(b.Left-p.X,p.X-b.Right));
                long dy=Math.Max(0,Math.Max(b.Top-p.Y,p.Y-b.Bottom));
                long cost=line.Vertical?9*dx*dx+dy*dy:dx*dx+9*dy*dy;
                if(cost<best){best=cost;match=line;}
            }
            return match;
        }
        internal int Caret(Point p)
        {
            var line=Nearest(p);
            if(line==null)return 0;
            for(int i=0;i<line.Text.Length;i++){
                if(char.IsLowSurrogate(line.Text[i]))continue;
                int j=i+1;
                if(j<line.Text.Length && char.IsLowSurrogate(line.Text[j]))j++;
                if(2*(line.Vertical?p.Y:p.X)<line.Edges[i]+line.Edges[j])return line.Start+i;
            }
            return line.Start+line.Text.Length;
        }
    }

    // One worker owns this reader. The second (detection) graph stays unloaded
    // for text against a simple background. Cancellation is checked between runs.
    internal sealed partial class LocalReader : IDisposable
    {
        readonly int threads=Math.Min(8,Math.Max(1,Environment.ProcessorCount/2));
        readonly ReaderModel recognizer;
        ReaderModel detector;
        readonly string[] alphabet;
        internal LocalReader()
        {
            recognizer=new ReaderModel(true,threads);
            try{alphabet=recognizer.Alphabet();}
            catch{Dispose();throw;}
        }
        internal ReadPage Read(Bitmap image,CancellationToken cancel,IProgress<string> progress=null)
        {
            cancel.ThrowIfCancellationRequested();
            int[] projection;
            var rows=ReadLayout.Rows(image,out projection);
            var lines=new List<ReadLine>();
            if(rows!=null){
                var vertical=TryVertical(image,rows,projection,cancel);
                if(vertical!=null)return vertical;
                Recognize(image,rows,lines,cancel,progress);
                bool ok=lines.Count==rows.Count;
                foreach(var line in lines)if(line.Confidence<.78)ok=false;
                if(ok)return new ReadPage(lines);
            }
            cancel.ThrowIfCancellationRequested();
            if(detector==null)detector=new ReaderModel(false,threads);
            var blocks=ReadLayout.Detect(detector,image,cancel,progress);
            var rich=new List<ReadLine>();
            Recognize(image,blocks,rich,cancel,progress);
            return new ReadPage(rich.Count==0?lines:rich);
        }
        const int Height=48;
        static int Width(Rectangle r)
        {
            return Math.Max(8,Math.Min(2048,(int)Math.Ceiling(Height*r.Width/(double)r.Height)));
        }
        unsafe void Recognize(Bitmap image,List<Rectangle> rows,List<ReadLine> lines,CancellationToken cancel,IProgress<string> progress)
        {
            rows.Sort((a,b)=>Width(a).CompareTo(Width(b)));
            var format=image.PixelFormat==PixelFormat.Format32bppRgb?PixelFormat.Format32bppRgb:PixelFormat.Format32bppArgb;
            var data=image.LockBits(new Rectangle(Point.Empty,image.Size),ImageLockMode.ReadOnly,format);
            try{
                for(int i=0;i<rows.Count;){
                    cancel.ThrowIfCancellationRequested();
                    if(rows.Count>=12 && progress!=null)progress.Report("正在识别  "+i+" / "+rows.Count+" 处");
                    int w=Width(rows[i]),batch=1;
                    while(batch<5 && i+batch<rows.Count){
                        int next=Width(rows[i+batch]);
                        if(next>Width(rows[i])*1.55 || next*(batch+1)>2304)break;
                        w=next;batch++;
                    }
                    w=Math.Max(96,((w+7)/8)*8);
                    int stride=w*Height*3;
                    var input=new float[stride*batch];
                    for(int j=0;j<batch;j++){
                        var area=rows[i+j];
                        ReadLayout.Scale(data,area,input,j*stride,w,Height,Width(area));
                    }
                    recognizer.Evaluate(input,batch,w,Height,(p,n)=>{
                        if(n%(batch*alphabet.Length)!=0)throw new InvalidOperationException("Unexpected recognition output.");
                        int steps=n/(batch*alphabet.Length);
                        for(int j=0;j<batch;j++){
                            var line=Decode(p+j*(n/batch),steps,rows[i+j],w);
                            if(line!=null){
                                ReadLayout.RestoreSpacing(data,line);
                                lines.Add(line);
                            }
                        }
                    });
                    i+=batch;
                }
            }
            finally{image.UnlockBits(data);}
        }
        unsafe ReadLine Decode(float* p,int steps,Rectangle rect,int width)
        {
            var s=new StringBuilder();
            var edges=new List<int>();
            int previous=-1;
            float sum=0,last=0;
            float scale=(float)rect.Width*width/(Width(rect)*steps);
            for(int t=0;t<steps;t++,p+=alphabet.Length){
                int id=0;
                float peak=p[0];
                // CTC blanks dominate. Normalized scores above 0.5 are
                // guaranteed winners, avoiding a scan of the full alphabet.
                if(peak<=.5f){
                    for(int i=1;i<alphabet.Length;i++)
                        if(p[i]>peak){peak=p[i];id=i;if(peak>.5f)break;}
                }
                if(id>0 && id!=previous && (s.Length!=0 || alphabet[id]!=" ")){
                    float center=(t+.5f)*scale+rect.X;
                    int x=s.Length==0?rect.Left:Math.Min(rect.Right,(int)Math.Round((last+center)*.5));
                    string symbol=alphabet[id];
                    for(int i=0;i<symbol.Length;i++)edges.Add(x);
                    s.Append(symbol);sum+=peak*symbol.Length;last=center;
                }
                previous=id;
            }
            if(s.Length==0 || sum/s.Length<.5f)return null;
            edges.Add(rect.Right);
            return new ReadLine{Text=s.ToString(),Bounds=rect,Confidence=sum/s.Length,Edges=edges.ToArray()};
        }
        public void Dispose()
        {
            if(detector!=null)detector.Dispose();
            recognizer.Dispose();
        }
    }
}
