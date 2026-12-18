// StoolChestSize.cs - game side of the stool chest size: reads the boat chest, saves and reads the size in a chest ZDO.

using System.Collections.Generic;
using System.Linq;
using BoatStoolChests.Features.StoolChests.Domain;
using KydlCore.Common;
using UnityEngine;

namespace BoatStoolChests.Integrations.Valheim;

/// <summary>
///     The size the stool chests of one ship get (D-016): the ship's own chest, read live so another mod that enlarges
///     it is followed. The pure rule is ChestSize.
/// </summary>
internal static class StoolChestSize
{
    private const string ShipChestName = "piece_chest";

    /// The width and height of the ship's own chest, 0x0 when it has none (a ship without a chest).
    internal static Vector2i ReadBoatChest(GameObject ship)
    {
        Container boatChest = ship != null ? FindBoatChest(ship) : null;
        // D-049: the chest's own fields, never its inventory. The game sets the inventory height back to m_height
        // (plus rows items sit in) every time the boat's data changes, so the inventory only shows a passing size
        // (a live AzuContainerSizes change, or a row an item sits in); AzuSizePatch keeps the fields current.
        Inventory inventory = boatChest != null ? boatChest.GetInventory() : null;
        var size = new Vector2i(0, 0);
        if (boatChest != null)
        {
            // D-050: the fields change only on purpose (the chest is built, AzuSizePatch), so they count at once
            size = new Vector2i(boatChest.m_width, boatChest.m_height);
        }

        ModLog.Verbose($"StoolChestSize.ReadBoatChest: ship={(ship != null ? ship.name : "<none>")}, fields " +
                       $"{boatChest?.m_width}x{boatChest?.m_height}, inventory {inventory?.GetWidth()}x" +
                       $"{inventory?.GetHeight()}, returns {size}");
        return size;
    }

    /// D-049: AzuContainerSizes changed the chests live (a setting changed): it sets the inventories only, and the
    /// game puts a chest's inventory height back to its m_height at the next item load, so the change would vanish
    /// within a frame on a floating boat. The boat chests of supported boats keep it: their fields take the new size.
    /// Returns how many boat chests were changed.
    internal static int KeepLiveSize()
    {
        int kept = 0;
        foreach (Ship ship in Ship.Instances.OfType<Ship>())
        {
            ZNetView view = ship.GetComponent<ZNetView>();
            Container chest = BoatIdentity.IsSupportedBoat(view) ? FindBoatChest(ship.gameObject) : null;
            Inventory inventory = chest != null ? chest.GetInventory() : null;
            if (inventory != null &&
                (chest.m_width != inventory.GetWidth() || chest.m_height != inventory.GetHeight()))
            {
                ModLog.State("boat chest fields", $"{chest.m_width}x{chest.m_height}",
                    $"{inventory.GetWidth()}x{inventory.GetHeight()}", $"{ship.name}, AzuContainerSizes changed it");
                chest.m_width = inventory.GetWidth();
                chest.m_height = inventory.GetHeight();
                kept++;
            }
        }

        ModLog.Verbose($"StoolChestSize.KeepLiveSize: returns {kept} boat chests changed");
        return kept;
    }

    /// The size a new stool chest of this ship gets.
    internal static Vector2i ForShip(GameObject ship)
    {
        Vector2i boat = ReadBoatChest(ship);
        var size = new Vector2i(ChestSize.Width(boat.x), ChestSize.Height(boat.y));
        ModLog.Verbose($"StoolChestSize.ForShip: boat chest {boat}, returns {size}");
        return size;
    }

    private static Container FindBoatChest(GameObject ship)
    {
        Container found = null;
        foreach (Container c in ship.GetComponentsInChildren<Container>(true))
        {
            if (c.name.StartsWith(ShipChestName) && found == null)
            {
                found = c;
            }
        }

        ModLog.Verbose(
            $"StoolChestSize.FindBoatChest: ship={ship.name}, returns {(found != null ? found.name : "none")}");
        return found;
    }
}
