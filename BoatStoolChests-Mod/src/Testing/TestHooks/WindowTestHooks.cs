// WindowTestHooks.cs - DrakesTestLab hooks for the stool windows (D-027 stages B and C).

using System;
using System.Collections.Generic;
using System.Linq;
using BoatStoolChests.Features.StoolChests.Domain;
using BoatStoolChests.Integrations.Valheim;
using HarmonyLib;
using KydlCore.Common;
using UnityEngine;

namespace BoatStoolChests.Testing.TestHooks;

/// <summary>
///     Hooks for the chest window: press Shift+E on a stool or the mast like a player does, read what the window shows,
///     change it, and let a second player (a pretended peer that talks to the server's code directly) hold chests.
/// </summary>
internal static class WindowTestHooks
{
    private const float SeatLift = 0.3f; // the player stands this far above the seat before using it
    private const int ShownBlocks = 4;
    /// Starts a window test clean: no window, no pretended player, no lock, no forced view: "reset".
    [TestHook("BoatStoolChests.window.reset")]
    private static string Reset()
    {
        LocalChestWindow.Close();
        if (InventoryGui.instance != null && InventoryGui.IsVisible())
        {
            InventoryGui.instance.Hide();
        }

        StoolWindowServer.Pretended.Clear();
        StoolWindowServer.ResetForWorld();
        SeatViews.ClearForced();
        ModLog.Verbose("WindowTestHooks.Reset: returns reset");
        return "reset";
    }

    /// Shift+E on stool number index (stable order) or the mast: "interact True, window requested".
    [TestHook("BoatStoolChests.window.interact")]
    private static string Interact(GameObject ship, string kind, int index)
    {
        Chair chair = Find(ship, kind, index);
        string result = "FAIL: no chair or player";
        Player player = Player.m_localPlayer;
        if (chair != null && player != null)
        {
            if (player.IsAttached())
            {
                player.AttachStop();
            }

            Transform seat = chair.m_attachPoint != null ? chair.m_attachPoint : chair.transform;
            player.transform.position = seat.position + Vector3.up * SeatLift;
            bool used = StoolWindowClient.TryStart(chair, false);
            result = $"interact {used}, attached {player.IsAttached()}";
        }

        ModLog.Verbose($"WindowTestHooks.Interact: kind {kind}, index {index}, returns {result}");
        return result;
    }

    /// Plain E on a stool (sits down, no window): "interact True, attached True".
    [TestHook("BoatStoolChests.window.sit")]
    private static string Sit(GameObject ship, string kind, int index)
    {
        Chair chair = Find(ship, kind, index);
        string result = "FAIL: no chair or player";
        Player player = Player.m_localPlayer;
        if (chair != null && player != null)
        {
            if (player.IsAttached())
            {
                player.AttachStop();
            }

            Transform seat = chair.m_attachPoint != null ? chair.m_attachPoint : chair.transform;
            player.transform.position = seat.position + Vector3.up * SeatLift;
            bool used = chair.Interact(player, false, false);
            result = $"interact {used}, attached {player.IsAttached()}";
        }

        ModLog.Verbose($"WindowTestHooks.Sit: returns {result}");
        return result;
    }

    /// The hover text of the chair: its text.
    [TestHook("BoatStoolChests.window.hover")]
    private static string Hover(GameObject ship, string kind, int index)
    {
        Chair chair = Find(ship, kind, index);
        string result = chair != null ? chair.GetHoverText().Replace("\n", " / ") : "FAIL: no chair";
        ModLog.Verbose($"WindowTestHooks.Hover: returns {result}");
        return result;
    }

    /// "open True, slots 1, shown 1, saves 0, updates 0, refusal '-', block0 Wood 7 | block1 -".
    [TestHook("BoatStoolChests.window.state")]
    private static string State()
    {
        var blocks = new List<string>();
        for (int i = 0; i < StoolWindowClient.Slots.Count && i < ShownBlocks; i++)
        {
            blocks.Add($"block{i} {Describe(StoolWindowClient.BlockItems(i))}");
        }

        string refusal = StoolWindowClient.LastRefusal.Length == 0 ? "-" : StoolWindowClient.LastRefusal;
        string result = $"open {StoolWindowClient.IsOpen}, slots {StoolWindowClient.Slots.Count}, " +
                        $"first {(StoolWindowClient.Slots.Count > 0 ? StoolWindowClient.Slots[0] : -9)}, " +
                        $"shown {StoolWindowClient.Shown}, saves {StoolWindowClient.Sent}, " +
                        $"updates {StoolWindowClient.Updates}, refusal '{refusal}', {string.Join(" | ", blocks)}";
        ModLog.Verbose($"WindowTestHooks.State: returns {result}");
        return result;
    }

    /// Puts count of prefab into the first free cell of block index of the open window (a drop by the player).
    [TestHook("BoatStoolChests.window.add")]
    private static string Add(string prefab, int count, int block)
    {
        string result = "FAIL: no window";
        Vector2i cell = StoolWindowClient.FreeCell(block);
        if (LocalChestWindow.Chest != null && cell.x >= 0)
        {
            GameObject drop = ZNetScene.instance.GetPrefab(prefab);
            ItemDrop.ItemData item = drop.GetComponent<ItemDrop>().m_itemData.Clone();
            item.m_dropPrefab = drop;
            item.m_stack = count;
            bool added = LocalChestWindow.Chest.GetInventory().AddItem(item, cell);
            result = added ? $"added {count} {prefab} at {cell.x},{cell.y}" : "FAIL: not added";
        }

        ModLog.Verbose($"WindowTestHooks.Add: returns {result}");
        return result;
    }

    /// Whether the game's container window is open: "container open True".
    [TestHook("BoatStoolChests.window.containerOpen")]
    private static string ContainerOpen()
    {
        bool open = InventoryGui.instance != null && InventoryGui.instance.IsContainerOpen();
        Container current = open
            ? AccessTools.Field(typeof(InventoryGui), "m_currentContainer")
                ?.GetValue(InventoryGui.instance) as Container
            : null;
        string name = current != null ? current.name : "-";
        string kind = current != null && ReferenceEquals(current, LocalChestWindow.Chest) ? "mod window" : "vanilla";
        string result = $"container open {open}" + (open ? $" ({name}, {kind})" : string.Empty);
        ModLog.Verbose($"WindowTestHooks.ContainerOpen: returns {result}");
        return result;
    }

    internal static Chair Find(GameObject ship, string kind, int index)
    {
        Chair chair = null;
        if (ship != null)
        {
            List<Chair> pool = kind == "mast"
                ? ship.GetComponentsInChildren<Chair>(true).Where(c => c.m_name != BoatIdentity.StoolName).ToList()
                : BoatIdentity.GetStools(ship);
            chair = index >= 0 && index < pool.Count ? pool[index] : null;
        }

        ModLog.Verbose(
            $"WindowTestHooks.Find: kind {kind}, index {index}, returns {(chair != null ? chair.name : "none")}");
        return chair;
    }

    private static string Describe(IEnumerable<ItemDrop.ItemData> items)
    {
        var list = items.ToList();
        string text = list.Count == 0
            ? "-"
            : string.Join(" ", list.GroupBy(i => i.m_dropPrefab.name).OrderBy(g => g.Key)
                .Select(g => $"{g.Key} {g.Sum(i => i.m_stack)}"));
        ModLog.Verbose($"WindowTestHooks.Describe: returns {text}");
        return text;
    }
}
