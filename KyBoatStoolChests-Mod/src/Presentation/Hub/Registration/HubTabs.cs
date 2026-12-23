// HubTabs.cs - what this mod declares to the KydlCore KY hub (F6).

using BepInEx.Configuration;
using KyBoatStoolChests.Bootstrap;
using KyBoatStoolChests.Presentation.Hub.ViewModels;
using KydlCore.Common;
using KydlCore.Features.Hub.Contracts;

namespace KyBoatStoolChests.Presentation.Hub.Registration;

/// <summary>
///     What this mod puts into the KY hub of KydlCore (F6) - the mod DECLARES its page here, KydlCore draws it . There
///     is NO menu key, window or input lock in this mod: KydlCore owns them. Row 1 of the hub shows this mod
///     (SetModTitle), row 2 its tabs. The settings tab is always there; a feature's own tab is added by its Start and
///     removed by its Stop (FeatureRegistry), so a feature that is switched off leaves no stale tab behind. What a tab
///     DRAWS is a view in the Unity project (KyBoatStoolChests-Unity/Assets/KyBoatStoolChests_UI/Runtime); what it
///     SHOWS (values, callbacks) comes from src/Presentation/Hub/ViewModels.
/// </summary>
internal static class HubTabs
{
    internal const string ChestsId = "chests";

    // the Chests page comes first
    private const int ChestsOrder = 10;

    /// The Chests page (stool chests feature Start): the boat you are on and the admin buttons, rebuilt every 2 s.
    internal static bool AddChestsTab()
    {
        KyTab tab = KyHub.AddPage(Plugin.ModGuid, ChestsId, Loc.T("kyboatstoolchests_tab_chests"),
            ChestsPage.Build, ChestsOrder, 2);
        ModLog.Verbose("HubTabs: chests page " + (tab != null ? "registered" : "FAILED"));
        return tab != null;
    }

    /// The stool chests feature's Stop. Expected outcome: the page is gone.
    internal static bool RemoveChestsTab()
    {
        bool removed = RemoveTab(ChestsId);
        ModLog.Verbose($"HubTabs.RemoveChestsTab: returns {removed} - tab={ChestsId}");
        return removed;
    }


    private static bool RemoveTab(string id)
    {
        bool removed = KyHub.RemoveTab(Plugin.ModGuid, id);
        bool gone = !KyHub.HasTab(Plugin.ModGuid, id);
        ModLog.Verbose("HubTabs: tab '" + id + "' " + (removed
            ? "removed"
            : "was not registered") + (gone ? "" : " - STILL THERE"));
        return gone;
    }
}
