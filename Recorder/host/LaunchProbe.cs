using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Windows;
using System.Windows.Controls;

// Inspect the actual compiled binaries. Only the private test directory
// contains a second copy of this helper named Rossi.Recorder.exe. Clicking
// the real toolbar launches that inert copy. Neither window is displayed.
internal static class LaunchProbe
{
    const BindingFlags Members=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
    static object New(Type type,params object[] args)
    {return Activator.CreateInstance(type,Members,null,args,null);}
    static object Value(object obj,string name)
    {return obj.GetType().GetProperty(name,Members).GetValue(obj,null);}
    static IDictionary<string,FrameworkElement> Actions(object window)
    {return (IDictionary<string,FrameworkElement>)Value(window,"Elements");}
    static void Require(bool condition,string message)
    {if(!condition)throw new InvalidOperationException(message);}
    [STAThread]
    static int Main(string[] args)
    {
        var self=Assembly.GetExecutingAssembly();
        var dir=AppDomain.CurrentDomain.BaseDirectory;
        string proof=Path.Combine(dir,"hit.txt");
        if(Path.GetFileName(self.Location).Equals("Rossi.Recorder.exe",StringComparison.OrdinalIgnoreCase)) {
            File.WriteAllText(proof,Environment.CurrentDirectory);
            return 0;
        }
        try {
            string stub=Path.Combine(dir,"Rossi.Recorder.exe");
            Require(AssemblyName.GetAssemblyName(stub).FullName==self.GetName().FullName,"inert test launcher");
            var working=Directory.CreateDirectory(Path.Combine(dir,"isolated")).FullName;
            Environment.CurrentDirectory=working;
            var host=Assembly.LoadFrom(Path.Combine(dir,"Rossi.exe"));
            var store=New(host.GetType("Rossi.DeskStore",true),working);
            var desk=host.GetType("Rossi.DeskWindow",true);
            var window=(Window)New(desk,store,false,false,true,null,null,null,null,null);
            try {
                desk.GetMethod("Build",Members).Invoke(window,null);
                var button=(Button)Actions(window)["recorder"];
                Require(button.IsEnabled && !window.IsVisible,"offscreen release toolbar");
                button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                for(int i=0;i<100 && !File.Exists(proof);++i)Thread.Sleep(40);
                Require(File.Exists(proof) && File.ReadAllText(proof).TrimEnd('\\')==dir.TrimEnd('\\'),
                    "button must launch the companion from the executable directory");
                Console.WriteLine("PASS released host launches same-directory peer from a different current directory");
            } finally {window.Close();}
            var recorder=Assembly.LoadFrom(Path.Combine(dir,"payload","Rossi.Recorder.exe"));
            var config=New(recorder.GetType("Rossi.Recording.Config",true));
            config.GetType().GetField("Theme").SetValue(config,1);
            using(var app=(IDisposable)New(recorder.GetType("Rossi.Recording.DesktopRecorder",true),
                    config,Path.Combine(working,"test-only.json"),true,null)) {
                var panel=(Window)Value(app,"View");
                var controls=Actions(panel);
                foreach(string key in new[]{"begin","fps","resolution","quality","folder","replay","settings","profileGame","profileVideo"})
                    Require(controls.ContainsKey(key),"missing actual button "+key);
                Require(!panel.IsVisible && !(bool)Value(app,"Active"),"no user data or recording on construction");
                using(var art=recorder.GetManifestResourceStream("Rossi.Portrait"))
                    Require(art!=null && art.Length>10000,"embedded portrait");
                Console.WriteLine("PASS released recorder constructs its panel, profiles and selectors without starting capture");
            }
            return 0;
        } catch(Exception ex) {Console.Error.WriteLine(ex);return 1;}
    }
}
