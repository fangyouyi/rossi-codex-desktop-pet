using System;
using System.Runtime.InteropServices;
using System.Diagnostics;
using System.Collections.Generic;
using System.Drawing;

namespace Rossi
{
    // Locate only visible Codex toplevels. No title lookup, UI tree, screenshots,
    // keyboard hooks, remote access or change of focus is required.
    internal sealed class CodexWindow
    {
        delegate bool Visit(IntPtr handle,IntPtr data);
        [DllImport("user32.dll")] static extern bool EnumWindows(Visit visitor, IntPtr state);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr handle,out uint pid);
        [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr handle,int key,out int value,int bytes);
        readonly HashSet<uint> ids=new HashSet<uint>();
        double refresh,check;
        IntPtr handle,previousFront;
        internal Rectangle Area {get;private set;}
        internal int Queries {get;private set;}
        bool Eligible(IntPtr h,out Rectangle bounds)
        {
            bounds=Rectangle.Empty; uint pid;
            GetWindowThreadProcessId(h,out pid);
            if(!ids.Contains(pid) || !IsWindowVisible(h) || Win.IsIconic(h) ||
                (Win.GetWindowLong(h,-20)&Win.WS_EX_TOOLWINDOW)!=0)return false;
            Win.Bounds b;
            if(!Win.GetWindowRect(h,out b) || b.right-b.left<340 || b.bottom-b.top<240)return false;
            int hidden;
            if(DwmGetWindowAttribute(h,14,out hidden,4)==0 && hidden!=0)return false;
            bounds=Rectangle.FromLTRB(b.left,b.top,b.right,b.bottom);
            return true;
        }
        internal Rectangle Get(double now)
        {
            if(now<check)return Area;
            check=now+.31;
            IntPtr front=Win.GetForegroundWindow();
            bool rescan=now>=refresh;
            if(rescan){
                refresh=now+5.0;
                ids.Clear();
                foreach(string name in new[]{"Codex","ChatGPT"})
                {
                    foreach(var p in Process.GetProcessesByName(name)) using(p)
                    {
                        try{
                            // The current Windows Codex MSIX hosts the UI in ChatGPT.exe.
                            // Do not follow an unrelated standalone ChatGPT installation.
                            if(name=="ChatGPT" && p.MainModule.FileName.IndexOf(@"\OpenAI.Codex_",StringComparison.OrdinalIgnoreCase)<0)continue;
                            ids.Add((uint)p.Id);
                        }catch(InvalidOperationException){}catch(System.ComponentModel.Win32Exception){}catch(NotSupportedException){}
                    }
                }
                Queries++;
            }
            Rectangle area;
            if(!rescan && front==previousFront && handle!=IntPtr.Zero && Eligible(handle,out area)){
                Area=area;return Area;
            }
            if(!rescan && front==previousFront && handle==IntPtr.Zero && now<refresh-3.7)return Rectangle.Empty;
            previousFront=front;
            handle=IntPtr.Zero;Area=Rectangle.Empty;
            if(ids.Count==0)return Area;
            if(front!=IntPtr.Zero && Eligible(front,out area)){handle=front;Area=area;return Area;}
            EnumWindows(delegate(IntPtr h,IntPtr unused){
                Rectangle r;
                if(!Eligible(h,out r))return true;
                handle=h;Area=r;return false;
            },IntPtr.Zero);
            return Area;
        }
    }

    internal enum Interest { None,Mouse,Codex }
    internal sealed class Attention
    {
        internal readonly CodexWindow Window=new CodexWindow();
        internal Interest Focus;
        internal bool FacingLeft;
        internal int Direction;
        // Eyes saccade first. The heavier head follows smoothly through a large
        // reversal. Only the optional direction index is quantized, never the rig.
        readonly Spring irisX=new Spring(42,.94,.0009),irisY=new Spring(42,.94,.0009);
        readonly Spring neckX=new Spring(19,.91,.00065),neckY=new Spring(18,.96,.00065);
        internal bool Moving {get{return irisX.Moving || irisY.Moving || neckX.Moving || neckY.Moving;}}
        internal bool Fast {get{return Moving || sampleTime-lastChange<.185;}}
        Point last;
        Rectangle oldCodex;
        bool first=true,turnLeft;
        double sampleTime,elapsed=.016,lastChange=-12,changedWindow=-12,faceAt;
        double targetX,targetY;
        internal void Idle()
        {
            Focus=Interest.None;first=true;FacingLeft=turnLeft=false;faceAt=0;
            targetX=targetY=0;lastChange=-12;sampleTime=0;
            irisX.Snap(0);irisY.Snap(0);neckX.Snap(0);neckY.Snap(0);
        }
        internal void Sample(Point mouse,Point eye,float scale,Rectangle target,double now,double dt,bool work,bool force,int? bodyX=null)
        {
            sampleTime=now;
            elapsed=Math.Max(.0005,Math.Min(.038,dt));
            if(!first && mouse!=last)lastChange=now;
            if(first && target.IsEmpty)lastChange=now;
            last=mouse;first=false;
            if(oldCodex!=target){oldCodex=target;changedWindow=now;}
            double ux=mouse.X-eye.X,uy=mouse.Y-eye.Y;
            double distance=Math.Sqrt(ux*ux+uy*uy)/Math.Max(.2f,scale);
            bool intentional=distance<205 || force;
            bool pointing=now-lastChange<2.35 || intentional;
            if(!pointing && !target.IsEmpty)
            {
                ux=target.Left+target.Width*.50-eye.X;uy=target.Top+target.Height*.43-eye.Y;
                Focus=Interest.Codex;
            }
            else if(pointing || (!work && now-lastChange<6))Focus=Interest.Mouse;
            else Focus=Interest.None;
            // The soft centre removes the 180-degree discontinuity when the
            // pointer crosses the bridge of her nose.
            double reach=Math.Max(16,scale*51);
            double r=Math.Sqrt(ux*ux+uy*uy+reach*reach);
            targetX=Focus!=Interest.None?ux/r:0;
            targetY=Focus!=Interest.None?uy/r:0;
            if(targetX*targetX+targetY*targetY>.016){
                double a=Math.Atan2(targetX,-targetY);
                Direction=((int)Math.Round(a*8/Math.PI)+16)%16;
            }
            // Only a sustained change of the actual client window turns props.
            // Facing decisions use the fixed anchor so swapping sides never feeds back into a turn.
            double bearing=target.IsEmpty?0:(target.Left+target.Width*.5-(bodyX??eye.X))/Math.Max(1,target.Width*.5);
            bool desired=FacingLeft;
            if(bearing<-.23)desired=true;else if(bearing>.23)desired=false;
            if(desired!=turnLeft){turnLeft=desired;faceAt=now+.28;}
            if(turnLeft!=FacingLeft && now>=faceAt)FacingLeft=turnLeft;
        }
        internal void Apply(ref Scene s,bool working)
        {
            bool chat=Focus==Interest.Codex;
            bool typing=working && (Focus==Interest.None || (chat && sampleTime-changedWindow>2.0 && s.Time%6.6<4.25));
            bool reading=(s.Pose==Pose.Check || s.Pose==Pose.Wait || s.Pose==Pose.Think) && Focus!=Interest.Mouse &&
                          (s.Pose==Pose.Check?s.Time%3.15<1.19:s.Time%ComfortRig.WaitTime>3.2 && s.Time%ComfortRig.WaitTime<4.85);
            double x=targetX,y=targetY;
            if(typing || reading){
                // The book stays in the same hand when the gaze changes sides.
                x=(FacingLeft && s.Pose!=Pose.Wait && s.Pose!=Pose.Think?-1:1)*(working?.48:.32);y=working?.86:.93;
            }
            irisX.Goal=neckX.Goal=x;irisY.Goal=neckY.Goal=y;
            irisX.Advance(elapsed);irisY.Advance(elapsed);neckX.Advance(elapsed);neckY.Advance(elapsed);
            s.GazeX=(float)neckX.Value;s.GazeY=(float)neckY.Value;
            s.EyeX=(float)irisX.Value;s.EyeY=(float)irisY.Value;
            s.Left=FacingLeft;s.Continuous=true;s.Attending=Focus!=Interest.None;
            s.Direction=Direction;
            s.Glance=working && s.Attending && !typing;
        }
    }
}
