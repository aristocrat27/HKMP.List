/* SPDX-FileCopyrightText: 2024 Korz
 * SPDX-License-Identifier: MIT
 * Encounter triggers, bench states, boss names and gate setup adapted from TheHuntIsOn.
 * See Credits in README.md for the original notice and license.
 */

using System;
using System.Collections.Generic;
using HKMP.List.Shared;
using HutongGames.PlayMaker;
using Modding;
using UnityEngine;
using Object = UnityEngine.Object;
using LeverTest = On.HutongGames.PlayMaker.Actions.BoolTest;

namespace HKMP.List.Client.Hunt;

internal sealed class HuntRuntime : IDisposable
{
    private HuntRules rules = new();
    private Fsm bench;
    private PlayMakerFSM challenge;
    private bool triggered;
    private GatePass pass;
    private bool hitBoss;
    private readonly List<Action> restore = new();

    internal void Sync(HuntRules next)
    {
        if (rules.Matches(next)) return;
        var previous = rules;
        rules = next;
        bool watched = previous.Bench || previous.AutoTriggerBoss;
        bool watch = rules.Bench || rules.AutoTriggerBoss;
        if (!watched && watch) On.HutongGames.PlayMaker.FsmState.OnEnter += Enter;
        if (watched && !watch) On.HutongGames.PlayMaker.FsmState.OnEnter -= Enter;
        bool wasWatchingScene = watched || previous.TrackBossHits;
        bool watchScene = watch || rules.TrackBossHits;
        if (!wasWatchingScene && watchScene) ModHooks.SceneChanged += Scene;
        if (wasWatchingScene && !watchScene) ModHooks.SceneChanged -= Scene;
        if (!previous.TrackBossHits && rules.TrackBossHits)
        {
            On.HealthManager.TakeDamage += BossDamage;
            On.SpellFluke.DoDamage += FlukeDamage;
        }
        if (previous.TrackBossHits && !rules.TrackBossHits)
        {
            On.HealthManager.TakeDamage -= BossDamage;
            On.SpellFluke.DoDamage -= FlukeDamage;
            hitBoss = false;
        }
        if (!previous.Bench && rules.Bench)
        {
            On.HeroController.MaxHealth += HeroHeal;
            On.PlayerData.MaxHealth += Heal;
        }
        if (previous.Bench && !rules.Bench)
        {
            On.HeroController.MaxHealth -= HeroHeal;
            On.PlayerData.MaxHealth -= Heal;
            bench = null;
        }
        if (!previous.AutoTriggerBoss && rules.AutoTriggerBoss) On.PlayMakerFSM.SendEvent += TrackChallenge;
        if (previous.AutoTriggerBoss && !rules.AutoTriggerBoss)
        {
            On.PlayMakerFSM.SendEvent -= TrackChallenge;
            RestoreChallenges();
        }
        if (!previous.RetainBosses && rules.RetainBosses) On.HealthManager.Die += Death;
        if (previous.RetainBosses && !rules.RetainBosses) On.HealthManager.Die -= Death;
        if (!previous.LeversThroughWalls && rules.LeversThroughWalls) LeverTest.OnEnter += CheckLever;
        if (previous.LeversThroughWalls && !rules.LeversThroughWalls) LeverTest.OnEnter -= CheckLever;
        if (rules.IntangibleGates) Pump();
        else RemovePass();
    }

    internal void Pump()
    {
        if (!rules.IntangibleGates) return;
        var hero = HeroController.instance;
        if (!hero || hero.cState == null || hero.cState.dead)
        {
            hitBoss = false;
            RemovePass();
            return;
        }
        if (hitBoss) return;
        if (pass != null && pass.gameObject != hero.gameObject) RemovePass();
        if (pass == null) pass = hero.gameObject.AddComponent<GatePass>();
    }

    private static bool LocalAttack(GameObject source, AttackTypes type)
    {
        var hero = HeroController.instance;
        if (!source || !hero || hero.cState == null || hero.cState.dead || hero.cState.transitioning) return false;
        if (source.transform.IsChildOf(hero.transform)) return true;
        return (type is AttackTypes.Spell or AttackTypes.NailBeam) &&
            source.layer == (int)GlobalEnums.PhysLayers.HERO_ATTACK && !source.GetComponent<DamageHero>();
    }

    private void BossDamage(On.HealthManager.orig_TakeDamage orig, HealthManager enemy, HitInstance hit)
    {
        bool track = !hitBoss && enemy && !enemy.isDead && hit.DamageDealt > 0 &&
            (enemy.damageOverride || Mathf.RoundToInt(hit.DamageDealt*hit.Multiplier) > 0) &&
            LocalAttack(hit.Source,hit.AttackType) && IsBoss(enemy);
        int hp = track ? enemy.hp : 0;
        orig(enemy,hit);
        if (track) CheckHit(enemy,hp);
    }

    private void FlukeDamage(On.SpellFluke.orig_DoDamage orig, SpellFluke fluke, GameObject target, int depth, bool burst)
    {
        var enemy = !hitBoss && fluke && target && LocalAttack(fluke.gameObject,AttackTypes.Spell)
            ? target.GetComponent<HealthManager>() : null;
        bool track = enemy && !enemy.isDead && (!enemy.IsInvincible || target.tag == "Spell Vulnerable") && IsBoss(enemy);
        int hp = track ? enemy.hp : 0;
        orig(fluke,target,depth,burst);
        if (track) CheckHit(enemy,hp);
    }

    private void CheckHit(HealthManager enemy,int previousHp)
    {
        if (!rules.TrackBossHits || hitBoss || !enemy) return;
        bool retained = rules.RetainBosses && previousHp == 1 && enemy.hp == 1;
        if (!retained && enemy.hp >= previousHp) return;
        hitBoss = true;
        RemovePass();
    }

    private void RemovePass()
    {
        if (pass == null) return;
        pass.enabled = false;
        Object.Destroy(pass);
        pass = null;
    }

    private void Scene(string name)
    {
        hitBoss = false;
        bench = null;
        RestoreChallenges();
    }

    private void RestoreChallenges()
    {
        challenge = null;
        foreach (var reset in restore) reset();
        restore.Clear();
    }

    internal static bool BenchRest(bool resting, string state) =>
        state == "Start Rest" || resting && state != "Regain Control" && state != "Idle";

    internal static bool MantisPrompt(string scene, string owner, string fsm, string state) =>
        scene == "Fungus2_15_boss" && owner == "Challenge Prompt" && fsm == "Challenge Start" && state == "Turns?";

    internal static bool WarriorPrompt(string owner, string fsm, string state) =>
        owner == "Ghost Warrior NPC" && fsm == "Appear" && state == "Close";

    internal static bool LeverRangeCheck(string fsm,string state,string variable,string onFalse) =>
        variable == "In Range" && onFalse == "CANCEL" &&
        fsm is "Switch Control" or "toll switch" or "Call Lever" &&
        state is "Range" or "Check If Nail" or "Check Nail";

    private static void CheckLever(LeverTest.orig_OnEnter orig,HutongGames.PlayMaker.Actions.BoolTest test)
    {
        if (LeverRangeCheck(test.Fsm?.Name,test.State?.Name,test.boolVariable?.Name,test.isFalse?.Name))
        {
            test.Finish();
            return;
        }
        orig(test);
    }

    private void Enter(On.HutongGames.PlayMaker.FsmState.orig_OnEnter orig, FsmState state)
    {
        var fsm = state.Fsm;
        if (rules.Bench && fsm.Name == "Bench Control")
        {
            if (BenchRest(fsm == bench,state.Name)) bench = fsm;
            else if (fsm == bench) bench = null;
        }
        if (rules.AutoTriggerBoss && state.Name == "Turns?" && fsm.GameObject != null &&
            MantisPrompt(fsm.GameObject.scene.name,fsm.GameObject.name,fsm.Name,state.Name) &&
            fsm.GetState("Take Control") is FsmState target)
        {
            foreach (var link in state.Transitions)
            {
                if (link.ToFsmState == target || link.ToState == target.Name) continue;
                string previous = link.ToState;
                var destination = link.ToFsmState;
                restore.Add(() =>
                {
                    if (link.ToFsmState != target) return;
                    link.ToState = previous;
                    link.ToFsmState = destination;
                });
                link.ToState = target.Name;
                link.ToFsmState = target;
            }
        }
        if (!rules.AutoTriggerBoss || state.Name != "Close" || challenge != null || fsm.GameObject == null ||
            !WarriorPrompt(fsm.GameObject.name,fsm.Name,state.Name))
        {
            orig(state);
            return;
        }
        challenge = fsm.GameObject.LocateMyFSM("Conversation Control");
        triggered = false;
        try
        {
            orig(state);
            if (challenge != null && !triggered && challenge.isActiveAndEnabled) challenge.SendEvent("DREAMNAIL");
        }
        finally { challenge = null; }
    }

    private void TrackChallenge(On.PlayMakerFSM.orig_SendEvent orig, PlayMakerFSM target, string name)
    {
        if (name == "DREAMNAIL" && target == challenge) triggered = true;
        orig(target, name);
    }

    private bool Resting
    {
        get
        {
            if (bench == null) return false;
            var hero = HeroController.instance;
            if (!bench.Active || !bench.Owner.isActiveAndEnabled || hero == null || hero.cState == null ||
                hero.cState.dead || hero.cState.hazardDeath) bench = null;
            return bench != null;
        }
    }
    private void HeroHeal(On.HeroController.orig_MaxHealth orig, HeroController hero)
    {
        if (!Resting) orig(hero);
    }
    private void Heal(On.PlayerData.orig_MaxHealth orig, PlayerData data)
    {
        if (!Resting) orig(data);
    }

    private static readonly HashSet<string> BossNames = new(StringComparer.Ordinal)
    {
        "Mega Moss Charger", "Giant Fly", "False Knight New", "Mage Knight", "Mage Lord", "Mage Lord Phase2",
        "Mantis Lord S1", "Mantis Lord S2", "Hornet Boss", "Hornet Boss 2", "Dung Defender", "Broken Vessel",
        "Infected Knight", "Nosk", "Mimic Spider", "Hive Knight", "Traitor Lord", "Hollow Knight Boss",
        "Radiance", "Absolute Radiance", "Grimm Boss", "Nightmare Grimm Boss", "Mega Jellyfish", "Fluke Mother",
        "Watcher Knight", "Black Knight", "Mega Fat Bee", "Mega Zombie Beam Miner", "Grey Prince", "Mawlek Body"
    };

    internal static bool IsBoss(string name, bool hasBossScene)
    {
        if (hasBossScene) return true;
        if (string.IsNullOrEmpty(name)) return false;
        const string suffix = "(Clone)";
        if (name.EndsWith(suffix,StringComparison.Ordinal))
            name = name.Substring(0,name.Length-suffix.Length).TrimEnd();
        return BossNames.Contains(name) ||
            name != "Ghost Warrior NPC" && name.StartsWith("Ghost Warrior ",StringComparison.Ordinal);
    }

    private static bool IsBoss(HealthManager enemy) =>
        IsBoss(enemy.name, HkmpBridge.Get(enemy,"unlockBossScene") is BossScene boss && boss != null);

    private static void Death(On.HealthManager.orig_Die orig, HealthManager enemy, float? direction, AttackTypes attack, bool ignore)
    {
        if (enemy != null && !enemy.isDead && enemy.hp <= 0 && IsBoss(enemy))
        {
            enemy.hp = 1;
            return;
        }
        orig(enemy, direction, attack, ignore);
    }

    public void Dispose() => Sync(new HuntRules());
}
