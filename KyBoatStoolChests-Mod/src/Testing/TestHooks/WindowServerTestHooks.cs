// WindowServerTestHooks.cs - DrakesTestLab hooks for the server side of the stool windows: locks, pretended players.

using System;
using System.Collections.Generic;
using System.Linq;
using KyBoatStoolChests.Features.StoolChests.Domain;
using KyBoatStoolChests.Integrations.Valheim;
using KydlCore.Common;
using UnityEngine;

namespace KyBoatStoolChests.Testing.TestHooks;

/// <summary>
///     Hooks for the server's side of the chest windows: its locks, a second player (a pretended peer that talks to the
///     server's code directly) and changes of the boat chest without any window.
/// </summary>
internal static class WindowServerTestHooks
{
    private const int ShownSlots = 4;
    private const int FarStack = 3;

    /// The server's locks of the ship: "windows 1, slot0 -, slot1 901, slot2 -".
    [TestHook("KyBoatStoolChests.window.locks")]
    private static string Locks(GameObject ship)
    {
        ZDO zdo = ship != null ? ship.GetComponent<ZNetView>()?.GetZDO() : null;
        ShipLayout layout = zdo != null ? VanillaChestViews.LayoutOf(zdo) : null;
        string result = "FAIL: no ship";
        if (layout != null)
        {
            IEnumerable<string> held = Enumerable.Range(0, layout.Sizes.Count).Select(s =>
            {
                long holder = StoolWindowServer.Locks.HolderOf(zdo.m_uid.ToString(), s);
                return $"slot{s} {(holder == LockBook.NoHolder ? "-" : holder.ToString())}";
            });
            result = $"windows {StoolWindowServer.OpenWindows}, {string.Join(", ", held.Take(ShownSlots))}, held " +
                     $"{held.Count(h => !h.EndsWith(" -"))}";
        }

        ModLog.Verbose($"WindowTestHooks.Locks: returns {result}");
        return result;
    }

    /// A pretended player asks the server to open view (slot or -1): what the server answered.
    [TestHook("KyBoatStoolChests.window.peer.open")]
    private static string PeerOpen(GameObject ship, int view, int peer)
    {
        string result = "FAIL: no ship";
        ZDO zdo = ship != null ? ship.GetComponent<ZNetView>()?.GetZDO() : null;
        if (zdo != null)
        {
            StoolWindowServer.Pretended.Add(peer);
            result = StoolWindowServer.Open(peer, zdo.m_uid, view).Describe();
        }

        ModLog.Verbose($"WindowTestHooks.PeerOpen: returns {result}");
        return result;
    }

    /// A pretended player saves count of prefab as the whole content of chest slot: "saved True".
    [TestHook("KyBoatStoolChests.window.peer.save")]
    private static string PeerSave(GameObject ship, int slot, string prefab, int count, int peer)
    {
        string result = "FAIL: no ship";
        ZDO zdo = ship != null ? ship.GetComponent<ZNetView>()?.GetZDO() : null;
        if (zdo != null)
        {
            var inventory = new Inventory("peer", null, 5, 2);
            inventory.AddItem(ZNetScene.instance.GetPrefab(prefab), count);
            var package = new ZPackage();
            inventory.Save(package);
            result = $"saved {StoolWindowServer.Save(peer, zdo.m_uid, slot, package.GetArray())}";
        }

        ModLog.Verbose($"WindowTestHooks.PeerSave: returns {result}");
        return result;
    }

    /// Is there solid ground where a boat would be spawned this far in front of the player? A zone that is not loaded
    /// yet has no collider and the boat falls through it: "ground ok" or "no ground (...)".
    [TestHook("KyBoatStoolChests.boat.groundAhead")]
    private static string GroundAhead(float distance)
    {
        Player player = Player.m_localPlayer;
        string result = "FAIL: no player";
        if (player != null)
        {
            Vector3 spot = player.transform.position + player.transform.forward * distance;
            bool loaded = ZoneSystem.instance != null && ZoneSystem.instance.IsZoneLoaded(spot);
            bool hit = Physics.Raycast(spot + Vector3.up * 40f, Vector3.down, out RaycastHit info, 120f, ~0,
                QueryTriggerInteraction.Ignore);
            float rise = hit ? info.point.y - player.transform.position.y : 0f;
            bool near = hit && Mathf.Abs(rise) < 8f;
            result = loaded && near
                ? "ground ok"
                : FormattableString.Invariant($"no ground (zone loaded {loaded}, hit {hit}, rise {rise:0.0} m)");
        }

        ModLog.Every("WindowTestHooks.GroundAhead", 1f, $"distance {distance}, returns {result}");
        return result;
    }

    /// A pretended player saves a stack that sits in the bottom row of a bigger grid, outside the chest's cells: the
    /// server must refuse it ("saved False").
    [TestHook("KyBoatStoolChests.window.peer.saveFar")]
    private static string PeerSaveFar(GameObject ship, int slot, int peer)
    {
        string result = "FAIL: no ship";
        ZDO zdo = ship != null ? ship.GetComponent<ZNetView>()?.GetZDO() : null;
        if (zdo != null)
        {
            // one row below the chest, whatever size a mod gave it
            ShipLayout layout = VanillaChestViews.LayoutOf(zdo);
            int rows = layout.Sizes[slot == zdo.GetInt(BoatSlots.ShownHash) ? 0 : slot].Height;
            var inventory = new Inventory("peer", null, 8, rows + 1);
            GameObject coal = ZNetScene.instance.GetPrefab("Coal");
            ItemDrop.ItemData item = coal.GetComponent<ItemDrop>().m_itemData.Clone();
            item.m_dropPrefab = coal;
            item.m_stack = FarStack;
            inventory.AddItem(item, new Vector2i(0, rows));
            var package = new ZPackage();
            inventory.Save(package);
            result = $"saved {StoolWindowServer.Save(peer, zdo.m_uid, slot, package.GetArray())}";
        }

        ModLog.Verbose($"WindowTestHooks.PeerSaveFar: returns {result}");
        return result;
    }

    /// A pretended player closes its window: "closed".
    [TestHook("KyBoatStoolChests.window.peer.close")]
    private static string PeerClose(GameObject ship, int peer)
    {
        ZDO zdo = ship != null ? ship.GetComponent<ZNetView>()?.GetZDO() : null;
        if (zdo != null)
        {
            StoolWindowServer.Close(peer, zdo.m_uid);
        }

        ModLog.Verbose($"WindowTestHooks.PeerClose: peer {peer}");
        return "closed";
    }

    /// No pretended player any more (a test that used them ends with this): "peers gone".
    [TestHook("KyBoatStoolChests.window.peer.reset")]
    private static string PeerReset()
    {
        StoolWindowServer.Pretended.Clear();
        ModLog.Verbose("WindowTestHooks.PeerReset: returns peers gone");
        return "peers gone";
    }

    /// The boat chest shows chest view (0 boat, k + 1 stool k) the way a swap does: "shown 1".
    [TestHook("KyBoatStoolChests.window.srvShow")]
    private static string ServerShow(GameObject ship, int view)
    {
        ZDO zdo = ship != null ? ship.GetComponent<ZNetView>()?.GetZDO() : null;
        ShipLayout layout = zdo != null ? VanillaChestViews.LayoutOf(zdo) : null;
        string result = "FAIL: no ship";
        if (layout != null)
        {
            bool swapped = VanillaChestViews.Swap(zdo, layout, zdo.GetInt(BoatSlots.ShownHash), view);
            result = $"swapped {swapped}, shown {zdo.GetInt(BoatSlots.ShownHash)}";
        }

        ModLog.Verbose($"WindowTestHooks.ServerShow: returns {result}");
        return result;
    }

    /// Adds count of prefab to what the boat chest shows without any window (a crafting mod's change): "added".
    [TestHook("KyBoatStoolChests.window.srvAdd")]
    private static string ServerAdd(GameObject ship, string prefab, int count)
    {
        ZDO zdo = ship != null ? ship.GetComponent<ZNetView>()?.GetZDO() : null;
        string result = "FAIL: no ship";
        if (zdo != null)
        {
            var inventory = new Inventory("srv", null, 8, 8);
            inventory.Load(new ZPackage(zdo.GetByteArray(ZDOVars.s_items)));
            inventory.AddItem(ZNetScene.instance.GetPrefab(prefab), count);
            var package = new ZPackage();
            inventory.Save(package);
            zdo.SetOwner(ZDOMan.GetSessionID());
            zdo.Set(ZDOVars.s_items, package.GetArray());
            result = "added";
        }

        ModLog.Verbose($"WindowTestHooks.ServerAdd: returns {result}");
        return result;
    }

    /// Marks the boat chest as used by another player (a vanilla player's open chest) or free: "in use 1".
    [TestHook("KyBoatStoolChests.window.srvUse")]
    private static string ServerUse(GameObject ship, int inUse)
    {
        ZDO zdo = ship != null ? ship.GetComponent<ZNetView>()?.GetZDO() : null;
        string result = "FAIL: no ship";
        if (zdo != null)
        {
            zdo.SetOwner(ZDOMan.GetSessionID());
            zdo.Set(ZDOVars.s_inUse, inUse);
            result = $"in use {zdo.GetInt(ZDOVars.s_inUse)}";
        }

        ModLog.Verbose($"WindowTestHooks.ServerUse: returns {result}");
        return result;
    }
}
