using System;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Threading;

namespace Rossi
{
    // The first desktop read usually takes longer than compiling the hot
    // selection path. Overlap the two once, only when a screenshot is taken.
    // No HWNDs, image data, fonts, inference sessions or idle timer here.
    internal static class ShotStartup
    {
        static int started;
        internal static void Begin()
        {
            if(Interlocked.Exchange(ref started,1)!=0 || Environment.ProcessorCount<4)return;
            ThreadPool.QueueUserWorkItem(_=>{
                try{PrepareCore();}
                catch(Exception){ /* normal lazy JIT still works */ }
            });
        }
        static bool Prepare(Type type,string methods)
        {
            const BindingFlags members=BindingFlags.Instance|BindingFlags.Static|
                BindingFlags.NonPublic|BindingFlags.DeclaredOnly;
            foreach(var ctor in type.GetConstructors(members))
                if(!ctor.IsStatic)RuntimeHelpers.PrepareMethod(ctor.MethodHandle);
            bool complete=true;
            foreach(var name in methods.Split(' ')){
                var method=type.GetMethod(name,members);
                if(method==null){complete=false;continue;}
                RuntimeHelpers.PrepareMethod(method.MethodHandle);
            }
            return complete;
        }
        // The .NET Framework compiler in Build.ps1 predates nameof.
        // CaptureTest resolves the same list to catch renamed methods.
        internal static bool PrepareCore()
        {
            bool ok=Prepare(typeof(ShotEditor),
                "OnHandleCreated SetHover ResolveTargets BuildChain DirtyEdges Highlight "+
                "OnPaint DrawControls OverlayBounds Border Badge LayerTag Loupe DrawLensBack OnMouseMove "+
                "DrawCue AnimateTarget DirtyCue Interpolate Slack");
            ok&=Prepare(typeof(ShotFrame),
                "LocateTargets Section Split Cuts Divider HighlightedRow Rule FindRules Wrapped FindGaps "+
                "RowAction InkAt Paper InkLine InkEdge ExtendLines NearbyLine "+
                "Stripes SmallIcon FinishStripe EmptyGap SeparateLabel Fences EdgeRun EdgeMask TraceBand "+
                "Panels Supported Reaches ListBounds ListSide InsetSplit Cards Sides RoundedButtons Boundary Similar "+
                "Paint Patch Shade ComposeMask ZoomLens");
            ok&=Prepare(typeof(ShotControlIndex),"Include Describe");
            ok&=Prepare(typeof(ShotDesktop),"WindowAt Children");
            ok&=Prepare(typeof(ShotEditor),"OnMouseDown OnMouseUp Selected DirtyBar");
            ok&=Prepare(typeof(ShotBar),"Place Hit Draw");
            return ok;
        }
    }
}
