using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace Rossi
{
    // Explicitly invoked local integration test. Only this ephemeral loopback
    // listener, synthetic source text and an isolated settings path are used.
    static class TranslationTest
    {
        const string Response="{\"choices\":[{\"message\":{\"content\":\"早上好，京都。\"}}]}";
        const string Sample="Good morning, 京都。 \"Hello\"";
        static int checks,failures;
        static void Check(bool ok,string label)
        {
            checks++;if(!ok)failures++;
            Console.WriteLine((ok?"PASS ":"FAIL ")+label);
        }
        sealed class Server:IDisposable
        {
            readonly TcpListener listener=new TcpListener(IPAddress.Loopback,0);
            internal readonly TranslationOptions Config;
            internal string Header,Body;
            internal bool Pending {get{return listener.Pending();}}
            internal Server()
            {
                listener.Start(2);
                Config=new TranslationOptions{Address="http://127.0.0.1:"+((IPEndPoint)listener.LocalEndpoint).Port+"/v1",
                    Model="only-for-testing",Token="synthetic-token"};
            }
            static void Send(NetworkStream socket,string text)
            {
                var bytes=Encoding.UTF8.GetBytes(text);
                socket.Write(bytes,0,bytes.Length);
            }
            internal Task Serve(string status,string body,string extra="",int delay=0)
            {
                return Task.Run(()=>{
                    using(var client=listener.AcceptTcpClient())
                    using(var stream=client.GetStream()){
                        stream.ReadTimeout=4000;stream.WriteTimeout=4000;
                        var head=new StringBuilder();
                        while(head.Length<16384){
                            int ch=stream.ReadByte();
                            if(ch==-1)throw new EndOfStreamException();
                            head.Append((char)ch);
                            if(ch==10 && head.ToString().EndsWith("\r\n\r\n",StringComparison.Ordinal))break;
                        }
                        Header=head.ToString();
                        if(Header.IndexOf("100-continue",StringComparison.OrdinalIgnoreCase)>=0)
                            Send(stream,"HTTP/1.1 100 Continue\r\n\r\n");
                        int count=0;
                        foreach(var row in Header.Split('\n'))if(row.StartsWith("Content-Length:",StringComparison.OrdinalIgnoreCase))
                            count=int.Parse(row.Substring(15).Trim());
                        if(count<=0 || count>256000)throw new InvalidDataException("Invalid Content-Length");
                        var input=new byte[count];
                        int n=0;
                        while(n<count){
                            int k=stream.Read(input,n,count-n);
                            if(k==0)throw new EndOfStreamException();
                            n+=k;
                        }
                        Body=Encoding.UTF8.GetString(input);
                        if(delay>0){Thread.Sleep(delay);return;}
                        Send(stream,"HTTP/1.1 "+status+"\r\nContent-Type: application/json; charset=utf-8\r\n"+
                            extra+"Connection: close\r\nContent-Length: "+Encoding.UTF8.GetByteCount(body)+"\r\n\r\n"+body);
                    }
                });
            }
            internal bool SentOnly(string text)
            {
                var d=(Dictionary<string,object>)new JavaScriptSerializer().DeserializeObject(Body);
                var messages=(object[])d["messages"];
                var request=(Dictionary<string,object>)messages[1];
                return Header.StartsWith("POST /v1/chat/completions HTTP/1.1") &&
                    Header.Contains("Authorization: Bearer "+Config.Token) &&
                    (string)d["model"]==Config.Model && messages.Length==2 && (string)request["role"]=="user" &&
                    text==(string)request["content"] && !Body.Contains(Config.Token) && !Body.Contains("base64") && !Body.Contains("image_url");
            }
            public void Dispose(){listener.Stop();}
        }
        static void Network()
        {
            using(var server=new Server()){
                var request=server.Serve("200 OK",Response);
                string translated=server.Config.Send(Sample,CancellationToken.None).GetAwaiter().GetResult();
                request.GetAwaiter().GetResult();
                Check(translated=="早上好，京都。","UTF-8 translated content");
                Check(server.SentOnly(Sample),"configured path, model and only the provided text; token in header only");
            }
            using(var server=new Server())
            using(var other=new Server()){
                var request=server.Serve("307 Temporary Redirect","","Location: "+other.Config.Address+"\r\n");
                bool denied=false;
                try{server.Config.Send(Sample,CancellationToken.None).GetAwaiter().GetResult();}
                catch(HttpRequestException ex){denied=ex.Message=="307";}
                request.GetAwaiter().GetResult();
                Check(denied && !other.Pending,"never forward source or credentials on redirect");
            }
            using(var server=new Server()){
                var request=server.Serve("401 Unauthorized","{\"error\":\"untrusted detail\"}");
                bool denied=false;
                try{server.Config.Send(Sample,CancellationToken.None).GetAwaiter().GetResult();}
                catch(HttpRequestException ex){denied=ex.Message=="401";}
                request.GetAwaiter().GetResult();
                Check(denied,"service failure exposes just the status code");
            }
            using(var server=new Server())
            using(var cancel=new CancellationTokenSource()){
                var request=server.Serve("200 OK",Response,"",480);
                var call=server.Config.Send(Sample,cancel.Token);
                var sw=Stopwatch.StartNew();
                while(server.Body==null && sw.ElapsedMilliseconds<1200)Thread.Sleep(5);
                cancel.Cancel();bool canceled=false;
                try{call.GetAwaiter().GetResult();}catch(OperationCanceledException){canceled=true;}
                request.GetAwaiter().GetResult();
                Check(canceled,"cancel while waiting");
            }
        }
        static Button ButtonNamed(Form form,string name)
        {
            foreach(Control c in form.Controls)if(c is Button && c.Text==name)return (Button)c;
            throw new InvalidOperationException(name);
        }
        static TextBox[] Fields(Form form)
        {
            var fields=new List<TextBox>();
            foreach(Control c in form.Controls)if(c is TextBox)fields.Add((TextBox)c);
            fields.Sort((a,b)=>a.Top.CompareTo(b.Top));
            return fields.ToArray();
        }
        static void Window(Form form,string file)
        {
            form.Location=new Point(SystemInformation.VirtualScreen.Left-form.Width-210,0);
            form.Show();Application.DoEvents();
            using(var b=new Bitmap(form.Width,form.Height)){
                form.DrawToBitmap(b,form.ClientRectangle);b.Save("build/"+file+".png");
            }
        }
        static void Dialogs()
        {
            string path=Path.GetFullPath("build/tx-test-"+Guid.NewGuid().ToString("N")+".dat");
            try{
                using(var server=new Server()){
                    using(var form=new TranslationDialog(path,false,Point.Empty,1.5f,null)){
                        var fields=Fields(form);
                        fields[0].Text=server.Config.Address;fields[1].Text=server.Config.Model;
                        fields[2].Text=server.Config.Token;
                        Window(form,"shot-api-settings");
                        Check(fields[2].UseSystemPasswordChar,"settings conceal the token");
                        ButtonNamed(form,"保存").PerformClick();
                        Check(TranslationOptions.Load(path)!=null && !server.Pending,"save stays local");
                    }
                    using(var form=new TranslationDialog(path,false,Point.Empty,1.5f,null)){
                        var fields=Fields(form);
                        fields[0].Text=server.Config.Address+"/chat/completions";
                        Check(fields[2].Text=="","changing the destination clears the saved secret from the form");
                    }
                    using(var form=new TranslationDialog(path,true,Point.Empty,1.5f,"Unsent text")){
                        Window(form,"shot-api-preview");
                        var fields=Fields(form);
                        fields[0].Text=Sample;
                        Check(!server.Pending,"preview plus correction stays local");
                        var request=server.Serve("200 OK",Response);
                        ButtonNamed(form,"发送并翻译").PerformClick();
                        var sw=Stopwatch.StartNew();
                        while((fields[1].TextLength==0 || fields[0].ReadOnly) && sw.ElapsedMilliseconds<4500){Application.DoEvents();Thread.Sleep(3);}
                        Check(request.IsCompleted && fields[1].Text=="早上好，京都。" &&
                            server.SentOnly(Sample) && !server.Body.Contains("Unsent text"),"send uses exactly the confirmed revision");
                        Check(ButtonNamed(form,"复制译文").Enabled && !fields[0].ReadOnly,"copy and editing after a valid reply");
                        fields[0].Text="Another text";
                        Check(!ButtonNamed(form,"复制译文").Enabled && fields[1].Text=="","revisions clear stale translations");
                        form.Close();Application.DoEvents();
                    }
                    using(var form=new TranslationDialog(path,false,Point.Empty,1.5f,null)){
                        Window(form,"shot-api-clear");
                        ButtonNamed(form,"清除配置").PerformClick();
                        Check(!File.Exists(path),"delete local configuration");
                    }
                }
            }finally{if(File.Exists(path))File.Delete(path);}
        }
        [STAThread]static int Main(string[] args)
        {
            Win.Init();Application.EnableVisualStyles();Control.CheckForIllegalCrossThreadCalls=true;
            try{
                Network();
                Check(ServicePointManager.SecurityProtocol==SecurityProtocolType.SystemDefault &&
                    ServicePointManager.ServerCertificateValidationCallback==null,
                    "OS negotiates modern HTTPS with normal certificate validation");
                if(Array.IndexOf(args,"native")>=0){
                    using(var app=new ApplicationContext()){
                        EventHandler run=null;Exception problem=null;
                        run=(s,e)=>{
                            Application.Idle-=run;
                            try{Dialogs();}catch(Exception ex){problem=ex;}
                            finally{app.ExitThread();}
                        };
                        Application.Idle+=run;
                        Application.Run(app);
                        if(problem!=null)throw problem;
                    }
                }
            }catch(Exception e){Console.WriteLine(e.GetType()+" "+e.Message);return 1;}
            Console.WriteLine("Translation checks={0} failures={1}",checks,failures);
            return failures==0?0:1;
        }
    }
}
