// ServerText.cs - a text the server sends: a key of the text table and its numbers, no finished sentence.

using System.Linq;
using KydlCore.Common;

namespace KyBoatStoolChests.Integrations.Valheim;

/// <summary>
///     The server does not know the language of a player, so it sends "key|number|number"; the player's own game takes
///     the words from the text table (or from the player's language file) and puts the numbers in.
/// </summary>
internal static class ServerText
{
    private const char Separator = '|';

    /// Expected outcome: the key with its values, ready to be sent.
    internal static string Of(string key, params string[] values)
    {
        string sent = string.Join(Separator.ToString(), new[] { key }.Concat(values));
        ModLog.Verbose($"ServerText.Of: returns {sent}");
        return sent;
    }

    /// Expected outcome: the text in the language of this game.
    internal static string Shown(string sent)
    {
        string[] parts = (sent ?? string.Empty).Split(Separator);
        string text = Loc.T(parts[0], parts.Skip(1).ToArray());
        ModLog.Verbose($"ServerText.Shown({sent}): returns {text}");
        return text;
    }
}
