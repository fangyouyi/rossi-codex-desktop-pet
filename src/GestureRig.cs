using System;
using System.Collections.Generic;
using System.Drawing;

namespace Rossi
{
    // Local dimensions are in the same 192 by 224 space as the other poses.
    // In that space the supporting hand on the book measures about 7 by 6.
    internal sealed class GestureRig
    {
        readonly Sprite relaxed, spread, pinch, grip, flat, page;
        readonly Sprite down, reach, raised, upper, lower;
        readonly Sprite paper, lens, cup, cookie;
        const double Degree = Math.PI / 180;

        internal GestureRig(Dictionary<string, Sprite> art)
        {
            relaxed = art["palmRest"];
            spread = art["palmWave"];
            pinch = art["palmPinch"];
            grip = art["palmGrip"];
            flat = art["palmFlat"];
            page = art["palmPaper"];
            down = art["armDown"];
            reach = art["armReach"];
            raised = art["armWave"];
            upper = art["armUpper"];
            lower = art["armLower"];
            paper = art["paper"];
            lens = art["loupe"];
            cup = art["mug"];
            cookie = art["cookie"];
        }

        static PointF Offset(float x, float y, float dx, float dy, float angle)
        {
            double c = Math.Cos(angle * Degree), s = Math.Sin(angle * Degree);
            return new PointF(x + (float)(dx*c - dy*s), y + (float)(dx*s + dy*c));
        }

        internal void Near(Graphics g, float x, float y, float angle, float follow)
        {
            const float scale = .135f;
            PointF joint = Offset(x, y, -54*scale, 151*scale, angle);
            relaxed.At(g, joint.X, joint.Y, 108, 222, .037f, angle + 196 + follow);
            down.At(g, x, y, 95, 35, scale, angle);
        }

        internal void Far(Graphics g, float x, float y, float angle)
        {
            const float scale = .12f;
            PointF joint = Offset(x, y, 82*scale, 110*scale, angle);
            flat.At(g, joint.X, joint.Y, 85, 192, .044f, angle + 102);
            reach.At(g, x, y, 52, 28, scale, angle);
        }

        internal void Wave(Graphics g, float x, float y, float swing, float follow)
        {
            const float scale = .109f;
            float angle = -14 + 15*swing;
            PointF joint = Offset(x, y, 123*scale, -29*scale, angle);
            spread.At(g, joint.X, joint.Y, 155, 215, .037f, angle + 35 + 10*follow);
            raised.At(g, x, y, 75, 70, scale, angle);
        }

        // Solve the elbow from the requested grip centre. The cuff then
        // follows the forearm, and the fingers rotate about the same point.
        const float UpperLength = 10.3f;
        const float LowerLength = 13.4f;
        internal struct Chain
        {
            internal PointF Elbow, Cuff;
            internal float ArmAngle, ForeAngle;
        }
        internal static Chain Solve(float x, float y, PointF target, int bend)
        {
            double dx = target.X-x, dy = target.Y-y;
            double d = Math.Sqrt(dx*dx+dy*dy);
            d = Math.Max(LowerLength-UpperLength, Math.Min(LowerLength+UpperLength, d));
            double along = (d*d+UpperLength*UpperLength-LowerLength*LowerLength)/(2*d);
            double across = bend*Math.Sqrt(Math.Max(0,UpperLength*UpperLength-along*along));
            double axis = Math.Atan2(dy,dx);
            var chain = new Chain();
            chain.Elbow = Offset(x, y, (float)along, (float)across, (float)(axis/Degree));
            chain.ArmAngle = (float)(Math.Atan2(chain.Elbow.Y-y,chain.Elbow.X-x)/Degree);
            chain.ForeAngle = (float)(Math.Atan2(target.Y-chain.Elbow.Y,target.X-chain.Elbow.X)/Degree);
            chain.Cuff = Offset(chain.Elbow.X,chain.Elbow.Y,9.52f,0,chain.ForeAngle);
            return chain;
        }

        void Hold(Graphics g, float x, float y, PointF target, Sprite palm, int bend)
        {
            Chain c = Solve(x, y, target, bend);
            upper.At(g, x, y, 89, 50, .102f, c.ArmAngle-87.16f);
            if (palm == grip)
                palm.At(g, c.Cuff.X, c.Cuff.Y, 100, 178, .041f, c.ForeAngle+87);
            else if (palm == pinch)
                palm.At(g, c.Cuff.X, c.Cuff.Y, 91, 170, .041f, c.ForeAngle+83);
            else
                palm.At(g, c.Cuff.X, c.Cuff.Y, 108, 219, .037f, c.ForeAngle+68);
            lower.At(g, c.Elbow.X, c.Elbow.Y, 39, 42, .103f, c.ForeAngle+3.73f);
        }

        internal void Drink(Graphics g, float x, float shoulder, float lift)
        {
            float tip = Math.Max(0,(lift-.64f)/.36f);
            float angle = -1.2f-8.5f*tip*tip*(3-2*tip);
            float rim = x+5.4f+4.6f*lift;
            float y = shoulder-1.6f-18.45f*lift;
            Hold(g, x+12, shoulder+2, Offset(rim,y,12.75f,9.0f,angle), grip, 1);
            cup.At(g, rim,y,87,22,.104f,angle);
            Hold(g, x-13.5f,shoulder+1,Offset(rim,y,-7.0f,12.2f,angle),relaxed,1);
        }

        internal void Eat(Graphics g, float x, float shoulder, float lift)
        {
            float angle = -13+15*lift;
            float cx = x+10.5f+.9f*lift;
            float cy = shoulder+5.6f-19.4f*lift;
            cookie.At(g,cx,cy,85,77,.094f,angle);
            Hold(g,x-13.2f,shoulder+2,Offset(cx,cy,-5.25f,4.05f,angle),pinch,1);
        }

        internal void Inspect(Graphics g, float x, float shoulder, float inspect, float sweep)
        {
            float turn = -1+3*sweep;
            float sheetX = x+20, sheetY = shoulder+10;
            reach.At(g,x+12,shoulder+2,52,28,.134f,14);
            paper.At(g,sheetX,sheetY,141,155,.128f,turn);
            PointF edge = Offset(sheetX,sheetY,13.5f,7.7f,turn);
            page.At(g,edge.X,edge.Y,67,52,.117f,turn-24);

            float angle = 1+5*sweep;
            float endX = x+1.2f+inspect*sweep*3.3f;
            float endY = shoulder+17.6f-inspect*9;
            lens.At(g,endX,endY,47,280,.092f,angle);
            Hold(g,x-13,shoulder+2,Offset(endX,endY,2.75f,-3.6f,angle),grip,1);
        }
    }
}
