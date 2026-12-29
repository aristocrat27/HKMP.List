// SPDX-FileCopyrightText: 2024 Korz
// SPDX-License-Identifier: MIT
//
// Warrior Dream and Mantis Lords encounter triggers adapted from TheHuntIsOn:
// https://github.com/dplochcoder/TheHuntIsOn/blob/cd95d21ff61629e540f0ea371bf3c85e8b580468/Modules/AutoTriggerBossModule.cs
// The bench states, selected boss names and gate component setup also follow these modules:
// https://github.com/dplochcoder/TheHuntIsOn/blob/cd95d21ff61629e540f0ea371bf3c85e8b580468/Modules/HealthModules/BenchModule.cs
// https://github.com/dplochcoder/TheHuntIsOn/blob/cd95d21ff61629e540f0ea371bf3c85e8b580468/Modules/BossModule.cs
// https://github.com/dplochcoder/TheHuntIsOn/blob/cd95d21ff61629e540f0ea371bf3c85e8b580468/Modules/IntangibleGatesModule.cs
// HKMP.List applies these rules per session and restores the encounter transitions on disable.
// See Credits in the root README.md for the original notice and license.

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
    private readonly List<Action> restore = new();

    internal void Sync(HuntRules next)
    {
        if (rules.Matches(next)) return;
        var previous = rules;
        rules = next;
        bool watched = previous.Bench || previous.AutoTriggerBoss;
        bool watch = rules.Bench || rules.AutoTriggerBoss;
        if (!watched && watch)
        {
            ModHooks.SceneChanged += Scene;
            On.HutongGames.PlayMaker.FsmState.OnEnter += Enter;
        }
        if (watched && !watch)
        {
            ModHooks.SceneChanged -= Scene;
            On.HutongGames.PlayMaker.FsmState.OnEnter -= Enter;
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
        if (!rules.IntangibleGates) RemovePass();
        Pump();
    }

    internal void Pump()
    {
        if (!rules.IntangibleGates) return;
        var hero = HeroController.instance;
        if (pass != null && (hero == null || pass.gameObject != hero.gameObject)) RemovePass();
        if (hero != null && pass == null) pass = hero.gameObject.AddComponent<GatePass>();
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
        // The nail or Nail Art already touched the switch. Skip only the separate hero proximity
        // check, leaving the attack type, activation and progression checks to the original FSM.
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

    private static void Death(On.HealthManager.orig_Die orig, HealthManager enemy, float? direction, AttackTypes attack, bool ignore)
    {
        if (enemy != null && !enemy.isDead && enemy.hp <= 0 &&
            IsBoss(enemy.name, HkmpBridge.Get(enemy,"unlockBossScene") is BossScene boss && boss != null))
        {
            enemy.hp = 1;
            return;
        }
        orig(enemy, direction, attack, ignore);
    }

    public void Dispose() => Sync(new HuntRules());
}
