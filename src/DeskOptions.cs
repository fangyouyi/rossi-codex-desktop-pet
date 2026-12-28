using System;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

namespace Rossi
{
    // Window placement and view settings are independent of the user's text.
    // A resize or a drag never rewrites the prompt store or its backup.
    internal sealed class DeskOptions
    {
        public double Width = DeskWindow.W, Height = DeskWindow.H;
        public bool ShowToday = true, FoldToday, PinToday = true;
        public int? TodayX, TodayY;
        string path;
        internal static DeskOptions Read(string folder)
        {
            var file = Path.Combine(folder,"desk-view.json");
            var options = new DeskOptions();
            try
            {
                if(File.Exists(file) && new FileInfo(file).Length < 8192)
                    options = new JavaScriptSerializer().Deserialize<DeskOptions>(File.ReadAllText(file)) ?? options;
            }
            catch(Exception) { options = new DeskOptions(); }
            if(!(options.Width>=620 && options.Width<=10000)) options.Width=DeskWindow.W;
            if(!(options.Height>=440 && options.Height<=10000)) options.Height=DeskWindow.H;
            options.path = file;
            return options;
        }

        internal bool Save()
        {
            var temporary = path+"."+DeskBook.Id()+".tmp";
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.WriteAllText(temporary,new JavaScriptSerializer().Serialize(this),new UTF8Encoding(false));
                if(File.Exists(path))
                {
                    if((File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)return false;
                    File.Replace(temporary,path,null);
                }
                else File.Move(temporary,path);
                return true;
            }
            catch(IOException) { return false; }
            catch(UnauthorizedAccessException) { return false; }
            finally
            {
                try { if(File.Exists(temporary))File.Delete(temporary); }
                catch(IOException){}
                catch(UnauthorizedAccessException){}
            }
        }
    }
}
