using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Rossi
{
    internal sealed partial class ShotControlIndex
    {
        // A small subset of the Windows UIAutomationClient.h interfaces.
        // The Framework CLR skips _VtblGapN_M entries marked SpecialName.
        // Verify every slot before the first call to an external provider.
        [ComImport,Guid("34723aff-0c9d-49d0-9896-7ab52df8cd8a"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface Client
        {
            [SpecialName]void _VtblGap1_3();
            Element FromHandle(IntPtr window);
            [SpecialName]void _VtblGap2_3();
            Element FromHandleCached(IntPtr window,Cache cache);
            [SpecialName]void _VtblGap3_5();
            Scanner RawWalker();
            Condition RawView();
            [SpecialName]void _VtblGap4_2();
            Cache MakeCache();
            [SpecialName]void _VtblGap5_40();
            void Connect(uint ms);
            [SpecialName]void _VtblGap6_1();
            void Transaction(uint ms);
        }
        [ComImport,Guid("d22108aa-8ac5-49a5-837b-37bbb3d7591e"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface Element
        {
            [SpecialName]void _VtblGap1_6();
            Element WithCache(Cache cache);
            [SpecialName]void _VtblGap2_9();
            Elements Children();
            [SpecialName]void _VtblGap3_33();
            int Kind();
            [SpecialName]void _VtblGap4_21();
            void Bounds(out Win.Bounds rect);
        }
        [ComImport,Guid("4042c624-389c-4afc-a630-9df854a541fc"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface Scanner
        {
            [SpecialName]void _VtblGap1_7();
            Element First(Element parent,Cache cache);
            [SpecialName]void _VtblGap2_1();
            Element Next(Element child,Cache cache);
        }
        [ComImport,Guid("352ffba8-0973-437c-a61f-f64cafd81df9"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface Condition {}
        [ComImport,Guid("14314595-b4bc-4055-95f2-58f2e42c9855"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface Elements
        {
            int Length();
            Element At(int index);
        }
        [ComImport,Guid("b32a92b5-bc25-4078-9c08-d7ee95c48e03"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface Cache
        {
            void Add(int id);
            [SpecialName]void _VtblGap1_3();
            void SetScope(int scope);
            [SpecialName]void _VtblGap2_1();
            void SetView(Condition view);
        }
        static class Layout
        {
            static bool Slot(Type type,string name,int number)
            {
                var method=type.GetMethod(name);
                return method!=null && Marshal.GetComSlotForMethodInfo(method)==number;
            }
            internal static readonly bool Valid=
                Slot(typeof(Client),"FromHandle",6) && Slot(typeof(Client),"FromHandleCached",10) &&
                Slot(typeof(Client),"RawWalker",16) && Slot(typeof(Client),"RawView",17) &&
                Slot(typeof(Client),"MakeCache",20) && Slot(typeof(Client),"Connect",61) &&
                Slot(typeof(Client),"Transaction",63) && Slot(typeof(Element),"WithCache",9) &&
                Slot(typeof(Element),"Children",19) && Slot(typeof(Element),"Kind",53) &&
                Slot(typeof(Element),"Bounds",75) && Slot(typeof(Scanner),"First",10) &&
                Slot(typeof(Scanner),"Next",12) && Slot(typeof(Elements),"Length",3) &&
                Slot(typeof(Elements),"At",4) && Slot(typeof(Cache),"Add",3) &&
                Slot(typeof(Cache),"SetScope",7) && Slot(typeof(Cache),"SetView",9);
        }
        // UIA control IDs from UIAutomationClient.h
        enum Kind
        {
            Button=50000,Check=50002,Combo=50003,Edit=50004,Link=50005,Image=50006,
            ListItem=50007,List=50008,MenuItem=50011,Radio=50013,ScrollBar=50014,
            Text=50020,Tree=50023,TreeItem=50024,Thumb=50027,DataGrid=50028,
            DataItem=50029,Document=50030,Header=50034,Table=50036,TitleBar=50037,Separator=50038
        }
        static void Release(object obj)
        {
            if(obj!=null)Marshal.ReleaseComObject(obj);
        }
        // All COM references live on one MTA worker, only for this traversal.
        // The editor receives plain rectangles. No names, values or text.
        void Walk(Request query,Map map)
        {
            if(!Layout.Valid || query.Expired)return;
            var id=new Guid("e22ad333-b25f-460c-83d0-0581107395c9"); // CUIAutomation8
            var client=(Client)Activator.CreateInstance(Type.GetTypeFromCLSID(id));
            Cache cache=null;Condition raw=null;Scanner scanner=null;
            var parents=new Queue<Element>();
            try{
                client.Connect(190);client.Transaction(300);
                cache=client.MakeCache();
                cache.Add(30001);cache.Add(30003); // BoundingRectangle, ControlType
                raw=client.RawView();cache.SetView(raw);
                // WPF and shell list views can return their visible children
                // together. On unknown document trees bound even a flat page
                // by advancing one sibling at a time, with both properties cached.
                bool batch=query.Item.Batch;
                cache.SetScope(batch?3:1); // Element | Children, or Element only
                if(!batch)scanner=client.RawWalker();
                var first=batch?client.FromHandleCached(query.Item.Window,cache):client.FromHandle(query.Item.Window);
                if(first==null)return;
                parents.Enqueue(first);
                int left=query.Item.Web?144:320,visited=0;
                while(parents.Count>0 && !query.Expired && left>0 && visited<24){
                    var parent=parents.Dequeue();
                    try{
                        if(batch)Batch(query,map,parents,parent,cache,visited==0,ref left);
                        else Stream(query,map,parents,parent,cache,scanner,ref left);
                    }finally{Release(parent);}
                    visited++;
                }
                map.Complete=parents.Count==0 && left>0 && !query.Expired;
            }finally{
                while(parents.Count>0)Release(parents.Dequeue());
                Release(scanner);Release(raw);Release(cache);Release(client);
            }
        }
        void Batch(Request query,Map map,Queue<Element> parents,Element parent,Cache cache,bool first,ref int left)
        {
            Elements elements=null;
            Element fresh=null;
            try{
                if(!first)fresh=parent.WithCache(cache);
                elements=(fresh??parent).Children();
                if(elements==null)return;
                int n=elements.Length();
                for(int i=0;i<n && left>0 && !query.Expired;i++){
                    left--;
                    var child=elements.At(i);
                    if(child==null)continue;
                    try{
                        if(Visit(query,map,parents,child))child=null;
                    }finally{Release(child);}
                }
            }finally{Release(elements);Release(fresh);}
        }
        void Stream(Request query,Map map,Queue<Element> parents,Element parent,Cache cache,Scanner scanner,ref int left)
        {
            var current=scanner.First(parent,cache);
            while(current!=null){
                var child=current;
                try{
                    if(query.Expired || --left<0)return;
                    if(Visit(query,map,parents,child))child=null;
                    if(left<=0 || query.Expired)return;
                    current=scanner.Next(current,cache);
                }finally{Release(child);}
            }
        }
        // A true result transfers the child reference to the parent queue.
        bool Visit(Request query,Map map,Queue<Element> parents,Element child)
        {
            Win.Bounds b;child.Bounds(out b);
            var r=Rectangle.FromLTRB(b.left-origin.X,b.top-origin.Y,b.right-origin.X,b.bottom-origin.Y);
            var e=query.Item;
            var kind=(Kind)child.Kind();
            if(e.Web){
                // Chromium may publish a zero-size document briefly when
                // accessibility is first enabled. Never cache it as complete.
                if(kind==Kind.Document && (r.Width<=0 || r.Height<=0))map.Cold=true;
                if(r.Height>Math.Max(12000,14*e.Client.Height) || r.Width>64000){
                    map.PointOnly=true;return false;
                }
            }
            if(r.Width<8 || r.Height<8 || r.Width>64000 || r.Height>64000)return false;
            if(kind==Kind.TreeItem && e.Tree){
                r.X=e.Client.Left;r.Width=e.Client.Width;
            }
            r=Rectangle.Intersect(r,Rectangle.Intersect(e.Root,e.Client));
            if(r.Width<8 || r.Height<8)return false;
            if(kind==Kind.Header)map.Headers.Add(r);
            bool tree=kind==Kind.TreeItem;
            bool item=kind==Kind.DataItem || kind==Kind.ListItem || kind==Kind.MenuItem;
            if(tree || item){
                map.Rows.Add(r);
                if(item && !e.ItemChildren)return false;
            }
            if(kind==Kind.Text){map.Labels.Add(r);return false;}
            if(kind==Kind.Thumb || kind==Kind.ScrollBar ||
               kind==Kind.Separator || kind==Kind.TitleBar)return false;
            if(!tree && !item)map.Panes.Add(r);
            if(kind==Kind.Button || kind==Kind.Check || kind==Kind.Radio || kind==Kind.Combo ||
               kind==Kind.Edit || kind==Kind.Link || kind==Kind.Image)return false;
            bool outside=!r.Contains(query.Point);
            // Cache a few visible rows together. Keep remaining nodes for a
            // later hit rather than spending the whole budget on siblings.
            bool rows=tree || kind==Kind.List || kind==Kind.Tree || kind==Kind.DataGrid || kind==Kind.Table ||
                item && map.Rows.Count<=8 && parents.Count<12;
            if(outside && (!rows || e.Map!=null && e.Map.Expanded.Contains(r))){
                map.Deferred.Add(r);return false;
            }
            if(parents.Count>=22)return false;
            parents.Enqueue(child);map.Expanded.Add(r);
            return true;
        }
    }
}
