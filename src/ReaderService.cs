using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;

namespace Rossi
{
    // A single on-demand reader. No screen access, model, thread or polling
    // timer is required to keep the shortcut available.
    internal static class ReaderService
    {
        static readonly object gate=new object();
        static LocalReader reader;
        static Timer expiry;
        static bool unavailable;
        static int used;
        const int WarmMs=20000;

        static void Retire(object state)
        {
            lock(gate){
                if(expiry==null)return;
                uint elapsed=unchecked((uint)(Environment.TickCount-used));
                if(elapsed<WarmMs){expiry.Change(WarmMs-(int)elapsed,Timeout.Infinite);return;}
                expiry.Dispose();expiry=null;
                if(reader!=null){reader.Dispose();reader=null;}
            }
        }
        static void KeepWarm()
        {
            if(reader==null)return;
            used=Environment.TickCount;
            if(expiry==null)expiry=new Timer(Retire,null,WarmMs,Timeout.Infinite);
            else expiry.Change(WarmMs,Timeout.Infinite);
        }
        static bool Ready()
        {
            if(unavailable)return false;
            if(reader==null){
                try{reader=new LocalReader();}
                catch(Exception ex){
                    Single.Log(ex);unavailable=true;return false;
                }
            }
            return true;
        }
        internal static void Prepare()
        {
            ThreadPool.QueueUserWorkItem(state=>{lock(gate){if(Ready())KeepWarm();}});
        }
        internal static Task<ReadPage> Read(Bitmap image,CancellationToken token,IProgress<string> progress=null)
        {
            // Always take ownership, including cancellation before scheduling.
            return Task.Run(()=>{
                using(image)lock(gate){
                    token.ThrowIfCancellationRequested();
                    if(Ready()){
                        try{return reader.Read(image,token,progress);}
                        catch(OperationCanceledException){throw;}
                        catch(Exception ex){Single.Log(ex);}
                        finally{KeepWarm();}
                    }
                    token.ThrowIfCancellationRequested();
                    return WindowsRead(image,token);
                }
            });
        }
        // Older Windows builds can lack the required ONNX runtime. Use their
        // installed OCR languages locally. Do not send the screenshot anywhere.
        internal static ReadPage WindowsRead(Bitmap image,CancellationToken cancel)
        {
            cancel.ThrowIfCancellationRequested();
            var engine=OcrEngine.TryCreateFromUserProfileLanguages();
            if(engine==null)throw new NotSupportedException();
            // Native recognition loses small CJK strokes at 100% UI scale.
            // Enlarge short excerpts and project all word edges back to pixels.
            int limit=Math.Min(4096,(int)OcrEngine.MaxImageDimension);
            int width=image.Width,height=image.Height;
            double ratio=1;
            if((long)width*height<600000){
                var rows=ReadLayout.Rows(image);
                if(rows!=null && rows.Count>0){
                    rows.Sort((a,b)=>a.Height.CompareTo(b.Height));
                    int line=rows[rows.Count/2].Height;
                    ratio=Math.Max(1,Math.Min(3,56d/line));
                }
            }
            ratio=Math.Min(ratio,(double)limit/width);
            int w=Math.Max(1,(int)Math.Round(width*ratio));
            int step=Math.Max(200,(int)(Math.Min(Math.Min(limit,3000),3500000/w)/ratio)-160);
            int count=1+(height-1)/step;
            var lines=new List<ReadLine>();
            for(int i=0;i<count;i++){
                cancel.ThrowIfCancellationRequested();
                int top=i*height/count,bottom=(i+1)*height/count;
                int y=Math.Max(0,top-80),end=Math.Min(height,bottom+80);
                int h=Math.Max(1,(int)Math.Round((end-y)*ratio));
                List<ReadLine> part;
                // The system reader estimates skew even on a flat screenshot.
                // Leave room outside the content for its internal rotation.
                int border=Math.Min(Math.Min((limit-w)/2,(limit-h)/2),Math.Max(12,Math.Max(w,h)/22));
                if(border==0 && w==width && h==height)part=SystemPart(engine,image,cancel);
                else using(var b=new Bitmap(w+2*border,h+2*border,PixelFormat.Format32bppArgb)){
                    using(var g=Graphics.FromImage(b)){
                        g.Clear(Color.White);
                        g.InterpolationMode=System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                        g.DrawImage(image,new Rectangle(border,border,w,h),0,y,width,end-y,GraphicsUnit.Pixel);
                    }
                    part=SystemPart(engine,b,cancel);
                }
                foreach(var row in part){
                    var r=row.Bounds;
                    r.Offset(-border,-border);
                    int mid=y+(int)((r.Top+r.Height*.5)*(end-y)/h);
                    if(mid<top || mid>=bottom)continue;
                    for(int j=0;j<row.Edges.Length;j++){
                        int edge=(int)Math.Round((row.Edges[j]-border)*(double)width/w);
                        row.Edges[j]=Math.Max(j==0?0:row.Edges[j-1],Math.Min(width,edge));
                    }
                    row.Bounds=Rectangle.FromLTRB(row.Edges[0],Math.Max(0,y+r.Top*(end-y)/h),
                        row.Edges[row.Edges.Length-1],Math.Min(height,y+(r.Bottom*(end-y)+h-1)/h));
                    lines.Add(row);
                }
            }
            return new ReadPage(lines){SystemReader=true};
        }
        static List<ReadLine> SystemPart(OcrEngine engine,Bitmap image,CancellationToken cancel)
        {
            cancel.ThrowIfCancellationRequested();
            int w=image.Width,h=image.Height;
            var pixels=new byte[checked(w*h*4)];
            var data=image.LockBits(new Rectangle(Point.Empty,image.Size),ImageLockMode.ReadOnly,PixelFormat.Format32bppArgb);
            try{
                for(int y=0;y<h;y++)Marshal.Copy(IntPtr.Add(data.Scan0,y*data.Stride),pixels,y*w*4,w*4);
            }finally{image.UnlockBits(data);}
            using(var writer=new Windows.Storage.Streams.DataWriter()){
                writer.WriteBytes(pixels);
                using(var source=SoftwareBitmap.CreateCopyFromBuffer(writer.DetachBuffer(),BitmapPixelFormat.Bgra8,w,h,BitmapAlphaMode.Ignore)){
                var request=engine.RecognizeAsync(source);
                var done=new TaskCompletionSource<bool>();
                request.Completed=(op,status)=>done.TrySetResult(status==Windows.Foundation.AsyncStatus.Completed);
                using(cancel.Register(()=>request.Cancel())){
                    if(!done.Task.Wait(15000)){request.Cancel();throw new TimeoutException();}
                    cancel.ThrowIfCancellationRequested();
                    if(!done.Task.Result)throw new InvalidOperationException();
                }
                var result=request.GetResults();
                double angle=(result.TextAngle??0d)*Math.PI/180,cos=Math.Cos(angle),sin=Math.Sin(angle);
                var lines=new List<ReadLine>();
                foreach(var row in result.Lines){
                    var content=new StringBuilder();
                    var edges=new List<int>();
                    Rectangle r=Rectangle.Empty;
                    foreach(var word in row.Words){
                        var b=word.BoundingRect;
                        double cx=b.X+(b.Width-w)*.5,cy=b.Y+(b.Height-h)*.5;
                        var box=new Rectangle((int)Math.Round(cx*cos-cy*sin+(w-b.Width)*.5),
                            (int)Math.Round(cx*sin+cy*cos+(h-b.Height)*.5),(int)b.Width,(int)b.Height);
                        if(word.Text.Length==0)continue;
                        if(content.Length>0 && content[content.Length-1]<128 && word.Text[0]<128 && char.IsLetterOrDigit(word.Text[0])){
                            content.Append(' ');edges.Add(r.Right);
                        }
                        r=r.IsEmpty?box:Rectangle.Union(r,box);
                        for(int i=0;i<word.Text.Length;i++)edges.Add(box.Left+box.Width*i/word.Text.Length);
                        content.Append(word.Text);
                    }
                    if(content.Length==0)continue;
                    edges.Add(r.Right);
                    lines.Add(new ReadLine{Bounds=r,Text=content.ToString(),Edges=edges.ToArray()});
                }
                return lines;
                }
            }
        }
    }
}
