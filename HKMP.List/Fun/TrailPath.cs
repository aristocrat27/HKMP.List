using System;
using UnityEngine;

namespace HKMP.List.Client;

internal sealed class TrailPath
{
    private const int Capacity=256;
    private readonly Vector3[] history=new Vector3[Capacity];
    private readonly float[] times=new float[Capacity];
    private int head,count;
    internal readonly Vector3[] Points=new Vector3[122];
    private readonly Vector3[] filtered=new Vector3[122];

    internal void Clear() => count=0;

    private int Index(int age) => (head-age+Capacity)%Capacity;

    internal int Update(Vector3 origin,float now,float duration,int roundness)
    {
        if (count!=0 && (now<times[head] || now-times[head]>=duration)) Clear();
        if (count==0 || now>times[head] && (count==1 || times[head]-times[Index(1)]>=1f/120))
        {
            head=(head+1)%Capacity;
            if (count<Capacity) count++;
        }
        history[head]=origin;
        times[head]=now;
        while (count>2 && times[Index(count-2)]<=now-duration) count--;
        if (count<2) return 0;

        float span=Math.Min(duration,now-times[Index(count-1)]);
        int segments=Math.Max(12,Math.Min(Points.Length-1,(int)Math.Ceiling(span*60)));
        Points[0]=origin;
        int older=1;
        for (int i=1;i<=segments;i++)
        {
            float at=now-span*i/segments;
            while (older<count-1 && times[Index(older)]>at) older++;
            int a=Index(older), b=Index(older-1);
            float t=(at-times[a])/(times[b]-times[a]);
            Points[i]=Vector3.Lerp(history[a],history[b],t);
        }

        Smooth(Points,filtered,segments,roundness);

        int used=1;
        for (int i=1;i<=segments;i++)
        {
            if ((Points[i]-Points[used-1]).sqrMagnitude<.0004f) continue;
            Points[used++]=Points[i];
        }
        return used>1 ? used : 0;
    }

    internal static void Smooth(Vector3[] points,Vector3[] buffer,int last,int roundness)
    {
        int radius=Math.Min(last,roundness);
        if (radius<=0) return;
        float weight=1f/((radius+1)*(radius+1));
        for (int i=1;i<last;i++)
        {
            var sum=points[i]*(radius+1);
            for (int d=1;d<=radius;d++)
            {
                var left=i>=d ? points[i-d] : 2*points[0]-points[d-i];
                var right=i+d<=last ? points[i+d] : 2*points[last]-points[2*last-i-d];
                sum+=(left+right)*(radius+1-d);
            }
            buffer[i]=sum*weight;
        }
        Array.Copy(buffer,1,points,1,last-1);
    }
}
