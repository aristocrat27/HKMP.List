using System;
using UnityEngine;

namespace HKMP.List.Client;

internal sealed class TrailPattern
{
    internal const int Density = 32;

    internal sealed class Frame
    {
        internal readonly int Width, Height;
        internal readonly Vector2 Center;
        private readonly int[] pixels;

        internal Frame(int width,int height,Vector2 center)
        {
            Width=width;
            Height=height;
            Center=center;
            pixels = new int[width*height];
        }

        internal void Set(int x,int y,Color32 color)
        {
            int light = (color.r+2*color.g+color.b)/4;
            pixels[y*Width+x] = (color.a<<8) | (light*color.a/255);
        }

        internal int Pixel(int x,int y) =>
            (uint)x < Width && (uint)y < Height ? pixels[y*Width+x] : 0;
    }

    private const int Radius = 12, Step = 3;
    private const int Side = 2*Radius/Step+1;
    private readonly int[] patch = new int[Side*Side];
    private readonly Vector2 feature;
    private readonly Vector2 origin;
    private readonly int contrast;
    private static readonly (int x,int y,int weight)[][] rotations = Rotations();

    private static (int,int,int)[][] Rotations()
    {
        var result = new (int,int,int)[19][];
        var offsets = new (int x,int y,int distance)[Side*Side];
        int n=0;
        for (int y=-Radius;y<=Radius;y+=Step)
            for (int x=-Radius;x<=Radius;x+=Step)
                offsets[n++]=(x,y,x*x+y*y);
        Array.Sort(offsets,(a,b)=>a.distance.CompareTo(b.distance));
        for (int i=0;i<result.Length;i++)
        {
            var angle = (i-9)*Math.PI/18;
            var sin = Math.Sin(angle);
            var cos = Math.Cos(angle);
            var points = result[i] = new (int,int,int)[Side*Side];
            for (int j=0;j<offsets.Length;j++)
            {
                var (x,y,distance)=offsets[j];
                points[j]=((int)Math.Round(x*cos-y*sin),(int)Math.Round(x*sin+y*cos),distance<=36 ? 4 : 1);
            }
        }
        return result;
    }

    internal TrailPattern(Frame idle,Vector2 offset)
    {
        origin = idle.Center+offset;
        float px=offset.x*Density+(idle.Width-1)*.5f;
        float py=offset.y*Density+(idle.Height-1)*.5f;
        int fx=0,fy=0;
        float nearest=float.MaxValue;
        for (int y=0;y<idle.Height;y++)
            for (int x=0;x<idle.Width;x++)
            {
                if ((idle.Pixel(x,y)>>8)<128) continue;
                float d=(x-px)*(x-px)+(y-py)*(y-py);
                if (d>=nearest) continue;
                nearest=d;
                fx=x;
                fy=y;
            }
        if (nearest==float.MaxValue) return;
        feature=origin+new Vector2(fx-px,fy-py)/Density;
        for (int i=0;i<patch.Length;i++)
        {
            var p=rotations[9][i];
            patch[i]=idle.Pixel(fx+p.x,fy+p.y);
            contrast+=Difference(patch[i],0)*p.weight;
        }
    }

    private static int Difference(int a,int b) =>
        Math.Abs((a>>8)-(b>>8))+Math.Abs((a&255)-(b&255));

    internal Vector2 Locate(Frame frame,Vector2 fallback)
    {
        if (contrast<1800) return fallback;
        float px=(feature.x-frame.Center.x)*Density+(frame.Width-1)*.5f;
        float py=(feature.y-frame.Center.y)*Density+(frame.Height-1)*.5f;
        int best=int.MaxValue, bx=0, by=0, angle=9;
        void Search(int x0,int y0,int distance,int stride,int from,int to,int turn)
        {
            for (int y=Math.Max(0,y0-distance);y<=Math.Min(frame.Height-1,y0+distance);y+=stride)
            for (int x=Math.Max(0,x0-distance);x<=Math.Min(frame.Width-1,x0+distance);x+=stride)
            {
                if ((frame.Pixel(x,y)>>8)<48) continue;
                int penalty=(int)(2*((px-x)*(px-x)+(py-y)*(py-y)));
                for (int r=from;r<=to;r+=turn)
                {
                    int score=penalty+Math.Abs(r-9)*95;
                    var samples=rotations[r];
                    for (int i=0;i<patch.Length && score<best;i++)
                    {
                        var p=samples[i];
                        score+=p.weight*Difference(patch[i],frame.Pixel(x+p.x,y+p.y));
                    }
                    if (score>=best) continue;
                    best=score;
                    bx=x;
                    by=y;
                    angle=r;
                }
            }
        }
        Search((int)Math.Round(px),(int)Math.Round(py),40,3,0,18,3);
        if (best==int.MaxValue) return fallback;
        Search(bx,by,3,1,Math.Max(0,angle-2),Math.Min(18,angle+2),1);
        if (best>Math.Min(15500,contrast*.8f)) return fallback;
        return origin+new Vector2(bx-px,by-py)/Density;
    }
}
