// StoolWindowServer.cs - server side of the stool windows (D-027 stages B and C): locks, reads, saves, live pushes.

using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using BoatStoolChests.Core;
using BoatStoolChests.Features.StoolChests.Domain;
using KydlCore.Common;
using UnityEngine;

namespace BoatStoolChests.Integrations.Valheim;

/// <summary>
///     D-027 / D-028. A player with the mod opens a stool chest (or the mast overview) in a window on their own PC and
///     asks the server over KyRpc. The server keeps the chests: one holder per chest (<see cref="LockBook" />), every
///     change the window reports is written at once and recorded in the journal as legitimate (D-025). A holder whose
///     chest changed behind the window's back (a crafting mod, the boat chest) gets the new items pushed. The game's
///     own boat chest and this window never mix: a held chest refuses the vanilla view (VanillaChestViews) and a chest
///     the vanilla view shows while a player uses it is refused here. The overview takes every chest that is free.
/// </summary>
internal static class StoolWindowServer
{
    internal const string OpenMessage = "BoatStoolChests_Open";
    internal const string SaveMessage = "BoatStoolChests_Save";
    internal const string CloseMessage = "BoatStoolChests_Close";
    internal const string OpenedMessage = "BoatStoolChests_Opened";
    internal const string UpdateMessage = "BoatStoolChests_Update";
    internal const string CraftGoneMessage = "BoatStoolChests_CraftGone";
    internal const string CraftGoneAckMessage = "BoatStoolChests_CraftGoneAck";
    private const float MaxDistance = 60f;

    /// D-044: the longest a window waits for the players crafting from its chests to answer that they dropped them
    /// (a player who does not answer in time, or lags); usually the answers come after one network round trip.
    internal const float CraftGrace = 1.5f;

    /// D-044: chests taken by a window whose items are not shown yet (crafting may still take from them).
    private static readonly HashSet<(ZDOID Ship, int Slot)> Granting = new();

    /// D-044: per chest, the players whose crafting had it and who have not answered yet that they dropped it.
    private static readonly Dictionary<(ZDOID Ship, int Slot), HashSet<long>> Awaiting = new();

    internal static readonly LockBook Locks = new();

    /// Peers that tests pretend to be: they are never seen as gone and get no network messages.
    internal static readonly HashSet<long> Pretended = new();

    /// Holder of a chest whose window closed while a player had the boat chest open: its save waits (D-043).
    internal const long WaitingHolder = -2;

    private static readonly Dictionary<string, ZDOID> Ships = new();
    private static readonly Dictionary<long, (ZDOID Ship, int View)> Viewers = new();

    /// D-043 (user 2026-12-18): what a window saved, kept on the server and written into the boat once, when the
    /// window closes and nobody has the boat chest open (a write while it is open could replace that player's
    /// newest change, the game keeps one copy of the whole boat).
    private static readonly Dictionary<(ZDOID Ship, int Slot), byte[]> Pending = new();

    /// The window saves not written into a boat yet.
    internal static int PendingSaves => Pending.Count;

    /// The number of windows open on the server's books.
    internal static int OpenWindows => Viewers.Count;

    /// Registers the requests of the clients; called when the feature starts.
    internal static void Register()
    {
        bool open = KyRpc.Register(OpenMessage, OnOpen);
        bool save = KyRpc.Register(SaveMessage, OnSave);
        bool close = KyRpc.Register(CloseMessage, OnClose);
        bool ack = KyRpc.Register(CraftGoneAckMessage, OnGoneAck);
        ModLog.Verbose($"StoolWindowServer.Register: open {open}, save {save}, close {close}, ack {ack}");
    }

    /// A new world: locks and viewers belong to the old session.
    internal static void ResetForWorld()
    {
        int viewers = Viewers.Count;
        int pending = Pending.Count;
        Locks.Clear();
        Viewers.Clear();
        Ships.Clear();
        Pending.Clear();
        Granting.Clear();
        Awaiting.Clear();
        ModLog.Verbose($"StoolWindowServer.ResetForWorld: {viewers} viewers, {pending} unwritten saves forgotten");
    }

    /// Answers a request to open view (a chest slot, or -1 for the mast overview) of the ship.
    internal static WindowOpening Open(long peer, ZDOID shipId, int view)
    {
        ZDO ship = ZDOMan.instance != null ? ZDOMan.instance.GetZDO(shipId) : null;
        ShipLayout layout = ship != null ? VanillaChestViews.LayoutOf(ship) : null;
        WindowOpening result;
        if (!VanillaChestViews.Active || ZNet.instance == null || !ZNet.instance.IsServer())
        {
            result = WindowOpening.Refused("The server does not run the stool chests.");
        }
        else if (layout == null)
        {
            result = WindowOpening.Refused("This is not a boat with stool chests.");
        }
        else if (view != LockBook.MastView && (view < 1 || view >= layout.Sizes.Count))
        {
            result = WindowOpening.Refused($"The boat has no chest {view}.");
        }
        else if (!Near(peer, ship))
        {
            result = WindowOpening.Refused("You are too far from the boat.");
        }
        else
        {
            result = OpenChecked(peer, ship, layout, view);
        }

        ModLog.Verbose($"StoolWindowServer.Open: peer {peer}, ship {shipId}, view {view}, returns {result.Describe()}");
        return result;
    }

    private static WindowOpening OpenChecked(long peer, ZDO ship, ShipLayout layout, int view)
    {
        BoatLedger.Track(ship);
        string key = ship.m_uid.ToString();
        Ships[key] = ship.m_uid;
        WindowOpening result;
        if (VanillaChestViews.Blocked(ship, view))
        {
            result = WindowOpening.Refused("A chest of this boat lost items, an admin restores it first (F6).");
        }
        else
        {
            List<int> wanted = view == LockBook.MastView
                ? Enumerable.Range(0, layout.Sizes.Count).ToList()
                : new List<int> { view };
            foreach (int slot in wanted)
            {
                // D-043: a chest whose save waits opens with that save, the new window takes it over
                Locks.Release(key, slot, WaitingHolder);
            }

            var taken = wanted.Where(s => !Busy(ship, s) && Locks.TryAcquire(key, s, peer)).ToList();
            if (taken.Count == 0)
            {
                result = WindowOpening.Refused(Unavailable(ship, view));
            }
            else
            {
                Viewers[peer] = (ship.m_uid, view);
                result = WindowOpening.Shown(view, Sections(ship, layout, taken), wanted.Count - taken.Count);
            }
        }

        ModLog.Verbose($"StoolWindowServer.OpenChecked: peer {peer}, view {view}, returns {result.Describe()}");
        return result;
    }

    /// Why no chest of the wanted view could be taken.
    private static string Unavailable(ZDO ship, int view)
    {
        string text = "Another player uses this chest.";
        if (view == LockBook.MastView)
        {
            text = "Every chest of this boat is in use by other players.";
        }
        else if (Busy(ship, view))
        {
            text = "Another player has the boat chest open.";
        }

        ModLog.Verbose($"StoolWindowServer.Unavailable: view {view}, returns {text}");
        return text;
    }

    private static List<WindowSection> Sections(ZDO ship, ShipLayout layout, List<int> slots)
    {
        List<byte[]> bytes = SlotBytes(ship, layout);
        var sections = new List<WindowSection>();
        foreach (int slot in slots)
        {
            SlotSize size = layout.Sizes[slot];
            sections.Add(new WindowSection(slot, size.Width, size.Height, Fit(bytes[slot], size)));
        }

        ModLog.Verbose($"StoolWindowServer.Sections: returns {sections.Count} sections");
        return sections;
    }

    /// Saves the items of a chest the player holds; false when the player does not hold it or it is in use.
    internal static bool Save(long peer, ZDOID shipId, int slot, byte[] items)
    {
        ZDO ship = ZDOMan.instance != null ? ZDOMan.instance.GetZDO(shipId) : null;
        ShipLayout layout = ship != null ? VanillaChestViews.LayoutOf(ship) : null;
        bool saved = false;
        if (layout != null && slot >= 0 && slot < layout.Sizes.Count &&
            Locks.HolderOf(shipId.ToString(), slot) == peer && !Busy(ship, slot) && Parses(items))
        {
            SlotSize room = slot == ship.GetInt(BoatSlots.ShownHash) ? layout.Sizes[0] : layout.Sizes[slot];
            if (Fits(items, room))
            {
                // D-043: kept until the window closes, then written once
                Pending[(ship.m_uid, slot)] = items;
                saved = true;
                ModLog.Every($"StoolWindowServer.Save.{shipId}.{slot}", 2d,
                    $"StoolWindowServer.Save: ship {shipId}, chest {slot}, {BoatSlots.Read(items).Count} stacks " +
                    "kept until the window closes");
            }
            else
            {
                // a chest never grows: the intake is refused and the player' window goes back to what the chest holds
                ModLog.Warn($"StoolWindowServer.Save: peer {peer}, slot {slot} refused, the items do not fit " +
                            $"{room.Width}x{room.Height} cells");
                SendUpdate(peer, ship, layout, slot);
            }
        }

        ModLog.Verbose($"StoolWindowServer.Save: peer {peer}, ship {shipId}, slot {slot}, returns {saved}");
        return saved;
    }

    /// True when every stack sits inside the cells of the chest (a chest has no more cells than its size).
    private static bool Fits(byte[] items, SlotSize size)
    {
        bool fits = BoatSlots.Read(items).All(i => i.m_gridPos.x >= 0 && i.m_gridPos.x < size.Width &&
                                                   i.m_gridPos.y >= 0 && i.m_gridPos.y < size.Height);
        ModLog.Verbose($"StoolWindowServer.Fits: size {size.Width}x{size.Height}, returns {fits}");
        return fits;
    }

    private static void Write(ZDO ship, ShipLayout layout, int slot, byte[] items)
    {
        int shown = ship.GetInt(BoatSlots.ShownHash);
        SlotSize size = layout.Sizes[slot];
        if (shown == LockBook.MastView)
        {
            List<List<ItemDrop.ItemData>> slots = BoatSlots.ReadAll(ship, layout.Sizes);
            slots[slot] = BoatSlots.Read(Fit(items, size));
            BoatSlots.WriteAll(ship, layout.Sizes, slots);
        }
        else
        {
            ship.SetOwner(ZDOMan.GetSessionID());
            ship.Set(slot == shown ? ZDOVars.s_items : BoatSlots.SlotHash(slot),
                Fit(items, slot == shown ? layout.Sizes[0] : size));
            BoatSlots.Outrun(ship, $"chest {slot} saved");
        }

        ModLog.Every($"StoolWindowServer.Write.{ship.m_uid}.{slot}", 2d,
            $"StoolWindowServer.Write: ship {ship.m_uid}, chest {slot}, shown {shown}, " +
            $"{BoatSlots.Read(items).Count} stacks, revision {ship.DataRevision}");

        if (slot == shown)
        {
            BoatLedger.ConfirmShown(ship);
        }
        else
        {
            BoatLedger.Confirm(ship, new[] { slot });
        }

        ModLog.Verbose($"StoolWindowServer.Write: ship {ship.m_uid}, slot {slot}, shown {shown}");
    }

    /// Server code changed a chest: stored, and whoever has it open gets the new content.
    /// D-043: a chest a window holds, whose save waits, or while a player has the boat chest open keeps the change
    /// with the waiting saves (written on close / when the boat chest is free); otherwise it goes into the boat now.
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
        ModLog.Every($"StoolWindowServer.Store.{ship.m_uid}.{slot}", 2d,
            $"StoolWindowServer.Store: ship {ship.m_uid}, chest {slot}, {BoatSlots.Read(items).Count} stacks, " +
            $"held {held}, waits {waits}");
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
        ModLog.Verbose($"StoolWindowServer.Current: ship {ship.m_uid}, chest {slot}, waiting save {waiting}, " +
                       $"returns {bytes?.Length ?? 0} bytes");
        return bytes;
    }

    /// The player closed the window: everything they held on the boat is free again.
    internal static void Close(long peer, ZDOID shipId)
    {
        List<int> freed = Locks.ReleaseShip(shipId.ToString(), peer);
        Viewers.Remove(peer);
        List<int> free = Settle(shipId, freed, false);
        TidyFreed(shipId, free);
        Rebalance(shipId);
        ModLog.Verbose($"StoolWindowServer.Close: peer {peer}, ship {shipId}, {freed.Count} chests freed, " +
                       $"{free.Count} written or unchanged");
    }

    /// D-043: the saves of the closed chests go into the boat now; while a player has the boat chest open (or the
    /// boat is unknown) they wait under <see cref="WaitingHolder" />, so nobody opens or crafts from the old items.
    /// <paramref name="force" /> writes even then (the boat breaks, the world is saved, the sizes change). Returns
    /// the chests that are free now.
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

        ModLog.Every($"StoolWindowServer.Settle.{shipId}", 1d,
            $"StoolWindowServer.Settle: ship {shipId}, {slots.Count} chests, force {force}, boat chest free {safe}, " +
            $"returns {free.Count} free, {Pending.Count} saves still waiting");
        return free;
    }

    /// Saves that waited for the boat chest: written once nobody has it open (twice a second, and before the boat
    /// chest opens for somebody). Returns how many were written.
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
        ModLog.Every($"StoolWindowServer.SettleWaiting.{shipId}", 2d,
            $"StoolWindowServer.SettleWaiting: ship {shipId}, {waiting.Count} waiting, returns {written} written");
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

    /// Writes every save of the boat now, also those of windows still open (the boat breaks, the world is saved
    /// while nobody uses the boat chest, the stool sizes change). Returns how many were written.
    internal static int SettleShip(ZDO ship, bool force)
    {
        List<int> slots = Pending.Keys.Where(p => p.Ship == ship.m_uid).Select(p => p.Slot).ToList();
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
        ModLog.Every($"StoolWindowServer.SettleShip.{ship.m_uid}", 2d,
            $"StoolWindowServer.SettleShip: ship {ship.m_uid}, force {force}, returns {written} written");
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

        ModLog.Every("StoolWindowServer.SettleForWorldSave", 2d,
            $"StoolWindowServer.SettleForWorldSave: returns {written} written, {Pending.Count} still waiting");
        return written;
    }

    /// True while a player has the mast overview of the ship open (nothing is tidied then, D-010).
    internal static bool HasOverview(ZDOID shipId)
    {
        bool open = Viewers.Values.Any(v => v.Ship == shipId && v.View == LockBook.MastView);
        ModLog.Every($"StoolWindowServer.HasOverview.{shipId}", RuleLog.DetailSeconds,
            $"StoolWindowServer.HasOverview: ship {shipId}, returns {open}");
        return open;
    }

    /// D-010: the chests just freed are tidied, unless an overview of the boat is still open (it takes them over).
    private static void TidyFreed(ZDOID shipId, List<int> freed)
    {
        ZDO ship = ZDOMan.instance != null ? ZDOMan.instance.GetZDO(shipId) : null;
        ShipLayout layout = ship != null ? VanillaChestViews.LayoutOf(ship) : null;
        int tidied = 0;
        if (layout != null && !HasOverview(shipId))
        {
            tidied = freed.Count(slot => !Busy(ship, slot) && ChestTidier.Tidy(ship, layout, slot));
        }

        ModLog.Verbose($"StoolWindowServer.TidyFreed: ship {shipId}, {freed.Count} freed, returns {tidied} tidied");
    }

    /// Twice a second: chests held by players who left are freed, and overviews take over what is free now.
    internal static void Tick(ICollection<long> connected)
    {
        if (Locks.HasAny || Viewers.Count > 0 || Pending.Count > 0)
        {
            HashSet<long> alive = new(connected.Concat(Pretended)) { WaitingHolder };
            foreach (long gone in Viewers.Keys.Where(p => !alive.Contains(p)).ToList())
            {
                Close(gone, Viewers[gone].Ship);
            }

            Locks.ReleaseGone(alive);

            foreach (ZDOID ship in Viewers.Values.Select(v => v.Ship).Distinct().ToList())
            {
                Rebalance(ship);
            }

            foreach (ZDOID ship in Pending.Keys.Select(p => p.Ship).Distinct().ToList())
            {
                SettleWaiting(ship);
            }

            ModLog.Every("StoolWindowServer.Tick", RuleLog.DetailSeconds,
                $"StoolWindowServer.Tick: {Viewers.Count} windows open");
        }
    }

    /// The shown chest of the boat changed behind the windows' backs (a crafting mod, a vanilla player): holders of the
    /// chest get the new items.
    internal static void ShownChanged(ZDO ship)
    {
        ShipLayout layout = VanillaChestViews.LayoutOf(ship);
        if (layout != null && Viewers.Any(v => v.Value.Ship == ship.m_uid))
        {
            int shown = ship.GetInt(BoatSlots.ShownHash);
            IEnumerable<int> changed = shown == LockBook.MastView
                ? Enumerable.Range(0, layout.Sizes.Count)
                : new[] { shown };
            foreach (int slot in changed)
            {
                PushToHolders(ship, layout, slot, LockBook.NoHolder);
            }
        }

        ModLog.Every("StoolWindowServer.ShownChanged", RuleLog.DetailSeconds,
            $"StoolWindowServer.ShownChanged: ship {ship.m_uid}");
    }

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
                var slots = new List<int>();
                for (int slot = 0; slot < layout.Sizes.Count; slot++)
                {
                    if (Locks.HolderOf(key, slot) == LockBook.NoHolder && !Busy(ship, slot) &&
                        Locks.TryAcquire(key, slot, viewer))
                    {
                        slots.Add(slot);
                    }
                }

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

    /// The saved items, laid out again when some sit beyond the chest's width or rows (the boat chest and the stools
    /// differ, and items added by code land in the bottom row of a bigger grid): the window must not grow rows.
    private static byte[] Fit(byte[] bytes, SlotSize size)
    {
        List<ItemDrop.ItemData> items = BoatSlots.Read(bytes);
        byte[] fitted = bytes != null && items.All(i => i.m_gridPos.x < size.Width && i.m_gridPos.y < size.Height)
            ? bytes
            : BoatSlots.Layout(items, new[] { size })[0];
        ModLog.Verbose($"StoolWindowServer.Fit: {items.Count} stacks, returns {fitted.Length} bytes");
        return fitted;
    }

    private static bool Parses(byte[] items)
    {
        bool ok = items != null;
        if (ok)
        {
            try
            {
                BoatSlots.Read(items);
            }
            catch (Exception e)
            {
                ok = false;
                ModLog.Warn($"StoolWindowServer.Parses: the items do not load ({e.GetType().Name}: {e.Message})");
            }
        }

        ModLog.Verbose($"StoolWindowServer.Parses: returns {ok}");
        return ok;
    }

    /// A player uses the boat chest right now and the chest is the one it shows.
    internal static bool Busy(ZDO ship, int slot)
    {
        int shown = ship.GetInt(BoatSlots.ShownHash);
        bool busy = ship.GetInt(ZDOVars.s_inUse) == 1 && (slot == shown || shown == LockBook.MastView);
        ModLog.Verbose($"StoolWindowServer.Busy: ship {ship.m_uid}, slot {slot}, returns {busy}");
        return busy;
    }

    private static bool Near(long peer, ZDO ship)
    {
        ZDO player = VanillaChestViews.PlayerZdo(peer);
        bool near = Pretended.Contains(peer) ||
                    (player != null && Vector3.Distance(player.GetPosition(), ship.GetPosition()) <= MaxDistance);
        ModLog.Verbose($"StoolWindowServer.Near: peer {peer}, returns {near}");
        return near;
    }

    private static void OnOpen(long sender, ZPackage package)
    {
        ZDOID ship = package.ReadZDOID();
        int view = package.ReadInt();
        WindowOpening result = Open(sender, ship, view);
        if (result.Ok && ZNet.instance != null)
        {
            // D-044: crafting loses the chests first, the window gets them after the grace
            List<int> slots = result.Sections.Select(s => s.Slot).ToList();
            Reserve(ship, slots, sender);
            ZNet.instance.StartCoroutine(ReplyLater(sender, ship, result, slots));
        }
        else
        {
            Reply(sender, ship, result);
        }

        ModLog.Verbose($"StoolWindowServer.OnOpen: sender {sender}, ok {result.Ok}");
    }

    /// D-044: the players whose crafting was offered these chests lately drop them now and answer (this game's own
    /// crafting, when it hosts, drops them at once); the window waits only for those answers. Until then a craft may
    /// still take from the chests. Returns how many players were told.
    private static int Reserve(ZDOID ship, List<int> slots, long opener)
    {
        long self = ZDOMan.GetSessionID();
        var crafters = new HashSet<long>();
        foreach (int slot in slots)
        {
            Granting.Add((ship, slot));
            var waiting = new HashSet<long>(CraftChestServer.CraftersOf(ship, slot)
                .Where(p => p != opener && p != self));
            Awaiting[(ship, slot)] = waiting;
            crafters.UnionWith(waiting);
        }

        var package = new ZPackage();
        package.Write(ship);
        package.Write(slots.Count);
        slots.ForEach(package.Write);
        int told = crafters.Count(peer => KyRpc.ToPeer(peer, CraftGoneMessage, package));
        if (CraftChestProxies.Instance != null)
        {
            CraftChestProxies.Instance.Gone(ship, slots);
        }

        string chests = string.Join(" ", slots);
        ModLog.Every($"StoolWindowServer.Reserve.{ship}", 1d,
            $"StoolWindowServer.Reserve: ship {ship}, chests {chests} taken from crafting, returns {told} told");
        return told;
    }

    /// D-044: after the grace the window gets the chests it still holds, with whatever crafting took meanwhile.
    private static IEnumerator ReplyLater(long sender, ZDOID shipId, WindowOpening first, List<int> slots)
    {
        float started = Time.time;
        while (Time.time - started < CraftGrace && StillAwaited(shipId, slots))
        {
            yield return null;
        }

        EndGrace(shipId, slots, Time.time - started);
        ZDO ship = ZDOMan.instance != null ? ZDOMan.instance.GetZDO(shipId) : null;
        ShipLayout layout = ship != null ? VanillaChestViews.LayoutOf(ship) : null;
        var held = slots.Where(s => Locks.HolderOf(shipId.ToString(), s) == sender).ToList();
        if (layout != null && held.Count > 0)
        {
            Reply(sender, shipId, WindowOpening.Shown(first.View, Sections(ship, layout, held), first.Skipped));
        }

        ModLog.Verbose($"StoolWindowServer.ReplyLater: sender {sender}, {held.Count} of {slots.Count} still held");
    }

    /// D-044: an overview gets the chests it took over after the grace, with whatever crafting took meanwhile.
    private static IEnumerator UpdateLater(long viewer, ZDOID shipId, List<int> slots)
    {
        float started = Time.time;
        while (Time.time - started < CraftGrace && StillAwaited(shipId, slots))
        {
            yield return null;
        }

        EndGrace(shipId, slots, Time.time - started);
        ZDO ship = ZDOMan.instance != null ? ZDOMan.instance.GetZDO(shipId) : null;
        ShipLayout layout = ship != null ? VanillaChestViews.LayoutOf(ship) : null;
        var held = slots.Where(s => Locks.HolderOf(shipId.ToString(), s) == viewer).ToList();
        if (layout != null)
        {
            held.ForEach(s => SendUpdate(viewer, ship, layout, s));
        }

        ModLog.Verbose($"StoolWindowServer.UpdateLater: viewer {viewer}, {held.Count} of {slots.Count} still held");
    }

    /// D-044: true while a player whose crafting had one of the chests has not answered that it dropped it.
    private static bool StillAwaited(ZDOID shipId, List<int> slots)
    {
        bool waiting = slots.Any(s => Awaiting.TryGetValue((shipId, s), out HashSet<long> peers) && peers.Count > 0);
        ModLog.Every($"StoolWindowServer.StillAwaited.{shipId}", 1d,
            $"StoolWindowServer.StillAwaited: ship {shipId}, {slots.Count} chests, returns {waiting}");
        return waiting;
    }

    /// D-044: crafting may no longer take from the chests; the time the window waited goes into the log.
    private static void EndGrace(ZDOID shipId, List<int> slots, float waited)
    {
        int unanswered = slots.Sum(s => Awaiting.TryGetValue((shipId, s), out HashSet<long> p) ? p.Count : 0);
        foreach (int slot in slots)
        {
            Granting.Remove((shipId, slot));
            Awaiting.Remove((shipId, slot));
        }

        ModLog.Every($"StoolWindowServer.EndGrace.{shipId}", 1d,
            $"StoolWindowServer.EndGrace: ship {shipId}, waited {waited:0.000} s, {unanswered} players did not answer");
    }

    /// D-044: a player's crafting dropped the chests: it no longer holds up the window.
    private static void OnGoneAck(long sender, ZPackage package)
    {
        ZDOID ship = package.ReadZDOID();
        int count = package.ReadInt();
        int answered = 0;
        for (int i = 0; i < count; i++)
        {
            int slot = package.ReadInt();
            if (Awaiting.TryGetValue((ship, slot), out HashSet<long> peers) && peers.Remove(sender))
            {
                answered++;
            }
        }

        ModLog.Verbose($"StoolWindowServer.OnGoneAck: sender {sender}, ship {ship}, {answered} of {count} answered");
    }

    /// D-044: a craft may take from the chest: nobody's window holds it, the asking player's own window does, its
    /// save waits, or the window that took it does not show its items yet.
    internal static bool CraftMayTake(ZDOID shipId, int slot, long peer)
    {
        long holder = Locks.HolderOf(shipId.ToString(), slot);
        bool may = holder == LockBook.NoHolder || holder == WaitingHolder || holder == peer ||
                   Granting.Contains((shipId, slot));
        ModLog.Verbose($"StoolWindowServer.CraftMayTake: ship {shipId}, chest {slot}, holder {holder}, returns {may}");
        return may;
    }

    private static void Reply(long sender, ZDOID ship, WindowOpening result)
    {
        var reply = new ZPackage();
        reply.Write(ship);
        reply.Write(result.Ok);
        reply.Write(result.Reason);
        reply.Write(result.View);
        reply.Write(result.Skipped);
        reply.Write(result.Sections.Count);
        foreach (WindowSection section in result.Sections)
        {
            reply.Write(section.Slot);
            reply.Write(section.Width);
            reply.Write(section.Height);
            reply.Write(section.Items);
        }

        KyRpc.ToPeer(sender, OpenedMessage, reply);
        ModLog.Verbose($"StoolWindowServer.Reply: sender {sender}, answered {result.Describe()}");
    }

    private static void OnSave(long sender, ZPackage package)
    {
        ZDOID ship = package.ReadZDOID();
        int slot = package.ReadInt();
        byte[] items = package.ReadByteArray();
        bool saved = Save(sender, ship, slot, items);
        ModLog.Verbose($"StoolWindowServer.OnSave: sender {sender}, slot {slot}, returns {saved}");
    }

    private static void OnClose(long sender, ZPackage package)
    {
        Close(sender, package.ReadZDOID());
        ModLog.Verbose($"StoolWindowServer.OnClose: sender {sender}");
    }
}

/// <summary>The server's answer to a request to open a window.</summary>
internal sealed class WindowOpening
{
    private WindowOpening(bool ok, string reason, int view, List<WindowSection> sections, int skipped)
    {
        Ok = ok;
        Reason = reason;
        View = view;
        Sections = sections;
        Skipped = skipped;
        ModLog.Every("WindowOpening.ctor", 1f, $"ok {ok}, view {view}, returns {sections.Count} sections");
    }

    internal bool Ok { get; }
    internal string Reason { get; }
    internal int View { get; }
    internal List<WindowSection> Sections { get; }

    /// Chests the player asked for that another player holds or uses (not in the window).
    internal int Skipped { get; }

    internal static WindowOpening Refused(string reason)
    {
        var refused = new WindowOpening(false, reason, 0, new List<WindowSection>(), 0);
        ModLog.Verbose($"WindowOpening.Refused: returns {refused.Describe()}");
        return refused;
    }

    internal static WindowOpening Shown(int view, List<WindowSection> sections, int skipped)
    {
        var shown = new WindowOpening(true, string.Empty, view, sections, skipped);
        ModLog.Verbose($"WindowOpening.Shown: returns {shown.Describe()}");
        return shown;
    }

    internal string Describe()
    {
        string slots = string.Join(",", Sections.Select(s => s.Slot));
        string text = Ok
            ? $"shown view {View}, {Sections.Count} sections (slots {slots}), {Skipped} skipped"
            : $"refused: {Reason}";
        ModLog.Every("WindowOpening.Describe", 1f, $"returns {text}");
        return text;
    }
}

/// <summary>One chest of an opened window: size and items.</summary>
internal readonly struct WindowSection
{
    internal WindowSection(int slot, int width, int height, byte[] items)
    {
        Slot = slot;
        Width = width;
        Height = height;
        Items = items;
        ModLog.Every("WindowSection.ctor", 1f, $"slot {slot}, returns {width}x{height}, {items.Length} bytes");
    }

    internal int Slot { get; }
    internal int Width { get; }
    internal int Height { get; }
    internal byte[] Items { get; }
}
