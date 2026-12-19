// RevisionRule.cs - pure rule: how far the server's write to a ship puts its data revision ahead (D-042).

using BoatStoolChests.Core;

namespace BoatStoolChests.Features.StoolChests.Domain;

/// <summary>
///     D-042 (2026-12-18, items lost on a dedicated server). The game keeps a ZDO's data with the higher data revision
///     and replaces ALL of its values with it, whoever owns the ZDO. A player's game that owns a floating boat raises
///     the revision every frame (it writes the boat's velocity), so a server write of a stool chest could carry a lower
///     revision than the player's copy: the player's game dropped it and sent its own copy back, with the old chest.
///     The server now puts its revision <see cref="Lead" /> ahead after each write, far beyond what a player's game can
///     reach before it gets the server's data (about 120 a second for a few seconds).
/// </summary>
internal static class RevisionRule
{
    /// How far a server write moves the data revision ahead: minutes of a player's own writes.
    internal const uint Lead = 50000;

    /// The revision the server's write should carry; stays at <paramref name="current" />
    /// near the top of the range (no wrap to a small number, which would make every player's copy win).
    internal static uint Ahead(uint current)
    {
        uint ahead = current > uint.MaxValue - Lead ? current : current + Lead;
        if (RuleLog.IsOn())
        {
            RuleLog.Verbose($"RevisionRule.Ahead({current}): returns {ahead}");
        }

        return ahead;
    }
}
