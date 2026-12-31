using System;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using System.Drawing;
using System.Diagnostics;

namespace Rossi
{
    internal static class UpdateTest
    {
        static void Check(bool ok,string what)
        {
            if(!ok)throw new Exception(what);
            Console.WriteLine("PASS "+what);
        }
        [STAThread]
        static int Main(string[] args)
        {
            try{
                Application.EnableVisualStyles();
                string root=args[0],dist=args[1],file=args[2];
                var desk=Directory.CreateDirectory(Path.Combine(root,"Desktop")).FullName;
                var startup=Directory.CreateDirectory(Path.Combine(root,"Startup")).FullName;
                var data=Directory.CreateDirectory(Path.Combine(root,"Data")).FullName;
                var apps=AppLink.Installed(root,desk,startup,data);
                Check(apps.Count==(file.Contains("Suite")?2:1),"expected components");
                foreach(var app in apps){
                    app.FirstRun(false);
                    Check(app.Target(false)==app.Exe && app.Target(true)==null,"automatic desktop shortcut, no startup by default");
                    app.Set(true,true);
                    dynamic shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
                    dynamic link=shell.CreateShortcut(Path.Combine(startup,app.Name+".lnk"));
                    Check(app.Target(true)==app.Exe && link.Arguments==(app.Product=="Rossi Recorder"?"/startup":""),"login target and arguments");
                    app.Set(true,false);
                    File.Delete(Path.Combine(desk,app.Name+".lnk"));
                    app.FirstRun(false);
                    Check(app.Target(true)==null && app.Target(false)==null,"startup off and manual desktop deletion respected");
                    app.Set(false,true);
                    Check(app.Target(false)==app.Exe,"restore shortcut");
                    app.Set(false,false);
                    string conflict=Path.Combine(desk,app.Name+".lnk");
                    dynamic other=shell.CreateShortcut(conflict);
                    other.TargetPath=Application.ExecutablePath;other.Save();
                    bool blocked=false;
                    try{app.Set(false,true);}catch(IOException){blocked=true;}
                    Check(blocked && shell.CreateShortcut(conflict).TargetPath==Application.ExecutablePath,"unrelated shortcut preserved");
                    File.Delete(conflict);
                    app.Set(false,true);
                }
                string feed=File.ReadAllText(Path.Combine(dist,"Rossi-Update.json"));
                var plan=RossiUpdate.Parse(apps,feed);
                Check(plan!=null && plan.Package==file,"choose matching ZIP");
                var prefs=Path.Combine(root,"preferences.json");
                File.WriteAllText(prefs,"fixture");
                var previous=apps.Select(a=>a.Version).ToArray();
                bool rejected=false;
                using(var broken=new MemoryStream(new byte[32])){
                    try{plan.Apply(broken);}catch(InvalidDataException){rejected=true;}
                }
                Check(rejected && previous.SequenceEqual(apps.Select(a=>a.Version)),"reject tampered ZIP");
                string backup;
                using(var zip=File.OpenRead(Path.Combine(dist,file))){
                    string busy=Path.ChangeExtension(apps.Last().Exe,".sha256");
                    bool failed=false;
                    using(File.Open(busy,FileMode.Open,FileAccess.Read,FileShare.None)){
                        try{plan.Apply(zip);}catch(IOException){failed=true;}
                    }
                    Check(failed && previous.SequenceEqual(apps.Select(a=>a.Version)),"rollback on late file lock");
                    if(args.Length>3){
                        plan=RossiUpdate.Check(apps);
                        Check(plan!=null && plan.Package==file,"public feed");
                        backup=plan.Install(null);
                    }else backup=plan.Apply(zip);
                }
                Check(RossiUpdate.Parse(apps,feed)==null,"up to date after install");
                Check(File.ReadAllText(prefs)=="fixture" && apps.All(a=>a.Target(false)==a.Exe),"preserves data and shortcuts");
                for(int i=0;i<apps.Count;i++){
                    var old=Path.Combine(backup,Path.GetFileName(apps[i].Exe));
                    Check(new Version(FileVersionInfo.GetVersionInfo(old).FileVersion)==previous[i],"previous executable intact");
                }
                using(var form=new LaunchOptions(apps)){
                    form.StartPosition=FormStartPosition.Manual;
                    form.Location=new Point(SystemInformation.VirtualScreen.Left-4000,-2000);
                    ((Form)form).Show();Application.DoEvents();
                    using(var bmp=new Bitmap(form.Width,form.Height)){
                        form.DrawToBitmap(bmp,new Rectangle(Point.Empty,bmp.Size));
                        bmp.Save(Path.Combine(root,"launch.png"),System.Drawing.Imaging.ImageFormat.Png);
                    }
                    Check(form.Controls.OfType<CheckBox>().Count()==apps.Count*2,"desktop and startup controls for each app");
                }
                return 0;
            }catch(Exception e){Console.Error.WriteLine(e);return 1;}
        }
    }
}
