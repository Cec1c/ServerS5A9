using System.Data.Common;
using DfoServer.Persistence;
using Microsoft.Data.Sqlite;

namespace DfoServer.Persistence.Ranking;

internal static class RankingLedger
{
    internal static string Contributions(DbCommand command, byte metric, string from, string through)
    {
        string filter;
        if (metric == 4)
        {
            filter = "metric IN ('gold_reinforce_spent','gold_amplify_spent','gold_forge_spent','gold_repair_spent','gold_enchant_spent')";
        }
        else
        {
            filter = "metric=$metric";
            string key = metric switch
            {
                0 => "fatigue_spent",
                1 => "epic_pickup",
                2 => "adventure_recommended_dungeon_clears",
                3 => "colorless_spent",
                _ => throw new ArgumentOutOfRangeException(nameof(metric))
            };
            command.Parameters.AddWithValue("$metric", key);
        }
        if (from.Length != 0)
        {
            filter += " AND service_day BETWEEN $from AND $through";
            command.Parameters.AddWithValue("$from", from);
            command.Parameters.AddWithValue("$through", through);
        }
        return $"""
            SELECT account,character_id,sum(amount) AS score FROM xiaoyue_activity_events
            WHERE {filter} GROUP BY account,character_id HAVING sum(amount)>0
            """;
    }
}
