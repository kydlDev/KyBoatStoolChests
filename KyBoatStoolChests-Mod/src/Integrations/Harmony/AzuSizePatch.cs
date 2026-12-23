// AzuSizePatch.cs - Harmony postfix on AzuContainerSizes' live resize: a supported boat's chest keeps the new size.

using System;
using System.Reflection;
using HarmonyLib;
using KyBoatStoolChests.Integrations.Valheim;
using KydlCore.Common;

namespace KyBoatStoolChests.Integrations.Harmony;

/// <summary>
///     D-049 (user 2026-12-18: "locked me from resizing a chest"). AzuContainerSizes applies a changed setting by
///     resizing the inventories of the chests in the world; the game puts the boat chest's inventory height back to its
///     m_height whenever the boat's data changes, which on a floating boat is every frame. After AzuContainerSizes ran,
///     the boat chests of supported boats take the new size into their fields, so it stays. Only patched when
///     AzuContainerSizes is installed.
/// </summary>
[HarmonyPatch]
internal static class AzuSizePatch
{
    private const string TypeName = "AzuContainerSizes.ContainerFunctions";
    private const string MethodName = "UpdateContainerSize";

    [HarmonyPrepare]
    private static bool Prepare()
    {
        bool found = Target() != null;
        ModLog.Verbose($"AzuSizePatch.Prepare: AzuContainerSizes live resize found {found}");
        return found;
    }

    [HarmonyTargetMethod]
    private static MethodBase TargetMethod()
    {
        MethodBase target = Target();
        ModLog.Verbose($"AzuSizePatch.TargetMethod: returns {(target != null ? target.Name : "<none>")}");
        return target;
    }

    [HarmonyPostfix]
    private static void Postfix()
    {
        try
        {
            int kept = StoolChestSize.KeepLiveSize();
            // D-050: the stool chests and the server follow at once, not at the watcher's next look
            int boats = kept > 0 ? BoatSizeWatcher.Watch() : 0;
            ModLog.Verbose($"AzuSizePatch.Postfix: {kept} boat chests keep the new size, {boats} boats looked at");
        }
        catch (Exception e)
        {
            ModLog.Error($"AzuSizePatch.Postfix: the boat chests did not take the new size ({e.GetType().FullName}: " +
                         $"{e.Message})");
        }
    }

    private static MethodBase Target()
    {
        Type type = AccessTools.TypeByName(TypeName);
        MethodBase method = type != null ? AccessTools.Method(type, MethodName) : null;
        ModLog.Verbose($"AzuSizePatch.Target: type {type != null}, returns {(method != null ? method.Name : "none")}");
        return method;
    }
}
