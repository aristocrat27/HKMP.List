using System;
using System.Collections.Generic;
using HKMP.List.Shared;
using Modding;
using UnityEngine;
using Object = UnityEngine.Object;

namespace HKMP.List.Client;

internal sealed partial class FunRuntime : IDisposable
{
    private FunRules rules = new();
    private readonly Dictionary<ushort,TrailStyle> styles = new();
    private sealed class PlayerTrail
    {
        internal TrailRenderer Renderer;
        internal Vector3 Position;
        internal (int Length,int Width,int Rgb) Style;
    }
    private readonly Dictionary<Transform,PlayerTrail> trails = new();
    private readonly Dictionary<Transform,(Vector3 position,Quaternion rotation)> poses = new();
    private readonly HashSet<Transform> seen = new();
    private readonly List<Transform> expired = new();
    private Material material;
    private bool movement, spells, parry, slashHits;

    internal void Style(ushort actor,TrailStyle style)
    {
        if (style == null) styles.Remove(actor);
        else styles[actor] = style;
    }

    internal static Color Tint(int rgb) => new Color32((byte)(rgb>>16),(byte)(rgb>>8),(byte)rgb,255);

    internal void Sync(FunRules next)
    {
        if (rules.AnyPogo && !next.AnyPogo) ResetPogo();
        rules = next;
        if (pull.Summoned ? !next.PullSummons : !next.PullTerrain) pull = default;
        bool move = next.AnyPogo || next.PullTerrain || next.PullSummons || next.Dive45 || next.Parry;
        if (move != movement)
        {
            if (move)
            {
                On.HeroController.FixedUpdate += Physics;
                try { On.NailSlash.StartSlash += StartSwing; }
                catch
                {
                    On.HeroController.FixedUpdate -= Physics;
                    throw;
                }
            }
            else StopMovement();
            movement = move;
        }
        bool listen = next.AnyPogo || next.Parry;
        if (listen != slashHits)
        {
            if (listen) ModHooks.SlashHitHook += SlashHit;
            else ModHooks.SlashHitHook -= SlashHit;
            slashHits = listen;
        }
        if (next.Parry != parry)
        {
            if (next.Parry) On.HeroController.TakeDamage += Damage;
            else On.HeroController.TakeDamage -= Damage;
            parry = next.Parry;
        }
        if (spells != (next.Swap || next.Split)) SetSpells(next.Swap || next.Split);
    }

    private void StopMovement()
    {
        On.NailSlash.StartSlash -= StartSwing;
        On.HeroController.FixedUpdate -= Physics;
        swing = null;
        blade = null;
        bodyOwner = null;
        heroBody = null;
        pull = default;
    }

    internal void Pump(ListClientAddon addon,bool menuOpen)
    {
        bool visuals = rules.Name45 || rules.Slash45 || rules.Scream45 || rules.Dive45 ||
            rules.Trails || poses.Count != 0 || trails.Count != 0;
        if (!spells && !visuals) return;
        var hero = HeroController.instance;
        if (spells) Fly(addon,hero,menuOpen);
        if (!visuals) return;
        seen.Clear();
        if (hero && hero.isActiveAndEnabled && !hero.cState.dead && !hero.cState.transitioning)
        {
            Actor(hero.transform,null,ListMod.GlobalSettings.Trail);
            foreach (var player in addon.Api.ClientManager.Players)
            {
                if (!player.IsInLocalScene || !player.PlayerObject || !player.PlayerObject.activeInHierarchy) continue;
                styles.TryGetValue(player.Id,out var style);
                Actor(player.PlayerObject.transform,player.PlayerContainer ? player.PlayerContainer.transform : null,style);
            }
        }
        Cleanup();
    }

    private void Actor(Transform actor,Transform container,TrailStyle style)
    {
        if (rules.Trails && style is { Enabled:true }) Trail(actor,style);
        if (rules.Name45)
        {
            var name = actor.Find("Username");
            if (!name && container) name = container.Find("Username");
            if (name) Rotate(name,actor.lossyScale.x < 0 && name.parent == actor ? -45 : 45,false);
        }
        if (rules.Slash45)
        {
            RotateChildren(actor.Find("Attacks"),true);
            if (container) RotateChildren(container,true,true);
        }
        if (rules.Scream45 || rules.Dive45)
        {
            var spellsRoot = actor.Find("Spells");
            if (!spellsRoot && container) spellsRoot = container.Find("Spells");
            RotateChildren(spellsRoot,false);
        }
    }

    private void RotateChildren(Transform group,bool attacks,bool detached=false)
    {
        if (!group) return;
        for (int i=0; i<group.childCount; i++)
        {
            var child = group.GetChild(i);
            if (!child.gameObject.activeInHierarchy) continue;
            string name = child.name;
            if (attacks)
            {
                if (name.StartsWith("Dash Slash",StringComparison.Ordinal) ||
                    name.StartsWith("DashSlashCollider",StringComparison.Ordinal))
                    Rotate(child,detached && child.localScale.x < 0 ? 45 : -45,true);
            }
            else if (rules.Scream45 && name.StartsWith("Scr Heads",StringComparison.Ordinal))
                Rotate(child,45,true);
            else if (rules.Dive45 && (name.StartsWith("Q Flash Start",StringComparison.Ordinal) ||
                name.StartsWith("Q Charge",StringComparison.Ordinal) || name.StartsWith("Q Trail",StringComparison.Ordinal) ||
                name.StartsWith("Q Slam",StringComparison.Ordinal) || name.StartsWith("Q Pillar",StringComparison.Ordinal) ||
                name.StartsWith("Q1 Pillar",StringComparison.Ordinal) || name.StartsWith("Q Mega",StringComparison.Ordinal)))
                Rotate(child,-45,true);
        }
    }

    private void Rotate(Transform target,float degrees,bool orbit)
    {
        seen.Add(target);
        if (!poses.TryGetValue(target,out var pose))
        {
            pose = (target.localPosition,target.localRotation);
            poses.Add(target,pose);
        }
        var rotation = Quaternion.Euler(0,0,degrees);
        target.localRotation = rotation*pose.rotation;
        if (orbit) target.localPosition = rotation*pose.position;
    }

    private void Trail(Transform actor,TrailStyle style)
    {
        seen.Add(actor);
        var position = actor.position;
        if (!trails.TryGetValue(actor,out var current) || !current.Renderer)
        {
            if (!material) material = new Material(Shader.Find("Sprites/Default"));
            var obj = new GameObject("List Trail");
            obj.layer = actor.gameObject.layer;
            obj.transform.SetParent(actor,false);
            obj.transform.localPosition = new Vector3(0,-.3f,-.02f);
            var created = obj.AddComponent<TrailRenderer>();
            created.sharedMaterial = material;
            created.minVertexDistance = .06f;
            created.numCapVertices = 4;
            created.numCornerVertices = 3;
            created.endWidth = 0;
            var renderer = actor.GetComponent<Renderer>();
            if (renderer) created.sortingLayerID = renderer.sortingLayerID;
            created.sortingOrder = (renderer ? renderer.sortingOrder : 0)+1;
            trails[actor] = current = new PlayerTrail { Renderer=created, Position=position };
        }
        var trail = current.Renderer;
        if ((current.Position-position).sqrMagnitude > 64) trail.Clear();
        current.Position = position;
        var next = (style.Length,style.Width,style.Rgb);
        if (current.Style == next) return;
        current.Style = next;
        trail.time = style.Length*.01f;
        trail.startWidth = style.Width*.01f;
        var color = Tint(style.Rgb);
        trail.startColor = color;
        color.a = 0;
        trail.endColor = color;
    }

    private void Cleanup()
    {
        expired.Clear();
        foreach (var pair in poses)
        {
            if (pair.Key && seen.Contains(pair.Key)) continue;
            if (pair.Key)
            {
                pair.Key.localPosition = pair.Value.position;
                pair.Key.localRotation = pair.Value.rotation;
            }
            expired.Add(pair.Key);
        }
        foreach (var key in expired) poses.Remove(key);
        expired.Clear();
        foreach (var pair in trails)
        {
            if (pair.Key && seen.Contains(pair.Key)) continue;
            if (pair.Value.Renderer) Object.Destroy(pair.Value.Renderer.gameObject);
            expired.Add(pair.Key);
        }
        foreach (var key in expired) trails.Remove(key);
    }

    public void Dispose()
    {
        Sync(new FunRules());
        styles.Clear();
        seen.Clear();
        Cleanup();
        if (material) Object.Destroy(material);
        material = null;
    }
}
