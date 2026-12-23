// StoolSpill.cs - the stacks beyond a smaller stool chest's cells: found, split off and moved into cargo crates.

using System;
using System.Collections.Generic;
using System.Linq;
using KyBoatStoolChests.Features.StoolChests.Domain;
using KydlCore.Common;

namespace KyBoatStoolChests.Integrations.Valheim;

/// <summary>One stool chest with stacks beyond its cells: the boat, the chest slot and those stacks.</summary>
internal sealed class ChestOverflow
{
    internal ChestOverflow(ZDO ship, int slot, List<ItemDrop.ItemData> stacks)
    {
        Ship = ship;
        Slot = slot;
        Stacks = stacks;
        ModLog.Verbose($"ChestOverflow: ship {ship.m_uid}, slot {slot}, {stacks.Count} stacks");
    }

    internal ZDO Ship { get; }
    internal int Slot { get; }
    internal List<ItemDrop.ItemData> Stacks { get; }
}

/// <summary>
///     Decisions D-040 / D-046: the stacks that have no cell in a smaller stool chest go into cargo crates that float
///     where the boat is (never deleted). <see cref="StoolResize" /> decides when; this class finds and moves them.
/// </summary>
internal static class StoolSpill
{
    /// A cargo crate is 8 cells wide.
    private const int CrateWidth = 8;

    /// The stacks every stool chest holds beyond its cells now.
    internal static List<ChestOverflow> Overflowing()
    {
        var found = new List<ChestOverflow>();
        foreach (ZDO ship in BoatHistory.Ships())
        {
            ShipLayout layout = VanillaChestViews.LayoutOf(ship);
            StoolWindowServer.SettleShip(ship, true); // D-043: saves of stool windows count
            List<List<ItemDrop.ItemData>> slots = BoatSlots.ReadAll(ship, layout.Sizes);
            for (int slot = 1; slot < slots.Count; slot++)
            {
                List<ItemDrop.ItemData> beyond = Split(slots[slot], layout.Sizes[slot]).Overflow;
                if (beyond.Count > 0)
                {
                    found.Add(new ChestOverflow(ship, slot, beyond));
                }
            }
        }

        ModLog.Verbose($"StoolSpill.Overflowing: returns {found.Count} chests");
        return found;
    }

    /// The stacks that stay (laid out from the top left) and the stacks that have no cell in a chest this size.
    internal static (List<ItemDrop.ItemData> Kept, List<ItemDrop.ItemData> Overflow) Split(
        List<ItemDrop.ItemData> items, SlotSize size)
    {
        var kept = new List<ItemDrop.ItemData>();
        var overflow = new List<ItemDrop.ItemData>();
        var repack = items.Select(BoatSlots.ToRepack).ToList();
        int width = Math.Max(1, size.Width);
        int room = Math.Max(1, Math.Max(items.Count, size.Cells));
        List<RepackPlace> laid = ChestRepack.Plan(repack, width, room);
        for (int i = 0; i < laid.Count; i++)
        {
            ItemDrop.ItemData copy = items[laid[i].Source].Clone();
            copy.m_stack = laid[i].Stack;
            copy.m_gridPos = new Vector2i(i % width, i / width);
            (i < size.Cells ? kept : overflow).Add(copy);
        }

        ModLog.Verbose($"StoolSpill.Split: {items.Count} stacks, {size.Width}x{size.Height}, returns {kept.Count} " +
                       $"kept, {overflow.Count} over");
        return (kept, overflow);
    }

    /// Moves the overflow of every listed chest into cargo crates; returns the number of crates made.
    internal static int Apply(List<ChestOverflow> over)
    {
        int crates = 0;
        foreach (IGrouping<ZDO, ChestOverflow> group in over.GroupBy(o => o.Ship))
        {
            crates += Move(group.Key, group.Select(g => g.Slot).ToList());
        }

        ModLog.Info($"StoolSpill: {over.Count} chest(s) made smaller, {crates} cargo crate(s) made");
        return crates;
    }

    private static int Move(ZDO ship, List<int> slotsOver)
    {
        ShipLayout layout = VanillaChestViews.LayoutOf(ship);
        List<List<ItemDrop.ItemData>> slots = BoatSlots.ReadAll(ship, layout.Sizes);
        var inventories = new List<(byte[] Bytes, int Width, int Height)>();
        foreach (int slot in slotsOver)
        {
            (List<ItemDrop.ItemData> kept, List<ItemDrop.ItemData> overflow) = Split(slots[slot], layout.Sizes[slot]);
            slots[slot] = kept;
            int rows = (overflow.Count + CrateWidth - 1) / CrateWidth;
            byte[] bytes = BoatSlots.Layout(overflow, new[] { new SlotSize(CrateWidth, rows) })[0];
            inventories.Add((bytes, CrateWidth, rows));
        }

        BoatSlots.WriteAll(ship, layout.Sizes, slots.ToArray());
        BoatLedger.Confirm(ship, slotsOver);
        StoolWindowServer.Refresh(ship, layout, slotsOver); // an open window shows the smaller chest at once
        int crates = CrateDropper.Drop(ship.GetPosition(), inventories);
        ModLog.Verbose($"StoolSpill.Move: ship {ship.m_uid}, {slotsOver.Count} chests, returns {crates} crates");
        return crates;
    }
}
