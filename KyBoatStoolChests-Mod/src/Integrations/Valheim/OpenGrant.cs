// OpenGrant.cs - server side: lets a player open a boat chest after its new items reached every client.

using System.Collections;
using KydlCore.Common;
using UnityEngine;

namespace KyBoatStoolChests.Integrations.Valheim;

/// <summary>
///     Grants the opening after every client loaded the swapped items (containers reload once a second); a player who
///     opened the old items could save them back over the new view.
/// </summary>
internal static class OpenGrant
{
    private const float DelaySeconds = 1.2f;

    /// Waits, then answers the player's request to open the chest of this ship (when nobody else has it open).
    internal static IEnumerator After(long sender, ZDOID ship)
    {
        yield return new WaitForSeconds(DelaySeconds);
        ZDO zdo = ZDOMan.instance != null ? ZDOMan.instance.GetZDO(ship) : null;
        bool free = zdo != null && zdo.GetInt(ZDOVars.s_inUse) != 1;
        if (free)
        {
            ZRoutedRpc.instance.InvokeRoutedRPC(sender, ship, "RPC_OpenResponse", true);
        }

        ModLog.Verbose($"OpenGrant.After: sender {sender}, ship {ship}, granted {free}");
    }
}
