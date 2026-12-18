// BoatSizeRule.cs - pure rule of the boat chest sizes an admin client reports to the server, and their file format.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using BoatStoolChests.Core;

namespace BoatStoolChests.Features.StoolChests.Domain;

/// <summary>
///     Decision D-041 (user, 2026-12-18): a dedicated server may not run the mod that enlarges the boat chest, so it
///     would size the stool chests from the vanilla chest. An admin's client reports the size of the boat chest it sees
///     and the server takes it only from an admin. This rule says which reported sizes are believable and keeps them
///     in a small text file, one line per boat prefab: hash,width,height. Pure: no Unity / Valheim types.
/// </summary>
internal static class BoatSizeRule
{
    /// No boat chest is wider or taller than this; a bigger report is refused.
    internal const int MaxSide = 64;

    /// D-047: how long a new boat chest size must stay before it counts. AzuContainerSizes was seen resizing the
    /// boat chest and putting it back two seconds later; such a flash must neither report nor spill into crates.
    internal const float SettleSeconds = 5f;

    /// D-047: the size that counts (Accepted) and a new one waiting to be steady (Candidate, seen since Since).
    /// The first read counts at once; a new size counts once it was read for <see cref="SettleSeconds" />; going
    /// back to the accepted size forgets the candidate.
    internal static (SlotSize Accepted, SlotSize Candidate, float Since) Settle(
        (SlotSize Accepted, SlotSize Candidate, float Since)? before, SlotSize picked, float now)
    {
        (SlotSize Accepted, SlotSize Candidate, float Since) result;
        if (before == null)
        {
            result = (picked, picked, now);
        }
        else if (Same(picked, before.Value.Accepted))
        {
            result = (before.Value.Accepted, picked, now);
        }
        else if (!Same(picked, before.Value.Candidate))
        {
            result = (before.Value.Accepted, picked, now);
        }
        else if (now - before.Value.Since >= SettleSeconds)
        {
            result = (picked, picked, now);
        }
        else
        {
            result = before.Value;
        }

        if (RuleLog.IsOn())
        {
            RuleLog.Verbose($"BoatSizeRule.Settle(picked {picked.Width}x{picked.Height}, now {now}): returns " +
                            $"accepted {result.Accepted.Width}x{result.Accepted.Height}, candidate " +
                            $"{result.Candidate.Width}x{result.Candidate.Height} since {result.Since}");
        }

        return result;
    }

    private static bool Same(SlotSize a, SlotSize b)
    {
        bool same = a.Width == b.Width && a.Height == b.Height;
        if (RuleLog.IsOn())
        {
            RuleLog.Verbose($"BoatSizeRule.Same({a.Width}x{a.Height}, {b.Width}x{b.Height}): returns {same}");
        }

        return same;
    }

    /// True when a chest of this size is believable.
    internal static bool IsPlausible(int width, int height)
    {
        bool plausible = width >= 1 && width <= MaxSide && height >= 1 && height <= MaxSide;
        if (RuleLog.IsOn())
        {
            RuleLog.Verbose($"BoatSizeRule.IsPlausible({width}x{height}): returns {plausible}");
        }

        return plausible;
    }

    /// The file text of the reported sizes, sorted by prefab hash.
    internal static string Format(IReadOnlyDictionary<int, SlotSize> sizes)
    {
        var text = new StringBuilder();
        foreach (KeyValuePair<int, SlotSize> pair in sizes.OrderBy(p => p.Key))
        {
            text.Append(pair.Key.ToString(CultureInfo.InvariantCulture)).Append(',')
                .Append(pair.Value.Width.ToString(CultureInfo.InvariantCulture)).Append(',')
                .Append(pair.Value.Height.ToString(CultureInfo.InvariantCulture)).Append('\n');
        }

        if (RuleLog.IsOn())
        {
            RuleLog.Verbose($"BoatSizeRule.Format({sizes.Count} sizes): returns {text.Length} characters");
        }

        return text.ToString();
    }

    /// The sizes in a file text; lines that are not hash,width,height with a believable size are counted in bad.
    internal static Dictionary<int, SlotSize> Parse(string text, out int bad)
    {
        var sizes = new Dictionary<int, SlotSize>();
        bad = 0;
        foreach (string line in (text ?? string.Empty).Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0))
        {
            string[] part = line.Split(',');
            if (part.Length == 3 &&
                int.TryParse(part[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out int hash) &&
                int.TryParse(part[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int width) &&
                int.TryParse(part[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out int height) &&
                IsPlausible(width, height))
            {
                sizes[hash] = new SlotSize(width, height);
            }
            else
            {
                bad++;
            }
        }

        if (RuleLog.IsOn())
        {
            RuleLog.Verbose($"BoatSizeRule.Parse: returns {sizes.Count} sizes, {bad} bad lines");
        }

        return sizes;
    }
}
