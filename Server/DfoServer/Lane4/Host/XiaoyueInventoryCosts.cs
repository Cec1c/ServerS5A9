using System.Data.Common;
using DfoServer.Game.Currency;
using DfoServer.Game.Inventory.Models;
using DfoServer.Xiaoyue;
using Microsoft.Data.Sqlite;

namespace DfoServer.Persistence;

internal static class XiaoyueInventoryCosts
{
    internal static void Record(DbConnection db, DbTransaction tx, string account, ushort role, long revision,
        InventoryPlan plan, DateTimeOffset at)
    {
        string? metric = plan.Reason switch
        {
            "equipment_amplification_npc" or "equipment_amplification_portable" or "equipment_amplification_lucky" => "gold_amplify_spent",
            "equipment_repair" => "gold_repair_spent",
            "equipment_enhancement_ticket" or "guild_medal_enhancement" => "gold_reinforce_spent",
            "enchant_by_bead" => "gold_enchant_spent",
            _ => null
        };
        long gold = (long)plan.Before.Gold - plan.After.Gold;
        string receipt = $"inventory:{revision}";
        if (metric is not null && gold > 0)
            XiaoyueStore.Record(db, tx, account, role, receipt, metric, gold, 0, at);
        if (plan.Reason is "cube_contract_consume" or "equipment_enhancement_ticket" or "npc_shop_buy" or
            "equipment_amplification_npc" or "equipment_amplification_portable" or "equipment_amplification_lucky")
        {
            long cubes = (long)plan.Before.AccountWallet.Get(CurrencyKind.ClearCube) - plan.After.AccountWallet.Get(CurrencyKind.ClearCube);
            if (cubes > 0) XiaoyueStore.Record(db, tx, account, role, receipt, "colorless_spent", cubes, 0, at);
        }
    }
}
