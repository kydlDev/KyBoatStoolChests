// StoolKey.cs - the player's own key for the stool chests: is it held, was it pressed on a seat, and how it reads.

using BoatStoolChests.Configuration;
using BoatStoolChests.Core;
using KydlCore.Common;

namespace BoatStoolChests.Integrations.Valheim;

/// <summary>
///     The key is KydlCore's <see cref="KyKey" /> ([Controls] Open Stool Chest Key, Shift+E by default): the shortcut's
///     own IsDown / IsPressed, only while the game takes input, and the game's own Use is held back while it is held
///     (KyKey.BlockingVanillaUse), so the player does not also sit down. The game's own "alternative" key is not used
///     for the keyboard: it may be bound to anything, so the hover text could name a key that does nothing.
/// </summary>
internal static class StoolKey
{
    /// The game's own key names for the gamepad (the game translates them).
    private static readonly string GamepadKeys = "$KEY_AltPlace + $KEY_Use";

    /// The key went down this frame while the keys held with it were down.
    internal static bool Pressed()
    {
        bool pressed = ModSettings.StoolChestKey.Pressed();
        ModLog.Every("StoolKey.Pressed", LogEvery.Normal, $"StoolKey.Pressed: returns {pressed}");
        return pressed;
    }

    /// The key as the hover text shows it; a controller keeps the game's alternative interact.
    internal static string Label()
    {
        string label = ZInput.IsGamepadActive()
            ? Localization.instance.Localize(GamepadKeys)
            : ModSettings.StoolChestKey.Label();
        ModLog.Every("StoolKey.Label", LogEvery.Normal, $"StoolKey.Label: returns {label}");
        return label;
    }
}
