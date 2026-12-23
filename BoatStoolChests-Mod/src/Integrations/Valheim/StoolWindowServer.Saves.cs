// StoolWindowServer.Saves.cs - window saves (D-043): written once, when nobody has the boat chest open.

using BoatStoolChests.Core;
using System.Collections.Generic;
using System.Linq;
using BoatStoolChests.Features.StoolChests.Domain;
using KydlCore.Common;

namespace BoatStoolChests.Integrations.Valheim;

internal static partial class StoolWindowServer
{
    /// Server code changed a chest: stored, and whoever has it open gets the new content. D-043: a chest a window
    /// holds, whose save waits, or while a player has the boat chest open keeps the change with the waiting saves
    /// (written on close / when the boat chest is free); otherwise it goes into the boat now.
    internal static void Store(ZDO ship, ShipLayout layout, int slot, byte[] items)
    {
        string key = ship.m_uid.ToString();
        bool held = Locks.HolderOf(key, slot) != LockBook.NoHolder;
        bool waits = held || Pending.ContainsKey((ship.m_uid, slot)) || ship.GetInt(ZDOVars.s_inUse) == 1;
        if (waits)
        {
            Pending[(ship.m_uid, slot)] = items;
            if (!held)
            {
                Locks.TryAcquire(key, slot, WaitingHolder);
            }
        }
        else
        {
            Write(ship, layout, slot, items);
        }

        PushToHolders(ship, layout, slot, LockBook.NoHolder);
        if (RuleLog.IsOn())
        {
            ModLog.Every($"StoolWindowServer.Store.{ship.m_uid}.{slot}", SaveLogEvery,
                $"StoolWindowServer.Store: ship {ship.m_uid}, chest {slot}, {BoatSlots.Read(items).Count} stacks, " +
                $"held {held}, waits {waits}");
        }
    }

    /// D-046: server code rewrote these chests in the boat: whoever has them open gets the new content.
    internal static int Refresh(ZDO ship, ShipLayout layout, IEnumerable<int> slots)
    {
        int count = 0;
        foreach (int slot in slots)
        {
            PushToHolders(ship, layout, slot, LockBook.NoHolder);
            count++;
        }

        ModLog.Verbose($"StoolWindowServer.Refresh: ship {ship.m_uid}, returns {count} chests pushed");
        return count;
    }

    /// What a hidden chest holds now for server code (crafting): a save not written yet, else the boat's bytes.
    internal static byte[] Current(ZDO ship, int slot)
    {
        bool waiting = Pending.TryGetValue((ship.m_uid, slot), out byte[] saved);
        byte[] bytes = waiting ? saved : ship.GetByteArray(BoatSlots.SlotHash(slot));
        ModLog.Verbose($"StoolWindowServer.Current: ship {ship.m_uid}, chest {slot}, waiting save {waiting}, returns " +
                       $"{bytes?.Length ?? 0} bytes");
        return bytes;
    }

    /// D-043: the saves of the closed chests go into the boat now; while a player has the boat chest open (or the boat
    /// is unknown) they wait under WaitingHolder, so nobody opens or crafts from the old items. With force they are
    /// written even then (the boat breaks, the world is saved, the sizes change). Returns the chests that are free now.
    private static List<int> Settle(ZDOID shipId, List<int> slots, bool force)
    {
        ZDO ship = ZDOMan.instance != null ? ZDOMan.instance.GetZDO(shipId) : null;
        ShipLayout layout = ship != null ? VanillaChestViews.LayoutOf(ship) : null;
        bool safe = layout != null && (force || ship.GetInt(ZDOVars.s_inUse) != 1);
        string key = shipId.ToString();
        var free = new List<int>();
        foreach (int slot in slots)
        {
            if (!Pending.TryGetValue((shipId, slot), out byte[] items))
            {
                free.Add(slot);
            }
            else if (safe)
            {
                Pending.Remove((shipId, slot));
                Locks.Release(key, slot, WaitingHolder);
                Write(ship, layout, slot, items);
                free.Add(slot);
            }
            else
            {
                Locks.TryAcquire(key, slot, WaitingHolder);
            }
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every($"StoolWindowServer.Settle.{shipId}", 1d,
                $"StoolWindowServer.Settle: ship {shipId}, {slots.Count} chests, force {force}, boat chest free " +
                $"{safe}, returns {free.Count} free, {Pending.Count} saves still waiting");
        }
        return free;
    }

    /// Saves that waited for the boat chest: written once nobody has it open (twice a second, and before the boat chest
    /// opens for somebody). Returns how many were written.
    internal static int SettleWaiting(ZDOID shipId)
    {
        string key = shipId.ToString();
        var waiting = Pending.Keys.Where(p => p.Ship == shipId && !WindowOpen(key, p.Slot)).Select(p => p.Slot)
            .ToList();
        int before = Pending.Count;
        List<int> free = waiting.Count > 0 ? Settle(shipId, waiting, false) : new List<int>();
        if (free.Count > 0)
        {
            TidyFreed(shipId, free);
            Rebalance(shipId);
        }

        int written = before - Pending.Count;
        if (RuleLog.IsOn())
        {
            ModLog.Every($"StoolWindowServer.SettleWaiting.{shipId}", SaveLogEvery,
                $"StoolWindowServer.SettleWaiting: ship {shipId}, {waiting.Count} waiting, returns {written} written");
        }
        return written;
    }

    /// True while a player's window holds the chest (its saves keep coming until it closes).
    private static bool WindowOpen(string key, int slot)
    {
        long holder = Locks.HolderOf(key, slot);
        bool open = holder != WaitingHolder && holder != LockBook.NoHolder;
        ModLog.Verbose($"StoolWindowServer.WindowOpen: slot {slot}, holder {holder}, returns {open}");
        return open;
    }

    /// Writes every save of the boat now, also those of windows still open (the boat breaks, the world is saved while
    /// nobody uses the boat chest, the stool sizes change). Returns how many were written.
    internal static int SettleShip(ZDO ship, bool force)
    {
        var slots = Pending.Keys.Where(p => p.Ship == ship.m_uid).Select(p => p.Slot).ToList();
        int before = Pending.Count;
        if (slots.Count > 0)
        {
            Settle(ship.m_uid, slots, force);
        }

        // a window that is still open keeps its lock and saves again; a waiting lock without a save goes
        foreach (int slot in slots.Where(s => !Pending.ContainsKey((ship.m_uid, s))))
        {
            Locks.Release(ship.m_uid.ToString(), slot, WaitingHolder);
        }

        int written = before - Pending.Count;
        if (RuleLog.IsOn())
        {
            ModLog.Every($"StoolWindowServer.SettleShip.{ship.m_uid}", SaveLogEvery,
                $"StoolWindowServer.SettleShip: ship {ship.m_uid}, force {force}, returns {written} written");
        }
        return written;
    }

    /// The world is saved: every save of a boat whose chest nobody has open goes into the boat first (D-043).
    internal static int SettleForWorldSave()
    {
        int written = 0;
        foreach (ZDOID shipId in Pending.Keys.Select(p => p.Ship).Distinct().ToList())
        {
            ZDO ship = ZDOMan.instance != null ? ZDOMan.instance.GetZDO(shipId) : null;
            written += ship != null ? SettleShip(ship, false) : 0;
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("StoolWindowServer.SettleForWorldSave", SaveLogEvery,
                $"StoolWindowServer.SettleForWorldSave: returns {written} written, {Pending.Count} still waiting");
        }
        return written;
    }
}
