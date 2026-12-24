// ChairWindowPatch.cs - Harmony patches on Chair: Shift+E on a stool or the mast of a boat opens the chest window.
// kydl:read-only-observer - the patch only compares the player who pressed Shift+E; it never drives a creature.

using System.Collections.Generic;
using HarmonyLib;
using KyBoatStoolChests.Core;
using KyBoatStoolChests.Integrations.Valheim;
using KydlCore.Common;

namespace KyBoatStoolChests.Integrations.Harmony;

/// <summary>
///     D-027. Shift+E (the game's alternative interact) on a seat of a boat with stool chests asks the server for the
///     chest window instead of sitting down; plain E still sits. Every other chair is left alone.
/// </summary>
[HarmonyPatch(typeof(Chair), nameof(Chair.Interact))]
internal static class ChairInteractPatch
{
    [HarmonyPrefix]
    private static bool Prefix(Chair __instance, Humanoid human, bool hold, bool alt, ref bool __result)
    {
        bool run = true;
        bool local = human != null && human == Player.m_localPlayer;
        // the keyboard key needs no check here: KyKey holds back the game's Use while it is held (StoolKeyWatcher opens
        // the chest), so the player does not sit down
        if (local && alt && ZInput.IsGamepadActive() && StoolWindowClient.TryStart(__instance, hold))
        {
            __result = true;
            run = false;
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ChairInteractPatch.Prefix", LogEvery.Often,
                $"ChairInteractPatch.Prefix: alt {alt}, hold {hold}, returns run={run}");
        }

        return run;
    }
}

/// <summary>The hover text of such a seat names the Shift+E chest.</summary>
[HarmonyPatch(typeof(Chair), nameof(Chair.GetHoverText))]
internal static class ChairHoverPatch
{
    // the stool order of a boat does not change: looked up once per stool, the hover text asks every frame
    private static readonly Dictionary<int, int> Numbers = new();

    [HarmonyPostfix]
    private static void Postfix(Chair __instance, ref string __result)
    {
        // from afar the game shows "too far"; the key works only in reach, so the line shows only there
        if (StoolKeyWatcher.IsInReach(__instance, Player.m_localPlayer) &&
            StoolWindowClient.IsBoatSeat(__instance, out bool mast))
        {
            string what = mast
                ? Loc.T("kyboatstoolchests_hover_boat")
                : Loc.T("kyboatstoolchests_window_stool", StoolNumber(__instance).ToString());
            __result += $"\n[<color=yellow><b>{StoolKey.Label()}</b></color>] {what}";
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ChairHoverPatch.Postfix", LogEvery.Normal,
                $"ChairHoverPatch.Postfix: returns {__result.Length} characters");
        }
    }

    /// The number of the stool on its boat (1, 2, 3 ...), the same number as its chest slot.
    private static int StoolNumber(Chair chair)
    {
        int id = chair.GetInstanceID();
        if (!Numbers.TryGetValue(id, out int number))
        {
            number = StoolWindowClient.SeatView(chair, out _, out int view) ? view : 0;
            Numbers[id] = number;
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ChairHoverPatch.StoolNumber", LogEvery.Normal,
                $"ChairHoverPatch.StoolNumber: returns {number}");
        }

        return number;
    }
}
