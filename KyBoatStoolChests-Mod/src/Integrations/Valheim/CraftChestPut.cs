// CraftChestPut.cs - server side of a crafting mod storing items through a stool chest (D-033, D-044).

using System.Collections.Generic;
using System.Linq;
using KyBoatStoolChests.Features.StoolChests.Domain;
using KydlCore.Common;

namespace KyBoatStoolChests.Integrations.Valheim;

/// <summary>
///     D-033 / D-044: what a crafting mod stores into a hidden stool chest is written by the server; what does not fit,
///     or what goes into a chest a player has open in a window, drops as a cargo crate at the boat, never lost.
/// </summary>
internal static class CraftChestPut
{
    /// A cargo crate for what a mod stored into an open chest: 8 x 8 cells.
    private const int CrateSide = 8;

    /// Items a mod stored through a stool chest; what does not fit drops as a cargo crate at the boat, never lost.
    internal static void OnPut(long sender, ZPackage package)
    {
        ZDOID shipId = package.ReadZDOID();
        int slot = package.ReadInt();
        List<ItemDrop.ItemData> added = BoatSlots.Read(package.ReadByteArray());
        ZDO ship = ZDOMan.instance != null ? ZDOMan.instance.GetZDO(shipId) : null;
        ShipLayout layout = ship != null ? VanillaChestViews.LayoutOf(ship) : null;
        bool usable = CraftChestServer.Usable(sender, ship, layout, slot);
        if (usable && !StoolWindowServer.CraftMayTake(shipId, slot, sender))
        {
            // D-044: the chest is open in a window; what the mod stored lands in a crate at the boat, never lost
            CrateDropper.Drop(ship.GetPosition(), new List<(byte[], int, int)>
                { (BoatSlots.Save(added, new SlotSize(CrateSide, CrateSide)), CrateSide, CrateSide) });
            ModLog.Warn($"CraftChestPut.OnPut: chest {slot} is open in a player's window, {added.Count} stacks went " +
                        $"into a cargo crate");
        }
        else if (usable)
        {
            PutInto(ship, layout, slot, added);
        }
        else
        {
            // no hidden chest of a boat near the player: the mod keeps its items
        }

        ModLog.Verbose($"CraftChestPut.OnPut: sender {sender}, slot {slot}, {added.Count} stacks, usable {usable}");
    }

    /// Stores what a mod added into the chest; what does not fit goes into a cargo crate at the boat.
    private static void PutInto(ZDO ship, ShipLayout layout, int slot, List<ItemDrop.ItemData> added)
    {
        SlotSize size = layout.Sizes[slot];
        List<ItemDrop.ItemData> items = BoatSlots.Read(StoolWindowServer.Current(ship, slot));
        items.AddRange(added);
        byte[] laid = BoatSlots.Layout(items, new[] { size })[0];
        List<ItemDrop.ItemData> all = BoatSlots.Read(laid);
        var kept = all.Where(i => i.m_gridPos.y < size.Height).ToList();
        var over = all.Where(i => i.m_gridPos.y >= size.Height).ToList();
        StoolWindowServer.Store(ship, layout, slot, BoatSlots.Save(kept, size));
        if (over.Count > 0)
        {
            over.ForEach(i => i.m_gridPos = new Vector2i(i.m_gridPos.x, i.m_gridPos.y - size.Height));
            CrateDropper.Drop(ship.GetPosition(),
                new List<(byte[], int, int)> { (BoatSlots.Save(over, size), size.Width, size.Height) });
        }

        ModLog.State("stool chest filled by a mod", "stored", "added",
            $"ship {ship.m_uid}, slot {slot}, {added.Count} stacks, {over.Count} into a crate");
    }
}
