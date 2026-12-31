using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;
using Accessibility;

namespace Rossi
{
    internal sealed partial class ShotDesktop
    {
        [DllImport("user32.dll")]static extern bool ScreenToClient(IntPtr window,ref Point p);
        [DllImport("user32.dll")]static extern IntPtr ChildWindowFromPointEx(IntPtr parent,Point p,uint flags);
        [DllImport("user32.dll")]static extern bool GetClientRect(IntPtr window,out Win.Bounds bounds);
        [DllImport("user32.dll")]static extern bool ClientToScreen(IntPtr window,ref Point p);
        internal Rectangle WindowAt(Point p,out IntPtr handle)
        {
            for(int i=0;i<Windows.Count;i++){
                if(!Windows[i].Contains(p))continue;
                handle=Windows.Count==windowIds.Count?windowIds[i]:IntPtr.Zero;
                return Windows[i];
            }
            handle=IntPtr.Zero;
            return ShotGeometry.Window(p,Windows,Monitors);
        }
        internal Point Absolute(Point p){return new Point(p.X+Bounds.X,p.Y+Bounds.Y);}
        // Walk only descendants of the original topmost window. The capture
        // overlay itself sits above them by the time the pointer starts moving.
        internal IntPtr Children(IntPtr root,Point p,Rectangle box,List<Rectangle> parts,out bool nonClient)
        {
            nonClient=false;
            IntPtr node=root;
            for(int depth=0;depth<14 && node!=IntPtr.Zero;depth++){
                Point pt=Absolute(p);
                if(!ScreenToClient(node,ref pt))break;
                Win.Bounds b;
                if(depth==0 && GetClientRect(node,out b)){
                    Point origin=Point.Empty;
                    if(ClientToScreen(node,ref origin)){
                        var client=Rectangle.Intersect(Local(new Rectangle(origin.X,origin.Y,b.right,b.bottom)),box);
                        if(!client.Contains(p)){nonClient=true;return IntPtr.Zero;}
                        if(client.Width>12 && client.Height>12 && client!=box)parts.Add(client);
                    }
                }
                IntPtr child=ChildWindowFromPointEx(node,pt,1|4);
                // WebView2 and Chromium expose their document through an
                // input-transparent host beneath the compositing surface.
                // Only descend through recognised proxies when the ordinary
                // hit test has no child. Never select arbitrary overlays.
                if(child==IntPtr.Zero || child==node){
                    var proxy=ChildWindowFromPointEx(node,pt,1);
                    if(proxy==IntPtr.Zero || proxy==node)break;
                    var tag=new System.Text.StringBuilder(96);
                    Win.GetClassName(proxy,tag,tag.Capacity);
                    string name=tag.ToString();
                    if(!name.Equals("Chrome_RenderWidgetHostHWND",StringComparison.Ordinal) && !name.StartsWith("WindowsForms10.Window",StringComparison.Ordinal))break;
                    child=proxy;
                }
                if(!Win.GetWindowRect(child,out b))break;
                var item=Rectangle.Intersect(Local(Rectangle.FromLTRB(b.left,b.top,b.right,b.bottom)),box);
                if(!item.Contains(p) || item.Width<8 || item.Height<8)break;
                if(item!=box)parts.Add(item);
                node=child;box=item;
            }
            return node;
        }
    }

    // Older controls expose hit rectangles through MSAA. The index calls
    // this on a background thread and never requests text or names.
    internal static class ShotAccess
    {
        [DllImport("oleacc.dll")]internal static extern int AccessibleObjectFromWindow(
            IntPtr window,uint id,ref Guid iid,[MarshalAs(UnmanagedType.Interface)]out IAccessible accessible);
        internal static bool ReportRows(IntPtr window,Func<int,int> child,int count,Point offset,
            Rectangle client,List<Rectangle> rows,int start,bool tree)
        {
            IAccessible obj;
            Guid iid=typeof(IAccessible).GUID;
            if(AccessibleObjectFromWindow(window,0xfffffffc,ref iid,out obj)!=0 || obj==null)return false;
            try{
                for(int i=0;i<count && unchecked((uint)(Environment.TickCount-start))<150;i++){
                    int x,y,w,h;
                    int id=child(i);
                    if(id==0)break;
                    obj.accLocation(out x,out y,out w,out h,id);
                    if(w<=0 || h<=0 || w>64000 || h>client.Height || y-offset.Y>=client.Bottom)break;
                    if(tree){x=client.X+offset.X;w=client.Width;}
                    var r=Rectangle.Intersect(client,new Rectangle(x-offset.X,y-offset.Y,w,h));
                    if(r.Width<=1 || r.Height<=1)continue;
                    rows.Add(r);
                }
                return rows.Count!=0;
            }finally{
                if(Marshal.IsComObject(obj))Marshal.ReleaseComObject(obj);
            }
        }
        internal static void Probe(IntPtr window,Point p,Point offset,List<Rectangle> boxes,int start)
        {
            IAccessible obj;
            Guid iid=typeof(IAccessible).GUID;
            if(AccessibleObjectFromWindow(window,0xfffffffc,ref iid,out obj)!=0 || obj==null)return;
            var leases=new List<IAccessible>{obj};
            try{
                for(int i=0;i<12 && unchecked((uint)(Environment.TickCount-start))<=230;i++){
                    var target=obj.accHitTest(p.X,p.Y);
                    if(target==null)break;
                    var child=target as IAccessible;
                    bool same=Object.ReferenceEquals(child,obj);
                    if(child!=null){leases.Add(child);obj=child;}
                    else if(!(target is int))break;
                    int x,y,w,h;
                    obj.accLocation(out x,out y,out w,out h,child!=null?0:(int)target);
                    if(w>=8 && h>=8 && w<=64000 && h<=64000 && new Rectangle(x,y,w,h).Contains(p))
                        boxes.Add(new Rectangle(x-offset.X,y-offset.Y,w,h));
                    if(child==null || same)break;
                }
            }
            finally{
                for(int i=leases.Count-1;i>=0;i--)if(Marshal.IsComObject(leases[i]))Marshal.ReleaseComObject(leases[i]);
            }
        }
    }
}
