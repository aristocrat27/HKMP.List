using System;
using GlobalEnums;
using HutongGames.PlayMaker.Actions;
using UnityEngine;

namespace HKMP.List.Client;

internal sealed partial class FunRuntime
{
    private bool parried;

    private bool CanParry(HeroController hero) =>
        rules.Parry && !parried && hero.cState.attacking && swing && swing.isActiveAndEnabled &&
        blade && blade.enabled && PlayerData.instance.GetBool("equippedCharm_15");

    private static bool SpellEffect(string name) =>
        name.StartsWith("Scr Heads",StringComparison.Ordinal) ||
        name.StartsWith("Q Slam",StringComparison.Ordinal) ||
        name.StartsWith("Q Mega",StringComparison.Ordinal) ||
        name.StartsWith("Q Pillar",StringComparison.Ordinal) ||
        name.StartsWith("Q1 Pillar",StringComparison.Ordinal);

    private bool IsSpell(GameObject source)
    {
        var damage = source.GetComponent<DamageHero>();
        if (!damage || !damage.isActiveAndEnabled || damage.damageDealt <= 0) return false;
        if ((PhysLayers)source.layer is PhysLayers.TERRAIN or PhysLayers.SOFT_TERRAIN or PhysLayers.BOUNCER)
            return false;

        // HKMP spirits and flukes can travel independently of the casting player.
        fireballType ??= typeof(Hkmp.Game.Team).Assembly.GetType("Hkmp.Animation.Effects.Fireball");
        if ((fireballType != null && source.GetComponent(fireballType)) || source.GetComponent<SpellFluke>())
            return true;
        foreach (var shot in shots)
            if (!shot.Local && shot.Converted && shot.Parts.Contains(source)) return true;

        // Dive and scream damage is attached to a child hitbox of the spell effect.
        var current = source.transform;
        for (int i=0; current && i<4; i++,current=current.parent)
            if (SpellEffect(current.name)) return true;
        return false;
    }

    private bool TryParrySpell(HeroController hero,Collider2D hit)
    {
        if (!hit || !CanParry(hero) || !IsSpell(hit.gameObject)) return false;
        parried = true;
        hero.NailParry();
        PlayParryEffect(hit);
        return true;
    }

    private void PlayParryEffect(Collider2D hit)
    {
        var template = ListMod.Instance?.ParryTemplate;
        if (!template) return;

        // Use HKMP's Sly clash template on a disposable object. Spells may be pooled or
        // destroyed on impact, and the clash must finish independently of their lifetime.
        var point = blade.ClosestPoint(hit.bounds.center);
        var clash = new GameObject("List Spell Parry") { layer = hit.gameObject.layer };
        clash.transform.position = new Vector3(point.x,point.y,blade.transform.position.z);
        UnityEngine.Object.Destroy(clash,1f);
        var effect = clash.AddComponent<PlayMakerFSM>();
        effect.SetFsmTemplate(template);
        effect.Fsm.Start();
        var detecting = effect.Fsm.GetState("Detecting");
        if (detecting == null || effect.Fsm.GetState("Blocked Hit") == null) return;
        foreach (var action in detecting.Actions)
        {
            if (action is not Trigger2dEventLayer trigger) continue;
            // Provide the same attacking slash that Trigger2dEventLayer stores on contact.
            trigger.storeCollider.Value = blade.gameObject;
            effect.SetState("Blocked Hit");
            return;
        }
    }
}
