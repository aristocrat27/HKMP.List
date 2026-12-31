using System;
using System.Collections.Generic;
using HKMP.List.Shared;
using HKMP.List.UI;
using UnityEngine;

namespace HKMP.List.Client;

[DefaultExecutionOrder(31999)]
internal sealed class TrailAnchor : MonoBehaviour
{
    internal TrailStyle Style;
    private tk2dBaseSprite sprite;
    private tk2dSpriteDefinition idle;
    private Renderer body;
    private LineRenderer trail;
    private readonly TrailPath path=new();
    private readonly TrailPose tracker=new();
    private Vector2 offset;

    internal void Bind(Transform actor,LineRenderer renderer)
    {
        trail=renderer;
        sprite=actor.GetComponent<tk2dBaseSprite>();
        body=actor.GetComponent<Renderer>();
        var animator=actor.GetComponent<tk2dSpriteAnimator>();
        if (animator) idle=ListSkinPreviewProvider.GetFirstFrameDefinition(animator.GetClipByName("Idle"));
    }

    internal static Vector2 Offset(TrailStyle style) => new Vector2(style.AnchorX,style.AnchorY)*.001f;

    internal void Clear()
    {
        path.Clear();
        if (trail) trail.positionCount=0;
    }

    private void OnDisable() => Clear();

    private void LateUpdate()
    {
        if (Style==null || !trail) return;
        var point=Offset(Style);
        if (offset!=point)
        {
            offset=point;
            Clear();
        }
        var position=point+new Vector2(0,-.4f);
        if (sprite && idle!=null)
        {
            var material=body ? body.sharedMaterial : null;
            var texture=material ? material.mainTexture as Texture2D : null;
            if (!texture && idle.material) texture=idle.material.mainTexture as Texture2D;
            var frames=sprite.Collection ? sprite.Collection.inst?.spriteDefinitions : null;
            int id=sprite.spriteId;
            var frame=frames!=null && id>=0 && id<frames.Length ? frames[id] : null;
            position=Vector2.Scale(tracker.Locate(idle,frame,texture,offset),sprite.scale);
        }
        transform.localPosition=new Vector3(position.x,position.y,Style.Behind ? .001f : -.001f);
        int count=path.Update(transform.position,Time.time,Style.Length*.01f,Style.Roundness);
        trail.positionCount=count;
        if (count>0) trail.SetPositions(path.Points);
    }
}

internal sealed class TrailPose
{
    private tk2dSpriteDefinition idle;
    private Texture2D skin;
    private TrailPattern.Frame reference;
    private TrailPattern pattern;
    private Vector2 offset;
    private readonly Dictionary<tk2dSpriteDefinition,Vector2> poses=new();
    private bool failed;

    internal Vector2 Locate(tk2dSpriteDefinition restFrame,tk2dSpriteDefinition frame,Texture2D texture,Vector2 pointOffset)
    {
        if (skin!=texture || idle!=restFrame)
        {
            idle=restFrame;
            skin=texture;
            reference=null;
            pattern=null;
            poses.Clear();
            failed=false;
        }
        if (offset!=pointOffset)
        {
            offset=pointOffset;
            pattern=null;
            poses.Clear();
        }
        var rest=idle.GetBounds();
        var origin=(Vector2)rest.center+offset;
        if (frame==null || frame==idle) return origin;
        if (poses.TryGetValue(frame,out var point)) return point;
        var pose=frame.GetBounds();
        var displacement=Vector2.ClampMagnitude((Vector2)(pose.center-rest.center),.45f);
        point=origin+displacement;
        if (skin && !failed)
        {
            try
            {
                reference ??= Read(idle,skin);
                var current=Read(frame,skin);
                if (reference!=null && current!=null)
                {
                    pattern ??= new TrailPattern(reference,offset);
                    point=pattern.Locate(current,point);
                }
            }
            catch (Exception e)
            {
                failed=true;
                Debug.LogWarning("HKMP.List trail anchor: "+e.Message);
            }
        }
        poses[frame]=point;
        return point;
    }

    private static TrailPattern.Frame Read(tk2dSpriteDefinition frame,Texture2D atlas)
    {
        var uv=frame.uvs;
        if (uv==null || uv.Length!=4) return null;
        var bounds=frame.GetBounds();
        int w=Mathf.RoundToInt(bounds.size.x*TrailPattern.Density);
        int h=Mathf.RoundToInt(bounds.size.y*TrailPattern.Density);
        if (w<2 || h<2 || w>192 || h>192) return null;
        var result=new TrailPattern.Frame(w,h,bounds.center);
        var dx=(uv[1]-uv[0])/w;
        var dy=(uv[2]-uv[0])/h;
        var start=uv[0]+(dx+dy)*.5f;
        if (atlas.isReadable && atlas.format==TextureFormat.RGBA32)
        {
            int width=atlas.width,height=atlas.height;
            var pixels=atlas.GetPixelData<Color32>(0);
            for (int y=0;y<h;y++)
            for (int x=0;x<w;x++)
            {
                var sample=start+x*dx+y*dy;
                int col=Mathf.Clamp((int)(sample.x*width),0,width-1);
                int row=Mathf.Clamp((int)(sample.y*height),0,height-1);
                result.Set(x,y,pixels[row*width+col]);
            }
            return result;
        }

        bool rotated=Mathf.Abs(dx.y)>Mathf.Abs(dx.x);
        int tw=rotated ? h : w,th=rotated ? w : h;
        var previous=RenderTexture.active;
        var target=RenderTexture.GetTemporary(tw,th,0,RenderTextureFormat.ARGB32);
        Texture2D copy=null;
        try
        {
            Graphics.Blit(atlas,target,uv[3]-uv[0],uv[0]);
            RenderTexture.active=target;
            copy=new Texture2D(tw,th,TextureFormat.RGBA32,false);
            copy.ReadPixels(new Rect(0,0,tw,th),0,0,false);
            var pixels=copy.GetPixels32();
            for (int y=0;y<h;y++)
            for (int x=0;x<w;x++)
                result.Set(x,y,pixels[rotated ? x*tw+y : y*tw+x]);
            return result;
        }
        finally
        {
            RenderTexture.active=previous;
            RenderTexture.ReleaseTemporary(target);
            if (copy) UnityEngine.Object.Destroy(copy);
        }
    }
}
