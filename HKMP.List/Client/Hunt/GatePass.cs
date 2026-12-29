// SPDX-FileCopyrightText: 2024 Korz
// SPDX-License-Identifier: MIT
//
// Gate identification and collision handling adapted from TheHuntIsOn:
// https://github.com/dplochcoder/TheHuntIsOn/blob/cd95d21ff61629e540f0ea371bf3c85e8b580468/Components/IgnoreGates.cs
// HKMP.List tracks the collider pairs it changes and restores them when the rule is disabled.
// See Credits in the root README.md for the original notice and license.

using System.Collections.Generic;
using UnityEngine;

namespace HKMP.List.Client.Hunt;

internal sealed class GatePass : MonoBehaviour
{
    private readonly HashSet<(Collider2D hero, Collider2D gate)> ignored = new();

    internal static bool Matches(string tag, string name, string parent, string scene) =>
        tag == "Battle Gate" || name.Contains("Dream Gate") ||
        name == "Wall Saver" || name == "Enemy Saver" || name == "Floor Saver" ||
        parent == "Hornet Saver" || parent == "infected_door" ||
        name == "Colliders" && (scene == "Deepnest_East_Hornet" && parent == "Battle Scene" ||
                                scene == "Fungus2_15" && parent == "mantis_cage_down");

    private void OnCollisionEnter2D(Collision2D collision) => TryPass(collision);
    private void OnCollisionStay2D(Collision2D collision) => TryPass(collision);

    private void TryPass(Collision2D collision)
    {
        if (!isActiveAndEnabled || collision == null) return;
        var wall = collision.collider;
        var hero = collision.otherCollider;
        if (wall == null || hero == null || !hero.enabled || !wall.enabled ||
            hero.isTrigger || wall.isTrigger || hero.gameObject != gameObject) return;
        var gate = wall.gameObject;
        if (!Matches(gate.tag, gate.name, gate.transform.parent?.name, gate.scene.name) ||
            Physics2D.GetIgnoreCollision(hero,wall)) return;
        ignored.RemoveWhere(p => p.gate == null || p.hero == null);
        Physics2D.IgnoreCollision(hero,wall);
        ignored.Add((hero,wall));
    }

    private void OnDisable()
    {
        foreach (var pair in ignored)
            if (pair.hero != null && pair.gate != null) Physics2D.IgnoreCollision(pair.hero,pair.gate,false);
        ignored.Clear();
    }
}
