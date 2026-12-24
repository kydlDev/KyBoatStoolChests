// BoatAdmin.cs - the admin actions of the F6 page, sent to the server with KydlCore KyRpc (D-024, D-025).

using System.Collections.Generic;
using System.Linq;
using KyBoatStoolChests.Core;
using KydlCore.Common;

namespace KyBoatStoolChests.Integrations.Valheim;

/// <summary>
///     D-024 / D-025: the mod has no console commands; what an admin may do is a control on the F6 page. A control
///     sends a KydlCore KyRpc message to the server, the server checks that the sender is an admin (or the host) and
///     answers. Restore gives back only items a hidden chest lost (BoatLedger.Glitched; the shown chest may be changed
///     by windows and crafting mods), so items a player took into the inventory can never be duplicated; the page shows
///     the button only while the server reports such chests.
/// </summary>
internal static class BoatAdmin
{
    internal const string RestoreRpc = "KyBoatStoolChests_Restore";
    internal const string CheckRpc = "KyBoatStoolChests_Check";
    internal const string ResultRpc = "KyBoatStoolChests_AdminResult";
    internal const string CheckResultRpc = "KyBoatStoolChests_CheckResult";

    /// The last answer of the server, shown on the F6 page.
    internal static string LastResult { get; private set; } = string.Empty;

    /// Chests of the boat the admin is on that can be restored (-1 = not asked yet / not an admin).
    internal static int Restorable { get; private set; } = -1;

    /// Registers the messages with KydlCore (feature Start); true when all are known.
    internal static bool Register()
    {
        bool restore = KyRpc.Register(RestoreRpc, OnRestore);
        bool check = KyRpc.Register(CheckRpc, OnCheck);
        bool result = KyRpc.Register(ResultRpc, OnResult);
        bool checkResult = KyRpc.Register(CheckResultRpc, OnCheckResult);
        bool ok = restore && check && result && checkResult;
        ModLog.Verbose($"BoatAdmin.Register: returns {ok}");
        return ok;
    }

    /// Client: asks the server to restore the boat the local player is on.
    internal static bool SendRestore()
    {
        bool sent = SendForLocalShip(RestoreRpc);
        LastResult = Loc.T(sent ? "kyboatstoolchests_admin_asked" : "kyboatstoolchests_admin_stand");
        ModLog.Verbose($"BoatAdmin.SendRestore: returns {sent}");
        return sent;
    }

    /// Client: asks the server how many chests of the local player's boat can be restored (the page, every 2 s).
    internal static bool SendCheck()
    {
        bool sent = SendForLocalShip(CheckRpc);
        if (!sent)
        {
            Restorable = -1;
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("BoatAdmin.SendCheck", LogEvery.Normal,
                $"BoatAdmin.SendCheck: returns {sent}, restorable {Restorable}");
        }

        return sent;
    }

    private static bool SendForLocalShip(string rpc)
    {
        var ship = Ship.GetLocalShip();
        ZDO zdo = ship != null ? ship.GetComponent<ZNetView>()?.GetZDO() : null;
        bool sent = false;
        if (zdo != null)
        {
            var package = new ZPackage();
            package.Write(zdo.m_uid);
            sent = KyRpc.ToServer(rpc, package);
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every($"BoatAdmin.SendForLocalShip.{rpc}", LogEvery.Normal,
                $"BoatAdmin.SendForLocalShip: {rpc}, returns {sent}");
        }

        return sent;
    }

    private static void OnRestore(long sender, ZPackage package)
    {
        string result = "kyboatstoolchests_admin_only";
        if (KyRpc.IsServer && KyAdmin.IsAdmin(sender))
        {
            ZDO ship = ZDOMan.instance.GetZDO(package.ReadZDOID());
            result = ship != null ? Restore(ship) : "kyboatstoolchests_admin_unknown";
        }

        var answer = new ZPackage();
        answer.Write(result);
        KyRpc.ToPeer(sender, ResultRpc, answer);
        ModLog.Verbose($"BoatAdmin.OnRestore: sender {sender}, {result}");
    }

    private static void OnCheck(long sender, ZPackage package)
    {
        int count = -1;
        if (KyRpc.IsServer && KyAdmin.IsAdmin(sender))
        {
            ZDO ship = ZDOMan.instance.GetZDO(package.ReadZDOID());
            if (ship != null && VanillaChestViews.LayoutOf(ship) != null)
            {
                BoatLedger.Track(ship);
                count = BoatLedger.Glitched(ship).Count;
            }
        }

        var answer = new ZPackage();
        answer.Write(count);
        KyRpc.ToPeer(sender, CheckResultRpc, answer);
        if (RuleLog.IsOn())
        {
            ModLog.Every($"BoatAdmin.OnCheck.{sender}", LogEvery.Normal,
                $"BoatAdmin.OnCheck: sender {sender}, restorable {count}");
        }
    }

    private static void OnResult(long sender, ZPackage package)
    {
        LastResult = ServerText.Shown(package.ReadString());
        if (Player.m_localPlayer != null)
        {
            Player.m_localPlayer.Message(MessageHud.MessageType.TopLeft, LastResult);
        }

        ModLog.Verbose($"BoatAdmin.OnResult: from {sender}, {LastResult}");
    }

    private static void OnCheckResult(long sender, ZPackage package)
    {
        Restorable = package.ReadInt();
        if (RuleLog.IsOn())
        {
            ModLog.Every("BoatAdmin.OnCheckResult", LogEvery.Normal,
                $"BoatAdmin.OnCheckResult: restorable {Restorable}");
        }
    }

    /// Server: gives the glitched chests their journal content back (D-025); the answer (a ServerText) for the admin.
    internal static string Restore(ZDO ship)
    {
        string result;
        ShipLayout layout = VanillaChestViews.LayoutOf(ship);
        if (layout == null)
        {
            result = "kyboatstoolchests_admin_none";
        }
        else if (ship.GetInt(ZDOVars.s_inUse) == 1)
        {
            result = "kyboatstoolchests_admin_open";
        }
        else
        {
            BoatLedger.ConfirmShown(ship);
            List<(int Slot, List<ItemDrop.ItemData> Saved)> glitched = BoatLedger.Glitched(ship);
            if (glitched.Count > 0)
            {
                List<List<ItemDrop.ItemData>> slots = BoatSlots.ReadAll(ship, layout.Sizes);
                int before = slots.Sum(BoatSlots.Total);
                foreach ((int slot, List<ItemDrop.ItemData> saved) in glitched)
                {
                    slots[slot] = saved;
                }

                BoatSlots.WriteAll(ship, layout.Sizes, slots.ToArray());
                result = ServerText.Of("kyboatstoolchests_admin_done", glitched.Count.ToString(),
                    (slots.Sum(BoatSlots.Total) - before).ToString());
            }
            else
            {
                result = "kyboatstoolchests_admin_nothing";
            }
        }

        ModLog.Verbose($"BoatAdmin.Restore: ship {ship.m_uid}, returns {result}");
        return result;
    }
}
