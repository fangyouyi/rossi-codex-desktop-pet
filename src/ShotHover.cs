using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Rossi
{
    internal sealed partial class ShotEditor
    {
        [DllImport("user32.dll")]static extern bool SystemParametersInfo(uint action,uint param,out int value,uint flags);
        readonly List<Rectangle> targets=new List<Rectangle>(12);
        readonly List<Rectangle> components=new List<Rectangle>(12);
        readonly List<Rectangle> labels=new List<Rectangle>(3);
        ShotControlIndex structure;
        IntPtr hoverWindow;
        Point examined;
        Rectangle rootBox,pressArea;
        Rectangle detail,passage;
        bool allowDetail;
        bool windowsOnly,tracking,levelChosen,resolved;
        int level,wheelCarry,lastWheel;
        bool? effects;
        bool Effects{
            get{
                if(effects==null){
                    int enabled;
                    effects=prefs.ShotMotion && !prefs.Eco && !SystemInformation.TerminalServerSession &&
                        (!SystemParametersInfo(0x1042,0,out enabled,0) || enabled!=0);
                }
                return effects.Value;
            }
        }
        void EndHover()
        {
            StopTransition();
            tracking=levelChosen=resolved=false;
            wheelCarry=0;
        }
        void SetHover(Point p,bool reset=false,bool refresh=false)
        {
            if(!reset && !refresh && tracking && p==examined)return;
            IntPtr root;
            var window=desktop.WindowAt(p,out root);
            if(window.Width<=0 || window.Height<=0){EndHover();Document.Area=Rectangle.Empty;Invalidate();return;}
            bool same=tracking && !reset && window==rootBox;
            bool keep=same && Document.Area.Contains(p);
            if(animating && !pointerTween && p!=examined){
                DirtyCue(Document.Area);pointerTween=true;
            }
            if(!same)targets.Clear();
            if(!keep)wheelCarry=0;
            // Even a long sweep can move from a row to the edge of its
            // own window. Spread that large repaint across the transition.
            glide=tracking && !reset && MonitorAt(examined)==MonitorAt(p) &&
                (same || Math.Abs(p.X-examined.X)<=Px(820) && Math.Abs(p.Y-examined.Y)<=Px(590));
            if(!glide)StopTransition();
            tracking=true;examined=p;rootBox=window;
            // Keep a manually selected parent, but still discover the children
            // of the new point. The next wheel step may land on a sibling.
            levelChosen=levelChosen && keep;
            components.Clear();labels.Clear();resolved=false;
            detail=passage=Rectangle.Empty;allowDetail=false;
            bool nonClient=false;
            hoverWindow=windowsOnly?IntPtr.Zero:desktop.Children(root,p,rootBox,components,out nonClient);
            if(windowsOnly || nonClient){
                resolved=true;
                targets.Clear();targets.Add(rootBox);level=0;Highlight(rootBox);return;
            }
            allowDetail=true;
            ResolveTargets();
        }
        void ResolveTargets()
        {
            if(resolved || windowsOnly || !tracking || selected || help || gesture!=Gesture.None || frame==null || IsDisposed)return;
            resolved=true;
            if(structure==null)structure=new ShotControlIndex(desktop.Bounds.Location);
            var row=structure.Include(this,hoverWindow,rootBox,examined,components,labels);
            if(row.IsEmpty){
                foreach(var box in frame.LocateTargets(rootBox,examined,components,out row)){
                    bool duplicate=false;
                    foreach(var hit in components)if(Almost(hit,box)){duplicate=true;break;}
                    if(duplicate)continue;
                    // Different scan lines through the same shadow can put
                    // a visual edge a few pixels apart. Keep its first
                    // bounds until the pointer actually leaves the item.
                    var stable=box;
                    foreach(var old in targets){
                        int fuzz=old.Width>=120 && old.Height>=60?7:3;
                        if(old.Contains(examined) && Almost(old,box,fuzz)){stable=old;break;}
                    }
                    components.Add(stable);
                }
            }
            if(!row.IsEmpty){
                var action=frame.RowAction(row,examined);
                if(!action.IsEmpty)components.Add(action);
            }else if(labels.Count!=0)components.AddRange(labels);
            BuildChain(levelChosen,row);
        }
        internal void Revisit(IntPtr window)
        {
            if(hoverWindow!=window || !tracking || selected || gesture!=Gesture.None ||
               IsDisposed || windowsOnly || frame==null || help)return;
            SetHover(examined,false,true);
        }
        static long Pixels(Rectangle a){return (long)a.Width*a.Height;}
        static bool Almost(Rectangle a,Rectangle b,int fuzz=3)
        {
            return Math.Abs(a.Left-b.Left)<=fuzz && Math.Abs(a.Top-b.Top)<=fuzz &&
                Math.Abs(a.Right-b.Right)<=fuzz && Math.Abs(a.Bottom-b.Bottom)<=fuzz;
        }
        void BuildChain(bool preserve,Rectangle row)
        {
            var byArea=components;
            if(preserve && Document.Area!=rootBox){
                var chosenArea=Document.Area;
                // A tight manual crop (e.g. a line of text) becomes the
                // nearest element. Keep its known parents on the frozen
                // page, even when no new paragraph scan is necessary.
                for(int i=level+1;i<targets.Count-1;i++){
                    var parent=targets[i];
                    if(!parent.Contains(chosenArea))continue;
                    bool found=false;
                    foreach(var r in byArea)if(Almost(r,parent)){found=true;break;}
                    if(!found)byArea.Add(parent);
                }
                byArea.RemoveAll(r=>Almost(r,chosenArea) ||
                    !Rectangle.Inflate(r,2,2).Contains(chosenArea) && !Rectangle.Inflate(chosenArea,2,2).Contains(r));
                byArea.Add(chosenArea);
            }
            targets.Clear();
            byArea.Sort((a,b)=>Pixels(a).CompareTo(Pixels(b)));
            foreach(var r in byArea){
                var box=Rectangle.Intersect(r,rootBox);
                if((box!=row && !box.Contains(examined)) || box.Width<10 || box.Height<9 || Almost(box,rootBox))continue;
                if(targets.Count>0){
                    var last=targets[targets.Count-1];
                    if(Almost(last,box) || !Rectangle.Inflate(box,2,2).Contains(last))continue;
                }
                targets.Add(box);
            }
            targets.Add(rootBox);
            level=0;
            var nearest=targets[0];
            if(row.IsEmpty && nearest.Width>=350 && nearest.Height>=155 && Pixels(nearest)>=125000){
                passage=frame.InkAt(nearest,examined,true,out detail);
                if(!passage.IsEmpty && !Almost(nearest,passage) && Pixels(passage)*4<Pixels(nearest)*3)
                    targets.Insert(0,passage);
            }else if(row.IsEmpty && nearest.Width>=320 && nearest.Width>=6*nearest.Height &&
                     (nearest.Top==rootBox.Top || nearest.Bottom==rootBox.Bottom)){
                // Borderless icons in a tool strip are useful on their own.
                // Exclude rows, menu captions and the non-client frame.
                frame.InkAt(nearest,examined,false,out detail);
                if(detail.Width>=10 && detail.Height>=10 && detail.Width*2<=detail.Height*3 &&
                    detail.Width*2>=detail.Height && detail.Height*9<=nearest.Height*8)targets.Insert(0,detail);
            }
            if(preserve && targets.Contains(Document.Area))level=targets.IndexOf(Document.Area);
            Highlight(targets[level]);
        }
        void Refine()
        {
            if(!allowDetail || targets.Count==0)return;
            allowDetail=false;
            var area=targets[0];
            foreach(var text in labels){
                if(text.Width<10 || text.Height<9 || !area.Contains(text) || Almost(area,text))continue;
                if(detail.IsEmpty || Pixels(text)>Pixels(detail))detail=text;
            }
            if(detail.IsEmpty){
                passage=frame.InkAt(area,examined,area.Width>=145 && area.Height>=130,out detail);
                if(!passage.IsEmpty && area.Contains(passage) && !Almost(area,passage)){
                    targets.Insert(0,passage);level++;area=passage;
                }
            }
            if(!detail.IsEmpty && detail.Width>=10 && detail.Height>=9 && area.Contains(detail) && !Almost(detail,area)){
                targets.Insert(0,detail);
                level++;
            }
        }
        int OuterLevels{get{return Math.Max(0,targets.Count-1-level);}}
        void BrowseTargets(Point at,int delta,bool jump=false)
        {
            if(delta==0 || longImage!=null)return;
            pointer=ShotGeometry.Limit(at,canvas);
            if(windowsOnly){
                if(!jump || delta>0)return;
                ToggleTargets();
            }
            if(!tracking || examined!=pointer)SetHover(pointer);
            if(!tracking)return;
            if(!resolved)ResolveTargets();
            // One detent may arrive in several smaller messages from a
            // precision wheel or touchpad. Never skip a layer on a light roll.
            const int detent=120;
            int now=Environment.TickCount;
            if(unchecked((uint)(now-lastWheel))>400 || Math.Sign(wheelCarry)!=Math.Sign(delta))wheelCarry=0;
            lastWheel=now;
            wheelCarry+=delta;
            int steps=wheelCarry/detent;
            if(steps==0)return;
            wheelCarry%=detent;
            if(jump)steps=Math.Sign(steps)*(targets.Count+1);
            if(level+steps<0)Refine();
            int choice=ShotGeometry.Fit(level+steps,0,targets.Count-1);
            if(choice==level){
                if(steps>0 && jump)levelChosen=true;
                return;
            }
            level=choice;
            levelChosen=true;
            Highlight(targets[level],true);
        }
        void ToggleTargets()
        {
            windowsOnly=!windowsOnly;
            EndHover();
            SetHover(pointer,true);
            if(!windowsOnly)ResolveTargets();
            Invalidate();
        }
    }
}
