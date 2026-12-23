// StoolWindowServer.Craft.cs - chests leave every player's crafting before a window shows them (D-044, D-045).

using BoatStoolChests.Core;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using BoatStoolChests.Features.StoolChests.Domain;
using KydlCore.Common;
using UnityEngine;

namespace BoatStoolChests.Integrations.Valheim;

internal static partial class StoolWindowServer
{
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
        if (RuleLog.IsOn())
        {
            ModLog.Every($"StoolWindowServer.Reserve.{ship}", 1d,
                $"StoolWindowServer.Reserve: ship {ship}, chests {chests} taken from crafting, returns {told} told");
        }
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
        if (RuleLog.IsOn())
        {
            ModLog.Every($"StoolWindowServer.StillAwaited.{shipId}", 1d,
                $"StoolWindowServer.StillAwaited: ship {shipId}, {slots.Count} chests, returns {waiting}");
        }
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

        if (RuleLog.IsOn())
        {
            ModLog.Every($"StoolWindowServer.EndGrace.{shipId}", 1d,
                $"StoolWindowServer.EndGrace: ship {shipId}, waited {waited:0.000} s, {unanswered} players did not " +
                    $"answer");
        }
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

    /// D-044: a craft may take from the chest: nobody's window holds it, the asking player's own window does, its save
    /// waits, or the window that took it does not show its items yet.
    internal static bool CraftMayTake(ZDOID shipId, int slot, long peer)
    {
        long holder = Locks.HolderOf(shipId.ToString(), slot);
        bool may = holder == LockBook.NoHolder || holder == WaitingHolder || holder == peer ||
                   Granting.Contains((shipId, slot));
        ModLog.Verbose($"StoolWindowServer.CraftMayTake: ship {shipId}, chest {slot}, holder {holder}, returns {may}");
        return may;
    }
}
