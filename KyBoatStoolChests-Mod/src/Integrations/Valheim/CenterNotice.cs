// CenterNotice.cs - a short message in the middle of the player's screen.

using KydlCore.Common;

namespace KyBoatStoolChests.Integrations.Valheim;

/// <summary>A short message in the middle of the local player's screen.</summary>
internal static class CenterNotice
{
    /// Shows the text; nothing happens before the player is in the world.
    internal static void Show(string text)
    {
        bool shown = Player.m_localPlayer != null;
        if (shown)
        {
            Player.m_localPlayer.Message(MessageHud.MessageType.Center, text);
        }

        ModLog.Verbose($"CenterNotice.Show: {text}, shown {shown}");
    }
}
