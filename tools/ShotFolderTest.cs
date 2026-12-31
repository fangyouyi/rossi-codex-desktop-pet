using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;
using A=System.Windows.Automation;

namespace Rossi
{
    // Exercise a real Windows shell folder, off screen. Only test files are
    // enumerated. The view has no navigation history or persistent settings.
    static class ShotFolderTest
    {
        [StructLayout(LayoutKind.Sequential)]struct ViewFlags {public uint Mode,Flags;}
        [ComImport,Guid("dfd3b6b5-c10c-4be9-85f6-a66969f402f6"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface Explorer
        {
            void Initialize(IntPtr parent,ref Win.Bounds area,ref ViewFlags settings);
            void Destroy();
            void SetRect();void SetPropertyBag();void SetEmptyText();void SetFolderSettings();void Advise();void Unadvise();
            void SetOptions(uint flags);void GetOptions();
            void BrowseToIDList(IntPtr id,uint flags);void BrowseToObject();void FillFromObject();void RemoveAll();
            void GetCurrentView(ref Guid iid,[MarshalAs(UnmanagedType.Interface)]out Folder folder);
        }
        [ComImport,Guid("cde725b0-ccc9-4519-917e-325d72fab4ce"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface Folder
        {
            void GetCurrentViewMode(out uint mode);void SetCurrentViewMode(uint mode);void GetFolder();
            void Item(int index,out IntPtr id);void ItemCount(uint flags,out int count);
            void Items();void GetSelectionMarkedItem();void GetFocusedItem();void GetItemPosition();
            void GetSpacing();void GetDefaultSpacing();void GetAutoArrange();
            void SelectItem(int index,uint selection);
        }
        [DllImport("shell32.dll",CharSet=CharSet.Unicode,PreserveSig=false)]
        static extern void SHParseDisplayName(string path,IntPtr unused,out IntPtr result,uint flags,IntPtr attrs);
        [DllImport("user32.dll")]static extern uint MsgWaitForMultipleObjectsEx(uint count,IntPtr handles,uint wait,uint mask,uint flags);
        static int checks,failures,visibleTop;
        static void Check(bool ok,string label)
        {
            Console.WriteLine((ok?"PASS ":"FAIL ")+label);checks++;if(!ok)failures++;
        }
        static void Pump(int ms)
        {
            var sw=Stopwatch.StartNew();
            do{Application.DoEvents();MsgWaitForMultipleObjectsEx(0,IntPtr.Zero,1,0x04ff,4);}while(sw.ElapsedMilliseconds<ms);
        }
        // Take the reference geometry directly from the folder before the
        // editor starts, using a separate full query scoped to this control.
        static List<Rectangle> Items(IntPtr child,Rectangle pane,Point pos)
        {
            var root=A.AutomationElement.FromHandle(child);
            var type=A.AutomationElement.ControlTypeProperty;
            var head=root.FindFirst(A.TreeScope.Descendants,new A.OrCondition(
                new A.PropertyCondition(type,A.ControlType.Header),new A.PropertyCondition(type,A.ControlType.HeaderItem)));
            int start=pane.Top;
            if(head!=null)start=Math.Max(start,(int)head.Current.BoundingRectangle.Bottom-pos.Y);
            visibleTop=start;
            Console.WriteLine("Visible below header at "+start);
            var items=root.FindAll(A.TreeScope.Descendants,new A.OrCondition(
                new A.PropertyCondition(type,A.ControlType.ListItem),new A.PropertyCondition(type,A.ControlType.DataItem)));
            var rows=new List<Rectangle>();
            foreach(A.AutomationElement item in items){
                var r=item.Current.BoundingRectangle;
                if(r.IsEmpty)continue;
                var box=Rectangle.FromLTRB((int)r.Left-pos.X,(int)r.Top-pos.Y,(int)r.Right-pos.X,(int)r.Bottom-pos.Y);
                if(box.Top>=pane.Bottom)break;
                box=Rectangle.Intersect(box,pane);
                if(box.Width>pane.Width/2 && box.Height>=14 && box.Top>=start && box.Bottom<pane.Bottom)rows.Add(box);
            }
            rows.Sort((a,b)=>a.Top.CompareTo(b.Top));
            return rows;
        }
        static void Exercise(Rectangle bounds,Rectangle pane)
        {
            var desk=new ShotDesktop(bounds);
            var pt=new Point(pane.Left+122,pane.Top+132);
            var parts=new List<Rectangle>();IntPtr root;
            bool nonClient;
            var window=desk.WindowAt(pt,out root);var child=desk.Children(root,pt,window,parts,out nonClient);
            if(child==IntPtr.Zero || child==root)throw new InvalidOperationException("Missing shell view");
            var reference=Task.Run(()=>Items(child,pane,bounds.Location));
            var timer=Stopwatch.StartNew();
            while(!reference.IsCompleted && timer.ElapsedMilliseconds<5000)Pump(3);
            if(!reference.IsCompleted)throw new TimeoutException("Shell item enumeration");
            var rows=reference.GetAwaiter().GetResult();
            Check(rows.Count>=6,"shell file rows="+rows.Count);
            if(rows.Count<6)return;
            using(var page=new Bitmap(bounds.Width,bounds.Height))
            using(var e=new ShotEditor(ShotFrame.From(page),desk,new Prefs(),null)){
                e.Show();Pump(35);
                var row=rows[0];
                var first=new Point(row.Left+row.Width/3,row.Top+row.Height/2);
                timer.Restart();e.FolderMove(first);
                while(e.Document.Area!=row && timer.ElapsedMilliseconds<1300)Pump(3);
                Check(e.Document.Area==row,"first shell row "+timer.ElapsedMilliseconds+" ms "+e.Document.Area+" expected "+row);
                int hits=0,n=0;
                foreach(var box in rows){
                    for(int j=0;j<5;j++){
                        e.FolderMove(new Point(box.Left+(1+2*j)*box.Width/10,box.Top+box.Height/2));
                        if(e.Document.Area==box && e.FolderView==box)hits++;
                        n++;Pump(2);
                    }
                }
                Check(hits==n,"moving across files "+hits+"/"+n);
                int skipped=0,gaps=0,wrong=0;
                for(int i=1;i<rows.Count;i++){
                    var prev=rows[i-1];var next=rows[i];
                    int gap=next.Top-prev.Bottom;
                    if(gap<0 || gap>Math.Min(12,prev.Height/3))continue;
                    for(int y=prev.Bottom-2;y<=next.Top+2;y++){
                        var expected=y<prev.Bottom+gap/2?prev:next;
                        e.FolderMove(new Point(first.X,y));
                        if(e.Document.Area==pane || e.Document.Area==window)skipped++;
                        if(e.Document.Area!=expected || e.FolderView!=expected)wrong++;
                        if(y>=prev.Bottom && y<next.Top)gaps++;
                    }
                }
                Check(wrong==0,"file separators tested="+gaps+" wrong="+wrong+" pane flashes="+skipped);
                int overlap=0;
                for(int y=visibleTop;y<row.Top;y++){
                    e.FolderMove(new Point(first.X,y));
                    var current=e.Document.Area;
                    if(current.Height<pane.Height/2 && current.Top<visibleTop)overlap++;
                }
                Check(overlap==0,"partial file rows do not capture the fixed header, overlaps="+overlap);
                e.FolderMove(first);e.FolderWheel(120);
                Check(e.Document.Area==pane,"wheel selects the files pane "+e.Document.Area);
                e.FolderWheel(120);
                Check(e.Document.Area==window,"wheel selects the whole shell host");
                e.FolderWheel(-120);e.FolderWheel(-120);
                Check(e.Document.Area==row,"wheel returns to the file");
                e.Close();
            }
        }
        static void Run(string path)
        {
            using(var host=new Form{FormBorderStyle=FormBorderStyle.None,StartPosition=FormStartPosition.Manual,
                  ShowInTaskbar=false,Bounds=new Rectangle(SystemInformation.VirtualScreen.Left-1940,50,1560,1035)}){
                host.Show();host.Update();Pump(50);
                var browser=(Explorer)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("71F96385-DDD6-48D3-A0C1-AE06E8B055FB")));
                var rect=new Win.Bounds{left=140,top=101,right=1440,bottom=920};
                var flags=new ViewFlags{Mode=4};
                bool initialized=false;
                try{
                    browser.SetOptions(0xc9);
                    browser.Initialize(host.Handle,ref rect,ref flags);initialized=true;
                    IntPtr pidl;SHParseDisplayName(path,IntPtr.Zero,out pidl,0,IntPtr.Zero);
                    try{browser.BrowseToIDList(pidl,0);}finally{Marshal.FreeCoTaskMem(pidl);}
                    Pump(500);
                    var iid=typeof(Folder).GUID;Folder folder;
                    browser.GetCurrentView(ref iid,out folder);
                    try{
                        uint mode;folder.GetCurrentViewMode(out mode);
                        if(mode!=4){folder.SetCurrentViewMode(4);Pump(220);}
                        int count=0;
                        for(int i=0;i<50 && count!=52;i++){Pump(30);folder.ItemCount(2,out count);}
                        Check(count==52,"isolated Windows folder contains "+count+" files");
                        Rectangle pane=Rectangle.FromLTRB(rect.left,rect.top,rect.right,rect.bottom);
                        Exercise(host.Bounds,pane);
                        folder.SelectItem(count-1,0x40000009); // ensure visible without taking focus
                        Pump(245);
                        Console.WriteLine("Shell after scrolling to item "+count);
                        Exercise(host.Bounds,pane);
                    }finally{Marshal.ReleaseComObject(folder);}
                }finally{
                    if(initialized)browser.Destroy();
                    Marshal.ReleaseComObject(browser);host.Close();
                }
            }
        }
        [STAThread]static int Main()
        {
            Win.Init();Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
            var path=Path.Combine(Path.GetTempPath(),"RossiFiles-"+Guid.NewGuid().ToString("N"));
            var files=new List<string>();
            try{
                Directory.CreateDirectory(path);
                for(int i=0;i<52;i++){
                    string name=Path.Combine(path,"Report-"+i.ToString("D3")+".txt");
                    File.WriteAllText(name,"Rossi test");files.Add(name);
                }
                Run(path);
            }catch(Exception ex){Console.WriteLine("FAIL "+ex.GetType().Name+" "+ex.HResult.ToString("X8")+" "+ex.Message);failures++;}
            finally{
                foreach(var file in files)File.Delete(file);
                if(Directory.Exists(path))Directory.Delete(path);
            }
            Console.WriteLine("Shell checks={0} failures={1}",checks,failures);
            return failures==0?0:1;
        }
    }
    internal sealed partial class ShotEditor
    {
        internal void FolderMove(Point at){OnMouseMove(new MouseEventArgs(MouseButtons.None,0,at.X,at.Y,0));}
        internal void FolderWheel(int delta){OnMouseWheel(new MouseEventArgs(MouseButtons.None,0,pointer.X,pointer.Y,delta));}
        internal Rectangle FolderView {get{return View;}}
    }
}
