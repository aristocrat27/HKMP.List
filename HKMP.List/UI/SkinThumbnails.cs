using System;
using System.Collections.Generic;
using System.IO;
using Hkmp.Api.Client;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace HKMP.List.UI;

internal static class SkinThumbnails
{
    private const int Width=140, Height=130;
    private static readonly Rect Side=new(3582,85,61,130);
    private static readonly Rect Bench=new(2889,2522,79,125);
    private static readonly Dictionary<byte,(Sprite Side,Sprite Bench)> Ready=new();
    private static readonly Queue<byte> Warmup=new();
    private static readonly List<(Image Target,byte Id,ListSkinPreviewMode Mode)> Waiting=new();
    private static string folder;

    internal static void Preload(string work,byte[] ids,bool refresh=false)
    {
        folder=Path.Combine(work,"previews-v1");
        if (refresh)
        {
            Dispose();
            ListSkinPreviewProvider.ClearSourceTextures();
            if (Directory.Exists(folder))
                foreach (var id in ids) File.Delete(FileName(id));
        }
        Warmup.Clear();
        foreach (var id in ids)
            if (!Ready.ContainsKey(id)) Warmup.Enqueue(id);
    }

    private static string FileName(byte id) => Path.Combine(folder,id+".rgba");

    internal static void Bind(Image target,byte id,ListSkinPreviewMode mode)
    {
        for (int i=Waiting.Count-1;i>=0;i--)
            if (Waiting[i].Target==target) Waiting.RemoveAt(i);
        if (Ready.TryGetValue(id,out var pair))
        {
            target.sprite=mode==ListSkinPreviewMode.Bench ? pair.Bench : pair.Side;
            target.color=Color.white;
            return;
        }
        target.sprite=Chrome.Glyph("Skins");
        target.color=Chrome.Soft;
        Waiting.Add((target,id,mode));
    }

    internal static void Pump(IClientApi api)
    {
        if (folder==null) return;
        for (int i=Waiting.Count-1;i>=0;i--)
            if (!Waiting[i].Target) Waiting.RemoveAt(i);
        if (Waiting.Count>0)
        {
            Prepare(api,Waiting[0].Id);
            return;
        }
        while (Warmup.Count>0)
        {
            var id=Warmup.Dequeue();
            if (Ready.ContainsKey(id)) continue;
            Prepare(api,id);
            return;
        }
    }

    internal static void Prepare(IClientApi api,byte id)
    {
        if (folder==null || Ready.ContainsKey(id)) return;
        try
        {
            var path=FileName(id);
            var data=Read(path);
            var atlas=data==null ? ListSkinPreviewProvider.GetSkinTexture(api,id) : null;
            if (data==null && !atlas) return;
            var sheet=new Texture2D(Width,Height,TextureFormat.RGBA32,false)
            {
                name="HKMP.List.Preview."+id,
                filterMode=FilterMode.Point,
                wrapMode=TextureWrapMode.Clamp,
                hideFlags=HideFlags.DontUnloadUnusedAsset
            };
            Sprite side=null;
            try
            {
                if (data!=null) sheet.LoadRawTextureData(data);
                else
                {
                    CopyFrame(atlas,sheet,Side,0);
                    CopyFrame(atlas,sheet,Bench,(int)Side.width);
                    Save(path,sheet.GetRawTextureData());
                }
                sheet.Apply(false,true);
                side=Frame(sheet,Side,0);
                Ready[id]=(side,Frame(sheet,Bench,Side.width));
            }
            catch
            {
                if (side) Object.Destroy(side);
                Object.Destroy(sheet);
                throw;
            }
        }
        catch (Exception e) { Debug.LogWarning("HKMP.List preview #"+id+": "+e.Message); }
        finally
        {
            for (int i=Waiting.Count-1;i>=0;i--)
            {
                var request=Waiting[i];
                if (request.Id!=id) continue;
                Waiting.RemoveAt(i);
                if (!request.Target || !Ready.TryGetValue(id,out var pair)) continue;
                request.Target.sprite=request.Mode==ListSkinPreviewMode.Bench ? pair.Bench : pair.Side;
                request.Target.color=Color.white;
            }
        }
    }

    private static Sprite Frame(Texture2D sheet,Rect source,float x)
    {
        var sprite=Sprite.Create(sheet,new Rect(x,0,source.width,source.height),
            new Vector2(.5f,.5f),64,0,SpriteMeshType.FullRect);
        sprite.hideFlags=HideFlags.DontUnloadUnusedAsset;
        return sprite;
    }

    private static void CopyFrame(Texture2D atlas,Texture2D sheet,Rect frame,int x)
    {
        var previous=RenderTexture.active;
        var target=RenderTexture.GetTemporary((int)frame.width,(int)frame.height,0,RenderTextureFormat.ARGB32);
        try
        {
            Graphics.Blit(atlas,target,frame.size/4096f,frame.position/4096f);
            RenderTexture.active=target;
            sheet.ReadPixels(new Rect(0,0,frame.width,frame.height),x,0,false);
        }
        finally
        {
            RenderTexture.active=previous;
            RenderTexture.ReleaseTemporary(target);
        }
    }

    private static byte[] Read(string path)
    {
        try
        {
            if (File.Exists(path) && new FileInfo(path).Length==Width*Height*4)
                return File.ReadAllBytes(path);
        }
        catch (Exception e) { Debug.LogWarning("HKMP.List preview read: "+e.Message); }
        return null;
    }

    private static void Save(string path,byte[] data)
    {
        try
        {
            Directory.CreateDirectory(folder);
            File.WriteAllBytes(path,data);
        }
        catch (Exception e) { Debug.LogWarning("HKMP.List preview write: "+e.Message); }
    }

    internal static void Dispose()
    {
        foreach (var pair in Ready.Values)
        {
            if (pair.Side) Object.Destroy(pair.Side.texture);
            if (pair.Side) Object.Destroy(pair.Side);
            if (pair.Bench) Object.Destroy(pair.Bench);
        }
        Ready.Clear();
        Waiting.Clear();
        Warmup.Clear();
    }
}
