using System;
using GlobalEnums;
using UnityEngine;

namespace HKMP.List.Client;

internal sealed partial class FunRuntime
{
    private NailSlash swing;
    private Collider2D blade;
    private HeroController bodyOwner;
    private Rigidbody2D heroBody;
    private bool used;
    private NailPull pull;
    private readonly Collider2D[] contacts = new Collider2D[48];

    private Rigidbody2D BodyOf(HeroController hero)
    {
        if (hero != bodyOwner || !heroBody)
        {
            bodyOwner = hero;
            heroBody = hero.GetComponent<Rigidbody2D>();
        }
        return heroBody;
    }

    internal struct NailPull
    {
        private readonly Vector2 direction, target;
        private float remaining;
        internal readonly bool Summoned;

        internal NailPull(Vector2 direction,Vector2 target,bool summoned)
        {
            // A downward strike keeps horizontal control even when a summon is off-centre.
            this.direction = direction.y < 0 && -direction.y >= Math.Abs(direction.x)
                ? Vector2.down : direction;
            this.target = target;
            Summoned = summoned;
            remaining = .14f;
        }

        internal bool Active => remaining > 0;

        internal Vector2 Step(Vector2 position,Vector2 velocity,float dt,float lift)
        {
            if (!Active) return velocity;
            float gap = Vector2.Dot(target-position,direction);
            float along = Vector2.Dot(velocity,direction);
            if (gap <= .08f || remaining <= dt)
            {
                remaining = 0;
                velocity -= direction*Math.Max(0,along+5f);
                if (direction.y < 0 || Math.Abs(direction.x) > .7f) velocity.y = Math.Max(velocity.y,lift);
                return velocity;
            }
            remaining -= dt;
            float speed = Math.Min(22f,gap/dt);
            return velocity + direction*Math.Max(0,speed-along);
        }
    }

    internal static bool InStrikeDirection(Vector2 offset,bool down,bool up)
    {
        float horizontal = Math.Abs(offset.x);
        if (down) return offset.y < 0 && -offset.y >= horizontal;
        if (up) return offset.y > 0 && offset.y >= horizontal;
        return horizontal > 0 && horizontal >= Math.Abs(offset.y);
    }

    private void StartSwing(On.NailSlash.orig_StartSlash orig,NailSlash slash)
    {
        orig(slash);
        var hero = HeroController.instance;
        if (!hero || !slash.transform.IsChildOf(hero.transform)) return;
        swing = slash;
        blade = slash.GetComponent<PolygonCollider2D>();
        if (!blade) blade = slash.GetComponent<Collider2D>();
        used = false;
        parried = false;
        pull = default;
    }

    private void Damage(On.HeroController.orig_TakeDamage orig,HeroController hero,GameObject source,
        CollisionSide side,int amount,int hazard)
    {
        // Damage can arrive before SlashHit. Require a real nail contact in either order.
        if (amount > 0 && source && !parried && blade && blade.enabled)
        {
            var hit = source.GetComponent<Collider2D>();
            if (hit && blade.IsTouching(hit) && TryParrySpell(hero,hit)) return;
        }
        orig(hero,source,side,amount,hazard);
    }

    internal static bool SummonName(string name) =>
        name.StartsWith("Grimmchild",StringComparison.OrdinalIgnoreCase) ||
        name.StartsWith("Weaverling",StringComparison.OrdinalIgnoreCase) ||
        name.StartsWith("Weaver Song",StringComparison.OrdinalIgnoreCase) ||
        name.StartsWith("Weaversong",StringComparison.OrdinalIgnoreCase) ||
        name.StartsWith("Dreamshield",StringComparison.OrdinalIgnoreCase) ||
        name.StartsWith("Dream Shield",StringComparison.OrdinalIgnoreCase);

    private enum Companion { None, Fly, Other, Sensor }

    private static Companion IdentifyCompanion(Collider2D hit,Transform hero)
    {
        for (var t=hit.transform; t && t != hero; t=t.parent)
        {
            var hatchling = t.GetComponent<KnightHatchling>();
            if (hatchling)
            {
                // Its enemy and ground sensors are much larger than the actual fly.
                if (hit != hatchling.terrainCollider &&
                    (hatchling.enemyRange && hatchling.enemyRange.transform == hit.transform ||
                     hatchling.groundRange && hatchling.groundRange.transform == hit.transform))
                    return Companion.Sensor;
                return Companion.Fly;
            }
            string name = t.name;
            if (WombFlyName(name)) return Companion.Fly;
            if (SummonName(name)) return Companion.Other;
        }
        return Companion.None;
    }

    private void Contact(HeroController hero, Rigidbody2D body)
    {
        int count = blade.OverlapCollider(new ContactFilter2D().NoFilter(),contacts);
        if (count == 0) return;
        bool down = swing == hero.downSlash, up = swing == hero.upSlash;
        Vector2 target = default;
        float nearest = float.PositiveInfinity;
        bool summoned = false;
        bool pogo = down && ReadyForPogo(hero);
        bool pulling = rules.PullTerrain || rules.PullSummons;
        var hitbox = pulling ? hero.GetComponent<Collider2D>() : null;
        Vector2 origin = hitbox ? (Vector2)hitbox.bounds.center : pulling ? body.position : default;
        for (int i=0;i<count;i++)
        {
            var other = contacts[i];
            contacts[i] = null;
            if (!other || other.attachedRigidbody == body) continue;
            if (rules.Parry && TryParrySpell(hero,other)) continue;
            if (pogo && TryPogo(hero,body,other)) return;
            if (!pulling) continue;
            bool terrain = rules.PullTerrain && other.gameObject.layer is 8 or 25 or 24 &&
                (!other.isTrigger || other.gameObject.layer == 8 && other.GetComponent<DamageHero>());
            bool companion = rules.PullSummons && IdentifyCompanion(other,hero.transform) is Companion.Fly or Companion.Other;
            if (!terrain && !companion) continue;
            var offset = other.ClosestPoint(origin)-origin;
            if (companion && offset.sqrMagnitude < .01f) offset = (Vector2)other.bounds.center-origin;
            if (!InStrikeDirection(offset,down,up)) continue;
            float distance = offset.sqrMagnitude;
            if (distance < .01f || distance >= nearest) continue;
            nearest = distance;
            target = offset;
            summoned = companion;
        }
        if (nearest < float.PositiveInfinity)
        {
            Vector2 direction = target.normalized;
            Vector2 size = hitbox ? (Vector2)hitbox.bounds.extents : Vector2.zero;
            float clearance = Math.Abs(direction.x)*size.x + Math.Abs(direction.y)*size.y;
            pull = new NailPull(direction,body.position+target-direction*clearance,summoned);
            used = true;
        }
    }

    private void Physics(On.HeroController.orig_FixedUpdate orig,HeroController hero)
    {
        if (hero != HeroController.instance) { orig(hero); return; }
        orig(hero);
        var state = hero.cState;
        bool blocked = MovementBlocked(state);
        if (blocked || state.dashing || state.superDashing || hero.controlReqlinquished || state.spellQuake)
        {
            pull = default;
            pendingPogo = null;
            used = true;
            if (blocked || !state.spellQuake || !rules.Dive45) return;
        }
        bool underfoot = state.downAttacking && ReadyForPogo(hero);
        bool contact = !used && state.attacking && swing &&
            (rules.Parry && !parried || rules.PullTerrain || rules.PullSummons || swing == hero.downSlash && ReadyForPogo(hero)) &&
            swing.isActiveAndEnabled && blade && blade.enabled;
        if (!state.spellQuake && !pendingPogo && !pull.Active && !underfoot && !contact) return;
        var body = BodyOf(hero);
        if (!body) return;
        if (state.spellQuake)
        {
            float vertical = body.velocity.y;
            if (vertical < -8 && !state.onGround)
                body.velocity = new Vector2(state.facingRight ? -vertical : vertical,vertical);
            return;
        }
        if (pendingPogo) ContinuePogo(state,body);
        if (underfoot && PogoUnderfoot(hero,body)) return;
        if (contact) Contact(hero,body);
        if (!pull.Active) return;
        float lift = hero.BOUNCE_VELOCITY;
        var result = pull.Step(body.position,body.velocity,Time.fixedDeltaTime,lift);
        body.velocity = result;
        if (!pull.Active && !state.onGround && result.y > 0 && result.y <= lift) hero.Bounce();
    }
}
