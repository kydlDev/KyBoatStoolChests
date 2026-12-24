// WindowOpening.cs - the server's answer to a stool window's open request, and one chest of it.

using System.Collections.Generic;
using System.Linq;
using KydlCore.Common;

namespace KyBoatStoolChests.Integrations.Valheim;

/// <summary>The server's answer to a request to open a window.</summary>
internal sealed class WindowOpening
{
    private WindowOpening(bool ok, string reason, int view, List<WindowSection> sections, int skipped)
    {
        Ok = ok;
        Reason = reason;
        View = view;
        Sections = sections;
        Skipped = skipped;
        if (RuleLog.IsOn())
        {
            ModLog.Every("WindowOpening.ctor", 1f, $"ok {ok}, view {view}, returns {sections.Count} sections");
        }
    }

    internal bool Ok { get; }

    /// Why not: a ServerText, the player's own game turns it into words.
    internal string Reason { get; }

    internal int View { get; }
    internal List<WindowSection> Sections { get; }

    /// Chests the player asked for that another player holds or uses (not in the window).
    internal int Skipped { get; }

    internal static WindowOpening Refused(string key, params string[] values)
    {
        var refused = new WindowOpening(false, ServerText.Of(key, values), 0, new List<WindowSection>(), 0);
        ModLog.Verbose($"WindowOpening.Refused: returns {refused.Describe()}");
        return refused;
    }

    internal static WindowOpening Shown(int view, List<WindowSection> sections, int skipped)
    {
        var shown = new WindowOpening(true, string.Empty, view, sections, skipped);
        ModLog.Verbose($"WindowOpening.Shown: returns {shown.Describe()}");
        return shown;
    }

    internal string Describe()
    {
        string slots = string.Join(",", Sections.Select(s => s.Slot));
        string text = Ok
            ? $"shown view {View}, {Sections.Count} sections (slots {slots}), {Skipped} skipped"
            : $"refused: {ServerText.Shown(Reason)}";
        if (RuleLog.IsOn())
        {
            ModLog.Every("WindowOpening.Describe", 1f, $"returns {text}");
        }

        return text;
    }
}

/// <summary>One chest of an opened window: size and items.</summary>
internal readonly record struct WindowSection
{
    internal WindowSection(int slot, int width, int height, byte[] items)
    {
        Slot = slot;
        Width = width;
        Height = height;
        Items = items;
        if (RuleLog.IsOn())
        {
            ModLog.Every("WindowSection.ctor", 1f, $"slot {slot}, returns {width}x{height}, {items.Length} bytes");
        }
    }

    internal int Slot { get; }
    internal int Width { get; }
    internal int Height { get; }
    internal byte[] Items { get; }
}
