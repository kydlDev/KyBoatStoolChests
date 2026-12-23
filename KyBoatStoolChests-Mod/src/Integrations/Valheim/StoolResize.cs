// StoolResize.cs - the stool chests get smaller (Stool Chest Size Follows Boat Chest switched off): ask, then crates.

using System.Collections.Generic;
using System.Linq;
using BepInEx.Configuration;
using KyBoatStoolChests.Configuration;
using KyBoatStoolChests.Core;
using KydlCore.Common;
using UnityEngine;
using UnityEngine.Rendering;

namespace KyBoatStoolChests.Integrations.Valheim;

/// <summary>
///     Decision D-040 (user, 2026-12-18): switching [General] Stool Chest Size Follows Boat Chest off makes the stool
///     chests smaller. When a chest holds more stacks than the smaller size has cells, the player is asked first; on
///     yes the stacks beyond the last cell go into cargo crates that float where the boat is (never deleted), on no the
///     setting goes back. The host or single player is asked with the exact count. On a server the admin who changes
///     the setting is asked (without a count, the client has no chests). D-048 (user 2026-12-18): the server keeps the
///     old sizes until that admin answers yes (<see cref="ConfirmRpc" />); a no switches the setting back and nothing
///     moved.
/// </summary>
internal static class StoolResize
{
    internal const string ConfirmRpc = "KyBoatStoolChests_ResizeConfirm";
    private static bool _quiet;
    private static bool _last = true;
    private static bool _spillDue = true; // D-046: once at start too, for chests a smaller boat chest left too big

    /// D-048: the value the server sizes the stool chests with; null = the setting itself.
    private static bool? _follows;

    /// D-048: whether the stool chests follow the boat chest now. On the server it stays on after the setting went off
    /// until an admin confirmed (the items would otherwise go into crates before the answer).
    internal static bool Follows
    {
        get
        {
            bool follows = _follows ?? ModSettings.StoolSizeFollowsBoat;
            string held = _follows?.ToString() ?? "no";
            if (RuleLog.IsOn())
            {
                ModLog.Every("StoolResize.Follows", LogEvery.Slow,
                    $"StoolResize.Follows: held {held}, returns {follows}");
            }

            return follows;
        }
    }

    /// Registers the admin's answer (feature Start); true when it is known.
    internal static bool Register()
    {
        bool known = KyRpc.Register(ConfirmRpc, OnConfirm);
        ModLog.Verbose($"StoolResize.Register: returns {known}");
        return known;
    }

    /// An admin on a server changed the setting: the server holds the chests and keeps the old sizes until the admin
    /// answers; yes tells the server, no switches the setting back.
    private static void AskAdmin()
    {
        UnifiedPopup.Push(new YesNoPopup(Loc.T("kyboatstoolchests_resize_title"),
            Loc.T("kyboatstoolchests_resize_admin"),
            () =>
            {
                UnifiedPopup.Pop();
                bool sent = KyRpc.ToServer(ConfirmRpc, new ZPackage());
                ModLog.Info($"StoolResize: the admin confirmed the smaller stool chests, sent to the server {sent}");
            }, () =>
            {
                UnifiedPopup.Pop();
                Revert();
            }, false));
        ModLog.Verbose($"StoolResize.AskAdmin: asked, last value {_last}");
    }

    /// D-048, server: an admin answered yes; the smaller sizes count now and the overflow goes into crates.
    private static void OnConfirm(long sender, ZPackage package)
    {
        bool admin = KyRpc.IsServer && KyAdmin.IsAdmin(sender);
        bool due = admin && !ModSettings.StoolSizeFollowsBoat && Follows;
        if (due)
        {
            Confirmed();
        }

        ModLog.Info($"StoolResize: confirmation from {sender}, admin {admin}, applied {due}");
    }

    /// D-048, server: the setting is off and confirmed: sizes without the boat chest, overflow into crates.
    private static int Confirmed()
    {
        _follows = null;
        VanillaChestViews.ResetLayouts();
        List<ChestOverflow> over = StoolSpill.Overflowing();
        int crates = over.Count > 0 ? StoolSpill.Apply(over) : 0;
        ModLog.Info($"StoolResize: smaller stool chests confirmed, {over.Count} chest(s) over, {crates} crate(s)");
        return crates;
    }

    /// Reacts to a changed setting: only Stool Chest Size Follows Boat Chest matters here.
    internal static void OnSettingChanged(ConfigEntryBase changed)
    {
        bool mine = !_quiet && changed != null && changed == ModSettings.StoolSizeFollows;
        if (mine)
        {
            Changed();
        }

        ModLog.Verbose($"StoolResize.OnSettingChanged: {changed?.Definition.Key}, handled {mine}, last {_last}");
    }

    /// The setting itself changed: the server decides, an admin's client asks its admin before the chests shrink.
    private static void Changed()
    {
        VanillaChestViews.ResetLayouts();
        bool now = ModSettings.StoolSizeFollows.Value;
        bool shrinks = _last && !now; // an echo of the same value (the server syncing it back) asks nothing
        _last = now;
        bool world = ZNet.instance != null && ZNet.instance.IsServer() && ZDOMan.instance != null;
        if (world)
        {
            Decide(now);
        }
        else if (shrinks && KyAdmin.IsLocalAdmin)
        {
            AskAdmin();
        }
        else
        {
            // a client that is no admin, or the chests may only grow: the server decides alone
        }

        ModLog.Verbose($"StoolResize.Changed: now {now}, shrinks {shrinks}, world {world}");
    }

    /// Server: the setting changed. On: the stool chests follow the boat chest again (they only grow). Off: when an
    /// item would lose its cell the old sizes stay until somebody confirms (D-048): the host gets the question with the
    /// count, a dedicated server waits for the admin's yes from the client.
    private static void Decide(bool now)
    {
        _follows = null;
        VanillaChestViews.ResetLayouts();
        List<ChestOverflow> over = now ? new List<ChestOverflow>() : StoolSpill.Overflowing();
        int stacks = over.Sum(o => o.Stacks.Count);
        bool dedicated = SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null;
        if (over.Count == 0)
        {
            ModLog.Info($"StoolResize: the stool chests changed size, {over.Count} chests over, every item has a cell");
        }
        else
        {
            // nothing moves before the answer: the sizes stay as they were
            _follows = true;
            VanillaChestViews.ResetLayouts();
            if (dedicated || !UnifiedPopup.IsAvailable())
            {
                ModLog.Warn($"StoolResize: {stacks} stack(s) of {over.Count} chest(s) would go into cargo crates, " +
                            $"the old sizes stay until the admin who switched the setting answers yes");
            }
            else
            {
                Ask(over, stacks);
            }
        }

        ModLog.Verbose($"StoolResize.Decide: now {now}, {over.Count} chests over, {stacks} stacks");
    }

    private static void Ask(List<ChestOverflow> over, int stacks)
    {
        string text = Loc.T("kyboatstoolchests_resize_text").Replace("{stacks}", stacks.ToString())
            .Replace("{chests}", over.Count.ToString());
        UnifiedPopup.Push(new YesNoPopup(Loc.T("kyboatstoolchests_resize_title"), text,
            () =>
            {
                UnifiedPopup.Pop();
                Confirmed();
            },
            () =>
            {
                UnifiedPopup.Pop();
                Revert();
            }, false));
        ModLog.Verbose($"StoolResize.Ask: {over.Count} chests, {stacks} stacks");
    }

    private static void Revert()
    {
        _quiet = true;
        ModSettings.StoolSizeFollows.Value = true;
        _last = true;
        _quiet = false;
        _follows = null;
        VanillaChestViews.ResetLayouts();
        bool follows = ModSettings.StoolSizeFollows.Value;
        ModLog.Info($"StoolResize: declined, Stool Chest Size Follows Boat Chest is {follows}");
    }

    /// D-046 (user 2026-12-18): the boat chest got smaller (an admin's report, or the host's own chest) and the stool
    /// chests follow it: the server checks them on its next tick. Nobody is asked: the boat chest is already smaller,
    /// and items beyond the cells would only sit in rows the chest does not have.
    internal static bool SpillSoon(string why)
    {
        bool due = ZNet.instance != null && ZNet.instance.IsServer();
        _spillDue |= due;
        ModLog.Info($"StoolResize: stool chest sizes changed ({why}), overflow check due {due}");
        return due;
    }

    /// D-046: twice a second on the server: when a size change is due, the stacks beyond a stool chest's cells go into
    /// cargo crates at the boat (never deleted). Returns the number of crates made.
    internal static int SpillIfDue()
    {
        int crates = 0;
        if (_spillDue && ZNet.instance != null && ZNet.instance.IsServer() && ZDOMan.instance != null)
        {
            _spillDue = false;
            List<ChestOverflow> over = StoolSpill.Overflowing();
            if (over.Count > 0)
            {
                ModLog.Warn($"StoolResize: the stool chests got smaller, {over.Sum(o => o.Stacks.Count)} stack(s) of " +
                            $"{over.Count} chest(s) go into cargo crates");
                crates = StoolSpill.Apply(over);
            }
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("StoolResize.SpillIfDue", LogEvery.Slow,
                $"StoolResize.SpillIfDue: due {_spillDue}, returns {crates}");
        }

        return crates;
    }
}
