using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;
using Accessibility;

namespace Rossi
{
    internal sealed partial class ShotControlIndex
    {
        // For a very long page, the first visible row may be hundreds of
        // siblings from the start. Hit test against the frozen window's own
        // accessibility object, then walk up the path rather than down the
        // entire document. No global hit test through the screenshot window.
        enum Role
        {
            Window=9,Client=10,Document=15,Link=30,List=33,Item=34,Row=28,
            Graphic=40,Static=41,Text=42,Button=43,Check=44,Radio=45,Combo=46
        }
        void WebGeometry(Request query,Map map)
        {
            var e=query.Item;
            if(e.Map!=null && e.Map.Cold)System.Threading.Thread.Sleep(e.Attempts==2?16:38);
            if(query.Expired)return;
            if(e.Map==null || !e.Map.PointOnly){
                try{Walk(query,map);}catch(COMException){}
                if(query.Expired || (map.Cold?e.Attempts==1:map.Complete && !map.PointOnly))return;
            }
            map.PointOnly=true;
            map.Cold=e.Attempts<4 && map.Panes.Count==0;
            // The first hit test can return just the document while a
            // renderer starts up. A bounded retry also covers a stationary
            // pointer. The UI thread never sleeps or waits for the provider.
            IAccessible document;
            Guid iid=typeof(IAccessible).GUID;
            if(ShotAccess.AccessibleObjectFromWindow(e.Window,0xfffffffc,ref iid,out document)!=0 || document==null)return;
            var leases=new List<IAccessible>{document};
            try{
                var p=query.Point;
                var target=document.accHitTest(p.X+origin.X,p.Y+origin.Y);
                // A renderer may answer a new point with CHILDID_SELF and
                // cache the actual hit only after a cross-process round trip.
                // Retry on this worker, not on the next WM_MOUSEMOVE.
                for(int i=0;i<2 && (target==null || target is int && (int)target==0) &&
                    !query.Expired && !e.MovedOn;i++){
                    System.Threading.Thread.Sleep(i==0?10:26);
                    if(query.Expired)return;
                    target=document.accHitTest(p.X+origin.X,p.Y+origin.Y);
                }
                var hit=target as IAccessible;
                int id=0;
                if(hit!=null)leases.Add(hit);
                else if(target is int){hit=document;id=(int)target;}
                else return;
                Rectangle client=Rectangle.Intersect(e.Root,e.Client);
                for(int depth=0;depth<14 && !query.Expired;depth++){
                    var role=(Role)Convert.ToInt32(hit.get_accRole(id));
                    if(role==Role.Document || role==Role.Window || role==Role.Client)break;
                    int x,y,w,h;
                    hit.accLocation(out x,out y,out w,out h,id);
                    // Clip before reducing to local int coordinates. DOM
                    // containers can be much taller than 64K physical pixels.
                    long l=(long)x-origin.X,t=(long)y-origin.Y;
                    if(w>0 && h>0 && l<=p.X && l+w>p.X && t<=p.Y && t+h>p.Y){
                        var box=Rectangle.FromLTRB((int)Math.Max(l,client.Left),(int)Math.Max(t,client.Top),
                            (int)Math.Min(l+w,client.Right),(int)Math.Min(t+h,client.Bottom));
                        if(box.Width>=8 && box.Height>=8){
                            map.Cold=false;
                            if(role==Role.Row || role==Role.Item){
                                map.Rows.Add(box);
                                // Earlier hits already indexed this list and
                                // its parents. Avoid extra cross-process hops.
                                if(e.Map!=null)foreach(var pane in e.Map.Panes)
                                    if(pane.Contains(box) && Math.Abs(pane.Width-box.Width)<=4 &&
                                       pane.Height>box.Height*2)return;
                            }
                            else if(role==Role.Static)map.Labels.Add(box);
                            else map.Panes.Add(box);
                            if(role==Role.Button || role==Role.Link || role==Role.Combo || role==Role.Graphic ||
                               role==Role.Text || role==Role.Static || role==Role.Check || role==Role.Radio)
                                map.Leaves.Add(box);
                        }
                    }
                    if(id!=0){id=0;continue;}
                    if(Object.ReferenceEquals(hit,document))break;
                    var parent=hit.accParent as IAccessible;
                    if(parent==null)break;
                    leases.Add(parent);
                    if(Object.ReferenceEquals(hit,parent))break;
                    hit=parent;
                }
            }finally{
                for(int i=leases.Count-1;i>=0;i--)if(Marshal.IsComObject(leases[i]))Marshal.ReleaseComObject(leases[i]);
            }
        }
    }
}
