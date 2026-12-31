using System;

namespace Rossi
{
    internal sealed partial class ShotFrame
    {
        // Each accepted EdgeRun includes five consecutive observations,
        // three pixels apart. Exactly one of the first three samples falls
        // in [9k,9k+2]; the next two must continue on the same side. Cache
        // this necessary condition in nine-pixel bands. The ordinary edge
        // test still decides every hit, including subpixel and rounded edges.
        sealed class EdgeIndex
        {
            internal readonly uint[][] Bands;
            internal readonly uint[] Active;
            internal int Top=-1,Bottom=-1;
            internal EdgeIndex(int scanLength,int extent)
            {
                Active=new uint[(scanLength+31)/32];
                Bands=new uint[(extent+8)/9][];
            }
        }
        EdgeIndex horizontalEdges,verticalEdges;
        int edgeProbes;
        unsafe uint[] TraceBand(bool vertical,int position,int length,int limit)
        {
            var mask=new uint[(length+31)/32];
            int advance=vertical?1:Size.Width;
            int step=3*(vertical?Size.Width:1);
            for(int t=position;t<position+3 && t+6<limit;t++){
                int* line=(int*)scan+t*(vertical?Size.Width:1);
                for(int edge=1;edge<length;edge++){
                    int* q=line+edge*advance;
                    if(q[0]==q[-advance] || q[step]==q[step-advance] || q[step*2]==q[step*2-advance])continue;
                    if((Similar(q[0],q[step]) && Similar(q[step],q[step*2])) ||
                       (Similar(q[-advance],q[step-advance]) && Similar(q[step-advance],q[step*2-advance])))
                        mask[edge>>5]|=1u<<(edge&31);
                }
            }
            return mask;
        }
        uint[] EdgeMask(bool vertical,int middle)
        {
            int limit=vertical?Size.Height:Size.Width;
            int length=vertical?Size.Width:Size.Height;
            var index=vertical?verticalEdges:horizontalEdges;
            if(index==null){
                index=new EdgeIndex(length,limit);
                if(vertical)verticalEdges=index;else horizontalEdges=index;
            }
            int reach=vertical?30:45;
            int top=Math.Max(0,middle-reach)/9,bottom=Math.Min(limit-1,middle+reach)/9;
            if(index.Top==top && index.Bottom==bottom)return index.Active;
            var merged=index.Active;
            Array.Clear(merged,0,merged.Length);
            for(int b=top;b<=bottom;b++){
                var band=index.Bands[b];
                if(band==null)index.Bands[b]=band=TraceBand(vertical,b*9,length,limit);
                for(int i=0;i<merged.Length;i++)merged[i]|=band[i];
            }
            index.Top=top;index.Bottom=bottom;
            return merged;
        }
    }
}
