using System;

namespace Rossi
{
    // Registers a small closed-eye drawing with the open head at its current
    // mip level. Only built when that head changes scale. No frame warping.
    internal sealed class LidPatch
    {
        readonly Texture tile=new Texture();
        readonly float left,top,sx,sy;

        internal LidPatch(Sprite cel,float scale,float x,float y)
        {
            left=x; top=y;
            tile.Load(cel.Level(scale));
            sx=(tile.Stride-2)/cel.Width;
            sy=(tile.Height-2)/cel.Height;
        }
        internal uint At(float u,float v)
        {
            float x=Math.Max(1,Math.Min(tile.Stride-2.002f,(u-left)*sx+.5f));
            float y=Math.Max(1,Math.Min(tile.Height-2.002f,(v-top)*sy+.5f));
            int i=(int)x,j=(int)y,n=i+j*tile.Stride;
            uint s=(uint)((x-i)*256),t=(uint)((y-j)*256);
            var c=tile.RGBA;
            return Raster.Lerp(Raster.Lerp((uint)c[n],(uint)c[n+1],s),
                    Raster.Lerp((uint)c[n+tile.Stride],(uint)c[n+tile.Stride+1],s),t);
        }
    }
}
