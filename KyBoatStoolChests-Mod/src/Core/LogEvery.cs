// LogEvery.cs - how often a repeated debug line (ModLog.Every) may be written, in seconds.

namespace KyBoatStoolChests.Core;

/// <summary>Repeat intervals for ModLog.Every, in seconds: one name per pace instead of a bare number.</summary>
internal static class LogEvery
{
    /// A line of code that runs on every save or write of a chest.
    internal const double Often = 2d;

    /// A line of code that runs every frame or on every hover.
    internal const double Normal = 5d;

    /// A periodic status line.
    internal const double Slow = 10d;

    /// A status line that rarely changes.
    internal const double Rare = 30d;
}
