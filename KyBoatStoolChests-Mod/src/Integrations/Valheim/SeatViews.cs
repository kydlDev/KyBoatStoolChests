// SeatViews.cs - which chest view a player gets from the seat they sit on, or sat on a moment ago (D-022, D-023).

using System.Collections.Generic;
using System.Linq;
using KyBoatStoolChests.Features.StoolChests.Domain;
using KydlCore.Common;
using UnityEngine;

namespace KyBoatStoolChests.Integrations.Valheim;

/// <summary>
///     The seat side of idea S1: the view (k + 1 stool k, -1 mast) a player sees in the boat chest comes from the seat
///     the player sits on, else from the seat left less than a minute ago (D-023), or from a test that forced it.
/// </summary>
internal static class SeatViews
{
    private static readonly Dictionary<long, int> Forced = new();
    private static readonly Dictionary<long, SeatMemory> Remembered = new();

    /// Test hook support: the next opens of this player get this view (0 boat, k + 1 stool k, -1 mast).
    internal static void Force(long peer, int view)
    {
        Forced[peer] = view;
        ModLog.Verbose($"SeatViews.Force: peer {peer} gets view {view}");
    }

    /// Test hook support: forget every forced view.
    internal static void ClearForced()
    {
        int count = Forced.Count;
        Forced.Clear();
        ModLog.Verbose($"SeatViews.ClearForced: {count} forced views removed");
    }

    /// A new world (or relog): remembered seats hold ship ids of the old session; forget them.
    internal static int Forget()
    {
        int forgotten = Remembered.Count;
        Remembered.Clear();
        ModLog.Verbose($"SeatViews.Forget: returns {forgotten} remembered seats forgotten");
        return forgotten;
    }

    /// The view the sender should see: forced by a test, else the seat now, else the seat left less than a minute ago.
    internal static int ViewFor(long sender, ZDO ship, ShipLayout layout)
    {
        int view;
        if (Forced.TryGetValue(sender, out int forced))
        {
            view = forced;
        }
        else
        {
            int seated = SeatView(PlayerZdo(sender), ship, layout);
            bool known = Remembered.TryGetValue(sender, out SeatMemory memory) && memory.Ship == ship.m_uid;
            view = ViewChoice.Pick(seated, known ? memory.View : ViewChoice.NoView,
                known ? Time.time - memory.Time : -1f);
            Remembered.Remove(sender);
        }

        ModLog.Verbose($"SeatViews.ViewFor: sender {sender}, returns view {view}");
        return view;
    }

    /// The seat view (k + 1 stool k, -1 mast) of the player on this ship; ViewChoice.NoView when not seated on it.
    internal static int SeatView(ZDO player, ZDO ship, ShipLayout layout)
    {
        int view = ViewChoice.NoView;
        bool known = player != null && ship != null && layout != null;
        if (known && layout.SitHashes.Any(h => player.GetInt(h) == 1) &&
            player.GetConnectionZDOID(ZDOExtraData.ConnectionType.SyncTransform) == ship.m_uid)
        {
            Vector3 at = player.GetVec3(ZDOVars.s_relPosHash, Vector3.zero);
            int seat = SeatRules.Pick(new Point(at.x, at.y, at.z), layout.Stools, layout.Masts);
            if (seat != SeatRules.None)
            {
                view = seat == SeatRules.Mast ? BoatSlots.ShowsMast : seat + 1;
            }
        }

        ModLog.Verbose($"SeatViews.SeatView: returns {view}");
        return view;
    }

    /// SeatWatcher saw the player on a seat of the ship (refreshed while seated, so the age counts from standing up).
    internal static void RememberSeat(long peer, ZDOID ship, int view)
    {
        Remembered[peer] = new SeatMemory(ship, view, Time.time);
        ModLog.Verbose($"SeatViews.RememberSeat: peer {peer}, ship {ship}, view {view}");
    }

    /// The player object of the sender (the host's own player, or a connected peer's character).
    internal static ZDO PlayerZdo(long sender)
    {
        ZDO zdo = null;
        if (sender == ZDOMan.GetSessionID() && Player.m_localPlayer != null)
        {
            zdo = Player.m_localPlayer.GetComponent<ZNetView>()?.GetZDO();
        }
        else
        {
            ZNetPeer peer = ZNet.instance.GetPeer(sender);
            zdo = peer != null ? ZDOMan.instance.GetZDO(peer.m_characterID) : null;
        }

        string found = zdo != null ? zdo.m_uid.ToString() : "none";
        ModLog.Verbose($"SeatViews.PlayerZdo: sender {sender}, returns {found}");
        return zdo;
    }
}

/// <summary>The last seat a player was seen on: ship, view and time (D-023).</summary>
internal readonly record struct SeatMemory
{
    internal SeatMemory(ZDOID ship, int view, float time)
    {
        Ship = ship;
        View = view;
        Time = time;
        ModLog.Verbose($"SeatMemory: ship {ship}, view {view}, time {time}");
    }

    internal ZDOID Ship { get; }
    internal int View { get; }
    internal float Time { get; }
}
