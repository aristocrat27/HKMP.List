using System;
using GlobalEnums;
using UnityEngine;

namespace HKMP.List.Client;

internal sealed partial class FunRuntime
{
    private readonly RaycastHit2D[] footHits = new RaycastHit2D[32];
    private readonly Collider2D[] summonHits = new Collider2D[32];
    private const float MaxPogoSpeed = 90f;
    private float nextPogoTime, pogoTargetY, pogoUntil, repeatSpeed;
    private Rigidbody2D pendingPogo;

    private void ResetPogo()
    {
        nextPogoTime = 0;
        pendingPogo = null;
    }

    private static bool MovementBlocked(HeroControllerStates state) =>
        state.dead || state.hazardDeath || state.transitioning || state.isPaused || state.recoiling;

    private bool ReadyForPogo(HeroController hero) =>
        rules.AnyPogo && !used && !hero.cState.onGround && Time.unscaledTime >= nextPogoTime;

    private void SlashHit(Collider2D surface,GameObject slash)
    {
        if (!swing || slash != swing.gameObject) return;
        var hero = HeroController.instance;
        if (!hero || !surface || hero.controlReqlinquished) return;
        var state = hero.cState;
        if (MovementBlocked(state) || state.dashing || state.superDashing || state.spellQuake) return;
        if (rules.Parry && TryParrySpell(hero,surface)) return;
        if (!ReadyForPogo(hero) || swing != hero.downSlash) return;
        var body = BodyOf(hero);
        if (body && (state.downAttacking || body.velocity.y < -.5f)) TryPogo(hero,body,surface);
    }

    private bool PogoUnderfoot(HeroController hero,Rigidbody2D body)
    {
        var hitbox = hero.GetComponent<Collider2D>();
        if (!hitbox) hitbox = hero.GetComponentInChildren<Collider2D>();
        if (!hitbox) return false;
        var bounds = hitbox.bounds;
        // The November build used a wider, deeper overlap for moving companions.
        // Keep the short floor cast separate so enabling flies doesn't extend ground reach.
        var probe = new Vector2(Mathf.Max(.4f,bounds.size.x*1.5f),Mathf.Max(.7f,bounds.size.y*.9f));
        var center = new Vector2(bounds.center.x,bounds.min.y-probe.y*.35f);
        int nearby = Physics2D.OverlapBoxNonAlloc(center,probe,0,summonHits);
        for (int i=0; i<nearby; i++)
            if (TryPogo(hero,body,summonHits[i],true)) return true;
        if (!rules.Pogo) return false;
        var size = new Vector2(Mathf.Max(.08f,bounds.size.x*.85f),Mathf.Max(.08f,bounds.size.y*.16f));
        var origin = new Vector2(bounds.center.x,bounds.min.y+size.y*.5f+.015f);
        int count = Physics2D.BoxCastNonAlloc(origin,size,0,Vector2.down,footHits,
            Mathf.Max(.12f,bounds.extents.y*.12f));
        for (int i=0; i<count; i++)
            if (TryPogo(hero,body,footHits[i].collider)) return true;
        return false;
    }

    internal static bool WombFlyName(string name)
    {
        if (name.IndexOf('_') >= 0 || name.IndexOf('-') >= 0)
            name = name.Replace('_',' ').Replace('-',' ');
        return name.IndexOf("Glowing Womb",StringComparison.OrdinalIgnoreCase) >= 0 ||
            name.IndexOf("Infected Child",StringComparison.OrdinalIgnoreCase) >= 0 ||
            name.IndexOf("Womb Fluke",StringComparison.OrdinalIgnoreCase) >= 0 ||
            name.IndexOf("Womb Fly",StringComparison.OrdinalIgnoreCase) >= 0 ||
            name.IndexOf("Infected Fly",StringComparison.OrdinalIgnoreCase) >= 0 ||
            name.StartsWith("Knight Hatchling",StringComparison.OrdinalIgnoreCase) ||
            name.StartsWith("Hatchling",StringComparison.OrdinalIgnoreCase);
    }

    internal static float PogoSpeed(float gravity,float height)
    {
        if (height <= 0) return 0;
        gravity = Math.Abs(gravity);
        if (gravity < .1f || float.IsNaN(gravity) || float.IsInfinity(gravity)) gravity = 40f;
        return Mathf.Clamp(Mathf.Sqrt(2f*gravity*height),4f,MaxPogoSpeed);
    }

    private bool TryPogo(HeroController hero,Rigidbody2D body,Collider2D surface,bool summonsOnly=false)
    {
        if (!surface || surface.attachedRigidbody == body) return false;
        var companion = IdentifyCompanion(surface,hero.transform);
        if (companion == Companion.Sensor || !rules.CanPogo(companion == Companion.Fly)) return false;
        if (companion == Companion.None && (summonsOnly || surface.transform.IsChildOf(hero.transform))) return false;
        if (companion == Companion.None && surface.isTrigger && (PhysLayers)surface.gameObject.layer is not
            (PhysLayers.TERRAIN or PhysLayers.SOFT_TERRAIN or PhysLayers.BOUNCER or
             PhysLayers.ENEMIES or PhysLayers.ENEMY_ATTACK or PhysLayers.DAMAGE_ALL) &&
            !surface.GetComponent<DamageHero>()) return false;

        used = true;
        pull = default;
        nextPogoTime = Time.unscaledTime+.22f;
        LaunchPogo(hero,body);
        return true;
    }

    private void LaunchPogo(HeroController hero,Rigidbody2D body)
    {
        hero.Bounce();
        int height = rules.PogoUnits;
        // The original 3–30 range uses the game's bounce timer and a second fixed-step impulse.
        // Higher launches need to outlive that timer to reach the requested altitude.
        bool high = height > 30;
        if (high) hero.cState.bouncing = false;
        pogoTargetY = body.position.y + height;
        pogoUntil = Time.time + height/MaxPogoSpeed + .5f;
        pendingPogo = body;
        float speed = PogoSpeed(Physics2D.gravity.y*body.gravityScale,height);
        repeatSpeed = high ? 0 : Math.Min(70f,speed);
        body.velocity = new Vector2(body.velocity.x,high ? speed : repeatSpeed);
        body.WakeUp();
    }

    private void ContinuePogo(HeroControllerStates state,Rigidbody2D body)
    {
        if (pendingPogo != body || !body.simulated || Time.time >= pogoUntil || body.velocity.y <= 0 ||
            state.onGround || state.shroomBouncing || state.doubleJumping || state.wallJumping || state.casting || pull.Active)
        {
            pendingPogo = null;
            return;
        }
        if (repeatSpeed > 0)
        {
            body.velocity = new Vector2(body.velocity.x,repeatSpeed);
            pendingPogo = null;
            return;
        }
        // A hit can also trigger a vanilla bounce later in the same physics step.
        state.bouncing = false;
        if (ApplyPogoImpulse(body) < MaxPogoSpeed) pendingPogo = null;
    }

    // Maintain a bounded launch speed only until gravity alone can carry the hero to the target.
    private float ApplyPogoImpulse(Rigidbody2D body)
    {
        float speed = PogoSpeed(Physics2D.gravity.y*body.gravityScale,pogoTargetY-body.position.y);
        body.velocity = new Vector2(body.velocity.x,speed);
        return speed;
    }
}
