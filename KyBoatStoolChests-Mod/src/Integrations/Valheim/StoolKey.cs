// StoolKey.cs - the player's own key for the stool chests: is it held, was it pressed on a seat, and how it reads.

using KyBoatStoolChests.Configuration;
using KyBoatStoolChests.Core;
using KydlCore.Common;

namespace KyBoatStoolChests.Integrations.Valheim;

/// <summary>
///     The key is KydlCore's <see cref="KyKey" /> ([Controls] Open Stool Chest Key, Shift+E by default): the shortcut's
///     own IsDown / IsPressed, only while the game takes input, and the game's own Use is held back while it is held
///     (KyKey.BlockingVanillaUse), so the player does not also sit down. The gamepad way is a <see cref="KyPadCombo" />
///     ([Controls] Open Stool Chest Pad, hold LT + LB and press X by default).
/// </summary>
internal static class StoolKey
{
    /// The key went down this frame while the keys held with it were down.
    internal static bool Pressed()
    {
        bool pressed = ModSettings.StoolChestKey.Pressed() || ModSettings.StoolChestPad.Down();
        if (RuleLog.IsOn())
        {
            ModLog.Every("StoolKey.Pressed", LogEvery.Normal, $"StoolKey.Pressed: returns {pressed}");
        }

        return pressed;
    }

    /// The key as the hover text shows it; with a controller the gamepad combo's glyphs.
    internal static string Label()
    {
        string label = ZInput.IsGamepadActive()
            ? ModSettings.StoolChestPad.Glyphs()
            : ModSettings.StoolChestKey.Label();
        if (RuleLog.IsOn())
        {
            ModLog.Every("StoolKey.Label", LogEvery.Normal, $"StoolKey.Label: returns {label}");
        }

        return label;
    }
}
