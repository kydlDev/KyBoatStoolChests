// WindowNotices.cs - the title of a stool window and what the player is told about it.

using KydlCore.Common;

namespace KyBoatStoolChests.Integrations.Valheim;

/// <summary>The title of a stool window and the notices about it, in the language of the player's game.</summary>
internal static class WindowNotices
{
    /// Expected outcome: the title of the window: the whole boat, or the chest of one stool.
    internal static string Title(bool wholeBoat, int slot)
    {
        string title = wholeBoat
            ? Loc.T("kyboatstoolchests_window_boat")
            : Loc.T("kyboatstoolchests_window_stool", slot.ToString());
        ModLog.Verbose($"WindowNotices.Title: whole boat {wholeBoat}, slot {slot}, returns {title}");
        return title;
    }

    /// Tells the player why the server did not open the window. Expected outcome: the text shown.
    internal static string Refused(string reason)
    {
        string text = ServerText.Shown(reason);
        CenterNotice.Show(text);
        ModLog.Verbose($"WindowNotices.Refused({reason}): returns {text}");
        return text;
    }

    /// Tells the player how many chests other players hold; nothing when there are none.
    internal static void LeftOut(int skipped)
    {
        if (skipped > 0)
        {
            CenterNotice.Show(Loc.T(skipped == 1 ? "kyboatstoolchests_left_one" : "kyboatstoolchests_left_more",
                skipped.ToString()));
        }

        ModLog.Verbose($"WindowNotices.LeftOut: {skipped} chest(s) left out");
    }
}
