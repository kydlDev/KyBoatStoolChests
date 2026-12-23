// StoolWindowServer.cs - server side of the stool windows (D-027 stages B and C): locks, reads, saves, live pushes.

using System;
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
internal static partial class StoolWindowServer
{
    /// Seconds between repeated debug lines of a chest's saves and writes.
    private const double SaveLogEvery = 2d;

    internal const string OpenMessage = "BoatStoolChests_Open";
    internal const string SaveMessage = "BoatStoolChests_Save";
    internal const string CloseMessage = "BoatStoolChests_Close";
    internal const string OpenedMessage = "BoatStoolChests_Opened";
    internal const string UpdateMessage = "BoatStoolChests_Update";
    internal const string CraftGoneMessage = "BoatStoolChests_CraftGone";
    internal const string CraftGoneAckMessage = "BoatStoolChests_CraftGoneAck";
    private const float MaxDistance = 60f;

    /// D-044: the longest a window waits for the players crafting from its chests to answer that they dropped them (a
    /// player who does not answer in time, or lags); usually the answers come after one network round trip.
    internal const float CraftGrace = 1.5f;

    /// Holder of a chest whose window closed while a player had the boat chest open: its save waits (D-043).
    internal const long WaitingHolder = -2;

    /// D-044: chests taken by a window whose items are not shown yet (crafting may still take from them).
    private static readonly HashSet<(ZDOID Ship, int Slot)> Granting = new();

    /// D-044: per chest, the players whose crafting had it and who have not answered yet that they dropped it.
    private static readonly Dictionary<(ZDOID Ship, int Slot), HashSet<long>> Awaiting = new();

    internal static readonly LockBook Locks = new();

    /// Peers that tests pretend to be: they are never seen as gone and get no network messages.
    internal static readonly HashSet<long> Pretended = new();

    private static readonly Dictionary<string, ZDOID> Ships = new();
    private static readonly Dictionary<long, (ZDOID Ship, int View)> Viewers = new();

    /// D-043 (user 2026-12-18): what a window saved, kept on the server and written into the boat once, when the window
    /// closes and nobody has the boat chest open (a write while it is open could replace that player's newest change,
    /// the game keeps one copy of the whole boat).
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
        else if (!ShipLayout.IsView(layout, view))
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
        else
        {
            // the chest is held by another player's window: the first text says so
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
        if (ShipLayout.Holds(layout, slot) && Locks.HolderOf(shipId.ToString(), slot) == peer &&
            !Busy(ship, slot) && Parses(items))
        {
            SlotSize room = slot == ship.GetInt(BoatSlots.ShownHash) ? layout.Sizes[0] : layout.Sizes[slot];
            if (Fits(items, room))
            {
                // D-043: kept until the window closes, then written once
                Pending[(ship.m_uid, slot)] = items;
                saved = true;
                if (RuleLog.IsOn())
                {
                    ModLog.Every($"StoolWindowServer.Save.{shipId}.{slot}", SaveLogEvery,
                        $"StoolWindowServer.Save: ship {shipId}, chest {slot}, {BoatSlots.Read(items).Count} stacks " +
                        $"kept until the window closes");
                }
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
            BoatSlots.WriteAll(ship, layout.Sizes, slots.ToArray());
        }
        else
        {
            ship.SetOwner(ZDOMan.GetSessionID());
            ship.Set(slot == shown ? ZDOVars.s_items : BoatSlots.SlotHash(slot),
                Fit(items, slot == shown ? layout.Sizes[0] : size));
            BoatSlots.Outrun(ship, $"chest {slot} saved");
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every($"StoolWindowServer.Write.{ship.m_uid}.{slot}", SaveLogEvery,
                $"StoolWindowServer.Write: ship {ship.m_uid}, chest {slot}, shown {shown}, " +
                $"{BoatSlots.Read(items).Count} stacks, revision {ship.DataRevision}");
        }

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

    /// The player closed the window: everything they held on the boat is free again.
    internal static void Close(long peer, ZDOID shipId)
    {
        int[] freed = Locks.ReleaseShip(shipId.ToString(), peer);
        Viewers.Remove(peer);
        List<int> free = Settle(shipId, freed.ToList(), false);
        TidyFreed(shipId, free);
        Rebalance(shipId);
        ModLog.Verbose($"StoolWindowServer.Close: peer {peer}, ship {shipId}, {freed.Length} chests freed, " +
                       $"{free.Count} written or unchanged");
    }

    /// True while a player has the mast overview of the ship open (nothing is tidied then, D-010).
    internal static bool HasOverview(ZDOID shipId)
    {
        bool open = Viewers.Values.Any(v => v.Ship == shipId && v.View == LockBook.MastView);
        if (RuleLog.IsOn())
        {
            ModLog.Every($"StoolWindowServer.HasOverview.{shipId}", RuleLog.DetailSeconds,
                $"StoolWindowServer.HasOverview: ship {shipId}, returns {open}");
        }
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

            if (RuleLog.IsOn())
            {
                ModLog.Every("StoolWindowServer.Tick", RuleLog.DetailSeconds,
                    $"StoolWindowServer.Tick: {Viewers.Count} windows open");
            }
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

        if (RuleLog.IsOn())
        {
            ModLog.Every("StoolWindowServer.ShownChanged", RuleLog.DetailSeconds,
                $"StoolWindowServer.ShownChanged: ship {ship.m_uid}");
        }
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
        ZDO player = SeatViews.PlayerZdo(peer);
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
            var slots = result.Sections.Select(s => s.Slot).ToList();
            Reserve(ship, slots, sender);
            ZNet.instance.StartCoroutine(ReplyLater(sender, ship, result, slots));
        }
        else
        {
            Reply(sender, ship, result);
        }

        ModLog.Verbose($"StoolWindowServer.OnOpen: sender {sender}, ok {result.Ok}");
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
