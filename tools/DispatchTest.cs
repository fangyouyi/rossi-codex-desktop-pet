using System;
using System.Drawing;
using System.Windows.Forms;
using System.Runtime.InteropServices;
namespace Rossi
{
    // Send messages only to the renderer this test owns, off the desktop.
    // No cursor repositioning, injected device input or foreground changes.
    static class DispatchTest
    {
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern IntPtr SendMessage(IntPtr self,int msg,IntPtr button,IntPtr point);
        static int n,failed;
        static void Check(bool ok,string s){n++;if(!ok)failed++;Console.WriteLine((ok?"PASS ":"FAIL ")+s);}
        static void Tick(SettingsFlyout menu)
        {
            for(int i=0;i<21;i++){menu.Update(.025);Application.DoEvents();}
        }
        static void Send(SettingsFlyout menu,int message,Point xy,int buttons)
        {
            if(SystemInformation.VirtualScreen.IntersectsWith(menu.Face.ActualBounds))throw new InvalidOperationException("Test area not isolated.");
            SendMessage(menu.Face.Handle,message,new IntPtr(buttons),new IntPtr((xy.X&65535)|((xy.Y&65535)<<16)));
        }
        static void Click(SettingsFlyout menu,Key element)
        {
            var p=menu.Midpoint(element);
            Send(menu,0x200,p,0);
            Send(menu,0x201,p,1);
            Send(menu,0x202,p,0);
            Tick(menu);
        }
        [STAThread] static int Main()
        {
            Win.Init();Application.EnableVisualStyles();
            var prefs=new Prefs();var timer=new ClockState(prefs);var data=new Inbox();
            var safe=SystemInformation.VirtualScreen;
            var box=new Rectangle(safe.Left-5800,safe.Top-2700,3840,2080);
            var foot=new Point(box.Right-108,box.Bottom-31);
            int callbacks=0;Key last=Key.None;
            using(var draw=new Painter())
            using(var sheet=new SettingsFlyout(prefs,data,timer,draw,()=>{},(key,value)=>{
                callbacks++;last=key;
                if(key==Key.Size)prefs.Size=value;
                if(key==Key.Black)prefs.Dark=true;
            },true))
            {
                foreach(float dpi in new[]{1f,1.25f,1.5f,1.75f,2f,2.5f,3f})
                {
                    string suffix=" @"+dpi;
                    prefs.Dark=false;sheet.View.SetTab(0,true);
                    sheet.Show(box,foot,(int)(136*dpi),dpi,false,false,false);
                    Tick(sheet);
                    Check(box.Contains(sheet.Face.ActualBounds) && !sheet.Face.ActualBounds.Contains(foot),"visible bounds"+suffix);
                    Click(sheet,Key.Style);
                    Check(sheet.View.Tab==1,"WM click changes tab"+suffix);
                    Click(sheet,Key.Black);Check(last==Key.Black && prefs.Dark,"WM click hits theme"+suffix);
                    var center=sheet.Midpoint(Key.Size);
                    Send(sheet,0x201,center,1);
                    Send(sheet,0x200,new Point(10000,center.Y),1);
                    Check(prefs.Size==380,"WM drag to upper limit"+suffix);
                    Send(sheet,0x202,new Point(-7,center.Y),0);
                    Check(prefs.Size==120 && sheet.View.Down==Key.None,"negative coordinate release"+suffix);
                    Click(sheet,Key.Companion);Click(sheet,Key.Next);
                    Check(sheet.View.Tab==2 && sheet.View.Option>0,"WM action carousel"+suffix);
                    Click(sheet,Key.Play);Check(last==Key.Play,"button callback"+suffix);
                    Click(sheet,Key.CustomTimer);Check(last==Key.CustomTimer,"custom timing hit area"+suffix);
                    Click(sheet,Key.Close);
                    Check(!sheet.Showing && sheet.Face.Errors==0,"clean close"+suffix);
                }
            }
            Console.WriteLine("Checks="+n+" failures="+failed+" callbacks="+callbacks);
            return failed==0?0:1;
        }
    }
}
