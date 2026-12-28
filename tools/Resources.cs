using System;
using System.Drawing;
using System.Diagnostics;
using System.Windows.Forms;

namespace Rossi
{
    static class Resources
    {
        static Process self=Process.GetCurrentProcess();
        static int Read(string name)
        {
            GC.Collect();GC.WaitForPendingFinalizers();GC.Collect();Application.DoEvents();self.Refresh();
            Console.WriteLine("{0} handles {1} GDI {2} USER {3} private {4:F1} MiB",name,self.HandleCount,Win.GetGuiResources(self.Handle,0),Win.GetGuiResources(self.Handle,1),self.PrivateMemorySize64/1048576f);
            return self.HandleCount;
        }
        [STAThread] static int Main()
        {
            Win.Init();Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
            int ok=0;
            using(var layer=new Layer())
            using(var pane=new Acrylic())
            {
                var rect=new Rectangle(-2360,-1536,178,44);
                layer.Clear(rect.Size).Clear(Color.FromArgb(100,Color.White));layer.Present(rect.Location,255);
                pane.Under(layer,rect,22);
                Read("setup");
                foreach(string exercise in new[]{"bounds","theme","hide","resize","steady"})
                {
                    int initialized=0,finish=0;
                    for(int i=0;i<500;i++)
                    {
                        if(exercise=="theme")pane.Theme(i%2==0);
                        if(exercise=="hide")pane.Hide();
                        if(exercise=="bounds")rect.Width=150+(i%83);
                        if(exercise=="resize"){
                            layer.Clear(new Size(178+i%83,44+i%35)).Clear(Color.FromArgb(110,Color.White));
                            layer.Present(rect.Location,255);
                        }
                        pane.Under(layer,rect,22);
                        Application.DoEvents();
                        if(i==29)initialized=Read(exercise+" begin");
                        if(i==499)finish=Read(exercise+" end");
                    }
                    if(finish-initialized>45)ok++;
                }
            }
            Read("closed");return ok>0?1:0;
        }
    }
}
