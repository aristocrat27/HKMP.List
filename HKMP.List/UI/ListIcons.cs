using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace HKMP.List.UI;

internal static partial class Chrome
{
    internal static Image Icon(Transform parent, string key, Color color)
    {
        var image = ListUiFactory.CreateImage(parent,key,color);
        image.sprite = Glyph(key);
        image.preserveAspect = true;
        return image;
    }

    internal static Sprite Glyph(string key)
    {
        if (Cache.TryGetValue(key,out var sprite) && sprite) return sprite;
        var strokes = new List<(Vector2 start, Vector2 delta, float length)>();
        void Path(params float[] coords)
        {
            for (int i=2;i<coords.Length;i+=2)
            {
                var a = new Vector2(coords[i-2],coords[i-1]);
                var delta = new Vector2(coords[i],coords[i+1])-a;
                strokes.Add((a,delta,Mathf.Max(.0001f,delta.sqrMagnitude)));
            }
        }
        void Circle(float x,float y,float radius)
        {
            for (int i=0;i<24;i++)
            {
                float a=i*Mathf.PI/12, b=(i+1)*Mathf.PI/12;
                Path(x+radius*Mathf.Cos(a),y+radius*Mathf.Sin(a),x+radius*Mathf.Cos(b),y+radius*Mathf.Sin(b));
            }
        }
        switch (key)
        {
            case "Back": Path(15,5,8,12,15,19); break;
            case "AddAdmin":
                Circle(9,8,3.5f); Path(2,20,2,18,4,15,7,14,11,14,14,15,16,18,16,20);
                Path(19,7,19,15); Path(15,11,23,11); break;
            case "Transfer":
                Path(3,7,21,7); Path(16,2,21,7,16,12);
                Path(21,17,3,17); Path(8,12,3,17,8,22); break;
            case "Players":
                Circle(9,8,3.5f); Path(2,20,2,18,4,15,7,14,11,14,14,15,16,18,16,20);
                Path(16,5,18,6,19,8,18,10,16,11); Path(18,14,21,16,22,20); break;
            case "Skins":
                Path(8,3,9,5,12,6,15,5,16,3,22,7,19,12,17,11,17,21,7,21,7,11,5,12,2,7,8,3);
                break;
            case "Teams":
                Path(5,22,5,3,12,3,15,6,21,6,21,16,15,16,12,13,5,13); break;
            case "Server":
                for(int i=3;i<15;i+=11) { Path(4,i,20,i,21,i+1,21,i+6,20,i+7,4,i+7,3,i+6,3,i+1,4,i); Path(7,i+3.5f,8,i+3.5f); }
                break;
            case "Protection":
                Path(12,2,21,6,20,14,17,19,12,22,7,19,4,14,3,6,12,2);
                Path(8,12,11,15,16,9); break;
            case "Hunt":
                Circle(12,12,7); Circle(12,12,1.5f); Path(2,12,6,12); Path(18,12,22,12); Path(12,2,12,6); Path(12,18,12,22); break;
            case "Fun":
                Circle(12,12,9); Circle(9,10,1); Circle(15,10,1);
                Path(7,14,9,16,12,17,15,16,17,14); break;
            case "Trails":
                Circle(17,8,4); Path(14,5,3,16); Path(14,10,4,20);
                Path(18,12,11,19); break;
            case "Settings":
                Path(3,7,6,7); Circle(9,7,2.5f); Path(12,7,21,7);
                Path(3,17,12,17); Circle(15,17,2.5f); Path(18,17,21,17); break;
            case "Search": Circle(10,10,7); Path(15,15,21,21); break;
            case "Sort": Path(4,8,8,4,12,8); Path(8,4,8,20); Path(12,16,16,20,20,16); Path(16,20,16,4); break;
            case "Next": Path(9,5,16,12,9,19); break;
            case "Close": Path(6,6,18,18); Path(6,18,18,6); break;
            case "Menu": Path(3,5,21,5); Path(3,12,21,12); Path(3,19,21,19); break;
            case "Note": Path(4,15,16,3,21,8,9,20,3,21,4,15); Path(13,6,18,11); break;
            case "Grip": Path(6,19,19,6); Path(13,19,19,13); break;
            default: throw new ArgumentException(key);
        }
        return Draw(key,48,0,(x,y)=>
        {
            var point = new Vector2(x/2,y/2);
            float closest=5;
            foreach (var stroke in strokes)
            {
                var diff=point-stroke.start;
                var distance=diff-stroke.delta*Mathf.Clamp01(Vector2.Dot(diff,stroke.delta)/stroke.length);
                closest=Mathf.Min(closest,distance.sqrMagnitude);
            }
            return new Color(1,1,1,Mathf.Clamp01(2.35f-2*Mathf.Sqrt(closest)));
        });
    }
}
