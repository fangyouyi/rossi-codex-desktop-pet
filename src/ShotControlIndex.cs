using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace Rossi
{
    // Window geometry belongs to one frozen screenshot. A response from a
    // provider may arrive late: cache the bounds for its original HWND and
    // always re-hit-test the current pointer instead of restoring an old hit.
    internal sealed partial class ShotControlIndex
    {
        sealed class Map
        {
            internal readonly List<Rectangle> Rows=new List<Rectangle>();
            internal readonly List<Rectangle> Panes=new List<Rectangle>();
            internal readonly List<Rectangle> Labels=new List<Rectangle>();
            internal readonly List<Rectangle> Leaves=new List<Rectangle>();
            internal bool PointOnly,Cold;
            internal readonly List<Rectangle> Headers=new List<Rectangle>();
            // A completed walk covers the window except for the branches
            // that did not contain its pointer. Re-entering any of these
            // must work even without another mouse move or a timer.
            internal readonly HashSet<Rectangle> Expanded=new HashSet<Rectangle>();
            internal readonly HashSet<Rectangle> Deferred=new HashSet<Rectangle>();
            internal bool Complete;
            internal bool Missing(Point p)
            {
                foreach(var r in Deferred)if(r.Contains(p))return true;
                return false;
            }
            internal void ClipRows()
            {
                // A scrolled shell view can report an item's original bounds
                // even when a fixed column header hides part of that item.
                foreach(var header in Headers){
                    for(int i=Rows.Count-1;i>=0;i--){
                        var row=Rows[i];
                        if(row.Top>=header.Bottom || row.Bottom<=header.Top ||
                            Rectangle.Intersect(header,row).Width*4<row.Width*3)continue;
                        if(row.Bottom-header.Bottom<9)Rows.RemoveAt(i);
                        else Rows[i]=Rectangle.FromLTRB(row.Left,header.Bottom,row.Right,row.Bottom);
                    }
                }
            }
            internal Rectangle Hit(Point at,List<Rectangle> parts,List<Rectangle> labels=null)
            {
                foreach(var pane in Panes)if(pane.Contains(at))parts.Add(pane);
                if(labels!=null)foreach(var text in Labels)if(text.Contains(at))labels.Add(text);
                var hit=Rectangle.Empty;
                var above=Rectangle.Empty;
                var below=Rectangle.Empty;
                foreach(var r in Rows){
                    if(at.X<r.Left || at.X>=r.Right)continue;
                    if(at.Y>=r.Top && at.Y<r.Bottom){
                        parts.Add(r);hit=r;
                    }else if(r.Bottom<=at.Y){
                        if(above.IsEmpty || r.Bottom>above.Bottom)above=r;
                    }else if(below.IsEmpty || r.Top<below.Top)below=r;
                }
                if(!hit.IsEmpty || above.IsEmpty || below.IsEmpty)return hit;
                // Explorer separates adjacent file rows by a narrow gap.
                // Split the hit area at its midpoint without growing the crop.
                int gap=below.Top-above.Bottom;
                if(gap<=0 || gap>12 || gap*3>Math.Min(above.Height,below.Height) ||
                    Math.Abs(above.Left-below.Left)>3 || Math.Abs(above.Right-below.Right)>3)
                    return Rectangle.Empty;
                hit=at.Y<above.Bottom+gap/2?above:below;
                parts.Add(hit);
                return hit;
            }
        }
        sealed class Entry
        {
            internal IntPtr Window;
            internal Rectangle Root,Client;
            internal bool Tree,Classic,View,Modern,Batch,Loading,ItemChildren,Web;
            internal volatile bool MovedOn;
            internal int Last,Attempts;
            internal Point Spot;
            internal Map Map;
        }
        readonly Dictionary<IntPtr,Entry> entries=new Dictionary<IntPtr,Entry>();
        readonly Point origin;
        internal ShotControlIndex(Point offset){origin=offset;}
        [DllImport("user32.dll")]static extern bool GetClientRect(IntPtr window,out Win.Bounds b);
        [DllImport("user32.dll")]static extern bool ClientToScreen(IntPtr window,ref Point point);
        [DllImport("user32.dll",EntryPoint="SendMessageTimeoutW")]
        static extern IntPtr ReadNumber(IntPtr window,uint msg,IntPtr index,IntPtr arg,uint mode,uint wait,out IntPtr result);
        [DllImport("user32.dll",EntryPoint="SendMessageTimeoutW")]
        static extern IntPtr ReadRect(IntPtr window,uint msg,IntPtr index,out Win.Bounds r,uint mode,uint wait,out IntPtr result);

        static bool Is(string name,string control)
        {
            return name.Equals(control,StringComparison.OrdinalIgnoreCase) ||
                name.StartsWith("WindowsForms10."+control+".",StringComparison.OrdinalIgnoreCase);
        }
        Entry Describe(IntPtr window,Rectangle root)
        {
            var name=new StringBuilder(128);
            Win.GetClassName(window,name,name.Capacity);
            string type=name.ToString();
            var e=new Entry{Window=window,Root=root,Client=root,
                Tree=Is(type,"SysTreeView32"),View=Is(type,"SysListView32"),
                Classic=Is(type,"ListBox") || Is(type,"ComboLBox"),
                Modern=type.StartsWith("HwndWrapper[",StringComparison.Ordinal) ||
                    type.StartsWith("Chrome_",StringComparison.Ordinal) ||
                    type.StartsWith("Mozilla",StringComparison.Ordinal) ||
                    type.StartsWith("Microsoft.UI.",StringComparison.Ordinal) ||
                    type.StartsWith("Windows.UI.",StringComparison.Ordinal) ||
                    type.IndexOf("WinUI",StringComparison.OrdinalIgnoreCase)>=0 ||
                    type=="ApplicationFrameWindow" || type=="DirectUIHWND" || type=="CabinetWClass"};
            e.Batch=type.StartsWith("HwndWrapper[",StringComparison.Ordinal) || type=="DirectUIHWND";
            e.ItemChildren=e.Modern && type!="DirectUIHWND" && type!="CabinetWClass";
            e.Web=type.StartsWith("Chrome_",StringComparison.Ordinal) || type.StartsWith("Mozilla",StringComparison.Ordinal);
            Win.Bounds size;var pt=Point.Empty;
            if(GetClientRect(window,out size) && ClientToScreen(window,ref pt))
                e.Client=new Rectangle(pt.X-origin.X,pt.Y-origin.Y,size.right,size.bottom);
            return e;
        }
        internal Rectangle Include(ShotEditor editor,IntPtr window,Rectangle root,Point p,List<Rectangle> parts,
            List<Rectangle> labels=null)
        {
            if(window==IntPtr.Zero)return Rectangle.Empty;
            Entry e;
            if(!entries.TryGetValue(window,out e) || e.Root!=root){
                if(entries.Count>=96)entries.Clear();
                entries[window]=e=Describe(window,root);
            }
            var row=e.Map==null?Rectangle.Empty:e.Map.Hit(p,parts,labels);
            if(e.Loading && e.Web && (Math.Abs(p.X-e.Spot.X)>12 || Math.Abs(p.Y-e.Spot.Y)>9))
                e.MovedOn=true;
            if((row.IsEmpty || e.ItemChildren) && !e.Loading && !closed){
                int now=Environment.TickCount;
                bool moved=Math.Abs(p.X-e.Spot.X)>24 || Math.Abs(p.Y-e.Spot.Y)>14;
                bool probe=!e.Modern && !e.View && !e.Tree && !e.Classic;
                bool missing=e.Map==null || (e.Modern
                    ? p!=e.Spot && (e.Map.Missing(p) || !e.Map.Complete && moved && e.Attempts<3)
                    : probe && moved && unchecked((uint)(now-e.Last))>=85);
                if(e.Web && e.Map!=null){
                    if(e.Map.Cold && e.Attempts<4)missing=true;
                    else if(e.Map.PointOnly){
                        missing=Math.Abs(p.X-e.Spot.X)+Math.Abs(p.Y-e.Spot.Y)>=5;
                        if(missing)foreach(var r in e.Map.Leaves)if(r.Contains(p)){missing=false;break;}
                    }
                }
                if(missing){
                    e.MovedOn=false;e.Loading=true;e.Last=now;e.Spot=p;e.Attempts++;
                    Submit(new Request{Index=this,Item=e,Receiver=new WeakReference(editor),Point=p,Time=now});
                }
            }
            return row;
        }
        void Publish(ShotEditor editor,Entry e,Map map)
        {
            if(closed || editor.IsDisposed)return;
            e.Loading=false;
            if(e.Map==null)e.Map=map;
            else{
                e.Map.Complete=map.Complete;
                e.Map.PointOnly|=map.PointOnly;e.Map.Cold=map.Cold;
                e.Map.Expanded.UnionWith(map.Expanded);
                e.Map.Deferred.UnionWith(map.Deferred);
                foreach(var r in map.Rows)if(e.Map.Rows.Count<450 && !e.Map.Rows.Contains(r))e.Map.Rows.Add(r);
                foreach(var r in map.Panes)if(e.Map.Panes.Count<300 && !e.Map.Panes.Contains(r))e.Map.Panes.Add(r);
                foreach(var r in map.Labels)if(e.Map.Labels.Count<450 && !e.Map.Labels.Contains(r))e.Map.Labels.Add(r);
                foreach(var r in map.Leaves)if(e.Map.Leaves.Count<300 && !e.Map.Leaves.Contains(r))e.Map.Leaves.Add(r);
                foreach(var r in map.Headers)if(e.Map.Headers.Count<24 && !e.Map.Headers.Contains(r))e.Map.Headers.Add(r);
            }
            e.Map.Deferred.ExceptWith(e.Map.Expanded);
            e.Map.ClipRows();
            editor.Revisit(e.Window);
        }

        sealed class Request
        {
            internal ShotControlIndex Index;
            internal Entry Item;
            internal WeakReference Receiver;
            internal Point Point;
            internal int Time;
            internal bool Expired{get{return Index.closed || unchecked((uint)(Environment.TickCount-Time))>430;}}
        }
        volatile bool closed;
        internal void Close(){closed=true;}
        // A blocked third-party provider must never block pointer input, a
        // screen close, or fan out into unbounded parallel provider calls.
        static readonly object gate=new object();
        static Request pending;
        static int workers;
        static void Submit(Request next)
        {
            lock(gate){
                if(workers>=2){
                    if(pending!=null)pending.Item.Loading=false;
                    pending=next;return;
                }
                workers++;
            }
            ThreadPool.QueueUserWorkItem(Run,next);
        }
        static void Run(object state)
        {
            Request query=(Request)state;
            for(;;){
                try{
                    var current=query;
                    var map=new Map();
                    try{
                        if(!current.Expired)current.Index.Scan(current,map);
                    }catch(Exception){ /* closed, inaccessible, or a stale provider */ }
                    var target=current.Receiver.Target as ShotEditor;
                    if(target!=null && !current.Index.closed && target.IsHandleCreated && !target.IsDisposed)
                        target.BeginInvoke(new Action(()=>current.Index.Publish(target,current.Item,map)));
                }catch(Exception){ /* capture ended */ }
                lock(gate){
                    if(pending==null){workers--;return;}
                    query=pending;pending=null;
                }
            }
        }
        void Scan(Request query,Map map)
        {
            var e=query.Item;
            if(e.Classic && GetRows(query,map))return;
            if(e.Tree){
                // TVM_GETNEXTITEM with TVGN_FIRSTVISIBLE / TVGN_NEXTVISIBLE.
                // Map handles to accessibility IDs; no text or item data.
                IntPtr item=IntPtr.Zero;
                Func<int,int> node=i=>{
                    IntPtr current,child;
                    if(ReadNumber(e.Window,0x110a,(IntPtr)(i==0?5:6),item,3,35,out current)==IntPtr.Zero ||
                       current==IntPtr.Zero || current==item || query.Expired)return 0;
                    item=current;
                    return ReadNumber(e.Window,0x112b,item,IntPtr.Zero,3,35,out child)==IntPtr.Zero?0:unchecked((int)child.ToInt64());
                };
                try{
                    if(ShotAccess.ReportRows(e.Window,node,300,origin,e.Client,map.Rows,query.Time,true))return;
                }catch(Exception){if(map.Rows.Count>0)return;}
            }
            if(e.View && (Win.GetWindowLong(e.Window,-16)&3)==1){
                // In details mode start at the first displayed item. Walking
                // the control tree from row zero is slow in a long directory.
                IntPtr index,rows;
                if(ReadNumber(e.Window,0x1027,IntPtr.Zero,IntPtr.Zero,3,35,out index)!=IntPtr.Zero &&
                    ReadNumber(e.Window,0x1028,IntPtr.Zero,IntPtr.Zero,3,35,out rows)!=IntPtr.Zero &&
                    index.ToInt64()>=0 && index.ToInt64()<Int32.MaxValue-384 && rows.ToInt64()>0 && rows.ToInt64()<382){
                    try{
                        if(ShotAccess.ReportRows(e.Window,i=>(int)index+i+1,(int)rows+1,origin,e.Client,map.Rows,query.Time,false))return;
                    }catch(Exception){if(map.Rows.Count>0)return;}
                }
            }
            if(e.Tree || e.View || e.Modern || e.Classic){
                if(e.Web)WebGeometry(query,map);
                else Walk(query,map);
                if(map.Rows.Count!=0 || e.Tree || e.View || e.Modern || query.Expired)return;
            }
            var absolute=new Point(query.Point.X+origin.X,query.Point.Y+origin.Y);
            ShotAccess.Probe(e.Window,absolute,origin,map.Panes,query.Time);
        }
        // LB_GETITEMRECT is a Windows list box message, marshalled by USER32.
        // Do not send control-private pointer messages to external windows.
        static bool GetRows(Request query,Map map)
        {
            var e=query.Item;
            IntPtr top,count,ok;
            if(ReadNumber(e.Window,0x18e,IntPtr.Zero,IntPtr.Zero,3,35,out top)==IntPtr.Zero ||
               ReadNumber(e.Window,0x18b,IntPtr.Zero,IntPtr.Zero,3,35,out count)==IntPtr.Zero)return false;
            int begin=unchecked((int)top.ToInt64()),total=unchecked((int)count.ToInt64());
            if(begin<0 || begin>=total)return false;
            int style=Win.GetWindowLong(e.Window,-16);
            if((style&0x200)!=0)return false; // multiple columns
            for(int i=begin;i<total && i-begin<256 && !query.Expired;i++){
                Win.Bounds b;
                if(ReadRect(e.Window,0x198,(IntPtr)i,out b,3,35,out ok)==IntPtr.Zero || ok.ToInt64()<0)break;
                var r=Rectangle.FromLTRB(b.left,b.top,b.right,b.bottom);
                if(r.Height<=0 || r.Width<=0 || r.Top>=e.Client.Height)break;
                r.Offset(e.Client.Location);
                if((style&0x20)!=0)map.Rows.Add(Rectangle.Intersect(r,e.Client));
                else{
                    // Fixed-height lists need only the first visible rectangle.
                    while(i<total && r.Top<e.Client.Bottom && map.Rows.Count<384){
                        map.Rows.Add(Rectangle.Intersect(r,e.Client));r.Offset(0,r.Height);i++;
                    }
                    break;
                }
            }
            return map.Rows.Count>0;
        }
    }
}
