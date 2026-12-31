using System;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Text;
using System.Linq;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Threading;
using System.Web.Script.Serialization;

namespace Rossi
{
    internal sealed class RossiUpdate
    {
        const string Releases="https://github.com/fangyouyi/rossi-codex-desktop-pet/releases/";
        internal const string Latest=Releases+"latest";
        const int MaxPackage=128*1024*1024;
        readonly Dictionary<AppLink,Version> desired=new Dictionary<AppLink,Version>();
        readonly string root,hash;
        internal readonly string Package,Tag,Summary;

        // Only version numbers and hashes come from the feed. Do not accept URLs,
        // paths, commands or arbitrary ZIP entries from an update manifest.
        RossiUpdate(List<AppLink> apps,Dictionary<string,string> feed)
        {
            if(apps.Count==0 || apps.Count>2)throw new InvalidDataException("没有可更新的程序。");
            root=Path.GetDirectoryName(apps[0].Exe);
            Tag="v"+ReadVersion(feed["desktop"]).ToString(3);
            Package=apps.Count==2?"Rossi-Suite-Windows.zip":
                apps[0].Product=="Rossi Recorder"?"Rossi-Recorder-Windows.zip":"Rossi-Windows.zip";
            hash=feed[Package];
            if(hash.Length!=64 || !hash.All(Uri.IsHexDigit))throw new InvalidDataException("发布校验信息无效。");
            var summary=new StringBuilder();
            foreach(var app in apps){
                var version=ReadVersion(feed[app.Product=="Rossi Recorder"?"recorder":"desktop"]);
                var local=app.Version;
                if(local>=version)continue;
                desired.Add(app,version);
                summary.AppendLine(app.Title+"   "+local.ToString(3)+"  →  "+version.ToString(3));
            }
            Summary=summary.ToString().Trim();
        }
        static Version ReadVersion(string text)
        {
            var v=new Version(text);
            if(v.Revision<0 || v.ToString(4)!=text)throw new InvalidDataException("发布版本号无效。");
            return v;
        }
        internal static RossiUpdate Parse(List<AppLink> apps,string data)
        {
            var feed=new JavaScriptSerializer{MaxJsonLength=16384}.Deserialize<Dictionary<string,string>>(data);
            var plan=new RossiUpdate(apps,feed);
            return plan.desired.Count==0?null:plan;
        }
        internal static RossiUpdate Check(List<AppLink> apps)
        {
            using(var output=new MemoryStream()){
                Download(Latest+"/download/Rossi-Update.json",output,16384,null);
                return Parse(apps,Encoding.UTF8.GetString(output.ToArray()));
            }
        }
        static void Download(string url,Stream output,int limit,IProgress<int> progress)
        {
            try{Fetch(url,output,limit,progress);}
            catch(WebException e){
                if(e.Status!=WebExceptionStatus.SendFailure && e.Status!=WebExceptionStatus.ConnectionClosed &&
                   e.Status!=WebExceptionStatus.ReceiveFailure && e.Status!=WebExceptionStatus.ConnectFailure)throw;
                output.SetLength(0);output.Position=0;
                Thread.Sleep(600);
                Fetch(url,output,limit,progress);
            }
        }
        static void Fetch(string url,Stream output,int limit,IProgress<int> progress)
        {
            // Follow GitHub's redirects explicitly to keep the whole request on HTTPS.
            var uri=new Uri(url);
            for(int i=0;i<6;i++){
                if(uri.Scheme!="https" || (uri.Host!="github.com" && !uri.Host.EndsWith(".githubusercontent.com",StringComparison.OrdinalIgnoreCase)))
                    throw new InvalidDataException("更新地址异常。");
                // A legacy CLR target may reject the SystemDefault protocol value.
                ServicePointManager.SecurityProtocol=SecurityProtocolType.Tls12;
                var req=(HttpWebRequest)WebRequest.Create(uri);
                req.UserAgent="Rossi-Windows";req.AllowAutoRedirect=false;
                req.Timeout=25000;req.ReadWriteTimeout=30000;
                req.CachePolicy=new System.Net.Cache.RequestCachePolicy(System.Net.Cache.RequestCacheLevel.NoCacheNoStore);
                using(var response=(HttpWebResponse)req.GetResponse()){
                    if((int)response.StatusCode>=300 && (int)response.StatusCode<400){
                        uri=new Uri(uri,response.Headers["Location"]);continue;
                    }
                    if(response.StatusCode!=HttpStatusCode.OK || response.ContentLength>limit)
                        throw new InvalidDataException("下载内容无效。");
                    using(var input=response.GetResponseStream()){
                        byte[] buf=new byte[65536];int n,total=0,last=-1;
                        while((n=input.Read(buf,0,buf.Length))>0){
                            total+=n;
                            if(total>limit)throw new InvalidDataException("下载超过大小限制。");
                            output.Write(buf,0,n);
                            if(progress!=null && response.ContentLength>0){
                                int percent=(int)Math.Min(100,100L*total/response.ContentLength);
                                if(percent!=last){progress.Report(percent);last=percent;}
                            }
                        }
                        if(total==0 || (response.ContentLength>=0 && total!=response.ContentLength))
                            throw new InvalidDataException("下载不完整。");
                    }
                    return;
                }
            }
            throw new InvalidDataException("无法取得 GitHub 下载地址。");
        }
        internal string Install(IProgress<int> progress)
        {
            using(var package=new MemoryStream()){
                Download(Releases+"download/"+Tag+"/"+Package,package,MaxPackage,progress);
                return Apply(package);
            }
        }
        static string Digest(Stream data)
        {
            data.Position=0;
            using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(data)).Replace("-","").ToLowerInvariant();
        }
        internal string Apply(Stream package)
        {
            if(!String.Equals(Digest(package),hash,StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("SHA-256 校验失败，未安装。");
            using(var guard=new Mutex(false,@"Local\Rossi.Windows.Update")){
                try{if(!guard.WaitOne(0))throw new IOException("另一份洛茜正在更新。");}
                catch(AbandonedMutexException){}
                try{return Replace(package);}
                finally{guard.ReleaseMutex();}
            }
        }
        string Replace(Stream package)
        {
            var staging=Path.Combine(root,"Rossi-Backup-"+DateTime.Now.ToString("yyyyMMdd-HHmmss")+"-"+Guid.NewGuid().ToString("N").Substring(0,6));
            Directory.CreateDirectory(staging);
            var files=new List<string>();
            var moved=new List<string>();
            var installed=new List<string>();
            bool done=false;
            try{
                package.Position=0;
                using(var zip=new ZipArchive(package,ZipArchiveMode.Read,true)){
                    foreach(var item in desired){
                        AppLink app=item.Key;
                        if(!app.Valid(app.Exe) || app.Version>=item.Value)throw new IOException("本地程序已变化，请重新检查。");
                        string exe=Path.GetFileName(app.Exe);
                        string checksum=Path.ChangeExtension(exe,".sha256");
                        files.Add(exe);files.Add(checksum);
                        Extract(zip,staging,exe);
                        Extract(zip,staging,checksum);
                        string temp=Path.Combine(staging,"new-"+exe);
                        if(!app.Valid(temp) || new Version(FileVersion(temp))!=item.Value)
                            throw new InvalidDataException("下载的程序与发布版本不匹配。");
                        using(var source=File.OpenRead(temp)){
                            string sum=File.ReadAllText(Path.Combine(staging,"new-"+checksum)).Trim();
                            if(!String.Equals(sum,Digest(source)+"  "+exe,StringComparison.OrdinalIgnoreCase))
                                throw new InvalidDataException("程序校验失败。");
                        }
                        if(exe=="Rossi.exe"){files.Add("OCR-NOTICE.txt");Extract(zip,staging,"OCR-NOTICE.txt");}
                    }
                }
                foreach(string name in files){
                    string current=Path.Combine(root,name);
                    if(File.Exists(current)){
                        if((File.GetAttributes(current)&FileAttributes.ReparsePoint)!=0)throw new IOException("请手动更新重定向的文件。");
                        File.Move(current,Path.Combine(staging,name));
                        moved.Add(name);
                    }
                    File.Move(Path.Combine(staging,"new-"+name),current);
                    installed.Add(name);
                }
                done=true;
                return staging;
            }catch{
                try{
                    installed.Reverse();
                    foreach(string name in installed)File.Move(Path.Combine(root,name),Path.Combine(staging,"new-"+name));
                    foreach(string name in moved)File.Move(Path.Combine(staging,name),Path.Combine(root,name));
                }catch(Exception){
                    throw new IOException("请退出程序并从 "+Path.GetFileName(staging)+" 恢复原文件。");
                }
                throw;
            }finally{
                if(!done){
                    try{
                        foreach(string name in files)File.Delete(Path.Combine(staging,"new-"+name));
                        Directory.Delete(staging,false);
                    }catch(Exception){}
                }
            }
        }
        static string FileVersion(string path){return System.Diagnostics.FileVersionInfo.GetVersionInfo(path).FileVersion;}
        static void Extract(ZipArchive zip,string folder,string name)
        {
            var entry=zip.GetEntry(name);
            if(entry==null || entry.Length<1 || entry.Length>(name.EndsWith(".exe")?MaxPackage:1024*1024))
                throw new InvalidDataException("安装包缺少有效的 "+name);
            using(var input=entry.Open())
            using(var output=new FileStream(Path.Combine(folder,"new-"+name),FileMode.CreateNew,FileAccess.Write))
                input.CopyTo(output);
        }
    }
}
