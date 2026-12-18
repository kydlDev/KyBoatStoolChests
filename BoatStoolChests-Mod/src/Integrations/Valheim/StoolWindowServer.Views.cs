// StoolWindowServer.Views.cs - what the windows show: overviews take free chests, holders get new content.

using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using BoatStoolChests.Core;
using BoatStoolChests.Features.StoolChests.Domain;
using KydlCore.Common;
using UnityEngine;

namespace BoatStoolChests.Integrations.Valheim;

internal static partial class StoolWindowServer
{
    /// Overviews take over the chests that are free now (the other holder closed, a vanilla player left the chest).
    private static void Rebalance(ZDOID shipId)
    {
        ZDO ship = ZDOMan.instance != null ? ZDOMan.instance.GetZDO(shipId) : null;
        ShipLayout layout = ship != null ? VanillaChestViews.LayoutOf(ship) : null;
        int taken = 0;
        if (layout != null)
        {
            string key = shipId.ToString();
            var overviews = Viewers.Where(v => v.Value.Ship == shipId && v.Value.View == LockBook.MastView)
                .Select(v => v.Key).ToList();
            foreach (long viewer in overviews)
            {
                List<int> slots = TakeFree(viewer, ship, layout, key);
                if (slots.Count > 0 && ZNet.instance != null)
                {
                    // D-044: crafting loses the chests first, the overview shows them after the grace
                    taken += slots.Count;
                    Reserve(shipId, slots, viewer);
                    ZNet.instance.StartCoroutine(UpdateLater(viewer, shipId, slots));
                }
            }
        }

        if (taken > 0)
        {
            ModLog.Verbose($"StoolWindowServer.Rebalance: ship {shipId}, {taken} chests taken over");
        }
    }

    /// The chests of the boat that nobody holds or uses: the overview of this viewer takes them.
    private static List<int> TakeFree(long viewer, ZDO ship, ShipLayout layout, string key)
    {
        var slots = new List<int>();
        for (int slot = 0; slot < layout.Sizes.Count; slot++)
        {
            if (Locks.HolderOf(key, slot) == LockBook.NoHolder && !Busy(ship, slot) &&
                Locks.TryAcquire(key, slot, viewer))
            {
                slots.Add(slot);
            }
        }

        ModLog.Verbose($"StoolWindowServer.TakeFree: viewer {viewer}, returns {slots.Count} chests");
        return slots;
    }

    private static void PushToHolders(ZDO ship, ShipLayout layout, int slot, long except)
    {
        string key = ship.m_uid.ToString();
        var viewers = Viewers.Where(v => v.Key != except && v.Value.Ship == ship.m_uid).Select(v => v.Key)
            .ToList();
        var holders = viewers.Where(v => Locks.HolderOf(key, slot) == v).ToList();
        foreach (long viewer in holders)
        {
            SendUpdate(viewer, ship, layout, slot);
        }

        ModLog.Verbose($"StoolWindowServer.PushToHolders: slot {slot}, returns {holders.Count} updates sent");
    }

    private static void SendUpdate(long viewer, ZDO ship, ShipLayout layout, int slot)
    {
        var package = new ZPackage();
        package.Write(ship.m_uid);
        package.Write(slot);
        package.Write(Fit(SlotBytes(ship, layout)[slot], layout.Sizes[slot]));
        bool sent = Pretended.Contains(viewer) || KyRpc.ToPeer(viewer, UpdateMessage, package);
        ModLog.Verbose($"StoolWindowServer.SendUpdate: viewer {viewer}, slot {slot}, returns {sent}");
    }

    /// The items of every chest, one saved inventory each, as the boat keeps them now.
    private static List<byte[]> SlotBytes(ZDO ship, ShipLayout layout)
    {
        int shown = ship.GetInt(BoatSlots.ShownHash);
        var bytes = new List<byte[]>();
        if (shown == LockBook.MastView)
        {
            bytes.AddRange(BoatSlots.Layout(BoatSlots.ReadAll(ship, layout.Sizes).SelectMany(s => s).ToList(),
                layout.Sizes));
        }
        else
        {
            for (int s = 0; s < layout.Sizes.Count; s++)
            {
                bytes.Add(ship.GetByteArray(s == shown ? ZDOVars.s_items : BoatSlots.SlotHash(s)));
            }
        }

        // D-043: a save not written into the boat yet is what the chest holds
        int waiting = 0;
        for (int s = 0; s < bytes.Count; s++)
        {
            if (Pending.TryGetValue((ship.m_uid, s), out byte[] saved))
            {
                bytes[s] = saved;
                waiting++;
            }
        }

        if (waiting > 0)
        {
            ModLog.Verbose($"StoolWindowServer.SlotBytes: {waiting} chests from saves not written yet");
        }

        ModLog.Verbose($"StoolWindowServer.SlotBytes: ship {ship.m_uid}, shown {shown}, returns {bytes.Count} chests");
        return bytes;
    }
}
