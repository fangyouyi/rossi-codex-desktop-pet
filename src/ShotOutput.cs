using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Rossi
{
    internal interface IShotClipboard
    {
        bool CopyText(string text);
        bool CopyImage(IntPtr owner,ShotOutput.Prepared data);
    }
    internal sealed class NativeShotClipboard : IShotClipboard
    {
        internal static readonly NativeShotClipboard Instance=new NativeShotClipboard();
        public bool CopyText(string text){return ShotOutput.CopyText(text);}
        public bool CopyImage(IntPtr owner,ShotOutput.Prepared data){return data.Commit(owner);}
    }
    internal static class ShotOutput
    {
        [DllImport("kernel32.dll")] static extern IntPtr GlobalAlloc(uint flags,IntPtr size);
        [DllImport("kernel32.dll")] static extern IntPtr GlobalLock(IntPtr handle);
        [DllImport("kernel32.dll")] static extern bool GlobalUnlock(IntPtr handle);
        [DllImport("kernel32.dll")] static extern IntPtr GlobalFree(IntPtr handle);
        [DllImport("user32.dll")] static extern bool OpenClipboard(IntPtr owner);
        [DllImport("user32.dll")] static extern bool EmptyClipboard();
        [DllImport("user32.dll")] static extern bool CloseClipboard();
        [DllImport("user32.dll")] static extern IntPtr SetClipboardData(uint format,IntPtr data);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern uint RegisterClipboardFormat(string name);
        [DllImport("shell32.dll")] static extern int SHGetKnownFolderPath(ref Guid id,uint flags,IntPtr token,out IntPtr path);

        internal static string Downloads()
        {
            var id=new Guid("374DE290-123F-4565-9164-39C4925E467B");
            IntPtr path;
            if(SHGetKnownFolderPath(ref id,0,IntPtr.Zero,out path)!=0)return Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);
            try{return Marshal.PtrToStringUni(path);}
            finally{Marshal.FreeCoTaskMem(path);}
        }
        internal static string Filename(){return "Rossi-"+DateTime.Now.ToString("yyyyMMdd-HHmmss-fff")+".png";}
        internal static string SaveNew(Bitmap image,string folder)
        {
            Directory.CreateDirectory(folder);
            string path=Path.Combine(folder,Filename());
            if(File.Exists(path))path=Path.Combine(folder,Path.GetFileNameWithoutExtension(path)+"-"+Guid.NewGuid().ToString("N").Substring(0,6)+".png");
            Save(image,path,false);
            return path;
        }
        internal static void Save(Bitmap image,string path,bool overwrite=true)
        {
            string tmp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
            try{
                using(var f=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write,FileShare.None))image.Save(f,ImageFormat.Png);
                if(overwrite && File.Exists(path))File.Replace(tmp,path,null);
                else File.Move(tmp,path);
            }
            finally{if(File.Exists(tmp))File.Delete(tmp);}
        }
        internal static string Choose(IWin32Window owner)
        {
            using(var dialog=new SaveFileDialog{Title="保存截图",Filter="PNG 图片 (*.png)|*.png",
                DefaultExt="png",FileName=Filename(),RestoreDirectory=true,InitialDirectory=Downloads()}){
                return dialog.ShowDialog(owner)==DialogResult.OK?dialog.FileName:null;
            }
        }

        internal static void WriteDib(Bitmap image,IntPtr target,bool alpha)
        {
            WriteDib(image,new Rectangle(Point.Empty,image.Size),target,alpha,false);
        }
        static unsafe IntPtr Header(IntPtr target,int w,int h,bool alpha)
        {
            int header=alpha?124:40;
            uint* b=(uint*)target;
            for(int i=0;i<header/4;i++)b[i]=0;
            b[0]=(uint)header;b[1]=(uint)w;b[2]=(uint)h;b[3]=0x00200001;
            b[5]=(uint)(w*h*4);
            if(alpha){
                b[4]=3;b[10]=0xff0000;b[11]=0x00ff00;b[12]=0x0000ff;b[13]=0xff000000;
                b[14]=0x73524742;b[27]=4;
            }
            return IntPtr.Add(target,header);
        }
        static unsafe void WriteDib(Bitmap image,Rectangle area,IntPtr target,bool alpha,bool opaque)
        {
            int w=area.Width,h=area.Height;
            uint* b=(uint*)Header(target,w,h,alpha);
            bool rgb=opaque && image.PixelFormat==PixelFormat.Format32bppRgb;
            var bits=image.LockBits(area,ImageLockMode.ReadOnly,rgb?PixelFormat.Format32bppRgb:PixelFormat.Format32bppArgb);
            try{
                for(int y=0;y<h;y++){
                    uint* p=(uint*)((byte*)bits.Scan0+y*bits.Stride);
                    uint* q=b+(h-1-y)*w;
                    if(rgb){
                        // The fourth channel of a screen DIB is undefined.
                        ulong* src=(ulong*)p;
                        ulong* dst=(ulong*)q;
                        for(int k=0;k<w/2;k++)dst[k]=src[k]|0xff000000ff000000UL;
                        if((w&1)!=0)q[w-1]=p[w-1]|0xff000000U;
                    }
                    else if(alpha || opaque)Buffer.MemoryCopy(p,q,w*4,w*4);
                    else for(int x=0;x<w;x++){
                        uint pixel=p[x],a=pixel>>24;
                        if(a==255){q[x]=pixel;continue;}
                        uint bg=255-a;
                        q[x]=0xff000000|((((pixel>>16)&255)*a/255+bg)<<16)|
                             ((((pixel>>8)&255)*a/255+bg)<<8)|((pixel&255)*a/255+bg);
                    }
                }
            }
            finally{image.UnlockBits(bits);}
        }
        static IntPtr Allocate(int count,Action<IntPtr> fill)
        {
            IntPtr h=GlobalAlloc(2,(IntPtr)count);
            if(h==IntPtr.Zero)throw new OutOfMemoryException();
            try{
                IntPtr p=GlobalLock(h);
                if(p==IntPtr.Zero)throw new OutOfMemoryException();
                try{fill(p);}finally{GlobalUnlock(h);}
                return h;
            }catch{GlobalFree(h);throw;}
        }
        static bool Offer(uint format,ref IntPtr handle)
        {
            if(format==0 || handle==IntPtr.Zero || SetClipboardData(format,handle)==IntPtr.Zero)return false;
            handle=IntPtr.Zero;return true;
        }
        // Ordinary Ctrl+C is a direct DIB copy. For transparent corners, also
        // offer PNG and DIBV5 to preserve alpha across different paste targets.
        internal static Prepared Prepare(ShotDocument doc)
        {
            if(!doc.HasMarks && doc.Radius==0)return new Prepared(doc.Source,doc.Area,false);
            using(var b=doc.Render())return new Prepared(b,new Rectangle(Point.Empty,b.Size),doc.Radius>0);
        }
        internal static bool LargeAlpha(Size size)
        {
            return size.Width>16383 || (long)size.Width*size.Height>6500000;
        }
        // Transfer an independent bitmap so the editor or pin can close at
        // any point. Only the owning UI thread publishes the finished data.
        internal static Task<Prepared> PrepareAlpha(Bitmap snapshot)
        {
            return Task.Run(()=>{
                using(snapshot)return new Prepared(snapshot,new Rectangle(Point.Empty,snapshot.Size),true);
            });
        }
        internal sealed class Prepared : IDisposable
        {
            internal IntPtr Legacy,Png,V5;
            internal Prepared(Bitmap image,Rectangle area,bool transparent)
            {
                var all=new Rectangle(Point.Empty,image.Size);
                if(area.Width<=0 || area.Height<=0 || !all.Contains(area) || transparent && area!=all)
                    throw new ArgumentOutOfRangeException("area");
                int bytes=checked(area.Width*area.Height*4);
                try{
                    if(transparent && bytes>=600000 && area.Width<=16383){
                        int w=area.Width,h=area.Height;
                        Png=Allocate(ClipboardPng.ByteCount(w,h),png=>{
                            // At more than ten megapixels avoid a third full
                            // bitmap. PNG carries alpha and DIB serves legacy apps.
                            if(bytes>40000000)Legacy=Allocate(40+bytes,legacy=>
                                ClipboardPng.Write(image,png,IntPtr.Zero,Header(legacy,w,h,false)));
                            else V5=Allocate(124+bytes,v5=>{
                                Legacy=Allocate(40+bytes,legacy=>ClipboardPng.Write(image,png,
                                    Header(v5,w,h,true),Header(legacy,w,h,false)));
                            });
                        });
                        return;
                    }
                    if(transparent){
                        using(var stream=new MemoryStream()){
                            image.Save(stream,ImageFormat.Png);
                            int n=(int)stream.Length;
                            Png=Allocate(n,p=>Marshal.Copy(stream.GetBuffer(),0,p,n));
                        }
                        if(bytes<=40000000)V5=Allocate(124+bytes,p=>WriteDib(image,p,true));
                    }
                    Legacy=Allocate(40+bytes,p=>WriteDib(image,area,p,false,!transparent));
                }catch{Dispose();throw;}
            }
            internal bool Commit(IntPtr owner)
            {
                uint format=Png==IntPtr.Zero?0:RegisterClipboardFormat("PNG");
                for(int i=0;!OpenClipboard(owner);i++){
                    if(i>=5)return false;
                    Thread.Sleep(6);
                }
                try{
                    if(!EmptyClipboard())return false;
                    return Offer(format,ref Png) | Offer(17,ref V5) | Offer(8,ref Legacy);
                }
                finally{CloseClipboard();}
            }
            public void Dispose()
            {
                if(Png!=IntPtr.Zero)Png=GlobalFree(Png);
                if(V5!=IntPtr.Zero)V5=GlobalFree(V5);
                if(Legacy!=IntPtr.Zero)Legacy=GlobalFree(Legacy);
            }
        }
        internal static bool Copy(IntPtr owner,Bitmap image,bool transparent)
        {
            using(var data=new Prepared(image,new Rectangle(Point.Empty,image.Size),transparent))return data.Commit(owner);
        }
        internal static bool CopyText(string text)
        {
            if(string.IsNullOrEmpty(text))return false;
            try{Clipboard.SetDataObject(text,true,5,10);return true;}
            catch(ExternalException){return false;}
        }
    }
}
