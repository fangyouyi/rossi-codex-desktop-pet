using System;
using System.Drawing;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Web.WebView2.WinForms;
using Microsoft.Web.WebView2.Core;
namespace Rossi
{
    // Optional off-screen integration fixture. No navigation, user profile,
    // desktop readback or global input. The HTML reports only its own pixel
    // geometry. The capture editor gets blank pixels to rule out image hits.
    static class ShotWebTest
    {
        sealed class Host:Form{protected override bool ShowWithoutActivation{get{return true;}}}
        static int checks,failures;
        static void Check(bool ok,string text)
        {
            checks++;if(!ok)failures++;
            Console.WriteLine((ok?"PASS ":"FAIL ")+text);
        }
        const string html=@"<!doctype html><meta charset='UTF-8'>
        <meta http-equiv='Content-Security-Policy' content=""default-src 'none'; script-src 'unsafe-inline';style-src 'unsafe-inline'"">
        <style>body{margin:0;padding:0;font:14px sans-serif}main{position:absolute;left:44px;top:24px;width:570px;height:auto}
        input{width:180px;height:40px;padding:0;margin:0} p{margin:10px 0;width:375px}
        ul{margin:0;padding:0;width:446px;list-style:none}li{position:relative;width:446px;height:46px}
        span{position:absolute;top:10px;left:33px}button{position:absolute;top:7px;right:18px;width:87px;height:31px}
        </style><main id='pane'>
        <input id='box' type='text' aria-label='input test'><p id='paragraph'>Some notes, English, 中文，日语：東京。<br>Next line in paragraph.</p>
        <ul id='files'></ul></main>
        <script>
        let list=document.getElementById('files')
        let count=ROW_COUNT;for(let j=0;j<count;j++){
          let i=j-FIRST_ROW;const li=document.createElement('li');li.id='row'+i;
          li.innerHTML='<span id=label'+i+'>Document '+(i+1)+'</span><button id=b'+i+'>Open</button>'
          list.appendChild(li)
        }
        window.scrollTo(0,FIRST_ROW*46);let elements=['pane','box','paragraph','files']
        for(let i=0;i<6;i++){elements.push('row'+i,'label'+i,'b'+i)}
        window.chrome.webview.postMessage(elements.map(id=>{
          const b=document.getElementById(id).getBoundingClientRect()
          return [id,...[b.x,b.y,b.width,b.height].map(n=>Math.round(n*devicePixelRatio))].join(',')
        }).join('|'))
        </script>";
        [System.Runtime.InteropServices.DllImport("user32.dll")]static extern uint MsgWaitForMultipleObjectsEx(uint count,IntPtr handles,uint wait,uint mask,uint flags);
        static void Pump(int ms){
            var timer=Stopwatch.StartNew();
            do{Application.DoEvents();if(ms!=0)MsgWaitForMultipleObjectsEx(0,IntPtr.Zero,1,0x04ff,4);}while(timer.ElapsedMilliseconds<ms);
        }
        static readonly Dictionary<string,Rectangle> boxes=new Dictionary<string,Rectangle>();
        static async Task Init(WebView2 view,bool deep)
        {
            var opts=new CoreWebView2EnvironmentOptions("--disable-background-networking --disable-sync --no-first-run");
            var home=System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"Web-"+Guid.NewGuid().ToString("N"));
            var environ=await CoreWebView2Environment.CreateAsync(null,home,opts);
            await view.EnsureCoreWebView2Async(environ);
            view.CoreWebView2.WebMessageReceived+=(s,e)=>{
                foreach(string entry in e.TryGetWebMessageAsString().Split('|')){
                    var v=entry.Split(',');
                    boxes[v[0]]=new Rectangle(int.Parse(v[1]),int.Parse(v[2]),int.Parse(v[3]),int.Parse(v[4]));
                }
            };
            environ.BrowserProcessExited+=(s,e)=>closed=true;
            view.NavigateToString(html.Replace("ROW_COUNT",deep?"700":"6").Replace("FIRST_ROW",deep?"640":"0"));
        }
        static volatile bool closed;
        static Point At(string name)
        {
            var rect=boxes[name];
            return new Point(rect.Left+rect.Width/2,rect.Top+rect.Height/2);
        }
        static bool Match(ShotEditor editor,Rectangle expected)
        {
            var watch=Stopwatch.StartNew();
            while(!editor.WebMatches(expected) && watch.ElapsedMilliseconds<900)Pump(1);
            return editor.WebMatches(expected);
        }
        // Also verify the first, synchronous hit when no provider has replied.
        // Use only the rendered test page, never the desktop or a browser tab.
        static void Visual(WebView2 view,string mode)
        {
            using(var png=new System.IO.MemoryStream()){
                var task=view.CoreWebView2.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png,png);
                var time=Stopwatch.StartNew();
                while(!task.IsCompleted && time.ElapsedMilliseconds<6000)Pump(1);
                if(!task.IsCompleted || task.IsFaulted)throw new Exception("Cannot render the in-memory fixture.");
                png.Position=0;
                using(var image=new Bitmap(png)){
                    var desk=new ShotDesktop(new Rectangle(SystemInformation.VirtualScreen.Left-2700,20,
                        image.Width,image.Height),includeWindows:false);
                    desk.Windows.Add(new Rectangle(Point.Empty,image.Size));
                    int buttons=0;
                    using(var editor=new ShotEditor(ShotFrame.From(image),desk,new Prefs{ShotLoupe=false},null)){
                        editor.WebStart(At("b0"));
                        for(int i=0;i<6;i++){
                            string name="b"+i;
                            editor.WebMove(At(name));
                            if(editor.WebMatches(boxes[name]))buttons++;
                        }
                        Check(buttons==6,mode+" rendered buttons before provider reply "+buttons+"/6 "+editor.WebChain);
                    }
                }
            }
        }
        static void Run(bool deep)
        {
            boxes.Clear();closed=false;
            var area=new Rectangle(SystemInformation.VirtualScreen.Left-2840,50,2290,1460);
            using(var host=new Host{Bounds=area,ShowInTaskbar=false,StartPosition=FormStartPosition.Manual,FormBorderStyle=FormBorderStyle.None})
            using(var view=new WebView2{Dock=DockStyle.Fill}){
                host.Controls.Add(view);host.Show();host.Update();Pump(24);
                if(SystemInformation.VirtualScreen.IntersectsWith(host.Bounds))throw new Exception("Unexpected screen placement");
                System.Threading.SynchronizationContext.SetSynchronizationContext(new WindowsFormsSynchronizationContext());
                var wait=Stopwatch.StartNew();
                var init=Init(view,deep);
                while(!init.IsFaulted && boxes.Count==0 && wait.ElapsedMilliseconds<14000)Pump(2);
                if(init.IsFaulted)throw init.Exception;
                if(boxes.Count==0)throw new Exception("WebView fixture setup timeout");
                Pump(95);
                var desktop=new ShotDesktop(host.Bounds);
                string mode=deep?"700 rows, scrolled 640":"6 rows";
                Visual(view,mode);
                using(var blank=new Bitmap(host.Width,host.Height))
                using(var editor=new ShotEditor(ShotFrame.From(blank),desktop,new Prefs{ShotLoupe=false},null)){
                    var first=deep?"b1":"box";
                    editor.WebStart(At(first));
                    wait.Restart();
                    Check(Match(editor,boxes[first]),mode+" first target in "+wait.ElapsedMilliseconds+" ms "+editor.WebChain);
                    editor.WebMove(At("b0"));editor.WebMove(At("b4"));editor.WebMove(At("b3"));
                    Check(Match(editor,boxes["b3"]),mode+" rapid crossing ends on latest control "+editor.WebChain);
                    int hits=0;long max=0;
                    for(int i=0;i<6;i++){
                        string name="b"+i;
                        wait.Restart();
                        editor.WebMove(At(name));
                        if(Match(editor,boxes[name]))hits++;
                        max=Math.Max(max,wait.ElapsedMilliseconds);
                    }
                    Check(hits==6,mode+" web buttons "+hits+"/6 max "+max+" ms");
                    hits=0;
                    for(int i=5;i>=0;i--){
                        string name="b"+i;
                        editor.WebMove(At(name));
                        if(editor.WebMatches(boxes[name]))hits++;
                    }
                    Check(hits==6,mode+" instant repeat "+hits+"/6");
                    editor.WebStep(120);
                    Check(editor.WebMatches(boxes["row0"]),mode+" button to row "+editor.WebChain);
                    editor.WebStep(120);
                    var clip=new Rectangle(Point.Empty,host.ClientSize);
                    Check(editor.WebMatches(Rectangle.Intersect(clip,boxes["files"])),mode+" row to list "+editor.WebChain);
                    editor.WebStep(120);
                    Check(editor.WebMatches(Rectangle.Intersect(clip,boxes["pane"])),mode+" list to pane "+editor.WebChain);
                    editor.WebStep(120);
                    Check(editor.WebMatches(clip),mode+" pane to window");
                    editor.WebMove(At("b5"));
                    for(int i=0;i<4;i++)editor.WebStep(-120);
                    Check(editor.WebMatches(boxes["b5"]),mode+" back to a sibling button");
                    editor.WebMove(At("label1"));
                    Check(Match(editor,boxes["label1"]),mode+" label under pointer "+editor.WebChain);
                    if(!deep){
                        editor.WebMove(At("paragraph"));
                        Check(Match(editor,boxes["paragraph"]),mode+" paragraph bounds "+editor.WebChain);
                    }
                    editor.Close();
                }
                host.Close();
            }
            var shutdown=Stopwatch.StartNew();
            while(!closed && shutdown.ElapsedMilliseconds<3500)Pump(5);
        }
        [STAThread]static int Main()
        {
            Win.Init();Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
            try{Run(false);Run(true);}
            catch(Exception ex){Console.WriteLine("FAIL "+ex);failures++;}
            Console.WriteLine("Web checks={0} failures={1}",checks,failures);
            return failures>0?1:0;
        }
    }
    internal sealed partial class ShotEditor
    {
        internal void WebStart(Point p){pointer=p;Show();Update();}
        internal void WebMove(Point p){OnMouseMove(new MouseEventArgs(MouseButtons.None,0,p.X,p.Y,0));}
        internal void WebStep(int d){BrowseTargets(pointer,d);}
        internal bool WebMatches(Rectangle r){return Almost(Document.Area,r,4);}
        internal string WebChain{get{return Document.Area+" in "+String.Join(" ",targets);}}
    }
}
