using System;
using System.Drawing;
using System.Windows.Forms;
using System.Runtime.InteropServices;

namespace Rossi
{
    internal sealed class SettingsFlyout : IDisposable
    {
        // The passive surface never takes focus from the editor. While visible
        // we check for a deliberate outside press or Escape, never a mouse leave.
        [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);
        internal readonly Layer Face=new Layer();
        readonly Acrylic material=new Acrylic();
        internal readonly SettingsView View;
        readonly Spring reveal=new Spring(26,.94,.002);
        readonly Prefs p;
        readonly Inbox inbox;
        readonly ClockState timer;
        readonly Action wake;
        readonly Action<Key,int> choose;
        readonly bool test;
        bool previousButton,previousEscape;
        int seconds=-1,revision=-1,previousAlerts=-1;
        Entry oldLead;
        Point at;
        Size size;
        internal float Scale=1;
        internal bool Dirty,Enabled,Native;
        internal bool Showing {get{return Enabled || Face.Visible;}}
        internal bool Moving {get{return reveal.Moving || View.Moving;}}
        internal SettingsFlyout(Prefs prefs,Inbox chats,ClockState clock,Painter artist,Action onWake,Action<Key,int> onChoose,bool testing)
        {
            p=prefs;inbox=chats;timer=clock;choose=onChoose;wake=onWake;test=testing;
            View=new SettingsView(p,inbox,timer,artist);
            Face.Text="洛茜 · 偏好设置";
            Face.MouseMove+=(s,e)=>Move(e.Location);
            Face.MouseLeave+=(s,e)=>{if(View.Hot!=Key.None){View.Hot=Key.None;Repaint();}};
            Face.MouseDown+=(s,e)=>{if(e.Button==MouseButtons.Left)Press(e.Location);};
            Face.MouseUp+=(s,e)=>{if(e.Button==MouseButtons.Left)Release(e.Location);else if(e.Button==MouseButtons.Right)Dismiss();};
            Face.MouseCaptureChanged+=(s,e)=>{
                if(!Face.Capture && View.Down!=Key.None && !test && Control.MouseButtons==MouseButtons.None)
                {View.Down=Key.None;Repaint();}
            };
            Face.Wheel+=Wheel;
        }
        void Repaint(){Dirty=true;wake();}
        internal static Rectangle Place(Rectangle area,Point foot,int height,float dpi,out float scale)
        {
            scale=Math.Max(.45f,Math.Min(dpi<=1?1:dpi*.90f,Math.Min((area.Width-8f)/(SettingsView.W+2*SettingsView.Pad),
                  (area.Height-8f)/(SettingsView.H+2*SettingsView.Pad))));
            int w=(int)Math.Ceiling((SettingsView.W+2*SettingsView.Pad)*scale);
            int h=(int)Math.Ceiling((SettingsView.H+2*SettingsView.Pad)*scale);
            int gap=(int)(height*.38+11*scale);
            int y=foot.Y-h/2-(int)(height*.5);
            int x=foot.X+gap;
            if(x+w>area.Right && foot.X>area.Left+area.Width/2)x=foot.X-gap-w;
            return new Rectangle(Math.Max(area.Left,Math.Min(area.Right-w,x)),
                Math.Max(area.Top,Math.Min(area.Bottom-h,y)),w,h);
        }
        internal void Show(Rectangle area,Point foot,int height,float dpi,bool pass,bool hidden,bool dim)
        {
            var frame=Place(area,foot,height,dpi,out Scale);
            at=frame.Location;size=frame.Size;
            View.Through=pass;View.Hidden=hidden;View.Dimmed=dim;
            View.Hot=View.Down=Key.None;
            Face.TopMost=true;material.TopMost=true;
            previousButton=!test && Control.MouseButtons!=MouseButtons.None;
            previousEscape=!test && GetAsyncKeyState(27)<0;
            if(!Face.Visible){reveal.Snap(0);View.SetTab(View.Tab,true);}
            Enabled=true;reveal.Goal=1;
            Repaint();
        }
        internal void Dismiss()
        {
            if(!Enabled)return;
            Enabled=false;View.Hot=View.Down=Key.None;Face.Capture=false;
            reveal.Goal=0;Repaint();
        }
        internal void CloseNow()
        {
            Enabled=false;reveal.Snap(0);View.Hot=View.Down=Key.None;View.ClearLight();
            if(Face.IsHandleCreated && Face.Capture)Face.Capture=false;
            if(Face.Visible)Face.Hide();
            if(material.Visible)material.Hide();
            Native=false;
        }
        internal Point Midpoint(Key key)
        {
            var r=View.Targets[key];
            return new Point((int)Math.Round((r.X+r.Width/2+SettingsView.Pad)*Scale),
                             (int)Math.Round((r.Y+r.Height/2+SettingsView.Pad)*Scale));
        }
        internal Key At(Point local)
        {return View.Hit(local.X/Scale-SettingsView.Pad,local.Y/Scale-SettingsView.Pad);}
        void Slide(Point local)
        {
            int sizeAt=SettingsView.SizeAt(local.X/Scale-SettingsView.Pad);
            if(sizeAt!=p.Size){choose(Key.Size,sizeAt);Repaint();}
        }
        internal void Move(Point local)
        {
            if(!Enabled)return;
            if(View.Down==Key.Size){Slide(local);return;}
            var target=At(local);
            bool moved=target!=Key.None && View.Track(local.X/Scale-SettingsView.Pad,local.Y/Scale-SettingsView.Pad);
            if(moved && target==View.Hot && !p.Eco)wake();
            if(View.Hot!=target)
            {
                View.Hot=target;
                Face.Cursor=target==Key.None?Cursors.Default:target==Key.Size?Cursors.SizeWE:Cursors.Hand;
                Repaint();
            }
        }
        internal void Press(Point local)
        {
            if(!Enabled || reveal.Value<.35)return;
            View.Hot=View.Down=At(local);
            View.Track(local.X/Scale-SettingsView.Pad,local.Y/Scale-SettingsView.Pad);
            if(View.Down!=Key.None && !test)Face.Capture=true;
            if(View.Down==Key.Size)Slide(local);
            Repaint();
        }
        internal void Release(Point local)
        {
            if(!Enabled)return;
            Key item=View.Down;
            View.Down=Key.None;
            if(!test)Face.Capture=false;
            if(item==Key.Size)Slide(local);
            else if(item!=Key.None && item==At(local))Pick(item);
            Repaint();
        }
        void Wheel(int delta)
        {
            if(!Enabled || delta==0)return;
            if(View.Tab==2 && View.Hot!=Key.None && View.Hot!=Key.Reminder && View.Hot!=Key.Roam && View.Hot!=Key.Nap){
                Pick(delta<0?Key.Next:Key.Last);
            }else if(View.Tab==1 && View.Hot==Key.Size)
                choose(Key.Size,Math.Min(380,Math.Max(120,p.Size+Math.Sign(delta)*8)));
            Repaint();
        }
        void Pick(Key key)
        {
            switch(key){
                case Key.Close:Dismiss();break;
                case Key.Codex:case Key.Style:case Key.Companion:case Key.Screenshot:
                    View.SetTab((int)key-(int)Key.Codex,false);View.Hot=Key.None;break;
                case Key.Last:case Key.Next:
                    View.Option=(View.Option+(key==Key.Next?1:-1)+SettingsView.Choices)%SettingsView.Choices;break;
                default:choose(key,View.Option);break;
            }
        }
        internal void Outside(bool button,bool escape,bool inside)
        {
            if(Enabled && ((escape && !previousEscape) || (button && !previousButton && !inside && View.Down==Key.None)))Dismiss();
            previousButton=button;previousEscape=escape;
        }
        string priorNotice="";
        internal void Update(double dt)
        {
            if(!Showing)return;
            if(!test && Enabled)Outside(Control.MouseButtons!=MouseButtons.None,GetAsyncKeyState(27)<0,Face.ActualBounds.Contains(Cursor.Position));
            dt=Math.Min(.06,dt);
            bool moved=reveal.Advance(dt);
            if(!Enabled && !reveal.Moving){CloseNow();return;}
            if(View.Advance(dt))Dirty=true;
            int left=timer.Remain;
            if(priorNotice!=timer.Notice){priorNotice=timer.Notice;Dirty=true;}
            Entry lead=inbox.Rows.Count>0?inbox.Rows[0]:null;
            if(left!=seconds || revision!=inbox.Status.Revision || previousAlerts!=inbox.AttentionCount ||
                lead!=oldLead && (oldLead==null || lead==null || oldLead.Title!=lead.Title || oldLead.Id!=lead.Id)){
                Dirty=true;seconds=left;revision=inbox.Status.Revision;previousAlerts=inbox.AttentionCount;oldLead=lead;
            }
            bool reband=Face.CheckBand(true);
            if(!Dirty && !moved && Face.Visible && !reband)return;
            float f=(float)Math.Min(1,Math.Max(0,reveal.Value));
            var pos=new Point(at.X,at.Y+(int)Math.Round(7*(1-f)*Scale));
            bool native=!p.Eco && f>.78f && material.EnableGlass();
            if(Dirty || native!=Native || !Face.Visible)
            {
                Native=native;
                View.Paint(Face.Clear(size),Scale,native);
                Dirty=false;
            }
            Face.Present(pos,(byte)Math.Round(255*Glass.Ease(f)));
            if(native)
            {
                var r=Rectangle.Round(new RectangleF(pos.X+SettingsView.Pad*Scale,pos.Y+SettingsView.Pad*Scale,SettingsView.W*Scale,SettingsView.H*Scale));
                r.Inflate(-1,-1);
                if(reband || !material.Visible || material.ActualBounds!=r)material.Under(Face,r,(int)Math.Round(SettingsView.Radius*Scale)-1);
            }
            else if(material.Visible)material.Hide();
        }
        public void Dispose(){material.Dispose();Face.Dispose();View.Dispose();}
    }

    internal sealed partial class Host
    {
        SettingsFlyout menu;
        bool PreferencesOpen { get{return menu!=null && menu.Showing;} }
        void SetPass(bool value)
        {
            pass=value;pressed=drag=false;pet.Capture=false;
            pet.Passthrough(pass);panel.Reset();panel.Apply(pass);UpdateTip();Wake();
        }
        void Toggle(bool value)
        {
            hidden=value;nextInspect=0;UpdateTip();Wake();
        }
        void ShowInbox()
        {
            if(hidden || pass)ShowAgain(false);
            prefs.Island=true;
            panel.FromOutside(Now);
            SettingsChanged();
        }
        void Menu()
        {
            if(closing)return;
            if(menu==null)menu=new SettingsFlyout(prefs,inbox,timer,artist,Wake,PickSetting,testing);
            RefreshShotMenu();
            if(menu.Enabled){menu.Dismiss();return;}
            // A deliberate tray command must still let the user turn avoidance off.
            settingsOverFull=full;
            StopWalk();panel.Reset();
            var area=workArea;
            Point foot=anchor;
            if(!testing && (hidden || !area.Contains(Cursor.Position))){
                area=Screen.FromPoint(Cursor.Position).WorkingArea;
                foot=new Point(Cursor.Position.X,Cursor.Position.Y);
            }
            menu.Show(area,foot,(int)(194*scale),dpi,pass,hidden,dim);
        }
        void PickSetting(Key key,int value)
        {
            if(menu==null || closing)return;
            switch(key){
                case Key.Launch:
                    menu.CloseNow();
                    if(!testing)LaunchOptions.Show();
                    return;
                case Key.Exit:RequestQuit();return;
                case Key.CaptureNow:StartCapture();return;
                case Key.CaptureLater:DelayCapture();return;
                case Key.CaptureShortcut:EditShortcut();return;
                case Key.Loupe:prefs.ShotLoupe=!prefs.ShotLoupe;break;
                case Key.OmitPet:prefs.ShotHide=!prefs.ShotHide;break;
                case Key.AutoRead:prefs.ShotAutoRead=!prefs.ShotAutoRead;break;
                case Key.ShotMotion:prefs.ShotMotion=!prefs.ShotMotion;break;
                case Key.Square:case Key.Soft:case Key.Rounded:case Key.Rounder:
                    prefs.ShotRadius=8*((int)key-(int)Key.Square);break;
                case Key.Translate:menu.CloseNow();Translation(null);return;
                case Key.ClosePins:ClosePins();return;
                case Key.Library:menu.CloseNow();Desk(0);return;
                case Key.New:case Key.NewWeb:menu.CloseNow();panel.OpenNew(key==Key.NewWeb);return;
                case Key.Inbox:
                    menu.CloseNow();
                    ShowInbox();
                    return;
                case Key.Acknowledge:panel.Clear();break;
                case Key.Alerts:case Key.Progress:case Key.Quiet:
                    prefs.Island=true;prefs.ShowIdle=false;
                    prefs.ActivityDisplay=(int)key-(int)Key.Alerts;break;
                case Key.AutoLook:case Key.Pointer:case Key.NoLook:
                    prefs.Gaze=key!=Key.NoLook;prefs.WatchCodex=key==Key.AutoLook;attention.Idle();break;
                case Key.Reveal:prefs.RevealResults=!prefs.RevealResults;break;
                case Key.Hover:prefs.AutoOpen=!prefs.AutoOpen;break;
                case Key.Titles:
                    prefs.Titles=!prefs.Titles;
                    if(!prefs.Titles)prefs.ShowPreviews=false;
                    break;
                case Key.Preview:if(prefs.Titles)prefs.ShowPreviews=!prefs.ShowPreviews;break;
                case Key.White:case Key.Black:SetDark(key==Key.Black);break;
                case Key.Size:AnimateSize(value);break;
                case Key.Fast:case Key.Normal:case Key.Economy:SetQuality(key==Key.Fast?60:30,key==Key.Economy);break;
                case Key.Top:prefs.Top=!prefs.Top;pet.TopMost=prefs.Top;panel.Apply(pass);break;
                case Key.Full:prefs.Fullscreen=!prefs.Fullscreen;nextInspect=nextCoverage=0;break;
                case Key.Dim:dim=menu.View.Dimmed=!dim;prefs.Dim=dim;break;
                case Key.Focus25:Begin(25);return;
                case Key.Focus45:Begin(45);return;
                case Key.Focus50:Begin(50);return;
                case Key.Break:Begin(prefs.BreakLength,TimerKind.Break);return;
                case Key.PauseTimer:timer.PauseOrResume();break;
                case Key.SkipBreak:SkipBreak();return;
                case Key.Stop:StopTimer();return;
                case Key.CustomTimer:
                    menu.CloseNow();
                    if(hidden || pass)ShowAgain(false);
                    var state=DeskPosition();
                    state.Pause=locked || suspended || full;
                    desk.OpenTimer(state,false);return;
                case Key.StandOff:case Key.Stand30:case Key.Stand45:case Key.Stand60:
                    prefs.StandMinutes=key==Key.StandOff?0:key==Key.Stand30?30:key==Key.Stand45?45:60;
                    timer.RestartStanding();
                    if(timer.Standing)timer.Dismiss();
                    break;
                case Key.Reminder:prefs.Reminder=!prefs.Reminder;prefs.LastBreak=WorkTracker.Now;break;
                case Key.Roam:prefs.Stay=!prefs.Stay;nextRoam=Now+35;break;
                case Key.Nap:prefs.AutoNap=!prefs.AutoNap;lastTouch=Now;break;
                case Key.Live:manualUntil=0;preview=false;StopWalk();lastTouch=Now;menu.CloseNow();dirty=true;Wake();return;
                case Key.Play:
                    if(hidden || pass)ShowAgain(false);
                    var a=SettingsView.Actions[value];
                    if(value==3){menu.CloseNow();StartWalk(true);return;}
                    double duration=a==Pose.Look?8:a==Pose.Jump?1.45:a==Pose.Done?3.7:a==Pose.Wave?1.65:
                        a==Pose.Pat?1.65:a==Pose.Snack?2.45:a==Pose.Nap?45:4.64;
                    Play(a,duration,true);return;
                case Key.Locate:menu.CloseNow();ShowAgain(true);return;
                case Key.Pass:menu.CloseNow();SetPass(!pass);return;
                case Key.Hide:menu.CloseNow();Toggle(!hidden);return;
            }
            SettingsChanged();
        }
        void SetDark(bool dark)
        {
            prefs.Dark=dark;panel.Apply(pass);panel.Pulse(Now);SettingsChanged();
        }
        void SetQuality(int cap,bool saver)
        {
            prefs.FrameLimit=cap;prefs.Eco=saver;nextInspect=0;
            panel.Pulse(Now);SettingsChanged();
        }
    }
}
