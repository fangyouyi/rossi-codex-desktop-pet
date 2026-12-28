using System;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Threading;

namespace Rossi
{
    // Analytical solution of x'' + 2*zeta*w*x' + w*w*(x-target) = 0.
    // Retarget without resetting velocity; integration does not count frames.
    internal sealed class Spring
    {
        public double Value, Velocity, Goal;
        public readonly double Frequency, Damping;
        readonly double epsilon;
        public Spring(double frequency,double damping,double tolerance)
        {
            if(frequency<=0 || damping<=0 || damping>1)throw new ArgumentOutOfRangeException();
            Frequency=frequency; Damping=damping; epsilon=tolerance;
        }
        public void Snap(double x){Value=Goal=x;Velocity=0;}
        public bool Moving {get{return Value!=Goal || Velocity!=0;}}
        public bool Advance(double dt)
        {
            if(!Moving || dt<=0)return false;
            if(dt>1.25){Snap(Goal);return true;}
            double x=Value-Goal,v=Velocity;
            double a=Frequency*Damping;
            double d=Math.Exp(-a*dt),q=Frequency*Math.Sqrt(1-Damping*Damping);
            double co=Math.Cos(q*dt), u=q<1e-6?dt:Math.Sin(q*dt)/q;
            Value=Goal+d*(x*co+(v+a*x)*u);
            Velocity=d*(v*co-(a*v+Frequency*Frequency*x)*u);
            if(Math.Abs(Value-Goal)<epsilon && Math.Abs(Velocity)<epsilon*Frequency)Snap(Goal);
            return true;
        }
    }
    internal sealed class Motion
    {
        // Width leads the vertical stack. The smaller springs follow the main card
        // continuously rather than starting new animations on pointer reversals.
        internal readonly Spring Width=new Spring(34,.855,.0015);
        internal readonly Spring List=new Spring(32,.923,.0015);
        internal readonly Spring Follow=new Spring(51,1,.0015);
        internal readonly Spring Last=new Spring(53,1,.0015);
        internal readonly Spring Lean=new Spring(20,.81,.025);
        internal readonly Spring X=new Spring(18,.90,.045);
        internal readonly Spring Y=new Spring(18,.90,.045);
        internal readonly Spring LookX=new Spring(19,.85,.001);
        internal readonly Spring LookY=new Spring(19,.85,.001);
        internal bool Opening;
        internal float Span {get{return (float)Math.Max(0,Width.Value);}}
        internal float Reached {get{return (float)Math.Max(0,List.Value);}}
        internal bool PanelMoving {get{return Width.Moving || List.Moving || Follow.Moving || Last.Moving;}}
        internal void Open(bool value)
        {
            Opening=value;
            Width.Goal=List.Goal=value?1:0;
        }
        internal bool Tick(double dt)
        {
            if(dt>1)dt=2;
            bool changed=PanelMoving;
            if(changed)
            {
                // Bounds the error of the two following stages on low-refresh monitors.
                int count=dt>1 ? 1:Math.Max(1,(int)Math.Ceiling(dt*180));
                double step=dt/count;
                for(int i=0;i<count;i++)
                {
                    Width.Advance(step);List.Advance(step);
                    Follow.Goal=List.Value;Follow.Advance(step);
                    Last.Goal=Follow.Value;Last.Advance(step);
                }
            }
            return changed;
        }
        internal void Position(Point p){X.Snap(p.X);Y.Snap(p.Y);}
        internal void Release(Point here,double vx,double vy,Rectangle limits)
        {
            X.Snap(here.X);Y.Snap(here.Y);
            double speed=Math.Max(1,Math.Sqrt(vx*vx+vy*vy));
            double multiplier=Math.Min(1,610/speed);
            vx*=multiplier;vy*=multiplier;
            X.Goal=Math.Round(Math.Max(limits.Left,Math.Min(limits.Right,here.X+vx*.044)));
            Y.Goal=Math.Round(Math.Max(limits.Top,Math.Min(limits.Bottom,here.Y+vy*.044)));
            X.Velocity=vx;Y.Velocity=vy;
            Lean.Goal=0;
        }
        internal Point Advance(double dt,Rectangle limits)
        {
            X.Advance(dt);Y.Advance(dt);Lean.Advance(dt);
            double x=Math.Max(limits.Left,Math.Min(limits.Right,X.Value));
            double y=Math.Max(limits.Top,Math.Min(limits.Bottom,Y.Value));
            if(x!=X.Value)X.Snap(x);
            if(y!=Y.Value)Y.Snap(y);
            return new Point((int)Math.Round(x),(int)Math.Round(y));
        }
    }

    // One waitable timer, coalesced UI dispatch. No spin, no timeBeginPeriod and
    // no permanent 60 Hz loop. At rest the only wake-ups are the low-rate frames.
    internal sealed class FrameClock : IDisposable
    {
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
        static extern IntPtr CreateWaitableTimerEx(IntPtr at,string name,uint flags,uint access);
        [DllImport("kernel32.dll")] static extern bool SetWaitableTimer(IntPtr clock,ref long time,int period,IntPtr callback,IntPtr arg,bool resume);
        [DllImport("kernel32.dll")] static extern bool CancelWaitableTimer(IntPtr clock);
        readonly System.Windows.Forms.Control target;
        readonly Action tick;
        readonly AutoResetEvent wake=new AutoResetEvent(false);
        readonly Thread worker;
        readonly EventWaitHandle handle;
        readonly IntPtr timer;
        readonly Action dispatch;
        readonly object gate=new object();
        long due;
        int scheduled;
        volatile bool stop;
        internal bool HighPrecision;
        internal FrameClock(System.Windows.Forms.Control dispatcher,Action callback)
        {
            target=dispatcher;tick=callback;dispatch=Invoke;
            try{
                timer=CreateWaitableTimerEx(IntPtr.Zero,null,2,0x00100002);
                HighPrecision=timer!=IntPtr.Zero;
                if(timer==IntPtr.Zero) timer=CreateWaitableTimerEx(IntPtr.Zero,null,0,0x00100002);
            }catch(EntryPointNotFoundException){}
            if(timer!=IntPtr.Zero)
            {
                handle=new EventWaitHandle(false,EventResetMode.AutoReset);
                handle.SafeWaitHandle=new Microsoft.Win32.SafeHandles.SafeWaitHandle(timer,true);
            }
            worker=new Thread(Loop){IsBackground=true,Name="Rossi frame pacing",Priority=ThreadPriority.Normal};
            worker.Start();
        }
        internal void Next(double afterMs)
        {
            if(stop)return;
            long t=Stopwatch.GetTimestamp()+(long)(Math.Max(.5,afterMs)*Stopwatch.Frequency*.001);
            lock(gate)
            {
                if(stop)return;
                if(due==0 || t<due){due=t;wake.Set();}
            }
        }
        void Invoke()
        {
            Interlocked.Exchange(ref scheduled,0);
            if(!stop)tick();
        }
        void Loop()
        {
            var handles=handle==null?null:new WaitHandle[]{wake,handle};
            while(!stop)
            {
                long next;
                lock(gate){next=due;}
                if(next==0){wake.WaitOne();continue;}
                long left=next-Stopwatch.GetTimestamp();
                if(left>0)
                {
                    long relative=-Math.Max(1,(long)(left*10000000.0/Stopwatch.Frequency));
                    if(left<Stopwatch.Frequency*.090 && handles!=null && SetWaitableTimer(timer,ref relative,0,IntPtr.Zero,IntPtr.Zero,false))
                    {
                        if(WaitHandle.WaitAny(handles)==0)continue;
                    }
                    else if(wake.WaitOne((int)Math.Max(1,Math.Min(10000,Math.Ceiling(left*1000.0/Stopwatch.Frequency)))))continue;
                }
                lock(gate){if(next!=due)continue;due=0;}
                if(stop)break;
                if(Interlocked.CompareExchange(ref scheduled,1,0)==0)
                {
                    try{target.BeginInvoke(dispatch);}catch(InvalidOperationException){break;}
                }
            }
        }
        public void Dispose()
        {
            lock(gate){if(stop)return;stop=true;wake.Set();}
            if(worker.Join(1200))
            {
                if(handle!=null){CancelWaitableTimer(timer);handle.Dispose();}
                wake.Dispose();
            }
        }
    }
}
