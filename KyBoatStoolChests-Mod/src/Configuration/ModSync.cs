// ModSync.cs - the network compatibility level and the server's say over the settings (KyNetwork).

using BepInEx.Configuration;
using KyBoatStoolChests.Bootstrap;
using KydlCore.Common;
using KydlCore.ServerSync;

namespace KyBoatStoolChests.Configuration;

/// <summary>
///     Network compatibility and the server's say over its settings, through KydlCore 1.2.0's KyNetwork (ServerSync
///     inside KydlCore). ClientOnly: a player without this mod joins a server that has it, because the stool chests
///     also work through the boat chest (D-022); when both sides have the mod their versions must be equal. A shared
///     setting is locked for players who are not server admins; the server's value is used.
/// </summary>
internal static class ModSync
{
    /// <summary>
    ///     The mod's ServerSync instance (made by KydlCore on first use, which is in ModSettings.Bind / Plugin.Awake).
    /// </summary>
    internal static readonly ConfigSync Sync = KyNetwork.Register(Plugin.ModGuid, Plugin.ModName, Plugin.ModVersion,
        KyNetworkLevel.ClientOnly);

    /// <summary>Starts the version check (the first use of this class does it). Called once in Plugin.Awake.</summary>
    internal static void Start()
    {
        ModLog.Verbose($"ModSync.Start: network check active for {Sync.Name} {Sync.CurrentVersion} (required on " +
                       $"every player: {Sync.ModRequired})");
    }
}
