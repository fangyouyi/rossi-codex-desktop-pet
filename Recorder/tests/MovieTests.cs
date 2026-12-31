using System;
using System.IO;
using System.Drawing;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace Rossi.Recording
{
    internal static partial class Tests
    {
        static long Big(byte[] bytes,int pos,int size)
        {
            long result=0;
            for(int n=0;n<size;n++) result=(result<<8)|bytes[pos+n];
            return result;
        }
        static string Four(byte[] data,int at) {return System.Text.Encoding.ASCII.GetString(data,at,4);}
        [DllImport("kernel32.dll",SetLastError=true)]
        static extern bool DeviceIoControl(SafeFileHandle file,int code,IntPtr input,int n,IntPtr output,int m,out int size,IntPtr overlap);
        static void SparseMovie()
        {
            var plan=new Config{SystemAudio=false}.Plan(new Size(640,360));
            string name=Path.Combine(Output,"sparse-test.mp4");
            using(var outputStream=new FileStream(name,FileMode.CreateNew,FileAccess.ReadWrite,FileShare.Read)) {
                int returned;
                Check(DeviceIoControl(outputStream.SafeFileHandle,0x900c4,IntPtr.Zero,0,IntPtr.Zero,0,out returned,IntPtr.Zero),
                    "volume must support sparse files, never allocate a physical 4 GiB test file");
                var movie=new Movie(outputStream,plan);
                using(var gpu=new Hardware())
                using(var image=new Pattern(gpu,plan.Size))
                using(var encoder=new VideoEncoder(gpu,plan,movie.Video)) {
                    bool inserted=false;
                    for(int i=0;i<301;i++) {
                        image.Animate(i);
                        encoder.Submit(image.Texture,new Rectangle(Point.Empty,plan.Size),i);
                        if(movie.Parts>0 && !inserted) {
                            byte[] free={0,0,0,1,102,114,101,101,0,0,0,1,0,0,0,16};
                            outputStream.Write(free,0,free.Length);
                            outputStream.Position+=(1L<<32);
                            inserted=true;
                        }
                    }
                    encoder.Finish();movie.Finish(301);
                    Check(inserted && outputStream.Length>uint.MaxValue,"indices cross 32-bit offsets");
                    outputStream.Position=0;
                    var bytes=new byte[64];
                    Check(outputStream.Read(bytes,0,64)==64,"large movie header");
                    int first=(int)Big(bytes,0,4);
                    Check(Big(bytes,first+8,8)>uint.MaxValue,"extended media payload");
                }
            }
            try {PlayTest(name,false);}
            finally {File.Delete(name);}
            Console.WriteLine("PASS Windows decode and seek beyond 4 GiB using sparse padding");
        }
        static partial void RunMovie(string which,ref bool ran)
        {
            if(which=="large") {ran=true;SparseMovie();return;}
            if(which!="movie" && which!="hevc") return;
            ran=true;
            var plan=new Config{Hevc=which=="hevc"}.Plan(new Size(1920,1080));
            string partial=Path.Combine(Output,plan.Hevc?"interrupted-hevc.mp4":"interrupted.mp4");
            using(var gpu=new Hardware())
            using(var fixture=new Pattern(gpu,plan.Size))
            using(var file=Clips.Create(Output,DateTime.Now)) {
                var movie=new Movie(file,plan);
                using(var encoder=new VideoEncoder(gpu,plan,movie.Video))
                using(var sound=new AudioEncoder(movie.Audio)) {
                    int samples=0;
                    var block=new short[2048];
                    for(int n=0;n<301;n++) {
                        if(n!=80) {
                            fixture.Animate(n);
                            encoder.Submit(fixture.Texture,new Rectangle(Point.Empty,plan.Size),n);
                        }
                        while(samples+1024<=(n+1)*800) {
                            for(int j=0;j<1024;j++) {
                                double tone=(samples+j)%48000<4800?Math.Sin(2*Math.PI*907*(samples+j)/48000):0;
                                block[j*2]=block[j*2+1]=(short)(tone*7000);
                            }
                            sound.Write(block); samples+=1024;
                        }
                    }
                    encoder.Finish();sound.Finish();
                    Check(file.Position>4000,"complete fragments already on disk");
                    File.Copy(file.Name,partial);
                    movie.Finish(301);
                    movie.Finish(301);
                    Console.WriteLine("Hybrid MP4 {0} bytes, {1} fragments",file.Length,movie.Parts);
                    Check(movie.Parts>=3 && movie.Frames==300,"three independently indexed chunks and one missed sample");
                }
                file.Position=0;
                var data=new byte[file.Length];
                Check(file.Read(data,0,data.Length)==data.Length,"read completed recording");
                Check(Four(data,4)=="ftyp","compatible file type");
                int first=(int)Big(data,0,4);
                Check(Four(data,first+4)=="mdat" && Big(data,first,4)==1,"64-bit media span");
                int last=first+(int)Big(data,first+8,8);
                Check(Four(data,last+4)=="moov" && last+Big(data,last,4)==data.Length,"complete final moov and no file copy");
                Check(Four(data,24)==(plan.Hevc?"hvc1":"avc1"),"codec brand");
                var raw=File.ReadAllBytes(partial);
                Check(System.Text.Encoding.ASCII.GetString(raw,0,Math.Min(raw.Length,1700)).Contains(plan.Hevc?"hvcC":"avcC"),"decoder configuration");
                Check(Four(raw,first+4)=="free" && Four(raw,first+20)=="moov" && raw.Length<last,"playable interrupted index");
                Console.WriteLine("PASS hybrid and interruption indexes");
            }
        }
    }
}
