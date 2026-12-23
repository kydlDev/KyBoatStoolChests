// CraftChestProxies.cs - client side of crafting from stool chests: keeps the hidden containers current (D-033).

using System.Collections.Generic;
using System.Linq;
using KyBoatStoolChests.Configuration;
using KyBoatStoolChests.Core;
using KydlCore.Common;
using UnityEngine;

namespace KyBoatStoolChests.Integrations.Valheim;

/// <summary>
///     D-033. While the option is on, every stool chest the server offers is put into a hidden container that only this
///     PC has and that is handed to AzuCraftyBoxes. When the crafting mod takes items out of it, the difference is sent
///     to the server, which removes it from the real chest.
/// </summary>
internal sealed class CraftChestProxies : MonoBehaviour
{
    private const float Interval = 0.5f;

    /// D-044: chests a window took, until when an older list of the server may not bring them back.
    private readonly Dictionary<(ZDOID, int), float> _gone = new();

    private readonly Dictionary<(ZDOID, int), CraftProxy> _proxies = new();

    private float _next;

    internal static CraftChestProxies Instance { get; private set; }

    internal int Count => _proxies.Count;

    private void Awake()
    {
        Instance = this;
        bool registered = KyRpc.Register(CraftChestServer.ChestsMessage, OnChests);
        bool gone = KyRpc.Register(StoolWindowServer.CraftGoneMessage, OnGone);
        ModLog.Verbose($"CraftChestProxies.Awake: registered {registered}, gone {gone}");
    }

    private void Update()
    {
        bool on = ModSettings.StoolCraftingOn && AzuBoxes.Present;
        foreach (CraftProxy proxy in _proxies.Values)
        {
            proxy.Follow();
        }

        if (Time.time >= _next && Player.m_localPlayer != null)
        {
            _next = Time.time + Interval;
            if (on)
            {
                Ask();
            }
            else
            {
                Clear();
            }
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("CraftChestProxies.Update", LogEvery.Slow,
                $"CraftChestProxies.Update: on {on}, {_proxies.Count} chests");
        }
    }

    private void OnDestroy()
    {
        Clear();
        Instance = null;
        ModLog.Verbose($"CraftChestProxies.OnDestroy: left {_proxies.Count}");
    }

    /// D-044: a window took these chests; the crafting mod stops seeing them at once (a list the server sent before is
    /// not believed for them until the grace is over).
    internal int Gone(ZDOID ship, IReadOnlyCollection<int> slots)
    {
        int removed = 0;
        foreach (int slot in slots)
        {
            _gone[(ship, slot)] = Time.time + StoolWindowServer.CraftGrace + 1f;
            if (_proxies.TryGetValue((ship, slot), out CraftProxy proxy))
            {
                proxy.Remove();
                _proxies.Remove((ship, slot));
                removed++;
            }
        }

        string chests = string.Join(" ", slots);
        if (RuleLog.IsOn())
        {
            ModLog.Every("CraftChestProxies.Gone", LogEvery.Often,
                $"CraftChestProxies.Gone: ship {ship}, chests {chests}, returns {removed} removed");
        }

        return removed;
    }

    private void OnGone(long sender, ZPackage package)
    {
        ZDOID ship = package.ReadZDOID();
        int count = package.ReadInt();
        var slots = new List<int>();
        for (int i = 0; i < count; i++)
        {
            slots.Add(package.ReadInt());
        }

        int removed = Gone(ship, slots);
        // D-044: the answer comes after every craft this PC sent before (one player's messages stay in order)
        var answer = new ZPackage();
        answer.Write(ship);
        answer.Write(slots.Count);
        slots.ForEach(answer.Write);
        bool sent = KyRpc.ToServer(StoolWindowServer.CraftGoneAckMessage, answer);
        ModLog.Verbose($"CraftChestProxies.OnGone: from {sender}, {count} chests, {removed} removed, answered {sent}");
    }

    private bool StillGone((ZDOID, int) chest)
    {
        bool gone = _gone.TryGetValue(chest, out float until) && Time.time < until;
        if (!gone)
        {
            _gone.Remove(chest);
        }

        ModLog.Verbose($"CraftChestProxies.StillGone: chest {chest}, returns {gone}");
        return gone;
    }

    private void Ask()
    {
        Vector3 at = Player.m_localPlayer.transform.position;
        var ships = Ship.Instances.OfType<Ship>()
            .Where(s => Vector3.Distance(s.transform.position, at) <= CraftChestServer.Range)
            .Select(s => s.GetComponent<ZNetView>()?.GetZDO()).Where(z => z != null).Select(z => z.m_uid).ToList();
        if (ships.Count == 0)
        {
            Clear();
        }
        else
        {
            var package = new ZPackage();
            package.Write(ships.Count);
            ships.ForEach(package.Write);
            KyRpc.ToServer(CraftChestServer.ListMessage, package);
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("CraftChestProxies.Ask", LogEvery.Slow, $"CraftChestProxies.Ask: {ships.Count} ships near");
        }
    }

    private void OnChests(long sender, ZPackage package)
    {
        var offered = new HashSet<(ZDOID, int)>();
        int count = package.ReadInt();
        for (int i = 0; i < count; i++)
        {
            ZDOID ship = package.ReadZDOID();
            int slot = package.ReadInt();
            int width = package.ReadInt();
            int height = package.ReadInt();
            byte[] items = package.ReadByteArray();
            if (ModSettings.StoolCraftingOn && AzuBoxes.Present && !StillGone((ship, slot)))
            {
                offered.Add((ship, slot));
                CraftProxy proxy = _proxies.TryGetValue((ship, slot), out CraftProxy known)
                    ? known
                    : CraftProxy.Create(ship, slot, width, height);
                if (proxy != null)
                {
                    _proxies[(ship, slot)] = proxy;
                    proxy.Show(items);
                }
            }
        }

        foreach ((ZDOID, int) gone in _proxies.Keys.Where(k => !offered.Contains(k)).ToList())
        {
            _proxies[gone].Remove();
            _proxies.Remove(gone);
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("CraftChestProxies.OnChests", LogEvery.Slow,
                $"CraftChestProxies.OnChests: from {sender}, {count} offered, {_proxies.Count} kept");
        }
    }

    private void Clear()
    {
        int removed = _proxies.Count;
        foreach (CraftProxy proxy in _proxies.Values)
        {
            proxy.Remove();
        }

        _proxies.Clear();
        if (removed > 0)
        {
            ModLog.Verbose($"CraftChestProxies.Clear: {removed} chests removed");
        }
    }
}
