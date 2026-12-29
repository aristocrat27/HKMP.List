using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HKMP.List.Shared;
using HutongGames.PlayMaker.Actions;
using MonoMod.RuntimeDetour;
using UnityEngine;
using Object = UnityEngine.Object;

namespace HKMP.List.Client;

internal sealed partial class FunRuntime
{
    private sealed class Shot
    {
        internal GameObject Owner;
        internal bool Local, Flukes, Right, Upgraded, Converted, Impact;
        internal int Frame, Damage;
        internal float Until;
        internal Vector2 Last;
        internal readonly List<GameObject> Parts = new();

        internal bool Track(out Vector2 point,bool needCenter)
        {
            point = Vector2.zero;
            if (!Owner || !Owner.activeInHierarchy || Time.time >= Until) return false;
            for (int i=Parts.Count-1; i>=0; i--)
            {
                var part = Parts[i];
                if (!part || !part.activeInHierarchy) Parts.RemoveAt(i);
                else if (needCenter) point += (Vector2)part.transform.position;
            }
            if (Parts.Count == 0) return false;
            if (needCenter) point /= Parts.Count;
            return true;
        }

        internal void Remove()
        {
            foreach (var part in Parts)
            {
                if (!part || !part.activeInHierarchy) continue;
                if (Local && !Converted) part.Recycle();
                else { part.SetActive(false); Object.Destroy(part); }
            }
            Parts.Clear();
        }
    }

    private readonly List<Shot> shots = new();
    private Hook remoteCast,remoteAwake;
    private Shot casting;
    private bool converting;
    private Type fireballType;
    private PlayMakerFSM spellControl;
    private readonly GameObject[] spirits = new GameObject[2];
    private readonly GameObject[] larvae = new GameObject[2];

    private void SetSpells(bool enabled)
    {
        if (enabled)
        {
            var assembly = typeof(Hkmp.Game.Team).Assembly;
            var type = assembly.GetType("Hkmp.Animation.Effects.FireballBase",true);
            fireballType = assembly.GetType("Hkmp.Animation.Effects.Fireball",true);
            var play = type.GetMethods(HkmpBridge.Flags).Single(m=>m.Name=="Play" && m.GetParameters().Length==7);
            MethodInfo Callback(string name,Type owner) => GetType().GetMethod(name,HkmpBridge.Flags).MakeGenericMethod(owner);
            try
            {
                remoteCast = new Hook(play,Callback(nameof(Cast),type),this);
                remoteAwake = new Hook(fireballType.GetMethod("Awake",HkmpBridge.Flags),Callback(nameof(AwakeSpirit),fireballType),this);
                On.SpellFluke.OnEnable += Fluke;
                On.ObjectPoolExtensions.Spawn_GameObject_Vector3_Quaternion += Spawn;
                spells = true;
            }
            catch
            {
                remoteCast?.Dispose();
                remoteAwake?.Dispose();
                On.SpellFluke.OnEnable -= Fluke;
                throw;
            }
        }
        else
        {
            spells = false;
            On.ObjectPoolExtensions.Spawn_GameObject_Vector3_Quaternion -= Spawn;
            On.SpellFluke.OnEnable -= Fluke;
            remoteCast?.Dispose();
            remoteAwake?.Dispose();
            foreach (var shot in shots) if (shot.Converted) shot.Remove();
            shots.Clear();
            casting = null;
            spellControl = null;
            Array.Clear(spirits,0,2);
            Array.Clear(larvae,0,2);
        }
    }

    private void Prefabs(HeroController hero)
    {
        if (!hero || !hero.spellControl || spellControl == hero.spellControl) return;
        for (int i=0;i<2;i++)
        {
            var parent = hero.spellControl.Fsm.GetState("Fireball "+(i+1))?.Actions
                .OfType<SpawnObjectFromGlobalPool>().FirstOrDefault()?.gameObject.Value;
            var fsm = parent ? parent.LocateMyFSM("Fireball Cast") : null;
            spirits[i] = fsm?.Fsm.GetState("Cast Right")?.Actions.OfType<SpawnObjectFromGlobalPool>()
                .FirstOrDefault()?.gameObject.Value;
            larvae[i] = fsm?.Fsm.GetState("Flukes")?.Actions.OfType<FlingObjectsFromGlobalPool>()
                .FirstOrDefault()?.gameObject.Value;
        }
        spellControl = hero.spellControl;
    }

    private void Cast<T>(Action<T,GameObject,bool[],string,int,float,bool,int> orig,T self,
        GameObject actor,bool[] info,string name,int blast,float scale,bool flip,int damage)
    {
        var old = casting;
        var shot = new Shot { Owner=actor, Upgraded=name=="Fireball 2", Right=actor.transform.localScale.x<0,
            Until=Time.time+2f, Frame=Time.frameCount };
        casting = shot;
        try { orig(self,actor,info,name,blast,scale,flip,damage); }
        finally { casting=old; }
        if (shot.Parts.Count != 0) shots.Add(shot);
    }

    private void AwakeSpirit<T>(Action<T> orig,T self) where T:Component
    {
        orig(self);
        if (!converting && casting != null) casting.Parts.Add(self.gameObject);
    }

    private void Fluke(On.SpellFluke.orig_OnEnable orig,SpellFluke fluke)
    {
        orig(fluke);
        if (casting == null || converting) return;
        casting.Flukes = true;
        casting.Parts.Add(fluke.gameObject);
    }

    private GameObject Spawn(On.ObjectPoolExtensions.orig_Spawn_GameObject_Vector3_Quaternion orig,
        GameObject prefab,Vector3 position,Quaternion rotation)
    {
        var part = orig(prefab,position,rotation);
        if (!part || converting || casting != null || !prefab) return part;
        bool flukes = prefab == larvae[0] || prefab == larvae[1];
        if (!flukes && prefab != spirits[0] && prefab != spirits[1]) return part;
        var hero = HeroController.instance;
        if (!hero) return part;
        foreach (var old in shots) old.Parts.Remove(part);
        var shot = flukes ? shots.LastOrDefault(s=>s.Local && s.Flukes && !s.Converted && s.Frame==Time.frameCount) : null;
        if (shot == null)
        {
            shot = new Shot { Local=true, Owner=hero.gameObject, Right=hero.cState.facingRight, Last=position,
                Flukes=flukes, Frame=Time.frameCount, Upgraded=PlayerData.instance.fireballLevel>1, Until=Time.time+2f };
            shots.Add(shot);
        }
        shot.Parts.Add(part);
        return part;
    }

    internal static bool IsMouseKey(KeyCode key) => key >= KeyCode.Mouse0 && key <= KeyCode.Mouse6;

    internal static bool BindingDown(KeyCode key) => IsMouseKey(key)
        ? Input.GetMouseButtonDown(key-KeyCode.Mouse0) : Input.GetKeyDown(key);

    private void Fly(ListClientAddon addon,HeroController hero,bool menuOpen)
    {
        if (!hero || !hero.isActiveAndEnabled || hero.cState.transitioning || hero.cState.dead)
        {
            foreach (var s in shots) if (s.Converted) s.Remove();
            shots.Clear();
            return;
        }
        Prefabs(hero);
        if (shots.Count == 0) return;
        var key = ListMod.GlobalSettings.SwapKey;
        bool swap = rules.Swap && !menuOpen && !hero.cState.isPaused && Time.timeScale>0 &&
            key != ListMod.GlobalSettings.ToggleKey && BindingDown(key) && !HkmpBridge.ChatOpen && key!=HkmpBridge.ChatKey;
        for (int i=shots.Count-1;i>=0;i--)
        {
            var shot = shots[i];
            bool needCenter = shot.Local && !shot.Impact && (swap || !shot.Flukes);
            if (!shot.Track(out var point,needCenter))
            {
                if (shot.Converted) shot.Remove();
                shots.RemoveAt(i);
                continue;
            }
            if (!needCenter) continue;
            bool impact = rules.Split && !shot.Flukes && PlayerHit(addon,shot.Last,ref point);
            shot.Last = point;
            if (!impact && !swap) continue;
            var change = new SpellChange { X=point.x,Y=point.y,Right=shot.Right,
                Upgraded=shot.Upgraded,Flukes=!shot.Flukes,Impact=impact };
            if (!ConvertShot(shot,change)) continue;
            addon.Send(ListClientPacketId.Fun,new IntegrationMessage { Spell=change });
            swap=false;
        }
    }

    private static bool PlayerHit(ListClientAddon addon,Vector2 from,ref Vector2 to)
    {
        if (!addon.State.TryGetPvpTeam(out var team)) return false;
        Vector2 delta = to-from;
        float distance = delta.magnitude;
        var ray = new Ray(from,delta);
        foreach (var player in addon.Api.ClientManager.Players)
        {
            if (!player.IsInLocalScene || !player.PlayerObject || !player.PlayerObject.activeInHierarchy) continue;
            if (team != Hkmp.Game.Team.None && player.Team == team) continue;
            var pos = player.PlayerObject.transform.position;
            var bounds = new UnityEngine.Bounds(new Vector3(pos.x,pos.y,0),new Vector3(1.5f,2.1f,2));
            if (!bounds.Contains(to) && (!bounds.IntersectRay(ray,out float t) || t > distance)) continue;
            to = bounds.ClosestPoint(to);
            return true;
        }
        return false;
    }

    internal void RemoteSpell(ListClientAddon addon,ushort id,SpellChange change)
    {
        if (!spells || !(change.Impact ? rules.Split : rules.Swap)) return;
        if (!addon.Api.ClientManager.TryGetPlayer(id,out var actor) || !actor.IsInLocalScene || !actor.PlayerObject) return;
        var target = new Vector2(change.X,change.Y);
        Shot match = null;
        float nearest = 16*16;
        foreach (var shot in shots)
        {
            if (shot.Local || shot.Owner != actor.PlayerObject || shot.Impact || shot.Flukes == change.Flukes ||
                shot.Right != change.Right || shot.Upgraded != change.Upgraded || !shot.Track(out var point,true)) continue;
            float d = (point-target).sqrMagnitude;
            if (d >= nearest) continue;
            nearest=d;
            match=shot;
        }
        if (match == null) return;
        if (!match.Converted)
        {
            var hit = match.Parts.Select(p=>p.GetComponent<DamageHero>()).FirstOrDefault(d=>d);
            match.Damage = hit ? hit.damageDealt : 0;
        }
        ConvertShot(match,change);
    }

    private bool ConvertShot(Shot shot,SpellChange change)
    {
        int index = shot.Upgraded ? 1 : 0;
        var prefab = change.Flukes ? larvae[index] : spirits[index];
        if (!prefab || !prefab.GetComponent<Rigidbody2D>()) return false;
        var at = new Vector3(change.X,change.Y,shot.Parts[0].transform.position.z);
        int count = change.Flukes ? (shot.Upgraded ? 16 : 9) : 1;
        converting = true;
        try
        {
            shot.Remove();
            shot.Converted = true;
            shot.Flukes = change.Flukes;
            shot.Last = at;
            shot.Impact = change.Impact;
            if (change.Impact) shot.Until = Time.time + 1.6f;
            for (int i=0;i<count;i++)
            {
                var obj = Object.Instantiate(prefab,at,Quaternion.identity);
                shot.Parts.Add(obj);
                obj.SetActive(true);
                var body = obj.GetComponent<Rigidbody2D>();
                int sign = shot.Right ? 1 : -1;
                if (change.Flukes)
                {
                    float angle = Mathf.Lerp(20,60,i/(count-1f))*Mathf.Deg2Rad;
                    body.velocity = new Vector2(sign*Mathf.Cos(angle),Mathf.Sin(angle))*(14+(i*7)%9);
                    if (change.Impact && obj.GetComponent<tk2dSprite>() is tk2dSprite sprite) sprite.color=Color.white;
                }
                else
                {
                    body.gravityScale=0;
                    body.velocity = new Vector2(45*sign,0);
                    float size = shot.Upgraded ? 1.8f : 1;
                    obj.transform.localScale=new Vector3(shot.Upgraded ? sign*size : size,size,1);
                    obj.GetComponent<tk2dSpriteAnimator>()?.PlayFromFrame(0);
                }
                if (!shot.Local)
                {
                    obj.layer = 22;
                    if (shot.Damage>0) obj.AddComponent<DamageHero>().damageDealt=shot.Damage;
                }
            }
            return true;
        }
        finally { converting=false; }
    }
}
