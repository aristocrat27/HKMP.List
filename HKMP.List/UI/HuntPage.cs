using System;

namespace HKMP.List.UI;

public sealed partial class ListUiController
{
    private void HuntPage()
    {
        if (!ProfileReady()) return;
        var rules = Draft.Rules.Hunt;
        Caption(Online ? T("Rules for all players") :
            T("Next host profile"), true);
        void Toggle(string title, string detail, bool value, Action change)
        {
            Switch(title,value,CanEdit && _pendingProfile == null ? () => Edit(change) : null,detail);
        }
        SettingsGroup(() =>
        {
            Toggle(T("Bench"), T("Resting saves the game without healing."),
                rules.Bench, () => rules.Bench = !rules.Bench);
            Toggle(T("Auto trigger boss"),
                T("Start Warrior Dream and Mantis Lords encounters on approach."),
                rules.AutoTriggerBoss, () => rules.AutoTriggerBoss = !rules.AutoTriggerBoss);
            Toggle(T("Intangible gates"),
                T("Walk through battle gates. Gates remain visible."),
                rules.IntangibleGates, () => rules.IntangibleGates = !rules.IntangibleGates);
            Toggle(T("Levers through walls"),
                T("Hit levers and switches through obstacles if your nail or Nail Art reaches them."),
                rules.LeversThroughWalls, () => rules.LeversThroughWalls = !rules.LeversThroughWalls);
            Toggle(T("Retain bosses"),
                T("Bosses keep 1 HP on lethal hits. Enable intangible gates to leave the arena."),
                rules.RetainBosses, () => rules.RetainBosses = !rules.RetainBosses);
        });
        SaveBar();
        Proposals();
    }
}
