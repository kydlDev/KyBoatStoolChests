// WorldSavePatch.cs - Harmony prefix on the game's world save: the boats are stamped before they are copied.

using HarmonyLib;
using KyBoatStoolChests.Integrations.Valheim;
using KydlCore.Common;

namespace KyBoatStoolChests.Integrations.Harmony;

/// <summary>
///     D-032: ZDOMan.PrepareSave copies the world on the main thread; the journal snapshot belongs to it.
/// </summary>
[HarmonyPatch(typeof(ZDOMan), nameof(ZDOMan.PrepareSave))]
internal static class WorldSavePatch
{
    [HarmonyPrefix]
    private static void Prefix()
    {
        if (ZNet.instance != null && ZNet.instance.IsServer())
        {
            StoolWindowServer.SettleForWorldSave(); // D-043: saves of stool windows go into the boats first
        }

        BoatHistory.OnWorldSave();
        ModLog.Verbose(
            $"WorldSavePatch.Prefix: world save prepared, server {ZNet.instance != null && ZNet.instance.IsServer()}");
    }
}
